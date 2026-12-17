# Issue Triage Report — #4567

| Field | Value |
|-------|-------|
| Repository | mono/SkiaSharp |
| Analyzed | 2026-11-18T04:17:40Z |
| Type | type/feature-request (0.98 (98%)) |
| Area | area/SkiaSharp (0.94 (94%)) |
| Suggested action | ready-to-fix (0.88 (88%)) |

**Issue Summary:** The reporter requests a supported Vulkan memory allocator abstraction that can be supplied to both Ganesh and Graphite while preserving SkiaSharp's current automatic allocator behavior after the m152 contract change.

**Analysis:** This is a well-specified Vulkan API feature request. The existing managed Ganesh context contains an internal allocator field in its generated native layout but GRVkBackendContext.ToNative never assigns it, and the Graphite managed native layout/context conversion exposes no allocator input. Existing code therefore preserves compatibility through native default allocator creation, but advanced callers cannot select or share an allocator.

**Recommendations:** **ready-to-fix** — The desired API, affected Ganesh and Graphite paths, compatibility constraints, and lifetime tests are specified, and an implementation PR is already open.

---

## Classification

| Field | Value |
|-------|-------|
| Type | type/feature-request |
| Area | area/SkiaSharp |
| Platforms | — |
| Backends | backend/Vulkan |
| Tenets | tenet/compatibility, tenet/reliability |
| Perf | — |
| Partner | — |
| Current labels | type/feature-request |

## Evidence

### Reproduction

1. Create a Vulkan backend context for Ganesh or Graphite.
2. Attempt to provide a caller-controlled Vulkan memory allocator.
3. Observe that the public managed API has no GRVkMemoryAllocator abstraction or allocator assignment path, while context creation relies on native default allocator setup.

**Environment:** Skia m152 Vulkan embedding contract; request covers Ganesh and Graphite and asks for Android, Linux, Windows, and Apple Vulkan consumer coverage.

**Repository links:**
- https://github.com/mono/skia/pull/236 — Graphite C API and native allocator setup
- https://github.com/mono/SkiaSharp/pull/3968 — Graphite managed bindings
- https://github.com/mono/skia/pull/300 — m152 Ganesh allocator compatibility fix
- https://github.com/mono/SkiaSharp/pull/4564 — m152 SkiaSharp update that added default allocator compatibility
- https://github.com/mono/SkiaSharp/pull/4585 — Open implementation PR for the requested GRVkMemoryAllocator managed binding

### Version Analysis

| Field | Value |
|-------|-------|
| Mentioned versions | m152 |
| Worked in | — |
| Broke in | — |
| Current relevance | likely |
| Relevance reason | The current checkout still exposes the native Ganesh allocator slot without a public managed allocator wrapper, and the Graphite managed backend context has no allocator property. |

## Analysis

### Technical Summary

This is a well-specified Vulkan API feature request. The existing managed Ganesh context contains an internal allocator field in its generated native layout but GRVkBackendContext.ToNative never assigns it, and the Graphite managed native layout/context conversion exposes no allocator input. Existing code therefore preserves compatibility through native default allocator creation, but advanced callers cannot select or share an allocator.

### Rationale

The issue explicitly asks for new public allocator APIs rather than reporting a failure in the current compatibility behavior, so type/feature-request is appropriate. The affected managed files are core SkiaSharp Vulkan bindings and both Ganesh and Graphite paths, making area/SkiaSharp and backend/Vulkan the most specific labels. Compatibility and reliability apply because allocator ownership and lifetime must preserve existing automatic creation while safely supporting shared native references.

### Key Signals

- "Expose a supported Vulkan allocator abstraction that can be shared by both Ganesh and Graphite while retaining automatic default creation for backward compatibility." — **issue body** (The requested API must add caller control without regressing existing callers.)
- "GRVkBackendContext.ToNative() therefore always leaves the allocator null." — **issue body** (The feature request identifies a concrete managed/native binding gap.)
- "Add GRVkMemoryAllocator managed binding (#4567)" — **open pull request #4585** (An implementation effort is already in progress, so the request has a concrete path to resolution.)

### Code Investigation

| File | Lines | Relevance | Finding |
|------|-------|-----------|---------|
| `binding/SkiaSharp/GRVkBackendContext.cs` | 14-125 | direct | GRVkBackendContext is IDisposable and converts Vulkan handles, extensions, features, and procedure callbacks to GRVkBackendContextNative, but it has no public MemoryAllocator property and ToNative does not populate the native allocator slot. |
| `binding/SkiaSharp/Generated/GRVkBackendContextNative.generated.cs` | 15-55 | direct | The generated Ganesh native layout already includes gr_vk_memory_allocator_t fMemoryAllocator between device features and the procedure callback, confirming the native ABI has an allocator slot even though the managed wrapper does not expose it. |
| `binding/SkiaSharp/Gpu/Graphite/SKGraphiteVkBackendContext.cs` | 14-141 | direct | The Graphite Vulkan managed context validates raw handles and converts them to SKGraphiteVkBackendContextNative, but provides no allocator property or allocator field in its conversion. |
| `binding/SkiaSharp/Generated/SKGraphiteVkBackendContextNative.generated.cs` | 13-53 | direct | The generated Graphite Vulkan backend context layout contains instance, devices, queue, API version, procedure callback, user data, and protected-context fields, but no memory allocator field. |
| `binding/SkiaSharp/GRContext.cs` | 74-101 | related | Ganesh Vulkan context creation accepts only GRVkBackendContext and options, so there is no alternate managed allocator input path. |

### Workarounds

- Continue relying on SkiaSharp's native default allocator creation when no custom allocator is required; this preserves current Ganesh and Graphite context creation behavior.
- For custom allocator policy, use a native integration or the implementation work in the open PR until a supported managed abstraction is released.

### Next Questions

- Should the public allocator wrapper be usable by both Ganesh and Graphite with one shared ownership model?
- Which public Skia allocator factory is supported on each target platform, especially Android versus non-Android Vulkan consumers?
- What explicit reference-counting and context-retention tests are required when the caller disposes the allocator before a context?

### Resolution Proposals

**Hypothesis:** A reference-counted native allocator wrapper and managed GRVkMemoryAllocator surface can fill the binding gap, provided both context paths retain the allocator independently of the caller and continue default creation when the property is unset.

1. **Add shared GRVkMemoryAllocator binding** — fix, confidence 0.90 (90%), cost/l
   - Expose a reference-counted native default allocator factory and managed GRVkMemoryAllocator wrapper, wire it into Ganesh and Graphite context conversion, and add lifetime and platform coverage tests.
2. **Keep native defaults only** — alternative, confidence 0.96 (96%), cost/xs
   - Continue creating the default allocator internally and document that custom allocator policy is unavailable to managed callers.

**Recommended proposal:** Add shared GRVkMemoryAllocator binding

**Why:** The request is specific, identifies the missing managed/native surfaces, and has an open implementation PR. A shared reference-counted abstraction addresses both backend paths without removing the current default behavior.

## Recommendations

### Actionability

| Field | Value |
|-------|-------|
| Suggested action | ready-to-fix |
| Confidence | 0.88 (88%) |
| Reason | The desired API, affected Ganesh and Graphite paths, compatibility constraints, and lifetime tests are specified, and an implementation PR is already open. |
| Suggested repro platform | linux |

### Automatable Actions

| Type | Risk | Confidence | Description | Details |
|------|------|------------|-------------|---------|
| update-labels | low | 0.95 (95%) | Apply feature-request, SkiaSharp, Vulkan, compatibility, reliability, and triaged labels. | labels=type/feature-request, area/SkiaSharp, backend/Vulkan, tenet/compatibility, tenet/reliability, triage/triaged |

<details>
<summary>Raw JSON</summary>

```json
{
  "meta": {
    "schemaVersion": "1.0",
    "number": 4567,
    "repo": "mono/SkiaSharp",
    "analyzedAt": "2026-11-18T04:17:40Z",
    "currentLabels": [
      "type/feature-request"
    ]
  },
  "summary": "The reporter requests a supported Vulkan memory allocator abstraction that can be supplied to both Ganesh and Graphite while preserving SkiaSharp's current automatic allocator behavior after the m152 contract change.",
  "classification": {
    "type": {
      "value": "type/feature-request",
      "confidence": 0.98
    },
    "area": {
      "value": "area/SkiaSharp",
      "confidence": 0.94
    },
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
        "Create a Vulkan backend context for Ganesh or Graphite.",
        "Attempt to provide a caller-controlled Vulkan memory allocator.",
        "Observe that the public managed API has no GRVkMemoryAllocator abstraction or allocator assignment path, while context creation relies on native default allocator setup."
      ],
      "environmentDetails": "Skia m152 Vulkan embedding contract; request covers Ganesh and Graphite and asks for Android, Linux, Windows, and Apple Vulkan consumer coverage.",
      "repoLinks": [
        {
          "url": "https://github.com/mono/skia/pull/236",
          "description": "Graphite C API and native allocator setup"
        },
        {
          "url": "https://github.com/mono/SkiaSharp/pull/3968",
          "description": "Graphite managed bindings"
        },
        {
          "url": "https://github.com/mono/skia/pull/300",
          "description": "m152 Ganesh allocator compatibility fix"
        },
        {
          "url": "https://github.com/mono/SkiaSharp/pull/4564",
          "description": "m152 SkiaSharp update that added default allocator compatibility"
        },
        {
          "url": "https://github.com/mono/SkiaSharp/pull/4585",
          "description": "Open implementation PR for the requested GRVkMemoryAllocator managed binding"
        }
      ]
    },
    "versionAnalysis": {
      "mentionedVersions": [
        "m152"
      ],
      "currentRelevance": "likely",
      "relevanceReason": "The current checkout still exposes the native Ganesh allocator slot without a public managed allocator wrapper, and the Graphite managed backend context has no allocator property."
    }
  },
  "analysis": {
    "summary": "This is a well-specified Vulkan API feature request. The existing managed Ganesh context contains an internal allocator field in its generated native layout but GRVkBackendContext.ToNative never assigns it, and the Graphite managed native layout/context conversion exposes no allocator input. Existing code therefore preserves compatibility through native default allocator creation, but advanced callers cannot select or share an allocator.",
    "codeInvestigation": [
      {
        "file": "binding/SkiaSharp/GRVkBackendContext.cs",
        "lines": "14-125",
        "finding": "GRVkBackendContext is IDisposable and converts Vulkan handles, extensions, features, and procedure callbacks to GRVkBackendContextNative, but it has no public MemoryAllocator property and ToNative does not populate the native allocator slot.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/Generated/GRVkBackendContextNative.generated.cs",
        "lines": "15-55",
        "finding": "The generated Ganesh native layout already includes gr_vk_memory_allocator_t fMemoryAllocator between device features and the procedure callback, confirming the native ABI has an allocator slot even though the managed wrapper does not expose it.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/Gpu/Graphite/SKGraphiteVkBackendContext.cs",
        "lines": "14-141",
        "finding": "The Graphite Vulkan managed context validates raw handles and converts them to SKGraphiteVkBackendContextNative, but provides no allocator property or allocator field in its conversion.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/Generated/SKGraphiteVkBackendContextNative.generated.cs",
        "lines": "13-53",
        "finding": "The generated Graphite Vulkan backend context layout contains instance, devices, queue, API version, procedure callback, user data, and protected-context fields, but no memory allocator field.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/GRContext.cs",
        "lines": "74-101",
        "finding": "Ganesh Vulkan context creation accepts only GRVkBackendContext and options, so there is no alternate managed allocator input path.",
        "relevance": "related"
      }
    ],
    "keySignals": [
      {
        "text": "Expose a supported Vulkan allocator abstraction that can be shared by both Ganesh and Graphite while retaining automatic default creation for backward compatibility.",
        "source": "issue body",
        "interpretation": "The requested API must add caller control without regressing existing callers."
      },
      {
        "text": "GRVkBackendContext.ToNative() therefore always leaves the allocator null.",
        "source": "issue body",
        "interpretation": "The feature request identifies a concrete managed/native binding gap."
      },
      {
        "text": "Add GRVkMemoryAllocator managed binding (#4567)",
        "source": "open pull request #4585",
        "interpretation": "An implementation effort is already in progress, so the request has a concrete path to resolution."
      }
    ],
    "rationale": "The issue explicitly asks for new public allocator APIs rather than reporting a failure in the current compatibility behavior, so type/feature-request is appropriate. The affected managed files are core SkiaSharp Vulkan bindings and both Ganesh and Graphite paths, making area/SkiaSharp and backend/Vulkan the most specific labels. Compatibility and reliability apply because allocator ownership and lifetime must preserve existing automatic creation while safely supporting shared native references.",
    "workarounds": [
      "Continue relying on SkiaSharp's native default allocator creation when no custom allocator is required; this preserves current Ganesh and Graphite context creation behavior.",
      "For custom allocator policy, use a native integration or the implementation work in the open PR until a supported managed abstraction is released."
    ],
    "nextQuestions": [
      "Should the public allocator wrapper be usable by both Ganesh and Graphite with one shared ownership model?",
      "Which public Skia allocator factory is supported on each target platform, especially Android versus non-Android Vulkan consumers?",
      "What explicit reference-counting and context-retention tests are required when the caller disposes the allocator before a context?"
    ],
    "resolution": {
      "hypothesis": "A reference-counted native allocator wrapper and managed GRVkMemoryAllocator surface can fill the binding gap, provided both context paths retain the allocator independently of the caller and continue default creation when the property is unset.",
      "proposals": [
        {
          "title": "Add shared GRVkMemoryAllocator binding",
          "description": "Expose a reference-counted native default allocator factory and managed GRVkMemoryAllocator wrapper, wire it into Ganesh and Graphite context conversion, and add lifetime and platform coverage tests.",
          "category": "fix",
          "confidence": 0.9,
          "effort": "cost/l"
        },
        {
          "title": "Keep native defaults only",
          "description": "Continue creating the default allocator internally and document that custom allocator policy is unavailable to managed callers.",
          "category": "alternative",
          "confidence": 0.96,
          "effort": "cost/xs"
        }
      ],
      "recommendedProposal": "Add shared GRVkMemoryAllocator binding",
      "recommendedReason": "The request is specific, identifies the missing managed/native surfaces, and has an open implementation PR. A shared reference-counted abstraction addresses both backend paths without removing the current default behavior."
    }
  },
  "output": {
    "actionability": {
      "suggestedAction": "ready-to-fix",
      "confidence": 0.88,
      "reason": "The desired API, affected Ganesh and Graphite paths, compatibility constraints, and lifetime tests are specified, and an implementation PR is already open.",
      "suggestedReproPlatform": "linux"
    },
    "actions": [
      {
        "type": "update-labels",
        "description": "Apply feature-request, SkiaSharp, Vulkan, compatibility, reliability, and triaged labels.",
        "risk": "low",
        "confidence": 0.95,
        "labels": [
          "type/feature-request",
          "area/SkiaSharp",
          "backend/Vulkan",
          "tenet/compatibility",
          "tenet/reliability",
          "triage/triaged"
        ]
      }
    ]
  }
}
```

</details>
