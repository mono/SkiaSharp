# Issue Triage Report — #4580

| Field | Value |
|-------|-------|
| Repository | mono/SkiaSharp |
| Analyzed | 2026-11-16T04:19:55Z |
| Type | type/bug (0.96 (96%)) |
| Area | area/SkiaSharp.Views.Blazor (0.99 (99%)) |
| Suggested action | needs-investigation (0.87 (87%)) |

**Issue Summary:** The report identifies that Blazor SKGLView creates and retains WebGL-backed SkiaSharp resources but its Dispose method releases only JavaScript interop helpers, which can retain native GPU resources after the component is removed.

**Analysis:** SKGLView lazily creates GRGlInterface, GRContext, GRBackendRenderTarget, and SKSurface in OnRenderFrame. The resize path disposes a replaced surface and render target, but Dispose only releases watcher and JavaScript interop objects, leaving the long-lived GPU objects owned by the component to finalization rather than deterministic cleanup.

**Recommendations:** **needs-investigation** — The source confirms an ownership-cleanup gap, but an empirical WebGL reproduction is needed to validate impact and safe teardown ordering before implementation.

---

## Classification

| Field | Value |
|-------|-------|
| Type | type/bug |
| Area | area/SkiaSharp.Views.Blazor |
| Platforms | os/WASM |
| Backends | backend/OpenGL |
| Tenets | tenet/performance, tenet/reliability |
| Perf | perf/memory-leak |
| Partner | — |
| Current labels | tenet/performance, partner/agentic-workflows, perf/memory-leak |

## Evidence

### Reproduction

1. Render an SKGLView in a Blazor WebAssembly application so that its render callback creates the WebGL-backed SkiaSharp context and surface.
2. Remove and recreate the component repeatedly, such as by navigating between pages that host the view.
3. Observe that the component disposal path does not deterministically release the GPU resources created by the render callback.

**Environment:** Blazor WebAssembly SKGLView using WebGL; no package version, independent reproduction, or runtime measurement was supplied.

**Related issues:** #2374, #3322

**Repository links:**
- https://github.com/mono/SkiaSharp/issues/2374 — Related open enhancement requesting a virtual SKGLView.Dispose method; it concerns extensibility rather than this resource-cleanup defect.
- https://github.com/mono/SkiaSharp/issues/3322 — Related open Blazor disposal-path bug in SKCanvasView; it is a separate JavaScript interop failure.

### Bug Signals

| Field | Value |
|-------|-------|
| Severity | high |
| Regression claimed | False |
| Error type | memory-leak |
| Error message | — |
| Repro quality | partial |
| Target frameworks | — |

### Version Analysis

| Field | Value |
|-------|-------|
| Mentioned versions | — |
| Worked in | — |
| Broke in | — |
| Current relevance | likely |
| Relevance reason | The current SKGLView source still creates the native GPU objects and its component-level Dispose method still omits their disposal. |

## Analysis

### Technical Summary

SKGLView lazily creates GRGlInterface, GRContext, GRBackendRenderTarget, and SKSurface in OnRenderFrame. The resize path disposes a replaced surface and render target, but Dispose only releases watcher and JavaScript interop objects, leaving the long-lived GPU objects owned by the component to finalization rather than deterministic cleanup.

### Rationale

This is a product bug in the Blazor view: the current source confirms a mismatch between native resources created and retained by SKGLView and those released by its disposal path. It is WebAssembly/WebGL-specific and can retain GPU resources across component lifetimes. The provided finding is static rather than an empirical red-to-green reproduction, so the issue should remain open for runtime confirmation before implementation.

### Key Signals

- "Dispose() only tears down the JS-interop helpers while surface, renderTarget, context, and glInterface are never disposed." — **issue body** (The report identifies a deterministic-disposal gap for component-owned GPU objects.)
- "The report was statically reasoned because a headless runner cannot create a live WebGL context for a forced-GC probe." — **issue body** (The cleanup gap is source-confirmed, but runtime impact still needs browser-based reproduction.)
- "SKCanvasView.Dispose calls FreeBitmap after tearing down interop helpers." — **source/SkiaSharp.Views/SkiaSharp.Views.Blazor/SKCanvasView.razor.cs** (The sibling CPU component includes component-owned resource cleanup that SKGLView lacks.)

### Code Investigation

| File | Lines | Relevance | Finding |
|------|-------|-----------|---------|
| `source/SkiaSharp.Views/SkiaSharp.Views.Blazor/SKGLView.razor.cs` | — | direct | OnRenderFrame creates GRGlInterface and GRContext when no context exists, sets a 256 MB resource cache limit, and stores them in component fields. |
| `source/SkiaSharp.Views/SkiaSharp.Views.Blazor/SKGLView.razor.cs` | — | direct | The resize path disposes and replaces surface and renderTarget, but Dispose releases only dpiWatcher, sizeWatcher, and interop; it does not dispose surface, renderTarget, context, or glInterface. |
| `source/SkiaSharp.Views/SkiaSharp.Views.Blazor/SKCanvasView.razor.cs` | — | related | The sibling CPU component calls FreeBitmap from Dispose after its interop cleanup, demonstrating deterministic cleanup of a component-owned native-related resource path. |

**Error fingerprint:** `SKGLView-Blazor-WebGL-undisposed-GRContext-surface-renderTarget-glInterface`

### Workarounds

- Use SKCanvasView for affected components when CPU rendering is acceptable; its disposal path frees its pinned pixel buffer and avoids the WebGL GPU-resource lifetime path.
- Avoid repeatedly mounting and unmounting SKGLView instances until the deterministic cleanup path is verified and fixed.

### Next Questions

- Can a browser-based reproduction measure GPU or native memory across repeated SKGLView navigation cycles?
- What disposal order preserves WebGL correctness when a scheduled animation-frame callback races component teardown?
- Can the resource-cache limit be observed as retained allocation in a real browser, rather than only as a configured budget?

### Resolution Proposals

**Hypothesis:** SKGLView owns GPU resources created during rendering but its component-level disposal path omits them, so resource reclamation is deferred to finalization instead of occurring when Blazor disposes the component.

1. **Add deterministic SKGLView GPU cleanup** — fix, confidence 0.88 (88%), cost/s, validated=untested
   - After validating lifecycle ordering in a browser, dispose the component-owned surface, render target, context, and GL interface in reverse dependency order during SKGLView.Dispose, and clear the corresponding fields.
2. **Confirm browser lifetime behavior** — investigation, confidence 0.82 (82%), cost/m, validated=untested
   - Create a browser-hosted regression test or manual reproduction that mounts and disposes SKGLView repeatedly and observes deterministic release without callbacks using disposed resources.

**Recommended proposal:** Confirm browser lifetime behavior

**Why:** The source proves the missing cleanup calls, but browser/WebGL lifecycle ordering and runtime impact should be measured before changing a GPU disposal path.

## Recommendations

### Actionability

| Field | Value |
|-------|-------|
| Suggested action | needs-investigation |
| Confidence | 0.87 (87%) |
| Reason | The source confirms an ownership-cleanup gap, but an empirical WebGL reproduction is needed to validate impact and safe teardown ordering before implementation. |
| Suggested repro platform | linux |

### Automatable Actions

| Type | Risk | Confidence | Description | Details |
|------|------|------------|-------------|---------|
| update-labels | low | 0.98 (98%) | Apply the bug, Blazor, WASM, OpenGL, performance, reliability, and memory-leak classifications. | labels=type/bug, area/SkiaSharp.Views.Blazor, os/WASM, backend/OpenGL, tenet/performance, tenet/reliability, perf/memory-leak |
| link-related | low | 0.92 (92%) | Link related SKGLView disposal extensibility issue #2374 without treating it as a duplicate. | linkedIssue=#2374 |

<details>
<summary>Raw JSON</summary>

```json
{
  "meta": {
    "schemaVersion": "1.0",
    "number": 4580,
    "repo": "mono/SkiaSharp",
    "analyzedAt": "2026-11-16T04:19:55Z",
    "currentLabels": [
      "tenet/performance",
      "partner/agentic-workflows",
      "perf/memory-leak"
    ]
  },
  "summary": "The report identifies that Blazor SKGLView creates and retains WebGL-backed SkiaSharp resources but its Dispose method releases only JavaScript interop helpers, which can retain native GPU resources after the component is removed.",
  "classification": {
    "type": {
      "value": "type/bug",
      "confidence": 0.96
    },
    "area": {
      "value": "area/SkiaSharp.Views.Blazor",
      "confidence": 0.99
    },
    "platforms": [
      "os/WASM"
    ],
    "backends": [
      "backend/OpenGL"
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
      "severity": "high",
      "regressionClaimed": false,
      "errorType": "memory-leak",
      "reproQuality": "partial"
    },
    "reproEvidence": {
      "stepsToReproduce": [
        "Render an SKGLView in a Blazor WebAssembly application so that its render callback creates the WebGL-backed SkiaSharp context and surface.",
        "Remove and recreate the component repeatedly, such as by navigating between pages that host the view.",
        "Observe that the component disposal path does not deterministically release the GPU resources created by the render callback."
      ],
      "environmentDetails": "Blazor WebAssembly SKGLView using WebGL; no package version, independent reproduction, or runtime measurement was supplied.",
      "relatedIssues": [
        2374,
        3322
      ],
      "repoLinks": [
        {
          "url": "https://github.com/mono/SkiaSharp/issues/2374",
          "description": "Related open enhancement requesting a virtual SKGLView.Dispose method; it concerns extensibility rather than this resource-cleanup defect."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/3322",
          "description": "Related open Blazor disposal-path bug in SKCanvasView; it is a separate JavaScript interop failure."
        }
      ]
    },
    "versionAnalysis": {
      "mentionedVersions": [],
      "currentRelevance": "likely",
      "relevanceReason": "The current SKGLView source still creates the native GPU objects and its component-level Dispose method still omits their disposal."
    }
  },
  "analysis": {
    "summary": "SKGLView lazily creates GRGlInterface, GRContext, GRBackendRenderTarget, and SKSurface in OnRenderFrame. The resize path disposes a replaced surface and render target, but Dispose only releases watcher and JavaScript interop objects, leaving the long-lived GPU objects owned by the component to finalization rather than deterministic cleanup.",
    "rationale": "This is a product bug in the Blazor view: the current source confirms a mismatch between native resources created and retained by SKGLView and those released by its disposal path. It is WebAssembly/WebGL-specific and can retain GPU resources across component lifetimes. The provided finding is static rather than an empirical red-to-green reproduction, so the issue should remain open for runtime confirmation before implementation.",
    "keySignals": [
      {
        "text": "Dispose() only tears down the JS-interop helpers while surface, renderTarget, context, and glInterface are never disposed.",
        "source": "issue body",
        "interpretation": "The report identifies a deterministic-disposal gap for component-owned GPU objects."
      },
      {
        "text": "The report was statically reasoned because a headless runner cannot create a live WebGL context for a forced-GC probe.",
        "source": "issue body",
        "interpretation": "The cleanup gap is source-confirmed, but runtime impact still needs browser-based reproduction."
      },
      {
        "text": "SKCanvasView.Dispose calls FreeBitmap after tearing down interop helpers.",
        "source": "source/SkiaSharp.Views/SkiaSharp.Views.Blazor/SKCanvasView.razor.cs",
        "interpretation": "The sibling CPU component includes component-owned resource cleanup that SKGLView lacks."
      }
    ],
    "codeInvestigation": [
      {
        "file": "source/SkiaSharp.Views/SkiaSharp.Views.Blazor/SKGLView.razor.cs",
        "finding": "OnRenderFrame creates GRGlInterface and GRContext when no context exists, sets a 256 MB resource cache limit, and stores them in component fields.",
        "relevance": "direct"
      },
      {
        "file": "source/SkiaSharp.Views/SkiaSharp.Views.Blazor/SKGLView.razor.cs",
        "finding": "The resize path disposes and replaces surface and renderTarget, but Dispose releases only dpiWatcher, sizeWatcher, and interop; it does not dispose surface, renderTarget, context, or glInterface.",
        "relevance": "direct"
      },
      {
        "file": "source/SkiaSharp.Views/SkiaSharp.Views.Blazor/SKCanvasView.razor.cs",
        "finding": "The sibling CPU component calls FreeBitmap from Dispose after its interop cleanup, demonstrating deterministic cleanup of a component-owned native-related resource path.",
        "relevance": "related"
      }
    ],
    "errorFingerprint": "SKGLView-Blazor-WebGL-undisposed-GRContext-surface-renderTarget-glInterface",
    "workarounds": [
      "Use SKCanvasView for affected components when CPU rendering is acceptable; its disposal path frees its pinned pixel buffer and avoids the WebGL GPU-resource lifetime path.",
      "Avoid repeatedly mounting and unmounting SKGLView instances until the deterministic cleanup path is verified and fixed."
    ],
    "nextQuestions": [
      "Can a browser-based reproduction measure GPU or native memory across repeated SKGLView navigation cycles?",
      "What disposal order preserves WebGL correctness when a scheduled animation-frame callback races component teardown?",
      "Can the resource-cache limit be observed as retained allocation in a real browser, rather than only as a configured budget?"
    ],
    "resolution": {
      "hypothesis": "SKGLView owns GPU resources created during rendering but its component-level disposal path omits them, so resource reclamation is deferred to finalization instead of occurring when Blazor disposes the component.",
      "proposals": [
        {
          "title": "Add deterministic SKGLView GPU cleanup",
          "description": "After validating lifecycle ordering in a browser, dispose the component-owned surface, render target, context, and GL interface in reverse dependency order during SKGLView.Dispose, and clear the corresponding fields.",
          "category": "fix",
          "validated": "untested",
          "confidence": 0.88,
          "effort": "cost/s"
        },
        {
          "title": "Confirm browser lifetime behavior",
          "description": "Create a browser-hosted regression test or manual reproduction that mounts and disposes SKGLView repeatedly and observes deterministic release without callbacks using disposed resources.",
          "category": "investigation",
          "validated": "untested",
          "confidence": 0.82,
          "effort": "cost/m"
        }
      ],
      "recommendedProposal": "Confirm browser lifetime behavior",
      "recommendedReason": "The source proves the missing cleanup calls, but browser/WebGL lifecycle ordering and runtime impact should be measured before changing a GPU disposal path."
    }
  },
  "output": {
    "actionability": {
      "suggestedAction": "needs-investigation",
      "confidence": 0.87,
      "reason": "The source confirms an ownership-cleanup gap, but an empirical WebGL reproduction is needed to validate impact and safe teardown ordering before implementation.",
      "suggestedReproPlatform": "linux"
    },
    "actions": [
      {
        "type": "update-labels",
        "description": "Apply the bug, Blazor, WASM, OpenGL, performance, reliability, and memory-leak classifications.",
        "risk": "low",
        "confidence": 0.98,
        "labels": [
          "type/bug",
          "area/SkiaSharp.Views.Blazor",
          "os/WASM",
          "backend/OpenGL",
          "tenet/performance",
          "tenet/reliability",
          "perf/memory-leak"
        ]
      },
      {
        "type": "link-related",
        "description": "Link related SKGLView disposal extensibility issue #2374 without treating it as a duplicate.",
        "risk": "low",
        "confidence": 0.92,
        "linkedIssue": 2374
      }
    ]
  }
}
```

</details>
