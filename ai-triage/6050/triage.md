# Issue Triage Report — #6050

| Field | Value |
|-------|-------|
| Repository | dotnet/SkiaSharp |
| Analyzed | 2026-12-19T02:40:51Z |
| Type | type/enhancement (0.98 (98%)) |
| Area | area/libSkiaSharp.native (0.96 (96%)) |
| Suggested action | needs-investigation (0.91 (91%)) |

**Issue Summary:** The reporter requests adding -fstack-protector-strong to Linux libSkiaSharp and, if applicable, libHarfBuzzSharp native assets because BinSkim 4.4.9 reports BA3003 on the 4.154.0 and 4.159.0 linux-x64 NoDependencies binaries.

**Analysis:** The Linux Cake build centralizes GN arguments for both libSkiaSharp and libHarfBuzzSharp in native/linux/build.cake. It already adds architecture-specific Spectre flags and linker version scripts, but neither Linux target adds -fstack-protector-strong to extra_cflags. The requested change is therefore a small, cross-RID native build hardening update followed by BinSkim and runtime compatibility validation; the measurable-cost question should be assessed alongside the existing hardening benchmark work.

**Recommendations:** **needs-investigation** — The requested build change is well specified and the affected flags are visible in the repository, but native rebuilds, BinSkim verification across Linux RIDs, and performance/compatibility measurements remain to be completed.

---

## Classification

| Field | Value |
|-------|-------|
| Type | type/enhancement |
| Area | area/libSkiaSharp.native |
| Platforms | os/Linux |
| Backends | — |
| Tenets | tenet/reliability |
| Perf | — |
| Partner | — |

## Evidence

### Reproduction

1. Obtain runtimes/linux-x64/native/libSkiaSharp.so from SkiaSharp.NativeAssets.Linux.NoDependencies 4.154.0 or 4.159.0.
2. Run binskim analyze libSkiaSharp.so --level Error Warning.
3. Observe the BA3003 stack-protector finding.

**Environment:** SkiaSharp.NativeAssets.Linux.NoDependencies 4.154.0 and 4.159.0, RID linux-x64, BinSkim 4.4.9; reporter expects the result to apply to other Linux RIDs.

**Related issues:** #6035, #6025

**Repository links:**
- https://github.com/dotnet/SkiaSharp/issues/6035 — Open hardening change enabling full RELRO for Linux libSkiaSharp and libHarfBuzzSharp; the issue identifies it as related context.
- https://github.com/dotnet/SkiaSharp/issues/6025 — Open enhancement measuring the rendering cost of existing Linux and Windows hardening flags.
- https://github.com/dotnet/SkiaSharp/pull/3397 — Closed native hardening change enabling Control Flow Guard for Windows binaries.
- https://github.com/dotnet/SkiaSharp/pull/3404 — Closed native hardening change enabling buffer security checks for Windows native binaries.

### Version Analysis

| Field | Value |
|-------|-------|
| Mentioned versions | 4.154.0, 4.159.0 |
| Worked in | — |
| Broke in | — |
| Current relevance | likely |
| Relevance reason | The current native Linux build definition still lacks -fstack-protector-strong, so the reported analyzer finding is expected to remain until the build flags or toolchain defaults change. |

## Analysis

### Technical Summary

The Linux Cake build centralizes GN arguments for both libSkiaSharp and libHarfBuzzSharp in native/linux/build.cake. It already adds architecture-specific Spectre flags and linker version scripts, but neither Linux target adds -fstack-protector-strong to extra_cflags. The requested change is therefore a small, cross-RID native build hardening update followed by BinSkim and runtime compatibility validation; the measurable-cost question should be assessed alongside the existing hardening benchmark work.

### Rationale

This is an enhancement because the reporter requests stronger security properties for functioning native assets rather than reporting a SkiaSharp runtime failure. The affected implementation is the Linux native build configuration, making area/libSkiaSharp.native and os/Linux the most specific labels. The request applies to both libraries built by the shared Cake file and has a reliability/security quality impact; it is not a rendering-performance issue despite asking for cost measurements.

### Key Signals

- "Add -fstack-protector-strong to the compile flags for the Linux native builds (libSkiaSharp and, if applicable, libHarfBuzzSharp)." — **issue body** (The requested behavior is a native build hardening enhancement covering Linux assets.)
- "Reproduced on runtimes/linux-x64/native/libSkiaSharp.so from 4.154.0 and 4.159.0 with BinSkim 4.4.9; rule BA3003 reports an error." — **issue body** (The report includes a concrete analyzer command, package versions, RID, and affected binary.)
- "Full RELRO (BA3011) is the other finding there and is already addressed by #6035." — **issue body** (The stack-protector request is distinct from the related RELRO hardening work.)

### Code Investigation

| File | Lines | Relevance | Finding |
|------|-------|-----------|---------|
| `native/linux/build.cake` | 55-83 | direct | The libSkiaSharp GN invocation builds all Linux variants and places compiler options, including architecture-specific Spectre flags, in extra_cflags; no -fstack-protector-strong flag is present. |
| `native/linux/build.cake` | 104-122 | direct | The libHarfBuzzSharp GN invocation uses its own extra_cflags list and also lacks -fstack-protector-strong, so the requested companion hardening change belongs in the same shared Linux build file. |
| `native/linux-clang-cross/build.cake` | 23-64 | related | Cross-compilation appends toolchain, sysroot, include, and linker arguments to the Linux build through additional GN arguments, so a flag added to native/linux/build.cake will flow to the glibc and musl cross builds. |
| `documentation/dev/packages.md` | 90-111 | context | The package documentation identifies Linux and Linux.NoDependencies as separate native asset families spanning multiple architectures, confirming that the build change must be validated across the Linux RID matrix. |

### Workarounds

- Release pipelines can temporarily suppress or baseline BinSkim BA3003 for the affected Linux shared objects while the native assets are rebuilt with the hardening flag.

### Next Questions

- Does -fstack-protector-strong work uniformly with the GCC and Clang toolchains used for glibc, musl, and Bionic Linux variants?
- Should the flag be applied to both libSkiaSharp and libHarfBuzzSharp, and does it introduce any measurable rendering, startup, size, or compatibility cost?
- Does rebuilding every Linux RID clear BA3003 without changing exports, dependencies, or the supported glibc baseline?

### Resolution Proposals

**Hypothesis:** The Linux native GN builds do not enable compiler stack-protector instrumentation, so BinSkim correctly reports BA3003 on the produced ELF shared libraries.

1. **Enable stack protector in Linux native builds** — fix, confidence 0.90 (90%), cost/s
   - Add -fstack-protector-strong to the shared extra_cflags for libSkiaSharp and libHarfBuzzSharp in native/linux/build.cake, rebuild the glibc and musl RID matrix, and verify BinSkim BA3003, exports, dependencies, ABI compatibility, and runtime tests.
2. **Measure hardening overhead before shipping** — investigation, confidence 0.82 (82%), cost/m
   - Build matched Linux native pairs with and without the flag and measure representative CPU raster, GPU submission, startup, and binary-size effects, using the existing hardening-cost investigation as the benchmark reference.

**Recommended proposal:** Enable stack protector in Linux native builds

**Why:** The current shared build definition provides a clear insertion point and the reporter supplied a reproducible analyzer finding. Cost measurement and full RID validation should accompany the change, but they do not prevent investigating the straightforward hardening fix.

## Recommendations

### Actionability

| Field | Value |
|-------|-------|
| Suggested action | needs-investigation |
| Confidence | 0.91 (91%) |
| Reason | The requested build change is well specified and the affected flags are visible in the repository, but native rebuilds, BinSkim verification across Linux RIDs, and performance/compatibility measurements remain to be completed. |
| Suggested repro platform | linux |

### Automatable Actions

| Type | Risk | Confidence | Description | Details |
|------|------|------------|-------------|---------|
| update-labels | low | 0.96 (96%) | Apply the enhancement, native Linux, reliability, and triaged labels. | labels=type/enhancement, area/libSkiaSharp.native, os/Linux, tenet/reliability, triage/triaged |
| link-related | low | 0.94 (94%) | Link the issue with the related Linux RELRO hardening work. | linkedIssue=#6035 |
| link-related | low | 0.90 (90%) | Link the issue with the related hardening performance-cost investigation. | linkedIssue=#6025 |

<details>
<summary>Raw JSON</summary>

```json
{
  "meta": {
    "schemaVersion": "1.0",
    "number": 6050,
    "repo": "dotnet/SkiaSharp",
    "analyzedAt": "2026-12-19T02:40:51Z",
    "currentLabels": []
  },
  "summary": "The reporter requests adding -fstack-protector-strong to Linux libSkiaSharp and, if applicable, libHarfBuzzSharp native assets because BinSkim 4.4.9 reports BA3003 on the 4.154.0 and 4.159.0 linux-x64 NoDependencies binaries.",
  "classification": {
    "type": {
      "value": "type/enhancement",
      "confidence": 0.98
    },
    "area": {
      "value": "area/libSkiaSharp.native",
      "confidence": 0.96
    },
    "platforms": [
      "os/Linux"
    ],
    "tenets": [
      "tenet/reliability"
    ]
  },
  "evidence": {
    "reproEvidence": {
      "stepsToReproduce": [
        "Obtain runtimes/linux-x64/native/libSkiaSharp.so from SkiaSharp.NativeAssets.Linux.NoDependencies 4.154.0 or 4.159.0.",
        "Run binskim analyze libSkiaSharp.so --level Error Warning.",
        "Observe the BA3003 stack-protector finding."
      ],
      "environmentDetails": "SkiaSharp.NativeAssets.Linux.NoDependencies 4.154.0 and 4.159.0, RID linux-x64, BinSkim 4.4.9; reporter expects the result to apply to other Linux RIDs.",
      "relatedIssues": [
        6035,
        6025
      ],
      "repoLinks": [
        {
          "url": "https://github.com/dotnet/SkiaSharp/issues/6035",
          "description": "Open hardening change enabling full RELRO for Linux libSkiaSharp and libHarfBuzzSharp; the issue identifies it as related context."
        },
        {
          "url": "https://github.com/dotnet/SkiaSharp/issues/6025",
          "description": "Open enhancement measuring the rendering cost of existing Linux and Windows hardening flags."
        },
        {
          "url": "https://github.com/dotnet/SkiaSharp/pull/3397",
          "description": "Closed native hardening change enabling Control Flow Guard for Windows binaries."
        },
        {
          "url": "https://github.com/dotnet/SkiaSharp/pull/3404",
          "description": "Closed native hardening change enabling buffer security checks for Windows native binaries."
        }
      ]
    },
    "versionAnalysis": {
      "mentionedVersions": [
        "4.154.0",
        "4.159.0"
      ],
      "currentRelevance": "likely",
      "relevanceReason": "The current native Linux build definition still lacks -fstack-protector-strong, so the reported analyzer finding is expected to remain until the build flags or toolchain defaults change."
    }
  },
  "analysis": {
    "summary": "The Linux Cake build centralizes GN arguments for both libSkiaSharp and libHarfBuzzSharp in native/linux/build.cake. It already adds architecture-specific Spectre flags and linker version scripts, but neither Linux target adds -fstack-protector-strong to extra_cflags. The requested change is therefore a small, cross-RID native build hardening update followed by BinSkim and runtime compatibility validation; the measurable-cost question should be assessed alongside the existing hardening benchmark work.",
    "rationale": "This is an enhancement because the reporter requests stronger security properties for functioning native assets rather than reporting a SkiaSharp runtime failure. The affected implementation is the Linux native build configuration, making area/libSkiaSharp.native and os/Linux the most specific labels. The request applies to both libraries built by the shared Cake file and has a reliability/security quality impact; it is not a rendering-performance issue despite asking for cost measurements.",
    "keySignals": [
      {
        "text": "Add -fstack-protector-strong to the compile flags for the Linux native builds (libSkiaSharp and, if applicable, libHarfBuzzSharp).",
        "source": "issue body",
        "interpretation": "The requested behavior is a native build hardening enhancement covering Linux assets."
      },
      {
        "text": "Reproduced on runtimes/linux-x64/native/libSkiaSharp.so from 4.154.0 and 4.159.0 with BinSkim 4.4.9; rule BA3003 reports an error.",
        "source": "issue body",
        "interpretation": "The report includes a concrete analyzer command, package versions, RID, and affected binary."
      },
      {
        "text": "Full RELRO (BA3011) is the other finding there and is already addressed by #6035.",
        "source": "issue body",
        "interpretation": "The stack-protector request is distinct from the related RELRO hardening work."
      }
    ],
    "codeInvestigation": [
      {
        "file": "native/linux/build.cake",
        "lines": "55-83",
        "finding": "The libSkiaSharp GN invocation builds all Linux variants and places compiler options, including architecture-specific Spectre flags, in extra_cflags; no -fstack-protector-strong flag is present.",
        "relevance": "direct"
      },
      {
        "file": "native/linux/build.cake",
        "lines": "104-122",
        "finding": "The libHarfBuzzSharp GN invocation uses its own extra_cflags list and also lacks -fstack-protector-strong, so the requested companion hardening change belongs in the same shared Linux build file.",
        "relevance": "direct"
      },
      {
        "file": "native/linux-clang-cross/build.cake",
        "lines": "23-64",
        "finding": "Cross-compilation appends toolchain, sysroot, include, and linker arguments to the Linux build through additional GN arguments, so a flag added to native/linux/build.cake will flow to the glibc and musl cross builds.",
        "relevance": "related"
      },
      {
        "file": "documentation/dev/packages.md",
        "lines": "90-111",
        "finding": "The package documentation identifies Linux and Linux.NoDependencies as separate native asset families spanning multiple architectures, confirming that the build change must be validated across the Linux RID matrix.",
        "relevance": "context"
      }
    ],
    "workarounds": [
      "Release pipelines can temporarily suppress or baseline BinSkim BA3003 for the affected Linux shared objects while the native assets are rebuilt with the hardening flag."
    ],
    "nextQuestions": [
      "Does -fstack-protector-strong work uniformly with the GCC and Clang toolchains used for glibc, musl, and Bionic Linux variants?",
      "Should the flag be applied to both libSkiaSharp and libHarfBuzzSharp, and does it introduce any measurable rendering, startup, size, or compatibility cost?",
      "Does rebuilding every Linux RID clear BA3003 without changing exports, dependencies, or the supported glibc baseline?"
    ],
    "resolution": {
      "hypothesis": "The Linux native GN builds do not enable compiler stack-protector instrumentation, so BinSkim correctly reports BA3003 on the produced ELF shared libraries.",
      "proposals": [
        {
          "title": "Enable stack protector in Linux native builds",
          "description": "Add -fstack-protector-strong to the shared extra_cflags for libSkiaSharp and libHarfBuzzSharp in native/linux/build.cake, rebuild the glibc and musl RID matrix, and verify BinSkim BA3003, exports, dependencies, ABI compatibility, and runtime tests.",
          "category": "fix",
          "confidence": 0.9,
          "effort": "cost/s"
        },
        {
          "title": "Measure hardening overhead before shipping",
          "description": "Build matched Linux native pairs with and without the flag and measure representative CPU raster, GPU submission, startup, and binary-size effects, using the existing hardening-cost investigation as the benchmark reference.",
          "category": "investigation",
          "confidence": 0.82,
          "effort": "cost/m"
        }
      ],
      "recommendedProposal": "Enable stack protector in Linux native builds",
      "recommendedReason": "The current shared build definition provides a clear insertion point and the reporter supplied a reproducible analyzer finding. Cost measurement and full RID validation should accompany the change, but they do not prevent investigating the straightforward hardening fix."
    }
  },
  "output": {
    "actionability": {
      "suggestedAction": "needs-investigation",
      "confidence": 0.91,
      "reason": "The requested build change is well specified and the affected flags are visible in the repository, but native rebuilds, BinSkim verification across Linux RIDs, and performance/compatibility measurements remain to be completed.",
      "suggestedReproPlatform": "linux"
    },
    "actions": [
      {
        "type": "update-labels",
        "description": "Apply the enhancement, native Linux, reliability, and triaged labels.",
        "risk": "low",
        "confidence": 0.96,
        "labels": [
          "type/enhancement",
          "area/libSkiaSharp.native",
          "os/Linux",
          "tenet/reliability",
          "triage/triaged"
        ]
      },
      {
        "type": "link-related",
        "description": "Link the issue with the related Linux RELRO hardening work.",
        "risk": "low",
        "confidence": 0.94,
        "linkedIssue": 6035
      },
      {
        "type": "link-related",
        "description": "Link the issue with the related hardening performance-cost investigation.",
        "risk": "low",
        "confidence": 0.9,
        "linkedIssue": 6025
      }
    ]
  }
}
```

</details>
