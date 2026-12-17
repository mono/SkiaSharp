# Issue Triage Report — #4953

| Field | Value |
|-------|-------|
| Repository | mono/SkiaSharp |
| Analyzed | 2026-12-14T04:30:00Z |
| Type | type/bug (0.99 (99%)) |
| Area | area/SkiaSharp (0.99 (99%)) |
| Suggested action | ready-to-fix (0.98 (98%)) |

**Issue Summary:** The reporter states that GRVkBackendContext roots the GetProcedureAddress delegate and its captured closure for the process lifetime when the context is not explicitly disposed, because the allocated GCHandle has no finalizer-based cleanup.

**Analysis:** GRVkBackendContext.GetProcedureAddress calls DelegateProxies.Create, which allocates a strong GCHandle for the delegate. The class frees that handle only from Dispose(bool), and the current implementation has no finalizer, so an undisposed context can retain the delegate and its closure indefinitely. The sibling SKGraphiteVkBackendContext uses a finalizer and Interlocked.Exchange-guarded cleanup, providing a directly applicable implementation pattern.

**Recommendations:** **ready-to-fix** — The leak is confirmed from the current source and empirical report, and an implementation plus regression-test path is already proposed in open PR #4954.

---

## Classification

| Field | Value |
|-------|-------|
| Type | type/bug |
| Area | area/SkiaSharp |
| Platforms | — |
| Backends | backend/Vulkan |
| Tenets | tenet/performance, tenet/reliability |
| Perf | perf/memory-leak |
| Partner | — |
| Current labels | tenet/performance, partner/agentic-workflows, perf/memory-leak |

## Evidence

### Reproduction

1. Create a GRVkBackendContext and assign a GetProcedureAddress delegate that captures an object.
2. Allow the context to become unreachable without calling Dispose().
3. Force garbage collection and wait for pending finalizers.
4. Observe that the delegate and captured object remain alive because the GCHandle is still allocated.

**Environment:** Managed-only Vulkan backend-context behavior; the issue body reports a standalone probe and a proposed in-repo regression test.

**Repository links:**
- https://github.com/mono/SkiaSharp/pull/4954 — Open draft PR adding a finalizer and interlocked disposal to GRVkBackendContext.
- https://github.com/mono/SkiaSharp/issues/5980 — Related open Vulkan lifetime issue involving GRVkBackendContext references.
- https://github.com/mono/SkiaSharp/issues/4452 — Related managed GCHandle leak report for delegate release-proxy failure paths.

### Bug Signals

| Field | Value |
|-------|-------|
| Severity | medium |
| Regression claimed | False |
| Error type | memory-leak |
| Error message | — |
| Repro quality | complete |
| Target frameworks | — |

### Fix Status

| Field | Value |
|-------|-------|
| Likely fixed | False |
| Confidence | 0.98 (98%) |
| Reason | The current GRVkBackendContext source still lacks a finalizer and atomic cleanup, while the proposed fix remains an open draft PR. |
| Related PRs | #4954 |
| Related commits | — |
| Fixed in version | — |

## Analysis

### Technical Summary

GRVkBackendContext.GetProcedureAddress calls DelegateProxies.Create, which allocates a strong GCHandle for the delegate. The class frees that handle only from Dispose(bool), and the current implementation has no finalizer, so an undisposed context can retain the delegate and its closure indefinitely. The sibling SKGraphiteVkBackendContext uses a finalizer and Interlocked.Exchange-guarded cleanup, providing a directly applicable implementation pattern.

### Rationale

This is a confirmed managed resource-lifetime defect in the SkiaSharp Vulkan binding, not a usage question: the source allocates a strong handle and lacks fallback cleanup, and the issue reports an empirical garbage-collection probe. It is not a regression because no previously working version is identified. The fix path is clear and already proposed in open PR #4954; explicit Dispose is an immediate workaround, but the binding should provide the same finalizer safety net as its Graphite analogue.

### Key Signals

- "The issue reports that an undisposed context keeps the delegate alive after repeated GC.Collect and WaitForPendingFinalizers." — **issue body** (Provides direct empirical evidence of an unbounded managed lifetime rooted by the binding.)
- "The GetProcedureAddress setter calls DelegateProxies.Create and stores the resulting GCHandle." — **binding/SkiaSharp/GRVkBackendContext.cs:95-112** (This is the allocation site for the strong delegate root.)
- "Dispose(bool) frees getProcHandle, but GRVkBackendContext has no finalizer." — **binding/SkiaSharp/GRVkBackendContext.cs:26-45** (Confirms cleanup depends entirely on explicit disposal.)
- "DelegateProxies.Create uses GCHandle.Alloc(managedDel)." — **binding/Binding.Shared/DelegateProxies.shared.cs:25-38** (Confirms the handle strongly roots the delegate and captured state.)
- "SKGraphiteVkBackendContext uses Interlocked.Exchange in DisposeCore and a finalizer." — **binding/SkiaSharp/Gpu/Graphite/SKGraphiteVkBackendContext.cs:136-150** (Provides an existing sibling pattern for the safe fix.)

### Code Investigation

| File | Lines | Relevance | Finding |
|------|-------|-----------|---------|
| `binding/SkiaSharp/GRVkBackendContext.cs` | 22-45 | direct | The class stores getProcHandle and frees it only in Dispose(bool); there is no finalizer or atomic disposal guard. |
| `binding/SkiaSharp/GRVkBackendContext.cs` | 95-112 | direct | Setting GetProcedureAddress calls DelegateProxies.Create and stores the allocated GCHandle and native context pointer. |
| `binding/Binding.Shared/DelegateProxies.shared.cs` | 25-38 | direct | DelegateProxies.Create allocates a strong GCHandle for any non-null managed delegate and exposes its pointer to native code. |
| `binding/SkiaSharp/Gpu/Graphite/SKGraphiteVkBackendContext.cs` | 136-150 | related | The sibling Vulkan backend context uses an Interlocked.Exchange cleanup claim and a finalizer to release the equivalent delegate handle when Dispose is missed. |
| `tests/Xunit/AssertEx.cs` | 35-45 | context | The test infrastructure has an EventuallyGC helper suitable for asserting that delegates and captured objects become collectible. |

**Error fingerprint:** `GRVkBackendContext-GetProcedureAddress-GCHandle-leak-undisposed`

### Workarounds

- Always dispose GRVkBackendContext after the Vulkan context has finished using it, preferably with a using declaration.
- Apply the finalizer and interlocked cleanup pattern from the open fix PR #4954 when consuming or building a patched version.

### Next Questions

- Confirm whether any callers transfer or retain the GetProcedureAddress handle beyond GRVkBackendContext disposal.
- Verify the proposed finalizer and atomic cleanup regression test across supported target frameworks.

### Resolution Proposals

**Hypothesis:** An undisposed GRVkBackendContext leaves the strong GCHandle created for GetProcedureAddress allocated, so the delegate and all captured state remain rooted until process exit.

1. **Add finalizer with atomic handle cleanup** — fix, confidence 0.98 (98%), cost/xs, validated=untested
   - Mirror SKGraphiteVkBackendContext: centralize handle release in an interlocked cleanup method, call it from Dispose(bool) and a finalizer, and suppress finalization after explicit disposal.
2. **Require explicit disposal at every call site** — workaround, confidence 0.95 (95%), cost/xs, validated=untested
   - Use an explicit using declaration for every GRVkBackendContext instance as an immediate caller-side mitigation; this does not protect callers that omit disposal.

**Recommended proposal:** Add finalizer with atomic handle cleanup

**Why:** It fixes the binding ownership defect for all callers, matches the existing Graphite Vulkan implementation, and is ABI-safe because it changes no public signatures.

## Recommendations

### Actionability

| Field | Value |
|-------|-------|
| Suggested action | ready-to-fix |
| Confidence | 0.98 (98%) |
| Reason | The leak is confirmed from the current source and empirical report, and an implementation plus regression-test path is already proposed in open PR #4954. |
| Suggested repro platform | linux |

### Automatable Actions

| Type | Risk | Confidence | Description | Details |
|------|------|------------|-------------|---------|
| update-labels | low | 0.99 (99%) | Apply the bug, SkiaSharp, Vulkan, performance, and memory-leak classification labels. | labels=type/bug, area/SkiaSharp, backend/Vulkan, tenet/performance, tenet/reliability, perf/memory-leak, triage/triaged |
| link-related | low | 0.93 (93%) | Link the issue to the open implementation PR and related Vulkan lifetime investigation. | linkedIssue=#5980 |

<details>
<summary>Raw JSON</summary>

```json
{
  "meta": {
    "schemaVersion": "1.0",
    "number": 4953,
    "repo": "mono/SkiaSharp",
    "analyzedAt": "2026-12-14T04:30:00Z",
    "currentLabels": [
      "tenet/performance",
      "partner/agentic-workflows",
      "perf/memory-leak"
    ]
  },
  "summary": "The reporter states that GRVkBackendContext roots the GetProcedureAddress delegate and its captured closure for the process lifetime when the context is not explicitly disposed, because the allocated GCHandle has no finalizer-based cleanup.",
  "classification": {
    "type": {
      "value": "type/bug",
      "confidence": 0.99
    },
    "area": {
      "value": "area/SkiaSharp",
      "confidence": 0.99
    },
    "backends": [
      "backend/Vulkan"
    ],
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
      "severity": "medium",
      "regressionClaimed": false,
      "errorType": "memory-leak",
      "reproQuality": "complete"
    },
    "reproEvidence": {
      "stepsToReproduce": [
        "Create a GRVkBackendContext and assign a GetProcedureAddress delegate that captures an object.",
        "Allow the context to become unreachable without calling Dispose().",
        "Force garbage collection and wait for pending finalizers.",
        "Observe that the delegate and captured object remain alive because the GCHandle is still allocated."
      ],
      "environmentDetails": "Managed-only Vulkan backend-context behavior; the issue body reports a standalone probe and a proposed in-repo regression test.",
      "repoLinks": [
        {
          "url": "https://github.com/mono/SkiaSharp/pull/4954",
          "description": "Open draft PR adding a finalizer and interlocked disposal to GRVkBackendContext."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/5980",
          "description": "Related open Vulkan lifetime issue involving GRVkBackendContext references."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/4452",
          "description": "Related managed GCHandle leak report for delegate release-proxy failure paths."
        }
      ]
    },
    "fixStatus": {
      "likelyFixed": false,
      "confidence": 0.98,
      "reason": "The current GRVkBackendContext source still lacks a finalizer and atomic cleanup, while the proposed fix remains an open draft PR.",
      "relatedPRs": [
        4954
      ]
    }
  },
  "analysis": {
    "summary": "GRVkBackendContext.GetProcedureAddress calls DelegateProxies.Create, which allocates a strong GCHandle for the delegate. The class frees that handle only from Dispose(bool), and the current implementation has no finalizer, so an undisposed context can retain the delegate and its closure indefinitely. The sibling SKGraphiteVkBackendContext uses a finalizer and Interlocked.Exchange-guarded cleanup, providing a directly applicable implementation pattern.",
    "rationale": "This is a confirmed managed resource-lifetime defect in the SkiaSharp Vulkan binding, not a usage question: the source allocates a strong handle and lacks fallback cleanup, and the issue reports an empirical garbage-collection probe. It is not a regression because no previously working version is identified. The fix path is clear and already proposed in open PR #4954; explicit Dispose is an immediate workaround, but the binding should provide the same finalizer safety net as its Graphite analogue.",
    "keySignals": [
      {
        "text": "The issue reports that an undisposed context keeps the delegate alive after repeated GC.Collect and WaitForPendingFinalizers.",
        "source": "issue body",
        "interpretation": "Provides direct empirical evidence of an unbounded managed lifetime rooted by the binding."
      },
      {
        "text": "The GetProcedureAddress setter calls DelegateProxies.Create and stores the resulting GCHandle.",
        "source": "binding/SkiaSharp/GRVkBackendContext.cs:95-112",
        "interpretation": "This is the allocation site for the strong delegate root."
      },
      {
        "text": "Dispose(bool) frees getProcHandle, but GRVkBackendContext has no finalizer.",
        "source": "binding/SkiaSharp/GRVkBackendContext.cs:26-45",
        "interpretation": "Confirms cleanup depends entirely on explicit disposal."
      },
      {
        "text": "DelegateProxies.Create uses GCHandle.Alloc(managedDel).",
        "source": "binding/Binding.Shared/DelegateProxies.shared.cs:25-38",
        "interpretation": "Confirms the handle strongly roots the delegate and captured state."
      },
      {
        "text": "SKGraphiteVkBackendContext uses Interlocked.Exchange in DisposeCore and a finalizer.",
        "source": "binding/SkiaSharp/Gpu/Graphite/SKGraphiteVkBackendContext.cs:136-150",
        "interpretation": "Provides an existing sibling pattern for the safe fix."
      }
    ],
    "codeInvestigation": [
      {
        "file": "binding/SkiaSharp/GRVkBackendContext.cs",
        "lines": "22-45",
        "finding": "The class stores getProcHandle and frees it only in Dispose(bool); there is no finalizer or atomic disposal guard.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/GRVkBackendContext.cs",
        "lines": "95-112",
        "finding": "Setting GetProcedureAddress calls DelegateProxies.Create and stores the allocated GCHandle and native context pointer.",
        "relevance": "direct"
      },
      {
        "file": "binding/Binding.Shared/DelegateProxies.shared.cs",
        "lines": "25-38",
        "finding": "DelegateProxies.Create allocates a strong GCHandle for any non-null managed delegate and exposes its pointer to native code.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/Gpu/Graphite/SKGraphiteVkBackendContext.cs",
        "lines": "136-150",
        "finding": "The sibling Vulkan backend context uses an Interlocked.Exchange cleanup claim and a finalizer to release the equivalent delegate handle when Dispose is missed.",
        "relevance": "related"
      },
      {
        "file": "tests/Xunit/AssertEx.cs",
        "lines": "35-45",
        "finding": "The test infrastructure has an EventuallyGC helper suitable for asserting that delegates and captured objects become collectible.",
        "relevance": "context"
      }
    ],
    "workarounds": [
      "Always dispose GRVkBackendContext after the Vulkan context has finished using it, preferably with a using declaration.",
      "Apply the finalizer and interlocked cleanup pattern from the open fix PR #4954 when consuming or building a patched version."
    ],
    "nextQuestions": [
      "Confirm whether any callers transfer or retain the GetProcedureAddress handle beyond GRVkBackendContext disposal.",
      "Verify the proposed finalizer and atomic cleanup regression test across supported target frameworks."
    ],
    "errorFingerprint": "GRVkBackendContext-GetProcedureAddress-GCHandle-leak-undisposed",
    "resolution": {
      "hypothesis": "An undisposed GRVkBackendContext leaves the strong GCHandle created for GetProcedureAddress allocated, so the delegate and all captured state remain rooted until process exit.",
      "proposals": [
        {
          "title": "Add finalizer with atomic handle cleanup",
          "description": "Mirror SKGraphiteVkBackendContext: centralize handle release in an interlocked cleanup method, call it from Dispose(bool) and a finalizer, and suppress finalization after explicit disposal.",
          "category": "fix",
          "validated": "untested",
          "confidence": 0.98,
          "effort": "cost/xs"
        },
        {
          "title": "Require explicit disposal at every call site",
          "description": "Use an explicit using declaration for every GRVkBackendContext instance as an immediate caller-side mitigation; this does not protect callers that omit disposal.",
          "category": "workaround",
          "validated": "untested",
          "confidence": 0.95,
          "effort": "cost/xs"
        }
      ],
      "recommendedProposal": "Add finalizer with atomic handle cleanup",
      "recommendedReason": "It fixes the binding ownership defect for all callers, matches the existing Graphite Vulkan implementation, and is ABI-safe because it changes no public signatures."
    }
  },
  "output": {
    "actionability": {
      "suggestedAction": "ready-to-fix",
      "confidence": 0.98,
      "reason": "The leak is confirmed from the current source and empirical report, and an implementation plus regression-test path is already proposed in open PR #4954.",
      "suggestedReproPlatform": "linux"
    },
    "actions": [
      {
        "type": "update-labels",
        "description": "Apply the bug, SkiaSharp, Vulkan, performance, and memory-leak classification labels.",
        "risk": "low",
        "confidence": 0.99,
        "labels": [
          "type/bug",
          "area/SkiaSharp",
          "backend/Vulkan",
          "tenet/performance",
          "tenet/reliability",
          "perf/memory-leak",
          "triage/triaged"
        ]
      },
      {
        "type": "link-related",
        "description": "Link the issue to the open implementation PR and related Vulkan lifetime investigation.",
        "risk": "low",
        "confidence": 0.93,
        "linkedIssue": 5980
      }
    ]
  }
}
```

</details>
