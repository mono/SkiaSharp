# Issue Triage Report — #4781

| Field | Value |
|-------|-------|
| Repository | mono/SkiaSharp |
| Analyzed | 2026-12-09T04:30:00Z |
| Type | type/bug (0.99 (99%)) |
| Area | area/SkiaSharp (0.93 (93%)) |
| Suggested action | needs-investigation (0.91 (91%)) |

**Issue Summary:** On Windows 7 SP1 x64 with SkiaSharp 4.151.0 and a self-contained NativeAOT application, accessing SKTypeface.Default throws an unhandled NullReferenceException while the default font manager/typeface is initialized.

**Analysis:** The reported exception is consistent with the current managed implementation: SKTypeface.Default obtains SKFontManager.Default and immediately dereferences its Handle before checking whether the native default font manager was created. The font manager singleton likewise wraps sk_fontmgr_create_default without an explicit null-result guard. On Windows 7, the native font-manager factory may return no usable manager or the legacy default-typeface call may return no typeface, while the managed API documents Default as non-null. The existing tests cover nonzero/default typeface behavior on supported environments but do not exercise Windows 7 or a null native font-manager result.

**Recommendations:** **needs-investigation** — A complete Windows 7 reproduction and stack trace identify a live default-font initialization failure, while the native return condition and supported-platform policy still require investigation.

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

1. Run a self-contained x64 NativeAOT application on Windows 7 SP1 x64 (6.1.7601) with SkiaSharp 4.151.0.
2. Access SKTypeface.Default and then use the returned typeface, for example by reading FamilyName.
3. Observe an unhandled NullReferenceException during LazyInitializer evaluation of SKTypeface.Default.

**Environment:** Windows 7 SP1 x64 (6.1.7601), x64 self-contained NativeAOT publish, SkiaSharp 4.151.0; libSkiaSharp.dll loads successfully.

**Related issues:** #3693, #4303

**Repository links:**
- https://github.com/mono/SkiaSharp/issues/3693 — Earlier default-typeface null crash on Android API 36; fixed by moving default resolution to the managed layer.
- https://github.com/mono/SkiaSharp/pull/3730 — Merged PR fixing the Android default-typeface crash; its managed resolution path is the path implicated here.
- https://github.com/mono/SkiaSharp/issues/4303 — Related font-manager/default-font behavior regression on Linux after the managed default-typeface change.
- https://github.com/mono/SkiaSharp/pull/5086 — Merged Linux font-manager fix; platform-specific and not evidence that Windows 7 is fixed.

**Code snippets:**

```csharp
using SkiaSharp;

var typeface = SKTypeface.Default;
Console.WriteLine(typeface.FamilyName);
```

### Bug Signals

| Field | Value |
|-------|-------|
| Severity | high |
| Regression claimed | False |
| Error type | exception |
| Error message | System.NullReferenceException: Object reference not set to an instance of an object. |
| Repro quality | complete |
| Target frameworks | — |

**Stack trace:**

```text
at SkiaSharp.SKTypeface.<>c.<get_Default>b__10_0()
at System.Threading.LazyInitializer.EnsureInitializedCore[T](T&, Boolean&, Object&, Func`1)
at SkiaSharp.SKTypeface.get_Default()
at TCYM.UI.Core.SDLPlatform.Initialize(...)
at TCYM.UI.Core.UISystem.Initialize(...)
at Program.Main(String[] args)
```

### Version Analysis

| Field | Value |
|-------|-------|
| Mentioned versions | 4.151.0, 4.151.x |
| Worked in | — |
| Broke in | — |
| Current relevance | likely |
| Relevance reason | The current source still uses the managed default-typeface path reported by the issue, and no Windows 7-specific fix or supported-version boundary was found in the repository documentation or related fixes. |

## Analysis

### Technical Summary

The reported exception is consistent with the current managed implementation: SKTypeface.Default obtains SKFontManager.Default and immediately dereferences its Handle before checking whether the native default font manager was created. The font manager singleton likewise wraps sk_fontmgr_create_default without an explicit null-result guard. On Windows 7, the native font-manager factory may return no usable manager or the legacy default-typeface call may return no typeface, while the managed API documents Default as non-null. The existing tests cover nonzero/default typeface behavior on supported environments but do not exercise Windows 7 or a null native font-manager result.

### Rationale

This is a reproducible managed exception during normal API initialization, not a usage question: the issue supplies a minimal access pattern, platform/version details, and a stack trace. Windows 7 is the only reported platform, so Windows-Classic is the appropriate platform label. The narrow legacy-platform trigger and startup blocking behavior warrant high severity, while the absence of a confirmed last-known-good version means it cannot be classified as a regression or already fixed.

### Key Signals

- "The native libSkiaSharp.dll is present and loads successfully; the failure occurs while LazyInitializer evaluates SKTypeface.Default." — **issue body** (Rules out the earlier native-library loading problem and focuses investigation on default font-manager/typeface creation.)
- "SKTypeface.Default calls sk_fontmgr_legacy_create_typeface with SKFontManager.Default.Handle." — **binding/SkiaSharp/SKTypeface.cs:51-63** (The managed path dereferences the default font manager before checking for an unavailable native result.)
- "SKFontManager.Default wraps sk_fontmgr_create_default without a null-result guard." — **binding/SkiaSharp/SKFontManager.cs:34-37** (A Windows-specific native factory failure can surface as a NullReferenceException in the typeface path.)
- "The repository has tests asserting SKTypeface.Default has a nonzero handle and non-empty family information." — **tests/Tests/SkiaSharp/SKTypefaceTest.cs:654-669** (Existing coverage assumes a usable system font and lacks a Windows 7/no-font-manager case.)
- "The Android default-typeface crash was fixed by changing the default resolution path, and a later Linux font-manager issue required a separate native fix." — **issue #3693, PR #3730, issue #4303, PR #5086** (Related history confirms that default font-manager behavior is platform-dependent, but does not close this Windows 7 report.)

### Code Investigation

| File | Lines | Relevance | Finding |
|------|-------|-----------|---------|
| `binding/SkiaSharp/SKTypeface.cs` | 51-63 | direct | SKTypeface.Default obtains SKFontManager.Default.Handle and calls sk_fontmgr_legacy_create_typeface; there is no managed null/invalid-manager guard before the Handle dereference, while the fallback only handles a null returned typeface. |
| `binding/SkiaSharp/SKFontManager.cs` | 34-37 | direct | SKFontManager.Default lazily wraps sk_fontmgr_create_default via GetDisposeProtectedObject without documenting or handling a null native manager result. |
| `tests/Tests/SkiaSharp/SKTypefaceTest.cs` | 654-669 | related | Default-typeface tests require a nonzero handle, non-null FamilyName, and non-empty typeface, but do not cover Windows 7 or native font-manager construction failure. |
| `documentation/dev/packages.md` | 88-103 | context | Native asset documentation describes Windows package coverage but contains no Windows 7 support boundary or default-font fallback guidance. |

### Workarounds

- Bundle a known compatible font with the application and load it explicitly with SKTypeface.FromFile or SKTypeface.FromData instead of relying on the system default font manager. This avoids the failing default-manager lookup but does not restore SKTypeface.Default itself.

### Next Questions

- Does the Windows 7 native sk_fontmgr_create_default call return a null manager, or does the legacy default-typeface call return null after a valid manager is created?
- Which Windows native font backend and Skia build flags are present in the 4.151.0 binary, and does the same failure occur in a non-NativeAOT x64 process?
- Is Windows 7 an intentionally unsupported runtime for the current Skia native assets, and if so what documented minimum Windows version applies?

### Resolution Proposals

**Hypothesis:** The Windows 7 native font-manager/default-typeface path cannot produce a default font, and SKTypeface.Default dereferences the unavailable manager before its existing empty-typeface fallback can run.

1. **Reproduce and add a null-safe Windows fallback** — fix, confidence 0.82 (82%), cost/m, validated=untested
   - Reproduce on Windows 7 with the matching 4.151.x native binary, distinguish a null font manager from a null typeface, then make the managed/native boundary return SKTypeface.Empty or a descriptive PlatformNotSupportedException rather than dereferencing null. Preserve a usable Windows fallback if the native backend can construct one.
2. **Use an application-bundled font as a temporary workaround** — workaround, confidence 0.78 (78%), cost/xs, validated=untested
   - Load a known compatible bundled font explicitly with SKTypeface.FromFile or SKTypeface.FromData while the Windows 7 default-font path is investigated. This is viable for applications that control their font assets but does not make SKTypeface.Default safe.
3. **Document the supported Windows baseline if Windows 7 is unsupported** — alternative, confidence 0.68 (68%), cost/s, validated=untested
   - If source-built/native testing confirms that current SkiaSharp assets cannot support Windows 7, document the minimum supported Windows version and replace the accidental NullReferenceException with a deterministic, descriptive platform-not-supported failure.

**Recommended proposal:** Reproduce and add a null-safe Windows fallback

**Why:** The issue is actionable and the current source exposes a clear null-dereference boundary, but native behavior and Windows 7 support status must be established before choosing between an empty-typeface fallback and an explicit unsupported-platform exception.

## Recommendations

### Actionability

| Field | Value |
|-------|-------|
| Suggested action | needs-investigation |
| Confidence | 0.91 (91%) |
| Reason | A complete Windows 7 reproduction and stack trace identify a live default-font initialization failure, while the native return condition and supported-platform policy still require investigation. |
| Suggested repro platform | windows |

### Automatable Actions

| Type | Risk | Confidence | Description | Details |
|------|------|------------|-------------|---------|
| update-labels | low | 0.97 (97%) | Apply the classified type, area, platform, reliability, compatibility, and triaged labels. | labels=type/bug, area/SkiaSharp, os/Windows-Classic, tenet/compatibility, tenet/reliability, triage/triaged |
| link-related | low | 0.86 (86%) | Link the related Android default-typeface issue and Linux font-manager issue for investigation context. | linkedIssue=#3693 |
| link-related | low | 0.78 (78%) | Link the related Linux font-manager issue for platform-specific comparison. | linkedIssue=#4303 |

<details>
<summary>Raw JSON</summary>

```json
{
  "meta": {
    "schemaVersion": "1.0",
    "number": 4781,
    "repo": "mono/SkiaSharp",
    "analyzedAt": "2026-12-09T04:30:00Z",
    "currentLabels": [
      "type/bug"
    ]
  },
  "summary": "On Windows 7 SP1 x64 with SkiaSharp 4.151.0 and a self-contained NativeAOT application, accessing SKTypeface.Default throws an unhandled NullReferenceException while the default font manager/typeface is initialized.",
  "classification": {
    "type": {
      "value": "type/bug",
      "confidence": 0.99
    },
    "area": {
      "value": "area/SkiaSharp",
      "confidence": 0.93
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
      "regressionClaimed": false,
      "errorType": "exception",
      "errorMessage": "System.NullReferenceException: Object reference not set to an instance of an object.",
      "stackTrace": "at SkiaSharp.SKTypeface.<>c.<get_Default>b__10_0()\nat System.Threading.LazyInitializer.EnsureInitializedCore[T](T&, Boolean&, Object&, Func`1)\nat SkiaSharp.SKTypeface.get_Default()\nat TCYM.UI.Core.SDLPlatform.Initialize(...)\nat TCYM.UI.Core.UISystem.Initialize(...)\nat Program.Main(String[] args)",
      "reproQuality": "complete"
    },
    "reproEvidence": {
      "stepsToReproduce": [
        "Run a self-contained x64 NativeAOT application on Windows 7 SP1 x64 (6.1.7601) with SkiaSharp 4.151.0.",
        "Access SKTypeface.Default and then use the returned typeface, for example by reading FamilyName.",
        "Observe an unhandled NullReferenceException during LazyInitializer evaluation of SKTypeface.Default."
      ],
      "codeSnippets": [
        "using SkiaSharp;\n\nvar typeface = SKTypeface.Default;\nConsole.WriteLine(typeface.FamilyName);"
      ],
      "environmentDetails": "Windows 7 SP1 x64 (6.1.7601), x64 self-contained NativeAOT publish, SkiaSharp 4.151.0; libSkiaSharp.dll loads successfully.",
      "relatedIssues": [
        3693,
        4303
      ],
      "repoLinks": [
        {
          "url": "https://github.com/mono/SkiaSharp/issues/3693",
          "description": "Earlier default-typeface null crash on Android API 36; fixed by moving default resolution to the managed layer."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/pull/3730",
          "description": "Merged PR fixing the Android default-typeface crash; its managed resolution path is the path implicated here."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/4303",
          "description": "Related font-manager/default-font behavior regression on Linux after the managed default-typeface change."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/pull/5086",
          "description": "Merged Linux font-manager fix; platform-specific and not evidence that Windows 7 is fixed."
        }
      ]
    },
    "versionAnalysis": {
      "mentionedVersions": [
        "4.151.0",
        "4.151.x"
      ],
      "currentRelevance": "likely",
      "relevanceReason": "The current source still uses the managed default-typeface path reported by the issue, and no Windows 7-specific fix or supported-version boundary was found in the repository documentation or related fixes."
    }
  },
  "analysis": {
    "summary": "The reported exception is consistent with the current managed implementation: SKTypeface.Default obtains SKFontManager.Default and immediately dereferences its Handle before checking whether the native default font manager was created. The font manager singleton likewise wraps sk_fontmgr_create_default without an explicit null-result guard. On Windows 7, the native font-manager factory may return no usable manager or the legacy default-typeface call may return no typeface, while the managed API documents Default as non-null. The existing tests cover nonzero/default typeface behavior on supported environments but do not exercise Windows 7 or a null native font-manager result.",
    "rationale": "This is a reproducible managed exception during normal API initialization, not a usage question: the issue supplies a minimal access pattern, platform/version details, and a stack trace. Windows 7 is the only reported platform, so Windows-Classic is the appropriate platform label. The narrow legacy-platform trigger and startup blocking behavior warrant high severity, while the absence of a confirmed last-known-good version means it cannot be classified as a regression or already fixed.",
    "keySignals": [
      {
        "text": "The native libSkiaSharp.dll is present and loads successfully; the failure occurs while LazyInitializer evaluates SKTypeface.Default.",
        "source": "issue body",
        "interpretation": "Rules out the earlier native-library loading problem and focuses investigation on default font-manager/typeface creation."
      },
      {
        "text": "SKTypeface.Default calls sk_fontmgr_legacy_create_typeface with SKFontManager.Default.Handle.",
        "source": "binding/SkiaSharp/SKTypeface.cs:51-63",
        "interpretation": "The managed path dereferences the default font manager before checking for an unavailable native result."
      },
      {
        "text": "SKFontManager.Default wraps sk_fontmgr_create_default without a null-result guard.",
        "source": "binding/SkiaSharp/SKFontManager.cs:34-37",
        "interpretation": "A Windows-specific native factory failure can surface as a NullReferenceException in the typeface path."
      },
      {
        "text": "The repository has tests asserting SKTypeface.Default has a nonzero handle and non-empty family information.",
        "source": "tests/Tests/SkiaSharp/SKTypefaceTest.cs:654-669",
        "interpretation": "Existing coverage assumes a usable system font and lacks a Windows 7/no-font-manager case."
      },
      {
        "text": "The Android default-typeface crash was fixed by changing the default resolution path, and a later Linux font-manager issue required a separate native fix.",
        "source": "issue #3693, PR #3730, issue #4303, PR #5086",
        "interpretation": "Related history confirms that default font-manager behavior is platform-dependent, but does not close this Windows 7 report."
      }
    ],
    "codeInvestigation": [
      {
        "file": "binding/SkiaSharp/SKTypeface.cs",
        "lines": "51-63",
        "finding": "SKTypeface.Default obtains SKFontManager.Default.Handle and calls sk_fontmgr_legacy_create_typeface; there is no managed null/invalid-manager guard before the Handle dereference, while the fallback only handles a null returned typeface.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/SKFontManager.cs",
        "lines": "34-37",
        "finding": "SKFontManager.Default lazily wraps sk_fontmgr_create_default via GetDisposeProtectedObject without documenting or handling a null native manager result.",
        "relevance": "direct"
      },
      {
        "file": "tests/Tests/SkiaSharp/SKTypefaceTest.cs",
        "lines": "654-669",
        "finding": "Default-typeface tests require a nonzero handle, non-null FamilyName, and non-empty typeface, but do not cover Windows 7 or native font-manager construction failure.",
        "relevance": "related"
      },
      {
        "file": "documentation/dev/packages.md",
        "lines": "88-103",
        "finding": "Native asset documentation describes Windows package coverage but contains no Windows 7 support boundary or default-font fallback guidance.",
        "relevance": "context"
      }
    ],
    "workarounds": [
      "Bundle a known compatible font with the application and load it explicitly with SKTypeface.FromFile or SKTypeface.FromData instead of relying on the system default font manager. This avoids the failing default-manager lookup but does not restore SKTypeface.Default itself."
    ],
    "nextQuestions": [
      "Does the Windows 7 native sk_fontmgr_create_default call return a null manager, or does the legacy default-typeface call return null after a valid manager is created?",
      "Which Windows native font backend and Skia build flags are present in the 4.151.0 binary, and does the same failure occur in a non-NativeAOT x64 process?",
      "Is Windows 7 an intentionally unsupported runtime for the current Skia native assets, and if so what documented minimum Windows version applies?"
    ],
    "resolution": {
      "hypothesis": "The Windows 7 native font-manager/default-typeface path cannot produce a default font, and SKTypeface.Default dereferences the unavailable manager before its existing empty-typeface fallback can run.",
      "proposals": [
        {
          "title": "Reproduce and add a null-safe Windows fallback",
          "description": "Reproduce on Windows 7 with the matching 4.151.x native binary, distinguish a null font manager from a null typeface, then make the managed/native boundary return SKTypeface.Empty or a descriptive PlatformNotSupportedException rather than dereferencing null. Preserve a usable Windows fallback if the native backend can construct one.",
          "category": "fix",
          "validated": "untested",
          "confidence": 0.82,
          "effort": "cost/m"
        },
        {
          "title": "Use an application-bundled font as a temporary workaround",
          "description": "Load a known compatible bundled font explicitly with SKTypeface.FromFile or SKTypeface.FromData while the Windows 7 default-font path is investigated. This is viable for applications that control their font assets but does not make SKTypeface.Default safe.",
          "category": "workaround",
          "validated": "untested",
          "confidence": 0.78,
          "effort": "cost/xs"
        },
        {
          "title": "Document the supported Windows baseline if Windows 7 is unsupported",
          "description": "If source-built/native testing confirms that current SkiaSharp assets cannot support Windows 7, document the minimum supported Windows version and replace the accidental NullReferenceException with a deterministic, descriptive platform-not-supported failure.",
          "category": "alternative",
          "validated": "untested",
          "confidence": 0.68,
          "effort": "cost/s"
        }
      ],
      "recommendedProposal": "Reproduce and add a null-safe Windows fallback",
      "recommendedReason": "The issue is actionable and the current source exposes a clear null-dereference boundary, but native behavior and Windows 7 support status must be established before choosing between an empty-typeface fallback and an explicit unsupported-platform exception."
    }
  },
  "output": {
    "actionability": {
      "suggestedAction": "needs-investigation",
      "confidence": 0.91,
      "reason": "A complete Windows 7 reproduction and stack trace identify a live default-font initialization failure, while the native return condition and supported-platform policy still require investigation.",
      "suggestedReproPlatform": "windows"
    },
    "actions": [
      {
        "type": "update-labels",
        "description": "Apply the classified type, area, platform, reliability, compatibility, and triaged labels.",
        "risk": "low",
        "confidence": 0.97,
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
        "description": "Link the related Android default-typeface issue and Linux font-manager issue for investigation context.",
        "risk": "low",
        "confidence": 0.86,
        "linkedIssue": 3693
      },
      {
        "type": "link-related",
        "description": "Link the related Linux font-manager issue for platform-specific comparison.",
        "risk": "low",
        "confidence": 0.78,
        "linkedIssue": 4303
      }
    ]
  }
}
```

</details>
