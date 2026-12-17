# Issue Triage Report — #5988

| Field | Value |
|-------|-------|
| Repository | mono/SkiaSharp |
| Analyzed | 2026-12-17T04:17:32Z |
| Type | type/feature-request (0.98 (98%)) |
| Area | area/SkiaSharp (0.96 (96%)) |
| Suggested action | needs-investigation (0.93 (93%)) |

**Issue Summary:** The public Ganesh bindings can wrap D3D12 resources but do not expose the checked presentation flush, submit result, and resource-state handoff needed to present through a DXGI swapchain.

**Analysis:** This is a well-specified Windows Direct3D12 interoperability feature request. Existing bindings support D3D12 backend contexts and wrapped resources, but the public Ganesh surface lacks the presentation-specific flush access and checked submission contract described by the reporter.

**Recommendations:** **needs-investigation** — A concrete feature gap is demonstrated against the current public API with an external validation fixture, but the additive API and native ownership contract require maintainer design review.

---

## Classification

| Field | Value |
|-------|-------|
| Type | type/feature-request |
| Area | area/SkiaSharp |
| Platforms | os/Windows-Classic |
| Backends | backend/Direct3D |
| Tenets | tenet/compatibility, tenet/reliability |
| Perf | — |
| Partner | — |

## Evidence

### Reproduction

1. Create a D3D12 device, direct queue, and two-buffer flip-discard DXGI swapchain.
2. Wrap the current RGBA8 backbuffer as a SkiaSharp Ganesh render target and draw with SKCanvas.
3. Attempt to request native presentation access, check flush and submit results, call DXGI Present, and signal the per-buffer fence.
4. Repeat after buffer retirement and resize while checking composed pixels and D3D12 validation output.

**Environment:** Windows x64, RTX 5090, .NET 10.0.15; the report also identifies validation runs with standard, Debug Layer, and GPU-based validation modes.

**Repository links:**
- https://github.com/ProGraMajster/ModernFormsNext/tree/4119e98cd1e614b150c891041e6da31382aaca88/scripts/tests/fixtures/GpuQualification/Direct3D12/Presentation — Standalone D3D12 presentation fixture and source patches
- https://github.com/ProGraMajster/ModernFormsNext/blob/4119e98cd1e614b150c891041e6da31382aaca88/docs/development/2.0.0/MODERNFORMSNEXT-2.0.0-DIRECT3D12-PRESENTATION.md — D3D12 presentation qualification details
- https://github.com/dotnet/SkiaSharp/issues/5977 — Related Ganesh Vulkan acquire/present synchronization request
- https://github.com/ProGraMajster/ModernFormsNext/issues/578 — Related consumer integration issue

### Version Analysis

| Field | Value |
|-------|-------|
| Mentioned versions | 4.158.1, 4.158.1 managed 4688bfed95637af9e0e4e5b3bf43da6459601aae, Skia d7c42e1fa90e1c586172ca1c3d674b3515d1a5 |
| Worked in | — |
| Broke in | — |
| Current relevance | likely |
| Relevance reason | The current checked-in managed API still exposes void Ganesh flush methods and GRContext.Submit does not return the native boolean, so the reported public API gap remains present. |

## Analysis

### Technical Summary

This is a well-specified Windows Direct3D12 interoperability feature request. Existing bindings support D3D12 backend contexts and wrapped resources, but the public Ganesh surface lacks the presentation-specific flush access and checked submission contract described by the reporter.

### Rationale

The report asks to add new public APIs and supplies a focused external reproducer, version details, and validation evidence. Existing source confirms D3D12 resource wrapping is present, ordinary flush is not presentation-aware, and the native submit result is discarded by the C# wrapper. This is therefore a feature request in area/SkiaSharp for Windows Direct3D, requiring design review and coordinated native C API plus generated binding changes.

### Key Signals

- "The shipped surface flush does not expose BackendSurfaceAccess::kPresent, and managed GRContext.Submit discards the existing C export's boolean." — **issue body** (The request identifies two concrete public binding gaps rather than reporting an unexplained runtime failure.)
- "It presented four frames each at 448 × 336 and 560 × 400 in standard, Debug Layer, and GPU-based validation modes." — **issue body** (A standalone external fixture demonstrates feasibility and provides a focused validation target.)
- "Vulkan's semaphore and queue ownership requirements remain separate." — **issue body** (The requested scope is specifically Ganesh Direct3D12 presentation, not a general GPU synchronization redesign.)

### Code Investigation

| File | Lines | Relevance | Finding |
|------|-------|-----------|---------|
| `binding/SkiaSharp/GRContext.cs` | 242-268 | direct | GRContext.Flush exposes only ordinary flush/flush-and-submit operations, while GRContext.Submit invokes gr_direct_context_submit and discards its native boolean return. |
| `binding/SkiaSharp/Generated/SkiaApi_include_c_gr_context_h.generated.cs` | 551-588, 994-1014 | direct | The generated P/Invoke layer maps ordinary flush functions as void and maps gr_direct_context_submit as bool, confirming that the managed wrapper currently loses an available submission result rather than the native export being inherently void. |
| `binding/SkiaSharp/SKSurface.cs` | 1127-1143 | direct | SKSurface.Flush delegates to GRContext and offers no presentation-access option or result object for an externally owned swapchain resource. |
| `binding/SkiaSharp/GRBackendRenderTarget.cs` | 64-75, 120-131 | direct | The binding can wrap a Direct3D resource through GRD3DTextureResourceInfo, establishing the existing interop entry point but not the requested present-time synchronization contract. |
| `binding/SkiaSharp/GRD3DTextureResourceInfo.cs` | 17-31, 51-62 | related | The D3D12 resource wrapper accepts and serializes a resource state, but it has no public state snapshot or notification mechanism for externally transitioned resources after rendering. |
| `tests/SkiaSharp.Direct3D.Tests.Console/SKSurfaceTest.cs` | 20-35 | related | Existing Direct3D tests cover creation of a GPU surface from a wrapped backend render target, but do not cover DXGI swapchain presentation or checked flush/submit handoff. |

### Workarounds

- No supported public SkiaSharp workaround provides the requested Ganesh presentation-access flush and checked submit contract; the reporter's standalone fixture and source patches are currently the practical route for experimentation outside the shipped API.

### Next Questions

- Which exact native C API shape should represent presentation access, flush success, submission status, and externally tracked D3D12 resource state?
- Should the checked submit be an additive bool-returning overload while retaining the existing void-returning API for ABI compatibility?
- What synchronization and caller-ownership guarantees should be documented for DXGI Present, fences, resize, and resource retirement?

### Resolution Proposals

**Hypothesis:** The missing capability is an additive Ganesh interop contract: a presentation-aware surface flush, a checked submit result, and an explicit D3D12 resource-state handoff for caller-owned swapchain images.

1. **Design and add a checked D3D12 presentation handoff** — investigation, confidence 0.90 (90%), cost/l, validated=untested
   - Review the linked fixture and implement coordinated mono/skia C API additions plus generated and hand-written SkiaSharp bindings for presentation access, checked submission, and any required D3D12 state snapshot or notification.
2. **Document the existing wrapped-resource boundary** — alternative, confidence 0.78 (78%), cost/s, validated=untested
   - Until the additive API is designed, document that GRD3DTextureResourceInfo and ordinary GRContext.Flush do not constitute a supported DXGI swapchain presentation contract.

**Recommended proposal:** Design and add a checked D3D12 presentation handoff

**Why:** The report includes a repeatable fixture and concrete API requirements; maintainer review should first settle the native ownership and synchronization contract before implementation.

## Recommendations

### Actionability

| Field | Value |
|-------|-------|
| Suggested action | needs-investigation |
| Confidence | 0.93 (93%) |
| Reason | A concrete feature gap is demonstrated against the current public API with an external validation fixture, but the additive API and native ownership contract require maintainer design review. |
| Suggested repro platform | windows |

### Automatable Actions

| Type | Risk | Confidence | Description | Details |
|------|------|------------|-------------|---------|
| update-labels | low | 0.98 (98%) | Apply feature-request, SkiaSharp, Windows, Direct3D, compatibility, and reliability labels. | labels=type/feature-request, area/SkiaSharp, os/Windows-Classic, backend/Direct3D, tenet/compatibility, tenet/reliability |

<details>
<summary>Raw JSON</summary>

```json
{
  "meta": {
    "schemaVersion": "1.0",
    "number": 5988,
    "repo": "mono/SkiaSharp",
    "analyzedAt": "2026-12-17T04:17:32Z"
  },
  "summary": "The public Ganesh bindings can wrap D3D12 resources but do not expose the checked presentation flush, submit result, and resource-state handoff needed to present through a DXGI swapchain.",
  "classification": {
    "type": {
      "value": "type/feature-request",
      "confidence": 0.98
    },
    "area": {
      "value": "area/SkiaSharp",
      "confidence": 0.96
    },
    "platforms": [
      "os/Windows-Classic"
    ],
    "backends": [
      "backend/Direct3D"
    ],
    "tenets": [
      "tenet/compatibility",
      "tenet/reliability"
    ]
  },
  "evidence": {
    "reproEvidence": {
      "stepsToReproduce": [
        "Create a D3D12 device, direct queue, and two-buffer flip-discard DXGI swapchain.",
        "Wrap the current RGBA8 backbuffer as a SkiaSharp Ganesh render target and draw with SKCanvas.",
        "Attempt to request native presentation access, check flush and submit results, call DXGI Present, and signal the per-buffer fence.",
        "Repeat after buffer retirement and resize while checking composed pixels and D3D12 validation output."
      ],
      "environmentDetails": "Windows x64, RTX 5090, .NET 10.0.15; the report also identifies validation runs with standard, Debug Layer, and GPU-based validation modes.",
      "repoLinks": [
        {
          "url": "https://github.com/ProGraMajster/ModernFormsNext/tree/4119e98cd1e614b150c891041e6da31382aaca88/scripts/tests/fixtures/GpuQualification/Direct3D12/Presentation",
          "description": "Standalone D3D12 presentation fixture and source patches"
        },
        {
          "url": "https://github.com/ProGraMajster/ModernFormsNext/blob/4119e98cd1e614b150c891041e6da31382aaca88/docs/development/2.0.0/MODERNFORMSNEXT-2.0.0-DIRECT3D12-PRESENTATION.md",
          "description": "D3D12 presentation qualification details"
        },
        {
          "url": "https://github.com/dotnet/SkiaSharp/issues/5977",
          "description": "Related Ganesh Vulkan acquire/present synchronization request"
        },
        {
          "url": "https://github.com/ProGraMajster/ModernFormsNext/issues/578",
          "description": "Related consumer integration issue"
        }
      ]
    },
    "versionAnalysis": {
      "mentionedVersions": [
        "4.158.1",
        "4.158.1 managed 4688bfed95637af9e0e4e5b3bf43da6459601aae",
        "Skia d7c42e1fa90e1c586172ca1c3d674b3515d1a5"
      ],
      "currentRelevance": "likely",
      "relevanceReason": "The current checked-in managed API still exposes void Ganesh flush methods and GRContext.Submit does not return the native boolean, so the reported public API gap remains present."
    }
  },
  "analysis": {
    "summary": "This is a well-specified Windows Direct3D12 interoperability feature request. Existing bindings support D3D12 backend contexts and wrapped resources, but the public Ganesh surface lacks the presentation-specific flush access and checked submission contract described by the reporter.",
    "codeInvestigation": [
      {
        "file": "binding/SkiaSharp/GRContext.cs",
        "lines": "242-268",
        "finding": "GRContext.Flush exposes only ordinary flush/flush-and-submit operations, while GRContext.Submit invokes gr_direct_context_submit and discards its native boolean return.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/Generated/SkiaApi_include_c_gr_context_h.generated.cs",
        "lines": "551-588, 994-1014",
        "finding": "The generated P/Invoke layer maps ordinary flush functions as void and maps gr_direct_context_submit as bool, confirming that the managed wrapper currently loses an available submission result rather than the native export being inherently void.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/SKSurface.cs",
        "lines": "1127-1143",
        "finding": "SKSurface.Flush delegates to GRContext and offers no presentation-access option or result object for an externally owned swapchain resource.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/GRBackendRenderTarget.cs",
        "lines": "64-75, 120-131",
        "finding": "The binding can wrap a Direct3D resource through GRD3DTextureResourceInfo, establishing the existing interop entry point but not the requested present-time synchronization contract.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/GRD3DTextureResourceInfo.cs",
        "lines": "17-31, 51-62",
        "finding": "The D3D12 resource wrapper accepts and serializes a resource state, but it has no public state snapshot or notification mechanism for externally transitioned resources after rendering.",
        "relevance": "related"
      },
      {
        "file": "tests/SkiaSharp.Direct3D.Tests.Console/SKSurfaceTest.cs",
        "lines": "20-35",
        "finding": "Existing Direct3D tests cover creation of a GPU surface from a wrapped backend render target, but do not cover DXGI swapchain presentation or checked flush/submit handoff.",
        "relevance": "related"
      }
    ],
    "keySignals": [
      {
        "text": "The shipped surface flush does not expose BackendSurfaceAccess::kPresent, and managed GRContext.Submit discards the existing C export's boolean.",
        "source": "issue body",
        "interpretation": "The request identifies two concrete public binding gaps rather than reporting an unexplained runtime failure."
      },
      {
        "text": "It presented four frames each at 448 × 336 and 560 × 400 in standard, Debug Layer, and GPU-based validation modes.",
        "source": "issue body",
        "interpretation": "A standalone external fixture demonstrates feasibility and provides a focused validation target."
      },
      {
        "text": "Vulkan's semaphore and queue ownership requirements remain separate.",
        "source": "issue body",
        "interpretation": "The requested scope is specifically Ganesh Direct3D12 presentation, not a general GPU synchronization redesign."
      }
    ],
    "rationale": "The report asks to add new public APIs and supplies a focused external reproducer, version details, and validation evidence. Existing source confirms D3D12 resource wrapping is present, ordinary flush is not presentation-aware, and the native submit result is discarded by the C# wrapper. This is therefore a feature request in area/SkiaSharp for Windows Direct3D, requiring design review and coordinated native C API plus generated binding changes.",
    "workarounds": [
      "No supported public SkiaSharp workaround provides the requested Ganesh presentation-access flush and checked submit contract; the reporter's standalone fixture and source patches are currently the practical route for experimentation outside the shipped API."
    ],
    "nextQuestions": [
      "Which exact native C API shape should represent presentation access, flush success, submission status, and externally tracked D3D12 resource state?",
      "Should the checked submit be an additive bool-returning overload while retaining the existing void-returning API for ABI compatibility?",
      "What synchronization and caller-ownership guarantees should be documented for DXGI Present, fences, resize, and resource retirement?"
    ],
    "resolution": {
      "hypothesis": "The missing capability is an additive Ganesh interop contract: a presentation-aware surface flush, a checked submit result, and an explicit D3D12 resource-state handoff for caller-owned swapchain images.",
      "proposals": [
        {
          "title": "Design and add a checked D3D12 presentation handoff",
          "description": "Review the linked fixture and implement coordinated mono/skia C API additions plus generated and hand-written SkiaSharp bindings for presentation access, checked submission, and any required D3D12 state snapshot or notification.",
          "category": "investigation",
          "confidence": 0.9,
          "effort": "cost/l",
          "validated": "untested"
        },
        {
          "title": "Document the existing wrapped-resource boundary",
          "description": "Until the additive API is designed, document that GRD3DTextureResourceInfo and ordinary GRContext.Flush do not constitute a supported DXGI swapchain presentation contract.",
          "category": "alternative",
          "confidence": 0.78,
          "effort": "cost/s",
          "validated": "untested"
        }
      ],
      "recommendedProposal": "Design and add a checked D3D12 presentation handoff",
      "recommendedReason": "The report includes a repeatable fixture and concrete API requirements; maintainer review should first settle the native ownership and synchronization contract before implementation."
    }
  },
  "output": {
    "actionability": {
      "suggestedAction": "needs-investigation",
      "confidence": 0.93,
      "reason": "A concrete feature gap is demonstrated against the current public API with an external validation fixture, but the additive API and native ownership contract require maintainer design review.",
      "suggestedReproPlatform": "windows"
    },
    "actions": [
      {
        "type": "update-labels",
        "description": "Apply feature-request, SkiaSharp, Windows, Direct3D, compatibility, and reliability labels.",
        "risk": "low",
        "confidence": 0.98,
        "labels": [
          "type/feature-request",
          "area/SkiaSharp",
          "os/Windows-Classic",
          "backend/Direct3D",
          "tenet/compatibility",
          "tenet/reliability"
        ]
      }
    ]
  }
}
```

</details>
