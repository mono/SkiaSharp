# Issue Triage Report — #5895

| Field | Value |
|-------|-------|
| Repository | mono/SkiaSharp |
| Analyzed | 2026-12-02T04:30:00Z |
| Type | type/bug (0.98 (98%)) |
| Area | area/libSkiaSharp.native (0.94 (94%)) |
| Suggested action | needs-investigation (0.94 (94%)) |

**Issue Summary:** Reporter measures roughly 2x slower CPU rasterization for a large per-vertex-colored DrawVertices mesh on Linux x64 beginning with SkiaSharp 3.119, while 3.116.1 is fast and Windows x64 changes little.

**Analysis:** The managed DrawVertices path is a thin wrapper: SKCanvas.DrawVertices validates objects and calls sk_canvas_draw_vertices, while SKVertices.CreateCopy marshals the mesh into native storage. The reported difference is in native Linux rasterization rather than managed vertex preparation, and the follow-up controlled build reports that removing -mretpoline restores performance on both Intel and AMD while preserving identical pixels. The likely fix requires optimizing or restructuring the native raster hot path to avoid expensive indirect dispatch without removing the security mitigation.

**Recommendations:** **needs-investigation** — The regression is reproducible and strongly localized to the hardened Linux native raster path, but the exact native hot path and safe optimization are not yet identified.

---

## Classification

| Field | Value |
|-------|-------|
| Type | type/bug |
| Area | area/libSkiaSharp.native |
| Platforms | os/Linux |
| Backends | backend/Raster |
| Tenets | tenet/performance, tenet/compatibility |
| Perf | perf/rendering |
| Partner | — |

## Evidence

### Reproduction

1. Create a net9.0 console app with SkiaSharp and SkiaSharp.NativeAssets.Linux at the version under test.
2. Create a 1280x720 BGRA bitmap and raster SKCanvas.
3. Build a roughly 130,000-triangle terrain mesh with per-vertex colors.
4. Draw the mesh with SKCanvas.DrawVertices and measure 100 warmed-up frames.
5. Compare 3.116.1 with 3.119.2, 3.119.4, and 4.158.0 on Linux x64 and Windows x64.

**Environment:** Intel Core i7-10700 with AVX2; Ubuntu 20.04 under WSL2 and a Debian-based Docker VM; .NET 9. Linux results are approximately 25 ms/frame on 3.116.1 versus 49-51 ms/frame on 3.119.2 and 4.158.0. Windows results change little.

**Related issues:** #4421, #4428, #3188

**Repository links:**
- https://github.com/mattleibow/skiasharp-drawvertices-repro — Runnable DrawVertices performance reproduction, Dockerfile, and CI evidence.
- https://github.com/mattleibow/skiasharp-drawvertices-repro/actions/runs/46499077181 — Controlled Intel benchmark run referenced by the reporter.
- https://github.com/mattleibow/skiasharp-drawvertices-repro/actions/runs/46499954004 — Controlled AMD benchmark run referenced by the reporter.

### Bug Signals

| Field | Value |
|-------|-------|
| Severity | medium |
| Regression claimed | True |
| Error type | performance |
| Error message | CPU raster DrawVertices takes about twice as long on Linux x64 from 3.119 onward. |
| Repro quality | complete |
| Target frameworks | net9.0 |

### Version Analysis

| Field | Value |
|-------|-------|
| Mentioned versions | 3.116.1, 3.119.2, 3.119.4, 4.158.0 |
| Worked in | 3.116.1 |
| Broke in | 3.119.2 (reported as beginning with 3.119) |
| Current relevance | likely |
| Relevance reason | The reporter states 4.158.0 remains slow and supplies a controlled mitigation comparison, so the regression is not limited to an obsolete package line. |

### Regression

| Field | Value |
|-------|-------|
| Is regression | True |
| Confidence | 0.96 (96%) |
| Reason | The same workload and hardware show a large Linux performance change between 3.116.1 and later versions, with the reporter also confirming 3.119.4 and 4.158.0 are slow. |
| Worked in version | 3.116.1 |
| Broke in version | 3.119.x |

## Analysis

### Technical Summary

The managed DrawVertices path is a thin wrapper: SKCanvas.DrawVertices validates objects and calls sk_canvas_draw_vertices, while SKVertices.CreateCopy marshals the mesh into native storage. The reported difference is in native Linux rasterization rather than managed vertex preparation, and the follow-up controlled build reports that removing -mretpoline restores performance on both Intel and AMD while preserving identical pixels. The likely fix requires optimizing or restructuring the native raster hot path to avoid expensive indirect dispatch without removing the security mitigation.

### Rationale

This is a reproducible performance regression affecting Linux CPU raster rendering, not a missing API or usage question. The platform and backend are explicit, the last-known-good version is identified, and the controlled mitigation experiment strongly localizes the cost to the native Linux build/runtime path. It should remain open for native investigation; disabling retpoline is diagnostic only and is not an acceptable workaround for deployment.

### Key Signals

- "3.116.1 measures about 25 ms/frame on Linux, while 3.119.2 and 4.158.0 measure about 49-51 ms/frame on the same workload." — **issue body** (Strong versioned regression evidence.)
- "Windows x64 changes little, and clipping to an empty rect makes versions equivalent." — **issue body** (Points to Linux native pixel rasterization rather than mesh preparation or the managed wrapper.)
- "A 4.158.0 rebuild with only -mretpoline removed restores Intel performance from 59.80 to 27.24 ms/frame and AMD from 44.55 to 27.92 ms/frame; pixels are identical." — **issue comment #1** (High-confidence localization to retpoline-related native indirect dispatch overhead; mitigation must be retained.)
- "SKCanvas.DrawVertices calls sk_canvas_draw_vertices after null validation, and SKVertices.CreateCopy calls sk_vertices_make_copy." — **binding/SkiaSharp/SKCanvas.cs and binding/SkiaSharp/SKVertices.cs** (The binding does not implement a separate Linux raster algorithm.)

### Code Investigation

| File | Lines | Relevance | Finding |
|------|-------|-----------|---------|
| `binding/SkiaSharp/SKCanvas.cs` | 2155-2169 | direct | The SKVertices overload validates vertices and paint, then directly invokes SkiaApi.sk_canvas_draw_vertices and only keeps managed objects alive. |
| `binding/SkiaSharp/SKVertices.cs` | 46-78 | related | CreateCopy validates array lengths and calls sk_vertices_make_copy to create native vertex storage; this is setup work before the native draw call. |
| `.github/workflows/auto-skia-sync.md` | 1-10 | context | The repository documents that Clang is required for the Linux native build and references the retpoline flag, corroborating that this build configuration is part of the Linux native pipeline. |

### Next Questions

- Which Skia raster shader or vertex-pipeline indirect calls dominate under retpoline on the affected Linux build?
- Can the relevant dispatch be made direct or otherwise specialized while retaining the security mitigation across supported Linux architectures?
- What exact Skia milestone/build configuration introduced the regression between 3.116.1 and 3.119?

### Resolution Proposals

**Hypothesis:** The Linux native raster vertex-color pipeline performs frequent indirect dispatches that become substantially more expensive under the retpoline mitigation enabled in newer builds.

1. **Profile and optimize the native DrawVertices raster path** — investigation, confidence 0.90 (90%), cost/l, validated=untested
   - Compare 3.116.1 and current Linux native builds with retpoline enabled, identify the hot indirect dispatches, and specialize or restructure the path without disabling the mitigation.
2. **Pin the application to 3.116.1 temporarily** — workaround, confidence 0.95 (95%), cost/xs, validated=untested
   - Use the last-known-good package only as a temporary operational workaround when Linux frame-time requirements cannot tolerate the regression; reassess when a native fix is available.

**Recommended proposal:** Profile and optimize the native DrawVertices raster path

**Why:** The controlled experiment identifies a native performance cause, but removing retpoline is not an acceptable production fix. Native profiling is needed to preserve security hardening while recovering the affected raster performance.

## Recommendations

### Actionability

| Field | Value |
|-------|-------|
| Suggested action | needs-investigation |
| Confidence | 0.94 (94%) |
| Reason | The regression is reproducible and strongly localized to the hardened Linux native raster path, but the exact native hot path and safe optimization are not yet identified. |
| Suggested repro platform | linux |

### Automatable Actions

| Type | Risk | Confidence | Description | Details |
|------|------|------------|-------------|---------|
| update-labels | low | 0.99 (99%) | Apply performance regression, native Skia, Linux, raster, rendering, compatibility, and triaged labels. | labels=type/bug, area/libSkiaSharp.native, os/Linux, backend/Raster, tenet/performance, tenet/compatibility, perf/rendering, triage/triaged |
| link-related | low | 0.85 (85%) | Cross-reference related DrawVertices and shader-context reports #4421, #4428, and #3188 while keeping this distinct because its measured symptom and retpoline evidence differ. | linkedIssue=#4421 |

<details>
<summary>Raw JSON</summary>

```json
{
  "meta": {
    "schemaVersion": "1.0",
    "number": 5895,
    "repo": "mono/SkiaSharp",
    "analyzedAt": "2026-12-02T04:30:00Z"
  },
  "summary": "Reporter measures roughly 2x slower CPU rasterization for a large per-vertex-colored DrawVertices mesh on Linux x64 beginning with SkiaSharp 3.119, while 3.116.1 is fast and Windows x64 changes little.",
  "classification": {
    "type": {
      "value": "type/bug",
      "confidence": 0.98
    },
    "area": {
      "value": "area/libSkiaSharp.native",
      "confidence": 0.94
    },
    "platforms": [
      "os/Linux"
    ],
    "backends": [
      "backend/Raster"
    ],
    "tenets": [
      "tenet/performance",
      "tenet/compatibility"
    ],
    "perf": [
      "perf/rendering"
    ]
  },
  "evidence": {
    "bugSignals": {
      "severity": "medium",
      "regressionClaimed": true,
      "errorType": "performance",
      "errorMessage": "CPU raster DrawVertices takes about twice as long on Linux x64 from 3.119 onward.",
      "reproQuality": "complete",
      "targetFrameworks": [
        "net9.0"
      ]
    },
    "reproEvidence": {
      "stepsToReproduce": [
        "Create a net9.0 console app with SkiaSharp and SkiaSharp.NativeAssets.Linux at the version under test.",
        "Create a 1280x720 BGRA bitmap and raster SKCanvas.",
        "Build a roughly 130,000-triangle terrain mesh with per-vertex colors.",
        "Draw the mesh with SKCanvas.DrawVertices and measure 100 warmed-up frames.",
        "Compare 3.116.1 with 3.119.2, 3.119.4, and 4.158.0 on Linux x64 and Windows x64."
      ],
      "environmentDetails": "Intel Core i7-10700 with AVX2; Ubuntu 20.04 under WSL2 and a Debian-based Docker VM; .NET 9. Linux results are approximately 25 ms/frame on 3.116.1 versus 49-51 ms/frame on 3.119.2 and 4.158.0. Windows results change little.",
      "relatedIssues": [
        4421,
        4428,
        3188
      ],
      "repoLinks": [
        {
          "url": "https://github.com/mattleibow/skiasharp-drawvertices-repro",
          "description": "Runnable DrawVertices performance reproduction, Dockerfile, and CI evidence."
        },
        {
          "url": "https://github.com/mattleibow/skiasharp-drawvertices-repro/actions/runs/46499077181",
          "description": "Controlled Intel benchmark run referenced by the reporter."
        },
        {
          "url": "https://github.com/mattleibow/skiasharp-drawvertices-repro/actions/runs/46499954004",
          "description": "Controlled AMD benchmark run referenced by the reporter."
        }
      ]
    },
    "versionAnalysis": {
      "mentionedVersions": [
        "3.116.1",
        "3.119.2",
        "3.119.4",
        "4.158.0"
      ],
      "workedIn": "3.116.1",
      "brokeIn": "3.119.2 (reported as beginning with 3.119)",
      "currentRelevance": "likely",
      "relevanceReason": "The reporter states 4.158.0 remains slow and supplies a controlled mitigation comparison, so the regression is not limited to an obsolete package line."
    },
    "regression": {
      "isRegression": true,
      "confidence": 0.96,
      "reason": "The same workload and hardware show a large Linux performance change between 3.116.1 and later versions, with the reporter also confirming 3.119.4 and 4.158.0 are slow.",
      "workedInVersion": "3.116.1",
      "brokeInVersion": "3.119.x"
    }
  },
  "analysis": {
    "summary": "The managed DrawVertices path is a thin wrapper: SKCanvas.DrawVertices validates objects and calls sk_canvas_draw_vertices, while SKVertices.CreateCopy marshals the mesh into native storage. The reported difference is in native Linux rasterization rather than managed vertex preparation, and the follow-up controlled build reports that removing -mretpoline restores performance on both Intel and AMD while preserving identical pixels. The likely fix requires optimizing or restructuring the native raster hot path to avoid expensive indirect dispatch without removing the security mitigation.",
    "rationale": "This is a reproducible performance regression affecting Linux CPU raster rendering, not a missing API or usage question. The platform and backend are explicit, the last-known-good version is identified, and the controlled mitigation experiment strongly localizes the cost to the native Linux build/runtime path. It should remain open for native investigation; disabling retpoline is diagnostic only and is not an acceptable workaround for deployment.",
    "keySignals": [
      {
        "text": "3.116.1 measures about 25 ms/frame on Linux, while 3.119.2 and 4.158.0 measure about 49-51 ms/frame on the same workload.",
        "source": "issue body",
        "interpretation": "Strong versioned regression evidence."
      },
      {
        "text": "Windows x64 changes little, and clipping to an empty rect makes versions equivalent.",
        "source": "issue body",
        "interpretation": "Points to Linux native pixel rasterization rather than mesh preparation or the managed wrapper."
      },
      {
        "text": "A 4.158.0 rebuild with only -mretpoline removed restores Intel performance from 59.80 to 27.24 ms/frame and AMD from 44.55 to 27.92 ms/frame; pixels are identical.",
        "source": "issue comment #1",
        "interpretation": "High-confidence localization to retpoline-related native indirect dispatch overhead; mitigation must be retained."
      },
      {
        "text": "SKCanvas.DrawVertices calls sk_canvas_draw_vertices after null validation, and SKVertices.CreateCopy calls sk_vertices_make_copy.",
        "source": "binding/SkiaSharp/SKCanvas.cs and binding/SkiaSharp/SKVertices.cs",
        "interpretation": "The binding does not implement a separate Linux raster algorithm."
      }
    ],
    "codeInvestigation": [
      {
        "file": "binding/SkiaSharp/SKCanvas.cs",
        "lines": "2155-2169",
        "finding": "The SKVertices overload validates vertices and paint, then directly invokes SkiaApi.sk_canvas_draw_vertices and only keeps managed objects alive.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/SKVertices.cs",
        "lines": "46-78",
        "finding": "CreateCopy validates array lengths and calls sk_vertices_make_copy to create native vertex storage; this is setup work before the native draw call.",
        "relevance": "related"
      },
      {
        "file": ".github/workflows/auto-skia-sync.md",
        "lines": "1-10",
        "finding": "The repository documents that Clang is required for the Linux native build and references the retpoline flag, corroborating that this build configuration is part of the Linux native pipeline.",
        "relevance": "context"
      }
    ],
    "nextQuestions": [
      "Which Skia raster shader or vertex-pipeline indirect calls dominate under retpoline on the affected Linux build?",
      "Can the relevant dispatch be made direct or otherwise specialized while retaining the security mitigation across supported Linux architectures?",
      "What exact Skia milestone/build configuration introduced the regression between 3.116.1 and 3.119?"
    ],
    "resolution": {
      "hypothesis": "The Linux native raster vertex-color pipeline performs frequent indirect dispatches that become substantially more expensive under the retpoline mitigation enabled in newer builds.",
      "proposals": [
        {
          "title": "Profile and optimize the native DrawVertices raster path",
          "description": "Compare 3.116.1 and current Linux native builds with retpoline enabled, identify the hot indirect dispatches, and specialize or restructure the path without disabling the mitigation.",
          "category": "investigation",
          "confidence": 0.9,
          "effort": "cost/l",
          "validated": "untested"
        },
        {
          "title": "Pin the application to 3.116.1 temporarily",
          "description": "Use the last-known-good package only as a temporary operational workaround when Linux frame-time requirements cannot tolerate the regression; reassess when a native fix is available.",
          "category": "workaround",
          "confidence": 0.95,
          "effort": "cost/xs",
          "validated": "untested"
        }
      ],
      "recommendedProposal": "Profile and optimize the native DrawVertices raster path",
      "recommendedReason": "The controlled experiment identifies a native performance cause, but removing retpoline is not an acceptable production fix. Native profiling is needed to preserve security hardening while recovering the affected raster performance."
    }
  },
  "output": {
    "actionability": {
      "suggestedAction": "needs-investigation",
      "confidence": 0.94,
      "reason": "The regression is reproducible and strongly localized to the hardened Linux native raster path, but the exact native hot path and safe optimization are not yet identified.",
      "suggestedReproPlatform": "linux"
    },
    "actions": [
      {
        "type": "update-labels",
        "description": "Apply performance regression, native Skia, Linux, raster, rendering, compatibility, and triaged labels.",
        "risk": "low",
        "confidence": 0.99,
        "labels": [
          "type/bug",
          "area/libSkiaSharp.native",
          "os/Linux",
          "backend/Raster",
          "tenet/performance",
          "tenet/compatibility",
          "perf/rendering",
          "triage/triaged"
        ]
      },
      {
        "type": "link-related",
        "description": "Cross-reference related DrawVertices and shader-context reports #4421, #4428, and #3188 while keeping this distinct because its measured symptom and retpoline evidence differ.",
        "risk": "low",
        "confidence": 0.85,
        "linkedIssue": 4421
      }
    ]
  }
}
```

</details>
