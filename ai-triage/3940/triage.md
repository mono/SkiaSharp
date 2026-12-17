# Issue Triage Report — #3940

| Field | Value |
|-------|-------|
| Repository | mono/SkiaSharp |
| Analyzed | 2026-11-29T04:19:02Z |
| Type | type/feature-request (0.98 (98%)) |
| Area | area/SkiaSharp (0.98 (98%)) |
| Suggested action | needs-investigation (0.88 (88%)) |

**Issue Summary:** The issue requests a new SKCubicMap readonly struct for CSS-compatible cubic Bézier easing, implemented in managed C# for SkiaSharp 4 inclusion.

**Analysis:** SkiaSharp currently has no SKCubicMap type or cubic-bezier easing implementation. The requested functionality fits the existing managed value-type math pattern used by SKMatrix and the existing SKPoint coordinate type, while SKPath already exposes cubic curve primitives. The implementation path is consequently a new public C# API with tests and API documentation; no native binding is required for the proposed design.

**Recommendations:** **needs-investigation** — The API gap and managed implementation path are clear, but maintainers should confirm semantics, public API shape, test coverage, and v4 priority before implementation.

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
| Current labels | type/feature-request, upgrading/4.x, cost/xs, priority/2 |

## Evidence

### Reproduction

**Environment:** No platform or target framework is specified. The request is part of #3680 and targets v4 inclusion.

**Related issues:** #3680, #813

**Code snippets:**

```csharp
public readonly struct SKCubicMap { public SKCubicMap(SKPoint p1, SKPoint p2); public float ComputeYFromX(float x); public SKPoint ComputeFromT(float t); }
```

## Analysis

### Technical Summary

SkiaSharp currently has no SKCubicMap type or cubic-bezier easing implementation. The requested functionality fits the existing managed value-type math pattern used by SKMatrix and the existing SKPoint coordinate type, while SKPath already exposes cubic curve primitives. The implementation path is consequently a new public C# API with tests and API documentation; no native binding is required for the proposed design.

### Rationale

The issue asks for a new API rather than reporting broken behavior, and explicitly identifies the missing C# surface and a feasible managed implementation. It belongs to the core SkiaSharp area because the proposed type is a public value type alongside SKMatrix and SKPoint. It is not platform- or backend-specific. The existing cubic path API is related but does not provide parametric easing, so this is not a duplicate of the older drawing question in #813.

### Key Signals

- "SkCubicMap is present in the described C++ API, but the C API and C# layers are not wrapped." — **issue body** (This is a missing API surface with an explicit upstream precedent, not a bug in an existing API.)
- "The proposed implementation is pure C# and is compared to SKMatrix math." — **issue body** (The request can avoid native work and should follow existing managed math/value-type conventions.)
- "SKMatrix exposes managed construction and math methods, SKPoint is the existing coordinate value type, and SKPath exposes CubicTo." — **code investigation** (The repository already has compatible API patterns and related curve primitives, but no easing-map type.)
- "The issue is part of #3680, whose stated purpose is evaluating and wrapping new Skia APIs for v4." — **issue body and #3680** (The request is in an active release-planning context and should remain open for prioritization.)

### Code Investigation

| File | Lines | Relevance | Finding |
|------|-------|-----------|---------|
| `binding/SkiaSharp/SKMatrix.cs` | 151-302 | direct | SKMatrix provides public managed constructors and transformation math using System.Math without native calls. |
| `binding/SkiaSharp/MathTypes.cs` | 10-75 | direct | SKPoint is an existing public coordinate value type with float components, constructors, and managed math helpers suitable for the proposed control-point and result API. |
| `binding/SkiaSharp/SKPath.cs` | 965-988 | related | SKPath exposes CubicTo overloads for drawing cubic Bézier geometry, but no API maps an input x or t parameter to an eased y value. |

### Workarounds

- Users can implement cubic Bézier easing in application code or use an animation/easing library until SKCubicMap is available.
- SKPath.CubicTo can construct cubic geometry, but it does not replace the requested x-to-y easing calculation.

### Next Questions

- Confirm whether the public API should match the upstream SkCubicMap naming and endpoint/control-point semantics exactly.
- Add numerical tests covering endpoint values, monotonic x control points, Newton-Raphson convergence, and out-of-range inputs.
- Decide whether the type should be added to the core managed API without a C API shim, as proposed.

### Resolution Proposals

**Hypothesis:** The requested capability is absent from the managed SkiaSharp API even though equivalent cubic-map functionality exists upstream and can be implemented without native interop.

1. **Add managed SKCubicMap API** — fix, confidence 0.86 (86%), cost/xs, validated=untested
   - Implement the proposed readonly value type in binding/SkiaSharp using the upstream cubic-map semantics, add XML documentation and numerical regression tests, and include it in the v4 API review. No C API or native rebuild is needed if the managed implementation remains authoritative.
2. **Keep the API in an external easing library** — alternative, confidence 0.52 (52%), cost/xs, validated=untested
   - Do not add a SkiaSharp API; document or recommend an application-level easing implementation/library if maintainers decide this convenience type is outside the core graphics scope.

**Recommended proposal:** Add managed SKCubicMap API

**Why:** The requested type has a clear upstream analogue, matches existing managed math conventions, and is small enough to add without native ABI or packaging work; numerical tests can bound the implementation risk.

## Recommendations

### Actionability

| Field | Value |
|-------|-------|
| Suggested action | needs-investigation |
| Confidence | 0.88 (88%) |
| Reason | The API gap and managed implementation path are clear, but maintainers should confirm semantics, public API shape, test coverage, and v4 priority before implementation. |
| Suggested repro platform | linux |

### Automatable Actions

| Type | Risk | Confidence | Description | Details |
|------|------|------------|-------------|---------|
| update-labels | low | 0.98 (98%) | Apply feature-request, core SkiaSharp, compatibility, and triaged labels. | labels=type/feature-request, area/SkiaSharp, tenet/compatibility, triage/triaged |
| add-comment | medium | 0.88 (88%) | Post the triage finding that the API is absent, fits existing managed math patterns, and needs API-semantic and priority confirmation. | — |

**Comment draft for `add-comment`:**

```markdown
The requested API is not currently exposed. Existing SKMatrix managed math and SKPoint value-type patterns make a pure C# SKCubicMap implementation plausible without native work. Before implementation, please confirm the upstream endpoint/control-point semantics and the proposed public API shape; numerical tests should cover convergence and boundary behavior.
```

<details>
<summary>Raw JSON</summary>

```json
{
  "meta": {
    "schemaVersion": "1.0",
    "number": 3940,
    "repo": "mono/SkiaSharp",
    "analyzedAt": "2026-11-29T04:19:02Z",
    "currentLabels": [
      "type/feature-request",
      "upgrading/4.x",
      "cost/xs",
      "priority/2"
    ]
  },
  "summary": "The issue requests a new SKCubicMap readonly struct for CSS-compatible cubic Bézier easing, implemented in managed C# for SkiaSharp 4 inclusion.",
  "classification": {
    "type": {
      "value": "type/feature-request",
      "confidence": 0.98
    },
    "area": {
      "value": "area/SkiaSharp",
      "confidence": 0.98
    },
    "tenets": [
      "tenet/compatibility"
    ]
  },
  "evidence": {
    "reproEvidence": {
      "codeSnippets": [
        "public readonly struct SKCubicMap { public SKCubicMap(SKPoint p1, SKPoint p2); public float ComputeYFromX(float x); public SKPoint ComputeFromT(float t); }"
      ],
      "environmentDetails": "No platform or target framework is specified. The request is part of #3680 and targets v4 inclusion.",
      "relatedIssues": [
        3680,
        813
      ]
    }
  },
  "analysis": {
    "summary": "SkiaSharp currently has no SKCubicMap type or cubic-bezier easing implementation. The requested functionality fits the existing managed value-type math pattern used by SKMatrix and the existing SKPoint coordinate type, while SKPath already exposes cubic curve primitives. The implementation path is consequently a new public C# API with tests and API documentation; no native binding is required for the proposed design.",
    "rationale": "The issue asks for a new API rather than reporting broken behavior, and explicitly identifies the missing C# surface and a feasible managed implementation. It belongs to the core SkiaSharp area because the proposed type is a public value type alongside SKMatrix and SKPoint. It is not platform- or backend-specific. The existing cubic path API is related but does not provide parametric easing, so this is not a duplicate of the older drawing question in #813.",
    "keySignals": [
      {
        "text": "SkCubicMap is present in the described C++ API, but the C API and C# layers are not wrapped.",
        "source": "issue body",
        "interpretation": "This is a missing API surface with an explicit upstream precedent, not a bug in an existing API."
      },
      {
        "text": "The proposed implementation is pure C# and is compared to SKMatrix math.",
        "source": "issue body",
        "interpretation": "The request can avoid native work and should follow existing managed math/value-type conventions."
      },
      {
        "text": "SKMatrix exposes managed construction and math methods, SKPoint is the existing coordinate value type, and SKPath exposes CubicTo.",
        "source": "code investigation",
        "interpretation": "The repository already has compatible API patterns and related curve primitives, but no easing-map type."
      },
      {
        "text": "The issue is part of #3680, whose stated purpose is evaluating and wrapping new Skia APIs for v4.",
        "source": "issue body and #3680",
        "interpretation": "The request is in an active release-planning context and should remain open for prioritization."
      }
    ],
    "codeInvestigation": [
      {
        "file": "binding/SkiaSharp/SKMatrix.cs",
        "lines": "151-302",
        "finding": "SKMatrix provides public managed constructors and transformation math using System.Math without native calls.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/MathTypes.cs",
        "lines": "10-75",
        "finding": "SKPoint is an existing public coordinate value type with float components, constructors, and managed math helpers suitable for the proposed control-point and result API.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/SKPath.cs",
        "lines": "965-988",
        "finding": "SKPath exposes CubicTo overloads for drawing cubic Bézier geometry, but no API maps an input x or t parameter to an eased y value.",
        "relevance": "related"
      }
    ],
    "workarounds": [
      "Users can implement cubic Bézier easing in application code or use an animation/easing library until SKCubicMap is available.",
      "SKPath.CubicTo can construct cubic geometry, but it does not replace the requested x-to-y easing calculation."
    ],
    "nextQuestions": [
      "Confirm whether the public API should match the upstream SkCubicMap naming and endpoint/control-point semantics exactly.",
      "Add numerical tests covering endpoint values, monotonic x control points, Newton-Raphson convergence, and out-of-range inputs.",
      "Decide whether the type should be added to the core managed API without a C API shim, as proposed."
    ],
    "resolution": {
      "hypothesis": "The requested capability is absent from the managed SkiaSharp API even though equivalent cubic-map functionality exists upstream and can be implemented without native interop.",
      "proposals": [
        {
          "title": "Add managed SKCubicMap API",
          "description": "Implement the proposed readonly value type in binding/SkiaSharp using the upstream cubic-map semantics, add XML documentation and numerical regression tests, and include it in the v4 API review. No C API or native rebuild is needed if the managed implementation remains authoritative.",
          "category": "fix",
          "validated": "untested",
          "confidence": 0.86,
          "effort": "cost/xs"
        },
        {
          "title": "Keep the API in an external easing library",
          "description": "Do not add a SkiaSharp API; document or recommend an application-level easing implementation/library if maintainers decide this convenience type is outside the core graphics scope.",
          "category": "alternative",
          "validated": "untested",
          "confidence": 0.52,
          "effort": "cost/xs"
        }
      ],
      "recommendedProposal": "Add managed SKCubicMap API",
      "recommendedReason": "The requested type has a clear upstream analogue, matches existing managed math conventions, and is small enough to add without native ABI or packaging work; numerical tests can bound the implementation risk."
    }
  },
  "output": {
    "actionability": {
      "suggestedAction": "needs-investigation",
      "confidence": 0.88,
      "reason": "The API gap and managed implementation path are clear, but maintainers should confirm semantics, public API shape, test coverage, and v4 priority before implementation.",
      "suggestedReproPlatform": "linux"
    },
    "actions": [
      {
        "type": "update-labels",
        "description": "Apply feature-request, core SkiaSharp, compatibility, and triaged labels.",
        "risk": "low",
        "confidence": 0.98,
        "labels": [
          "type/feature-request",
          "area/SkiaSharp",
          "tenet/compatibility",
          "triage/triaged"
        ]
      },
      {
        "type": "add-comment",
        "description": "Post the triage finding that the API is absent, fits existing managed math patterns, and needs API-semantic and priority confirmation.",
        "risk": "medium",
        "confidence": 0.88,
        "comment": "The requested API is not currently exposed. Existing SKMatrix managed math and SKPoint value-type patterns make a pure C# SKCubicMap implementation plausible without native work. Before implementation, please confirm the upstream endpoint/control-point semantics and the proposed public API shape; numerical tests should cover convergence and boundary behavior."
      }
    ]
  }
}
```

</details>
