# Issue Triage Report — #4784

| Field | Value |
|-------|-------|
| Repository | mono/SkiaSharp |
| Analyzed | 2026-11-27T04:19:34Z |
| Type | type/bug (0.96 (96%)) |
| Area | area/SkiaSharp (0.99 (99%)) |
| Suggested action | close-as-duplicate (0.98 (98%)) |

**Issue Summary:** The issue reports that SKRuntimeEffectUniforms.Add performs an unnecessary linear uniform-name scan before a second dictionary lookup, making uniform assignment slower as the number of uniforms grows.

**Analysis:** The reported performance issue is present in the current source, but it duplicates the earlier issue #4712 and the later issue #4810. SKRuntimeEffectUniforms.Add performs Array.IndexOf(names, name) solely to detect absence, then repeats the name resolution through uniforms[name]; the dictionary can answer both questions with TryGetValue. The existing source also preserves the index for child slots separately, so this finding is specific to uniform lookup.

**Recommendations:** **close-as-duplicate** — The source confirms the reported performance issue, while issue #4712 and its open PR #4713 document the same method, diagnosis, and fix; issue #4810 is another matching duplicate.

---

## Classification

| Field | Value |
|-------|-------|
| Type | type/bug |
| Area | area/SkiaSharp |
| Platforms | — |
| Backends | — |
| Tenets | tenet/performance |
| Perf | perf/throughput |
| Partner | — |
| Current labels | tenet/performance, partner/agentic-workflows, perf/throughput |

## Evidence

### Reproduction

**Environment:** Benchmark evidence was reported for net10.0 on Linux x64; the issue states that the managed-only change is ABI-safe and allocation-neutral.

**Related issues:** #4712, #4810, #4511, #3859

**Repository links:**
- https://github.com/mono/SkiaSharp/issues/4712 — Earlier open issue describing the same IndexOf plus dictionary lookup optimization.
- https://github.com/mono/SkiaSharp/pull/4713 — Open pull request linked from the earlier duplicate issue.
- https://github.com/mono/SkiaSharp/issues/4810 — Later open issue describing the same redundant uniform-name resolution.
- https://github.com/mono/SkiaSharp/pull/4811 — Open pull request linked from the later duplicate issue.

**Code snippets:**

```csharp
var index = Array.IndexOf (names, name);
if (index == -1)
    throw new ArgumentOutOfRangeException (name, ...);
var uniform = uniforms[name];
```

```csharp
if (!uniforms.TryGetValue (name, out var uniform))
    throw new ArgumentOutOfRangeException (name, ...);
```

### Bug Signals

| Field | Value |
|-------|-------|
| Severity | medium |
| Regression claimed | False |
| Error type | performance |
| Error message | — |
| Repro quality | complete |
| Target frameworks | — |

### Version Analysis

| Field | Value |
|-------|-------|
| Mentioned versions | — |
| Worked in | — |
| Broke in | — |
| Current relevance | likely |
| Relevance reason | The current checkout still contains the reported Array.IndexOf followed by uniforms[name] implementation in SKRuntimeEffectUniforms.Add. |

## Analysis

### Technical Summary

The reported performance issue is present in the current source, but it duplicates the earlier issue #4712 and the later issue #4810. SKRuntimeEffectUniforms.Add performs Array.IndexOf(names, name) solely to detect absence, then repeats the name resolution through uniforms[name]; the dictionary can answer both questions with TryGetValue. The existing source also preserves the index for child slots separately, so this finding is specific to uniform lookup.

### Rationale

This is a genuine managed performance bug because the source contains the reported redundant lookup and the issue supplies benchmark and equivalence evidence. It is classified as area/SkiaSharp with throughput performance labels because the affected method is a core managed API and no platform or rendering backend is implicated. Issue #4712 is the strongest duplicate match: it describes the same method, same code pattern, same TryGetValue fix, and links an open PR; #4810 independently repeats the same finding and links another open PR. The recommended disposition is therefore close-as-duplicate rather than starting another reproduction or fix cycle.

### Key Signals

- "SKRuntimeEffectUniforms.Add resolves a uniform name with Array.IndexOf and then uniforms[name]." — **issue body** (The issue identifies a concrete redundant linear scan and dictionary lookup in a managed hot path.)
- "The current source at SKRuntimeEffect.cs:441-446 contains the same Array.IndexOf followed by uniforms[name] sequence." — **code investigation** (The reported behavior remains present in the checked-out source.)
- "Issue #4712 describes the same optimization and links open PR #4713; issue #4810 describes the same optimization and links open PR #4811." — **related issue search** (This issue is a duplicate of an already-tracked performance fix, with another independently filed duplicate also present.)

### Code Investigation

| File | Lines | Relevance | Finding |
|------|-------|-----------|---------|
| `binding/SkiaSharp/SKRuntimeEffect.cs` | 297-353 | direct | SKRuntimeEffectUniforms constructs a names array and a Dictionary<string, Variable> keyed by the same uniform names; each Variable also stores the declaration index and packed offset. |
| `binding/SkiaSharp/SKRuntimeEffect.cs` | 439-446 | direct | SKRuntimeEffectUniforms.Add scans names with Array.IndexOf only for the missing-name check and then performs a second lookup with uniforms[name]. A TryGetValue on the existing dictionary would preserve the missing-name exception while removing the linear scan. |
| `binding/SkiaSharp/SKRuntimeEffect.cs` | 589-596 | related | SKRuntimeEffectChildren.Add separately uses the Array.IndexOf result as an array index, distinguishing the valid child-slot implementation from the redundant uniform lookup in this issue. |

### Next Questions

- Which of the existing duplicate PRs should be retained as the canonical implementation?
- Has either duplicate PR already been merged or superseded since the issue metadata was collected?

## Recommendations

### Actionability

| Field | Value |
|-------|-------|
| Suggested action | close-as-duplicate |
| Confidence | 0.98 (98%) |
| Reason | The source confirms the reported performance issue, while issue #4712 and its open PR #4713 document the same method, diagnosis, and fix; issue #4810 is another matching duplicate. |
| Suggested repro platform | linux |

### Automatable Actions

| Type | Risk | Confidence | Description | Details |
|------|------|------------|-------------|---------|
| update-labels | low | 0.99 (99%) | Apply the classified type, area, performance, and triaged labels. | labels=type/bug, area/SkiaSharp, tenet/performance, perf/throughput, triage/triaged |
| link-duplicate | medium | 0.98 (98%) | Link this issue as a duplicate of the earlier matching issue. | linkedIssue=#4712 |
| close-issue | medium | 0.98 (98%) | Close as a duplicate after linking to issue #4712. | stateReason=not_planned |

<details>
<summary>Raw JSON</summary>

```json
{
  "meta": {
    "schemaVersion": "1.0",
    "number": 4784,
    "repo": "mono/SkiaSharp",
    "analyzedAt": "2026-11-27T04:19:34Z",
    "currentLabels": [
      "tenet/performance",
      "partner/agentic-workflows",
      "perf/throughput"
    ]
  },
  "summary": "The issue reports that SKRuntimeEffectUniforms.Add performs an unnecessary linear uniform-name scan before a second dictionary lookup, making uniform assignment slower as the number of uniforms grows.",
  "classification": {
    "type": {
      "value": "type/bug",
      "confidence": 0.96
    },
    "area": {
      "value": "area/SkiaSharp",
      "confidence": 0.99
    },
    "tenets": [
      "tenet/performance"
    ],
    "perf": [
      "perf/throughput"
    ]
  },
  "evidence": {
    "bugSignals": {
      "severity": "medium",
      "regressionClaimed": false,
      "errorType": "performance",
      "reproQuality": "complete"
    },
    "reproEvidence": {
      "codeSnippets": [
        "var index = Array.IndexOf (names, name);\nif (index == -1)\n    throw new ArgumentOutOfRangeException (name, ...);\nvar uniform = uniforms[name];",
        "if (!uniforms.TryGetValue (name, out var uniform))\n    throw new ArgumentOutOfRangeException (name, ...);"
      ],
      "environmentDetails": "Benchmark evidence was reported for net10.0 on Linux x64; the issue states that the managed-only change is ABI-safe and allocation-neutral.",
      "relatedIssues": [
        4712,
        4810,
        4511,
        3859
      ],
      "repoLinks": [
        {
          "url": "https://github.com/mono/SkiaSharp/issues/4712",
          "description": "Earlier open issue describing the same IndexOf plus dictionary lookup optimization."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/pull/4713",
          "description": "Open pull request linked from the earlier duplicate issue."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/4810",
          "description": "Later open issue describing the same redundant uniform-name resolution."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/pull/4811",
          "description": "Open pull request linked from the later duplicate issue."
        }
      ]
    },
    "versionAnalysis": {
      "currentRelevance": "likely",
      "relevanceReason": "The current checkout still contains the reported Array.IndexOf followed by uniforms[name] implementation in SKRuntimeEffectUniforms.Add."
    }
  },
  "analysis": {
    "summary": "The reported performance issue is present in the current source, but it duplicates the earlier issue #4712 and the later issue #4810. SKRuntimeEffectUniforms.Add performs Array.IndexOf(names, name) solely to detect absence, then repeats the name resolution through uniforms[name]; the dictionary can answer both questions with TryGetValue. The existing source also preserves the index for child slots separately, so this finding is specific to uniform lookup.",
    "rationale": "This is a genuine managed performance bug because the source contains the reported redundant lookup and the issue supplies benchmark and equivalence evidence. It is classified as area/SkiaSharp with throughput performance labels because the affected method is a core managed API and no platform or rendering backend is implicated. Issue #4712 is the strongest duplicate match: it describes the same method, same code pattern, same TryGetValue fix, and links an open PR; #4810 independently repeats the same finding and links another open PR. The recommended disposition is therefore close-as-duplicate rather than starting another reproduction or fix cycle.",
    "keySignals": [
      {
        "text": "SKRuntimeEffectUniforms.Add resolves a uniform name with Array.IndexOf and then uniforms[name].",
        "source": "issue body",
        "interpretation": "The issue identifies a concrete redundant linear scan and dictionary lookup in a managed hot path."
      },
      {
        "text": "The current source at SKRuntimeEffect.cs:441-446 contains the same Array.IndexOf followed by uniforms[name] sequence.",
        "source": "code investigation",
        "interpretation": "The reported behavior remains present in the checked-out source."
      },
      {
        "text": "Issue #4712 describes the same optimization and links open PR #4713; issue #4810 describes the same optimization and links open PR #4811.",
        "source": "related issue search",
        "interpretation": "This issue is a duplicate of an already-tracked performance fix, with another independently filed duplicate also present."
      }
    ],
    "codeInvestigation": [
      {
        "file": "binding/SkiaSharp/SKRuntimeEffect.cs",
        "lines": "297-353",
        "finding": "SKRuntimeEffectUniforms constructs a names array and a Dictionary<string, Variable> keyed by the same uniform names; each Variable also stores the declaration index and packed offset.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/SKRuntimeEffect.cs",
        "lines": "439-446",
        "finding": "SKRuntimeEffectUniforms.Add scans names with Array.IndexOf only for the missing-name check and then performs a second lookup with uniforms[name]. A TryGetValue on the existing dictionary would preserve the missing-name exception while removing the linear scan.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/SKRuntimeEffect.cs",
        "lines": "589-596",
        "finding": "SKRuntimeEffectChildren.Add separately uses the Array.IndexOf result as an array index, distinguishing the valid child-slot implementation from the redundant uniform lookup in this issue.",
        "relevance": "related"
      }
    ],
    "nextQuestions": [
      "Which of the existing duplicate PRs should be retained as the canonical implementation?",
      "Has either duplicate PR already been merged or superseded since the issue metadata was collected?"
    ]
  },
  "output": {
    "actionability": {
      "suggestedAction": "close-as-duplicate",
      "confidence": 0.98,
      "reason": "The source confirms the reported performance issue, while issue #4712 and its open PR #4713 document the same method, diagnosis, and fix; issue #4810 is another matching duplicate.",
      "suggestedReproPlatform": "linux"
    },
    "actions": [
      {
        "type": "update-labels",
        "description": "Apply the classified type, area, performance, and triaged labels.",
        "risk": "low",
        "confidence": 0.99,
        "labels": [
          "type/bug",
          "area/SkiaSharp",
          "tenet/performance",
          "perf/throughput",
          "triage/triaged"
        ]
      },
      {
        "type": "link-duplicate",
        "description": "Link this issue as a duplicate of the earlier matching issue.",
        "risk": "medium",
        "confidence": 0.98,
        "linkedIssue": 4712
      },
      {
        "type": "close-issue",
        "description": "Close as a duplicate after linking to issue #4712.",
        "risk": "medium",
        "confidence": 0.98,
        "stateReason": "not_planned"
      }
    ]
  }
}
```

</details>
