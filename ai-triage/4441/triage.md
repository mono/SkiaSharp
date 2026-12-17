# Issue Triage Report — #4441

| Field | Value |
|-------|-------|
| Repository | mono/SkiaSharp |
| Analyzed | 2026-11-04T04:18:39Z |
| Type | type/bug (0.99 (99%)) |
| Area | area/SkiaSharp (0.99 (99%)) |
| Suggested action | close-as-fixed (0.99 (99%)) |

**Issue Summary:** The report identifies a native SKData buffer retained until finalization whenever SKRuntimeEffectUniforms.Reset() replaces its internal uniform data buffer, causing repeated resets to accumulate native allocations.

**Analysis:** The original defect was an owned SKData field being overwritten during Reset without deterministic disposal. Current source now preserves the old reference, creates a replacement using its size, and disposes the old buffer; ToData returns a copy and SKData disposal unrefs its native handle.

**Recommendations:** **close-as-fixed** — The current implementation disposes the replaced SKData, and the identical issue #4782 was closed by merged PR #4783.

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

1. Create an SKRuntimeEffectUniforms instance with a non-empty uniform buffer.
2. Call Reset repeatedly before garbage collection runs.
3. Observe that each replaced native SKData buffer remains live until finalization.

**Related issues:** #4782

**Repository links:**
- https://github.com/mono/SkiaSharp/pull/4442 — Original open draft fix PR linked from the issue.
- https://github.com/mono/SkiaSharp/issues/4782 — Later duplicate report of the same Reset ownership defect, closed as fixed.
- https://github.com/mono/SkiaSharp/pull/4783 — Merged PR that disposes the replaced uniform buffer.

### Bug Signals

| Field | Value |
|-------|-------|
| Severity | medium |
| Regression claimed | False |
| Error type | memory-leak |
| Error message | The previous SKData buffer was replaced without deterministic disposal. |
| Repro quality | complete |
| Target frameworks | — |

### Version Analysis

| Field | Value |
|-------|-------|
| Mentioned versions | 4.152.0-rc.1 |
| Worked in | — |
| Broke in | — |
| Current relevance | unlikely |
| Relevance reason | The current Reset implementation allocates a replacement, then disposes the old SKData; the identical issue #4782 was closed by merged PR #4783 for milestone 4.152.0-rc.1. |

### Fix Status

| Field | Value |
|-------|-------|
| Likely fixed | True |
| Confidence | 0.99 (99%) |
| Reason | Current source contains the dispose-after-replace pattern, and #4782 was closed after merged PR #4783 implemented the same correction. |
| Related PRs | #4442, #4783 |
| Related commits | — |
| Fixed in version | 4.152.0-rc.1 |

## Analysis

### Technical Summary

The original defect was an owned SKData field being overwritten during Reset without deterministic disposal. Current source now preserves the old reference, creates a replacement using its size, and disposes the old buffer; ToData returns a copy and SKData disposal unrefs its native handle.

### Rationale

This is a core SkiaSharp bug because the ownership and replacement occur entirely within SKRuntimeEffectUniforms. It is not platform or backend specific. It affects native-memory behavior, so it warrants type/bug, tenet/performance, and perf/memory-leak; the current implementation and merged duplicate fix establish close-as-fixed with high confidence.

### Key Signals

- "data = SKData.Create (data.Size); old data never disposed" — **issue body** (The report identifies an owned native buffer overwritten without deterministic release.)
- "var old = data; data = SKData.Create (old.Size); old.Dispose ();" — **binding/SkiaSharp/SKRuntimeEffect.cs:395-397** (Current source has the required replacement-and-disposal sequence.)
- "#4782 was closed by merged PR #4783" — **GitHub issue #4782** (The identical defect has an accepted and merged fix.)

### Code Investigation

| File | Lines | Relevance | Finding |
|------|-------|-----------|---------|
| `binding/SkiaSharp/SKRuntimeEffect.cs` | 390-397 | direct | Reset exits for empty data, otherwise stores the current SKData, creates a replacement using the previous size, then disposes the previous instance. |
| `binding/SkiaSharp/SKRuntimeEffect.cs` | 441-446 | related | ToData returns SKData.CreateCopy of the backing data, so callers do not receive the internally owned SKData instance. |
| `binding/SkiaSharp/SKData.cs` | 42-45 | related | SKData's non-virtual reference-counted release path calls sk_data_unref on the native handle. |

**Error fingerprint:** `SKRuntimeEffectUniforms.Reset-undisposed-SKData-native-memory-leak`

### Workarounds

- Use a SkiaSharp release containing the merged #4783 correction; the current source has deterministic disposal in Reset.

### Resolution Proposals

**Hypothesis:** The previously reported native-memory accumulation resulted from overwriting an internally owned SKData field before disposing it.

1. **Close as fixed** — fix, confidence 0.99 (99%), cost/xs, validated=untested
   - Close this issue because current source contains the deterministic disposal sequence and the identical defect was fixed by merged PR #4783.

**Recommended proposal:** Close as fixed

**Why:** The fix is present in the checked-out source and corroborated by the closed duplicate issue and merged PR.

## Recommendations

### Actionability

| Field | Value |
|-------|-------|
| Suggested action | close-as-fixed |
| Confidence | 0.99 (99%) |
| Reason | The current implementation disposes the replaced SKData, and the identical issue #4782 was closed by merged PR #4783. |
| Suggested repro platform | linux |

### Automatable Actions

| Type | Risk | Confidence | Description | Details |
|------|------|------------|-------------|---------|
| update-labels | low | 0.99 (99%) | Apply the core bug and memory-leak classification labels. | labels=type/bug, area/SkiaSharp, tenet/performance, perf/memory-leak |
| link-related | low | 0.99 (99%) | Link the later identical issue that was fixed by the merged correction. | linkedIssue=#4782 |
| close-issue | medium | 0.99 (99%) | Close as fixed because the correction is in the current source. | stateReason=completed |

<details>
<summary>Raw JSON</summary>

```json
{
  "meta": {
    "schemaVersion": "1.0",
    "number": 4441,
    "repo": "mono/SkiaSharp",
    "analyzedAt": "2026-11-04T04:18:39Z",
    "currentLabels": [
      "tenet/performance",
      "partner/agentic-workflows",
      "perf/memory-leak"
    ]
  },
  "summary": "The report identifies a native SKData buffer retained until finalization whenever SKRuntimeEffectUniforms.Reset() replaces its internal uniform data buffer, causing repeated resets to accumulate native allocations.",
  "classification": {
    "type": {
      "value": "type/bug",
      "confidence": 0.99
    },
    "area": {
      "value": "area/SkiaSharp",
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
      "errorMessage": "The previous SKData buffer was replaced without deterministic disposal.",
      "reproQuality": "complete"
    },
    "reproEvidence": {
      "stepsToReproduce": [
        "Create an SKRuntimeEffectUniforms instance with a non-empty uniform buffer.",
        "Call Reset repeatedly before garbage collection runs.",
        "Observe that each replaced native SKData buffer remains live until finalization."
      ],
      "relatedIssues": [
        4782
      ],
      "repoLinks": [
        {
          "url": "https://github.com/mono/SkiaSharp/pull/4442",
          "description": "Original open draft fix PR linked from the issue."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/4782",
          "description": "Later duplicate report of the same Reset ownership defect, closed as fixed."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/pull/4783",
          "description": "Merged PR that disposes the replaced uniform buffer."
        }
      ]
    },
    "versionAnalysis": {
      "mentionedVersions": [
        "4.152.0-rc.1"
      ],
      "currentRelevance": "unlikely",
      "relevanceReason": "The current Reset implementation allocates a replacement, then disposes the old SKData; the identical issue #4782 was closed by merged PR #4783 for milestone 4.152.0-rc.1."
    },
    "fixStatus": {
      "likelyFixed": true,
      "confidence": 0.99,
      "reason": "Current source contains the dispose-after-replace pattern, and #4782 was closed after merged PR #4783 implemented the same correction.",
      "relatedPRs": [
        4442,
        4783
      ],
      "fixedInVersion": "4.152.0-rc.1"
    }
  },
  "analysis": {
    "summary": "The original defect was an owned SKData field being overwritten during Reset without deterministic disposal. Current source now preserves the old reference, creates a replacement using its size, and disposes the old buffer; ToData returns a copy and SKData disposal unrefs its native handle.",
    "rationale": "This is a core SkiaSharp bug because the ownership and replacement occur entirely within SKRuntimeEffectUniforms. It is not platform or backend specific. It affects native-memory behavior, so it warrants type/bug, tenet/performance, and perf/memory-leak; the current implementation and merged duplicate fix establish close-as-fixed with high confidence.",
    "keySignals": [
      {
        "text": "data = SKData.Create (data.Size); old data never disposed",
        "source": "issue body",
        "interpretation": "The report identifies an owned native buffer overwritten without deterministic release."
      },
      {
        "text": "var old = data; data = SKData.Create (old.Size); old.Dispose ();",
        "source": "binding/SkiaSharp/SKRuntimeEffect.cs:395-397",
        "interpretation": "Current source has the required replacement-and-disposal sequence."
      },
      {
        "text": "#4782 was closed by merged PR #4783",
        "source": "GitHub issue #4782",
        "interpretation": "The identical defect has an accepted and merged fix."
      }
    ],
    "codeInvestigation": [
      {
        "file": "binding/SkiaSharp/SKRuntimeEffect.cs",
        "lines": "390-397",
        "finding": "Reset exits for empty data, otherwise stores the current SKData, creates a replacement using the previous size, then disposes the previous instance.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/SKRuntimeEffect.cs",
        "lines": "441-446",
        "finding": "ToData returns SKData.CreateCopy of the backing data, so callers do not receive the internally owned SKData instance.",
        "relevance": "related"
      },
      {
        "file": "binding/SkiaSharp/SKData.cs",
        "lines": "42-45",
        "finding": "SKData's non-virtual reference-counted release path calls sk_data_unref on the native handle.",
        "relevance": "related"
      }
    ],
    "errorFingerprint": "SKRuntimeEffectUniforms.Reset-undisposed-SKData-native-memory-leak",
    "workarounds": [
      "Use a SkiaSharp release containing the merged #4783 correction; the current source has deterministic disposal in Reset."
    ],
    "resolution": {
      "hypothesis": "The previously reported native-memory accumulation resulted from overwriting an internally owned SKData field before disposing it.",
      "proposals": [
        {
          "title": "Close as fixed",
          "description": "Close this issue because current source contains the deterministic disposal sequence and the identical defect was fixed by merged PR #4783.",
          "category": "fix",
          "validated": "untested",
          "confidence": 0.99,
          "effort": "cost/xs"
        }
      ],
      "recommendedProposal": "Close as fixed",
      "recommendedReason": "The fix is present in the checked-out source and corroborated by the closed duplicate issue and merged PR."
    }
  },
  "output": {
    "actionability": {
      "suggestedAction": "close-as-fixed",
      "confidence": 0.99,
      "reason": "The current implementation disposes the replaced SKData, and the identical issue #4782 was closed by merged PR #4783.",
      "suggestedReproPlatform": "linux"
    },
    "actions": [
      {
        "type": "update-labels",
        "description": "Apply the core bug and memory-leak classification labels.",
        "risk": "low",
        "confidence": 0.99,
        "labels": [
          "type/bug",
          "area/SkiaSharp",
          "tenet/performance",
          "perf/memory-leak"
        ]
      },
      {
        "type": "link-related",
        "description": "Link the later identical issue that was fixed by the merged correction.",
        "risk": "low",
        "confidence": 0.99,
        "linkedIssue": 4782
      },
      {
        "type": "close-issue",
        "description": "Close as fixed because the correction is in the current source.",
        "risk": "medium",
        "confidence": 0.99,
        "stateReason": "completed"
      }
    ]
  }
}
```

</details>
