# Issue Triage Report — #4559

| Field | Value |
|-------|-------|
| Repository | mono/SkiaSharp |
| Analyzed | 2026-11-14T04:18:03Z |
| Type | type/feature-request (0.98 (98%)) |
| Area | area/SkiaSharp (0.96 (96%)) |
| Suggested action | needs-investigation (0.89 (89%)) |

**Issue Summary:** The reporter requests additive improvements to SKGraphiteImageCache: configurable capacity, a single-threaded lock-free option, mipmap-superset reuse, more precise image keys, optional statistics, and a more discoverable custom-provider surface.

**Analysis:** SKGraphiteImageCache is currently a sealed managed helper with a fixed 256-entry LRU cache. FindOrCreate always takes one global lock, keys entries by the source image UniqueId plus mipmapped flag, uploads only on an exact-key miss, and evicts by entry count. The existing CreateRecorder delegate hook already allows consumers to supply their own provider, while content-based keys would require confirming and exposing the needed Skia API through the native C shim.

**Recommendations:** **needs-investigation** — The request is valid and source-confirmed, but public API shape, single-thread safety boundaries, mipmap compatibility, and the companion native C API scope need design investigation before implementation.

---

## Classification

| Field | Value |
|-------|-------|
| Type | type/feature-request |
| Area | area/SkiaSharp |
| Platforms | — |
| Backends | — |
| Tenets | tenet/performance |
| Perf | perf/rendering |
| Partner | — |
| Current labels | type/feature-request |

## Evidence

### Reproduction

**Environment:** Graphite image-provider callback used with SKGraphiteContext.CreateRecorder; the requested cache improvements apply to Graphite-supported backends.

**Repository links:**
- https://github.com/mono/SkiaSharp/pull/3968 — Merged Graphite bindings PR that introduced SKGraphiteImageCache and its image-provider callback integration.
- https://github.com/mono/skia/pull/236 — Companion native Graphite binding work referenced by the originating Graphite PR.

## Analysis

### Technical Summary

SKGraphiteImageCache is currently a sealed managed helper with a fixed 256-entry LRU cache. FindOrCreate always takes one global lock, keys entries by the source image UniqueId plus mipmapped flag, uploads only on an exact-key miss, and evicts by entry count. The existing CreateRecorder delegate hook already allows consumers to supply their own provider, while content-based keys would require confirming and exposing the needed Skia API through the native C shim.

### Rationale

This is a forward-looking request for additive API and behavior improvements, not a report of incorrect output or a crash. The inspected managed implementation directly confirms each current limitation described in the issue, and the Graphite recorder API documents one recorder per thread, supporting further design investigation for an opt-in single-thread cache. The request has a clear managed implementation path for capacity and mipmap reuse, but byte accounting, key semantics, public API shape, and the proposed native export require design and feasibility review.

### Key Signals

- "Fixed size — private const int MaxCacheEntries = 256; is hardcoded; callers can't tune it for their working set." — **issue body** (A configurable capacity is an additive API request rather than a correctness defect.)
- "Skia gives each Recorder its own ImageProvider precisely so no synchronization is needed." — **issue body** (The requested lock-free option must remain opt-in and document the one-recorder-per-thread ownership requirement.)
- "The current cache is an LRU-capped (256), ref-counted memoization keyed on (UniqueId, mipmapped)." — **mono/SkiaSharp#3968** (The originating Graphite work confirms the intended current scope and provides the relevant implementation history.)

### Code Investigation

| File | Lines | Relevance | Finding |
|------|-------|-----------|---------|
| `binding/SkiaSharp/Gpu/Graphite/SKGraphiteImageCache.cs` | — | direct | The cache defines MaxCacheEntries as 256, protects both lookup/upload and disposal with cacheLock, uses (image.UniqueId, mipmapped) as its key, uploads on an exact-key miss, and evicts least-recently-used entries only when the entry count reaches the cap. |
| `binding/SkiaSharp/Gpu/Graphite/SKGraphiteContext.cs` | — | direct | CreateRecorder accepts an SKGraphiteFindOrCreateImageDelegate, creates the native image provider from it, and attaches the supplied cleanup callback to the recorder after successful creation. |
| `binding/SkiaSharp/Gpu/Graphite/SKGraphiteFindOrCreateImageDelegate.cs` | — | direct | The public delegate receives the recorder, source image, and mipmapped request and returns an SKImage, so consumers can already implement a custom cache without changing the existing API. |
| `binding/SkiaSharp/Gpu/Graphite/SKGraphiteRecorder.cs` | — | related | The recorder documentation states that a recorder is not thread-safe and should be used one per thread; its disposal path invokes the image-provider cleanup callback before deleting the native recorder. |

### Workarounds

- Use the existing SKGraphiteFindOrCreateImageDelegate passed to SKGraphiteContext.CreateRecorder to provide an application-specific cache with an appropriate capacity and synchronization policy.
- Use one recorder and one provider/cache per thread, consistent with the recorder documentation, when avoiding cross-thread cache synchronization is important.

### Next Questions

- Should capacity remain entry-count based, add a separate byte-budget mode, or support both without obscuring eviction semantics?
- Does the checked-in Skia revision expose SkTiledImageUtils::GetImageKeyValues to the C shim with a stable representation suitable for an additive managed API?
- Can mipmapped entries always be safely reused for non-mipmapped requests across all supported Graphite backends and source image types?
- Should cache statistics and a custom-provider abstraction be part of the initial change or tracked as follow-up API design work?

### Resolution Proposals

**Hypothesis:** The built-in cache was intentionally introduced as a small safe default, but its fixed locking, entry-count policy, and coarse key now limit applications with larger or performance-sensitive Graphite image workloads.

1. **Design additive managed cache configuration and mipmap reuse** — fix, confidence 0.88 (88%), cost/m
   - Add a capacity-configuring overload or property that preserves the 256-entry default, document any single-thread-only variant or option, and add non-mipmapped lookup fallback to a cached mipmapped entry after verifying Graphite semantics and native reference ownership.
2. **Use a custom image-provider delegate now** — workaround, confidence 0.90 (90%), cost/s
   - Consumers needing a different capacity or synchronization model can supply their own implementation through the existing CreateRecorder image-provider delegate while a reusable built-in API is designed.
3. **Investigate content-key and byte-budget support with the native API** — investigation, confidence 0.78 (78%), cost/l
   - Confirm the pinned Skia API, define C-shim ownership and ABI-safe data transport for image key values, and decide whether byte accounting can be accurate enough to expose as a public cache policy.

**Recommended proposal:** Design additive managed cache configuration and mipmap reuse

**Why:** It addresses the most concrete requests with a managed, additive change while preserving the existing default behavior; native content-key and byte-budget work can proceed only after an explicit API and feasibility review.

## Recommendations

### Actionability

| Field | Value |
|-------|-------|
| Suggested action | needs-investigation |
| Confidence | 0.89 (89%) |
| Reason | The request is valid and source-confirmed, but public API shape, single-thread safety boundaries, mipmap compatibility, and the companion native C API scope need design investigation before implementation. |
| Suggested repro platform | linux |

### Automatable Actions

| Type | Risk | Confidence | Description | Details |
|------|------|------------|-------------|---------|
| update-labels | low | 0.98 (98%) | Apply feature-request, SkiaSharp, and rendering-performance labels. | labels=type/feature-request, area/SkiaSharp, tenet/performance, perf/rendering |
| link-related | low | 0.96 (96%) | Link the originating Graphite bindings work in #3968 as related context. | linkedIssue=#3968 |

<details>
<summary>Raw JSON</summary>

```json
{
  "meta": {
    "schemaVersion": "1.0",
    "number": 4559,
    "repo": "mono/SkiaSharp",
    "analyzedAt": "2026-11-14T04:18:03Z",
    "currentLabels": [
      "type/feature-request"
    ]
  },
  "summary": "The reporter requests additive improvements to SKGraphiteImageCache: configurable capacity, a single-threaded lock-free option, mipmap-superset reuse, more precise image keys, optional statistics, and a more discoverable custom-provider surface.",
  "classification": {
    "type": {
      "value": "type/feature-request",
      "confidence": 0.98
    },
    "area": {
      "value": "area/SkiaSharp",
      "confidence": 0.96
    },
    "tenets": [
      "tenet/performance"
    ],
    "perf": [
      "perf/rendering"
    ]
  },
  "evidence": {
    "reproEvidence": {
      "environmentDetails": "Graphite image-provider callback used with SKGraphiteContext.CreateRecorder; the requested cache improvements apply to Graphite-supported backends.",
      "repoLinks": [
        {
          "url": "https://github.com/mono/SkiaSharp/pull/3968",
          "description": "Merged Graphite bindings PR that introduced SKGraphiteImageCache and its image-provider callback integration."
        },
        {
          "url": "https://github.com/mono/skia/pull/236",
          "description": "Companion native Graphite binding work referenced by the originating Graphite PR."
        }
      ]
    }
  },
  "analysis": {
    "summary": "SKGraphiteImageCache is currently a sealed managed helper with a fixed 256-entry LRU cache. FindOrCreate always takes one global lock, keys entries by the source image UniqueId plus mipmapped flag, uploads only on an exact-key miss, and evicts by entry count. The existing CreateRecorder delegate hook already allows consumers to supply their own provider, while content-based keys would require confirming and exposing the needed Skia API through the native C shim.",
    "rationale": "This is a forward-looking request for additive API and behavior improvements, not a report of incorrect output or a crash. The inspected managed implementation directly confirms each current limitation described in the issue, and the Graphite recorder API documents one recorder per thread, supporting further design investigation for an opt-in single-thread cache. The request has a clear managed implementation path for capacity and mipmap reuse, but byte accounting, key semantics, public API shape, and the proposed native export require design and feasibility review.",
    "keySignals": [
      {
        "text": "Fixed size — private const int MaxCacheEntries = 256; is hardcoded; callers can't tune it for their working set.",
        "source": "issue body",
        "interpretation": "A configurable capacity is an additive API request rather than a correctness defect."
      },
      {
        "text": "Skia gives each Recorder its own ImageProvider precisely so no synchronization is needed.",
        "source": "issue body",
        "interpretation": "The requested lock-free option must remain opt-in and document the one-recorder-per-thread ownership requirement."
      },
      {
        "text": "The current cache is an LRU-capped (256), ref-counted memoization keyed on (UniqueId, mipmapped).",
        "source": "mono/SkiaSharp#3968",
        "interpretation": "The originating Graphite work confirms the intended current scope and provides the relevant implementation history."
      }
    ],
    "codeInvestigation": [
      {
        "file": "binding/SkiaSharp/Gpu/Graphite/SKGraphiteImageCache.cs",
        "finding": "The cache defines MaxCacheEntries as 256, protects both lookup/upload and disposal with cacheLock, uses (image.UniqueId, mipmapped) as its key, uploads on an exact-key miss, and evicts least-recently-used entries only when the entry count reaches the cap.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/Gpu/Graphite/SKGraphiteContext.cs",
        "finding": "CreateRecorder accepts an SKGraphiteFindOrCreateImageDelegate, creates the native image provider from it, and attaches the supplied cleanup callback to the recorder after successful creation.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/Gpu/Graphite/SKGraphiteFindOrCreateImageDelegate.cs",
        "finding": "The public delegate receives the recorder, source image, and mipmapped request and returns an SKImage, so consumers can already implement a custom cache without changing the existing API.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/Gpu/Graphite/SKGraphiteRecorder.cs",
        "finding": "The recorder documentation states that a recorder is not thread-safe and should be used one per thread; its disposal path invokes the image-provider cleanup callback before deleting the native recorder.",
        "relevance": "related"
      }
    ],
    "workarounds": [
      "Use the existing SKGraphiteFindOrCreateImageDelegate passed to SKGraphiteContext.CreateRecorder to provide an application-specific cache with an appropriate capacity and synchronization policy.",
      "Use one recorder and one provider/cache per thread, consistent with the recorder documentation, when avoiding cross-thread cache synchronization is important."
    ],
    "nextQuestions": [
      "Should capacity remain entry-count based, add a separate byte-budget mode, or support both without obscuring eviction semantics?",
      "Does the checked-in Skia revision expose SkTiledImageUtils::GetImageKeyValues to the C shim with a stable representation suitable for an additive managed API?",
      "Can mipmapped entries always be safely reused for non-mipmapped requests across all supported Graphite backends and source image types?",
      "Should cache statistics and a custom-provider abstraction be part of the initial change or tracked as follow-up API design work?"
    ],
    "resolution": {
      "hypothesis": "The built-in cache was intentionally introduced as a small safe default, but its fixed locking, entry-count policy, and coarse key now limit applications with larger or performance-sensitive Graphite image workloads.",
      "proposals": [
        {
          "title": "Design additive managed cache configuration and mipmap reuse",
          "description": "Add a capacity-configuring overload or property that preserves the 256-entry default, document any single-thread-only variant or option, and add non-mipmapped lookup fallback to a cached mipmapped entry after verifying Graphite semantics and native reference ownership.",
          "category": "fix",
          "confidence": 0.88,
          "effort": "cost/m"
        },
        {
          "title": "Use a custom image-provider delegate now",
          "description": "Consumers needing a different capacity or synchronization model can supply their own implementation through the existing CreateRecorder image-provider delegate while a reusable built-in API is designed.",
          "category": "workaround",
          "confidence": 0.9,
          "effort": "cost/s"
        },
        {
          "title": "Investigate content-key and byte-budget support with the native API",
          "description": "Confirm the pinned Skia API, define C-shim ownership and ABI-safe data transport for image key values, and decide whether byte accounting can be accurate enough to expose as a public cache policy.",
          "category": "investigation",
          "confidence": 0.78,
          "effort": "cost/l"
        }
      ],
      "recommendedProposal": "Design additive managed cache configuration and mipmap reuse",
      "recommendedReason": "It addresses the most concrete requests with a managed, additive change while preserving the existing default behavior; native content-key and byte-budget work can proceed only after an explicit API and feasibility review."
    }
  },
  "output": {
    "actionability": {
      "suggestedAction": "needs-investigation",
      "confidence": 0.89,
      "reason": "The request is valid and source-confirmed, but public API shape, single-thread safety boundaries, mipmap compatibility, and the companion native C API scope need design investigation before implementation.",
      "suggestedReproPlatform": "linux"
    },
    "actions": [
      {
        "type": "update-labels",
        "description": "Apply feature-request, SkiaSharp, and rendering-performance labels.",
        "risk": "low",
        "confidence": 0.98,
        "labels": [
          "type/feature-request",
          "area/SkiaSharp",
          "tenet/performance",
          "perf/rendering"
        ]
      },
      {
        "type": "link-related",
        "description": "Link the originating Graphite bindings work in #3968 as related context.",
        "risk": "low",
        "confidence": 0.96,
        "linkedIssue": 3968
      }
    ]
  }
}
```

</details>
