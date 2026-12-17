# Issue Triage Report — #4532

| Field | Value |
|-------|-------|
| Repository | mono/SkiaSharp |
| Analyzed | 2026-11-07T04:18:48Z |
| Type | type/bug (0.96 (96%)) |
| Area | area/SkiaSharp.Views (0.96 (96%)) |
| Suggested action | needs-reproduction (0.91 (91%)) |

**Issue Summary:** SKElement displays a whole-surface red/blue channel swap on Windows 11 ARM64 Qualcomm Adreno hardware, while WPF process-wide software rendering restores correct colors.

**Analysis:** SKElement is a CPU-rendered WPF control that creates an SKSurface directly over a Pbgra32 WriteableBitmap back buffer, then presents it with DrawingContext.DrawImage. The reported software-rendering workaround and whole-surface channel swap therefore point more strongly to the WPF/DXGI composition or driver interpretation of that bitmap than to individual Skia draw calls, but an affected ARM64 Adreno device is required to distinguish a driver defect from a color-format interoperability issue.

**Recommendations:** **needs-reproduction** — The report contains a constrained environment and a verified process-wide mitigation, but no runnable sample or affected machine for confirming the color-format/composition boundary.

---

## Classification

| Field | Value |
|-------|-------|
| Type | type/bug |
| Area | area/SkiaSharp.Views |
| Platforms | os/Windows-Classic |
| Backends | backend/Raster |
| Tenets | tenet/compatibility, tenet/reliability |
| Perf | — |
| Partner | — |
| Current labels | type/bug |

## Evidence

### Reproduction

1. Run a WPF application using SKElement on Windows 11 ARM64 hardware with a Qualcomm Adreno adapter.
2. Render bitmap content and Skia overlays through SKElement with normal WPF hardware rendering.
3. Observe a whole-surface red/blue channel swap; setting WPF process rendering to SoftwareOnly restores correct colors.

**Environment:** Windows 11 ARM64 on Surface Pro 13 Snapdragon X2 Elite/Qualcomm Adreno; .NET 8 WPF; SkiaSharp.Views.WPF 3.119.1 reported in the description, with 4.150.1 also selected in the issue template; Mapsui.Wpf 5.0.2; also observed under win-x64 Prism emulation.

**Related issues:** #1236

**Repository links:**
- https://github.com/mono/SkiaSharp/issues/1236 — Related open WPF SKElement rendering issue involving the same WriteableBitmap presentation path, but a distinct pixel-scaling symptom.

**Screenshots:**
- https://github.com/user-attachments/assets/d26c13f0-d4cd-4f8a-bc0d-c857d8d09b31 — Reporter-provided screenshot of the incorrect SKElement colors.

### Bug Signals

| Field | Value |
|-------|-------|
| Severity | medium |
| Regression claimed | False |
| Error type | wrong-output |
| Error message | Incorrect colours across the SKElement surface, appearing as an R/B channel swap when WPF hardware composition is enabled. |
| Repro quality | partial |
| Target frameworks | net8.0-windows |

### Version Analysis

| Field | Value |
|-------|-------|
| Mentioned versions | 3.119.1, 4.150.1 |
| Worked in | — |
| Broke in | — |
| Current relevance | unknown |
| Relevance reason | The issue reports conflicting package-version fields and no maintainer reproduction or fix; the current SKElement implementation still uses the same WriteableBitmap presentation path. |

## Analysis

### Technical Summary

SKElement is a CPU-rendered WPF control that creates an SKSurface directly over a Pbgra32 WriteableBitmap back buffer, then presents it with DrawingContext.DrawImage. The reported software-rendering workaround and whole-surface channel swap therefore point more strongly to the WPF/DXGI composition or driver interpretation of that bitmap than to individual Skia draw calls, but an affected ARM64 Adreno device is required to distinguish a driver defect from a color-format interoperability issue.

### Rationale

This is a platform-specific wrong-output bug in the WPF views layer: the reporter identifies a constrained Windows ARM64/Adreno environment and a reliable process-wide mitigation, but supplies no runnable sample or pixel diagnostics. SKElement itself is software-rendered and hands a Pbgra32 WriteableBitmap to WPF, so classify it as a raster presentation compatibility/reliability issue and request a Windows reproduction before assigning a code fix.

### Key Signals

- "Setting WPF process software rendering fixes it." — **issue body** (The failure likely occurs in WPF hardware composition or its driver path after SKElement populates the bitmap.)
- "Other apps (e.g. QGIS) are correct." — **issue body** (The evidence is specific to this WPF/WriteableBitmap presentation path rather than demonstrating a general display failure.)
- "Also reproduced with win-x64 build under Prism emulation." — **issue body** (The adapter/driver remains a stronger common factor than application process architecture.)

### Code Investigation

| File | Lines | Relevance | Finding |
|------|-------|-----------|---------|
| `source/SkiaSharp.Views/SkiaSharp.Views.WPF/SKElement.cs` | 64-104 | direct | OnRender creates an SKImageInfo using PlatformColorType, constructs a WriteableBitmap explicitly as PixelFormats.Pbgra32, renders Skia into its BackBuffer, and presents it through DrawingContext.DrawImage. |
| `binding/SkiaSharp/SKImageInfo.cs` | 38-58 | direct | PlatformColorType is obtained from the native default 8888 color type and is documented as typically Bgra8888 on Windows. |
| `source/SkiaSharp.Views/SkiaSharp.Views.WPF/WPFExtensions.cs` | 93-113 | related | The WPF image conversion path likewise creates PixelFormats.Pbgra32 WriteableBitmaps and copies Skia pixels into their back buffers, confirming Pbgra32 is the intended WPF interop format. |

**Error fingerprint:** `WPF-SKElement-WriteableBitmap-Pbgra32-Adreno-Windows-ARM64-RB-swap`

### Workarounds

- Use WPF process-wide software rendering (RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly) and restart the process; this restores correct colors according to the reporter, at the cost of hardware composition.
- Keep the workaround scoped to affected Qualcomm Adreno Windows ARM64 deployments until a minimal reproduction establishes whether a per-control WPF or driver mitigation exists.

### Next Questions

- Can an affected device provide a minimal WPF project using only SKElement and a fixed set of red/blue test pixels?
- What are the exact DXGI adapter name, driver version, Windows build, and WPF rendering tier?
- What values are reported for SKImageInfo.PlatformColorType and for pixel values before and after the WriteableBitmap presentation path?
- Does the same device reproduce on the latest consistent SkiaSharp and SkiaSharp.Views.WPF package versions?

### Resolution Proposals

**Hypothesis:** WPF hardware composition on the affected Qualcomm Adreno Windows ARM64 driver misinterprets or corrupts the Pbgra32 WriteableBitmap presentation used by SKElement; the CPU Skia buffer may be correct.

1. **Capture a minimal affected-device reproduction** — investigation, confidence 0.92 (92%), cost/s, validated=untested
   - Create a small SKElement WPF reproduction that records adapter and driver metadata, PlatformColorType, and deterministic pixel values before presentation. Use it to compare hardware and SoftwareOnly WPF rendering and establish the failing boundary.
2. **Use WPF software composition on affected deployments** — workaround, confidence 0.88 (88%), cost/xs, validated=untested
   - Retain the reporter-confirmed process-wide SoftwareOnly WPF rendering workaround where correct colors are more important than hardware composition performance, pending an affected-device investigation.

**Recommended proposal:** Capture a minimal affected-device reproduction

**Why:** A reproducible, instrumented WPF path is required before changing a long-standing Pbgra32 interop implementation or attributing the issue to a specific driver.

## Recommendations

### Actionability

| Field | Value |
|-------|-------|
| Suggested action | needs-reproduction |
| Confidence | 0.91 (91%) |
| Reason | The report contains a constrained environment and a verified process-wide mitigation, but no runnable sample or affected machine for confirming the color-format/composition boundary. |
| Suggested repro platform | windows |

### Missing Info

- Minimal WPF SKElement reproduction runnable on the affected Qualcomm Adreno Windows ARM64 hardware.
- DXGI adapter name, driver version, Windows build, and WPF rendering tier.
- Consistent installed SkiaSharp and SkiaSharp.Views.WPF package versions.

### Automatable Actions

| Type | Risk | Confidence | Description | Details |
|------|------|------------|-------------|---------|
| update-labels | low | 0.98 (98%) | Apply WPF views, Windows desktop, raster, compatibility, and reliability labels. | labels=type/bug, area/SkiaSharp.Views, os/Windows-Classic, backend/Raster, tenet/compatibility, tenet/reliability |

<details>
<summary>Raw JSON</summary>

```json
{
  "meta": {
    "schemaVersion": "1.0",
    "number": 4532,
    "repo": "mono/SkiaSharp",
    "analyzedAt": "2026-11-07T04:18:48Z",
    "currentLabels": [
      "type/bug"
    ]
  },
  "summary": "SKElement displays a whole-surface red/blue channel swap on Windows 11 ARM64 Qualcomm Adreno hardware, while WPF process-wide software rendering restores correct colors.",
  "classification": {
    "type": {
      "value": "type/bug",
      "confidence": 0.96
    },
    "area": {
      "value": "area/SkiaSharp.Views",
      "confidence": 0.96
    },
    "platforms": [
      "os/Windows-Classic"
    ],
    "backends": [
      "backend/Raster"
    ],
    "tenets": [
      "tenet/compatibility",
      "tenet/reliability"
    ]
  },
  "evidence": {
    "bugSignals": {
      "severity": "medium",
      "regressionClaimed": false,
      "errorType": "wrong-output",
      "errorMessage": "Incorrect colours across the SKElement surface, appearing as an R/B channel swap when WPF hardware composition is enabled.",
      "reproQuality": "partial",
      "targetFrameworks": [
        "net8.0-windows"
      ]
    },
    "reproEvidence": {
      "stepsToReproduce": [
        "Run a WPF application using SKElement on Windows 11 ARM64 hardware with a Qualcomm Adreno adapter.",
        "Render bitmap content and Skia overlays through SKElement with normal WPF hardware rendering.",
        "Observe a whole-surface red/blue channel swap; setting WPF process rendering to SoftwareOnly restores correct colors."
      ],
      "screenshots": [
        {
          "url": "https://github.com/user-attachments/assets/d26c13f0-d4cd-4f8a-bc0d-c857d8d09b31",
          "description": "Reporter-provided screenshot of the incorrect SKElement colors."
        }
      ],
      "environmentDetails": "Windows 11 ARM64 on Surface Pro 13 Snapdragon X2 Elite/Qualcomm Adreno; .NET 8 WPF; SkiaSharp.Views.WPF 3.119.1 reported in the description, with 4.150.1 also selected in the issue template; Mapsui.Wpf 5.0.2; also observed under win-x64 Prism emulation.",
      "relatedIssues": [
        1236
      ],
      "repoLinks": [
        {
          "url": "https://github.com/mono/SkiaSharp/issues/1236",
          "description": "Related open WPF SKElement rendering issue involving the same WriteableBitmap presentation path, but a distinct pixel-scaling symptom."
        }
      ]
    },
    "versionAnalysis": {
      "mentionedVersions": [
        "3.119.1",
        "4.150.1"
      ],
      "currentRelevance": "unknown",
      "relevanceReason": "The issue reports conflicting package-version fields and no maintainer reproduction or fix; the current SKElement implementation still uses the same WriteableBitmap presentation path."
    }
  },
  "analysis": {
    "summary": "SKElement is a CPU-rendered WPF control that creates an SKSurface directly over a Pbgra32 WriteableBitmap back buffer, then presents it with DrawingContext.DrawImage. The reported software-rendering workaround and whole-surface channel swap therefore point more strongly to the WPF/DXGI composition or driver interpretation of that bitmap than to individual Skia draw calls, but an affected ARM64 Adreno device is required to distinguish a driver defect from a color-format interoperability issue.",
    "rationale": "This is a platform-specific wrong-output bug in the WPF views layer: the reporter identifies a constrained Windows ARM64/Adreno environment and a reliable process-wide mitigation, but supplies no runnable sample or pixel diagnostics. SKElement itself is software-rendered and hands a Pbgra32 WriteableBitmap to WPF, so classify it as a raster presentation compatibility/reliability issue and request a Windows reproduction before assigning a code fix.",
    "keySignals": [
      {
        "text": "Setting WPF process software rendering fixes it.",
        "source": "issue body",
        "interpretation": "The failure likely occurs in WPF hardware composition or its driver path after SKElement populates the bitmap."
      },
      {
        "text": "Other apps (e.g. QGIS) are correct.",
        "source": "issue body",
        "interpretation": "The evidence is specific to this WPF/WriteableBitmap presentation path rather than demonstrating a general display failure."
      },
      {
        "text": "Also reproduced with win-x64 build under Prism emulation.",
        "source": "issue body",
        "interpretation": "The adapter/driver remains a stronger common factor than application process architecture."
      }
    ],
    "codeInvestigation": [
      {
        "file": "source/SkiaSharp.Views/SkiaSharp.Views.WPF/SKElement.cs",
        "lines": "64-104",
        "finding": "OnRender creates an SKImageInfo using PlatformColorType, constructs a WriteableBitmap explicitly as PixelFormats.Pbgra32, renders Skia into its BackBuffer, and presents it through DrawingContext.DrawImage.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/SKImageInfo.cs",
        "lines": "38-58",
        "finding": "PlatformColorType is obtained from the native default 8888 color type and is documented as typically Bgra8888 on Windows.",
        "relevance": "direct"
      },
      {
        "file": "source/SkiaSharp.Views/SkiaSharp.Views.WPF/WPFExtensions.cs",
        "lines": "93-113",
        "finding": "The WPF image conversion path likewise creates PixelFormats.Pbgra32 WriteableBitmaps and copies Skia pixels into their back buffers, confirming Pbgra32 is the intended WPF interop format.",
        "relevance": "related"
      }
    ],
    "errorFingerprint": "WPF-SKElement-WriteableBitmap-Pbgra32-Adreno-Windows-ARM64-RB-swap",
    "workarounds": [
      "Use WPF process-wide software rendering (RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly) and restart the process; this restores correct colors according to the reporter, at the cost of hardware composition.",
      "Keep the workaround scoped to affected Qualcomm Adreno Windows ARM64 deployments until a minimal reproduction establishes whether a per-control WPF or driver mitigation exists."
    ],
    "nextQuestions": [
      "Can an affected device provide a minimal WPF project using only SKElement and a fixed set of red/blue test pixels?",
      "What are the exact DXGI adapter name, driver version, Windows build, and WPF rendering tier?",
      "What values are reported for SKImageInfo.PlatformColorType and for pixel values before and after the WriteableBitmap presentation path?",
      "Does the same device reproduce on the latest consistent SkiaSharp and SkiaSharp.Views.WPF package versions?"
    ],
    "resolution": {
      "hypothesis": "WPF hardware composition on the affected Qualcomm Adreno Windows ARM64 driver misinterprets or corrupts the Pbgra32 WriteableBitmap presentation used by SKElement; the CPU Skia buffer may be correct.",
      "proposals": [
        {
          "title": "Capture a minimal affected-device reproduction",
          "description": "Create a small SKElement WPF reproduction that records adapter and driver metadata, PlatformColorType, and deterministic pixel values before presentation. Use it to compare hardware and SoftwareOnly WPF rendering and establish the failing boundary.",
          "category": "investigation",
          "validated": "untested",
          "confidence": 0.92,
          "effort": "cost/s"
        },
        {
          "title": "Use WPF software composition on affected deployments",
          "description": "Retain the reporter-confirmed process-wide SoftwareOnly WPF rendering workaround where correct colors are more important than hardware composition performance, pending an affected-device investigation.",
          "category": "workaround",
          "validated": "untested",
          "confidence": 0.88,
          "effort": "cost/xs"
        }
      ],
      "recommendedProposal": "Capture a minimal affected-device reproduction",
      "recommendedReason": "A reproducible, instrumented WPF path is required before changing a long-standing Pbgra32 interop implementation or attributing the issue to a specific driver."
    }
  },
  "output": {
    "actionability": {
      "suggestedAction": "needs-reproduction",
      "confidence": 0.91,
      "reason": "The report contains a constrained environment and a verified process-wide mitigation, but no runnable sample or affected machine for confirming the color-format/composition boundary.",
      "suggestedReproPlatform": "windows"
    },
    "missingInfo": [
      "Minimal WPF SKElement reproduction runnable on the affected Qualcomm Adreno Windows ARM64 hardware.",
      "DXGI adapter name, driver version, Windows build, and WPF rendering tier.",
      "Consistent installed SkiaSharp and SkiaSharp.Views.WPF package versions."
    ],
    "actions": [
      {
        "type": "update-labels",
        "description": "Apply WPF views, Windows desktop, raster, compatibility, and reliability labels.",
        "risk": "low",
        "confidence": 0.98,
        "labels": [
          "type/bug",
          "area/SkiaSharp.Views",
          "os/Windows-Classic",
          "backend/Raster",
          "tenet/compatibility",
          "tenet/reliability"
        ]
      }
    ]
  }
}
```

</details>
