# Issue Triage Report — #3776

| Field | Value |
|-------|-------|
| Repository | mono/SkiaSharp |
| Analyzed | 2026-12-07T04:30:00Z |
| Type | type/feature-request (0.98 (98%)) |
| Area | area/SkiaSharp (0.99 (99%)) |
| Suggested action | ready-to-fix (0.96 (96%)) |

**Issue Summary:** The reporter requests a core SkiaSharp API that converts an SKSL runtime effect into an image filter, including child-image input and maxSampleRadius support for custom GPU image-processing effects.

**Analysis:** This is a missing core API rather than a runtime defect. SKRuntimeEffect currently has ToShader, ToColorFilter, and ToBlender conversion paths, while SKImageFilter exposes built-in filter factories but no runtime-effect image-filter path. Implementing the request requires the C API shim and regenerated interop in addition to C# wrappers and tests; open PR #3778 documents that implementation path.

**Recommendations:** **ready-to-fix** — The feature gap is confirmed in source and an implementation PR plus companion native C API PR provide a concrete path to completion.

---

## Classification

| Field | Value |
|-------|-------|
| Type | type/feature-request |
| Area | area/SkiaSharp |
| Platforms | — |
| Backends | — |
| Tenets | tenet/compatibility |
| Perf | — |
| Partner | — |
| Current labels | type/enhancement, upgrading/4.x, cost/l, priority/1 |

## Evidence

### Reproduction

**Environment:** No platform or target framework is specified. The request targets Skia m98+ RuntimeShader support, with maxSampleRadius from m116.

**Related issues:** #2373, #3137, #3680

**Repository links:**
- https://github.com/mono/SkiaSharp/pull/3778 — Open implementation PR for ToImageFilter and SKRuntimeImageFilterBuilder.
- https://github.com/mono/skia/pull/202 — Open companion C API PR for runtime image-filter functions.

**Code snippets:**

```csharp
SKImageFilter.CreateRuntimeShader(SKRuntimeShaderBuilder builder, string childShaderName, SKImageFilter? input = null)
```

```csharp
SKImageFilter.CreateRuntimeShader(SKRuntimeShaderBuilder builder, float maxSampleRadius, string childShaderName, SKImageFilter? input = null)
```

### Version Analysis

| Field | Value |
|-------|-------|
| Mentioned versions | Skia m98, Skia m116 |
| Worked in | — |
| Broke in | — |
| Current relevance | likely |
| Relevance reason | The current checkout still exposes runtime shader, color-filter, and blender conversions but no image-filter conversion; the requested API is not present in the source examined. |

### Fix Status

| Field | Value |
|-------|-------|
| Likely fixed | False |
| Confidence | 0.99 (99%) |
| Reason | The requested implementation is represented by open PR #3778 and companion mono/skia PR #202, so it has not shipped in the current source tree. |
| Related PRs | #3778 |
| Related commits | — |
| Fixed in version | — |

## Analysis

### Technical Summary

This is a missing core API rather than a runtime defect. SKRuntimeEffect currently has ToShader, ToColorFilter, and ToBlender conversion paths, while SKImageFilter exposes built-in filter factories but no runtime-effect image-filter path. Implementing the request requires the C API shim and regenerated interop in addition to C# wrappers and tests; open PR #3778 documents that implementation path.

### Rationale

The issue explicitly requests new public functionality and provides a concrete API shape and upstream references, so it is a feature request in area/SkiaSharp. The feature improves parity with upstream Skia and enables custom image-processing filters, making compatibility the relevant tenet. No platform or backend is singled out. The source confirms the API is absent, while open PR #3778 and mono/skia#202 provide a clear implementation path, so the issue is ready to fix rather than needing reproduction.

### Key Signals

- "SkImageFilters::RuntimeShader allows custom SkSL programs to receive the filtered image as a child shader input." — **issue body** (The requested capability is new image-filter functionality, not a report of incorrect existing behavior.)
- "SKRuntimeEffect currently exposes ToShader, ToColorFilter, and ToBlender conversion methods, but no ToImageFilter method." — **binding/SkiaSharp/SKRuntimeEffect.cs:166-287** (The requested managed API is absent from the current source.)
- "SKImageFilter begins with built-in filter factories and has no CreateRuntimeShader factory in the current source." — **binding/SkiaSharp/SKImageFilter.cs:1-30** (The gap is in the core SKImageFilter binding surface.)
- "PR #3778 states that it fixes #3776 and adds C# builders, C API functions, tests, and samples." — **mono/SkiaSharp#3778** (A concrete implementation exists but remains open, so the issue is not yet fixed in the checked-out tree.)

### Code Investigation

| File | Lines | Relevance | Finding |
|------|-------|-----------|---------|
| `binding/SkiaSharp/SKRuntimeEffect.cs` | 166-208 | direct | SKRuntimeEffect implements ToShader overloads and marshals uniforms and child effects through the existing C API, but there is no ToImageFilter conversion path. |
| `binding/SkiaSharp/SKRuntimeEffect.cs` | 211-287 | related | The neighboring ToColorFilter and ToBlender paths establish the wrapper pattern that a ToImageFilter API would follow. |
| `binding/SkiaSharp/SKImageFilter.cs` | 1-30 | direct | SKImageFilter is the core wrapper for image-filter objects and starts with existing matrix and other built-in factories; no runtime shader factory is defined. |
| `tests/Tests/SkiaSharp/SKRuntimeEffectTest.cs` | 1261-1290 | related | Runtime shader tests cover building and drawing SKShader instances, but the current test helper has no image-filter coverage. |

### Workarounds

- Use SKImageFilter's existing built-in factories and compose them when the desired effect can be expressed with supported operations.
- Build the runtime effect as an SKShader for direct drawing, but this does not provide the requested filtered-input child semantics.

### Next Questions

- Confirm the final public API naming and overload set against the upstream Skia version shipped by the target release.
- Verify native C API and generated bindings are landed together with the managed wrappers and regression tests.

### Resolution Proposals

**Hypothesis:** The capability is absent because the current binding surface has not yet wrapped SkImageFilters::RuntimeShader and its C API bridge.

1. **Land the existing runtime image-filter binding** — fix, confidence 0.98 (98%), cost/l
   - Merge the C API, regenerated interop, SKRuntimeEffect conversion methods, SKRuntimeImageFilterBuilder, tests, and samples from the open implementation PR after review.
2. **Use composed built-in filters** — alternative, confidence 0.90 (90%), cost/s
   - For effects expressible with existing primitives, compose SKImageFilter factories as an interim alternative; this cannot replace arbitrary SkSL child-image processing.

**Recommended proposal:** Land the existing runtime image-filter binding

**Why:** The requested API is clearly specified, absent from the current source, and already implemented across the required native, binding, test, and sample layers in an open PR.

## Recommendations

### Actionability

| Field | Value |
|-------|-------|
| Suggested action | ready-to-fix |
| Confidence | 0.96 (96%) |
| Reason | The feature gap is confirmed in source and an implementation PR plus companion native C API PR provide a concrete path to completion. |
| Suggested repro platform | linux |

### Automatable Actions

| Type | Risk | Confidence | Description | Details |
|------|------|------------|-------------|---------|
| update-labels | low | 0.99 (99%) | Apply feature-request, core SkiaSharp, compatibility, and triaged labels. | labels=type/feature-request, area/SkiaSharp, tenet/compatibility, triage/triaged |
| link-related | low | 0.96 (96%) | Link the earlier related RuntimeShader requests that were completed under the API evaluation tracker. | linkedIssue=#2373 |
| link-related | low | 0.96 (96%) | Link the earlier related RuntimeShader feature request. | linkedIssue=#3137 |

<details>
<summary>Raw JSON</summary>

```json
{
  "meta": {
    "schemaVersion": "1.0",
    "number": 3776,
    "repo": "mono/SkiaSharp",
    "analyzedAt": "2026-12-07T04:30:00Z",
    "currentLabels": [
      "type/enhancement",
      "upgrading/4.x",
      "cost/l",
      "priority/1"
    ]
  },
  "summary": "The reporter requests a core SkiaSharp API that converts an SKSL runtime effect into an image filter, including child-image input and maxSampleRadius support for custom GPU image-processing effects.",
  "classification": {
    "type": {
      "value": "type/feature-request",
      "confidence": 0.98
    },
    "area": {
      "value": "area/SkiaSharp",
      "confidence": 0.99
    },
    "tenets": [
      "tenet/compatibility"
    ]
  },
  "evidence": {
    "reproEvidence": {
      "codeSnippets": [
        "SKImageFilter.CreateRuntimeShader(SKRuntimeShaderBuilder builder, string childShaderName, SKImageFilter? input = null)",
        "SKImageFilter.CreateRuntimeShader(SKRuntimeShaderBuilder builder, float maxSampleRadius, string childShaderName, SKImageFilter? input = null)"
      ],
      "environmentDetails": "No platform or target framework is specified. The request targets Skia m98+ RuntimeShader support, with maxSampleRadius from m116.",
      "relatedIssues": [
        2373,
        3137,
        3680
      ],
      "repoLinks": [
        {
          "url": "https://github.com/mono/SkiaSharp/pull/3778",
          "description": "Open implementation PR for ToImageFilter and SKRuntimeImageFilterBuilder."
        },
        {
          "url": "https://github.com/mono/skia/pull/202",
          "description": "Open companion C API PR for runtime image-filter functions."
        }
      ]
    },
    "versionAnalysis": {
      "mentionedVersions": [
        "Skia m98",
        "Skia m116"
      ],
      "currentRelevance": "likely",
      "relevanceReason": "The current checkout still exposes runtime shader, color-filter, and blender conversions but no image-filter conversion; the requested API is not present in the source examined."
    },
    "fixStatus": {
      "likelyFixed": false,
      "confidence": 0.99,
      "reason": "The requested implementation is represented by open PR #3778 and companion mono/skia PR #202, so it has not shipped in the current source tree.",
      "relatedPRs": [
        3778
      ]
    }
  },
  "analysis": {
    "summary": "This is a missing core API rather than a runtime defect. SKRuntimeEffect currently has ToShader, ToColorFilter, and ToBlender conversion paths, while SKImageFilter exposes built-in filter factories but no runtime-effect image-filter path. Implementing the request requires the C API shim and regenerated interop in addition to C# wrappers and tests; open PR #3778 documents that implementation path.",
    "rationale": "The issue explicitly requests new public functionality and provides a concrete API shape and upstream references, so it is a feature request in area/SkiaSharp. The feature improves parity with upstream Skia and enables custom image-processing filters, making compatibility the relevant tenet. No platform or backend is singled out. The source confirms the API is absent, while open PR #3778 and mono/skia#202 provide a clear implementation path, so the issue is ready to fix rather than needing reproduction.",
    "keySignals": [
      {
        "text": "SkImageFilters::RuntimeShader allows custom SkSL programs to receive the filtered image as a child shader input.",
        "source": "issue body",
        "interpretation": "The requested capability is new image-filter functionality, not a report of incorrect existing behavior."
      },
      {
        "text": "SKRuntimeEffect currently exposes ToShader, ToColorFilter, and ToBlender conversion methods, but no ToImageFilter method.",
        "source": "binding/SkiaSharp/SKRuntimeEffect.cs:166-287",
        "interpretation": "The requested managed API is absent from the current source."
      },
      {
        "text": "SKImageFilter begins with built-in filter factories and has no CreateRuntimeShader factory in the current source.",
        "source": "binding/SkiaSharp/SKImageFilter.cs:1-30",
        "interpretation": "The gap is in the core SKImageFilter binding surface."
      },
      {
        "text": "PR #3778 states that it fixes #3776 and adds C# builders, C API functions, tests, and samples.",
        "source": "mono/SkiaSharp#3778",
        "interpretation": "A concrete implementation exists but remains open, so the issue is not yet fixed in the checked-out tree."
      }
    ],
    "codeInvestigation": [
      {
        "file": "binding/SkiaSharp/SKRuntimeEffect.cs",
        "lines": "166-208",
        "finding": "SKRuntimeEffect implements ToShader overloads and marshals uniforms and child effects through the existing C API, but there is no ToImageFilter conversion path.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/SKRuntimeEffect.cs",
        "lines": "211-287",
        "finding": "The neighboring ToColorFilter and ToBlender paths establish the wrapper pattern that a ToImageFilter API would follow.",
        "relevance": "related"
      },
      {
        "file": "binding/SkiaSharp/SKImageFilter.cs",
        "lines": "1-30",
        "finding": "SKImageFilter is the core wrapper for image-filter objects and starts with existing matrix and other built-in factories; no runtime shader factory is defined.",
        "relevance": "direct"
      },
      {
        "file": "tests/Tests/SkiaSharp/SKRuntimeEffectTest.cs",
        "lines": "1261-1290",
        "finding": "Runtime shader tests cover building and drawing SKShader instances, but the current test helper has no image-filter coverage.",
        "relevance": "related"
      }
    ],
    "workarounds": [
      "Use SKImageFilter's existing built-in factories and compose them when the desired effect can be expressed with supported operations.",
      "Build the runtime effect as an SKShader for direct drawing, but this does not provide the requested filtered-input child semantics."
    ],
    "nextQuestions": [
      "Confirm the final public API naming and overload set against the upstream Skia version shipped by the target release.",
      "Verify native C API and generated bindings are landed together with the managed wrappers and regression tests."
    ],
    "resolution": {
      "hypothesis": "The capability is absent because the current binding surface has not yet wrapped SkImageFilters::RuntimeShader and its C API bridge.",
      "proposals": [
        {
          "title": "Land the existing runtime image-filter binding",
          "description": "Merge the C API, regenerated interop, SKRuntimeEffect conversion methods, SKRuntimeImageFilterBuilder, tests, and samples from the open implementation PR after review.",
          "category": "fix",
          "confidence": 0.98,
          "effort": "cost/l"
        },
        {
          "title": "Use composed built-in filters",
          "description": "For effects expressible with existing primitives, compose SKImageFilter factories as an interim alternative; this cannot replace arbitrary SkSL child-image processing.",
          "category": "alternative",
          "confidence": 0.9,
          "effort": "cost/s"
        }
      ],
      "recommendedProposal": "Land the existing runtime image-filter binding",
      "recommendedReason": "The requested API is clearly specified, absent from the current source, and already implemented across the required native, binding, test, and sample layers in an open PR."
    }
  },
  "output": {
    "actionability": {
      "suggestedAction": "ready-to-fix",
      "confidence": 0.96,
      "reason": "The feature gap is confirmed in source and an implementation PR plus companion native C API PR provide a concrete path to completion.",
      "suggestedReproPlatform": "linux"
    },
    "actions": [
      {
        "type": "update-labels",
        "description": "Apply feature-request, core SkiaSharp, compatibility, and triaged labels.",
        "risk": "low",
        "confidence": 0.99,
        "labels": [
          "type/feature-request",
          "area/SkiaSharp",
          "tenet/compatibility",
          "triage/triaged"
        ]
      },
      {
        "type": "link-related",
        "description": "Link the earlier related RuntimeShader requests that were completed under the API evaluation tracker.",
        "risk": "low",
        "confidence": 0.96,
        "linkedIssue": 2373
      },
      {
        "type": "link-related",
        "description": "Link the earlier related RuntimeShader feature request.",
        "risk": "low",
        "confidence": 0.96,
        "linkedIssue": 3137
      }
    ]
  }
}
```

</details>
