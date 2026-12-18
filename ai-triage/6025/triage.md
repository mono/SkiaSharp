# Issue Triage Report — #6025

| Field | Value |
|-------|-------|
| Repository | dotnet/SkiaSharp |
| Analyzed | 2026-12-18T17:30:00Z |
| Type | type/enhancement (0.86 (86%)) |
| Area | area/libSkiaSharp.native (0.98 (98%)) |
| Suggested action | needs-investigation (0.94 (94%)) |

**Issue Summary:** The reporter measured substantial CPU-raster rendering overhead from Linux x64 -mretpoline and Windows /guard:cf in SkiaSharp 4.159.0 native builds, with smaller GPU effects and identical rendered or codec outputs.

**Analysis:** This is a well-supported native-build performance investigation: the reported flags are present in the current build scripts, the benchmark compares otherwise equivalent binaries, and the reported output hashes remain identical. Linux CPU-raster drawing is the largest measured impact, while Windows is smaller and codec work is mostly unaffected; removing the flags would trade security hardening for speed and therefore needs maintainer and policy review.

**Recommendations:** **needs-investigation** — The issue contains detailed, repeatable evidence of a substantial native rendering cost, but changing security mitigations requires policy review and broader production-toolchain measurements.

---

## Classification

| Field | Value |
|-------|-------|
| Type | type/enhancement |
| Area | area/libSkiaSharp.native |
| Platforms | os/Linux, os/Windows-Classic |
| Backends | backend/Raster, backend/Vulkan, backend/OpenGL |
| Tenets | tenet/performance, tenet/reliability |
| Perf | perf/rendering |
| Partner | — |

## Evidence

### Reproduction

1. Build or obtain the SkiaSharp 4.159.0 native library with the hardening flag enabled and a matching build with only that flag removed.
2. Run the supplied standalone benchmark against both native libraries using the same managed SkiaSharp assembly.
3. Compare CPU-raster frame times, GPU submission times, codec timings, and output checksums across the reported scenes.

**Environment:** SkiaSharp 4.159.0; Linux WSL2 Ubuntu 24.04 on AMD EPYC 4244P with Clang 18.1.3; Windows 11 on Intel i5-8365U with Clang 22.1.7/MSVC 14.43. The follow-up benchmark used 8 processes per build and found Linux drawing geomean -49.0% and Windows drawing geomean -12.6% without the respective flag.

**Related issues:** #3218, #3281, #6050

**Repository links:**
- https://github.com/dotnet/SkiaSharp/issues/3218 — Prior request to enable Windows CFG for libSkiaSharp.dll under BinSkim BA2008.
- https://github.com/dotnet/SkiaSharp/issues/3281 — Related CFG hardening request covering the Windows native libraries.
- https://github.com/dotnet/SkiaSharp/issues/6050 — Related Linux native hardening issue that explicitly cites the performance trade-off in this report.

### Bug Signals

| Field | Value |
|-------|-------|
| Severity | medium |
| Regression claimed | False |
| Error type | performance |
| Error message | — |
| Repro quality | complete |
| Target frameworks | net10.0 |

### Version Analysis

| Field | Value |
|-------|-------|
| Mentioned versions | 4.159.0 |
| Worked in | — |
| Broke in | — |
| Current relevance | likely |
| Relevance reason | The current native build scripts still emit -mretpoline for Linux x64 and /guard:cf for Windows builds, so the measured trade-off applies to the present build configuration. |

## Analysis

### Technical Summary

This is a well-supported native-build performance investigation: the reported flags are present in the current build scripts, the benchmark compares otherwise equivalent binaries, and the reported output hashes remain identical. Linux CPU-raster drawing is the largest measured impact, while Windows is smaller and codec work is mostly unaffected; removing the flags would trade security hardening for speed and therefore needs maintainer and policy review.

### Rationale

The issue requests a decision and further investigation about security mitigations, not a bug fix for incorrect pixels or crashes. The benchmark is unusually complete but uses local toolchains and does not cover hardware GPUs, Intel Linux, or all architectures, so the correct next step is controlled investigation rather than immediate removal of the flags.

### Key Signals

- "Linux geomean draw: -49.0% over 22 scenes" — **issue comment** (The retpoline cost is large and consistently concentrated in CPU-raster drawing.)
- "Windows geomean draw: -12.6% over 22 scenes" — **issue comment** (CFG has a material but smaller measured rendering cost on the tested Windows machine.)
- "The flags don't change the output" — **issue comment** (The observed difference is performance-only in the tested scenarios, not rendering correctness.)
- "The current build uses '-mretpoline' for Linux x64" — **native/linux/build.cake:48-50** (The Linux result maps directly to the repository's current x64 native build configuration.)
- "guardLdflag ... '/guard:cf,nolongjmp' ... otherwise '/guard:cf'" — **native/windows/build.cake:70** (Windows retains CFG, with a specific x64 Clang longjmp exception, so security policy and linker behavior must be considered before changing it.)

### Code Investigation

| File | Lines | Relevance | Finding |
|------|-------|-----------|---------|
| `native/linux/build.cake` | 48-50, 84 | direct | The Linux native build selects -mretpoline for x64 and injects it into extra_cflags; arm/arm64 use -mharden-sls=all and other architectures use no corresponding flag. |
| `native/windows/build.cake` | 64-70, 96 | direct | The Windows native build passes /guard:cf in compiler flags and links with /guard:cf, or /guard:cf,nolongjmp for x64 Clang builds to avoid the documented LLVM longjmp issue. |
| `documentation/docfx/releases/3.119.2.md` | 17, 29-48 | related | The project documents native CFG and Spectre mitigation as deliberate security hardening introduced for shipped binaries. |
| `documentation/docfx/releases/4.158.1.md` | 17 | context | Recent release documentation explicitly describes retaining CFG while applying the x64 Clang nolongjmp workaround. |

### Workarounds

- Consumers can use the shipped binaries and accept the hardening overhead; no supported package-level switch exists to disable these native compiler/linker flags.
- For controlled internal benchmarking, build a matching native library with the flag changed, but treat that as an unsupported custom native build because it changes the security posture and must remain ABI-compatible with the managed assembly.

### Next Questions

- Do Microsoft or other release policies require retpoline specifically for Linux ELF binaries, or can the mitigation be scoped to selected code paths?
- Can the Linux and Windows results be reproduced with the CI toolchains and on representative hardware GPUs, Intel Linux, ARM64, and other supported architectures?
- Can profiling identify a safe scope for retaining hardening in codecs and font parsing while reducing raster-pipeline overhead?

### Resolution Proposals

**Hypothesis:** The flags add checks or thunk indirection to hot indirect-call paths in Skia's CPU raster pipeline, producing the measured drawing slowdown while leaving output unchanged; codec paths are less affected, especially on Windows.

1. **Reproduce with CI toolchains and broaden the benchmark matrix** — investigation, confidence 0.93 (93%), cost/m, validated=untested
   - Repeat the benchmark with the repository's production toolchains and representative Linux/Windows CPUs, GPU backends, and architectures before changing a security mitigation.
2. **Evaluate narrowly scoped hardening for raster hot paths** — investigation, confidence 0.78 (78%), cost/l, validated=untested
   - Use profiling and compiler/linker experiments to determine whether security mitigations can remain enabled for codecs, font handling, and other untrusted-input paths while avoiding the largest raster-pipeline cost.
3. **Document the security/performance trade-off** — alternative, confidence 0.82 (82%), cost/s, validated=untested
   - If policy requires the current flags, publish the measured trade-off and supported custom-build guidance rather than removing hardening from official packages.

**Recommended proposal:** Reproduce with CI toolchains and broaden the benchmark matrix

**Why:** The measurements are strong but local and incomplete across hardware and build environments. A broader, production-toolchain comparison is the lowest-risk way to separate a general trade-off from machine/toolchain-specific results before making a security-sensitive build change.

## Recommendations

### Actionability

| Field | Value |
|-------|-------|
| Suggested action | needs-investigation |
| Confidence | 0.94 (94%) |
| Reason | The issue contains detailed, repeatable evidence of a substantial native rendering cost, but changing security mitigations requires policy review and broader production-toolchain measurements. |
| Suggested repro platform | linux |

### Automatable Actions

| Type | Risk | Confidence | Description | Details |
|------|------|------------|-------------|---------|
| update-labels | low | 0.98 (98%) | Apply the performance, native, platform, backend, reliability, and triaged classification labels. | labels=type/enhancement, area/libSkiaSharp.native, os/Linux, os/Windows-Classic, backend/Raster, backend/Vulkan, backend/OpenGL, tenet/performance, tenet/reliability, perf/rendering, triage/triaged |
| link-related | low | 0.90 (90%) | Link the prior CFG and native-hardening issues as related context. | linkedIssue=#3218 |
| link-related | low | 0.90 (90%) | Link the related Windows CFG coverage issue. | linkedIssue=#3281 |
| link-related | low | 0.86 (86%) | Link the related Linux stack-protector hardening issue. | linkedIssue=#6050 |

<details>
<summary>Raw JSON</summary>

```json
{
  "meta": {
    "schemaVersion": "1.0",
    "number": 6025,
    "repo": "dotnet/SkiaSharp",
    "analyzedAt": "2026-12-18T17:30:00Z",
    "currentLabels": []
  },
  "summary": "The reporter measured substantial CPU-raster rendering overhead from Linux x64 -mretpoline and Windows /guard:cf in SkiaSharp 4.159.0 native builds, with smaller GPU effects and identical rendered or codec outputs.",
  "classification": {
    "type": {
      "value": "type/enhancement",
      "confidence": 0.86
    },
    "area": {
      "value": "area/libSkiaSharp.native",
      "confidence": 0.98
    },
    "platforms": [
      "os/Linux",
      "os/Windows-Classic"
    ],
    "backends": [
      "backend/Raster",
      "backend/Vulkan",
      "backend/OpenGL"
    ],
    "tenets": [
      "tenet/performance",
      "tenet/reliability"
    ],
    "perf": [
      "perf/rendering"
    ]
  },
  "evidence": {
    "bugSignals": {
      "severity": "medium",
      "regressionClaimed": false,
      "errorType": "performance",
      "reproQuality": "complete",
      "targetFrameworks": [
        "net10.0"
      ]
    },
    "reproEvidence": {
      "stepsToReproduce": [
        "Build or obtain the SkiaSharp 4.159.0 native library with the hardening flag enabled and a matching build with only that flag removed.",
        "Run the supplied standalone benchmark against both native libraries using the same managed SkiaSharp assembly.",
        "Compare CPU-raster frame times, GPU submission times, codec timings, and output checksums across the reported scenes."
      ],
      "environmentDetails": "SkiaSharp 4.159.0; Linux WSL2 Ubuntu 24.04 on AMD EPYC 4244P with Clang 18.1.3; Windows 11 on Intel i5-8365U with Clang 22.1.7/MSVC 14.43. The follow-up benchmark used 8 processes per build and found Linux drawing geomean -49.0% and Windows drawing geomean -12.6% without the respective flag.",
      "relatedIssues": [
        3218,
        3281,
        6050
      ],
      "repoLinks": [
        {
          "url": "https://github.com/dotnet/SkiaSharp/issues/3218",
          "description": "Prior request to enable Windows CFG for libSkiaSharp.dll under BinSkim BA2008."
        },
        {
          "url": "https://github.com/dotnet/SkiaSharp/issues/3281",
          "description": "Related CFG hardening request covering the Windows native libraries."
        },
        {
          "url": "https://github.com/dotnet/SkiaSharp/issues/6050",
          "description": "Related Linux native hardening issue that explicitly cites the performance trade-off in this report."
        }
      ]
    },
    "versionAnalysis": {
      "mentionedVersions": [
        "4.159.0"
      ],
      "currentRelevance": "likely",
      "relevanceReason": "The current native build scripts still emit -mretpoline for Linux x64 and /guard:cf for Windows builds, so the measured trade-off applies to the present build configuration."
    }
  },
  "analysis": {
    "summary": "This is a well-supported native-build performance investigation: the reported flags are present in the current build scripts, the benchmark compares otherwise equivalent binaries, and the reported output hashes remain identical. Linux CPU-raster drawing is the largest measured impact, while Windows is smaller and codec work is mostly unaffected; removing the flags would trade security hardening for speed and therefore needs maintainer and policy review.",
    "rationale": "The issue requests a decision and further investigation about security mitigations, not a bug fix for incorrect pixels or crashes. The benchmark is unusually complete but uses local toolchains and does not cover hardware GPUs, Intel Linux, or all architectures, so the correct next step is controlled investigation rather than immediate removal of the flags.",
    "keySignals": [
      {
        "text": "Linux geomean draw: -49.0% over 22 scenes",
        "source": "issue comment",
        "interpretation": "The retpoline cost is large and consistently concentrated in CPU-raster drawing."
      },
      {
        "text": "Windows geomean draw: -12.6% over 22 scenes",
        "source": "issue comment",
        "interpretation": "CFG has a material but smaller measured rendering cost on the tested Windows machine."
      },
      {
        "text": "The flags don't change the output",
        "source": "issue comment",
        "interpretation": "The observed difference is performance-only in the tested scenarios, not rendering correctness."
      },
      {
        "text": "The current build uses '-mretpoline' for Linux x64",
        "source": "native/linux/build.cake:48-50",
        "interpretation": "The Linux result maps directly to the repository's current x64 native build configuration."
      },
      {
        "text": "guardLdflag ... '/guard:cf,nolongjmp' ... otherwise '/guard:cf'",
        "source": "native/windows/build.cake:70",
        "interpretation": "Windows retains CFG, with a specific x64 Clang longjmp exception, so security policy and linker behavior must be considered before changing it."
      }
    ],
    "codeInvestigation": [
      {
        "file": "native/linux/build.cake",
        "lines": "48-50, 84",
        "finding": "The Linux native build selects -mretpoline for x64 and injects it into extra_cflags; arm/arm64 use -mharden-sls=all and other architectures use no corresponding flag.",
        "relevance": "direct"
      },
      {
        "file": "native/windows/build.cake",
        "lines": "64-70, 96",
        "finding": "The Windows native build passes /guard:cf in compiler flags and links with /guard:cf, or /guard:cf,nolongjmp for x64 Clang builds to avoid the documented LLVM longjmp issue.",
        "relevance": "direct"
      },
      {
        "file": "documentation/docfx/releases/3.119.2.md",
        "lines": "17, 29-48",
        "finding": "The project documents native CFG and Spectre mitigation as deliberate security hardening introduced for shipped binaries.",
        "relevance": "related"
      },
      {
        "file": "documentation/docfx/releases/4.158.1.md",
        "lines": "17",
        "finding": "Recent release documentation explicitly describes retaining CFG while applying the x64 Clang nolongjmp workaround.",
        "relevance": "context"
      }
    ],
    "workarounds": [
      "Consumers can use the shipped binaries and accept the hardening overhead; no supported package-level switch exists to disable these native compiler/linker flags.",
      "For controlled internal benchmarking, build a matching native library with the flag changed, but treat that as an unsupported custom native build because it changes the security posture and must remain ABI-compatible with the managed assembly."
    ],
    "nextQuestions": [
      "Do Microsoft or other release policies require retpoline specifically for Linux ELF binaries, or can the mitigation be scoped to selected code paths?",
      "Can the Linux and Windows results be reproduced with the CI toolchains and on representative hardware GPUs, Intel Linux, ARM64, and other supported architectures?",
      "Can profiling identify a safe scope for retaining hardening in codecs and font parsing while reducing raster-pipeline overhead?"
    ],
    "resolution": {
      "hypothesis": "The flags add checks or thunk indirection to hot indirect-call paths in Skia's CPU raster pipeline, producing the measured drawing slowdown while leaving output unchanged; codec paths are less affected, especially on Windows.",
      "proposals": [
        {
          "title": "Reproduce with CI toolchains and broaden the benchmark matrix",
          "description": "Repeat the benchmark with the repository's production toolchains and representative Linux/Windows CPUs, GPU backends, and architectures before changing a security mitigation.",
          "category": "investigation",
          "validated": "untested",
          "confidence": 0.93,
          "effort": "cost/m"
        },
        {
          "title": "Evaluate narrowly scoped hardening for raster hot paths",
          "description": "Use profiling and compiler/linker experiments to determine whether security mitigations can remain enabled for codecs, font handling, and other untrusted-input paths while avoiding the largest raster-pipeline cost.",
          "category": "investigation",
          "validated": "untested",
          "confidence": 0.78,
          "effort": "cost/l"
        },
        {
          "title": "Document the security/performance trade-off",
          "description": "If policy requires the current flags, publish the measured trade-off and supported custom-build guidance rather than removing hardening from official packages.",
          "category": "alternative",
          "validated": "untested",
          "confidence": 0.82,
          "effort": "cost/s"
        }
      ],
      "recommendedProposal": "Reproduce with CI toolchains and broaden the benchmark matrix",
      "recommendedReason": "The measurements are strong but local and incomplete across hardware and build environments. A broader, production-toolchain comparison is the lowest-risk way to separate a general trade-off from machine/toolchain-specific results before making a security-sensitive build change."
    }
  },
  "output": {
    "actionability": {
      "suggestedAction": "needs-investigation",
      "confidence": 0.94,
      "reason": "The issue contains detailed, repeatable evidence of a substantial native rendering cost, but changing security mitigations requires policy review and broader production-toolchain measurements.",
      "suggestedReproPlatform": "linux"
    },
    "actions": [
      {
        "type": "update-labels",
        "description": "Apply the performance, native, platform, backend, reliability, and triaged classification labels.",
        "risk": "low",
        "confidence": 0.98,
        "labels": [
          "type/enhancement",
          "area/libSkiaSharp.native",
          "os/Linux",
          "os/Windows-Classic",
          "backend/Raster",
          "backend/Vulkan",
          "backend/OpenGL",
          "tenet/performance",
          "tenet/reliability",
          "perf/rendering",
          "triage/triaged"
        ]
      },
      {
        "type": "link-related",
        "description": "Link the prior CFG and native-hardening issues as related context.",
        "risk": "low",
        "confidence": 0.9,
        "linkedIssue": 3218
      },
      {
        "type": "link-related",
        "description": "Link the related Windows CFG coverage issue.",
        "risk": "low",
        "confidence": 0.9,
        "linkedIssue": 3281
      },
      {
        "type": "link-related",
        "description": "Link the related Linux stack-protector hardening issue.",
        "risk": "low",
        "confidence": 0.86,
        "linkedIssue": 6050
      }
    ]
  }
}
```

</details>
