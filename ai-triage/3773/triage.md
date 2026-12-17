# Issue Triage Report — #3773

| Field | Value |
|-------|-------|
| Repository | mono/SkiaSharp |
| Analyzed | 2026-12-08T04:19:50.716322Z |
| Type | type/enhancement (0.99 (99%)) |
| Area | area/SkiaSharp (0.99 (99%)) |
| Suggested action | ready-to-fix (0.94 (94%)) |

**Issue Summary:** Requests SkiaSharp bindings for Skia's gradient interpolation controls so linear, radial, sweep, and two-point conical gradients can interpolate colors in CSS Color 4 spaces such as OKLab, OKLCH, Lab, linear sRGB, HSL, and HWB.

**Analysis:** The requested interpolation feature is not exposed by the current SkiaSharp binding. SKShader currently forwards the existing gradient constructors for packed colors and SKColorF plus an optional destination color space, but no interpolation struct, color-space enum, hue-method enum, or interpolation-aware native entry points are present. Implementing this requires coordinated C API additions, regenerated P/Invoke declarations, managed overloads for all four gradient families, tests, and the proposed gallery update.

**Recommendations:** **ready-to-fix** — The enhancement is clearly specified, the current source confirms the API gap, and draft #3775 plus its companion native change provide a concrete implementation path.

---

## Classification

| Field | Value |
|-------|-------|
| Type | type/enhancement |
| Area | area/SkiaSharp |
| Platforms | — |
| Backends | — |
| Tenets | tenet/compatibility |
| Perf | — |
| Partner | — |
| Current labels | type/enhancement, upgrading/4.x, cost/m, priority/1 |

## Evidence

### Reproduction

**Related issues:** #3680

**Repository links:**
- https://github.com/mono/SkiaSharp/pull/3775 — Open draft PR implementing the requested managed API surface; it identifies companion mono/skia#201 as required for the native C API changes.

## Analysis

### Technical Summary

The requested interpolation feature is not exposed by the current SkiaSharp binding. SKShader currently forwards the existing gradient constructors for packed colors and SKColorF plus an optional destination color space, but no interpolation struct, color-space enum, hue-method enum, or interpolation-aware native entry points are present. Implementing this requires coordinated C API additions, regenerated P/Invoke declarations, managed overloads for all four gradient families, tests, and the proposed gallery update.

### Rationale

This is an enhancement to existing gradient APIs rather than a defect report: the issue asks for new configurable color interpolation behavior and provides a concrete upstream API and scope. The source confirms the gap across all four requested gradient constructors. The open draft #3775 provides a clear implementation path, while its noted companion native PR means the issue should remain open until the native and managed changes are validated and merged.

### Key Signals

- "SkiaSharp gradient shaders currently interpolate colors in the destination color space" — **issue body** (The request targets a limitation in existing gradient behavior, not a crash or incorrect API invocation.)
- "New SKGradientInterpolationColorSpace, SKGradientInterpolationHueMethod, and SKGradientInterpolation types plus overloads for four gradient constructors" — **issue body** (The requested work is a scoped public API enhancement.)
- "Open draft #3775 says the companion mono/skia#201 C API changes must merge first" — **pull request #3775** (Implementation is underway but not complete or shipped.)

### Code Investigation

| File | Lines | Relevance | Finding |
|------|-------|-----------|---------|
| `binding/SkiaSharp/SKShader.cs` | 539-649 | direct | Linear gradients expose packed-color and SKColorF/color-space overloads, but no interpolation parameter or interpolation-specific constructor path. |
| `binding/SkiaSharp/SKShader.cs` | 658-749 | direct | Radial gradients have the same existing color and color-space overload pattern without gradient interpolation controls. |
| `binding/SkiaSharp/SKShader.cs` | 771-927 | direct | Sweep gradients support tile mode, angular range, and optional color space, but not hue method or interpolation color space selection. |
| `binding/SkiaSharp/SKShader.cs` | 953-1054 | direct | Two-point conical gradients likewise lack interpolation-aware overloads. |
| `binding/SkiaSharp/Generated/SkiaApi_include_c_sk_shader_h.generated.cs` | 116-313 | related | Generated P/Invoke declarations contain only the existing gradient native entry points, confirming that interpolation-aware C API declarations are not yet available in this checkout. |
| `tests/Tests/SkiaSharp/SKShaderTest.cs` | 1-150 | related | Existing shader tests cover current gradient construction, color-space overloads, positions, and invalid position counts, but no interpolation API tests. |
| `samples/Gallery/Shared/Samples/GradientSample.cs` | 1-105 | related | The gallery demonstrates four gradient types and tile modes but has no interpolation color-space control. |

### Workarounds

- Use the existing SKShader gradient overloads, which continue to provide destination/color-space interpolation for current applications.
- Applications needing perceptual interpolation before the new API ships can precompute additional color stops externally and pass those stops to the existing gradient overloads, with output and gamut behavior depending on the application's color-conversion implementation.

### Next Questions

- Confirm the companion mono/skia#201 native C API change and generated bindings are available before merging the managed PR.
- Verify all four gradient types and the 11 color-space values across supported native platforms, including default and premultiplied-alpha behavior.
- Confirm whether ReadOnlySpan overloads should be included in this issue or tracked separately as proposed by #3775.

### Resolution Proposals

**Hypothesis:** The capability is available in the targeted upstream Skia milestone but is absent from SkiaSharp because the C API shim and managed bindings have not yet been added.

1. **Complete the coordinated native and managed API implementation** — fix, confidence 0.95 (95%), cost/m, validated=untested
   - Merge the companion mono/skia C API work, regenerate P/Invoke bindings, complete the four SKShader overload families and interpolation types, add coverage for enum values, hue methods, premultiplication, invalid inputs, and perceptual output, then update the gallery sample.
2. **Precompute color stops as an interim workaround** — workaround, confidence 0.72 (72%), cost/m, validated=untested
   - For applications that cannot wait for the binding, perform color interpolation in application code and provide a denser set of generated stops to the existing gradient APIs; this is an approximation and requires application-owned color-space and gamut handling.

**Recommended proposal:** Complete the coordinated native and managed API implementation

**Why:** The requested upstream capability and managed API shape are already defined, and an open draft PR covers the implementation; completion and cross-platform validation are more appropriate than a separate design investigation.

## Recommendations

### Actionability

| Field | Value |
|-------|-------|
| Suggested action | ready-to-fix |
| Confidence | 0.94 (94%) |
| Reason | The enhancement is clearly specified, the current source confirms the API gap, and draft #3775 plus its companion native change provide a concrete implementation path. |
| Suggested repro platform | linux |

### Automatable Actions

| Type | Risk | Confidence | Description | Details |
|------|------|------------|-------------|---------|
| update-labels | low | 0.99 (99%) | Apply the classified enhancement, SkiaSharp area, compatibility, and triaged labels. | labels=type/enhancement, area/SkiaSharp, tenet/compatibility, triage/triaged |

<details>
<summary>Raw JSON</summary>

```json
{
  "meta": {
    "schemaVersion": "1.0",
    "number": 3773,
    "repo": "mono/SkiaSharp",
    "analyzedAt": "2026-12-08T04:19:50.716322Z",
    "currentLabels": [
      "type/enhancement",
      "upgrading/4.x",
      "cost/m",
      "priority/1"
    ]
  },
  "summary": "Requests SkiaSharp bindings for Skia's gradient interpolation controls so linear, radial, sweep, and two-point conical gradients can interpolate colors in CSS Color 4 spaces such as OKLab, OKLCH, Lab, linear sRGB, HSL, and HWB.",
  "classification": {
    "type": {
      "value": "type/enhancement",
      "confidence": 0.99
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
      "relatedIssues": [
        3680
      ],
      "repoLinks": [
        {
          "url": "https://github.com/mono/SkiaSharp/pull/3775",
          "description": "Open draft PR implementing the requested managed API surface; it identifies companion mono/skia#201 as required for the native C API changes."
        }
      ]
    }
  },
  "analysis": {
    "summary": "The requested interpolation feature is not exposed by the current SkiaSharp binding. SKShader currently forwards the existing gradient constructors for packed colors and SKColorF plus an optional destination color space, but no interpolation struct, color-space enum, hue-method enum, or interpolation-aware native entry points are present. Implementing this requires coordinated C API additions, regenerated P/Invoke declarations, managed overloads for all four gradient families, tests, and the proposed gallery update.",
    "rationale": "This is an enhancement to existing gradient APIs rather than a defect report: the issue asks for new configurable color interpolation behavior and provides a concrete upstream API and scope. The source confirms the gap across all four requested gradient constructors. The open draft #3775 provides a clear implementation path, while its noted companion native PR means the issue should remain open until the native and managed changes are validated and merged.",
    "keySignals": [
      {
        "text": "SkiaSharp gradient shaders currently interpolate colors in the destination color space",
        "source": "issue body",
        "interpretation": "The request targets a limitation in existing gradient behavior, not a crash or incorrect API invocation."
      },
      {
        "text": "New SKGradientInterpolationColorSpace, SKGradientInterpolationHueMethod, and SKGradientInterpolation types plus overloads for four gradient constructors",
        "source": "issue body",
        "interpretation": "The requested work is a scoped public API enhancement."
      },
      {
        "text": "Open draft #3775 says the companion mono/skia#201 C API changes must merge first",
        "source": "pull request #3775",
        "interpretation": "Implementation is underway but not complete or shipped."
      }
    ],
    "codeInvestigation": [
      {
        "file": "binding/SkiaSharp/SKShader.cs",
        "lines": "539-649",
        "finding": "Linear gradients expose packed-color and SKColorF/color-space overloads, but no interpolation parameter or interpolation-specific constructor path.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/SKShader.cs",
        "lines": "658-749",
        "finding": "Radial gradients have the same existing color and color-space overload pattern without gradient interpolation controls.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/SKShader.cs",
        "lines": "771-927",
        "finding": "Sweep gradients support tile mode, angular range, and optional color space, but not hue method or interpolation color space selection.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/SKShader.cs",
        "lines": "953-1054",
        "finding": "Two-point conical gradients likewise lack interpolation-aware overloads.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/Generated/SkiaApi_include_c_sk_shader_h.generated.cs",
        "lines": "116-313",
        "finding": "Generated P/Invoke declarations contain only the existing gradient native entry points, confirming that interpolation-aware C API declarations are not yet available in this checkout.",
        "relevance": "related"
      },
      {
        "file": "tests/Tests/SkiaSharp/SKShaderTest.cs",
        "lines": "1-150",
        "finding": "Existing shader tests cover current gradient construction, color-space overloads, positions, and invalid position counts, but no interpolation API tests.",
        "relevance": "related"
      },
      {
        "file": "samples/Gallery/Shared/Samples/GradientSample.cs",
        "lines": "1-105",
        "finding": "The gallery demonstrates four gradient types and tile modes but has no interpolation color-space control.",
        "relevance": "related"
      }
    ],
    "workarounds": [
      "Use the existing SKShader gradient overloads, which continue to provide destination/color-space interpolation for current applications.",
      "Applications needing perceptual interpolation before the new API ships can precompute additional color stops externally and pass those stops to the existing gradient overloads, with output and gamut behavior depending on the application's color-conversion implementation."
    ],
    "nextQuestions": [
      "Confirm the companion mono/skia#201 native C API change and generated bindings are available before merging the managed PR.",
      "Verify all four gradient types and the 11 color-space values across supported native platforms, including default and premultiplied-alpha behavior.",
      "Confirm whether ReadOnlySpan overloads should be included in this issue or tracked separately as proposed by #3775."
    ],
    "resolution": {
      "hypothesis": "The capability is available in the targeted upstream Skia milestone but is absent from SkiaSharp because the C API shim and managed bindings have not yet been added.",
      "proposals": [
        {
          "title": "Complete the coordinated native and managed API implementation",
          "description": "Merge the companion mono/skia C API work, regenerate P/Invoke bindings, complete the four SKShader overload families and interpolation types, add coverage for enum values, hue methods, premultiplication, invalid inputs, and perceptual output, then update the gallery sample.",
          "category": "fix",
          "validated": "untested",
          "confidence": 0.95,
          "effort": "cost/m"
        },
        {
          "title": "Precompute color stops as an interim workaround",
          "description": "For applications that cannot wait for the binding, perform color interpolation in application code and provide a denser set of generated stops to the existing gradient APIs; this is an approximation and requires application-owned color-space and gamut handling.",
          "category": "workaround",
          "validated": "untested",
          "confidence": 0.72,
          "effort": "cost/m"
        }
      ],
      "recommendedProposal": "Complete the coordinated native and managed API implementation",
      "recommendedReason": "The requested upstream capability and managed API shape are already defined, and an open draft PR covers the implementation; completion and cross-platform validation are more appropriate than a separate design investigation."
    }
  },
  "output": {
    "actionability": {
      "suggestedAction": "ready-to-fix",
      "confidence": 0.94,
      "reason": "The enhancement is clearly specified, the current source confirms the API gap, and draft #3775 plus its companion native change provide a concrete implementation path.",
      "suggestedReproPlatform": "linux"
    },
    "actions": [
      {
        "type": "update-labels",
        "description": "Apply the classified enhancement, SkiaSharp area, compatibility, and triaged labels.",
        "risk": "low",
        "confidence": 0.99,
        "labels": [
          "type/enhancement",
          "area/SkiaSharp",
          "tenet/compatibility",
          "triage/triaged"
        ]
      }
    ]
  }
}
```

</details>
