# Issue Triage Report — #4109

| Field | Value |
|-------|-------|
| Repository | mono/SkiaSharp |
| Analyzed | 2026-12-05T04:30:00Z |
| Type | type/bug (0.99 (99%)) |
| Area | area/SkiaSharp (0.98 (98%)) |
| Suggested action | needs-investigation (0.94 (94%)) |

**Issue Summary:** Text rendered by SkiaSharp is displaced or corrupted in x86 Release builds targeting net9.0-windows or net10.0-windows, while net8.0-windows and SkiaSharp 2.88.9 work correctly.

**Analysis:** An x86 Windows Release-only regression causes text coordinates or baseline placement to be wrong when using SkiaSharp 3.x/4.x with newer Windows target frameworks. The managed DrawText overloads validate arguments, optionally adjust x for alignment, create an SKTextBlob, and pass the supplied coordinates to the native text-blob draw function; no managed code explains an optimization-dependent coordinate mutation, so native ABI, struct/marshalling, compiler, or target-framework interaction remains to be isolated.

**Recommendations:** **needs-investigation** — The issue includes a reproducible sample, affected and working versions, and a narrow x86 Windows Release matrix. It needs focused native/interop investigation; no confirmed fix is established.

---

## Classification

| Field | Value |
|-------|-------|
| Type | type/bug |
| Area | area/SkiaSharp |
| Platforms | os/Windows-Classic |
| Backends | — |
| Tenets | tenet/compatibility, tenet/reliability |
| Perf | — |
| Partner | — |
| Current labels | type/bug |

## Evidence

### Reproduction

1. Run the linked sample in Debug with an x86 target and observe the expected text positions.
2. Run the same sample in Release targeting net9.0-windows or net10.0-windows and observe that text is left-aligned or vertically displaced.
3. Disable Release optimizations and observe that the rendering returns to the expected positions.

**Environment:** Windows 10/11, Visual Studio 2026 18.6.0, x86 Release; SkiaSharp 3.116.0, 3.119.4, and 4.147.0-preview3 reported affected.

**Repository links:**
- https://github.com/Craig-TSS/SkiaSharpDrawTextX86OptimizedBugReport — Reporter-provided minimal sample application
- https://github.com/mono/SkiaSharp/issues/3122 — Related unresolved x86 font corruption and text displacement report
- https://github.com/mono/SkiaSharp/issues/2973 — Related historical DrawText positioning report, later identified as Save/Restore misuse

### Bug Signals

| Field | Value |
|-------|-------|
| Severity | high |
| Regression claimed | True |
| Error type | wrong-output |
| Error message | Text x positioning is ignored in x86 Release builds; deprecated overloads can also move text vertically off-screen. |
| Repro quality | complete |
| Target frameworks | net9.0-windows, net10.0-windows |

### Version Analysis

| Field | Value |
|-------|-------|
| Mentioned versions | 2.88.9, 3.116.0, 3.119.4, 4.147.0-preview3, net8.0-windows, net9.0-windows, net10.0-windows |
| Worked in | 2.88.9 and net8.0-windows |
| Broke in | SkiaSharp 3.116.0 and net9.0-windows/net10.0-windows x86 Release |
| Current relevance | likely |
| Relevance reason | The related x86 text corruption issue #3122 remains open, and the reporter reproduced the behavior across multiple current SkiaSharp versions including a 4.x preview. |

### Regression

| Field | Value |
|-------|-------|
| Is regression | True |
| Confidence | 0.93 (93%) |
| Reason | The reporter identifies working baselines in both net8.0-windows and SkiaSharp 2.88.9, and reports failure beginning with net9.0-windows and SkiaSharp 3.116.0 in x86 Release builds. |
| Worked in version | 2.88.9 |
| Broke in version | 3.116.0 |

## Analysis

### Technical Summary

An x86 Windows Release-only regression causes text coordinates or baseline placement to be wrong when using SkiaSharp 3.x/4.x with newer Windows target frameworks. The managed DrawText overloads validate arguments, optionally adjust x for alignment, create an SKTextBlob, and pass the supplied coordinates to the native text-blob draw function; no managed code explains an optimization-dependent coordinate mutation, so native ABI, struct/marshalling, compiler, or target-framework interaction remains to be isolated.

### Rationale

This is a reproducible wrong-output regression with a clear x86 Windows and Release/target-framework matrix, not a usage question. The source confirms that the relevant managed path passes coordinates directly into the native text-blob API, while related issue #3122 documents similar unresolved x86 text corruption. Investigation should compare the linked sample across x86/x64, Debug/Release, target frameworks, overloads, and native package versions, then audit the x86 native ABI and font/text data path.

### Key Signals

- "Disabling optimizations ... fixes the problem" — **issue body** (Strongly indicates an optimization, ABI, or native interop sensitivity rather than ordinary alignment usage.)
- "If i target .net8.0-windows then it works normally, .net 9+ has the issue" — **issue body** (The target framework/runtime/compiler combination is a key reproduction dimension.)
- "Stepping through the code showed that the DrawText method is using the obsolete SKPaint.TextAlign" — **issue #3122 comment** (A related issue found a workaround for one legacy overload, but #4109 reports the explicit overload is also affected, so that workaround is not sufficient here.)

### Code Investigation

| File | Lines | Relevance | Finding |
|------|-------|-----------|---------|
| `binding/SkiaSharp/SKCanvas.cs` | 1505-1578 | direct | The current DrawText overloads route legacy calls through GetLegacyFont/GetLegacyTextAlign, while the explicit overload validates text/font/paint, adjusts x only for non-left alignment, creates an SKTextBlob, and delegates to DrawText(SKTextBlob, x, y, paint). |
| `binding/SkiaSharp/SKCanvas.cs` | 1485-1495 | direct | The final managed drawing path passes x and y directly to sk_canvas_draw_text_blob after creating the text blob, with no x86- or Release-specific conditional logic visible in this wrapper. |
| `binding/SkiaSharp/Generated/SkiaApi_include_c_sk_canvas_h.generated.cs` | 756-773 | direct | The generated P/Invoke declaration for sk_canvas_draw_text_blob uses Single x/y and a sk_textblob_t handle, matching the managed call boundary that should be audited against the native ABI for x86. |
| `tests/Tests/SkiaSharp/SKCanvasTest.cs` | 88-136, 220-250 | related | Existing tests compare explicit DrawText output with a text blob and cover basic text drawing, but do not exercise x86 Windows Release builds or compare coordinate placement across target frameworks. |

### Workarounds

- Disable compiler optimizations for the affected x86 Release configuration, as reported by the issue author.
- Target net8.0-windows or use SkiaSharp 2.88.9 only as a temporary compatibility fallback; this avoids the reported combination but does not identify or fix the regression.
- Use the explicit DrawText overload with SKTextAlign.Left rather than the legacy overload that derives alignment from SKPaint, but treat this as applicable only to the legacy-overload symptom because the issue reports the explicit overload is also affected.

### Next Questions

- Does the linked sample reproduce with the current 4.160.0-preview.1 package and with the native library built from the current repository revision?
- Is the failure limited to raster rendering, or does it reproduce identically with GPU-backed surfaces?
- Does changing only the process architecture, Release optimization setting, or target framework isolate the trigger?
- Does the x86 native binary expose an ABI or struct-packing difference in the SKFont/SKTextBlob path?

### Resolution Proposals

**Hypothesis:** An x86-specific native text/font or interop regression is exposed by optimized Release code under newer Windows target frameworks; legacy font alignment may amplify the visible displacement but is unlikely to explain the explicit-overload failure.

1. **Reproduce and bisect the x86 native text path** — investigation, confidence 0.94 (94%), cost/m, validated=untested
   - Run the supplied sample against a controlled matrix of x86/x64, Debug/Release, target frameworks, DrawText overloads, and SkiaSharp package revisions. Compare managed/native versions and inspect the x86 text/font ABI before selecting a fix.
2. **Use explicit text alignment while investigation proceeds** — workaround, confidence 0.72 (72%), cost/xs, validated=untested
   - For applications showing only the legacy-overload symptom, use the overload that supplies SKTextAlign explicitly. This is not expected to resolve the explicit-overload failure reported in #4109.
3. **Add an x86 Release text-position regression test** — fix, confidence 0.86 (86%), cost/m, validated=untested
   - Add a deterministic rendering comparison covering x86 Windows Release and the affected target frameworks once the root cause is isolated, so future native or binding changes cannot reintroduce coordinate displacement.

**Recommended proposal:** Reproduce and bisect the x86 native text path

**Why:** The issue has a complete external sample and a narrow architecture/configuration matrix, but current source inspection cannot distinguish a native x86 defect from a runtime/compiler or package mismatch. A controlled reproduction is needed before changing the binding or native code.

## Recommendations

### Actionability

| Field | Value |
|-------|-------|
| Suggested action | needs-investigation |
| Confidence | 0.94 (94%) |
| Reason | The issue includes a reproducible sample, affected and working versions, and a narrow x86 Windows Release matrix. It needs focused native/interop investigation; no confirmed fix is established. |
| Suggested repro platform | windows |

### Automatable Actions

| Type | Risk | Confidence | Description | Details |
|------|------|------------|-------------|---------|
| update-labels | low | 0.99 (99%) | Apply the bug, SkiaSharp, Windows compatibility/reliability, and triaged labels. | labels=type/bug, area/SkiaSharp, os/Windows-Classic, tenet/compatibility, tenet/reliability, triage/triaged |
| link-related | low | 0.92 (92%) | Link the issue to the unresolved x86 text corruption report. | linkedIssue=#3122 |

<details>
<summary>Raw JSON</summary>

```json
{
  "meta": {
    "schemaVersion": "1.0",
    "number": 4109,
    "repo": "mono/SkiaSharp",
    "analyzedAt": "2026-12-05T04:30:00Z",
    "currentLabels": [
      "type/bug"
    ]
  },
  "summary": "Text rendered by SkiaSharp is displaced or corrupted in x86 Release builds targeting net9.0-windows or net10.0-windows, while net8.0-windows and SkiaSharp 2.88.9 work correctly.",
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
    "tenets": [
      "tenet/compatibility",
      "tenet/reliability"
    ]
  },
  "evidence": {
    "bugSignals": {
      "severity": "high",
      "regressionClaimed": true,
      "errorType": "wrong-output",
      "errorMessage": "Text x positioning is ignored in x86 Release builds; deprecated overloads can also move text vertically off-screen.",
      "reproQuality": "complete",
      "targetFrameworks": [
        "net9.0-windows",
        "net10.0-windows"
      ]
    },
    "reproEvidence": {
      "stepsToReproduce": [
        "Run the linked sample in Debug with an x86 target and observe the expected text positions.",
        "Run the same sample in Release targeting net9.0-windows or net10.0-windows and observe that text is left-aligned or vertically displaced.",
        "Disable Release optimizations and observe that the rendering returns to the expected positions."
      ],
      "environmentDetails": "Windows 10/11, Visual Studio 2026 18.6.0, x86 Release; SkiaSharp 3.116.0, 3.119.4, and 4.147.0-preview3 reported affected.",
      "repoLinks": [
        {
          "url": "https://github.com/Craig-TSS/SkiaSharpDrawTextX86OptimizedBugReport",
          "description": "Reporter-provided minimal sample application"
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/3122",
          "description": "Related unresolved x86 font corruption and text displacement report"
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/2973",
          "description": "Related historical DrawText positioning report, later identified as Save/Restore misuse"
        }
      ]
    },
    "versionAnalysis": {
      "mentionedVersions": [
        "2.88.9",
        "3.116.0",
        "3.119.4",
        "4.147.0-preview3",
        "net8.0-windows",
        "net9.0-windows",
        "net10.0-windows"
      ],
      "workedIn": "2.88.9 and net8.0-windows",
      "brokeIn": "SkiaSharp 3.116.0 and net9.0-windows/net10.0-windows x86 Release",
      "currentRelevance": "likely",
      "relevanceReason": "The related x86 text corruption issue #3122 remains open, and the reporter reproduced the behavior across multiple current SkiaSharp versions including a 4.x preview."
    },
    "regression": {
      "isRegression": true,
      "confidence": 0.93,
      "reason": "The reporter identifies working baselines in both net8.0-windows and SkiaSharp 2.88.9, and reports failure beginning with net9.0-windows and SkiaSharp 3.116.0 in x86 Release builds.",
      "workedInVersion": "2.88.9",
      "brokeInVersion": "3.116.0"
    }
  },
  "analysis": {
    "summary": "An x86 Windows Release-only regression causes text coordinates or baseline placement to be wrong when using SkiaSharp 3.x/4.x with newer Windows target frameworks. The managed DrawText overloads validate arguments, optionally adjust x for alignment, create an SKTextBlob, and pass the supplied coordinates to the native text-blob draw function; no managed code explains an optimization-dependent coordinate mutation, so native ABI, struct/marshalling, compiler, or target-framework interaction remains to be isolated.",
    "codeInvestigation": [
      {
        "file": "binding/SkiaSharp/SKCanvas.cs",
        "lines": "1505-1578",
        "finding": "The current DrawText overloads route legacy calls through GetLegacyFont/GetLegacyTextAlign, while the explicit overload validates text/font/paint, adjusts x only for non-left alignment, creates an SKTextBlob, and delegates to DrawText(SKTextBlob, x, y, paint).",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/SKCanvas.cs",
        "lines": "1485-1495",
        "finding": "The final managed drawing path passes x and y directly to sk_canvas_draw_text_blob after creating the text blob, with no x86- or Release-specific conditional logic visible in this wrapper.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/Generated/SkiaApi_include_c_sk_canvas_h.generated.cs",
        "lines": "756-773",
        "finding": "The generated P/Invoke declaration for sk_canvas_draw_text_blob uses Single x/y and a sk_textblob_t handle, matching the managed call boundary that should be audited against the native ABI for x86.",
        "relevance": "direct"
      },
      {
        "file": "tests/Tests/SkiaSharp/SKCanvasTest.cs",
        "lines": "88-136, 220-250",
        "finding": "Existing tests compare explicit DrawText output with a text blob and cover basic text drawing, but do not exercise x86 Windows Release builds or compare coordinate placement across target frameworks.",
        "relevance": "related"
      }
    ],
    "keySignals": [
      {
        "text": "Disabling optimizations ... fixes the problem",
        "source": "issue body",
        "interpretation": "Strongly indicates an optimization, ABI, or native interop sensitivity rather than ordinary alignment usage."
      },
      {
        "text": "If i target .net8.0-windows then it works normally, .net 9+ has the issue",
        "source": "issue body",
        "interpretation": "The target framework/runtime/compiler combination is a key reproduction dimension."
      },
      {
        "text": "Stepping through the code showed that the DrawText method is using the obsolete SKPaint.TextAlign",
        "source": "issue #3122 comment",
        "interpretation": "A related issue found a workaround for one legacy overload, but #4109 reports the explicit overload is also affected, so that workaround is not sufficient here."
      }
    ],
    "rationale": "This is a reproducible wrong-output regression with a clear x86 Windows and Release/target-framework matrix, not a usage question. The source confirms that the relevant managed path passes coordinates directly into the native text-blob API, while related issue #3122 documents similar unresolved x86 text corruption. Investigation should compare the linked sample across x86/x64, Debug/Release, target frameworks, overloads, and native package versions, then audit the x86 native ABI and font/text data path.",
    "workarounds": [
      "Disable compiler optimizations for the affected x86 Release configuration, as reported by the issue author.",
      "Target net8.0-windows or use SkiaSharp 2.88.9 only as a temporary compatibility fallback; this avoids the reported combination but does not identify or fix the regression.",
      "Use the explicit DrawText overload with SKTextAlign.Left rather than the legacy overload that derives alignment from SKPaint, but treat this as applicable only to the legacy-overload symptom because the issue reports the explicit overload is also affected."
    ],
    "nextQuestions": [
      "Does the linked sample reproduce with the current 4.160.0-preview.1 package and with the native library built from the current repository revision?",
      "Is the failure limited to raster rendering, or does it reproduce identically with GPU-backed surfaces?",
      "Does changing only the process architecture, Release optimization setting, or target framework isolate the trigger?",
      "Does the x86 native binary expose an ABI or struct-packing difference in the SKFont/SKTextBlob path?"
    ],
    "resolution": {
      "hypothesis": "An x86-specific native text/font or interop regression is exposed by optimized Release code under newer Windows target frameworks; legacy font alignment may amplify the visible displacement but is unlikely to explain the explicit-overload failure.",
      "proposals": [
        {
          "title": "Reproduce and bisect the x86 native text path",
          "description": "Run the supplied sample against a controlled matrix of x86/x64, Debug/Release, target frameworks, DrawText overloads, and SkiaSharp package revisions. Compare managed/native versions and inspect the x86 text/font ABI before selecting a fix.",
          "category": "investigation",
          "confidence": 0.94,
          "effort": "cost/m",
          "validated": "untested"
        },
        {
          "title": "Use explicit text alignment while investigation proceeds",
          "description": "For applications showing only the legacy-overload symptom, use the overload that supplies SKTextAlign explicitly. This is not expected to resolve the explicit-overload failure reported in #4109.",
          "category": "workaround",
          "confidence": 0.72,
          "effort": "cost/xs",
          "validated": "untested"
        },
        {
          "title": "Add an x86 Release text-position regression test",
          "description": "Add a deterministic rendering comparison covering x86 Windows Release and the affected target frameworks once the root cause is isolated, so future native or binding changes cannot reintroduce coordinate displacement.",
          "category": "fix",
          "confidence": 0.86,
          "effort": "cost/m",
          "validated": "untested"
        }
      ],
      "recommendedProposal": "Reproduce and bisect the x86 native text path",
      "recommendedReason": "The issue has a complete external sample and a narrow architecture/configuration matrix, but current source inspection cannot distinguish a native x86 defect from a runtime/compiler or package mismatch. A controlled reproduction is needed before changing the binding or native code."
    }
  },
  "output": {
    "actionability": {
      "suggestedAction": "needs-investigation",
      "confidence": 0.94,
      "reason": "The issue includes a reproducible sample, affected and working versions, and a narrow x86 Windows Release matrix. It needs focused native/interop investigation; no confirmed fix is established.",
      "suggestedReproPlatform": "windows"
    },
    "actions": [
      {
        "type": "update-labels",
        "description": "Apply the bug, SkiaSharp, Windows compatibility/reliability, and triaged labels.",
        "risk": "low",
        "confidence": 0.99,
        "labels": [
          "type/bug",
          "area/SkiaSharp",
          "os/Windows-Classic",
          "tenet/compatibility",
          "tenet/reliability",
          "triage/triaged"
        ]
      },
      {
        "type": "link-related",
        "description": "Link the issue to the unresolved x86 text corruption report.",
        "risk": "low",
        "confidence": 0.92,
        "linkedIssue": 3122
      }
    ]
  }
}
```

</details>
