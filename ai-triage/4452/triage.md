# Issue Triage Report — #4452

| Field | Value |
|-------|-------|
| Repository | mono/SkiaSharp |
| Analyzed | 2026-11-12T04:18:41Z |
| Type | type/bug (0.99 (99%)) |
| Area | area/SkiaSharp (0.98 (98%)) |
| Suggested action | ready-to-fix (0.98 (98%)) |

**Issue Summary:** The issue reports that SKImage, SKSurface, and SKData release-proc factory overloads permanently retain a delegate and its captured context when their native factory fails before creating an object.

**Analysis:** The factories allocate a GCHandle through DelegateProxies.Create before calling native creation. Their release proxies free that handle only when native later destroys a successfully created object; a null factory result has no native owner and bypasses the proxy, leaving the delegate and captured context rooted for the process lifetime.

**Recommendations:** **ready-to-fix** — The source and empirical evidence identify the exact missing cleanup condition, and linked open pull requests demonstrate an implementation path.

---

## Classification

| Field | Value |
|-------|-------|
| Type | type/bug |
| Area | area/SkiaSharp |
| Platforms | — |
| Backends | — |
| Tenets | tenet/performance |
| Perf | perf/memory-leak |
| Partner | — |
| Current labels | tenet/performance, partner/agentic-workflows, perf/memory-leak |

## Evidence

### Reproduction

1. Create a release delegate that captures a tracked context object.
2. Call SKImage.FromPixels with an invalid pixmap or SKSurface.Create with an invalid rowBytes so native creation fails.
3. Force garbage collection and observe that the tracked context remains alive, unlike a successful create-and-dispose control.

**Related issues:** #4805

**Repository links:**
- https://github.com/mono/SkiaSharp/pull/4453 — Open fix PR linked from this issue.
- https://github.com/mono/SkiaSharp/pull/5229 — Open PR also linked as closing this issue.
- https://github.com/mono/SkiaSharp/issues/4805 — Related report covering the same failed-native-create GCHandle leak pattern.

### Bug Signals

| Field | Value |
|-------|-------|
| Severity | high |
| Regression claimed | False |
| Error type | memory-leak |
| Error message | A GCHandle allocated for a release delegate is never freed when the native factory returns null. |
| Repro quality | complete |
| Target frameworks | — |

### Fix Status

| Field | Value |
|-------|-------|
| Likely fixed | False |
| Confidence | 0.98 (98%) |
| Reason | Two linked pull requests are open, not merged, so no shipped fix is evidenced. |
| Related PRs | #4453, #5229 |
| Related commits | — |
| Fixed in version | — |

## Analysis

### Technical Summary

The factories allocate a GCHandle through DelegateProxies.Create before calling native creation. Their release proxies free that handle only when native later destroys a successfully created object; a null factory result has no native owner and bypasses the proxy, leaving the delegate and captured context rooted for the process lifetime.

### Rationale

This is a framework defect rather than caller misuse: the public factories promise null on failure but allocate managed ownership state before the native call. The issue supplies an empirical weak-reference reproduction, and the current source retains the same failure path. The affected code is platform-neutral managed SkiaSharp code and concerns permanent memory retention, so it is classified as a high-severity memory-leak bug in area/SkiaSharp.

### Key Signals

- "The weak-reference probe reports 50 of 50 captured contexts alive after failed SKImage.FromPixels and SKSurface.Create calls, while successful create-and-dispose controls collect normally." — **issue body** (The leak is empirically demonstrated on the native-factory failure path.)
- "Two open pull requests, #4453 and #5229, are configured to close this issue." — **GitHub issue metadata** (A concrete remedy is already under active review, but it is not yet shipped.)

### Code Investigation

| File | Lines | Relevance | Finding |
|------|-------|-----------|---------|
| `binding/Binding.Shared/DelegateProxies.shared.cs` | 23-34 | direct | DelegateProxies.Create allocates a GCHandle for every non-null managed delegate and returns its pointer as the native context. |
| `binding/SkiaSharp/DelegateProxies.cs` | 78-135 | direct | The SKData, SKImage raster, SKImage texture, and SKSurface release proxies call gch.Free only when native invokes the release callback. |
| `binding/SkiaSharp/SKImage.cs` | 265-278, 600-617 | direct | FromPixels and FromTexture allocate a delegate handle with DelegateProxies.Create, pass it to native creation, and return the resulting object without freeing the handle when GetObject returns null. |
| `binding/SkiaSharp/SKSurface.cs` | 207-218 | direct | The raster-direct Create overload follows the same allocation and return pattern without a null-result cleanup path. |
| `binding/SkiaSharp/SKData.cs` | 316-323 | direct | The release-proc Create overload allocates a delegate handle, passes it to sk_data_new_with_proc, and directly returns GetObject without failure cleanup. |

### Workarounds

- Avoid invoking a release-proc factory with inputs known to be invalid; there is no general caller-side workaround that preserves the zero-copy ownership contract after a factory failure.

### Next Questions

- Confirm whether every affected overload should free the returned GCHandle only when its native result is null.
- Verify that the existing linked pull requests cover all four reported factory paths and include a regression test for failed creation.

### Resolution Proposals

**Hypothesis:** The missing ownership handoff check after native factory failure orphaned the GCHandle allocated for the managed release delegate.

1. **Free the delegate handle after failed native creation** — fix, confidence 0.98 (98%), cost/xs, validated=untested
   - Retain the GCHandle returned by DelegateProxies.Create and free it only if the corresponding native factory returns null or false. Preserve the existing native release-proxy ownership path on success.

**Recommended proposal:** Free the delegate handle after failed native creation

**Why:** It directly restores ownership symmetry without altering public APIs or changing the successful native-ownership path.

## Recommendations

### Actionability

| Field | Value |
|-------|-------|
| Suggested action | ready-to-fix |
| Confidence | 0.98 (98%) |
| Reason | The source and empirical evidence identify the exact missing cleanup condition, and linked open pull requests demonstrate an implementation path. |
| Suggested repro platform | linux |

### Automatable Actions

| Type | Risk | Confidence | Description | Details |
|------|------|------------|-------------|---------|
| update-labels | low | 0.99 (99%) | Apply the bug, managed-core, performance, memory-leak, and triaged labels. | labels=type/bug, area/SkiaSharp, tenet/performance, perf/memory-leak, triage/triaged |
| link-related | low | 0.93 (93%) | Cross-reference related issue #4805, which covers the same failed-native-create GCHandle leak pattern. | linkedIssue=#4805 |

<details>
<summary>Raw JSON</summary>

```json
{
  "meta": {
    "schemaVersion": "1.0",
    "number": 4452,
    "repo": "mono/SkiaSharp",
    "analyzedAt": "2026-11-12T04:18:41Z",
    "currentLabels": [
      "tenet/performance",
      "partner/agentic-workflows",
      "perf/memory-leak"
    ]
  },
  "summary": "The issue reports that SKImage, SKSurface, and SKData release-proc factory overloads permanently retain a delegate and its captured context when their native factory fails before creating an object.",
  "classification": {
    "type": {
      "value": "type/bug",
      "confidence": 0.99
    },
    "area": {
      "value": "area/SkiaSharp",
      "confidence": 0.98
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
      "severity": "high",
      "regressionClaimed": false,
      "errorType": "memory-leak",
      "errorMessage": "A GCHandle allocated for a release delegate is never freed when the native factory returns null.",
      "reproQuality": "complete"
    },
    "reproEvidence": {
      "stepsToReproduce": [
        "Create a release delegate that captures a tracked context object.",
        "Call SKImage.FromPixels with an invalid pixmap or SKSurface.Create with an invalid rowBytes so native creation fails.",
        "Force garbage collection and observe that the tracked context remains alive, unlike a successful create-and-dispose control."
      ],
      "relatedIssues": [
        4805
      ],
      "repoLinks": [
        {
          "url": "https://github.com/mono/SkiaSharp/pull/4453",
          "description": "Open fix PR linked from this issue."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/pull/5229",
          "description": "Open PR also linked as closing this issue."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/4805",
          "description": "Related report covering the same failed-native-create GCHandle leak pattern."
        }
      ]
    },
    "fixStatus": {
      "likelyFixed": false,
      "confidence": 0.98,
      "reason": "Two linked pull requests are open, not merged, so no shipped fix is evidenced.",
      "relatedPRs": [
        4453,
        5229
      ]
    }
  },
  "analysis": {
    "summary": "The factories allocate a GCHandle through DelegateProxies.Create before calling native creation. Their release proxies free that handle only when native later destroys a successfully created object; a null factory result has no native owner and bypasses the proxy, leaving the delegate and captured context rooted for the process lifetime.",
    "rationale": "This is a framework defect rather than caller misuse: the public factories promise null on failure but allocate managed ownership state before the native call. The issue supplies an empirical weak-reference reproduction, and the current source retains the same failure path. The affected code is platform-neutral managed SkiaSharp code and concerns permanent memory retention, so it is classified as a high-severity memory-leak bug in area/SkiaSharp.",
    "keySignals": [
      {
        "text": "The weak-reference probe reports 50 of 50 captured contexts alive after failed SKImage.FromPixels and SKSurface.Create calls, while successful create-and-dispose controls collect normally.",
        "source": "issue body",
        "interpretation": "The leak is empirically demonstrated on the native-factory failure path."
      },
      {
        "text": "Two open pull requests, #4453 and #5229, are configured to close this issue.",
        "source": "GitHub issue metadata",
        "interpretation": "A concrete remedy is already under active review, but it is not yet shipped."
      }
    ],
    "codeInvestigation": [
      {
        "file": "binding/Binding.Shared/DelegateProxies.shared.cs",
        "lines": "23-34",
        "finding": "DelegateProxies.Create allocates a GCHandle for every non-null managed delegate and returns its pointer as the native context.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/DelegateProxies.cs",
        "lines": "78-135",
        "finding": "The SKData, SKImage raster, SKImage texture, and SKSurface release proxies call gch.Free only when native invokes the release callback.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/SKImage.cs",
        "lines": "265-278, 600-617",
        "finding": "FromPixels and FromTexture allocate a delegate handle with DelegateProxies.Create, pass it to native creation, and return the resulting object without freeing the handle when GetObject returns null.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/SKSurface.cs",
        "lines": "207-218",
        "finding": "The raster-direct Create overload follows the same allocation and return pattern without a null-result cleanup path.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/SKData.cs",
        "lines": "316-323",
        "finding": "The release-proc Create overload allocates a delegate handle, passes it to sk_data_new_with_proc, and directly returns GetObject without failure cleanup.",
        "relevance": "direct"
      }
    ],
    "workarounds": [
      "Avoid invoking a release-proc factory with inputs known to be invalid; there is no general caller-side workaround that preserves the zero-copy ownership contract after a factory failure."
    ],
    "nextQuestions": [
      "Confirm whether every affected overload should free the returned GCHandle only when its native result is null.",
      "Verify that the existing linked pull requests cover all four reported factory paths and include a regression test for failed creation."
    ],
    "resolution": {
      "hypothesis": "The missing ownership handoff check after native factory failure orphaned the GCHandle allocated for the managed release delegate.",
      "proposals": [
        {
          "title": "Free the delegate handle after failed native creation",
          "description": "Retain the GCHandle returned by DelegateProxies.Create and free it only if the corresponding native factory returns null or false. Preserve the existing native release-proxy ownership path on success.",
          "category": "fix",
          "validated": "untested",
          "confidence": 0.98,
          "effort": "cost/xs"
        }
      ],
      "recommendedProposal": "Free the delegate handle after failed native creation",
      "recommendedReason": "It directly restores ownership symmetry without altering public APIs or changing the successful native-ownership path."
    }
  },
  "output": {
    "actionability": {
      "suggestedAction": "ready-to-fix",
      "confidence": 0.98,
      "reason": "The source and empirical evidence identify the exact missing cleanup condition, and linked open pull requests demonstrate an implementation path.",
      "suggestedReproPlatform": "linux"
    },
    "actions": [
      {
        "type": "update-labels",
        "description": "Apply the bug, managed-core, performance, memory-leak, and triaged labels.",
        "risk": "low",
        "confidence": 0.99,
        "labels": [
          "type/bug",
          "area/SkiaSharp",
          "tenet/performance",
          "perf/memory-leak",
          "triage/triaged"
        ]
      },
      {
        "type": "link-related",
        "description": "Cross-reference related issue #4805, which covers the same failed-native-create GCHandle leak pattern.",
        "risk": "low",
        "confidence": 0.93,
        "linkedIssue": 4805
      }
    ]
  }
}
```

</details>
