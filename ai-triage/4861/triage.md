# Issue Triage Report — #4861

| Field | Value |
|-------|-------|
| Repository | mono/SkiaSharp |
| Analyzed | 2026-12-13T04:30:00Z |
| Type | type/bug (0.99 (99%)) |
| Area | area/SkiaSharp (0.96 (96%)) |
| Suggested action | needs-investigation (0.97 (97%)) |

**Issue Summary:** On Windows desktop with SkiaSharp 4.148.0 through 4.151.1, SKDocument.CreateXps successfully writes pages and paths but silently omits images drawn with DrawBitmap or DrawImage, while the same drawing is present in PDF output and worked through 3.119.4.

**Analysis:** The managed API path is unlikely to be the root cause: SKDocument.CreateXps delegates to sk_document_create_xps_from_stream, and CreatePdf uses a separate native writer. The reported behavior isolates the regression to the native XPS recording/resource-emission path introduced or changed for the 4.x native milestone; existing tests cover only XPS creation and non-empty output, not image resources.

**Recommendations:** **needs-investigation** — The bug is reproducible with a precise regression boundary and requires native XPS writer investigation; it is not resolved by the current managed wrapper.

---

## Classification

| Field | Value |
|-------|-------|
| Type | type/bug |
| Area | area/SkiaSharp |
| Platforms | os/Windows-Classic |
| Backends | backend/XPS |
| Tenets | tenet/compatibility, tenet/reliability |
| Perf | — |
| Partner | — |
| Current labels | type/bug |

## Evidence

### Reproduction

1. Create a net8.0 console application referencing SkiaSharp and SkiaSharp.NativeAssets.Win32 4.151.1.
2. Create a simple 64x64 SKBitmap and draw it to an SKDocument.CreateXps page along with a path.
3. Close the XPS document, inspect the package and fixed-page markup, and compare with CreatePdf output.
4. Repeat with SkiaSharp 3.119.4 and 4.148.0 or later; images appear in 3.119.4 but are absent in 4.x.

**Environment:** Windows 11 Pro x64, build 10.0.26200; Visual Studio; SkiaSharp 4.151.1; XPS Object Model writer 1.0 build 6.2.26100.8972.

**Related issues:** #1728, #3400

**Repository links:**
- https://github.com/mono/SkiaSharp/issues/1728 — Earlier XPS DrawBitmap clipping issue; image was emitted but clipped.
- https://github.com/mono/SkiaSharp/issues/3400 — Earlier XPS image scaling issue; image was emitted at the wrong size.

**Code snippets:**

```csharp
using SKDocument doc = isXps ? SKDocument.CreateXps(stream, 72f) : SKDocument.CreatePdf(stream, 72f);
using SKCanvas canvas = doc.BeginPage(300, 300);
canvas.DrawBitmap(bitmap, 40, 40);
doc.EndPage();
doc.Close();
```

### Bug Signals

| Field | Value |
|-------|-------|
| Severity | medium |
| Regression claimed | True |
| Error type | missing-output |
| Error message | XPS output contains no ImageBrush and no image part despite successful document generation |
| Repro quality | complete |
| Target frameworks | net8.0 |

### Version Analysis

| Field | Value |
|-------|-------|
| Mentioned versions | 3.119.2, 3.119.4, 4.148.0, 4.150.0, 4.151.1 |
| Worked in | 3.119.4 |
| Broke in | 4.148.0 |
| Current relevance | likely |
| Relevance reason | The issue reports the current 4.151.1 release and no later fix is identified in the available issue data; the current source still exposes the same native XPS delegation path. |

### Regression

| Field | Value |
|-------|-------|
| Is regression | True |
| Confidence | 0.98 (98%) |
| Reason | The reporter provides a release bisect with identical drawing present in 3.119.4 and absent beginning in 4.148.0, while PDF remains correct. |
| Worked in version | 3.119.4 |
| Broke in version | 4.148.0 |

## Analysis

### Technical Summary

The managed API path is unlikely to be the root cause: SKDocument.CreateXps delegates to sk_document_create_xps_from_stream, and CreatePdf uses a separate native writer. The reported behavior isolates the regression to the native XPS recording/resource-emission path introduced or changed for the 4.x native milestone; existing tests cover only XPS creation and non-empty output, not image resources.

### Rationale

This is a confirmed, reproducible output regression on the Windows-only XPS backend with a clear last-good and first-bad version. It is a type/bug in the core SkiaSharp document API area rather than a feature request because image drawing is an existing contract, and the absence of image parts is more than cosmetic but does not crash or corrupt the process. The issue's two related reports describe different XPS defects and should remain linked as context rather than treated as duplicates.

### Key Signals

- "Last good: 3.119.4. First bad: 4.148.0." — **issue body** (Strong release regression evidence.)
- "PDF output contains /Subtype /Image while XPS has zero ImageBrush entries and zero image parts." — **issue body** (The bitmap and drawing code work; the defect is specific to XPS resource emission.)
- "SKDocument.CreateXps calls sk_document_create_xps_from_stream; CreatePdf calls a separate native function." — **binding/SkiaSharp/SKDocument.cs:142-148, 186-192** (Managed overloads are thin dispatchers and point investigation toward the native XPS writer.)
- "CanCreateXps and CanCreateXpsWithOptions assert only that a document/page can be created and the stream is non-empty." — **tests/Tests/SkiaSharp/SKDocumentTest.cs:186-225** (Current tests would not detect missing image resources.)

### Code Investigation

| File | Lines | Relevance | Finding |
|------|-------|-----------|---------|
| `binding/SkiaSharp/SKDocument.cs` | 84-192 | direct | All CreateXps overloads validate streams and delegate to the generated sk_document_create_xps_from_stream native entry points; there is no managed image filtering or XPS-specific transformation in this layer. |
| `binding/SkiaSharp/Generated/SkiaApi_include_c_sk_document_h.generated.cs` | 116-153 | related | The generated interop declarations expose the XPS native writer functions and do not alter canvas drawing or image resources. |
| `tests/Tests/SkiaSharp/SKDocumentTest.cs` | 186-225 | direct | XPS tests verify support, page creation, close, and non-zero stream output, but do not draw an image or inspect ImageBrush/image-part content. |
| `samples/Gallery/Shared/Samples/CreateXpsSample.cs` | 25-58 | context | The sample exercises XPS document creation with text only, so it cannot expose the reported image omission. |

**Error fingerprint:** `XPS-image-resource-omitted-after-4.148.0`

### Workarounds

- Pin SkiaSharp and SkiaSharp.NativeAssets.Win32 to 3.119.4 or another verified 3.x release while the 4.x native XPS writer is investigated.
- If acceptable for the application, generate PDF output instead of XPS; the reporter's control confirms images are emitted by the PDF writer on the affected versions.

### Next Questions

- Which native Skia/XPS writer change between the 3.119.4 and 4.148.0 milestones stopped image resource emission?
- Does the omission affect all image-backed paints and encoded image formats, or only raster bitmap/image draws?
- Can a native XPS image-resource regression test be added so this remains covered independently of Windows package inspection?

### Resolution Proposals

**Hypothesis:** A 4.x native XPS writer regression drops image resource recording or package emission while continuing to serialize path geometry; the managed wrapper is only dispatching to that writer.

1. **Investigate and restore native XPS image emission** — fix, confidence 0.91 (91%), cost/m, validated=untested
   - Bisect the native XPS writer/resource changes between the last-good 3.119.4 and first-bad 4.148.0 versions, restore image recording/package emission, and add a Windows regression test that inspects the XPS package for an image part and ImageBrush.
2. **Pin affected Windows applications to 3.119.4** — workaround, confidence 0.96 (96%), cost/xs, validated=untested
   - Use the last verified working SkiaSharp and matching Windows native-assets package as a temporary compatibility workaround until a 4.x fix is available.
3. **Use PDF output where XPS is not mandatory** — alternative, confidence 0.88 (88%), cost/s, validated=untested
   - Switch document generation to CreatePdf for workflows that can consume PDF, since the issue's control output confirms the PDF writer emits the image correctly.

**Recommended proposal:** Investigate and restore native XPS image emission

**Why:** The issue includes a complete differential reproduction and a precise regression window; a native fix plus package-content regression test addresses the root cause without changing the public managed API.

## Recommendations

### Actionability

| Field | Value |
|-------|-------|
| Suggested action | needs-investigation |
| Confidence | 0.97 (97%) |
| Reason | The bug is reproducible with a precise regression boundary and requires native XPS writer investigation; it is not resolved by the current managed wrapper. |
| Suggested repro platform | windows |

### Automatable Actions

| Type | Risk | Confidence | Description | Details |
|------|------|------------|-------------|---------|
| update-labels | low | 0.99 (99%) | Apply the classified type, area, Windows, XPS, compatibility, reliability, and triaged labels. | labels=type/bug, area/SkiaSharp, os/Windows-Classic, backend/XPS, tenet/compatibility, tenet/reliability, triage/triaged |

<details>
<summary>Raw JSON</summary>

```json
{
  "meta": {
    "schemaVersion": "1.0",
    "number": 4861,
    "repo": "mono/SkiaSharp",
    "analyzedAt": "2026-12-13T04:30:00Z",
    "currentLabels": [
      "type/bug"
    ]
  },
  "summary": "On Windows desktop with SkiaSharp 4.148.0 through 4.151.1, SKDocument.CreateXps successfully writes pages and paths but silently omits images drawn with DrawBitmap or DrawImage, while the same drawing is present in PDF output and worked through 3.119.4.",
  "classification": {
    "type": {
      "value": "type/bug",
      "confidence": 0.99
    },
    "area": {
      "value": "area/SkiaSharp",
      "confidence": 0.96
    },
    "platforms": [
      "os/Windows-Classic"
    ],
    "backends": [
      "backend/XPS"
    ],
    "tenets": [
      "tenet/compatibility",
      "tenet/reliability"
    ]
  },
  "evidence": {
    "bugSignals": {
      "severity": "medium",
      "regressionClaimed": true,
      "errorType": "missing-output",
      "errorMessage": "XPS output contains no ImageBrush and no image part despite successful document generation",
      "reproQuality": "complete",
      "targetFrameworks": [
        "net8.0"
      ]
    },
    "reproEvidence": {
      "stepsToReproduce": [
        "Create a net8.0 console application referencing SkiaSharp and SkiaSharp.NativeAssets.Win32 4.151.1.",
        "Create a simple 64x64 SKBitmap and draw it to an SKDocument.CreateXps page along with a path.",
        "Close the XPS document, inspect the package and fixed-page markup, and compare with CreatePdf output.",
        "Repeat with SkiaSharp 3.119.4 and 4.148.0 or later; images appear in 3.119.4 but are absent in 4.x."
      ],
      "codeSnippets": [
        "using SKDocument doc = isXps ? SKDocument.CreateXps(stream, 72f) : SKDocument.CreatePdf(stream, 72f);\nusing SKCanvas canvas = doc.BeginPage(300, 300);\ncanvas.DrawBitmap(bitmap, 40, 40);\ndoc.EndPage();\ndoc.Close();"
      ],
      "environmentDetails": "Windows 11 Pro x64, build 10.0.26200; Visual Studio; SkiaSharp 4.151.1; XPS Object Model writer 1.0 build 6.2.26100.8972.",
      "relatedIssues": [
        1728,
        3400
      ],
      "repoLinks": [
        {
          "url": "https://github.com/mono/SkiaSharp/issues/1728",
          "description": "Earlier XPS DrawBitmap clipping issue; image was emitted but clipped."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/3400",
          "description": "Earlier XPS image scaling issue; image was emitted at the wrong size."
        }
      ]
    },
    "versionAnalysis": {
      "mentionedVersions": [
        "3.119.2",
        "3.119.4",
        "4.148.0",
        "4.150.0",
        "4.151.1"
      ],
      "workedIn": "3.119.4",
      "brokeIn": "4.148.0",
      "currentRelevance": "likely",
      "relevanceReason": "The issue reports the current 4.151.1 release and no later fix is identified in the available issue data; the current source still exposes the same native XPS delegation path."
    },
    "regression": {
      "isRegression": true,
      "confidence": 0.98,
      "reason": "The reporter provides a release bisect with identical drawing present in 3.119.4 and absent beginning in 4.148.0, while PDF remains correct.",
      "workedInVersion": "3.119.4",
      "brokeInVersion": "4.148.0"
    }
  },
  "analysis": {
    "summary": "The managed API path is unlikely to be the root cause: SKDocument.CreateXps delegates to sk_document_create_xps_from_stream, and CreatePdf uses a separate native writer. The reported behavior isolates the regression to the native XPS recording/resource-emission path introduced or changed for the 4.x native milestone; existing tests cover only XPS creation and non-empty output, not image resources.",
    "rationale": "This is a confirmed, reproducible output regression on the Windows-only XPS backend with a clear last-good and first-bad version. It is a type/bug in the core SkiaSharp document API area rather than a feature request because image drawing is an existing contract, and the absence of image parts is more than cosmetic but does not crash or corrupt the process. The issue's two related reports describe different XPS defects and should remain linked as context rather than treated as duplicates.",
    "keySignals": [
      {
        "text": "Last good: 3.119.4. First bad: 4.148.0.",
        "source": "issue body",
        "interpretation": "Strong release regression evidence."
      },
      {
        "text": "PDF output contains /Subtype /Image while XPS has zero ImageBrush entries and zero image parts.",
        "source": "issue body",
        "interpretation": "The bitmap and drawing code work; the defect is specific to XPS resource emission."
      },
      {
        "text": "SKDocument.CreateXps calls sk_document_create_xps_from_stream; CreatePdf calls a separate native function.",
        "source": "binding/SkiaSharp/SKDocument.cs:142-148, 186-192",
        "interpretation": "Managed overloads are thin dispatchers and point investigation toward the native XPS writer."
      },
      {
        "text": "CanCreateXps and CanCreateXpsWithOptions assert only that a document/page can be created and the stream is non-empty.",
        "source": "tests/Tests/SkiaSharp/SKDocumentTest.cs:186-225",
        "interpretation": "Current tests would not detect missing image resources."
      }
    ],
    "codeInvestigation": [
      {
        "file": "binding/SkiaSharp/SKDocument.cs",
        "lines": "84-192",
        "finding": "All CreateXps overloads validate streams and delegate to the generated sk_document_create_xps_from_stream native entry points; there is no managed image filtering or XPS-specific transformation in this layer.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/Generated/SkiaApi_include_c_sk_document_h.generated.cs",
        "lines": "116-153",
        "finding": "The generated interop declarations expose the XPS native writer functions and do not alter canvas drawing or image resources.",
        "relevance": "related"
      },
      {
        "file": "tests/Tests/SkiaSharp/SKDocumentTest.cs",
        "lines": "186-225",
        "finding": "XPS tests verify support, page creation, close, and non-zero stream output, but do not draw an image or inspect ImageBrush/image-part content.",
        "relevance": "direct"
      },
      {
        "file": "samples/Gallery/Shared/Samples/CreateXpsSample.cs",
        "lines": "25-58",
        "finding": "The sample exercises XPS document creation with text only, so it cannot expose the reported image omission.",
        "relevance": "context"
      }
    ],
    "errorFingerprint": "XPS-image-resource-omitted-after-4.148.0",
    "workarounds": [
      "Pin SkiaSharp and SkiaSharp.NativeAssets.Win32 to 3.119.4 or another verified 3.x release while the 4.x native XPS writer is investigated.",
      "If acceptable for the application, generate PDF output instead of XPS; the reporter's control confirms images are emitted by the PDF writer on the affected versions."
    ],
    "nextQuestions": [
      "Which native Skia/XPS writer change between the 3.119.4 and 4.148.0 milestones stopped image resource emission?",
      "Does the omission affect all image-backed paints and encoded image formats, or only raster bitmap/image draws?",
      "Can a native XPS image-resource regression test be added so this remains covered independently of Windows package inspection?"
    ],
    "resolution": {
      "hypothesis": "A 4.x native XPS writer regression drops image resource recording or package emission while continuing to serialize path geometry; the managed wrapper is only dispatching to that writer.",
      "proposals": [
        {
          "title": "Investigate and restore native XPS image emission",
          "description": "Bisect the native XPS writer/resource changes between the last-good 3.119.4 and first-bad 4.148.0 versions, restore image recording/package emission, and add a Windows regression test that inspects the XPS package for an image part and ImageBrush.",
          "category": "fix",
          "validated": "untested",
          "confidence": 0.91,
          "effort": "cost/m"
        },
        {
          "title": "Pin affected Windows applications to 3.119.4",
          "description": "Use the last verified working SkiaSharp and matching Windows native-assets package as a temporary compatibility workaround until a 4.x fix is available.",
          "category": "workaround",
          "validated": "untested",
          "confidence": 0.96,
          "effort": "cost/xs"
        },
        {
          "title": "Use PDF output where XPS is not mandatory",
          "description": "Switch document generation to CreatePdf for workflows that can consume PDF, since the issue's control output confirms the PDF writer emits the image correctly.",
          "category": "alternative",
          "validated": "untested",
          "confidence": 0.88,
          "effort": "cost/s"
        }
      ],
      "recommendedProposal": "Investigate and restore native XPS image emission",
      "recommendedReason": "The issue includes a complete differential reproduction and a precise regression window; a native fix plus package-content regression test addresses the root cause without changing the public managed API."
    }
  },
  "output": {
    "actionability": {
      "suggestedAction": "needs-investigation",
      "confidence": 0.97,
      "reason": "The bug is reproducible with a precise regression boundary and requires native XPS writer investigation; it is not resolved by the current managed wrapper.",
      "suggestedReproPlatform": "windows"
    },
    "actions": [
      {
        "type": "update-labels",
        "description": "Apply the classified type, area, Windows, XPS, compatibility, reliability, and triaged labels.",
        "risk": "low",
        "confidence": 0.99,
        "labels": [
          "type/bug",
          "area/SkiaSharp",
          "os/Windows-Classic",
          "backend/XPS",
          "tenet/compatibility",
          "tenet/reliability",
          "triage/triaged"
        ]
      }
    ]
  }
}
```

</details>
