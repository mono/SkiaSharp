# Issue Triage Report — #4810

| Field | Value |
|-------|-------|
| Repository | mono/SkiaSharp |
| Analyzed | 2026-12-10T04:23:04Z |
| Type | type/bug (0.98 (98%)) |
| Area | area/SkiaSharp (0.99 (99%)) |
| Suggested action | ready-to-fix (0.98 (98%)) |

**Issue Summary:** The reporter identifies a performance regression in SKRuntimeEffectUniforms.Add, which linearly scans uniform names and then performs a second dictionary lookup for each assignment on a net10.0 Linux benchmark.

**Analysis:** SKRuntimeEffectUniforms.Add performs an unnecessary linear search through names and then repeats the same name resolution through the uniforms dictionary. The constructors populate the dictionary with the same uniform names, so one TryGetValue call can both detect an unknown name and return the Variable used for type validation and buffer slicing. This is a managed hot-path optimization with no native or ABI change.

**Recommendations:** **ready-to-fix** — The redundant lookup is confirmed in source, the performance impact is benchmarked, and an isolated fix is already proposed in open PR #4811.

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

1. Create a runtime effect with multiple uniforms.
2. Assign each uniform through SKRuntimeEffectUniforms.Add or the string indexer.
3. Measure the name-resolution cost as the uniform count increases and compare the current double lookup with a single Dictionary.TryGetValue lookup.

**Environment:** BenchmarkDotNet ShortRun, MemoryDiagnoser, net10.0, x64, Linux. The issue reports approximately 2x improvement at 8 uniforms and 4x at 32 uniforms with no allocation change.

**Related issues:** #4784, #4712

**Code snippets:**

```csharp
var index = Array.IndexOf (names, name);
if (index == -1)
    throw new ArgumentOutOfRangeException (name, $"Variable was not found for name: '{name}'.");
var uniform = uniforms[name];
```

### Bug Signals

| Field | Value |
|-------|-------|
| Severity | medium |
| Regression claimed | False |
| Error type | performance |
| Error message | Per-uniform Add calls perform an O(n) Array.IndexOf scan followed by a second dictionary lookup. |
| Repro quality | complete |
| Target frameworks | net10.0 |

### Version Analysis

| Field | Value |
|-------|-------|
| Mentioned versions | — |
| Worked in | — |
| Broke in | — |
| Current relevance | likely |
| Relevance reason | The checked-out source still contains the reported Array.IndexOf plus dictionary indexer sequence, while the linked fix PR is open and no shipped version is identified. |

### Fix Status

| Field | Value |
|-------|-------|
| Likely fixed | False |
| Confidence | 0.99 (99%) |
| Reason | A proposed managed-only fix is linked in open PR #4811, but the issue remains open and the checked-out source still has the old implementation. |
| Related PRs | #4811 |
| Related commits | — |
| Fixed in version | — |

## Analysis

### Technical Summary

SKRuntimeEffectUniforms.Add performs an unnecessary linear search through names and then repeats the same name resolution through the uniforms dictionary. The constructors populate the dictionary with the same uniform names, so one TryGetValue call can both detect an unknown name and return the Variable used for type validation and buffer slicing. This is a managed hot-path optimization with no native or ABI change.

### Rationale

The issue reports a measurable slowdown rather than incorrect output or an exception, so it is a type/bug performance issue in the core SkiaSharp binding. The implementation directly confirms the redundant lookup, the sample uses the indexer for repeated runtime-effect uniform updates, and the linked fix PR provides a clear low-risk resolution path. No platform or rendering backend is implicated.

### Key Signals

- "SKRuntimeEffectUniforms.Add calls Array.IndexOf(names, name), discards the index except for the not-found check, and then accesses uniforms[name]." — **issue body** (The reported redundant O(n) plus dictionary lookup is directly observable in the current method.)
- "The issue reports 1,304.0 ns versus 660.8 ns at 8 uniforms and 43,662.4 ns versus 10,553.3 ns at 32 uniforms, with no allocations for either path." — **issue body** (The impact is measurable and grows with uniform count, supporting perf/throughput rather than allocation or interop classification.)
- "The linked PR #4811 is open and proposes replacing both lookups with Dictionary.TryGetValue while preserving the exception behavior." — **issue metadata** (The issue is ready for the existing fix path but is not yet fixed in a shipped version.)

### Code Investigation

| File | Lines | Relevance | Finding |
|------|-------|-----------|---------|
| `binding/SkiaSharp/SKRuntimeEffect.cs` | 348-367 | direct | The SKRuntimeEffectUniforms constructor creates the uniforms dictionary using the same names array and inserts one Variable for every declared uniform. |
| `binding/SkiaSharp/SKRuntimeEffect.cs` | 437-458 | direct | Add first performs Array.IndexOf(names, name) only to detect a missing name, then performs uniforms[name] before validating the value and slicing the packed buffer. |
| `samples/Gallery/Shared/Samples/ShaderPlaygroundSample.cs` | 219-225 | related | The runtime-effect sample assigns several uniforms through the indexer, demonstrating the repeated per-update call path described by the issue. |
| `tests/Tests/SkiaSharp/SKRuntimeEffectTest.cs` | 402-448 | related | The existing many-uniform test verifies that the name-to-Variable map is complete and that forward and reverse assignment orders produce the same packed buffer, providing a suitable behavior guard for lookup changes. |

### Workarounds

- No immediate caller-side workaround is identified; callers can only reduce the number of per-frame uniform assignments when shader behavior permits.
- Once the linked fix is merged and released, upgrading to that version should remove the redundant lookup without changing the public API.

### Next Questions

- Confirm that PR #4811 preserves the unknown-name exception parameter and message.
- Confirm the optimization is covered by the existing uniform mapping and packed-buffer tests before release.

### Resolution Proposals

**Hypothesis:** The redundant Array.IndexOf scan is the dominant avoidable cost in Add as uniform counts grow; replacing it with a single dictionary TryGetValue preserves behavior and changes the lookup from linear-plus-hash to one hash lookup.

1. **Use one dictionary lookup in Add** — fix, confidence 0.98 (98%), cost/xs, validated=untested
   - Replace the Array.IndexOf not-found check and subsequent uniforms indexer with uniforms.TryGetValue(name, out var uniform), retaining the existing exception and validation paths.

**Recommended proposal:** Use one dictionary lookup in Add

**Why:** The source confirms the dictionary contains every name, the issue includes benchmark evidence, and the linked PR already targets this isolated ABI-safe method-body change.

## Recommendations

### Actionability

| Field | Value |
|-------|-------|
| Suggested action | ready-to-fix |
| Confidence | 0.98 (98%) |
| Reason | The redundant lookup is confirmed in source, the performance impact is benchmarked, and an isolated fix is already proposed in open PR #4811. |
| Suggested repro platform | linux |

### Automatable Actions

| Type | Risk | Confidence | Description | Details |
|------|------|------------|-------------|---------|
| update-labels | low | 0.99 (99%) | Apply the classified type, area, performance, and triage labels. | labels=type/bug, area/SkiaSharp, tenet/performance, perf/throughput, triage/triaged |

<details>
<summary>Raw JSON</summary>

```json
{
  "meta": {
    "schemaVersion": "1.0",
    "number": 4810,
    "repo": "mono/SkiaSharp",
    "analyzedAt": "2026-12-10T04:23:04Z",
    "currentLabels": [
      "tenet/performance",
      "partner/agentic-workflows",
      "perf/throughput"
    ]
  },
  "summary": "The reporter identifies a performance regression in SKRuntimeEffectUniforms.Add, which linearly scans uniform names and then performs a second dictionary lookup for each assignment on a net10.0 Linux benchmark.",
  "classification": {
    "type": {
      "value": "type/bug",
      "confidence": 0.98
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
      "errorMessage": "Per-uniform Add calls perform an O(n) Array.IndexOf scan followed by a second dictionary lookup.",
      "reproQuality": "complete",
      "targetFrameworks": [
        "net10.0"
      ]
    },
    "reproEvidence": {
      "stepsToReproduce": [
        "Create a runtime effect with multiple uniforms.",
        "Assign each uniform through SKRuntimeEffectUniforms.Add or the string indexer.",
        "Measure the name-resolution cost as the uniform count increases and compare the current double lookup with a single Dictionary.TryGetValue lookup."
      ],
      "codeSnippets": [
        "var index = Array.IndexOf (names, name);\nif (index == -1)\n    throw new ArgumentOutOfRangeException (name, $\"Variable was not found for name: '{name}'.\");\nvar uniform = uniforms[name];"
      ],
      "environmentDetails": "BenchmarkDotNet ShortRun, MemoryDiagnoser, net10.0, x64, Linux. The issue reports approximately 2x improvement at 8 uniforms and 4x at 32 uniforms with no allocation change.",
      "relatedIssues": [
        4784,
        4712
      ]
    },
    "versionAnalysis": {
      "mentionedVersions": [],
      "currentRelevance": "likely",
      "relevanceReason": "The checked-out source still contains the reported Array.IndexOf plus dictionary indexer sequence, while the linked fix PR is open and no shipped version is identified."
    },
    "fixStatus": {
      "likelyFixed": false,
      "confidence": 0.99,
      "reason": "A proposed managed-only fix is linked in open PR #4811, but the issue remains open and the checked-out source still has the old implementation.",
      "relatedPRs": [
        4811
      ]
    }
  },
  "analysis": {
    "summary": "SKRuntimeEffectUniforms.Add performs an unnecessary linear search through names and then repeats the same name resolution through the uniforms dictionary. The constructors populate the dictionary with the same uniform names, so one TryGetValue call can both detect an unknown name and return the Variable used for type validation and buffer slicing. This is a managed hot-path optimization with no native or ABI change.",
    "rationale": "The issue reports a measurable slowdown rather than incorrect output or an exception, so it is a type/bug performance issue in the core SkiaSharp binding. The implementation directly confirms the redundant lookup, the sample uses the indexer for repeated runtime-effect uniform updates, and the linked fix PR provides a clear low-risk resolution path. No platform or rendering backend is implicated.",
    "keySignals": [
      {
        "text": "SKRuntimeEffectUniforms.Add calls Array.IndexOf(names, name), discards the index except for the not-found check, and then accesses uniforms[name].",
        "source": "issue body",
        "interpretation": "The reported redundant O(n) plus dictionary lookup is directly observable in the current method."
      },
      {
        "text": "The issue reports 1,304.0 ns versus 660.8 ns at 8 uniforms and 43,662.4 ns versus 10,553.3 ns at 32 uniforms, with no allocations for either path.",
        "source": "issue body",
        "interpretation": "The impact is measurable and grows with uniform count, supporting perf/throughput rather than allocation or interop classification."
      },
      {
        "text": "The linked PR #4811 is open and proposes replacing both lookups with Dictionary.TryGetValue while preserving the exception behavior.",
        "source": "issue metadata",
        "interpretation": "The issue is ready for the existing fix path but is not yet fixed in a shipped version."
      }
    ],
    "codeInvestigation": [
      {
        "file": "binding/SkiaSharp/SKRuntimeEffect.cs",
        "lines": "348-367",
        "finding": "The SKRuntimeEffectUniforms constructor creates the uniforms dictionary using the same names array and inserts one Variable for every declared uniform.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/SKRuntimeEffect.cs",
        "lines": "437-458",
        "finding": "Add first performs Array.IndexOf(names, name) only to detect a missing name, then performs uniforms[name] before validating the value and slicing the packed buffer.",
        "relevance": "direct"
      },
      {
        "file": "samples/Gallery/Shared/Samples/ShaderPlaygroundSample.cs",
        "lines": "219-225",
        "finding": "The runtime-effect sample assigns several uniforms through the indexer, demonstrating the repeated per-update call path described by the issue.",
        "relevance": "related"
      },
      {
        "file": "tests/Tests/SkiaSharp/SKRuntimeEffectTest.cs",
        "lines": "402-448",
        "finding": "The existing many-uniform test verifies that the name-to-Variable map is complete and that forward and reverse assignment orders produce the same packed buffer, providing a suitable behavior guard for lookup changes.",
        "relevance": "related"
      }
    ],
    "workarounds": [
      "No immediate caller-side workaround is identified; callers can only reduce the number of per-frame uniform assignments when shader behavior permits.",
      "Once the linked fix is merged and released, upgrading to that version should remove the redundant lookup without changing the public API."
    ],
    "nextQuestions": [
      "Confirm that PR #4811 preserves the unknown-name exception parameter and message.",
      "Confirm the optimization is covered by the existing uniform mapping and packed-buffer tests before release."
    ],
    "resolution": {
      "hypothesis": "The redundant Array.IndexOf scan is the dominant avoidable cost in Add as uniform counts grow; replacing it with a single dictionary TryGetValue preserves behavior and changes the lookup from linear-plus-hash to one hash lookup.",
      "proposals": [
        {
          "title": "Use one dictionary lookup in Add",
          "description": "Replace the Array.IndexOf not-found check and subsequent uniforms indexer with uniforms.TryGetValue(name, out var uniform), retaining the existing exception and validation paths.",
          "category": "fix",
          "validated": "untested",
          "confidence": 0.98,
          "effort": "cost/xs"
        }
      ],
      "recommendedProposal": "Use one dictionary lookup in Add",
      "recommendedReason": "The source confirms the dictionary contains every name, the issue includes benchmark evidence, and the linked PR already targets this isolated ABI-safe method-body change."
    }
  },
  "output": {
    "actionability": {
      "suggestedAction": "ready-to-fix",
      "confidence": 0.98,
      "reason": "The redundant lookup is confirmed in source, the performance impact is benchmarked, and an isolated fix is already proposed in open PR #4811.",
      "suggestedReproPlatform": "linux"
    },
    "actions": [
      {
        "type": "update-labels",
        "description": "Apply the classified type, area, performance, and triage labels.",
        "risk": "low",
        "confidence": 0.99,
        "labels": [
          "type/bug",
          "area/SkiaSharp",
          "tenet/performance",
          "perf/throughput",
          "triage/triaged"
        ]
      }
    ]
  }
}
```

</details>
