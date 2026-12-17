# Issue Triage Report — #4467

| Field | Value |
|-------|-------|
| Repository | mono/SkiaSharp |
| Analyzed | 2026-11-08T04:18:04Z |
| Type | type/bug (0.99 (99%)) |
| Area | area/HarfBuzzSharp (0.99 (99%)) |
| Suggested action | ready-to-fix (0.98 (98%)) |

**Issue Summary:** The HarfBuzzSharp Buffer.UnicodeFunctions getter returns an owning wrapper for a Unicode-functions handle borrowed from its buffer, so disposing the returned object can prematurely release a handle still used by that buffer.

**Analysis:** Buffer.UnicodeFunctions wraps the transfer-none result from hb_buffer_get_unicode_funcs in the ordinary owning UnicodeFunctions type. NativeObject invokes UnicodeFunctions.DisposeHandler on Dispose, and that handler destroys any non-zero handle; this can decrement the buffer-owned reference and leave the live buffer with an invalid native object. The existing hb_unicode_funcs_reference binding supports returning a separately owned reference, which avoids both premature destruction and a wrapper that would dangle after the buffer changes.

**Recommendations:** **ready-to-fix** — The live source confirms the ownership mismatch, the native reference API is already bound, and an open candidate PR has a focused implementation and regression-test plan.

---

## Classification

| Field | Value |
|-------|-------|
| Type | type/bug |
| Area | area/HarfBuzzSharp |
| Platforms | — |
| Backends | — |
| Tenets | tenet/performance, tenet/reliability |
| Perf | perf/memory-leak |
| Partner | — |
| Current labels | tenet/performance, partner/agentic-workflows, perf/memory-leak |

## Evidence

### Reproduction

1. Create a custom UnicodeFunctions instance with a destroy callback.
2. Assign it to a Buffer, retrieve Buffer.UnicodeFunctions, and dispose the returned wrapper while the buffer remains alive.
3. Dispose the original UnicodeFunctions instance and observe its destroy callback; the issue reports premature release and an allocator crash in a using-buffer variant.

**Environment:** The issue reports a local red-to-green probe against HarfBuzzSharp.NativeAssets.Linux.

**Related issues:** #4813

**Repository links:**
- https://github.com/mono/SkiaSharp/pull/4468 — Open draft PR proposing a non-owning wrapper for the borrowed getter result.
- https://github.com/mono/SkiaSharp/pull/5228 — Open draft PR proposing that the getter acquire a native reference before returning an independently disposable wrapper.
- https://github.com/mono/SkiaSharp/issues/4813 — Related open HarfBuzzSharp native-ownership leak report in a different conversion path.

### Bug Signals

| Field | Value |
|-------|-------|
| Severity | high |
| Regression claimed | False |
| Error type | memory-leak |
| Error message | Disposing the getter result prematurely destroys a buffer-owned hb_unicode_funcs_t and can lead to allocator corruption. |
| Repro quality | complete |
| Target frameworks | — |

### Version Analysis

| Field | Value |
|-------|-------|
| Mentioned versions | — |
| Worked in | — |
| Broke in | — |
| Current relevance | likely |
| Relevance reason | The current checkout still constructs UnicodeFunctions directly from hb_buffer_get_unicode_funcs, and UnicodeFunctions disposal still unconditionally calls hb_unicode_funcs_destroy. |

### Fix Status

| Field | Value |
|-------|-------|
| Likely fixed | False |
| Confidence | 0.99 (99%) |
| Reason | Two candidate PRs are open, but neither is merged and the current checkout retains the unsafe ownership path. |
| Related PRs | #4468, #5228 |
| Related commits | — |
| Fixed in version | — |

## Analysis

### Technical Summary

Buffer.UnicodeFunctions wraps the transfer-none result from hb_buffer_get_unicode_funcs in the ordinary owning UnicodeFunctions type. NativeObject invokes UnicodeFunctions.DisposeHandler on Dispose, and that handler destroys any non-zero handle; this can decrement the buffer-owned reference and leave the live buffer with an invalid native object. The existing hb_unicode_funcs_reference binding supports returning a separately owned reference, which avoids both premature destruction and a wrapper that would dangle after the buffer changes.

### Rationale

This is a framework ownership bug in HarfBuzzSharp rather than a caller misuse: the public getter returns an IDisposable object whose current implementation releases a borrowed handle. It can cause allocator corruption or a double-free under a narrow but ordinary disposal pattern, so it is a high-severity reliability issue and a memory-ownership performance concern. It is platform-independent and does not involve a rendering backend.

### Key Signals

- "hb_buffer_get_unicode_funcs(buffer) returns a borrowed (transfer-none) reference owned by the buffer." — **issue body** (The getter must not expose the handle as an ordinary owning wrapper without first acquiring a reference.)
- "Current (HEAD) destroyed=True; a using-buffer variant crashed with malloc(): unaligned tcache chunk detected." — **issue body** (The supplied probe demonstrates premature native release and possible allocator corruption.)
- "Every getter result can be disposed independently and remains usable after the buffer changes." — **mono/SkiaSharp#5228 description** (Acquiring an explicit native reference is the safer candidate behavior than a non-owning wrapper.)

### Code Investigation

| File | Lines | Relevance | Finding |
|------|-------|-----------|---------|
| `binding/HarfBuzzSharp/Buffer.cs` | 169-178 | direct | The getter constructs UnicodeFunctions directly from hb_buffer_get_unicode_funcs(Handle), while the setter assigns the buffer's native Unicode-functions handle. |
| `binding/HarfBuzzSharp/UnicodeFunctions.cs` | 303-311 | direct | DisposeHandler calls hb_unicode_funcs_destroy for every non-zero UnicodeFunctions handle, so the wrapper created by the getter releases the borrowed native handle. |
| `binding/HarfBuzzSharp/NativeObject.cs` | 35-49 | direct | NativeObject.Dispose invokes DisposeHandler for a managed Dispose call, confirming that disposing the returned wrapper reaches UnicodeFunctions.DisposeHandler. |
| `binding/HarfBuzzSharp/Generated/HarfBuzzApi_src_hb-unicode_h.generated.cs` | 1-80 | related | The generated bindings expose hb_unicode_funcs_reference, allowing the getter to acquire an independently owned native reference before wrapping it. |

**Error fingerprint:** `HarfBuzzSharp-Buffer.UnicodeFunctions-borrowed-handle-destroy`

### Workarounds

- There is no safe caller-side disposal workaround: retaining the getter result instead of disposing it avoids the immediate over-release but does not provide an independently owned lifetime. Update to a release containing the ownership fix once available.

### Next Questions

- Which of mono/SkiaSharp#4468 and mono/SkiaSharp#5228 should be retained, given that their ownership semantics differ?
- Can the selected fix add regression coverage for getter disposal after the buffer is disposed or its Unicode functions are replaced?

### Resolution Proposals

**Hypothesis:** The getter confuses HarfBuzz's borrowed handle with an owned native reference, causing a second managed wrapper to destroy the buffer's reference.

1. **Acquire a reference before returning the wrapper** — fix, confidence 0.98 (98%), cost/xs, validated=untested
   - Call the existing hb_unicode_funcs_reference binding on the getter result before constructing the normal owning UnicodeFunctions wrapper, and retain the buffer through the acquisition. This gives each returned IDisposable wrapper an independent native lifetime.
2. **Select one candidate ownership fix and add lifetime regression tests** — investigation, confidence 0.95 (95%), cost/s, validated=untested
   - Do not merge both open alternatives. Verify disposal before and after buffer disposal or setter replacement, then keep the reference-acquiring approach if independent wrapper lifetime is the intended public contract.

**Recommended proposal:** Acquire a reference before returning the wrapper

**Why:** It fixes the premature release while preserving the apparent IDisposable ownership contract of the existing public getter and avoids a wrapper that can dangle when the buffer's state changes.

## Recommendations

### Actionability

| Field | Value |
|-------|-------|
| Suggested action | ready-to-fix |
| Confidence | 0.98 (98%) |
| Reason | The live source confirms the ownership mismatch, the native reference API is already bound, and an open candidate PR has a focused implementation and regression-test plan. |
| Suggested repro platform | linux |

### Automatable Actions

| Type | Risk | Confidence | Description | Details |
|------|------|------------|-------------|---------|
| update-labels | low | 0.99 (99%) | Apply the bug, HarfBuzzSharp, memory-ownership performance, and reliability labels. | labels=type/bug, area/HarfBuzzSharp, tenet/performance, tenet/reliability, perf/memory-leak |
| link-related | low | 0.98 (98%) | Record the competing candidate fixes for maintainer selection. | linkedIssue=#5228 |

<details>
<summary>Raw JSON</summary>

```json
{
  "meta": {
    "schemaVersion": "1.0",
    "number": 4467,
    "repo": "mono/SkiaSharp",
    "analyzedAt": "2026-11-08T04:18:04Z",
    "currentLabels": [
      "tenet/performance",
      "partner/agentic-workflows",
      "perf/memory-leak"
    ]
  },
  "summary": "The HarfBuzzSharp Buffer.UnicodeFunctions getter returns an owning wrapper for a Unicode-functions handle borrowed from its buffer, so disposing the returned object can prematurely release a handle still used by that buffer.",
  "classification": {
    "type": {
      "value": "type/bug",
      "confidence": 0.99
    },
    "area": {
      "value": "area/HarfBuzzSharp",
      "confidence": 0.99
    },
    "tenets": [
      "tenet/performance",
      "tenet/reliability"
    ],
    "perf": [
      "perf/memory-leak"
    ]
  },
  "evidence": {
    "bugSignals": {
      "severity": "high",
      "regressionClaimed": false,
      "errorType": "memory-leak",
      "errorMessage": "Disposing the getter result prematurely destroys a buffer-owned hb_unicode_funcs_t and can lead to allocator corruption.",
      "reproQuality": "complete"
    },
    "reproEvidence": {
      "stepsToReproduce": [
        "Create a custom UnicodeFunctions instance with a destroy callback.",
        "Assign it to a Buffer, retrieve Buffer.UnicodeFunctions, and dispose the returned wrapper while the buffer remains alive.",
        "Dispose the original UnicodeFunctions instance and observe its destroy callback; the issue reports premature release and an allocator crash in a using-buffer variant."
      ],
      "environmentDetails": "The issue reports a local red-to-green probe against HarfBuzzSharp.NativeAssets.Linux.",
      "relatedIssues": [
        4813
      ],
      "repoLinks": [
        {
          "url": "https://github.com/mono/SkiaSharp/pull/4468",
          "description": "Open draft PR proposing a non-owning wrapper for the borrowed getter result."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/pull/5228",
          "description": "Open draft PR proposing that the getter acquire a native reference before returning an independently disposable wrapper."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/4813",
          "description": "Related open HarfBuzzSharp native-ownership leak report in a different conversion path."
        }
      ]
    },
    "versionAnalysis": {
      "mentionedVersions": [],
      "currentRelevance": "likely",
      "relevanceReason": "The current checkout still constructs UnicodeFunctions directly from hb_buffer_get_unicode_funcs, and UnicodeFunctions disposal still unconditionally calls hb_unicode_funcs_destroy."
    },
    "fixStatus": {
      "likelyFixed": false,
      "confidence": 0.99,
      "reason": "Two candidate PRs are open, but neither is merged and the current checkout retains the unsafe ownership path.",
      "relatedPRs": [
        4468,
        5228
      ]
    }
  },
  "analysis": {
    "summary": "Buffer.UnicodeFunctions wraps the transfer-none result from hb_buffer_get_unicode_funcs in the ordinary owning UnicodeFunctions type. NativeObject invokes UnicodeFunctions.DisposeHandler on Dispose, and that handler destroys any non-zero handle; this can decrement the buffer-owned reference and leave the live buffer with an invalid native object. The existing hb_unicode_funcs_reference binding supports returning a separately owned reference, which avoids both premature destruction and a wrapper that would dangle after the buffer changes.",
    "rationale": "This is a framework ownership bug in HarfBuzzSharp rather than a caller misuse: the public getter returns an IDisposable object whose current implementation releases a borrowed handle. It can cause allocator corruption or a double-free under a narrow but ordinary disposal pattern, so it is a high-severity reliability issue and a memory-ownership performance concern. It is platform-independent and does not involve a rendering backend.",
    "keySignals": [
      {
        "text": "hb_buffer_get_unicode_funcs(buffer) returns a borrowed (transfer-none) reference owned by the buffer.",
        "source": "issue body",
        "interpretation": "The getter must not expose the handle as an ordinary owning wrapper without first acquiring a reference."
      },
      {
        "text": "Current (HEAD) destroyed=True; a using-buffer variant crashed with malloc(): unaligned tcache chunk detected.",
        "source": "issue body",
        "interpretation": "The supplied probe demonstrates premature native release and possible allocator corruption."
      },
      {
        "text": "Every getter result can be disposed independently and remains usable after the buffer changes.",
        "source": "mono/SkiaSharp#5228 description",
        "interpretation": "Acquiring an explicit native reference is the safer candidate behavior than a non-owning wrapper."
      }
    ],
    "codeInvestigation": [
      {
        "file": "binding/HarfBuzzSharp/Buffer.cs",
        "lines": "169-178",
        "finding": "The getter constructs UnicodeFunctions directly from hb_buffer_get_unicode_funcs(Handle), while the setter assigns the buffer's native Unicode-functions handle.",
        "relevance": "direct"
      },
      {
        "file": "binding/HarfBuzzSharp/UnicodeFunctions.cs",
        "lines": "303-311",
        "finding": "DisposeHandler calls hb_unicode_funcs_destroy for every non-zero UnicodeFunctions handle, so the wrapper created by the getter releases the borrowed native handle.",
        "relevance": "direct"
      },
      {
        "file": "binding/HarfBuzzSharp/NativeObject.cs",
        "lines": "35-49",
        "finding": "NativeObject.Dispose invokes DisposeHandler for a managed Dispose call, confirming that disposing the returned wrapper reaches UnicodeFunctions.DisposeHandler.",
        "relevance": "direct"
      },
      {
        "file": "binding/HarfBuzzSharp/Generated/HarfBuzzApi_src_hb-unicode_h.generated.cs",
        "lines": "1-80",
        "finding": "The generated bindings expose hb_unicode_funcs_reference, allowing the getter to acquire an independently owned native reference before wrapping it.",
        "relevance": "related"
      }
    ],
    "workarounds": [
      "There is no safe caller-side disposal workaround: retaining the getter result instead of disposing it avoids the immediate over-release but does not provide an independently owned lifetime. Update to a release containing the ownership fix once available."
    ],
    "nextQuestions": [
      "Which of mono/SkiaSharp#4468 and mono/SkiaSharp#5228 should be retained, given that their ownership semantics differ?",
      "Can the selected fix add regression coverage for getter disposal after the buffer is disposed or its Unicode functions are replaced?"
    ],
    "errorFingerprint": "HarfBuzzSharp-Buffer.UnicodeFunctions-borrowed-handle-destroy",
    "resolution": {
      "hypothesis": "The getter confuses HarfBuzz's borrowed handle with an owned native reference, causing a second managed wrapper to destroy the buffer's reference.",
      "proposals": [
        {
          "title": "Acquire a reference before returning the wrapper",
          "description": "Call the existing hb_unicode_funcs_reference binding on the getter result before constructing the normal owning UnicodeFunctions wrapper, and retain the buffer through the acquisition. This gives each returned IDisposable wrapper an independent native lifetime.",
          "category": "fix",
          "validated": "untested",
          "confidence": 0.98,
          "effort": "cost/xs"
        },
        {
          "title": "Select one candidate ownership fix and add lifetime regression tests",
          "description": "Do not merge both open alternatives. Verify disposal before and after buffer disposal or setter replacement, then keep the reference-acquiring approach if independent wrapper lifetime is the intended public contract.",
          "category": "investigation",
          "validated": "untested",
          "confidence": 0.95,
          "effort": "cost/s"
        }
      ],
      "recommendedProposal": "Acquire a reference before returning the wrapper",
      "recommendedReason": "It fixes the premature release while preserving the apparent IDisposable ownership contract of the existing public getter and avoids a wrapper that can dangle when the buffer's state changes."
    }
  },
  "output": {
    "actionability": {
      "suggestedAction": "ready-to-fix",
      "confidence": 0.98,
      "reason": "The live source confirms the ownership mismatch, the native reference API is already bound, and an open candidate PR has a focused implementation and regression-test plan.",
      "suggestedReproPlatform": "linux"
    },
    "actions": [
      {
        "type": "update-labels",
        "description": "Apply the bug, HarfBuzzSharp, memory-ownership performance, and reliability labels.",
        "risk": "low",
        "confidence": 0.99,
        "labels": [
          "type/bug",
          "area/HarfBuzzSharp",
          "tenet/performance",
          "tenet/reliability",
          "perf/memory-leak"
        ]
      },
      {
        "type": "link-related",
        "description": "Record the competing candidate fixes for maintainer selection.",
        "risk": "low",
        "confidence": 0.98,
        "linkedIssue": 5228
      }
    ]
  }
}
```

</details>
