# Issue Triage Report — #4712

| Field | Value |
|-------|-------|
| Repository | mono/SkiaSharp |
| Analyzed | 2026-11-24T04:30:00Z |
| Type | type/bug (0.98 (98%)) |
| Area | area/SkiaSharp (0.99 (99%)) |
| Suggested action | ready-to-fix (0.97 (97%)) |

**Issue Summary:** SKRuntimeEffectUniforms.Add performs an unnecessary O(n) uniform-name scan before a second dictionary lookup on a per-frame path, degrading managed throughput for animated SkSL shaders.

**Analysis:** The issue is a real managed throughput defect in SKRuntimeEffectUniforms.Add: the constructor builds a name-to-Variable dictionary, but Add first scans the parallel names array and then looks up the same key again. The current source still has this two-pass implementation, while draft PR #4713 proposes the direct dictionary lookup and preserves the existing exception behavior.

**Recommendations:** **ready-to-fix** — The root cause is directly visible in the current source and a matching draft PR with benchmark and behavior-equivalence evidence is already available.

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

1. Create an SKRuntimeEffect with multiple uniforms.
2. Set uniforms by name through SKRuntimeEffectUniforms.Add or the string indexer in a per-frame loop.
3. Measure the lookup cost as the uniform count increases; the current implementation performs a linear scan followed by a dictionary lookup.

**Environment:** Benchmark report: .NET 10.0.10, net10.0, AMD EPYC 7763; worst-case last-name lookup measured for 4, 16, and 48 uniforms.

**Repository links:**
- https://github.com/mono/SkiaSharp/pull/4713 — Draft PR implementing a single TryGetValue lookup and equivalence tests.
- https://github.com/mono/SkiaSharp/issues/4784 — Related report of the redundant O(n) name scan in SKRuntimeEffectUniforms.Add.
- https://github.com/mono/SkiaSharp/issues/4810 — Related report of resolving each uniform name twice.
- https://github.com/mono/SkiaSharp/issues/4511 — Related report about pre-sizing the SKRuntimeEffectUniforms lookup map.

### Bug Signals

| Field | Value |
|-------|-------|
| Severity | low |
| Regression claimed | False |
| Error type | performance |
| Error message | — |
| Repro quality | complete |
| Target frameworks | net10.0 |

### Fix Status

| Field | Value |
|-------|-------|
| Likely fixed | False |
| Confidence | 0.99 (99%) |
| Reason | The checked-out implementation still uses Array.IndexOf followed by uniforms[name]. Draft PR #4713 contains the described TryGetValue fix and matching tests, but it is open and unmerged. |
| Related PRs | #4713 |
| Related commits | — |
| Fixed in version | — |

## Analysis

### Technical Summary

The issue is a real managed throughput defect in SKRuntimeEffectUniforms.Add: the constructor builds a name-to-Variable dictionary, but Add first scans the parallel names array and then looks up the same key again. The current source still has this two-pass implementation, while draft PR #4713 proposes the direct dictionary lookup and preserves the existing exception behavior.

### Rationale

The reported hot path and benchmark evidence identify a measurable performance defect rather than a usage question. SKRuntimeEffectUniforms is in area/SkiaSharp, and the impact is throughput-only with no incorrect output or crash signal. The fix is localized and ABI-safe, but the issue remains open because the matching PR is not merged.

### Key Signals

- "The old implementation did two string-comparison passes to produce one result" — **issue body** (The linear scan is redundant because the dictionary contains the same uniform names.)
- "New is constant O(1) (~7.9 ns); Old grows O(n) with uniform count" — **issue body** (The performance impact is measurable and scales with the number of uniforms.)
- "Draft PR #4713 replaces both with a single uniforms.TryGetValue(name, out var uniform)" — **related pull request** (A concrete, ABI-safe fix and behavior-equivalence test already exist but have not landed.)

### Code Investigation

| File | Lines | Relevance | Finding |
|------|-------|-----------|---------|
| `binding/SkiaSharp/SKRuntimeEffect.cs` | 355-370 | direct | The SKRuntimeEffectUniforms constructor materializes names and creates the uniforms dictionary with names.Length capacity, then inserts each declared name as a Variable keyed by that same name. |
| `binding/SkiaSharp/SKRuntimeEffect.cs` | 439-459 | direct | Add first calls Array.IndexOf(names, name) only to detect absence and then performs a separate uniforms[name] lookup before validation and writing. |
| `tests/Tests/SkiaSharp/SKRuntimeEffectTest.cs` | 409-453, 653-664 | related | Existing tests verify complete uniform-map behavior, packed data, and that unknown names throw ArgumentOutOfRangeException; these provide coverage for preserving lookup semantics while optimizing the implementation. |

### Workarounds

- Until the fix is merged, avoid assigning unchanged uniforms every frame and update only values that actually changed where the shader design permits.
- Apply the direct TryGetValue implementation from draft PR #4713; it preserves the public API and existing missing-name exception behavior.

### Next Questions

- Should the related reports #4784 and #4810 be linked or consolidated with this issue before the fix PR is merged?
- Should the benchmark and equivalence test from draft PR #4713 land together with the implementation?

### Resolution Proposals

**Hypothesis:** SKRuntimeEffectUniforms.Add redundantly searches the names array and then hashes the same string for a dictionary lookup; replacing the two operations with TryGetValue removes the linear scan without changing uniform offsets or exception behavior.

1. **Merge the existing direct dictionary lookup fix** — fix, confidence 0.98 (98%), cost/s, validated=untested
   - Complete and merge draft PR #4713, retaining its behavior-equivalence test and benchmark evidence. The implementation should use uniforms.TryGetValue(name, out var uniform) and throw the existing ArgumentOutOfRangeException on a miss.
2. **Reduce unnecessary per-frame assignments** — workaround, confidence 0.75 (75%), cost/xs, validated=untested
   - As an interim application workaround, update only uniforms whose values changed instead of assigning every uniform on every frame. This reduces calls into Add but does not fix the redundant lookup for assignments that remain.

**Recommended proposal:** Merge the existing direct dictionary lookup fix

**Why:** The source confirms the redundant scan, the proposed change is ABI-safe and localized, and the draft PR includes measured speedup plus byte-equivalence and exception tests.

## Recommendations

### Actionability

| Field | Value |
|-------|-------|
| Suggested action | ready-to-fix |
| Confidence | 0.97 (97%) |
| Reason | The root cause is directly visible in the current source and a matching draft PR with benchmark and behavior-equivalence evidence is already available. |
| Suggested repro platform | linux |

### Automatable Actions

| Type | Risk | Confidence | Description | Details |
|------|------|------------|-------------|---------|
| update-labels | low | 0.99 (99%) | Apply the performance bug, SkiaSharp area, throughput, and triaged labels. | labels=type/bug, area/SkiaSharp, tenet/performance, perf/throughput, triage/triaged |
| link-related | low | 0.95 (95%) | Link the existing implementation PR and duplicate-symptom performance reports for maintainer consolidation. | linkedIssue=#4784 |
| link-related | low | 0.95 (95%) | Link the related report describing the same two-pass uniform lookup. | linkedIssue=#4810 |

<details>
<summary>Raw JSON</summary>

```json
{
  "meta": {
    "schemaVersion": "1.0",
    "number": 4712,
    "repo": "mono/SkiaSharp",
    "analyzedAt": "2026-11-24T04:30:00Z",
    "currentLabels": [
      "tenet/performance",
      "partner/agentic-workflows",
      "perf/throughput"
    ]
  },
  "summary": "SKRuntimeEffectUniforms.Add performs an unnecessary O(n) uniform-name scan before a second dictionary lookup on a per-frame path, degrading managed throughput for animated SkSL shaders.",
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
      "severity": "low",
      "regressionClaimed": false,
      "errorType": "performance",
      "reproQuality": "complete",
      "targetFrameworks": [
        "net10.0"
      ]
    },
    "reproEvidence": {
      "stepsToReproduce": [
        "Create an SKRuntimeEffect with multiple uniforms.",
        "Set uniforms by name through SKRuntimeEffectUniforms.Add or the string indexer in a per-frame loop.",
        "Measure the lookup cost as the uniform count increases; the current implementation performs a linear scan followed by a dictionary lookup."
      ],
      "environmentDetails": "Benchmark report: .NET 10.0.10, net10.0, AMD EPYC 7763; worst-case last-name lookup measured for 4, 16, and 48 uniforms.",
      "repoLinks": [
        {
          "url": "https://github.com/mono/SkiaSharp/pull/4713",
          "description": "Draft PR implementing a single TryGetValue lookup and equivalence tests."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/4784",
          "description": "Related report of the redundant O(n) name scan in SKRuntimeEffectUniforms.Add."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/4810",
          "description": "Related report of resolving each uniform name twice."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/4511",
          "description": "Related report about pre-sizing the SKRuntimeEffectUniforms lookup map."
        }
      ]
    },
    "fixStatus": {
      "likelyFixed": false,
      "confidence": 0.99,
      "reason": "The checked-out implementation still uses Array.IndexOf followed by uniforms[name]. Draft PR #4713 contains the described TryGetValue fix and matching tests, but it is open and unmerged.",
      "relatedPRs": [
        4713
      ]
    }
  },
  "analysis": {
    "summary": "The issue is a real managed throughput defect in SKRuntimeEffectUniforms.Add: the constructor builds a name-to-Variable dictionary, but Add first scans the parallel names array and then looks up the same key again. The current source still has this two-pass implementation, while draft PR #4713 proposes the direct dictionary lookup and preserves the existing exception behavior.",
    "rationale": "The reported hot path and benchmark evidence identify a measurable performance defect rather than a usage question. SKRuntimeEffectUniforms is in area/SkiaSharp, and the impact is throughput-only with no incorrect output or crash signal. The fix is localized and ABI-safe, but the issue remains open because the matching PR is not merged.",
    "keySignals": [
      {
        "text": "The old implementation did two string-comparison passes to produce one result",
        "source": "issue body",
        "interpretation": "The linear scan is redundant because the dictionary contains the same uniform names."
      },
      {
        "text": "New is constant O(1) (~7.9 ns); Old grows O(n) with uniform count",
        "source": "issue body",
        "interpretation": "The performance impact is measurable and scales with the number of uniforms."
      },
      {
        "text": "Draft PR #4713 replaces both with a single uniforms.TryGetValue(name, out var uniform)",
        "source": "related pull request",
        "interpretation": "A concrete, ABI-safe fix and behavior-equivalence test already exist but have not landed."
      }
    ],
    "codeInvestigation": [
      {
        "file": "binding/SkiaSharp/SKRuntimeEffect.cs",
        "lines": "355-370",
        "finding": "The SKRuntimeEffectUniforms constructor materializes names and creates the uniforms dictionary with names.Length capacity, then inserts each declared name as a Variable keyed by that same name.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/SKRuntimeEffect.cs",
        "lines": "439-459",
        "finding": "Add first calls Array.IndexOf(names, name) only to detect absence and then performs a separate uniforms[name] lookup before validation and writing.",
        "relevance": "direct"
      },
      {
        "file": "tests/Tests/SkiaSharp/SKRuntimeEffectTest.cs",
        "lines": "409-453, 653-664",
        "finding": "Existing tests verify complete uniform-map behavior, packed data, and that unknown names throw ArgumentOutOfRangeException; these provide coverage for preserving lookup semantics while optimizing the implementation.",
        "relevance": "related"
      }
    ],
    "workarounds": [
      "Until the fix is merged, avoid assigning unchanged uniforms every frame and update only values that actually changed where the shader design permits.",
      "Apply the direct TryGetValue implementation from draft PR #4713; it preserves the public API and existing missing-name exception behavior."
    ],
    "nextQuestions": [
      "Should the related reports #4784 and #4810 be linked or consolidated with this issue before the fix PR is merged?",
      "Should the benchmark and equivalence test from draft PR #4713 land together with the implementation?"
    ],
    "resolution": {
      "hypothesis": "SKRuntimeEffectUniforms.Add redundantly searches the names array and then hashes the same string for a dictionary lookup; replacing the two operations with TryGetValue removes the linear scan without changing uniform offsets or exception behavior.",
      "proposals": [
        {
          "title": "Merge the existing direct dictionary lookup fix",
          "description": "Complete and merge draft PR #4713, retaining its behavior-equivalence test and benchmark evidence. The implementation should use uniforms.TryGetValue(name, out var uniform) and throw the existing ArgumentOutOfRangeException on a miss.",
          "category": "fix",
          "confidence": 0.98,
          "effort": "cost/s",
          "validated": "untested"
        },
        {
          "title": "Reduce unnecessary per-frame assignments",
          "description": "As an interim application workaround, update only uniforms whose values changed instead of assigning every uniform on every frame. This reduces calls into Add but does not fix the redundant lookup for assignments that remain.",
          "category": "workaround",
          "confidence": 0.75,
          "effort": "cost/xs",
          "validated": "untested"
        }
      ],
      "recommendedProposal": "Merge the existing direct dictionary lookup fix",
      "recommendedReason": "The source confirms the redundant scan, the proposed change is ABI-safe and localized, and the draft PR includes measured speedup plus byte-equivalence and exception tests."
    }
  },
  "output": {
    "actionability": {
      "suggestedAction": "ready-to-fix",
      "confidence": 0.97,
      "reason": "The root cause is directly visible in the current source and a matching draft PR with benchmark and behavior-equivalence evidence is already available.",
      "suggestedReproPlatform": "linux"
    },
    "actions": [
      {
        "type": "update-labels",
        "description": "Apply the performance bug, SkiaSharp area, throughput, and triaged labels.",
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
        "type": "link-related",
        "description": "Link the existing implementation PR and duplicate-symptom performance reports for maintainer consolidation.",
        "risk": "low",
        "confidence": 0.95,
        "linkedIssue": 4784
      },
      {
        "type": "link-related",
        "description": "Link the related report describing the same two-pass uniform lookup.",
        "risk": "low",
        "confidence": 0.95,
        "linkedIssue": 4810
      }
    ]
  }
}
```

</details>
