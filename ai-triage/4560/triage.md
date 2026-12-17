# Issue Triage Report — #4560

| Field | Value |
|-------|-------|
| Repository | mono/SkiaSharp |
| Analyzed | 2026-11-15T04:17:45Z |
| Type | type/bug (0.94 (94%)) |
| Area | area/Build (0.98 (98%)) |
| Suggested action | needs-investigation (0.90 (90%)) |

**Issue Summary:** The WASM native-build script documents conflicting and unverified explanations for static-archive filename suffixes while continuing to accept all observed variants, with a Graphite/emdawnwebgpu build reported to produce plain Skia .a archives and a libHarfBuzzSharp.wasm.a archive.

**Analysis:** The build remains operational because the Skia archive merge accepts .a.wasm, .wasm.a, and .a while excluding libSkiaSharp and any libHarfBuzzSharp variant. The HarfBuzz copy task, however, only accepts .a.wasm and .wasm.a, and its emsdk-version explanation conflicts with the merge task's build-mode explanation. The script runs SkiaSharp and HarfBuzzSharp through separate GnNinja invocations, so the claimed causal rule cannot be established from the script alone; a controlled matrix is needed before comments or fallback patterns are narrowed.

**Recommendations:** **needs-investigation** — The comment conflict and the defensive fallback behavior are confirmed in the current source, but the actual archive-naming determinant requires controlled native builds and GN/toolchain inspection.

---

## Classification

| Field | Value |
|-------|-------|
| Type | type/bug |
| Area | area/Build |
| Platforms | os/WASM |
| Backends | — |
| Tenets | tenet/reliability |
| Perf | — |
| Partner | — |
| Current labels | type/bug |

## Evidence

### Reproduction

1. Build the Graphite/emdawnwebgpu WASM configuration with emsdk 3.1.56.
2. Inspect externals/skia/out/wasm for the static archive filenames.
3. Compare the observed suffixes with the merge and HarfBuzz-copy comments in native/wasm/build.cake.

**Environment:** Observed on macOS through the Docker emsdk 3.1.56 build; the report concerns the cross-platform WASM native-build script and a nightly/CI Graphite branch.

**Related issues:** #3968, #2494, #1725, #1850

**Repository links:**
- https://github.com/mono/SkiaSharp/pull/3968 — Graphite bindings work that the issue identifies as the follow-up context for the WASM Graphite path.
- https://github.com/mono/SkiaSharp/issues/2494 — Closed WASM build-error report showing prior Emscripten-version-sensitive static-linking work; not a duplicate.
- https://github.com/mono/SkiaSharp/issues/1725 — Closed WASM HarfBuzz static-linking report; related platform context, not a duplicate.
- https://github.com/mono/SkiaSharp/issues/1850 — Closed question about linking a WASM .a library; related archive-consumer context, not a duplicate.

### Bug Signals

| Field | Value |
|-------|-------|
| Severity | low |
| Regression claimed | False |
| Error type | other |
| Error message | Contradictory and unverified archive-naming comments in native/wasm/build.cake. |
| Repro quality | partial |
| Target frameworks | — |

### Version Analysis

| Field | Value |
|-------|-------|
| Mentioned versions | emsdk 3.1.56 |
| Worked in | — |
| Broke in | — |
| Current relevance | likely |
| Relevance reason | The checked-in script still contains both competing explanations and the same three-pattern merge fallback. |

## Analysis

### Technical Summary

The build remains operational because the Skia archive merge accepts .a.wasm, .wasm.a, and .a while excluding libSkiaSharp and any libHarfBuzzSharp variant. The HarfBuzz copy task, however, only accepts .a.wasm and .wasm.a, and its emsdk-version explanation conflicts with the merge task's build-mode explanation. The script runs SkiaSharp and HarfBuzzSharp through separate GnNinja invocations, so the claimed causal rule cannot be established from the script alone; a controlled matrix is needed before comments or fallback patterns are narrowed.

### Rationale

This is a low-impact correctness and maintainability bug: the output is not currently broken, but contradictory comments can lead future maintainers to remove a needed fallback or diagnose a WASM build incorrectly. It is specific to the WASM native-build pipeline, not a rendering backend or public API issue. The reporter provides one observed configuration but not the comparison builds needed to prove whether the determinant is build settings, toolchain version, target configuration, or an interaction of them.

### Key Signals

- "Skia archives are plain .a while libHarfBuzzSharp is libHarfBuzzSharp.wasm.a in the reported emsdk 3.1.56 Graphite build." — **issue body** (One configuration directly contradicts treating the three suffixes as interchangeable and is insufficient to establish a universal naming rule.)
- "The code defensively globs every naming variant so builds currently succeed." — **issue body and native/wasm/build.cake** (The immediate impact is misleading maintenance guidance rather than a reported build failure.)
- "Follow-up to #3968." — **issue body** (The Graphite/emdawnwebgpu configuration is relevant context but does not by itself establish the archive naming rule.)

### Code Investigation

| File | Lines | Relevance | Finding |
|------|-------|-----------|---------|
| `native/wasm/build.cake` | 152-156 | direct | The SkiaSharp GnNinja invocation sets is_canvaskit from SUPPORT_GRAPHITE and configures the Graphite/emdawnwebgpu path. |
| `native/wasm/build.cake` | 203-222 | direct | The merge comment attributes suffix differences to build mode, while the implementation intentionally collects .a.wasm, .wasm.a, and .a and excludes libSkiaSharp plus all libHarfBuzzSharp variants. |
| `native/wasm/build.cake` | 256-290 | direct | HarfBuzzSharp is built in a separate GnNinja invocation, but its copy fallback accepts only .a.wasm then .wasm.a and attributes that ordering to emsdk version. |

**Error fingerprint:** `wasm-static-archive-suffix-comment-conflict`

### Workarounds

- Do not narrow the existing merge glob based on either comment; it currently accepts all three observed suffix families and avoids a build break while the determinant is investigated.
- When consuming the produced native assets, use the canonical copies written to output/native/wasm rather than relying on an intermediate filename in externals/skia/out/wasm.

### Next Questions

- What archive names result from the default non-Graphite build with the same emsdk version?
- What archive names result from the same SkiaSharp and HarfBuzzSharp targets under a newer emsdk version?
- Which GN or Emscripten toolchain argument controls each target's archive output suffix, if any?
- Should the HarfBuzz copy fallback also deliberately accept plain .a, or is that output invalid for its target?

### Resolution Proposals

**Hypothesis:** Archive naming is influenced by target-specific GN/Emscripten configuration rather than a single documented emsdk-version rule, but the available report and checked-in script do not prove the exact determinant.

1. **Record a controlled archive-name matrix** — investigation, confidence 0.92 (92%), cost/s, validated=untested
   - Run the SkiaSharp and HarfBuzzSharp WASM tasks for default and Graphite configurations under emsdk 3.1.56 and the currently supported newer emsdk, then record every produced archive name and the effective GN arguments.
2. **Reconcile comments and fallback rules from the matrix** — fix, confidence 0.86 (86%), cost/xs, validated=untested
   - Replace the competing explanations with one evidence-backed comment. Keep every observed suffix as an explicitly defensive fallback unless the matrix proves it cannot occur, and make the HarfBuzz fallback policy match its documented contract.

**Recommended proposal:** Record a controlled archive-name matrix

**Why:** Changing comments or removing fallbacks before isolating the determinant would replace one unverified explanation with another and could regress a supported WASM configuration.

## Recommendations

### Actionability

| Field | Value |
|-------|-------|
| Suggested action | needs-investigation |
| Confidence | 0.90 (90%) |
| Reason | The comment conflict and the defensive fallback behavior are confirmed in the current source, but the actual archive-naming determinant requires controlled native builds and GN/toolchain inspection. |
| Suggested repro platform | linux |

### Automatable Actions

| Type | Risk | Confidence | Description | Details |
|------|------|------------|-------------|---------|
| update-labels | low | 0.98 (98%) | Apply the bug, build, WASM, and reliability labels. | labels=type/bug, area/Build, os/WASM, tenet/reliability |
| link-related | low | 0.90 (90%) | Record the Graphite work as related WASM build context. | linkedIssue=#3968 |

<details>
<summary>Raw JSON</summary>

```json
{
  "meta": {
    "schemaVersion": "1.0",
    "number": 4560,
    "repo": "mono/SkiaSharp",
    "analyzedAt": "2026-11-15T04:17:45Z",
    "currentLabels": [
      "type/bug"
    ]
  },
  "summary": "The WASM native-build script documents conflicting and unverified explanations for static-archive filename suffixes while continuing to accept all observed variants, with a Graphite/emdawnwebgpu build reported to produce plain Skia .a archives and a libHarfBuzzSharp.wasm.a archive.",
  "classification": {
    "type": {
      "value": "type/bug",
      "confidence": 0.94
    },
    "area": {
      "value": "area/Build",
      "confidence": 0.98
    },
    "platforms": [
      "os/WASM"
    ],
    "tenets": [
      "tenet/reliability"
    ]
  },
  "evidence": {
    "bugSignals": {
      "severity": "low",
      "regressionClaimed": false,
      "errorType": "other",
      "errorMessage": "Contradictory and unverified archive-naming comments in native/wasm/build.cake.",
      "reproQuality": "partial"
    },
    "reproEvidence": {
      "stepsToReproduce": [
        "Build the Graphite/emdawnwebgpu WASM configuration with emsdk 3.1.56.",
        "Inspect externals/skia/out/wasm for the static archive filenames.",
        "Compare the observed suffixes with the merge and HarfBuzz-copy comments in native/wasm/build.cake."
      ],
      "environmentDetails": "Observed on macOS through the Docker emsdk 3.1.56 build; the report concerns the cross-platform WASM native-build script and a nightly/CI Graphite branch.",
      "relatedIssues": [
        3968,
        2494,
        1725,
        1850
      ],
      "repoLinks": [
        {
          "url": "https://github.com/mono/SkiaSharp/pull/3968",
          "description": "Graphite bindings work that the issue identifies as the follow-up context for the WASM Graphite path."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/2494",
          "description": "Closed WASM build-error report showing prior Emscripten-version-sensitive static-linking work; not a duplicate."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/1725",
          "description": "Closed WASM HarfBuzz static-linking report; related platform context, not a duplicate."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/1850",
          "description": "Closed question about linking a WASM .a library; related archive-consumer context, not a duplicate."
        }
      ]
    },
    "versionAnalysis": {
      "mentionedVersions": [
        "emsdk 3.1.56"
      ],
      "currentRelevance": "likely",
      "relevanceReason": "The checked-in script still contains both competing explanations and the same three-pattern merge fallback."
    }
  },
  "analysis": {
    "summary": "The build remains operational because the Skia archive merge accepts .a.wasm, .wasm.a, and .a while excluding libSkiaSharp and any libHarfBuzzSharp variant. The HarfBuzz copy task, however, only accepts .a.wasm and .wasm.a, and its emsdk-version explanation conflicts with the merge task's build-mode explanation. The script runs SkiaSharp and HarfBuzzSharp through separate GnNinja invocations, so the claimed causal rule cannot be established from the script alone; a controlled matrix is needed before comments or fallback patterns are narrowed.",
    "rationale": "This is a low-impact correctness and maintainability bug: the output is not currently broken, but contradictory comments can lead future maintainers to remove a needed fallback or diagnose a WASM build incorrectly. It is specific to the WASM native-build pipeline, not a rendering backend or public API issue. The reporter provides one observed configuration but not the comparison builds needed to prove whether the determinant is build settings, toolchain version, target configuration, or an interaction of them.",
    "keySignals": [
      {
        "text": "Skia archives are plain .a while libHarfBuzzSharp is libHarfBuzzSharp.wasm.a in the reported emsdk 3.1.56 Graphite build.",
        "source": "issue body",
        "interpretation": "One configuration directly contradicts treating the three suffixes as interchangeable and is insufficient to establish a universal naming rule."
      },
      {
        "text": "The code defensively globs every naming variant so builds currently succeed.",
        "source": "issue body and native/wasm/build.cake",
        "interpretation": "The immediate impact is misleading maintenance guidance rather than a reported build failure."
      },
      {
        "text": "Follow-up to #3968.",
        "source": "issue body",
        "interpretation": "The Graphite/emdawnwebgpu configuration is relevant context but does not by itself establish the archive naming rule."
      }
    ],
    "codeInvestigation": [
      {
        "file": "native/wasm/build.cake",
        "lines": "152-156",
        "finding": "The SkiaSharp GnNinja invocation sets is_canvaskit from SUPPORT_GRAPHITE and configures the Graphite/emdawnwebgpu path.",
        "relevance": "direct"
      },
      {
        "file": "native/wasm/build.cake",
        "lines": "203-222",
        "finding": "The merge comment attributes suffix differences to build mode, while the implementation intentionally collects .a.wasm, .wasm.a, and .a and excludes libSkiaSharp plus all libHarfBuzzSharp variants.",
        "relevance": "direct"
      },
      {
        "file": "native/wasm/build.cake",
        "lines": "256-290",
        "finding": "HarfBuzzSharp is built in a separate GnNinja invocation, but its copy fallback accepts only .a.wasm then .wasm.a and attributes that ordering to emsdk version.",
        "relevance": "direct"
      }
    ],
    "errorFingerprint": "wasm-static-archive-suffix-comment-conflict",
    "workarounds": [
      "Do not narrow the existing merge glob based on either comment; it currently accepts all three observed suffix families and avoids a build break while the determinant is investigated.",
      "When consuming the produced native assets, use the canonical copies written to output/native/wasm rather than relying on an intermediate filename in externals/skia/out/wasm."
    ],
    "nextQuestions": [
      "What archive names result from the default non-Graphite build with the same emsdk version?",
      "What archive names result from the same SkiaSharp and HarfBuzzSharp targets under a newer emsdk version?",
      "Which GN or Emscripten toolchain argument controls each target's archive output suffix, if any?",
      "Should the HarfBuzz copy fallback also deliberately accept plain .a, or is that output invalid for its target?"
    ],
    "resolution": {
      "hypothesis": "Archive naming is influenced by target-specific GN/Emscripten configuration rather than a single documented emsdk-version rule, but the available report and checked-in script do not prove the exact determinant.",
      "proposals": [
        {
          "title": "Record a controlled archive-name matrix",
          "description": "Run the SkiaSharp and HarfBuzzSharp WASM tasks for default and Graphite configurations under emsdk 3.1.56 and the currently supported newer emsdk, then record every produced archive name and the effective GN arguments.",
          "category": "investigation",
          "validated": "untested",
          "confidence": 0.92,
          "effort": "cost/s"
        },
        {
          "title": "Reconcile comments and fallback rules from the matrix",
          "description": "Replace the competing explanations with one evidence-backed comment. Keep every observed suffix as an explicitly defensive fallback unless the matrix proves it cannot occur, and make the HarfBuzz fallback policy match its documented contract.",
          "category": "fix",
          "validated": "untested",
          "confidence": 0.86,
          "effort": "cost/xs"
        }
      ],
      "recommendedProposal": "Record a controlled archive-name matrix",
      "recommendedReason": "Changing comments or removing fallbacks before isolating the determinant would replace one unverified explanation with another and could regress a supported WASM configuration."
    }
  },
  "output": {
    "actionability": {
      "suggestedAction": "needs-investigation",
      "confidence": 0.9,
      "reason": "The comment conflict and the defensive fallback behavior are confirmed in the current source, but the actual archive-naming determinant requires controlled native builds and GN/toolchain inspection.",
      "suggestedReproPlatform": "linux"
    },
    "actions": [
      {
        "type": "update-labels",
        "description": "Apply the bug, build, WASM, and reliability labels.",
        "risk": "low",
        "confidence": 0.98,
        "labels": [
          "type/bug",
          "area/Build",
          "os/WASM",
          "tenet/reliability"
        ]
      },
      {
        "type": "link-related",
        "description": "Record the Graphite work as related WASM build context.",
        "risk": "low",
        "confidence": 0.9,
        "linkedIssue": 3968
      }
    ]
  }
}
```

</details>
