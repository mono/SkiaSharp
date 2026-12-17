# Issue Triage Report — #4719

| Field | Value |
|-------|-------|
| Repository | mono/SkiaSharp |
| Analyzed | 2026-11-09T04:20:25Z |
| Type | type/bug (0.99 (99%)) |
| Area | area/SkiaSharp (0.99 (99%)) |
| Suggested action | ready-to-fix (0.96 (96%)) |

**Issue Summary:** The report demonstrates that SKNWayCanvas and SKOverdrawCanvas can retain native pointers to a child SKCanvas after its managed wrapper has been collected, creating a native use-after-free risk.

**Analysis:** SKNWayCanvas.AddCanvas and SKOverdrawCanvas(SKCanvas) pass a child handle to native code and then use only method-scoped GC.KeepAlive. The parent can outlive the child wrapper even though native SkNWayCanvas and SkOverdrawCanvas continue to use the borrowed pointer. The existing SKObject.Referenced helper retains a child for an owner's lifetime, making managed retention and matching release on removal the appropriate fix.

**Recommendations:** **ready-to-fix** — The current source confirms the missing persistent root and open draft PR #5227 provides an ABI-safe, duplicate-aware managed fix with regression coverage.

---

## Classification

| Field | Value |
|-------|-------|
| Type | type/bug |
| Area | area/SkiaSharp |
| Platforms | — |
| Backends | — |
| Tenets | tenet/performance, tenet/reliability |
| Perf | perf/memory-leak |
| Partner | — |
| Current labels | tenet/performance, partner/agentic-workflows, perf/memory-leak |

## Evidence

### Reproduction

1. Create an SKCanvas and add it to an SKNWayCanvas, or wrap it in SKOverdrawCanvas.
2. Drop all managed references to the child canvas while retaining the parent wrapper.
3. Force collection and observe that the child can be collected even though native code can still forward drawing to its handle.

**Environment:** The issue reports a standalone probe against the shipped SkiaSharp NuGet and an in-repository red-to-green regression test.

**Related issues:** #4371

**Repository links:**
- https://github.com/mono/SkiaSharp/pull/4372 — Earlier draft fix for the same lifetime defect.
- https://github.com/mono/SkiaSharp/pull/4720 — Earlier draft fix linked by this issue.
- https://github.com/mono/SkiaSharp/pull/5227 — Replacement draft that additionally preserves roots for duplicate canvas registrations until the final removal.
- https://github.com/mono/SkiaSharp/issues/4371 — Prior report of the same SKNWayCanvas and SKOverdrawCanvas lifetime defect.

### Bug Signals

| Field | Value |
|-------|-------|
| Severity | high |
| Regression claimed | False |
| Error type | memory-leak |
| Error message | A collected child SKCanvas leaves SKNWayCanvas or SKOverdrawCanvas with a dangling native SkCanvas pointer, risking use-after-free. |
| Repro quality | complete |
| Target frameworks | — |

### Fix Status

| Field | Value |
|-------|-------|
| Likely fixed | False |
| Confidence | 0.99 (99%) |
| Reason | The root cause and managed fix are covered by open draft PR #5227, but it is not merged or shipped. |
| Related PRs | #4372, #4720, #5227 |
| Related commits | — |
| Fixed in version | — |

## Analysis

### Technical Summary

SKNWayCanvas.AddCanvas and SKOverdrawCanvas(SKCanvas) pass a child handle to native code and then use only method-scoped GC.KeepAlive. The parent can outlive the child wrapper even though native SkNWayCanvas and SkOverdrawCanvas continue to use the borrowed pointer. The existing SKObject.Referenced helper retains a child for an owner's lifetime, making managed retention and matching release on removal the appropriate fix.

### Rationale

This is a confirmed core-binding lifetime bug: current source shows only call-scoped GC.KeepAlive after native registration, while the report and linked draft PRs provide red-to-green GC-root tests. It is not platform- or backend-specific. The defect can cause dangling native pointers and is both a reliability issue and a memory/lifetime-management concern; the replacement PR has a clear ABI-safe managed fix but remains unmerged.

### Key Signals

- "The child wrapper is never parked in the parent's KeepAliveObjects, so the GC is free to collect it." — **issue body** (The report identifies a managed lifetime gap after native registration.)
- "Count native registrations per handle ... and release that root only after the last removal." — **PR #5227** (The current replacement fix accounts for duplicate native registrations, not just the first reported case.)

### Code Investigation

| File | Lines | Relevance | Finding |
|------|-------|-----------|---------|
| `binding/SkiaSharp/SKNWayCanvas.cs` | 25-51 | direct | AddCanvas, RemoveCanvas, and RemoveAll call the native registration methods and use only GC.KeepAlive; no persistent managed child root is added or removed. |
| `binding/SkiaSharp/SKOverdrawCanvas.cs` | 16-25 | direct | The constructor passes canvas.Handle to sk_overdraw_canvas_new and retains the canvas only through the method-scoped GC.KeepAlive call. |
| `binding/SkiaSharp/SKObject.cs` | 192-200 | direct | Referenced stores a child in the owner's KeepAliveObjects dictionary, providing the persistent managed retention absent from the canvas wrappers. |

### Workarounds

- Keep a strong managed reference to every child SKCanvas for as long as it remains registered with an SKNWayCanvas or wrapped by an SKOverdrawCanvas.
- When the same child is registered more than once, retain that reference until every registration has been removed.

### Next Questions

- Review whether PR #5227's duplicate-registration accounting matches all current native SkNWayCanvas removal semantics.
- Confirm the replacement PR's regression tests remain stable on the supported managed test hosts before merge.

### Resolution Proposals

**Hypothesis:** Persistent managed roots must mirror the lifetime of every native borrowed SKCanvas registration.

1. **Review and merge the duplicate-safe lifetime fix** — fix, confidence 0.95 (95%), cost/s, validated=untested
   - Review PR #5227, which roots each distinct child through SKObject.Referenced and releases that root only after the final native registration is removed, including the implicit SKOverdrawCanvas registration.
2. **Retain child canvases in application code** — workaround, confidence 0.90 (90%), cost/xs, validated=untested
   - Until a fixed package ships, callers can retain strong references to child canvases for the entire time they are registered or wrapped, including duplicate registrations.

**Recommended proposal:** Review and merge the duplicate-safe lifetime fix

**Why:** It addresses the framework ownership defect centrally and covers the duplicate-registration edge case absent from the earlier draft fixes.

## Recommendations

### Actionability

| Field | Value |
|-------|-------|
| Suggested action | ready-to-fix |
| Confidence | 0.96 (96%) |
| Reason | The current source confirms the missing persistent root and open draft PR #5227 provides an ABI-safe, duplicate-aware managed fix with regression coverage. |
| Suggested repro platform | linux |

### Automatable Actions

| Type | Risk | Confidence | Description | Details |
|------|------|------------|-------------|---------|
| update-labels | low | 0.99 (99%) | Apply the bug, core binding, reliability, and memory-leak classifications. | labels=type/bug, area/SkiaSharp, tenet/performance, tenet/reliability, perf/memory-leak, triage/triaged |
| link-related | low | 0.98 (98%) | Track the prior report covering the same canvas lifetime defect. | linkedIssue=#4371 |

<details>
<summary>Raw JSON</summary>

```json
{
  "meta": {
    "schemaVersion": "1.0",
    "number": 4719,
    "repo": "mono/SkiaSharp",
    "analyzedAt": "2026-11-09T04:20:25Z",
    "currentLabels": [
      "tenet/performance",
      "partner/agentic-workflows",
      "perf/memory-leak"
    ]
  },
  "summary": "The report demonstrates that SKNWayCanvas and SKOverdrawCanvas can retain native pointers to a child SKCanvas after its managed wrapper has been collected, creating a native use-after-free risk.",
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
      "errorMessage": "A collected child SKCanvas leaves SKNWayCanvas or SKOverdrawCanvas with a dangling native SkCanvas pointer, risking use-after-free.",
      "reproQuality": "complete"
    },
    "reproEvidence": {
      "stepsToReproduce": [
        "Create an SKCanvas and add it to an SKNWayCanvas, or wrap it in SKOverdrawCanvas.",
        "Drop all managed references to the child canvas while retaining the parent wrapper.",
        "Force collection and observe that the child can be collected even though native code can still forward drawing to its handle."
      ],
      "environmentDetails": "The issue reports a standalone probe against the shipped SkiaSharp NuGet and an in-repository red-to-green regression test.",
      "relatedIssues": [
        4371
      ],
      "repoLinks": [
        {
          "url": "https://github.com/mono/SkiaSharp/pull/4372",
          "description": "Earlier draft fix for the same lifetime defect."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/pull/4720",
          "description": "Earlier draft fix linked by this issue."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/pull/5227",
          "description": "Replacement draft that additionally preserves roots for duplicate canvas registrations until the final removal."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/4371",
          "description": "Prior report of the same SKNWayCanvas and SKOverdrawCanvas lifetime defect."
        }
      ]
    },
    "fixStatus": {
      "likelyFixed": false,
      "confidence": 0.99,
      "reason": "The root cause and managed fix are covered by open draft PR #5227, but it is not merged or shipped.",
      "relatedPRs": [
        4372,
        4720,
        5227
      ]
    }
  },
  "analysis": {
    "summary": "SKNWayCanvas.AddCanvas and SKOverdrawCanvas(SKCanvas) pass a child handle to native code and then use only method-scoped GC.KeepAlive. The parent can outlive the child wrapper even though native SkNWayCanvas and SkOverdrawCanvas continue to use the borrowed pointer. The existing SKObject.Referenced helper retains a child for an owner's lifetime, making managed retention and matching release on removal the appropriate fix.",
    "rationale": "This is a confirmed core-binding lifetime bug: current source shows only call-scoped GC.KeepAlive after native registration, while the report and linked draft PRs provide red-to-green GC-root tests. It is not platform- or backend-specific. The defect can cause dangling native pointers and is both a reliability issue and a memory/lifetime-management concern; the replacement PR has a clear ABI-safe managed fix but remains unmerged.",
    "keySignals": [
      {
        "text": "The child wrapper is never parked in the parent's KeepAliveObjects, so the GC is free to collect it.",
        "source": "issue body",
        "interpretation": "The report identifies a managed lifetime gap after native registration."
      },
      {
        "text": "Count native registrations per handle ... and release that root only after the last removal.",
        "source": "PR #5227",
        "interpretation": "The current replacement fix accounts for duplicate native registrations, not just the first reported case."
      }
    ],
    "codeInvestigation": [
      {
        "file": "binding/SkiaSharp/SKNWayCanvas.cs",
        "lines": "25-51",
        "finding": "AddCanvas, RemoveCanvas, and RemoveAll call the native registration methods and use only GC.KeepAlive; no persistent managed child root is added or removed.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/SKOverdrawCanvas.cs",
        "lines": "16-25",
        "finding": "The constructor passes canvas.Handle to sk_overdraw_canvas_new and retains the canvas only through the method-scoped GC.KeepAlive call.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/SKObject.cs",
        "lines": "192-200",
        "finding": "Referenced stores a child in the owner's KeepAliveObjects dictionary, providing the persistent managed retention absent from the canvas wrappers.",
        "relevance": "direct"
      }
    ],
    "workarounds": [
      "Keep a strong managed reference to every child SKCanvas for as long as it remains registered with an SKNWayCanvas or wrapped by an SKOverdrawCanvas.",
      "When the same child is registered more than once, retain that reference until every registration has been removed."
    ],
    "nextQuestions": [
      "Review whether PR #5227's duplicate-registration accounting matches all current native SkNWayCanvas removal semantics.",
      "Confirm the replacement PR's regression tests remain stable on the supported managed test hosts before merge."
    ],
    "resolution": {
      "hypothesis": "Persistent managed roots must mirror the lifetime of every native borrowed SKCanvas registration.",
      "proposals": [
        {
          "title": "Review and merge the duplicate-safe lifetime fix",
          "description": "Review PR #5227, which roots each distinct child through SKObject.Referenced and releases that root only after the final native registration is removed, including the implicit SKOverdrawCanvas registration.",
          "category": "fix",
          "validated": "untested",
          "confidence": 0.95,
          "effort": "cost/s"
        },
        {
          "title": "Retain child canvases in application code",
          "description": "Until a fixed package ships, callers can retain strong references to child canvases for the entire time they are registered or wrapped, including duplicate registrations.",
          "category": "workaround",
          "validated": "untested",
          "confidence": 0.9,
          "effort": "cost/xs"
        }
      ],
      "recommendedProposal": "Review and merge the duplicate-safe lifetime fix",
      "recommendedReason": "It addresses the framework ownership defect centrally and covers the duplicate-registration edge case absent from the earlier draft fixes."
    }
  },
  "output": {
    "actionability": {
      "suggestedAction": "ready-to-fix",
      "confidence": 0.96,
      "reason": "The current source confirms the missing persistent root and open draft PR #5227 provides an ABI-safe, duplicate-aware managed fix with regression coverage.",
      "suggestedReproPlatform": "linux"
    },
    "actions": [
      {
        "type": "update-labels",
        "description": "Apply the bug, core binding, reliability, and memory-leak classifications.",
        "risk": "low",
        "confidence": 0.99,
        "labels": [
          "type/bug",
          "area/SkiaSharp",
          "tenet/performance",
          "tenet/reliability",
          "perf/memory-leak",
          "triage/triaged"
        ]
      },
      {
        "type": "link-related",
        "description": "Track the prior report covering the same canvas lifetime defect.",
        "risk": "low",
        "confidence": 0.98,
        "linkedIssue": 4371
      }
    ]
  }
}
```

</details>
