# Issue Triage Report — #3859

| Field | Value |
|-------|-------|
| Repository | mono/SkiaSharp |
| Analyzed | 2026-11-28T04:24:00Z |
| Type | type/enhancement (0.98 (98%)) |
| Area | area/SkiaSharp (0.99 (99%)) |
| Suggested action | needs-investigation (0.93 (93%)) |

**Issue Summary:** The reporter requests reducing per-call allocations in SKRuntimeEffect ToShader, ToColorFilter, ToBlender, and the planned ToImageFilter paths, specifically the uniform-data copy and child-array copy performed before native construction.

**Analysis:** The requested optimization is present in the managed binding as repeated temporary allocations: SKRuntimeEffect.ToShader, ToColorFilter, and ToBlender call SKRuntimeEffectUniforms.ToData(), which copies the backing SKData, and the child overloads call SKRuntimeEffectChildren.ToArray() before Utils.RentHandlesArray. The mesh path already uses RawData and RawChildren directly, providing a local implementation pattern. Native copy/lifetime behavior must be confirmed for each runtime-effect constructor before sharing the backing SKData or child array, especially for the planned image-filter path.

**Recommendations:** **needs-investigation** — The allocation sites are confirmed in current source and an internal raw-buffer pattern exists, but native copy/lifetime semantics and the planned image-filter path still need verification before a safe fix is ready.

---

## Classification

| Field | Value |
|-------|-------|
| Type | type/enhancement |
| Area | area/SkiaSharp |
| Platforms | — |
| Backends | — |
| Tenets | tenet/performance |
| Perf | perf/allocations |
| Partner | — |
| Current labels | type/enhancement, upgrading/4.x, cost/m, priority/2, milestone/4.159.0 |

## Evidence

### Reproduction

1. Create an SKRuntimeEffectUniforms instance and optionally an SKRuntimeEffectChildren instance.
2. Call ToShader, ToColorFilter, or ToBlender repeatedly with those collections.
3. Profile managed allocations and observe a uniform SKData copy and, when children are supplied, a child SKObject[] copy on each call.

**Environment:** Cross-platform managed binding behavior; no OS, backend, target framework, or package version was specified. The issue is assigned to the 4.159.0 milestone.

**Related issues:** #3680, #3776, #4441, #4782, #4511, #4712, #4810, #5737

**Repository links:**
- https://github.com/mono/SkiaSharp/issues/3680 — Parent issue referenced by the reporter.
- https://github.com/mono/SkiaSharp/issues/3776 — Related request for SKRuntimeEffect image-filter support.
- https://github.com/mono/SkiaSharp/issues/4441 — Related SKRuntimeEffectUniforms native-data lifetime issue.
- https://github.com/mono/SkiaSharp/issues/4782 — Closed related SKRuntimeEffectUniforms data-management issue.
- https://github.com/mono/SkiaSharp/issues/4511 — Closed related SKRuntimeEffectUniforms allocation optimization.
- https://github.com/mono/SkiaSharp/issues/4712 — Related SKRuntimeEffectUniforms performance optimization.
- https://github.com/mono/SkiaSharp/issues/4810 — Related SKRuntimeEffectUniforms lookup optimization.
- https://github.com/mono/SkiaSharp/issues/5737 — Related SKRuntimeEffect uniform allocation optimization.

## Analysis

### Technical Summary

The requested optimization is present in the managed binding as repeated temporary allocations: SKRuntimeEffect.ToShader, ToColorFilter, and ToBlender call SKRuntimeEffectUniforms.ToData(), which copies the backing SKData, and the child overloads call SKRuntimeEffectChildren.ToArray() before Utils.RentHandlesArray. The mesh path already uses RawData and RawChildren directly, providing a local implementation pattern. Native copy/lifetime behavior must be confirmed for each runtime-effect constructor before sharing the backing SKData or child array, especially for the planned image-filter path.

### Rationale

The issue requests an improvement to existing functionality and supplies precise allocation analysis, so it is type/enhancement rather than type/bug. The affected classes and methods are in the core SkiaSharp binding, with no platform or backend restriction. perf/allocations is appropriate because the reported cost is repeated managed copying in hot rendering calls; deeper investigation remains necessary to verify native lifetime contracts before changing the implementation.

### Key Signals

- "The SKRuntimeEffectUniforms.ToData() and SKRuntimeEffectChildren.ToArray() methods allocate on every call" — **issue body** (The report identifies concrete managed allocation sites rather than a vague performance concern.)
- "Part of #3680" — **issue body** (This optimization is associated with a broader runtime-effect feature effort.)
- "ToMesh ... uses rawData = uniforms?.RawData and rawChildren = children?.RawChildren" — **binding/SkiaSharp/SKMeshSpecification.cs** (An existing internal pattern avoids both intermediate copies and is a useful implementation reference.)

### Code Investigation

| File | Lines | Relevance | Finding |
|------|-------|-----------|---------|
| `binding/SkiaSharp/SKRuntimeEffect.cs` | 191-209 | direct | ToShader overloads convert uniforms with ToData() and children with ToArray() before passing handles to native code; the temporary managed objects are created on every call. |
| `binding/SkiaSharp/SKRuntimeEffect.cs` | 229-248 | direct | ToColorFilter overloads use the same ToData()/ToArray() path before Utils.RentHandlesArray. |
| `binding/SkiaSharp/SKRuntimeEffect.cs` | 268-287 | direct | ToBlender overloads repeat the same uniform-data and child-array conversions. |
| `binding/SkiaSharp/SKRuntimeEffect.cs` | 448-469 | direct | SKRuntimeEffectUniforms owns a backing SKData and ToData() explicitly calls SKData.CreateCopy; RawData exposes the backing object internally but is not used by these builders. |
| `binding/SkiaSharp/SKRuntimeEffect.cs` | 586-606 | direct | SKRuntimeEffectChildren.ToArray() returns children.ToArray(), while RawChildren exposes the backing array for internal callers. |
| `binding/SkiaSharp/SKMeshSpecification.cs` | 247-256 | related | The mesh implementation already reads uniforms.RawData and children.RawChildren directly, then rents only the native handle buffer; this is the closest existing pattern for avoiding intermediate copies. |
| `binding/SkiaSharp/Util.cs` | 83-90 | related | RentHandlesArray accepts a ReadOnlySpan<SKObject> and converts directly into an ArrayPool-backed handle buffer, so it can consume the backing child array without requiring ToArray(). |
| `tests/Tests/SkiaSharp/SKRuntimeEffectTest.cs` | 454-458 | context | The current test commentary records the intended native behavior that runtime-effect consumers copy uniform bytes, which supports investigating direct use of the backing data while preserving lifetime through the call. |

### Workarounds

- Reuse SKRuntimeEffectUniforms and SKRuntimeEffectChildren instances instead of reconstructing them for each render operation; this does not remove the per-build ToData()/ToArray() copies but avoids collection setup allocations.
- Use SKMeshSpecification's existing raw-buffer path as an implementation reference; no public workaround currently removes the runtime-effect builder copies without changing the binding.
- Measure with an allocation profiler or BenchmarkDotNet around repeated ToShader/ToColorFilter/ToBlender calls to establish the copy cost before and after any change.

### Next Questions

- Do sk_runtimeeffect_make_shader, sk_runtimeeffect_make_color_filter, and sk_runtimeeffect_make_blender synchronously copy uniform bytes and child handles before returning?
- Does the planned ToImageFilter implementation use the same native copy contract, and can it accept RawData/RawChildren directly?
- What allocation reduction is observed for zero-child, small-child, and larger-child effects on supported target frameworks?

### Resolution Proposals

**Hypothesis:** The hot-path allocation cost comes from defensive managed copies that are likely unnecessary because runtime-effect construction copies its inputs synchronously, but this must be verified against the native implementation for every constructor.

1. **Reuse raw uniform and child buffers in runtime-effect builders** — fix, confidence 0.84 (84%), cost/m, validated=untested
   - First verify native copy and lifetime semantics, then update ToShader, ToColorFilter, ToBlender, and ToImageFilter to pass uniforms.RawData and children.RawChildren directly while retaining the pooled native handle array and GC.KeepAlive calls. Add allocation-focused coverage and preserve the public ToData()/ToArray() copy semantics.
2. **Benchmark and document the allocation baseline** — investigation, confidence 0.94 (94%), cost/s, validated=untested
   - Add or extend a benchmark covering repeated runtime-effect construction with zero and multiple children, then use the results to prioritize the raw-buffer change and detect regressions.

**Recommended proposal:** Reuse raw uniform and child buffers in runtime-effect builders

**Why:** The binding already exposes the needed internal raw-buffer pattern to SKMeshSpecification, and the issue identifies all repeated copy sites. Native ownership verification is the key safety gate before implementing the change.

## Recommendations

### Actionability

| Field | Value |
|-------|-------|
| Suggested action | needs-investigation |
| Confidence | 0.93 (93%) |
| Reason | The allocation sites are confirmed in current source and an internal raw-buffer pattern exists, but native copy/lifetime semantics and the planned image-filter path still need verification before a safe fix is ready. |
| Suggested repro platform | linux |

### Automatable Actions

| Type | Risk | Confidence | Description | Details |
|------|------|------------|-------------|---------|
| update-labels | low | 0.98 (98%) | Apply the enhancement, core SkiaSharp, allocation-performance, performance-tenet, and triaged labels. | labels=type/enhancement, area/SkiaSharp, tenet/performance, perf/allocations, triage/triaged |

<details>
<summary>Raw JSON</summary>

```json
{
  "meta": {
    "schemaVersion": "1.0",
    "number": 3859,
    "repo": "mono/SkiaSharp",
    "analyzedAt": "2026-11-28T04:24:00Z",
    "currentLabels": [
      "type/enhancement",
      "upgrading/4.x",
      "cost/m",
      "priority/2",
      "milestone/4.159.0"
    ]
  },
  "summary": "The reporter requests reducing per-call allocations in SKRuntimeEffect ToShader, ToColorFilter, ToBlender, and the planned ToImageFilter paths, specifically the uniform-data copy and child-array copy performed before native construction.",
  "classification": {
    "type": {
      "value": "type/enhancement",
      "confidence": 0.98
    },
    "area": {
      "value": "area/SkiaSharp",
      "confidence": 0.99
    },
    "tenets": [
      "tenet/performance"
    ],
    "perf": [
      "perf/allocations"
    ]
  },
  "evidence": {
    "reproEvidence": {
      "stepsToReproduce": [
        "Create an SKRuntimeEffectUniforms instance and optionally an SKRuntimeEffectChildren instance.",
        "Call ToShader, ToColorFilter, or ToBlender repeatedly with those collections.",
        "Profile managed allocations and observe a uniform SKData copy and, when children are supplied, a child SKObject[] copy on each call."
      ],
      "environmentDetails": "Cross-platform managed binding behavior; no OS, backend, target framework, or package version was specified. The issue is assigned to the 4.159.0 milestone.",
      "relatedIssues": [
        3680,
        3776,
        4441,
        4782,
        4511,
        4712,
        4810,
        5737
      ],
      "repoLinks": [
        {
          "url": "https://github.com/mono/SkiaSharp/issues/3680",
          "description": "Parent issue referenced by the reporter."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/3776",
          "description": "Related request for SKRuntimeEffect image-filter support."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/4441",
          "description": "Related SKRuntimeEffectUniforms native-data lifetime issue."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/4782",
          "description": "Closed related SKRuntimeEffectUniforms data-management issue."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/4511",
          "description": "Closed related SKRuntimeEffectUniforms allocation optimization."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/4712",
          "description": "Related SKRuntimeEffectUniforms performance optimization."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/4810",
          "description": "Related SKRuntimeEffectUniforms lookup optimization."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/5737",
          "description": "Related SKRuntimeEffect uniform allocation optimization."
        }
      ]
    }
  },
  "analysis": {
    "summary": "The requested optimization is present in the managed binding as repeated temporary allocations: SKRuntimeEffect.ToShader, ToColorFilter, and ToBlender call SKRuntimeEffectUniforms.ToData(), which copies the backing SKData, and the child overloads call SKRuntimeEffectChildren.ToArray() before Utils.RentHandlesArray. The mesh path already uses RawData and RawChildren directly, providing a local implementation pattern. Native copy/lifetime behavior must be confirmed for each runtime-effect constructor before sharing the backing SKData or child array, especially for the planned image-filter path.",
    "codeInvestigation": [
      {
        "file": "binding/SkiaSharp/SKRuntimeEffect.cs",
        "lines": "191-209",
        "finding": "ToShader overloads convert uniforms with ToData() and children with ToArray() before passing handles to native code; the temporary managed objects are created on every call.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/SKRuntimeEffect.cs",
        "lines": "229-248",
        "finding": "ToColorFilter overloads use the same ToData()/ToArray() path before Utils.RentHandlesArray.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/SKRuntimeEffect.cs",
        "lines": "268-287",
        "finding": "ToBlender overloads repeat the same uniform-data and child-array conversions.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/SKRuntimeEffect.cs",
        "lines": "448-469",
        "finding": "SKRuntimeEffectUniforms owns a backing SKData and ToData() explicitly calls SKData.CreateCopy; RawData exposes the backing object internally but is not used by these builders.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/SKRuntimeEffect.cs",
        "lines": "586-606",
        "finding": "SKRuntimeEffectChildren.ToArray() returns children.ToArray(), while RawChildren exposes the backing array for internal callers.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/SKMeshSpecification.cs",
        "lines": "247-256",
        "finding": "The mesh implementation already reads uniforms.RawData and children.RawChildren directly, then rents only the native handle buffer; this is the closest existing pattern for avoiding intermediate copies.",
        "relevance": "related"
      },
      {
        "file": "binding/SkiaSharp/Util.cs",
        "lines": "83-90",
        "finding": "RentHandlesArray accepts a ReadOnlySpan<SKObject> and converts directly into an ArrayPool-backed handle buffer, so it can consume the backing child array without requiring ToArray().",
        "relevance": "related"
      },
      {
        "file": "tests/Tests/SkiaSharp/SKRuntimeEffectTest.cs",
        "lines": "454-458",
        "finding": "The current test commentary records the intended native behavior that runtime-effect consumers copy uniform bytes, which supports investigating direct use of the backing data while preserving lifetime through the call.",
        "relevance": "context"
      }
    ],
    "keySignals": [
      {
        "text": "The SKRuntimeEffectUniforms.ToData() and SKRuntimeEffectChildren.ToArray() methods allocate on every call",
        "source": "issue body",
        "interpretation": "The report identifies concrete managed allocation sites rather than a vague performance concern."
      },
      {
        "text": "Part of #3680",
        "source": "issue body",
        "interpretation": "This optimization is associated with a broader runtime-effect feature effort."
      },
      {
        "text": "ToMesh ... uses rawData = uniforms?.RawData and rawChildren = children?.RawChildren",
        "source": "binding/SkiaSharp/SKMeshSpecification.cs",
        "interpretation": "An existing internal pattern avoids both intermediate copies and is a useful implementation reference."
      }
    ],
    "rationale": "The issue requests an improvement to existing functionality and supplies precise allocation analysis, so it is type/enhancement rather than type/bug. The affected classes and methods are in the core SkiaSharp binding, with no platform or backend restriction. perf/allocations is appropriate because the reported cost is repeated managed copying in hot rendering calls; deeper investigation remains necessary to verify native lifetime contracts before changing the implementation.",
    "workarounds": [
      "Reuse SKRuntimeEffectUniforms and SKRuntimeEffectChildren instances instead of reconstructing them for each render operation; this does not remove the per-build ToData()/ToArray() copies but avoids collection setup allocations.",
      "Use SKMeshSpecification's existing raw-buffer path as an implementation reference; no public workaround currently removes the runtime-effect builder copies without changing the binding.",
      "Measure with an allocation profiler or BenchmarkDotNet around repeated ToShader/ToColorFilter/ToBlender calls to establish the copy cost before and after any change."
    ],
    "nextQuestions": [
      "Do sk_runtimeeffect_make_shader, sk_runtimeeffect_make_color_filter, and sk_runtimeeffect_make_blender synchronously copy uniform bytes and child handles before returning?",
      "Does the planned ToImageFilter implementation use the same native copy contract, and can it accept RawData/RawChildren directly?",
      "What allocation reduction is observed for zero-child, small-child, and larger-child effects on supported target frameworks?"
    ],
    "resolution": {
      "hypothesis": "The hot-path allocation cost comes from defensive managed copies that are likely unnecessary because runtime-effect construction copies its inputs synchronously, but this must be verified against the native implementation for every constructor.",
      "proposals": [
        {
          "title": "Reuse raw uniform and child buffers in runtime-effect builders",
          "description": "First verify native copy and lifetime semantics, then update ToShader, ToColorFilter, ToBlender, and ToImageFilter to pass uniforms.RawData and children.RawChildren directly while retaining the pooled native handle array and GC.KeepAlive calls. Add allocation-focused coverage and preserve the public ToData()/ToArray() copy semantics.",
          "category": "fix",
          "validated": "untested",
          "confidence": 0.84,
          "effort": "cost/m"
        },
        {
          "title": "Benchmark and document the allocation baseline",
          "description": "Add or extend a benchmark covering repeated runtime-effect construction with zero and multiple children, then use the results to prioritize the raw-buffer change and detect regressions.",
          "category": "investigation",
          "validated": "untested",
          "confidence": 0.94,
          "effort": "cost/s"
        }
      ],
      "recommendedProposal": "Reuse raw uniform and child buffers in runtime-effect builders",
      "recommendedReason": "The binding already exposes the needed internal raw-buffer pattern to SKMeshSpecification, and the issue identifies all repeated copy sites. Native ownership verification is the key safety gate before implementing the change."
    }
  },
  "output": {
    "actionability": {
      "suggestedAction": "needs-investigation",
      "confidence": 0.93,
      "reason": "The allocation sites are confirmed in current source and an internal raw-buffer pattern exists, but native copy/lifetime semantics and the planned image-filter path still need verification before a safe fix is ready.",
      "suggestedReproPlatform": "linux"
    },
    "actions": [
      {
        "type": "update-labels",
        "description": "Apply the enhancement, core SkiaSharp, allocation-performance, performance-tenet, and triaged labels.",
        "risk": "low",
        "confidence": 0.98,
        "labels": [
          "type/enhancement",
          "area/SkiaSharp",
          "tenet/performance",
          "perf/allocations",
          "triage/triaged"
        ]
      }
    ]
  }
}
```

</details>
