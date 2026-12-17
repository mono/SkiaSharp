# Issue Triage Report — #5645

| Field | Value |
|-------|-------|
| Repository | mono/SkiaSharp |
| Analyzed | 2026-11-17T04:30:00Z |
| Type | type/bug (0.99 (99%)) |
| Area | area/SkiaSharp (0.98 (98%)) |
| Suggested action | needs-investigation (0.97 (97%)) |

**Issue Summary:** Reporter provides a minimal net10.0 console reproduction where drawing a lazily decoded SKImage from SKImage.FromEncodedData onto an SKDocument PDF canvas hard-crashes with an access violation on Windows 11 x64 in SkiaSharp 4.156.0-rc.1.26553.11, while rasterization and earlier versions work.

**Analysis:** This is a native hard crash in the PDF rendering path when a lazy encoded SKImage is consumed by the PDF canvas. The managed SKCanvas.DrawImage wrapper performs the expected null check and forwards the SKImage handle to sk_canvas_draw_image; SKImage.FromEncodedData intentionally creates the encoded/lazy image, while ToRasterImage(true) forces pixel materialization and avoids the failure. The evidence points to a regression in the native Skia/PDF interaction or its 4.156.0 integration rather than a managed argument-validation problem.

**Recommendations:** **needs-investigation** — A complete, independently confirmed regression causes a native process crash; the exact native root cause and fix remain to be identified.

---

## Classification

| Field | Value |
|-------|-------|
| Type | type/bug |
| Area | area/SkiaSharp |
| Platforms | os/Windows-Classic |
| Backends | backend/PDF |
| Tenets | tenet/reliability, tenet/compatibility |
| Perf | — |
| Partner | — |

## Evidence

### Reproduction

1. Create a 64x48 SKBitmap, encode it as PNG, and create an SKImage with SKImage.FromEncodedData.
2. Create an SKDocument PDF and begin a 64x48 page.
3. Call canvas.DrawImage(image, 0, 0) with the lazy image.
4. Observe the process access violation in sk_canvas_draw_image; converting with ToRasterImage(true) avoids the crash.

**Environment:** SkiaSharp 4.156.0-rc.1.26553.11, Windows 11 x64 win-x64 native assets, net10.0 console app, dotnet SDK 11.0.100-rc.3.26522.148.

**Related issues:** #2661, #1537, #64

**Code snippets:**

```csharp
using var image = SKImage.FromEncodedData(encoded);
using (var document = SKDocument.CreatePdf(stream))
{
    var canvas = document.BeginPage(64, 48);
    canvas.DrawImage(image, 0, 0);
    document.EndPage();
    document.Close();
}
```

### Bug Signals

| Field | Value |
|-------|-------|
| Severity | high |
| Regression claimed | True |
| Error type | crash |
| Error message | Fatal 0xC0000005 access violation in sk_canvas_draw_image |
| Repro quality | complete |
| Target frameworks | net10.0 |

**Stack trace:**

```text
SkiaSharp.SkiaApi.sk_canvas_draw_image(IntPtr, IntPtr, Single, Single, SkiaSharp.SKSamplingOptions*, IntPtr)
SkiaSharp.SKCanvas.DrawImage(SkiaSharp.SKImage, Single, Single, SkiaSharp.SKSamplingOptions, SkiaSharp.SKPaint)
SkiaSharp.SKCanvas.DrawImage(SkiaSharp.SKImage, Single, Single, SkiaSharp.SKPaint)
```

### Version Analysis

| Field | Value |
|-------|-------|
| Mentioned versions | 4.156.0-rc.1.26553.11, 4.156.0-preview.1.26512.10, 4.155.0, 3.119.4 |
| Worked in | 4.156.0-preview.1.26512.10, 4.155.0, and 3.119.4 |
| Broke in | 4.156.0-rc.1.26553.11 |
| Current relevance | likely |
| Relevance reason | The issue is open, a second user reported the same problem, and no fixing PR or commit is identified. |

### Regression

| Field | Value |
|-------|-------|
| Is regression | True |
| Confidence | 0.98 (98%) |
| Reason | The reporter tested multiple prior versions successfully and the crash appears in the subsequent 4.156.0 release candidate. |
| Worked in version | 4.156.0-preview.1.26512.10 |
| Broke in version | 4.156.0-rc.1.26553.11 |

## Analysis

### Technical Summary

This is a native hard crash in the PDF rendering path when a lazy encoded SKImage is consumed by the PDF canvas. The managed SKCanvas.DrawImage wrapper performs the expected null check and forwards the SKImage handle to sk_canvas_draw_image; SKImage.FromEncodedData intentionally creates the encoded/lazy image, while ToRasterImage(true) forces pixel materialization and avoids the failure. The evidence points to a regression in the native Skia/PDF interaction or its 4.156.0 integration rather than a managed argument-validation problem.

### Rationale

The minimal reproduction, native access violation, and independent confirmation establish a real high-impact bug. It is PDF-backend-specific and currently observed on Windows Classic, with a clear version regression. Existing source exposes the documented rasterization workaround, but the workaround does not remove the need to investigate the native regression.

### Key Signals

- "The same image converted with ToRasterImage(true) first draws fine, while drawing the lazy image onto a raster SKSurface works." — **issue body** (The failure is specific to consuming lazy encoded image data through the PDF canvas, not general image creation or DrawImage usage.)
- "4.156.0-rc.1 crashes; 4.156.0-preview.1, 4.155.0, and 3.119.4 work." — **issue body** (Strong evidence of a regression introduced between the preview and release candidate.)
- "We are running into the same issue." — **comment #1** (Independent confirmation increases confidence and priority.)

### Code Investigation

| File | Lines | Relevance | Finding |
|------|-------|-----------|---------|
| `binding/SkiaSharp/SKCanvas.cs` | 1161-1168 | direct | The DrawImage overload validates that image is non-null, calls sk_canvas_draw_image with the canvas and image native handles, and keeps the managed objects alive; there is no managed transformation that would explain the PDF-only crash. |
| `binding/SkiaSharp/SKImage.cs` | 307-315 | direct | FromEncodedData(SKData) calls sk_image_new_from_encoded and returns the resulting image, matching the lazy encoded-image setup described by the reporter. |
| `binding/SkiaSharp/SKImage.cs` | 1282-1297 | direct | ToRasterImage(true) calls sk_image_make_raster_image, explicitly materializing pixel data; this matches the reporter's successful workaround. |
| `binding/SkiaSharp/SKDocument.cs` | 45-70 | related | BeginPage returns the document-owned canvas and EndPage completes it, confirming the reported PDF canvas lifecycle is the intended API usage. |

**Error fingerprint:** `AccessViolation-sk_canvas_draw_image-lazy-SKImage-PDF`

### Workarounds

- Call image.ToRasterImage(true) and draw the returned raster-backed image on the PDF canvas; preserve the source image if the returned instance differs.
- Use an already raster-backed SKBitmap/SKImage for PDF drawing instead of SKImage.FromEncodedData when feasible.

### Next Questions

- Which Skia upstream or native integration change between 4.156.0-preview.1 and 4.156.0-rc.1 introduced the invalid lazy-image/PDF interaction?
- Does the same crash occur with the 4.156.0-rc.1 WebAssembly static library and on other desktop platforms?
- Does drawing through DrawImageRect or DrawBitmap exercise the same native failure?

### Resolution Proposals

**Hypothesis:** A regression in the native PDF backend or its integration causes a lazy encoded SKImage to be dereferenced through sk_canvas_draw_image with invalid state; forcing raster pixel data bypasses that path.

1. **Investigate and fix lazy-image PDF native regression** — fix, confidence 0.88 (88%), cost/m, validated=untested
   - Compare the native Skia/PDF image draw path and generated native assets between 4.156.0-preview.1 and 4.156.0-rc.1, then add a regression test that draws SKImage.FromEncodedData directly to a PDF canvas.
2. **Materialize encoded images before PDF drawing** — workaround, confidence 0.95 (95%), cost/xs, validated=untested
   - As an immediate application workaround, call ToRasterImage(true) before drawing the image to an SKDocument PDF canvas and dispose only distinct image instances.

**Recommended proposal:** Investigate and fix lazy-image PDF native regression

**Why:** The workaround is effective but adds a rasterization cost and the issue is a reproducible process crash in a supported drawing scenario.

## Recommendations

### Actionability

| Field | Value |
|-------|-------|
| Suggested action | needs-investigation |
| Confidence | 0.97 (97%) |
| Reason | A complete, independently confirmed regression causes a native process crash; the exact native root cause and fix remain to be identified. |
| Suggested repro platform | windows |

### Automatable Actions

| Type | Risk | Confidence | Description | Details |
|------|------|------------|-------------|---------|
| update-labels | low | 0.99 (99%) | Apply bug, core SkiaSharp, Windows Classic, PDF backend, reliability, and compatibility labels. | labels=type/bug, area/SkiaSharp, os/Windows-Classic, backend/PDF, tenet/reliability, tenet/compatibility, triage/triaged |

<details>
<summary>Raw JSON</summary>

```json
{
  "meta": {
    "schemaVersion": "1.0",
    "number": 5645,
    "repo": "mono/SkiaSharp",
    "analyzedAt": "2026-11-17T04:30:00Z"
  },
  "summary": "Reporter provides a minimal net10.0 console reproduction where drawing a lazily decoded SKImage from SKImage.FromEncodedData onto an SKDocument PDF canvas hard-crashes with an access violation on Windows 11 x64 in SkiaSharp 4.156.0-rc.1.26553.11, while rasterization and earlier versions work.",
  "classification": {
    "type": {
      "value": "type/bug",
      "confidence": 0.99
    },
    "area": {
      "value": "area/SkiaSharp",
      "confidence": 0.98
    },
    "platforms": [
      "os/Windows-Classic"
    ],
    "backends": [
      "backend/PDF"
    ],
    "tenets": [
      "tenet/reliability",
      "tenet/compatibility"
    ]
  },
  "evidence": {
    "bugSignals": {
      "severity": "high",
      "regressionClaimed": true,
      "errorType": "crash",
      "errorMessage": "Fatal 0xC0000005 access violation in sk_canvas_draw_image",
      "stackTrace": "SkiaSharp.SkiaApi.sk_canvas_draw_image(IntPtr, IntPtr, Single, Single, SkiaSharp.SKSamplingOptions*, IntPtr)\nSkiaSharp.SKCanvas.DrawImage(SkiaSharp.SKImage, Single, Single, SkiaSharp.SKSamplingOptions, SkiaSharp.SKPaint)\nSkiaSharp.SKCanvas.DrawImage(SkiaSharp.SKImage, Single, Single, SkiaSharp.SKPaint)",
      "reproQuality": "complete",
      "targetFrameworks": [
        "net10.0"
      ]
    },
    "reproEvidence": {
      "stepsToReproduce": [
        "Create a 64x48 SKBitmap, encode it as PNG, and create an SKImage with SKImage.FromEncodedData.",
        "Create an SKDocument PDF and begin a 64x48 page.",
        "Call canvas.DrawImage(image, 0, 0) with the lazy image.",
        "Observe the process access violation in sk_canvas_draw_image; converting with ToRasterImage(true) avoids the crash."
      ],
      "codeSnippets": [
        "using var image = SKImage.FromEncodedData(encoded);\nusing (var document = SKDocument.CreatePdf(stream))\n{\n    var canvas = document.BeginPage(64, 48);\n    canvas.DrawImage(image, 0, 0);\n    document.EndPage();\n    document.Close();\n}"
      ],
      "environmentDetails": "SkiaSharp 4.156.0-rc.1.26553.11, Windows 11 x64 win-x64 native assets, net10.0 console app, dotnet SDK 11.0.100-rc.3.26522.148.",
      "relatedIssues": [
        2661,
        1537,
        64
      ]
    },
    "versionAnalysis": {
      "mentionedVersions": [
        "4.156.0-rc.1.26553.11",
        "4.156.0-preview.1.26512.10",
        "4.155.0",
        "3.119.4"
      ],
      "workedIn": "4.156.0-preview.1.26512.10, 4.155.0, and 3.119.4",
      "brokeIn": "4.156.0-rc.1.26553.11",
      "currentRelevance": "likely",
      "relevanceReason": "The issue is open, a second user reported the same problem, and no fixing PR or commit is identified."
    },
    "regression": {
      "isRegression": true,
      "confidence": 0.98,
      "reason": "The reporter tested multiple prior versions successfully and the crash appears in the subsequent 4.156.0 release candidate.",
      "workedInVersion": "4.156.0-preview.1.26512.10",
      "brokeInVersion": "4.156.0-rc.1.26553.11"
    }
  },
  "analysis": {
    "summary": "This is a native hard crash in the PDF rendering path when a lazy encoded SKImage is consumed by the PDF canvas. The managed SKCanvas.DrawImage wrapper performs the expected null check and forwards the SKImage handle to sk_canvas_draw_image; SKImage.FromEncodedData intentionally creates the encoded/lazy image, while ToRasterImage(true) forces pixel materialization and avoids the failure. The evidence points to a regression in the native Skia/PDF interaction or its 4.156.0 integration rather than a managed argument-validation problem.",
    "rationale": "The minimal reproduction, native access violation, and independent confirmation establish a real high-impact bug. It is PDF-backend-specific and currently observed on Windows Classic, with a clear version regression. Existing source exposes the documented rasterization workaround, but the workaround does not remove the need to investigate the native regression.",
    "keySignals": [
      {
        "text": "The same image converted with ToRasterImage(true) first draws fine, while drawing the lazy image onto a raster SKSurface works.",
        "source": "issue body",
        "interpretation": "The failure is specific to consuming lazy encoded image data through the PDF canvas, not general image creation or DrawImage usage."
      },
      {
        "text": "4.156.0-rc.1 crashes; 4.156.0-preview.1, 4.155.0, and 3.119.4 work.",
        "source": "issue body",
        "interpretation": "Strong evidence of a regression introduced between the preview and release candidate."
      },
      {
        "text": "We are running into the same issue.",
        "source": "comment #1",
        "interpretation": "Independent confirmation increases confidence and priority."
      }
    ],
    "codeInvestigation": [
      {
        "file": "binding/SkiaSharp/SKCanvas.cs",
        "lines": "1161-1168",
        "finding": "The DrawImage overload validates that image is non-null, calls sk_canvas_draw_image with the canvas and image native handles, and keeps the managed objects alive; there is no managed transformation that would explain the PDF-only crash.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/SKImage.cs",
        "lines": "307-315",
        "finding": "FromEncodedData(SKData) calls sk_image_new_from_encoded and returns the resulting image, matching the lazy encoded-image setup described by the reporter.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/SKImage.cs",
        "lines": "1282-1297",
        "finding": "ToRasterImage(true) calls sk_image_make_raster_image, explicitly materializing pixel data; this matches the reporter's successful workaround.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/SKDocument.cs",
        "lines": "45-70",
        "finding": "BeginPage returns the document-owned canvas and EndPage completes it, confirming the reported PDF canvas lifecycle is the intended API usage.",
        "relevance": "related"
      }
    ],
    "errorFingerprint": "AccessViolation-sk_canvas_draw_image-lazy-SKImage-PDF",
    "workarounds": [
      "Call image.ToRasterImage(true) and draw the returned raster-backed image on the PDF canvas; preserve the source image if the returned instance differs.",
      "Use an already raster-backed SKBitmap/SKImage for PDF drawing instead of SKImage.FromEncodedData when feasible."
    ],
    "nextQuestions": [
      "Which Skia upstream or native integration change between 4.156.0-preview.1 and 4.156.0-rc.1 introduced the invalid lazy-image/PDF interaction?",
      "Does the same crash occur with the 4.156.0-rc.1 WebAssembly static library and on other desktop platforms?",
      "Does drawing through DrawImageRect or DrawBitmap exercise the same native failure?"
    ],
    "resolution": {
      "hypothesis": "A regression in the native PDF backend or its integration causes a lazy encoded SKImage to be dereferenced through sk_canvas_draw_image with invalid state; forcing raster pixel data bypasses that path.",
      "proposals": [
        {
          "title": "Investigate and fix lazy-image PDF native regression",
          "description": "Compare the native Skia/PDF image draw path and generated native assets between 4.156.0-preview.1 and 4.156.0-rc.1, then add a regression test that draws SKImage.FromEncodedData directly to a PDF canvas.",
          "category": "fix",
          "validated": "untested",
          "confidence": 0.88,
          "effort": "cost/m"
        },
        {
          "title": "Materialize encoded images before PDF drawing",
          "description": "As an immediate application workaround, call ToRasterImage(true) before drawing the image to an SKDocument PDF canvas and dispose only distinct image instances.",
          "category": "workaround",
          "validated": "untested",
          "confidence": 0.95,
          "effort": "cost/xs"
        }
      ],
      "recommendedProposal": "Investigate and fix lazy-image PDF native regression",
      "recommendedReason": "The workaround is effective but adds a rasterization cost and the issue is a reproducible process crash in a supported drawing scenario."
    }
  },
  "output": {
    "actionability": {
      "suggestedAction": "needs-investigation",
      "confidence": 0.97,
      "reason": "A complete, independently confirmed regression causes a native process crash; the exact native root cause and fix remain to be identified.",
      "suggestedReproPlatform": "windows"
    },
    "actions": [
      {
        "type": "update-labels",
        "description": "Apply bug, core SkiaSharp, Windows Classic, PDF backend, reliability, and compatibility labels.",
        "risk": "low",
        "confidence": 0.99,
        "labels": [
          "type/bug",
          "area/SkiaSharp",
          "os/Windows-Classic",
          "backend/PDF",
          "tenet/reliability",
          "tenet/compatibility",
          "triage/triaged"
        ]
      }
    ]
  }
}
```

</details>
