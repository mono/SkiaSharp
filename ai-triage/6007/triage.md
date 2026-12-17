# Issue Triage Report — #6007

| Field | Value |
|-------|-------|
| Repository | mono/SkiaSharp |
| Analyzed | 2026-12-11T04:30:00Z |
| Type | type/bug (0.99 (99%)) |
| Area | area/libSkiaSharp.native (0.86 (86%)) |
| Suggested action | needs-investigation (0.94 (94%)) |

**Issue Summary:** On Windows 11, reading SKTypeface.FamilyName in a 32-bit .NET 11 process using SkiaSharp 4.157.0 causes a fatal AccessViolationException, while the same operation succeeds in x64 .NET 11 and x86 .NET 10 processes.

**Analysis:** The managed FamilyName property calls sk_typeface_get_family_name, wraps the returned native sk_string_t as SKString, then reads its native UTF-8 buffer and size. The crash occurs during that native-string conversion in an x86 .NET 11 process, and a separate comment reports an AccessViolation in SKBitmap.Decode on the same x86/.NET 11/Windows combination. This suggests a broader x86 native ABI, calling-convention, pointer-size, or binary/runtime compatibility regression rather than a FamilyName-specific null or disposal error; the exact native change still requires reproduction and comparison against 4.150.1.

**Recommendations:** **needs-investigation** — The issue has a complete minimal reproduction and strong regression evidence, but the native cause and whether a newer package fixes it remain unverified.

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

1. Create an x86 .NET 11 console process on Windows.
2. Reference SkiaSharp 4.157.0 and create an Arial typeface with SKTypeface.FromFamilyName.
3. Read typeface.FamilyName after confirming the typeface was created.
4. Observe a fatal AccessViolationException and process termination.

**Environment:** Windows 11; SkiaSharp 4.157.0; .NET 11.0.0; x86 process with matching x86 libSkiaSharp.dll. The operation succeeds in x64 .NET 11 and x86 .NET 10.

**Related issues:** #3375, #3122, #2634, #1199

**Repository links:**
- https://github.com/mono/SkiaSharp/issues/3375 — Related Windows x86-only crash reports after newer SkiaSharp versions.
- https://github.com/mono/SkiaSharp/issues/3122 — Related Windows x86 font corruption report in the same version family.
- https://github.com/mono/SkiaSharp/issues/2634 — Related version-sensitive AccessViolation report in another native Skia call.
- https://github.com/mono/SkiaSharp/issues/1199 — Existing issue documenting the SKTypeface.FamilyName SKString/native conversion path.

**Attachments:**
- Skia_Issue.zip — https://github.com/user-attachments/files/36157671/Skia_Issue.zip — Reporter-provided reproduction archive.

**Code snippets:**

```csharp
using var typeface = SKTypeface.FromFamilyName("Arial", SKFontStyleWeight.Normal, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright);
Console.WriteLine(typeface?.FamilyName ?? "<null>");
```

### Bug Signals

| Field | Value |
|-------|-------|
| Severity | high |
| Regression claimed | True |
| Error type | crash |
| Error message | Fatal System.AccessViolationException while evaluating SKTypeface.FamilyName; process exits with 0xC0000005. |
| Repro quality | complete |
| Target frameworks | net11.0 |

**Stack trace:**

```text
System.Text.UTF8Encoding.GetCharCountFast(...)
SkiaSharp.SKString.ToString()
SkiaSharp.SKTypeface.get_FamilyName()
```

### Version Analysis

| Field | Value |
|-------|-------|
| Mentioned versions | 4.157.0, 4.150.1, 4.153.1, 4.158.0, 4.159.0 |
| Worked in | 4.150.1 |
| Broke in | 4.157.0 |
| Current relevance | likely |
| Relevance reason | The reporter identifies a precise x86 regression, and a contemporaneous comment reports similar x86 crashes in 4.158.0 and 4.159.0, so the problem is not established as fixed. |

### Regression

| Field | Value |
|-------|-------|
| Is regression | True |
| Confidence | 0.93 (93%) |
| Reason | The reporter states that the same operation works in x86 .NET 10 and identifies 4.150.1 as the last known good SkiaSharp version before failing in 4.157.0. |
| Worked in version | 4.150.1 |
| Broke in version | 4.157.0 |

## Analysis

### Technical Summary

The managed FamilyName property calls sk_typeface_get_family_name, wraps the returned native sk_string_t as SKString, then reads its native UTF-8 buffer and size. The crash occurs during that native-string conversion in an x86 .NET 11 process, and a separate comment reports an AccessViolation in SKBitmap.Decode on the same x86/.NET 11/Windows combination. This suggests a broader x86 native ABI, calling-convention, pointer-size, or binary/runtime compatibility regression rather than a FamilyName-specific null or disposal error; the exact native change still requires reproduction and comparison against 4.150.1.

### Rationale

This is a reproducible fatal crash with an attached minimal example and a clear x86/Windows/.NET-version boundary, so it is a high-severity bug requiring investigation. The primary area is libSkiaSharp.native because the managed code is a direct wrapper and related failures occur in other native entry points. Reliability and compatibility apply; no rendering backend is implicated.

### Key Signals

- "The typeface is created successfully, then FamilyName terminates the x86 .NET 11 process with 0xC0000005." — **issue body** (The failure is in property retrieval/native interop rather than typeface construction.)
- "The same operation succeeds in x64 .NET 11 and x86 .NET 10, and 4.150.1 is the last known good SkiaSharp version." — **issue body** (Strong evidence of an architecture/runtime/version interaction and regression.)
- "SKTypeface.FamilyName invokes sk_typeface_get_family_name, SKString.GetObject, sk_string_get_c_str, and sk_string_get_size." — **binding/SkiaSharp/SKTypeface.cs and binding/SkiaSharp/SKString.cs** (The relevant managed path crosses multiple native handles and a pointer-sized size_t result.)
- "A comment reports SKBitmap.Decode also crashes on x86/.NET 11 with SkiaSharp 4.158.0 and 4.159.0." — **issue comment #1** (The problem may affect more than the FamilyName API and warrants native binary/ABI investigation.)

### Code Investigation

| File | Lines | Relevance | Finding |
|------|-------|-----------|---------|
| `binding/SkiaSharp/SKTypeface.cs` | 173-180 | direct | FamilyName directly calls sk_typeface_get_family_name, converts the returned sk_string_t to string, and keeps the SKTypeface alive; there is no managed parsing or fallback that would explain an x86-only failure. |
| `binding/SkiaSharp/SKString.cs` | 46-54 | direct | SKString.ToString obtains a native char pointer and native size, then passes both to UTF-8 decoding. A corrupted handle, pointer, size, or native ABI result can therefore cause the reported access violation during decoding. |
| `binding/SkiaSharp/Generated/SkiaApi_include_c_sk_typeface_h.generated.cs` | 576-593 | direct | The generated P/Invoke declaration for sk_typeface_get_family_name uses a Cdecl native call and returns sk_string_t; the wrapper is ABI-sensitive on x86 but the generated declaration itself has not been shown to be incorrect. |
| `binding/SkiaSharp/Generated/SkiaApi_include_c_sk_string_h.generated.cs` | 36-73 | related | The generated declarations return the UTF-8 pointer as void* and size_t as IntPtr, matching the native API shape and identifying the pointer/size conversion boundary to test. |
| `tests/Tests/SkiaSharp/SKTypefaceTest.cs` | 35-40, 658-662 | context | Existing tests exercise FamilyName for file-loaded and default typefaces, but there is no x86 Windows/.NET 11 regression coverage visible in the test source. |

**Error fingerprint:** `Windows-x86-net11-libSkiaSharp-native-AccessViolation`

### Workarounds

- Target the application as x64 instead of x86 when that deployment option is available.
- Temporarily pin SkiaSharp to the reporter's last known good 4.150.1 version while the x86 regression is investigated; this version is deprecated and should not be treated as a long-term fix.

### Next Questions

- Does the attached reproduction fail with 4.153.1, 4.157.0, 4.158.0, and the latest available package when run as x86 under .NET 10 and .NET 11?
- Are the x86 native exports and calling conventions identical between 4.150.1 and 4.157.0, especially for sk_typeface_get_family_name, sk_string_get_c_str, and sk_string_get_size?
- Does the crash occur with a typeface loaded from a bundled font file as well as a system Arial match?

### Resolution Proposals

**Hypothesis:** A SkiaSharp native x86 binary or ABI change introduced a pointer, calling-convention, or memory-layout incompatibility exposed by .NET 11; FamilyName is one manifestation because it consumes a native sk_string_t and UTF-8 buffer.

1. **Reproduce and bisect the x86 native regression** — investigation, confidence 0.88 (88%), cost/m, validated=untested
   - Run the supplied reproduction across the reported package/runtime/architecture matrix, then compare the x86 native exports and relevant C API implementations between 4.150.1 and 4.157.0.
2. **Correct the native x86 ABI or pointer handling** — fix, confidence 0.76 (76%), cost/m, validated=untested
   - After the failing native boundary is identified, fix the C API or native build configuration and add an x86 Windows regression test covering FamilyName and at least one independent native call.
3. **Use x64 or pin the last known good package** — workaround, confidence 0.82 (82%), cost/xs, validated=untested
   - As a temporary mitigation, deploy an x64 process or pin SkiaSharp to 4.150.1 where x86 FamilyName was reported to work; both options have deployment or support tradeoffs.

**Recommended proposal:** Reproduce and bisect the x86 native regression

**Why:** The failure crosses the managed/native boundary and also appears in another API, so a focused architecture/runtime/package matrix is needed before choosing a safe code or native fix.

## Recommendations

### Actionability

| Field | Value |
|-------|-------|
| Suggested action | needs-investigation |
| Confidence | 0.94 (94%) |
| Reason | The issue has a complete minimal reproduction and strong regression evidence, but the native cause and whether a newer package fixes it remain unverified. |
| Suggested repro platform | windows |

### Missing Info

- Results of the same reproduction on 4.153.1, 4.157.0, 4.158.0, and the latest package under both .NET 10 and .NET 11 x86.
- Whether a bundled-font typeface reproduces the failure independently of Windows system font matching.

### Automatable Actions

| Type | Risk | Confidence | Description | Details |
|------|------|------------|-------------|---------|
| update-labels | low | 0.95 (95%) | Apply the classified type, native-area, Windows, compatibility, and reliability labels, plus triage/triaged. | labels=type/bug, area/libSkiaSharp.native, os/Windows-Classic, tenet/compatibility, tenet/reliability, triage/triaged |

<details>
<summary>Raw JSON</summary>

```json
{
  "meta": {
    "schemaVersion": "1.0",
    "number": 6007,
    "repo": "mono/SkiaSharp",
    "analyzedAt": "2026-12-11T04:30:00Z",
    "currentLabels": [
      "type/bug"
    ]
  },
  "summary": "On Windows 11, reading SKTypeface.FamilyName in a 32-bit .NET 11 process using SkiaSharp 4.157.0 causes a fatal AccessViolationException, while the same operation succeeds in x64 .NET 11 and x86 .NET 10 processes.",
  "classification": {
    "type": {
      "value": "type/bug",
      "confidence": 0.99
    },
    "area": {
      "value": "area/libSkiaSharp.native",
      "confidence": 0.86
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
      "errorMessage": "Fatal System.AccessViolationException while evaluating SKTypeface.FamilyName; process exits with 0xC0000005.",
      "stackTrace": "System.Text.UTF8Encoding.GetCharCountFast(...)\nSkiaSharp.SKString.ToString()\nSkiaSharp.SKTypeface.get_FamilyName()",
      "reproQuality": "complete",
      "targetFrameworks": [
        "net11.0"
      ]
    },
    "reproEvidence": {
      "stepsToReproduce": [
        "Create an x86 .NET 11 console process on Windows.",
        "Reference SkiaSharp 4.157.0 and create an Arial typeface with SKTypeface.FromFamilyName.",
        "Read typeface.FamilyName after confirming the typeface was created.",
        "Observe a fatal AccessViolationException and process termination."
      ],
      "codeSnippets": [
        "using var typeface = SKTypeface.FromFamilyName(\"Arial\", SKFontStyleWeight.Normal, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright);\nConsole.WriteLine(typeface?.FamilyName ?? \"<null>\");"
      ],
      "attachments": [
        {
          "url": "https://github.com/user-attachments/files/36157671/Skia_Issue.zip",
          "filename": "Skia_Issue.zip",
          "description": "Reporter-provided reproduction archive."
        }
      ],
      "environmentDetails": "Windows 11; SkiaSharp 4.157.0; .NET 11.0.0; x86 process with matching x86 libSkiaSharp.dll. The operation succeeds in x64 .NET 11 and x86 .NET 10.",
      "relatedIssues": [
        3375,
        3122,
        2634,
        1199
      ],
      "repoLinks": [
        {
          "url": "https://github.com/mono/SkiaSharp/issues/3375",
          "description": "Related Windows x86-only crash reports after newer SkiaSharp versions."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/3122",
          "description": "Related Windows x86 font corruption report in the same version family."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/2634",
          "description": "Related version-sensitive AccessViolation report in another native Skia call."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/1199",
          "description": "Existing issue documenting the SKTypeface.FamilyName SKString/native conversion path."
        }
      ]
    },
    "versionAnalysis": {
      "mentionedVersions": [
        "4.157.0",
        "4.150.1",
        "4.153.1",
        "4.158.0",
        "4.159.0"
      ],
      "workedIn": "4.150.1",
      "brokeIn": "4.157.0",
      "currentRelevance": "likely",
      "relevanceReason": "The reporter identifies a precise x86 regression, and a contemporaneous comment reports similar x86 crashes in 4.158.0 and 4.159.0, so the problem is not established as fixed."
    },
    "regression": {
      "isRegression": true,
      "confidence": 0.93,
      "reason": "The reporter states that the same operation works in x86 .NET 10 and identifies 4.150.1 as the last known good SkiaSharp version before failing in 4.157.0.",
      "workedInVersion": "4.150.1",
      "brokeInVersion": "4.157.0"
    }
  },
  "analysis": {
    "summary": "The managed FamilyName property calls sk_typeface_get_family_name, wraps the returned native sk_string_t as SKString, then reads its native UTF-8 buffer and size. The crash occurs during that native-string conversion in an x86 .NET 11 process, and a separate comment reports an AccessViolation in SKBitmap.Decode on the same x86/.NET 11/Windows combination. This suggests a broader x86 native ABI, calling-convention, pointer-size, or binary/runtime compatibility regression rather than a FamilyName-specific null or disposal error; the exact native change still requires reproduction and comparison against 4.150.1.",
    "rationale": "This is a reproducible fatal crash with an attached minimal example and a clear x86/Windows/.NET-version boundary, so it is a high-severity bug requiring investigation. The primary area is libSkiaSharp.native because the managed code is a direct wrapper and related failures occur in other native entry points. Reliability and compatibility apply; no rendering backend is implicated.",
    "keySignals": [
      {
        "text": "The typeface is created successfully, then FamilyName terminates the x86 .NET 11 process with 0xC0000005.",
        "source": "issue body",
        "interpretation": "The failure is in property retrieval/native interop rather than typeface construction."
      },
      {
        "text": "The same operation succeeds in x64 .NET 11 and x86 .NET 10, and 4.150.1 is the last known good SkiaSharp version.",
        "source": "issue body",
        "interpretation": "Strong evidence of an architecture/runtime/version interaction and regression."
      },
      {
        "text": "SKTypeface.FamilyName invokes sk_typeface_get_family_name, SKString.GetObject, sk_string_get_c_str, and sk_string_get_size.",
        "source": "binding/SkiaSharp/SKTypeface.cs and binding/SkiaSharp/SKString.cs",
        "interpretation": "The relevant managed path crosses multiple native handles and a pointer-sized size_t result."
      },
      {
        "text": "A comment reports SKBitmap.Decode also crashes on x86/.NET 11 with SkiaSharp 4.158.0 and 4.159.0.",
        "source": "issue comment #1",
        "interpretation": "The problem may affect more than the FamilyName API and warrants native binary/ABI investigation."
      }
    ],
    "codeInvestigation": [
      {
        "file": "binding/SkiaSharp/SKTypeface.cs",
        "lines": "173-180",
        "finding": "FamilyName directly calls sk_typeface_get_family_name, converts the returned sk_string_t to string, and keeps the SKTypeface alive; there is no managed parsing or fallback that would explain an x86-only failure.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/SKString.cs",
        "lines": "46-54",
        "finding": "SKString.ToString obtains a native char pointer and native size, then passes both to UTF-8 decoding. A corrupted handle, pointer, size, or native ABI result can therefore cause the reported access violation during decoding.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/Generated/SkiaApi_include_c_sk_typeface_h.generated.cs",
        "lines": "576-593",
        "finding": "The generated P/Invoke declaration for sk_typeface_get_family_name uses a Cdecl native call and returns sk_string_t; the wrapper is ABI-sensitive on x86 but the generated declaration itself has not been shown to be incorrect.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/Generated/SkiaApi_include_c_sk_string_h.generated.cs",
        "lines": "36-73",
        "finding": "The generated declarations return the UTF-8 pointer as void* and size_t as IntPtr, matching the native API shape and identifying the pointer/size conversion boundary to test.",
        "relevance": "related"
      },
      {
        "file": "tests/Tests/SkiaSharp/SKTypefaceTest.cs",
        "lines": "35-40, 658-662",
        "finding": "Existing tests exercise FamilyName for file-loaded and default typefaces, but there is no x86 Windows/.NET 11 regression coverage visible in the test source.",
        "relevance": "context"
      }
    ],
    "workarounds": [
      "Target the application as x64 instead of x86 when that deployment option is available.",
      "Temporarily pin SkiaSharp to the reporter's last known good 4.150.1 version while the x86 regression is investigated; this version is deprecated and should not be treated as a long-term fix."
    ],
    "nextQuestions": [
      "Does the attached reproduction fail with 4.153.1, 4.157.0, 4.158.0, and the latest available package when run as x86 under .NET 10 and .NET 11?",
      "Are the x86 native exports and calling conventions identical between 4.150.1 and 4.157.0, especially for sk_typeface_get_family_name, sk_string_get_c_str, and sk_string_get_size?",
      "Does the crash occur with a typeface loaded from a bundled font file as well as a system Arial match?"
    ],
    "errorFingerprint": "Windows-x86-net11-libSkiaSharp-native-AccessViolation",
    "resolution": {
      "hypothesis": "A SkiaSharp native x86 binary or ABI change introduced a pointer, calling-convention, or memory-layout incompatibility exposed by .NET 11; FamilyName is one manifestation because it consumes a native sk_string_t and UTF-8 buffer.",
      "proposals": [
        {
          "title": "Reproduce and bisect the x86 native regression",
          "description": "Run the supplied reproduction across the reported package/runtime/architecture matrix, then compare the x86 native exports and relevant C API implementations between 4.150.1 and 4.157.0.",
          "category": "investigation",
          "validated": "untested",
          "confidence": 0.88,
          "effort": "cost/m"
        },
        {
          "title": "Correct the native x86 ABI or pointer handling",
          "description": "After the failing native boundary is identified, fix the C API or native build configuration and add an x86 Windows regression test covering FamilyName and at least one independent native call.",
          "category": "fix",
          "validated": "untested",
          "confidence": 0.76,
          "effort": "cost/m"
        },
        {
          "title": "Use x64 or pin the last known good package",
          "description": "As a temporary mitigation, deploy an x64 process or pin SkiaSharp to 4.150.1 where x86 FamilyName was reported to work; both options have deployment or support tradeoffs.",
          "category": "workaround",
          "validated": "untested",
          "confidence": 0.82,
          "effort": "cost/xs"
        }
      ],
      "recommendedProposal": "Reproduce and bisect the x86 native regression",
      "recommendedReason": "The failure crosses the managed/native boundary and also appears in another API, so a focused architecture/runtime/package matrix is needed before choosing a safe code or native fix."
    }
  },
  "output": {
    "actionability": {
      "suggestedAction": "needs-investigation",
      "confidence": 0.94,
      "reason": "The issue has a complete minimal reproduction and strong regression evidence, but the native cause and whether a newer package fixes it remain unverified.",
      "suggestedReproPlatform": "windows"
    },
    "missingInfo": [
      "Results of the same reproduction on 4.153.1, 4.157.0, 4.158.0, and the latest package under both .NET 10 and .NET 11 x86.",
      "Whether a bundled-font typeface reproduces the failure independently of Windows system font matching."
    ],
    "actions": [
      {
        "type": "update-labels",
        "description": "Apply the classified type, native-area, Windows, compatibility, and reliability labels, plus triage/triaged.",
        "risk": "low",
        "confidence": 0.95,
        "labels": [
          "type/bug",
          "area/libSkiaSharp.native",
          "os/Windows-Classic",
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
