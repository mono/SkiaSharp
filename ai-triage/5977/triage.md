# Issue Triage Report — #5977

| Field | Value |
|-------|-------|
| Repository | mono/SkiaSharp |
| Analyzed | 2026-12-06T04:30:00Z |
| Type | type/feature-request (0.99 (99%)) |
| Area | area/SkiaSharp (0.98 (98%)) |
| Suggested action | needs-investigation (0.94 (94%)) |

**Issue Summary:** The reporter requests additive public Ganesh Vulkan presentation APIs for external acquire and completion semaphores, image layout and queue-family handoff, and a checked submit result when using SkiaSharp 4.158.1 or 4.159.0 on Windows x64 and Android ARM64.

**Analysis:** This is a well-specified additive API request for external Vulkan presentation ownership in the Ganesh backend. Current GRContext exposes void flush operations and a managed void Submit even though the generated P/Invoke declaration returns the native submit boolean; Vulkan backend wrapping exposes image metadata but no borrowed acquire/completion semaphore or mutable presentation state. Implementing the requested contract requires coordinated mono/skia C API additions, generated bindings, managed wrappers, ABI-safe Vulkan handle-width choices, and physical validation on the stated platforms.

**Recommendations:** **needs-investigation** — The request is technically detailed and supported by a contract audit, but implementation requires coordinated native C API and managed API design, upstream capability confirmation, and physical Vulkan validation.

---

## Classification

| Field | Value |
|-------|-------|
| Type | type/feature-request |
| Area | area/SkiaSharp |
| Platforms | os/Windows-Classic, os/Android |
| Backends | backend/Vulkan |
| Tenets | tenet/compatibility, tenet/reliability |
| Perf | — |
| Partner | — |

## Evidence

### Reproduction

1. Run the linked GaneshVulkanContract fixture on Windows with .NET 10 and AuditSkiaVersion=4.158.1.
2. Run the same fixture with AuditSkiaVersion=4.159.0.
3. Inspect the managed signatures and loaded native exports; the fixture enumerates ordinary flush and void submit APIs without attempting unsupported presentation.

**Environment:** Windows x64 with an RTX 5090 and Android ARM64 with an Adreno 750 were used for private-image and platform-surface qualification; the issue reports .NET 10 and SkiaSharp 4.158.1/4.159.0.

**Related issues:** #252, #4721, #4729, #5810, #5988

**Repository links:**
- https://github.com/ProGraMajster/ModernFormsNext/tree/e2b7520baba645fb72415aeb8ed2d5e25255ef4a/scripts/tests/fixtures/GpuQualification/GaneshVulkanContract — Standalone fixture that audits the managed signatures and native exports for the Ganesh Vulkan contract.
- https://github.com/ProGraMajster/ModernFormsNext/blob/e2b7520baba645fb72415aeb8ed2d5e25255ef4a/docs/development/2.0.0/MODERNFORMSNEXT-2.0.0-VULKAN-INTEROP-STRATEGY.md — Technical evidence and draft contract for external Vulkan acquire/present ownership.
- https://github.com/ProGraMajster/ModernFormsNext/blob/4119e98cd1e614b150c891041e6da31382aaca88/docs/development/2.0.0/MODERNFORMSNEXT-2.0.0-GANESH-PRESENTATION-INTEROP.md — Follow-up contract notes separating Ganesh flush result and submit behavior.

### Version Analysis

| Field | Value |
|-------|-------|
| Mentioned versions | 4.158.1, 4.159.0 |
| Worked in | — |
| Broke in | — |
| Current relevance | likely |
| Relevance reason | The current binding still exposes the same basic Ganesh flush and submit surface and the requested Vulkan synchronization contract is not present in the checked-out source. |

## Analysis

### Technical Summary

This is a well-specified additive API request for external Vulkan presentation ownership in the Ganesh backend. Current GRContext exposes void flush operations and a managed void Submit even though the generated P/Invoke declaration returns the native submit boolean; Vulkan backend wrapping exposes image metadata but no borrowed acquire/completion semaphore or mutable presentation state. Implementing the requested contract requires coordinated mono/skia C API additions, generated bindings, managed wrappers, ABI-safe Vulkan handle-width choices, and physical validation on the stated platforms.

### Rationale

The issue asks for missing public functionality rather than reporting incorrect behavior, and it includes a standalone contract audit plus platform qualification details. The requested operations are Vulkan-specific but belong to the core SkiaSharp Ganesh bindings, so the primary labels are type/feature-request, area/SkiaSharp, backend/Vulkan, and the two tested platforms. The synchronization and ownership requirements make compatibility and reliability relevant. The existing Graphite presentation work is related but is a separate API model and does not close this Ganesh request.

### Key Signals

- "Public Ganesh APIs lack the external semaphore wait/signal and final layout and queue family contract needed to present that image." — **issue body** (The requested capability is absent from the public API, not a bug in an existing call.)
- "Managed GRContext.Submit(bool) also discards the native submission result." — **issue body and comment #1** (The managed API loses information already available from the native export, motivating an additive checked submit API.)
- "The source exposes gr_direct_context_flush, gr_direct_context_flush_and_submit, gr_direct_context_flush_surface, and gr_direct_context_submit; GRContext.Flush is void and GRContext.Submit is void." — **binding/SkiaSharp/GRContext.cs:245-264 and binding/SkiaSharp/Generated/SkiaApi_include_c_gr_context_h.generated.cs:551-628, 994-1014** (The current Ganesh managed surface cannot return flush/submit status or pass external synchronization parameters.)

### Code Investigation

| File | Lines | Relevance | Finding |
|------|-------|-----------|---------|
| `binding/SkiaSharp/GRContext.cs` | 241-264 | direct | GRContext.Flush(bool, bool) calls only the existing void flush/flush-and-submit exports, and GRContext.Submit(bool) invokes the native boolean export but discards its return value. |
| `binding/SkiaSharp/GRVkBackendContext.cs` | 43-123 | direct | The Vulkan backend context carries instance, device, queue, queue-family, extension, feature, and loader handles, but has no external semaphore or presentation-state fields. |
| `binding/SkiaSharp/Generated/GRVkImageInfo.generated.cs` | 17-130 | direct | The wrapped Vulkan image descriptor models the image handle and current image metadata, but not acquire/present semaphores or a mutable final layout and queue-family handoff contract. |
| `binding/SkiaSharp/Gpu/Graphite/SKGraphiteContext.cs` | 319-344 | related | The existing Graphite API supports recording insertion and submit, but its public insertion options do not expose the requested Ganesh Vulkan acquire/present synchronization contract in this checkout. |
| `binding/SkiaSharp/GRBackendRenderTarget.cs` | 54-64, 112-122 | context | Ganesh can wrap a Vulkan image as a backend render target, confirming private or externally created image wrapping exists without a corresponding presentation synchronization API. |

### Workarounds

- There is no direct public Ganesh workaround for presenting a caller-owned Vulkan swapchain image with external semaphores and explicit final ownership state.
- Applications can continue using the existing Ganesh APIs for offscreen or privately owned Vulkan images, but must not treat that path as a valid swapchain acquire/present handoff.
- The related Graphite presentation interop work may be an alternative for applications able to adopt Graphite, but the currently checked-out public Graphite surface does not yet provide the complete requested contract.

### Next Questions

- Which exact upstream Skia Ganesh APIs and version should the mono/skia C shim target for borrowed Vulkan semaphores and mutable image state?
- Should the checked flush result expose both native success and whether semaphore signals were scheduled, as described in the issue comment?
- What ownership and retirement rules will the managed API document for semaphores, swapchain images, queue-family transitions, resize, and device loss?
- Can the proposed handle types preserve non-dispatchable Vulkan handle width on 32-bit Android and other 32-bit targets?

### Resolution Proposals

**Hypothesis:** The public Ganesh C shim and managed binding predate the external Vulkan swapchain synchronization contract, so they can wrap an image and submit ordinary work but cannot express the caller-owned acquire/present semaphore and image-state transitions required for safe presentation.

1. **Add an additive Ganesh Vulkan presentation interop layer** — fix, confidence 0.90 (90%), cost/xl, validated=untested
   - Add the required mono/skia C API and managed wrappers for borrowed acquire waits, queued completion signals, requested final layout and queue-family state, and a checked flush/submit result. Preserve existing signatures and document resource retirement and ABI-safe handle widths.
2. **Use an existing Graphite presentation path where applicable** — alternative, confidence 0.65 (65%), cost/l, validated=untested
   - Evaluate the related Graphite presentation interop work for applications that can migrate away from Ganesh; this is an alternative architecture, not a replacement for the requested Ganesh API.

**Recommended proposal:** Add an additive Ganesh Vulkan presentation interop layer

**Why:** It directly addresses the requested consumer-owned swapchain contract while preserving existing ABI and making the native flush and submit outcomes observable. The change is cross-layer and design-heavy, so it needs maintainer/API review and source-native validation before implementation.

## Recommendations

### Actionability

| Field | Value |
|-------|-------|
| Suggested action | needs-investigation |
| Confidence | 0.94 (94%) |
| Reason | The request is technically detailed and supported by a contract audit, but implementation requires coordinated native C API and managed API design, upstream capability confirmation, and physical Vulkan validation. |
| Suggested repro platform | windows |

### Automatable Actions

| Type | Risk | Confidence | Description | Details |
|------|------|------------|-------------|---------|
| update-labels | low | 0.99 (99%) | Apply feature-request, core SkiaSharp, Windows, Android, Vulkan, compatibility, reliability, and triaged labels. | labels=type/feature-request, area/SkiaSharp, os/Windows-Classic, os/Android, backend/Vulkan, tenet/compatibility, tenet/reliability, triage/triaged |
| link-related | low | 0.95 (95%) | Cross-reference the related Ganesh Direct3D presentation handoff request. | linkedIssue=#5988 |
| link-related | low | 0.92 (92%) | Cross-reference the related Graphite presentation interop request. | linkedIssue=#5810 |

<details>
<summary>Raw JSON</summary>

```json
{
  "meta": {
    "schemaVersion": "1.0",
    "number": 5977,
    "repo": "mono/SkiaSharp",
    "analyzedAt": "2026-12-06T04:30:00Z",
    "currentLabels": []
  },
  "summary": "The reporter requests additive public Ganesh Vulkan presentation APIs for external acquire and completion semaphores, image layout and queue-family handoff, and a checked submit result when using SkiaSharp 4.158.1 or 4.159.0 on Windows x64 and Android ARM64.",
  "classification": {
    "type": {
      "value": "type/feature-request",
      "confidence": 0.99
    },
    "area": {
      "value": "area/SkiaSharp",
      "confidence": 0.98
    },
    "platforms": [
      "os/Windows-Classic",
      "os/Android"
    ],
    "backends": [
      "backend/Vulkan"
    ],
    "tenets": [
      "tenet/compatibility",
      "tenet/reliability"
    ]
  },
  "evidence": {
    "reproEvidence": {
      "stepsToReproduce": [
        "Run the linked GaneshVulkanContract fixture on Windows with .NET 10 and AuditSkiaVersion=4.158.1.",
        "Run the same fixture with AuditSkiaVersion=4.159.0.",
        "Inspect the managed signatures and loaded native exports; the fixture enumerates ordinary flush and void submit APIs without attempting unsupported presentation."
      ],
      "environmentDetails": "Windows x64 with an RTX 5090 and Android ARM64 with an Adreno 750 were used for private-image and platform-surface qualification; the issue reports .NET 10 and SkiaSharp 4.158.1/4.159.0.",
      "relatedIssues": [
        252,
        4721,
        4729,
        5810,
        5988
      ],
      "repoLinks": [
        {
          "url": "https://github.com/ProGraMajster/ModernFormsNext/tree/e2b7520baba645fb72415aeb8ed2d5e25255ef4a/scripts/tests/fixtures/GpuQualification/GaneshVulkanContract",
          "description": "Standalone fixture that audits the managed signatures and native exports for the Ganesh Vulkan contract."
        },
        {
          "url": "https://github.com/ProGraMajster/ModernFormsNext/blob/e2b7520baba645fb72415aeb8ed2d5e25255ef4a/docs/development/2.0.0/MODERNFORMSNEXT-2.0.0-VULKAN-INTEROP-STRATEGY.md",
          "description": "Technical evidence and draft contract for external Vulkan acquire/present ownership."
        },
        {
          "url": "https://github.com/ProGraMajster/ModernFormsNext/blob/4119e98cd1e614b150c891041e6da31382aaca88/docs/development/2.0.0/MODERNFORMSNEXT-2.0.0-GANESH-PRESENTATION-INTEROP.md",
          "description": "Follow-up contract notes separating Ganesh flush result and submit behavior."
        }
      ]
    },
    "versionAnalysis": {
      "mentionedVersions": [
        "4.158.1",
        "4.159.0"
      ],
      "currentRelevance": "likely",
      "relevanceReason": "The current binding still exposes the same basic Ganesh flush and submit surface and the requested Vulkan synchronization contract is not present in the checked-out source."
    }
  },
  "analysis": {
    "summary": "This is a well-specified additive API request for external Vulkan presentation ownership in the Ganesh backend. Current GRContext exposes void flush operations and a managed void Submit even though the generated P/Invoke declaration returns the native submit boolean; Vulkan backend wrapping exposes image metadata but no borrowed acquire/completion semaphore or mutable presentation state. Implementing the requested contract requires coordinated mono/skia C API additions, generated bindings, managed wrappers, ABI-safe Vulkan handle-width choices, and physical validation on the stated platforms.",
    "rationale": "The issue asks for missing public functionality rather than reporting incorrect behavior, and it includes a standalone contract audit plus platform qualification details. The requested operations are Vulkan-specific but belong to the core SkiaSharp Ganesh bindings, so the primary labels are type/feature-request, area/SkiaSharp, backend/Vulkan, and the two tested platforms. The synchronization and ownership requirements make compatibility and reliability relevant. The existing Graphite presentation work is related but is a separate API model and does not close this Ganesh request.",
    "keySignals": [
      {
        "text": "Public Ganesh APIs lack the external semaphore wait/signal and final layout and queue family contract needed to present that image.",
        "source": "issue body",
        "interpretation": "The requested capability is absent from the public API, not a bug in an existing call."
      },
      {
        "text": "Managed GRContext.Submit(bool) also discards the native submission result.",
        "source": "issue body and comment #1",
        "interpretation": "The managed API loses information already available from the native export, motivating an additive checked submit API."
      },
      {
        "text": "The source exposes gr_direct_context_flush, gr_direct_context_flush_and_submit, gr_direct_context_flush_surface, and gr_direct_context_submit; GRContext.Flush is void and GRContext.Submit is void.",
        "source": "binding/SkiaSharp/GRContext.cs:245-264 and binding/SkiaSharp/Generated/SkiaApi_include_c_gr_context_h.generated.cs:551-628, 994-1014",
        "interpretation": "The current Ganesh managed surface cannot return flush/submit status or pass external synchronization parameters."
      }
    ],
    "codeInvestigation": [
      {
        "file": "binding/SkiaSharp/GRContext.cs",
        "lines": "241-264",
        "finding": "GRContext.Flush(bool, bool) calls only the existing void flush/flush-and-submit exports, and GRContext.Submit(bool) invokes the native boolean export but discards its return value.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/GRVkBackendContext.cs",
        "lines": "43-123",
        "finding": "The Vulkan backend context carries instance, device, queue, queue-family, extension, feature, and loader handles, but has no external semaphore or presentation-state fields.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/Generated/GRVkImageInfo.generated.cs",
        "lines": "17-130",
        "finding": "The wrapped Vulkan image descriptor models the image handle and current image metadata, but not acquire/present semaphores or a mutable final layout and queue-family handoff contract.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/Gpu/Graphite/SKGraphiteContext.cs",
        "lines": "319-344",
        "finding": "The existing Graphite API supports recording insertion and submit, but its public insertion options do not expose the requested Ganesh Vulkan acquire/present synchronization contract in this checkout.",
        "relevance": "related"
      },
      {
        "file": "binding/SkiaSharp/GRBackendRenderTarget.cs",
        "lines": "54-64, 112-122",
        "finding": "Ganesh can wrap a Vulkan image as a backend render target, confirming private or externally created image wrapping exists without a corresponding presentation synchronization API.",
        "relevance": "context"
      }
    ],
    "workarounds": [
      "There is no direct public Ganesh workaround for presenting a caller-owned Vulkan swapchain image with external semaphores and explicit final ownership state.",
      "Applications can continue using the existing Ganesh APIs for offscreen or privately owned Vulkan images, but must not treat that path as a valid swapchain acquire/present handoff.",
      "The related Graphite presentation interop work may be an alternative for applications able to adopt Graphite, but the currently checked-out public Graphite surface does not yet provide the complete requested contract."
    ],
    "nextQuestions": [
      "Which exact upstream Skia Ganesh APIs and version should the mono/skia C shim target for borrowed Vulkan semaphores and mutable image state?",
      "Should the checked flush result expose both native success and whether semaphore signals were scheduled, as described in the issue comment?",
      "What ownership and retirement rules will the managed API document for semaphores, swapchain images, queue-family transitions, resize, and device loss?",
      "Can the proposed handle types preserve non-dispatchable Vulkan handle width on 32-bit Android and other 32-bit targets?"
    ],
    "resolution": {
      "hypothesis": "The public Ganesh C shim and managed binding predate the external Vulkan swapchain synchronization contract, so they can wrap an image and submit ordinary work but cannot express the caller-owned acquire/present semaphore and image-state transitions required for safe presentation.",
      "proposals": [
        {
          "title": "Add an additive Ganesh Vulkan presentation interop layer",
          "description": "Add the required mono/skia C API and managed wrappers for borrowed acquire waits, queued completion signals, requested final layout and queue-family state, and a checked flush/submit result. Preserve existing signatures and document resource retirement and ABI-safe handle widths.",
          "category": "fix",
          "validated": "untested",
          "confidence": 0.9,
          "effort": "cost/xl"
        },
        {
          "title": "Use an existing Graphite presentation path where applicable",
          "description": "Evaluate the related Graphite presentation interop work for applications that can migrate away from Ganesh; this is an alternative architecture, not a replacement for the requested Ganesh API.",
          "category": "alternative",
          "validated": "untested",
          "confidence": 0.65,
          "effort": "cost/l"
        }
      ],
      "recommendedProposal": "Add an additive Ganesh Vulkan presentation interop layer",
      "recommendedReason": "It directly addresses the requested consumer-owned swapchain contract while preserving existing ABI and making the native flush and submit outcomes observable. The change is cross-layer and design-heavy, so it needs maintainer/API review and source-native validation before implementation."
    }
  },
  "output": {
    "actionability": {
      "suggestedAction": "needs-investigation",
      "confidence": 0.94,
      "reason": "The request is technically detailed and supported by a contract audit, but implementation requires coordinated native C API and managed API design, upstream capability confirmation, and physical Vulkan validation.",
      "suggestedReproPlatform": "windows"
    },
    "actions": [
      {
        "type": "update-labels",
        "description": "Apply feature-request, core SkiaSharp, Windows, Android, Vulkan, compatibility, reliability, and triaged labels.",
        "risk": "low",
        "confidence": 0.99,
        "labels": [
          "type/feature-request",
          "area/SkiaSharp",
          "os/Windows-Classic",
          "os/Android",
          "backend/Vulkan",
          "tenet/compatibility",
          "tenet/reliability",
          "triage/triaged"
        ]
      },
      {
        "type": "link-related",
        "description": "Cross-reference the related Ganesh Direct3D presentation handoff request.",
        "risk": "low",
        "confidence": 0.95,
        "linkedIssue": 5988
      },
      {
        "type": "link-related",
        "description": "Cross-reference the related Graphite presentation interop request.",
        "risk": "low",
        "confidence": 0.92,
        "linkedIssue": 5810
      }
    ]
  }
}
```

</details>
