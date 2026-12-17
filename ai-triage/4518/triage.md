# Issue Triage Report — #4518

| Field | Value |
|-------|-------|
| Repository | mono/SkiaSharp |
| Analyzed | 2026-11-05T04:18:46Z |
| Type | type/bug (0.97 (97%)) |
| Area | area/SkiaSharp.Views (0.96 (96%)) |
| Suggested action | needs-investigation (0.84 (84%)) |

**Issue Summary:** On Windows 11 laptops with some Intel integrated GPUs, SKGLElement crashes when SkiaSharp 4.150.1 uses its OpenTK.GLWpfControl 4.2.3 dependency; the reporter cannot override it with the upstream 4.3.4 fix because that release is strong-named.

**Analysis:** SKGLElement derives from GLWpfControl and starts that control before creating a Skia GL context and surface, so its hardware-specific WPF OpenGL setup depends directly on GLWpfControl behavior. The WPF project pins the non-.NET-Framework dependency to OpenTK.GLWpfControl 4.2.3, matching the reporter's diagnosis that the needed upstream fix in 4.3.4 is unavailable transitively. A related open issue documents the same Intel-GPU path and reports that newer package/target-framework combinations resolved it for one user, but this report lacks a stack trace and affected GPU/driver matrix, so the exact failure and compatibility impact need confirmation before a dependency update.

**Recommendations:** **needs-investigation** — Source confirms the reported GLWpfControl dependency pin and direct SKGLElement use, but a minimal reproduction, driver matrix, and crash details are needed to verify the upstream-fix hypothesis and compatibility of an update.

---

## Classification

| Field | Value |
|-------|-------|
| Type | type/bug |
| Area | area/SkiaSharp.Views |
| Platforms | os/Windows-Classic |
| Backends | backend/OpenGL |
| Tenets | tenet/compatibility, tenet/reliability |
| Perf | — |
| Partner | — |
| Current labels | type/bug |

## Evidence

### Reproduction

1. Use SKGLElement in a WPF application on a Windows 11 laptop with an affected Intel integrated GPU.
2. Run with SkiaSharp 4.150.1 and the transitive OpenTK.GLWpfControl 4.2.3 dependency.
3. Observe a crash on affected hardware; no stack trace or minimal project was supplied.

**Environment:** Windows 11; WPF; SkiaSharp 4.150.1; laptops with different Intel integrated GPUs, with only some affected.

**Related issues:** #2837, #3379, #2872, #2642

**Repository links:**
- https://github.com/opentk/GLWpfControl/pull/151 — Upstream GLWpfControl fix that the reporter says is available in 4.3.4.
- https://github.com/mono/SkiaSharp/issues/2837 — Open related Intel integrated-graphics SKGLElement report; its comments identify GLWpfControl and driver-version workarounds.
- https://github.com/mono/SkiaSharp/issues/3379 — Related strong-naming compatibility issue for the GLWpfControl dependency.
- https://github.com/mono/SkiaSharp/pull/3380 — Open, unmerged dependency-version update proposed for the related strong-naming issue.
- https://github.com/mono/SkiaSharp/issues/2872 — Related SKGLElement OpenTK/GLWpfControl access-violation report.
- https://github.com/mono/SkiaSharp/issues/2642 — Related Windows WGL crash report.

### Bug Signals

| Field | Value |
|-------|-------|
| Severity | high |
| Regression claimed | False |
| Error type | crash |
| Error message | — |
| Repro quality | partial |
| Target frameworks | — |

### Version Analysis

| Field | Value |
|-------|-------|
| Mentioned versions | 4.150.1 |
| Worked in | — |
| Broke in | — |
| Current relevance | likely |
| Relevance reason | The current WPF project still explicitly references OpenTK.GLWpfControl 4.2.3, the version identified by the report as lacking the upstream fix. |

## Analysis

### Technical Summary

SKGLElement derives from GLWpfControl and starts that control before creating a Skia GL context and surface, so its hardware-specific WPF OpenGL setup depends directly on GLWpfControl behavior. The WPF project pins the non-.NET-Framework dependency to OpenTK.GLWpfControl 4.2.3, matching the reporter's diagnosis that the needed upstream fix in 4.3.4 is unavailable transitively. A related open issue documents the same Intel-GPU path and reports that newer package/target-framework combinations resolved it for one user, but this report lacks a stack trace and affected GPU/driver matrix, so the exact failure and compatibility impact need confirmation before a dependency update.

### Rationale

This is a hardware-specific crash in the WPF SKGLElement OpenGL path, not a core raster or packaging-only issue. Source confirms both the direct GLWpfControl inheritance and the 4.2.3 package pin. The upstream-fix claim and related Intel-GPU issue make a dependency compatibility investigation credible, but the absence of a minimal reproduction, crash details, and driver versions prevents a root-cause or fixed-status conclusion.

### Key Signals

- "SkiaSharp uses version 4.2.3 but the needed GLWpfControl fix should be in 4.3.4." — **issue body** (The report identifies a concrete transitive dependency constraint and an upstream candidate fix.)
- "Some laptops with Intel iGPUs crash while others are okay." — **issue body** (The failure is hardware or driver sensitive, requiring an affected-GPU and driver matrix.)
- "The current WPF project references OpenTK.GLWpfControl 4.2.3 for non-.NET-Framework targets." — **source/SkiaSharp.Views/SkiaSharp.Views.WPF/SkiaSharp.Views.WPF.csproj** (Current source retains the reported dependency version.)
- "A related Intel-GPU issue reports success after upgrading to SkiaSharp.Views.WPF 4.148.0 with a Windows-version-qualified net10 target." — **mono/SkiaSharp#2837 comment 2026-07-03** (Target framework and resolved GLWpfControl version can affect the outcome, but this is not proof for all affected hardware.)

### Code Investigation

| File | Lines | Relevance | Finding |
|------|-------|-----------|---------|
| `source/SkiaSharp.Views/SkiaSharp.Views.WPF/SkiaSharp.Views.WPF.csproj` | 13-20 | direct | The .NET Framework target uses GLWpfControl 3.3.0, while all other WPF targets explicitly reference OpenTK.GLWpfControl 4.2.3; no 4.3.4 reference is present. |
| `source/SkiaSharp.Views/SkiaSharp.Views.WPF/SKGLElement.cs` | 28-63 | direct | SKGLElement inherits GLWpfControl, configures GLWpfControlSettings, and calls Start(settings), placing GLWpfControl's initialization directly on the reported control path. |
| `source/SkiaSharp.Views/SkiaSharp.Views.WPF/SKGLElement.cs` | 120-161 | related | OnPaint creates a GL interface and GRContext, calls OpenTK GL APIs, and creates a GPU-backed SKSurface; the class has no alternative software-rendering path. |

**Error fingerprint:** `SKGLElement-Intel-iGPU-Windows-GLWpfControl-crash`

### Workarounds

- For a non-GPU fallback, use the WPF SKElement rendering path rather than SKGLElement while the affected GLWpfControl/driver combination is investigated.
- As reported in mono/SkiaSharp#2837, updating or rolling back an Intel graphics driver has worked for some affected devices; validate the specific driver and GPU against the application before adopting it.
- Compare the application target framework and resolved OpenTK.GLWpfControl asset with the successful net10.0-windows10.0.19041.0 configuration reported in mono/SkiaSharp#2837; this is a diagnostic comparison, not confirmation that it resolves every crash.

### Next Questions

- What exception, native crash code, and stack trace occur on an affected device?
- Which Intel GPU models and exact driver versions fail or succeed?
- What target framework and resolved OpenTK.GLWpfControl assembly version does the affected application load?
- Does the upstream 4.3.4 package resolve the crash in a minimal WPF project, and can it coexist with SkiaSharp's OpenTK dependency constraints?

### Resolution Proposals

**Hypothesis:** An Intel-driver-sensitive GLWpfControl initialization or interop defect affects SKGLElement because the WPF package pins GLWpfControl 4.2.3; the reported upstream 4.3.4 change may mitigate it, but the report does not yet isolate the failure.

1. **Reproduce with GLWpfControl 4.3.4** — investigation, confidence 0.82 (82%), cost/m, validated=untested
   - Create a minimal WPF SKGLElement reproduction on an affected Intel GPU, capture the crash details, and compare the pinned 4.2.3 dependency with the upstream 4.3.4 fix before proposing a package update.
2. **Use CPU-backed WPF rendering as a temporary fallback** — workaround, confidence 0.74 (74%), cost/s, validated=untested
   - Use SKElement instead of SKGLElement for affected machines when hardware acceleration is not required, avoiding the GLWpfControl path while diagnosis continues.

**Recommended proposal:** Reproduce with GLWpfControl 4.3.4

**Why:** It directly tests the reporter's dependency hypothesis and produces the GPU, driver, runtime, and crash evidence needed to assess a safe dependency update.

## Recommendations

### Actionability

| Field | Value |
|-------|-------|
| Suggested action | needs-investigation |
| Confidence | 0.84 (84%) |
| Reason | Source confirms the reported GLWpfControl dependency pin and direct SKGLElement use, but a minimal reproduction, driver matrix, and crash details are needed to verify the upstream-fix hypothesis and compatibility of an update. |
| Suggested repro platform | windows |

### Automatable Actions

| Type | Risk | Confidence | Description | Details |
|------|------|------------|-------------|---------|
| update-labels | low | 0.97 (97%) | Apply the WPF OpenGL crash classification labels. | labels=type/bug, area/SkiaSharp.Views, os/Windows-Classic, backend/OpenGL, tenet/compatibility, tenet/reliability |
| link-related | low | 0.93 (93%) | Link the related Intel integrated-graphics SKGLElement investigation. | linkedIssue=#2837 |
| link-related | low | 0.86 (86%) | Link the related GLWpfControl strong-naming compatibility issue. | linkedIssue=#3379 |

<details>
<summary>Raw JSON</summary>

```json
{
  "meta": {
    "schemaVersion": "1.0",
    "number": 4518,
    "repo": "mono/SkiaSharp",
    "analyzedAt": "2026-11-05T04:18:46Z",
    "currentLabels": [
      "type/bug"
    ]
  },
  "summary": "On Windows 11 laptops with some Intel integrated GPUs, SKGLElement crashes when SkiaSharp 4.150.1 uses its OpenTK.GLWpfControl 4.2.3 dependency; the reporter cannot override it with the upstream 4.3.4 fix because that release is strong-named.",
  "classification": {
    "type": {
      "value": "type/bug",
      "confidence": 0.97
    },
    "area": {
      "value": "area/SkiaSharp.Views",
      "confidence": 0.96
    },
    "platforms": [
      "os/Windows-Classic"
    ],
    "backends": [
      "backend/OpenGL"
    ],
    "tenets": [
      "tenet/compatibility",
      "tenet/reliability"
    ]
  },
  "evidence": {
    "bugSignals": {
      "severity": "high",
      "regressionClaimed": false,
      "errorType": "crash",
      "reproQuality": "partial"
    },
    "reproEvidence": {
      "stepsToReproduce": [
        "Use SKGLElement in a WPF application on a Windows 11 laptop with an affected Intel integrated GPU.",
        "Run with SkiaSharp 4.150.1 and the transitive OpenTK.GLWpfControl 4.2.3 dependency.",
        "Observe a crash on affected hardware; no stack trace or minimal project was supplied."
      ],
      "environmentDetails": "Windows 11; WPF; SkiaSharp 4.150.1; laptops with different Intel integrated GPUs, with only some affected.",
      "relatedIssues": [
        2837,
        3379,
        2872,
        2642
      ],
      "repoLinks": [
        {
          "url": "https://github.com/opentk/GLWpfControl/pull/151",
          "description": "Upstream GLWpfControl fix that the reporter says is available in 4.3.4."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/2837",
          "description": "Open related Intel integrated-graphics SKGLElement report; its comments identify GLWpfControl and driver-version workarounds."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/3379",
          "description": "Related strong-naming compatibility issue for the GLWpfControl dependency."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/pull/3380",
          "description": "Open, unmerged dependency-version update proposed for the related strong-naming issue."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/2872",
          "description": "Related SKGLElement OpenTK/GLWpfControl access-violation report."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/2642",
          "description": "Related Windows WGL crash report."
        }
      ]
    },
    "versionAnalysis": {
      "mentionedVersions": [
        "4.150.1"
      ],
      "currentRelevance": "likely",
      "relevanceReason": "The current WPF project still explicitly references OpenTK.GLWpfControl 4.2.3, the version identified by the report as lacking the upstream fix."
    }
  },
  "analysis": {
    "summary": "SKGLElement derives from GLWpfControl and starts that control before creating a Skia GL context and surface, so its hardware-specific WPF OpenGL setup depends directly on GLWpfControl behavior. The WPF project pins the non-.NET-Framework dependency to OpenTK.GLWpfControl 4.2.3, matching the reporter's diagnosis that the needed upstream fix in 4.3.4 is unavailable transitively. A related open issue documents the same Intel-GPU path and reports that newer package/target-framework combinations resolved it for one user, but this report lacks a stack trace and affected GPU/driver matrix, so the exact failure and compatibility impact need confirmation before a dependency update.",
    "rationale": "This is a hardware-specific crash in the WPF SKGLElement OpenGL path, not a core raster or packaging-only issue. Source confirms both the direct GLWpfControl inheritance and the 4.2.3 package pin. The upstream-fix claim and related Intel-GPU issue make a dependency compatibility investigation credible, but the absence of a minimal reproduction, crash details, and driver versions prevents a root-cause or fixed-status conclusion.",
    "keySignals": [
      {
        "text": "SkiaSharp uses version 4.2.3 but the needed GLWpfControl fix should be in 4.3.4.",
        "source": "issue body",
        "interpretation": "The report identifies a concrete transitive dependency constraint and an upstream candidate fix."
      },
      {
        "text": "Some laptops with Intel iGPUs crash while others are okay.",
        "source": "issue body",
        "interpretation": "The failure is hardware or driver sensitive, requiring an affected-GPU and driver matrix."
      },
      {
        "text": "The current WPF project references OpenTK.GLWpfControl 4.2.3 for non-.NET-Framework targets.",
        "source": "source/SkiaSharp.Views/SkiaSharp.Views.WPF/SkiaSharp.Views.WPF.csproj",
        "interpretation": "Current source retains the reported dependency version."
      },
      {
        "text": "A related Intel-GPU issue reports success after upgrading to SkiaSharp.Views.WPF 4.148.0 with a Windows-version-qualified net10 target.",
        "source": "mono/SkiaSharp#2837 comment 2026-07-03",
        "interpretation": "Target framework and resolved GLWpfControl version can affect the outcome, but this is not proof for all affected hardware."
      }
    ],
    "codeInvestigation": [
      {
        "file": "source/SkiaSharp.Views/SkiaSharp.Views.WPF/SkiaSharp.Views.WPF.csproj",
        "lines": "13-20",
        "finding": "The .NET Framework target uses GLWpfControl 3.3.0, while all other WPF targets explicitly reference OpenTK.GLWpfControl 4.2.3; no 4.3.4 reference is present.",
        "relevance": "direct"
      },
      {
        "file": "source/SkiaSharp.Views/SkiaSharp.Views.WPF/SKGLElement.cs",
        "lines": "28-63",
        "finding": "SKGLElement inherits GLWpfControl, configures GLWpfControlSettings, and calls Start(settings), placing GLWpfControl's initialization directly on the reported control path.",
        "relevance": "direct"
      },
      {
        "file": "source/SkiaSharp.Views/SkiaSharp.Views.WPF/SKGLElement.cs",
        "lines": "120-161",
        "finding": "OnPaint creates a GL interface and GRContext, calls OpenTK GL APIs, and creates a GPU-backed SKSurface; the class has no alternative software-rendering path.",
        "relevance": "related"
      }
    ],
    "errorFingerprint": "SKGLElement-Intel-iGPU-Windows-GLWpfControl-crash",
    "workarounds": [
      "For a non-GPU fallback, use the WPF SKElement rendering path rather than SKGLElement while the affected GLWpfControl/driver combination is investigated.",
      "As reported in mono/SkiaSharp#2837, updating or rolling back an Intel graphics driver has worked for some affected devices; validate the specific driver and GPU against the application before adopting it.",
      "Compare the application target framework and resolved OpenTK.GLWpfControl asset with the successful net10.0-windows10.0.19041.0 configuration reported in mono/SkiaSharp#2837; this is a diagnostic comparison, not confirmation that it resolves every crash."
    ],
    "nextQuestions": [
      "What exception, native crash code, and stack trace occur on an affected device?",
      "Which Intel GPU models and exact driver versions fail or succeed?",
      "What target framework and resolved OpenTK.GLWpfControl assembly version does the affected application load?",
      "Does the upstream 4.3.4 package resolve the crash in a minimal WPF project, and can it coexist with SkiaSharp's OpenTK dependency constraints?"
    ],
    "resolution": {
      "hypothesis": "An Intel-driver-sensitive GLWpfControl initialization or interop defect affects SKGLElement because the WPF package pins GLWpfControl 4.2.3; the reported upstream 4.3.4 change may mitigate it, but the report does not yet isolate the failure.",
      "proposals": [
        {
          "title": "Reproduce with GLWpfControl 4.3.4",
          "description": "Create a minimal WPF SKGLElement reproduction on an affected Intel GPU, capture the crash details, and compare the pinned 4.2.3 dependency with the upstream 4.3.4 fix before proposing a package update.",
          "category": "investigation",
          "validated": "untested",
          "confidence": 0.82,
          "effort": "cost/m"
        },
        {
          "title": "Use CPU-backed WPF rendering as a temporary fallback",
          "description": "Use SKElement instead of SKGLElement for affected machines when hardware acceleration is not required, avoiding the GLWpfControl path while diagnosis continues.",
          "category": "workaround",
          "validated": "untested",
          "confidence": 0.74,
          "effort": "cost/s"
        }
      ],
      "recommendedProposal": "Reproduce with GLWpfControl 4.3.4",
      "recommendedReason": "It directly tests the reporter's dependency hypothesis and produces the GPU, driver, runtime, and crash evidence needed to assess a safe dependency update."
    }
  },
  "output": {
    "actionability": {
      "suggestedAction": "needs-investigation",
      "confidence": 0.84,
      "reason": "Source confirms the reported GLWpfControl dependency pin and direct SKGLElement use, but a minimal reproduction, driver matrix, and crash details are needed to verify the upstream-fix hypothesis and compatibility of an update.",
      "suggestedReproPlatform": "windows"
    },
    "actions": [
      {
        "type": "update-labels",
        "description": "Apply the WPF OpenGL crash classification labels.",
        "risk": "low",
        "confidence": 0.97,
        "labels": [
          "type/bug",
          "area/SkiaSharp.Views",
          "os/Windows-Classic",
          "backend/OpenGL",
          "tenet/compatibility",
          "tenet/reliability"
        ]
      },
      {
        "type": "link-related",
        "description": "Link the related Intel integrated-graphics SKGLElement investigation.",
        "risk": "low",
        "confidence": 0.93,
        "linkedIssue": 2837
      },
      {
        "type": "link-related",
        "description": "Link the related GLWpfControl strong-naming compatibility issue.",
        "risk": "low",
        "confidence": 0.86,
        "linkedIssue": 3379
      }
    ]
  }
}
```

</details>
