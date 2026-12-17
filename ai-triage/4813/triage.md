# Issue Triage Report — #4813

| Field | Value |
|-------|-------|
| Repository | mono/SkiaSharp |
| Analyzed | 2026-12-12T04:30:00Z |
| Type | type/bug (0.99 (99%)) |
| Area | area/SkiaSharp.HarfBuzz (0.99 (99%)) |
| Suggested action | close-as-duplicate (0.99 (99%)) |

**Issue Summary:** The reporter describes a native SKStreamAsset handle leak in SkiaSharp.HarfBuzz BlobExtensions.ToHarfBuzzBlob when a stream has no native memory base, with an empirically verified regression test and a linked fix pull request.

**Analysis:** The defect is an inconsistent ownership contract in ToHarfBuzzBlob: the memory-backed callback disposes the consumed SKStreamAsset, while the copy-path callback must also dispose the asset after freeing its copied buffer. The current source has the asset disposal in the copy-path callback, and the regression test verifies that a non-memory-backed SKManagedStream is disposed when the Blob is released.

**Recommendations:** **close-as-duplicate** — The issue exactly duplicates #4709, whose fix was merged as PR #4710 and is present in the current source; close this report as a duplicate of the completed issue.

---

## Classification

| Field | Value |
|-------|-------|
| Type | type/bug |
| Area | area/SkiaSharp.HarfBuzz |
| Platforms | — |
| Backends | — |
| Tenets | tenet/performance |
| Perf | perf/memory-leak |
| Partner | — |
| Current labels | tenet/performance, partner/agentic-workflows, perf/memory-leak |

## Evidence

### Reproduction

1. Create a non-memory-backed SKManagedStream.
2. Call ToHarfBuzzBlob on the stream.
3. Dispose the returned Blob and check whether the source SKStreamAsset is disposed.

**Environment:** The issue body reports a managed-C# ownership bug and includes a red-to-green disposal regression test; no platform or target framework is specified.

**Related issues:** #4709, #4813

**Repository links:**
- https://github.com/mono/SkiaSharp/issues/4709 — Earlier identical report; closed as completed after the same ownership fix.
- https://github.com/mono/SkiaSharp/pull/4710 — Merged pull request fixing disposal in the non-memory-backed ToHarfBuzzBlob path.
- https://github.com/mono/SkiaSharp/pull/4814 — Open linked pull request associated with this report.

### Bug Signals

| Field | Value |
|-------|-------|
| Severity | medium |
| Regression claimed | False |
| Error type | memory-leak |
| Error message | SKStreamAsset native handle remains undisposed after ToHarfBuzzBlob releases a copied blob. |
| Repro quality | complete |
| Target frameworks | — |

### Version Analysis

| Field | Value |
|-------|-------|
| Mentioned versions | — |
| Worked in | — |
| Broke in | — |
| Current relevance | unlikely |
| Relevance reason | The checked-out source contains the disposal fix and regression test, and the same defect was previously fixed by merged PR #4710. |

### Fix Status

| Field | Value |
|-------|-------|
| Likely fixed | True |
| Confidence | 0.99 (99%) |
| Reason | BlobExtensions now disposes the asset in both release callbacks, SKShaper consumes the owned stream through this helper, and SKShaperTest includes a regression test asserting disposal. Earlier identical issue #4709 was closed after merged PR #4710. |
| Related PRs | #4710, #4814 |
| Related commits | — |
| Fixed in version | — |

## Analysis

### Technical Summary

The defect is an inconsistent ownership contract in ToHarfBuzzBlob: the memory-backed callback disposes the consumed SKStreamAsset, while the copy-path callback must also dispose the asset after freeing its copied buffer. The current source has the asset disposal in the copy-path callback, and the regression test verifies that a non-memory-backed SKManagedStream is disposed when the Blob is released.

### Rationale

This is a genuine framework memory-leak bug in the SkiaSharp.HarfBuzz area, not a caller usage error. The report is an exact duplicate of #4709, which was fixed by merged PR #4710; current source inspection confirms the fix and test, so the appropriate disposition is close-as-duplicate rather than repro or new implementation work.

### Key Signals

- "The copy branch frees only the copied buffer and never disposes asset." — **issue body** (Identifies the asymmetric ownership behavior causing the native handle leak.)
- "#4709 has the same title, defect description, and proposed disposal change, and was closed after PR #4710 merged." — **GitHub issue #4709 and linked PR** (Strong duplicate and fix evidence.)
- "The current copy-path release callback calls Marshal.FreeCoTaskMem(ptr) followed by asset.Dispose()." — **source/SkiaSharp.HarfBuzz/SkiaSharp.HarfBuzz/BlobExtensions.cs:34-39** (Current source contains the reported fix.)
- "ToHarfBuzzBlobDisposesNonMemoryBackedStream asserts the asset is disposed after Blob release." — **tests/Tests/SkiaSharp/SKShaperTest.cs:156-176** (A focused regression test covers the exact non-memory-backed path.)

### Code Investigation

| File | Lines | Relevance | Finding |
|------|-------|-----------|---------|
| `source/SkiaSharp.HarfBuzz/SkiaSharp.HarfBuzz/BlobExtensions.cs` | 16-43 | direct | ToHarfBuzzBlob creates a Blob from SKStreamAsset data; both the memory-backed and copied-buffer release callbacks dispose the consumed asset, while the copy path also frees its CoTaskMem buffer. |
| `source/SkiaSharp.HarfBuzz/SkiaSharp.HarfBuzz/SKShaper.cs` | 20-35 | related | SKShaper obtains an owned stream from Typeface.OpenStream and passes it to ToHarfBuzzBlob inside a using scope, exercising the helper's ownership callback. |
| `binding/SkiaSharp/SKTypeface.cs` | 350-365 | context | SKTypeface.OpenStream is the source of the stream asset consumed by the HarfBuzz shaping path. |
| `tests/Tests/SkiaSharp/SKShaperTest.cs` | 156-176 | direct | The regression test creates a non-memory-backed SKManagedStream, confirms GetMemoryBase is zero, releases the Blob, and asserts the source asset is disposed. |

### Workarounds

- Use a release containing merged PR #4710, or apply the equivalent disposal fix if consuming an older source package.

## Recommendations

### Actionability

| Field | Value |
|-------|-------|
| Suggested action | close-as-duplicate |
| Confidence | 0.99 (99%) |
| Reason | The issue exactly duplicates #4709, whose fix was merged as PR #4710 and is present in the current source; close this report as a duplicate of the completed issue. |
| Suggested repro platform | linux |

### Automatable Actions

| Type | Risk | Confidence | Description | Details |
|------|------|------------|-------------|---------|
| update-labels | low | 0.99 (99%) | Apply the bug, SkiaSharp.HarfBuzz, performance leak, and triaged labels. | labels=type/bug, area/SkiaSharp.HarfBuzz, tenet/performance, perf/memory-leak, triage/triaged |
| link-duplicate | medium | 0.99 (99%) | Link this report to the earlier identical issue #4709. | linkedIssue=#4709 |
| close-issue | medium | 0.99 (99%) | Close the issue as a duplicate of the completed fix tracked by #4709. | stateReason=not_planned |

<details>
<summary>Raw JSON</summary>

```json
{
  "meta": {
    "schemaVersion": "1.0",
    "number": 4813,
    "repo": "mono/SkiaSharp",
    "analyzedAt": "2026-12-12T04:30:00Z",
    "currentLabels": [
      "tenet/performance",
      "partner/agentic-workflows",
      "perf/memory-leak"
    ]
  },
  "summary": "The reporter describes a native SKStreamAsset handle leak in SkiaSharp.HarfBuzz BlobExtensions.ToHarfBuzzBlob when a stream has no native memory base, with an empirically verified regression test and a linked fix pull request.",
  "classification": {
    "type": {
      "value": "type/bug",
      "confidence": 0.99
    },
    "area": {
      "value": "area/SkiaSharp.HarfBuzz",
      "confidence": 0.99
    },
    "tenets": [
      "tenet/performance"
    ],
    "perf": [
      "perf/memory-leak"
    ]
  },
  "evidence": {
    "bugSignals": {
      "severity": "medium",
      "regressionClaimed": false,
      "errorType": "memory-leak",
      "errorMessage": "SKStreamAsset native handle remains undisposed after ToHarfBuzzBlob releases a copied blob.",
      "reproQuality": "complete"
    },
    "reproEvidence": {
      "stepsToReproduce": [
        "Create a non-memory-backed SKManagedStream.",
        "Call ToHarfBuzzBlob on the stream.",
        "Dispose the returned Blob and check whether the source SKStreamAsset is disposed."
      ],
      "environmentDetails": "The issue body reports a managed-C# ownership bug and includes a red-to-green disposal regression test; no platform or target framework is specified.",
      "relatedIssues": [
        4709,
        4813
      ],
      "repoLinks": [
        {
          "url": "https://github.com/mono/SkiaSharp/issues/4709",
          "description": "Earlier identical report; closed as completed after the same ownership fix."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/pull/4710",
          "description": "Merged pull request fixing disposal in the non-memory-backed ToHarfBuzzBlob path."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/pull/4814",
          "description": "Open linked pull request associated with this report."
        }
      ]
    },
    "versionAnalysis": {
      "mentionedVersions": [],
      "currentRelevance": "unlikely",
      "relevanceReason": "The checked-out source contains the disposal fix and regression test, and the same defect was previously fixed by merged PR #4710."
    },
    "fixStatus": {
      "likelyFixed": true,
      "confidence": 0.99,
      "reason": "BlobExtensions now disposes the asset in both release callbacks, SKShaper consumes the owned stream through this helper, and SKShaperTest includes a regression test asserting disposal. Earlier identical issue #4709 was closed after merged PR #4710.",
      "relatedPRs": [
        4710,
        4814
      ]
    }
  },
  "analysis": {
    "summary": "The defect is an inconsistent ownership contract in ToHarfBuzzBlob: the memory-backed callback disposes the consumed SKStreamAsset, while the copy-path callback must also dispose the asset after freeing its copied buffer. The current source has the asset disposal in the copy-path callback, and the regression test verifies that a non-memory-backed SKManagedStream is disposed when the Blob is released.",
    "rationale": "This is a genuine framework memory-leak bug in the SkiaSharp.HarfBuzz area, not a caller usage error. The report is an exact duplicate of #4709, which was fixed by merged PR #4710; current source inspection confirms the fix and test, so the appropriate disposition is close-as-duplicate rather than repro or new implementation work.",
    "keySignals": [
      {
        "text": "The copy branch frees only the copied buffer and never disposes asset.",
        "source": "issue body",
        "interpretation": "Identifies the asymmetric ownership behavior causing the native handle leak."
      },
      {
        "text": "#4709 has the same title, defect description, and proposed disposal change, and was closed after PR #4710 merged.",
        "source": "GitHub issue #4709 and linked PR",
        "interpretation": "Strong duplicate and fix evidence."
      },
      {
        "text": "The current copy-path release callback calls Marshal.FreeCoTaskMem(ptr) followed by asset.Dispose().",
        "source": "source/SkiaSharp.HarfBuzz/SkiaSharp.HarfBuzz/BlobExtensions.cs:34-39",
        "interpretation": "Current source contains the reported fix."
      },
      {
        "text": "ToHarfBuzzBlobDisposesNonMemoryBackedStream asserts the asset is disposed after Blob release.",
        "source": "tests/Tests/SkiaSharp/SKShaperTest.cs:156-176",
        "interpretation": "A focused regression test covers the exact non-memory-backed path."
      }
    ],
    "codeInvestigation": [
      {
        "file": "source/SkiaSharp.HarfBuzz/SkiaSharp.HarfBuzz/BlobExtensions.cs",
        "lines": "16-43",
        "finding": "ToHarfBuzzBlob creates a Blob from SKStreamAsset data; both the memory-backed and copied-buffer release callbacks dispose the consumed asset, while the copy path also frees its CoTaskMem buffer.",
        "relevance": "direct"
      },
      {
        "file": "source/SkiaSharp.HarfBuzz/SkiaSharp.HarfBuzz/SKShaper.cs",
        "lines": "20-35",
        "finding": "SKShaper obtains an owned stream from Typeface.OpenStream and passes it to ToHarfBuzzBlob inside a using scope, exercising the helper's ownership callback.",
        "relevance": "related"
      },
      {
        "file": "binding/SkiaSharp/SKTypeface.cs",
        "lines": "350-365",
        "finding": "SKTypeface.OpenStream is the source of the stream asset consumed by the HarfBuzz shaping path.",
        "relevance": "context"
      },
      {
        "file": "tests/Tests/SkiaSharp/SKShaperTest.cs",
        "lines": "156-176",
        "finding": "The regression test creates a non-memory-backed SKManagedStream, confirms GetMemoryBase is zero, releases the Blob, and asserts the source asset is disposed.",
        "relevance": "direct"
      }
    ],
    "workarounds": [
      "Use a release containing merged PR #4710, or apply the equivalent disposal fix if consuming an older source package."
    ],
    "nextQuestions": []
  },
  "output": {
    "actionability": {
      "suggestedAction": "close-as-duplicate",
      "confidence": 0.99,
      "reason": "The issue exactly duplicates #4709, whose fix was merged as PR #4710 and is present in the current source; close this report as a duplicate of the completed issue.",
      "suggestedReproPlatform": "linux"
    },
    "actions": [
      {
        "type": "update-labels",
        "description": "Apply the bug, SkiaSharp.HarfBuzz, performance leak, and triaged labels.",
        "risk": "low",
        "confidence": 0.99,
        "labels": [
          "type/bug",
          "area/SkiaSharp.HarfBuzz",
          "tenet/performance",
          "perf/memory-leak",
          "triage/triaged"
        ]
      },
      {
        "type": "link-duplicate",
        "description": "Link this report to the earlier identical issue #4709.",
        "risk": "medium",
        "confidence": 0.99,
        "linkedIssue": 4709
      },
      {
        "type": "close-issue",
        "description": "Close the issue as a duplicate of the completed fix tracked by #4709.",
        "risk": "medium",
        "confidence": 0.99,
        "stateReason": "not_planned"
      }
    ]
  }
}
```

</details>
