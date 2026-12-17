# Issue Triage Report — #5854

| Field | Value |
|-------|-------|
| Repository | mono/SkiaSharp |
| Analyzed | 2026-12-01T04:25:09Z |
| Type | type/bug (0.99 (99%)) |
| Area | area/libSkiaSharp.native (0.98 (98%)) |
| Suggested action | close-as-fixed (0.99 (99%)) |

**Issue Summary:** On Windows x64, malformed JPEG headers can terminate the process inside native SKCodec.Create in SkiaSharp 4.156.0 through 4.159 previews and release candidates, while the same inputs return null on Linux and SkiaSharp 3.119.1.

**Analysis:** This was a Windows x64 native-toolchain regression: LLVM 22 emitted an invalid CFG long-jump target for setjmp/longjmp error recovery used by libjpeg and libpng, causing malformed image decoding to terminate the process instead of returning a codec failure.

**Recommendations:** **close-as-fixed** — The root cause is understood and merged fixes cover the affected current release lines; the issue is no longer actionable as an unfixed bug.

---

## Classification

| Field | Value |
|-------|-------|
| Type | type/bug |
| Area | area/libSkiaSharp.native |
| Platforms | os/Windows-Classic |
| Backends | — |
| Tenets | tenet/compatibility, tenet/reliability |
| Perf | — |
| Partner | — |
| Current labels | type/bug |

## Evidence

### Reproduction

1. Run the supplied ImageHelper code on Windows x64 with SkiaSharp 4.156.0 through 4.159 preview or release-candidate packages.
2. Pass a JPEG with a damaged header, such as SOF sample precision 0, to SKCodec.Create.
3. Observe process termination before managed code can handle a null codec result; the same corpus returned null on Linux.

**Environment:** Windows 11 x64; Visual Studio; SkiaSharp 4.157.0 current in the report. Linux x64 and a RestfulApis container were unaffected across 314 inputs per version.

**Related issues:** #5645

**Repository links:**
- https://github.com/mono/SkiaSharp/pull/5827 — Merged root fix: avoid the malformed LLVM x64 Windows long-jump table while retaining indirect-call CFG.
- https://github.com/mono/SkiaSharp/pull/5893 — Merged 4.158.x backport.
- https://github.com/mono/SkiaSharp/pull/5901 — Merged 4.157.x backport fixing this issue.
- https://github.com/mono/SkiaSharp/pull/5902 — Merged 4.156.x backport.
- https://github.com/llvm/llvm-project/issues/244137 — Upstream LLVM issue tracking the incorrect Windows x64 long-jump target emission.

### Bug Signals

| Field | Value |
|-------|-------|
| Severity | high |
| Regression claimed | True |
| Error type | crash |
| Error message | Windows process termination with 0xC0000005 or 0xC0000409 during native SKCodec.Create on a malformed JPEG. |
| Repro quality | complete |
| Target frameworks | net10.0 |

### Version Analysis

| Field | Value |
|-------|-------|
| Mentioned versions | 3.119.1, 4.156.0, 4.156.2, 4.157.0, 4.158, 4.159 |
| Worked in | 3.119.1 |
| Broke in | 4.156.0 |
| Current relevance | unlikely |
| Relevance reason | The root fix is present in main and merged backports cover 4.156.x through 4.158.x; the maintainer reports availability in 4.159.0-rc.2 and upcoming patched releases. |

### Regression

| Field | Value |
|-------|-------|
| Is regression | True |
| Confidence | 0.98 (98%) |
| Reason | The reporter states 3.119.1 returned null, while 4.156.0 and later 4.x builds terminated the Windows process on the same malformed inputs. |
| Worked in version | 3.119.1 |
| Broke in version | 4.156.0 |

### Fix Status

| Field | Value |
|-------|-------|
| Likely fixed | True |
| Confidence | 0.99 (99%) |
| Reason | The native Windows build now selects /guard:cf,nolongjmp for x64 clang builds, the regression tests explicitly cover malformed JPEG/PNG headers, and the maintainer reports merged fixes on main and all affected release lines. |
| Related PRs | #5827, #5893, #5901, #5902 |
| Related commits | — |
| Fixed in version | 4.159.0-rc.2; backports merged for 4.156.x, 4.157.x, and 4.158.x |

## Analysis

### Technical Summary

This was a Windows x64 native-toolchain regression: LLVM 22 emitted an invalid CFG long-jump target for setjmp/longjmp error recovery used by libjpeg and libpng, causing malformed image decoding to terminate the process instead of returning a codec failure.

### Rationale

The issue is a reproducible high-severity crash and compatibility regression on Windows x64, rooted in the native libSkiaSharp toolchain. Current source and linked merged backports directly address the failure, so it should be closed as fixed rather than sent to reproduction or implementation work.

### Key Signals

- "3.119.1 returns null on the same inputs." — **issue body** (Confirms a regression from the expected managed failure behavior.)
- "Starting in 4.156.0-rc.1 ... Windows x64 ... can be emitted one byte past the actual return address." — **issue comment** (Identifies the native compiler/linker root cause rather than a catchable managed exception.)
- "The workaround ... and regression tests have been merged across all affected release lines." — **issue comment** (Provides sufficient evidence for fixed disposition.)

### Code Investigation

| File | Lines | Relevance | Finding |
|------|-------|-----------|---------|
| `binding/SkiaSharp/SKCodec.cs` | 477-570 | direct | SKCodec.Create documents and implements the expected null-on-error behavior, but the native sk_codec_new_from_stream call occurs before the managed wrapper can receive its result; this matches the report's inability to catch the termination. |
| `native/windows/build.cake` | 64-97 | direct | The Windows native build identifies the LLVM 22 x64 setjmp/longjmp misalignment and conditionally passes /guard:cf,nolongjmp for x64 clang builds while retaining /guard:cf elsewhere. |
| `tests/Tests/SkiaSharp/SKCodecTest.cs` | 18-35 | related | Regression coverage supplies malformed JPEG and PNG headers that exercise libjpeg/libpng setjmp/longjmp recovery and asserts SKCodec.Create returns null with the expected SKCodecResult. |

### Workarounds

- Upgrade to 4.159.0-rc.2 or newer, or to the patched 4.156.x, 4.157.x, or 4.158.x release listed by the maintainer.
- Until upgrading, pin to the unaffected 3.119.1 line or avoid processing the malformed inputs on Windows x64; managed try/catch cannot intercept this native process termination.

### Resolution Proposals

**Hypothesis:** The VS 2026 LLVM 22 x64 clang toolchain emitted CFG long-jump entries one byte beyond setjmp return addresses, so libjpeg/libpng error recovery in malformed-image parsing caused Windows to terminate the process.

1. **Upgrade to a release containing the native linker workaround** — workaround, confidence 0.99 (99%), cost/xs, validated=yes
   - Use 4.159.0-rc.2 or newer, or the patched 4.156.x, 4.157.x, or 4.158.x release. The native Windows build omits the affected long-jump table only for x64 clang builds and includes regression coverage.

**Recommended proposal:** Upgrade to a release containing the native linker workaround

**Why:** The maintainer reports the fix merged on main and all affected release lines, and the checked-in build and regression-test changes directly match the reported failure.

## Recommendations

### Actionability

| Field | Value |
|-------|-------|
| Suggested action | close-as-fixed |
| Confidence | 0.99 (99%) |
| Reason | The root cause is understood and merged fixes cover the affected current release lines; the issue is no longer actionable as an unfixed bug. |
| Suggested repro platform | windows |

### Automatable Actions

| Type | Risk | Confidence | Description | Details |
|------|------|------------|-------------|---------|
| update-labels | low | 0.99 (99%) | Apply the native Windows bug classification and mark the issue triaged. | labels=type/bug, area/libSkiaSharp.native, os/Windows-Classic, tenet/compatibility, tenet/reliability, triage/triaged |
| link-related | low | 0.98 (98%) | Link the broader original report that identified the same Windows x64 long-jump failure. | linkedIssue=#5645 |
| close-issue | medium | 0.99 (99%) | Close the issue as completed because the native fix and release backports are merged. | stateReason=completed |

<details>
<summary>Raw JSON</summary>

```json
{
  "meta": {
    "schemaVersion": "1.0",
    "number": 5854,
    "repo": "mono/SkiaSharp",
    "analyzedAt": "2026-12-01T04:25:09Z",
    "currentLabels": [
      "type/bug"
    ]
  },
  "summary": "On Windows x64, malformed JPEG headers can terminate the process inside native SKCodec.Create in SkiaSharp 4.156.0 through 4.159 previews and release candidates, while the same inputs return null on Linux and SkiaSharp 3.119.1.",
  "classification": {
    "type": {
      "value": "type/bug",
      "confidence": 0.99
    },
    "area": {
      "value": "area/libSkiaSharp.native",
      "confidence": 0.98
    },
    "platforms": [
      "os/Windows-Classic"
    ],
    "tenets": [
      "tenet/compatibility",
      "tenet/reliability"
    ]
  },
  "evidence": {
    "bugSignals": {
      "severity": "high",
      "regressionClaimed": true,
      "errorType": "crash",
      "errorMessage": "Windows process termination with 0xC0000005 or 0xC0000409 during native SKCodec.Create on a malformed JPEG.",
      "reproQuality": "complete",
      "targetFrameworks": [
        "net10.0"
      ]
    },
    "reproEvidence": {
      "stepsToReproduce": [
        "Run the supplied ImageHelper code on Windows x64 with SkiaSharp 4.156.0 through 4.159 preview or release-candidate packages.",
        "Pass a JPEG with a damaged header, such as SOF sample precision 0, to SKCodec.Create.",
        "Observe process termination before managed code can handle a null codec result; the same corpus returned null on Linux."
      ],
      "environmentDetails": "Windows 11 x64; Visual Studio; SkiaSharp 4.157.0 current in the report. Linux x64 and a RestfulApis container were unaffected across 314 inputs per version.",
      "relatedIssues": [
        5645
      ],
      "repoLinks": [
        {
          "url": "https://github.com/mono/SkiaSharp/pull/5827",
          "description": "Merged root fix: avoid the malformed LLVM x64 Windows long-jump table while retaining indirect-call CFG."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/pull/5893",
          "description": "Merged 4.158.x backport."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/pull/5901",
          "description": "Merged 4.157.x backport fixing this issue."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/pull/5902",
          "description": "Merged 4.156.x backport."
        },
        {
          "url": "https://github.com/llvm/llvm-project/issues/244137",
          "description": "Upstream LLVM issue tracking the incorrect Windows x64 long-jump target emission."
        }
      ]
    },
    "versionAnalysis": {
      "mentionedVersions": [
        "3.119.1",
        "4.156.0",
        "4.156.2",
        "4.157.0",
        "4.158",
        "4.159"
      ],
      "workedIn": "3.119.1",
      "brokeIn": "4.156.0",
      "currentRelevance": "unlikely",
      "relevanceReason": "The root fix is present in main and merged backports cover 4.156.x through 4.158.x; the maintainer reports availability in 4.159.0-rc.2 and upcoming patched releases."
    },
    "regression": {
      "isRegression": true,
      "confidence": 0.98,
      "reason": "The reporter states 3.119.1 returned null, while 4.156.0 and later 4.x builds terminated the Windows process on the same malformed inputs.",
      "workedInVersion": "3.119.1",
      "brokeInVersion": "4.156.0"
    },
    "fixStatus": {
      "likelyFixed": true,
      "confidence": 0.99,
      "reason": "The native Windows build now selects /guard:cf,nolongjmp for x64 clang builds, the regression tests explicitly cover malformed JPEG/PNG headers, and the maintainer reports merged fixes on main and all affected release lines.",
      "relatedPRs": [
        5827,
        5893,
        5901,
        5902
      ],
      "fixedInVersion": "4.159.0-rc.2; backports merged for 4.156.x, 4.157.x, and 4.158.x"
    }
  },
  "analysis": {
    "summary": "This was a Windows x64 native-toolchain regression: LLVM 22 emitted an invalid CFG long-jump target for setjmp/longjmp error recovery used by libjpeg and libpng, causing malformed image decoding to terminate the process instead of returning a codec failure.",
    "codeInvestigation": [
      {
        "file": "binding/SkiaSharp/SKCodec.cs",
        "lines": "477-570",
        "finding": "SKCodec.Create documents and implements the expected null-on-error behavior, but the native sk_codec_new_from_stream call occurs before the managed wrapper can receive its result; this matches the report's inability to catch the termination.",
        "relevance": "direct"
      },
      {
        "file": "native/windows/build.cake",
        "lines": "64-97",
        "finding": "The Windows native build identifies the LLVM 22 x64 setjmp/longjmp misalignment and conditionally passes /guard:cf,nolongjmp for x64 clang builds while retaining /guard:cf elsewhere.",
        "relevance": "direct"
      },
      {
        "file": "tests/Tests/SkiaSharp/SKCodecTest.cs",
        "lines": "18-35",
        "finding": "Regression coverage supplies malformed JPEG and PNG headers that exercise libjpeg/libpng setjmp/longjmp recovery and asserts SKCodec.Create returns null with the expected SKCodecResult.",
        "relevance": "related"
      }
    ],
    "keySignals": [
      {
        "text": "3.119.1 returns null on the same inputs.",
        "source": "issue body",
        "interpretation": "Confirms a regression from the expected managed failure behavior."
      },
      {
        "text": "Starting in 4.156.0-rc.1 ... Windows x64 ... can be emitted one byte past the actual return address.",
        "source": "issue comment",
        "interpretation": "Identifies the native compiler/linker root cause rather than a catchable managed exception."
      },
      {
        "text": "The workaround ... and regression tests have been merged across all affected release lines.",
        "source": "issue comment",
        "interpretation": "Provides sufficient evidence for fixed disposition."
      }
    ],
    "rationale": "The issue is a reproducible high-severity crash and compatibility regression on Windows x64, rooted in the native libSkiaSharp toolchain. Current source and linked merged backports directly address the failure, so it should be closed as fixed rather than sent to reproduction or implementation work.",
    "workarounds": [
      "Upgrade to 4.159.0-rc.2 or newer, or to the patched 4.156.x, 4.157.x, or 4.158.x release listed by the maintainer.",
      "Until upgrading, pin to the unaffected 3.119.1 line or avoid processing the malformed inputs on Windows x64; managed try/catch cannot intercept this native process termination."
    ],
    "resolution": {
      "hypothesis": "The VS 2026 LLVM 22 x64 clang toolchain emitted CFG long-jump entries one byte beyond setjmp return addresses, so libjpeg/libpng error recovery in malformed-image parsing caused Windows to terminate the process.",
      "proposals": [
        {
          "title": "Upgrade to a release containing the native linker workaround",
          "description": "Use 4.159.0-rc.2 or newer, or the patched 4.156.x, 4.157.x, or 4.158.x release. The native Windows build omits the affected long-jump table only for x64 clang builds and includes regression coverage.",
          "category": "workaround",
          "validated": "yes",
          "confidence": 0.99,
          "effort": "cost/xs"
        }
      ],
      "recommendedProposal": "Upgrade to a release containing the native linker workaround",
      "recommendedReason": "The maintainer reports the fix merged on main and all affected release lines, and the checked-in build and regression-test changes directly match the reported failure."
    }
  },
  "output": {
    "actionability": {
      "suggestedAction": "close-as-fixed",
      "confidence": 0.99,
      "reason": "The root cause is understood and merged fixes cover the affected current release lines; the issue is no longer actionable as an unfixed bug.",
      "suggestedReproPlatform": "windows"
    },
    "actions": [
      {
        "type": "update-labels",
        "description": "Apply the native Windows bug classification and mark the issue triaged.",
        "risk": "low",
        "confidence": 0.99,
        "labels": [
          "type/bug",
          "area/libSkiaSharp.native",
          "os/Windows-Classic",
          "tenet/compatibility",
          "tenet/reliability",
          "triage/triaged"
        ]
      },
      {
        "type": "link-related",
        "description": "Link the broader original report that identified the same Windows x64 long-jump failure.",
        "risk": "low",
        "confidence": 0.98,
        "linkedIssue": 5645
      },
      {
        "type": "close-issue",
        "description": "Close the issue as completed because the native fix and release backports are merged.",
        "risk": "medium",
        "confidence": 0.99,
        "stateReason": "completed"
      }
    ]
  }
}
```

</details>
