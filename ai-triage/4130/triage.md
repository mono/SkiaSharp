# Issue Triage Report — #4130

| Field | Value |
|-------|-------|
| Repository | mono/SkiaSharp |
| Analyzed | 2026-12-04T04:30:00Z |
| Type | type/bug (0.98 (98%)) |
| Area | area/SkiaSharp.Views.Maui (0.98 (98%)) |
| Suggested action | needs-investigation (0.93 (93%)) |

**Issue Summary:** Reporter describes a complete application freeze when a SkiaSharp control renders in a .NET 10 .NET MAUI app targeting iOS 26; the same app works on iOS 18 and Android, and enabling UIDesignRequiresCompatibility avoids the freeze.

**Analysis:** The affected path is the MAUI iOS raster view. The handler creates a UIKit SKCanvasView, maps invalidation directly to SetNeedsDisplay, and forwards PaintSurface synchronously; the native view's Draw method then allocates a CoreGraphics-backed SKSurface, invokes the managed paint callback, flushes, and draws the result into the UIKit context. No explicit blocking wait is present in the inspected SkiaSharp path, so the most plausible boundary is an iOS 26 UIKit/scene or MAUI lifecycle interaction during display/layout, but this requires a device reproduction and thread backtrace to confirm.

**Recommendations:** **needs-investigation** — The report describes a high-impact iOS 26-only freeze with a useful compatibility workaround, but the root cause is not established and requires a minimal harness plus native thread diagnostics.

---

## Classification

| Field | Value |
|-------|-------|
| Type | type/bug |
| Area | area/SkiaSharp.Views.Maui |
| Platforms | os/iOS |
| Backends | backend/Raster |
| Tenets | tenet/compatibility, tenet/reliability |
| Perf | — |
| Partner | partner/maui |

## Evidence

### Reproduction

1. Create a .NET 10 .NET MAUI application targeting iOS 26.
2. Reference a SkiaSharp MAUI control, including a minimal SKCanvasView.
3. Render the page containing the control, either as the initial page or after navigating to it.
4. Observe that the application freezes/deadlocks when the control should render.
5. Set UIDesignRequiresCompatibility to true and observe that the problem is avoided.

**Environment:** .NET 10 MAUI, iOS 26, SkiaSharp.Extended.UI.Maui 3.0.0, and Mapsui bringing in SkiaSharp 3.119.2. The issue is reported only on iOS 26; iOS 18 and Android work.

**Repository links:**
- https://github.com/mono/SkiaSharp/issues/2410 — Earlier MAUI iOS startup failure report; different native-loading symptom but relevant to the MAUI/iOS integration area.
- https://github.com/mono/SkiaSharp/issues/2421 — Earlier MAUI iOS device failure report; different native-loading symptom but relevant to the MAUI/iOS integration area.
- https://github.com/mono/SkiaSharp/issues/2419 — Earlier MAUI iOS build failure report; different linker symptom but relevant to the MAUI/iOS integration area.
- https://github.com/mono/SkiaSharp/pull/5360 — Repository change adopting the iOS 26 scene lifecycle in MAUI samples; contextual evidence that the iOS 26/MAUI lifecycle boundary is relevant, not a confirmed fix for this issue.

**Code snippets:**

```csharp
currentApp.Windows[0].Page = appShell;
```

### Bug Signals

| Field | Value |
|-------|-------|
| Severity | high |
| Regression claimed | False |
| Error type | platform-specific |
| Error message | Application deadlocks/freezes when a SkiaSharp control renders on iOS 26. |
| Repro quality | partial |
| Target frameworks | net10.0-ios |

### Version Analysis

| Field | Value |
|-------|-------|
| Mentioned versions | SkiaSharp.Extended.UI.Maui 3.0.0, SkiaSharp 3.119.2, .NET 10, iOS 26, iOS 18 |
| Worked in | — |
| Broke in | — |
| Current relevance | likely |
| Relevance reason | The issue is assigned to the 4.160.0-preview.1 milestone and the reported iOS 26 lifecycle/toolchain combination remains current; no fix or confirming reproduction is recorded in the issue. |

### Regression

| Field | Value |
|-------|-------|
| Is regression | True |
| Confidence | 0.82 (82%) |
| Reason | The reporter identifies an OS-specific behavioral change: the same control works on iOS 18 and Android but freezes on iOS 26. The evidence supports an iOS/runtime regression, although no precise first-bad SkiaSharp or MAUI version is supplied. |
| Worked in version | iOS 18 |
| Broke in version | iOS 26 |

## Analysis

### Technical Summary

The affected path is the MAUI iOS raster view. The handler creates a UIKit SKCanvasView, maps invalidation directly to SetNeedsDisplay, and forwards PaintSurface synchronously; the native view's Draw method then allocates a CoreGraphics-backed SKSurface, invokes the managed paint callback, flushes, and draws the result into the UIKit context. No explicit blocking wait is present in the inspected SkiaSharp path, so the most plausible boundary is an iOS 26 UIKit/scene or MAUI lifecycle interaction during display/layout, but this requires a device reproduction and thread backtrace to confirm.

### Rationale

This is a reproducible high-impact platform-specific bug rather than a usage question: the app becomes unusable only when the SkiaSharp view renders, and a compatibility setting changes the outcome. The component and rendering backend are identifiable, but the report lacks a minimal repository, native thread stacks, and exact MAUI workload/Xcode versions, so it is not ready to fix without targeted reproduction.

### Key Signals

- "Setting UIDesignRequiresCompatibility to TRUE prevents this problem." — **issue body** (Strongly points to an iOS UIKit compatibility or lifecycle interaction rather than a general Skia drawing failure.)
- "This is exclusive to iOS 26. Works on iOS 18 and Android just fine." — **issue body** (Establishes a platform/OS-specific regression signal and supports high reliability impact.)
- "Even a simple SKCanvasView deadlocks when it should render." — **issue body** (Makes Mapsui-specific drawing logic unlikely to be the sole trigger.)
- "The MAUI iOS sample heads adopted MauiUISceneDelegate for the iOS 26 scene lifecycle." — **repository PR #5360** (Provides contextual evidence that scene lifecycle changes are an important investigation axis, without proving causation.)

### Code Investigation

| File | Lines | Relevance | Finding |
|------|-------|-----------|---------|
| `source/SkiaSharp.Views.Maui/SkiaSharp.Views.Maui.Core/Handlers/SKCanvasView/SKCanvasViewHandler.Apple.cs` | 13-76 | direct | The Apple MAUI handler creates a UIKit SKCanvasView, subscribes PaintSurface, and maps InvalidateSurface to PlatformView.SetNeedsDisplay without any explicit wait or compatibility guard. |
| `source/SkiaSharp.Views/SkiaSharp.Views/Platform/iOS/SKCanvasView.cs` | 104-153 | direct | UIKit Draw synchronously creates an SKCGSurfaceFactory surface, invokes OnPaintSurface, flushes through DrawSurface, and uses the current UIGraphics context; this is the primary native rendering path implicated by a freeze at first render. |
| `source/SkiaSharp.Views/SkiaSharp.Views/Platform/Apple/SKCGSurfaceFactory.cs` | 23-83 | related | The Apple raster surface factory allocates managed CoreGraphics data, creates an SKSurface, flushes the canvas, and draws a CGImage into the UIKit context; it contains no explicit synchronization or iOS-version branching. |
| `source/SkiaSharp.Views.Maui/SkiaSharp.Views.Maui.Controls/AppHostBuilderExtensions.cs` | 17-31 | context | UseSkiaSharp registers SKCanvasViewHandler and SKGLViewHandler, confirming that the reported MAUI control enters the Apple handler path through standard handler registration. |
| `samples/Basic/Maui/SkiaSharpSample/Platforms/iOS/SceneDelegate.cs` | 1-9 | related | The repository's current MAUI iOS sample adopts MauiUISceneDelegate, showing the expected scene-lifecycle integration for the iOS 26 toolchain; this does not change the shipping control implementation. |

### Workarounds

- Set UIDesignRequiresCompatibility to true as the reporter did; this avoids the freeze but retains legacy UIKit behavior and should be treated as a temporary compatibility workaround.
- Use a MAUI iOS scene-lifecycle configuration aligned with the current .NET 10/iOS 26 workload, including MauiUISceneDelegate, while testing whether the freeze is tied to application window or scene initialization.

### Next Questions

- What exact .NET MAUI workload, Xcode, and iOS 26 build are used?
- Does the freeze occur with a fresh minimal app containing only SKCanvasView and a no-op PaintSurface handler?
- Is the UI thread blocked in UIKit Draw, CoreGraphics, Skia surface creation, or application scene/window setup?
- Does the issue reproduce with the current SkiaSharp.Views.Maui package independently of Mapsui and SkiaSharp.Extended.UI.Maui?
- Does replacing SKCanvasView with SKGLView or a native non-Skia UIView change the outcome?

### Resolution Proposals

**Hypothesis:** An iOS 26 UIKit/scene lifecycle or display-thread behavior change interacts with the synchronous CoreGraphics raster drawing path used by the MAUI SKCanvasView; the compatibility flag changes that UIKit behavior and therefore masks the problem.

1. **Reproduce with a minimal iOS 26 MAUI harness and capture thread stacks** — investigation, confidence 0.94 (94%), cost/s, validated=untested
   - Create a minimal .NET 10 MAUI iOS application with only SKCanvasView and a no-op PaintSurface handler, then capture the main-thread and native backtraces at the freeze. Compare scene/window initialization and Draw timing with UIDesignRequiresCompatibility enabled and disabled.
2. **Audit Apple raster rendering for iOS 26 display-thread constraints** — fix, confidence 0.68 (68%), cost/m, validated=untested
   - After the minimal harness identifies the blocked call, adjust the Apple MAUI rendering path or lifecycle integration so surface creation, invalidation, and drawing obey the iOS 26 UIKit contract without relying on the legacy compatibility switch.

**Recommended proposal:** Reproduce with a minimal iOS 26 MAUI harness and capture thread stacks

**Why:** The current source path has no obvious blocking primitive, and the compatibility switch implicates the OS/framework boundary. A native backtrace is needed before changing rendering or lifecycle code.

## Recommendations

### Actionability

| Field | Value |
|-------|-------|
| Suggested action | needs-investigation |
| Confidence | 0.93 (93%) |
| Reason | The report describes a high-impact iOS 26-only freeze with a useful compatibility workaround, but the root cause is not established and requires a minimal harness plus native thread diagnostics. |
| Suggested repro platform | macos |

### Missing Info

- Minimal standalone reproduction project
- Exact .NET MAUI workload and Xcode versions
- iOS 26 device/model and build number
- Main-thread/native backtraces captured while frozen

### Automatable Actions

| Type | Risk | Confidence | Description | Details |
|------|------|------------|-------------|---------|
| update-labels | low | 0.98 (98%) | Apply the classified type, MAUI area, iOS, raster, compatibility, reliability, partner, and triaged labels. | labels=type/bug, area/SkiaSharp.Views.Maui, os/iOS, backend/Raster, tenet/compatibility, tenet/reliability, partner/maui, triage/triaged |
| add-comment | medium | 0.91 (91%) | Ask for a minimal iOS 26 MAUI reproduction and native thread backtraces while documenting the current compatibility workaround. | — |

**Comment draft for `add-comment`:**

```markdown
Thanks for the detailed OS comparison and workaround. The affected path is the MAUI iOS raster SKCanvasView, but the current source has no obvious blocking wait, so a native backtrace is needed to distinguish UIKit scene/display lifecycle from surface creation. Please provide a minimal .NET 10 MAUI app with only SKCanvasView, the exact MAUI workload/Xcode/iOS 26 build, and main/native thread stacks while frozen. Setting UIDesignRequiresCompatibility to true is a useful temporary workaround.
```

<details>
<summary>Raw JSON</summary>

```json
{
  "meta": {
    "schemaVersion": "1.0",
    "number": 4130,
    "repo": "mono/SkiaSharp",
    "analyzedAt": "2026-12-04T04:30:00Z",
    "currentLabels": []
  },
  "summary": "Reporter describes a complete application freeze when a SkiaSharp control renders in a .NET 10 .NET MAUI app targeting iOS 26; the same app works on iOS 18 and Android, and enabling UIDesignRequiresCompatibility avoids the freeze.",
  "classification": {
    "type": {
      "value": "type/bug",
      "confidence": 0.98
    },
    "area": {
      "value": "area/SkiaSharp.Views.Maui",
      "confidence": 0.98
    },
    "platforms": [
      "os/iOS"
    ],
    "backends": [
      "backend/Raster"
    ],
    "tenets": [
      "tenet/compatibility",
      "tenet/reliability"
    ],
    "partner": "partner/maui"
  },
  "evidence": {
    "bugSignals": {
      "severity": "high",
      "regressionClaimed": false,
      "errorType": "platform-specific",
      "errorMessage": "Application deadlocks/freezes when a SkiaSharp control renders on iOS 26.",
      "reproQuality": "partial",
      "targetFrameworks": [
        "net10.0-ios"
      ]
    },
    "reproEvidence": {
      "stepsToReproduce": [
        "Create a .NET 10 .NET MAUI application targeting iOS 26.",
        "Reference a SkiaSharp MAUI control, including a minimal SKCanvasView.",
        "Render the page containing the control, either as the initial page or after navigating to it.",
        "Observe that the application freezes/deadlocks when the control should render.",
        "Set UIDesignRequiresCompatibility to true and observe that the problem is avoided."
      ],
      "codeSnippets": [
        "currentApp.Windows[0].Page = appShell;"
      ],
      "environmentDetails": ".NET 10 MAUI, iOS 26, SkiaSharp.Extended.UI.Maui 3.0.0, and Mapsui bringing in SkiaSharp 3.119.2. The issue is reported only on iOS 26; iOS 18 and Android work.",
      "repoLinks": [
        {
          "url": "https://github.com/mono/SkiaSharp/issues/2410",
          "description": "Earlier MAUI iOS startup failure report; different native-loading symptom but relevant to the MAUI/iOS integration area."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/2421",
          "description": "Earlier MAUI iOS device failure report; different native-loading symptom but relevant to the MAUI/iOS integration area."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/2419",
          "description": "Earlier MAUI iOS build failure report; different linker symptom but relevant to the MAUI/iOS integration area."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/pull/5360",
          "description": "Repository change adopting the iOS 26 scene lifecycle in MAUI samples; contextual evidence that the iOS 26/MAUI lifecycle boundary is relevant, not a confirmed fix for this issue."
        }
      ]
    },
    "versionAnalysis": {
      "mentionedVersions": [
        "SkiaSharp.Extended.UI.Maui 3.0.0",
        "SkiaSharp 3.119.2",
        ".NET 10",
        "iOS 26",
        "iOS 18"
      ],
      "currentRelevance": "likely",
      "relevanceReason": "The issue is assigned to the 4.160.0-preview.1 milestone and the reported iOS 26 lifecycle/toolchain combination remains current; no fix or confirming reproduction is recorded in the issue."
    },
    "regression": {
      "isRegression": true,
      "confidence": 0.82,
      "reason": "The reporter identifies an OS-specific behavioral change: the same control works on iOS 18 and Android but freezes on iOS 26. The evidence supports an iOS/runtime regression, although no precise first-bad SkiaSharp or MAUI version is supplied.",
      "workedInVersion": "iOS 18",
      "brokeInVersion": "iOS 26"
    }
  },
  "analysis": {
    "summary": "The affected path is the MAUI iOS raster view. The handler creates a UIKit SKCanvasView, maps invalidation directly to SetNeedsDisplay, and forwards PaintSurface synchronously; the native view's Draw method then allocates a CoreGraphics-backed SKSurface, invokes the managed paint callback, flushes, and draws the result into the UIKit context. No explicit blocking wait is present in the inspected SkiaSharp path, so the most plausible boundary is an iOS 26 UIKit/scene or MAUI lifecycle interaction during display/layout, but this requires a device reproduction and thread backtrace to confirm.",
    "rationale": "This is a reproducible high-impact platform-specific bug rather than a usage question: the app becomes unusable only when the SkiaSharp view renders, and a compatibility setting changes the outcome. The component and rendering backend are identifiable, but the report lacks a minimal repository, native thread stacks, and exact MAUI workload/Xcode versions, so it is not ready to fix without targeted reproduction.",
    "keySignals": [
      {
        "text": "Setting UIDesignRequiresCompatibility to TRUE prevents this problem.",
        "source": "issue body",
        "interpretation": "Strongly points to an iOS UIKit compatibility or lifecycle interaction rather than a general Skia drawing failure."
      },
      {
        "text": "This is exclusive to iOS 26. Works on iOS 18 and Android just fine.",
        "source": "issue body",
        "interpretation": "Establishes a platform/OS-specific regression signal and supports high reliability impact."
      },
      {
        "text": "Even a simple SKCanvasView deadlocks when it should render.",
        "source": "issue body",
        "interpretation": "Makes Mapsui-specific drawing logic unlikely to be the sole trigger."
      },
      {
        "text": "The MAUI iOS sample heads adopted MauiUISceneDelegate for the iOS 26 scene lifecycle.",
        "source": "repository PR #5360",
        "interpretation": "Provides contextual evidence that scene lifecycle changes are an important investigation axis, without proving causation."
      }
    ],
    "codeInvestigation": [
      {
        "file": "source/SkiaSharp.Views.Maui/SkiaSharp.Views.Maui.Core/Handlers/SKCanvasView/SKCanvasViewHandler.Apple.cs",
        "lines": "13-76",
        "finding": "The Apple MAUI handler creates a UIKit SKCanvasView, subscribes PaintSurface, and maps InvalidateSurface to PlatformView.SetNeedsDisplay without any explicit wait or compatibility guard.",
        "relevance": "direct"
      },
      {
        "file": "source/SkiaSharp.Views/SkiaSharp.Views/Platform/iOS/SKCanvasView.cs",
        "lines": "104-153",
        "finding": "UIKit Draw synchronously creates an SKCGSurfaceFactory surface, invokes OnPaintSurface, flushes through DrawSurface, and uses the current UIGraphics context; this is the primary native rendering path implicated by a freeze at first render.",
        "relevance": "direct"
      },
      {
        "file": "source/SkiaSharp.Views/SkiaSharp.Views/Platform/Apple/SKCGSurfaceFactory.cs",
        "lines": "23-83",
        "finding": "The Apple raster surface factory allocates managed CoreGraphics data, creates an SKSurface, flushes the canvas, and draws a CGImage into the UIKit context; it contains no explicit synchronization or iOS-version branching.",
        "relevance": "related"
      },
      {
        "file": "source/SkiaSharp.Views.Maui/SkiaSharp.Views.Maui.Controls/AppHostBuilderExtensions.cs",
        "lines": "17-31",
        "finding": "UseSkiaSharp registers SKCanvasViewHandler and SKGLViewHandler, confirming that the reported MAUI control enters the Apple handler path through standard handler registration.",
        "relevance": "context"
      },
      {
        "file": "samples/Basic/Maui/SkiaSharpSample/Platforms/iOS/SceneDelegate.cs",
        "lines": "1-9",
        "finding": "The repository's current MAUI iOS sample adopts MauiUISceneDelegate, showing the expected scene-lifecycle integration for the iOS 26 toolchain; this does not change the shipping control implementation.",
        "relevance": "related"
      }
    ],
    "workarounds": [
      "Set UIDesignRequiresCompatibility to true as the reporter did; this avoids the freeze but retains legacy UIKit behavior and should be treated as a temporary compatibility workaround.",
      "Use a MAUI iOS scene-lifecycle configuration aligned with the current .NET 10/iOS 26 workload, including MauiUISceneDelegate, while testing whether the freeze is tied to application window or scene initialization."
    ],
    "nextQuestions": [
      "What exact .NET MAUI workload, Xcode, and iOS 26 build are used?",
      "Does the freeze occur with a fresh minimal app containing only SKCanvasView and a no-op PaintSurface handler?",
      "Is the UI thread blocked in UIKit Draw, CoreGraphics, Skia surface creation, or application scene/window setup?",
      "Does the issue reproduce with the current SkiaSharp.Views.Maui package independently of Mapsui and SkiaSharp.Extended.UI.Maui?",
      "Does replacing SKCanvasView with SKGLView or a native non-Skia UIView change the outcome?"
    ],
    "resolution": {
      "hypothesis": "An iOS 26 UIKit/scene lifecycle or display-thread behavior change interacts with the synchronous CoreGraphics raster drawing path used by the MAUI SKCanvasView; the compatibility flag changes that UIKit behavior and therefore masks the problem.",
      "proposals": [
        {
          "title": "Reproduce with a minimal iOS 26 MAUI harness and capture thread stacks",
          "description": "Create a minimal .NET 10 MAUI iOS application with only SKCanvasView and a no-op PaintSurface handler, then capture the main-thread and native backtraces at the freeze. Compare scene/window initialization and Draw timing with UIDesignRequiresCompatibility enabled and disabled.",
          "category": "investigation",
          "validated": "untested",
          "confidence": 0.94,
          "effort": "cost/s"
        },
        {
          "title": "Audit Apple raster rendering for iOS 26 display-thread constraints",
          "description": "After the minimal harness identifies the blocked call, adjust the Apple MAUI rendering path or lifecycle integration so surface creation, invalidation, and drawing obey the iOS 26 UIKit contract without relying on the legacy compatibility switch.",
          "category": "fix",
          "validated": "untested",
          "confidence": 0.68,
          "effort": "cost/m"
        }
      ],
      "recommendedProposal": "Reproduce with a minimal iOS 26 MAUI harness and capture thread stacks",
      "recommendedReason": "The current source path has no obvious blocking primitive, and the compatibility switch implicates the OS/framework boundary. A native backtrace is needed before changing rendering or lifecycle code."
    }
  },
  "output": {
    "actionability": {
      "suggestedAction": "needs-investigation",
      "confidence": 0.93,
      "reason": "The report describes a high-impact iOS 26-only freeze with a useful compatibility workaround, but the root cause is not established and requires a minimal harness plus native thread diagnostics.",
      "suggestedReproPlatform": "macos"
    },
    "missingInfo": [
      "Minimal standalone reproduction project",
      "Exact .NET MAUI workload and Xcode versions",
      "iOS 26 device/model and build number",
      "Main-thread/native backtraces captured while frozen"
    ],
    "actions": [
      {
        "type": "update-labels",
        "description": "Apply the classified type, MAUI area, iOS, raster, compatibility, reliability, partner, and triaged labels.",
        "risk": "low",
        "confidence": 0.98,
        "labels": [
          "type/bug",
          "area/SkiaSharp.Views.Maui",
          "os/iOS",
          "backend/Raster",
          "tenet/compatibility",
          "tenet/reliability",
          "partner/maui",
          "triage/triaged"
        ]
      },
      {
        "type": "add-comment",
        "description": "Ask for a minimal iOS 26 MAUI reproduction and native thread backtraces while documenting the current compatibility workaround.",
        "risk": "medium",
        "confidence": 0.91,
        "comment": "Thanks for the detailed OS comparison and workaround. The affected path is the MAUI iOS raster SKCanvasView, but the current source has no obvious blocking wait, so a native backtrace is needed to distinguish UIKit scene/display lifecycle from surface creation. Please provide a minimal .NET 10 MAUI app with only SKCanvasView, the exact MAUI workload/Xcode/iOS 26 build, and main/native thread stacks while frozen. Setting UIDesignRequiresCompatibility to true is a useful temporary workaround."
      }
    ]
  }
}
```

</details>
