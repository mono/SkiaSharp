# Issue Triage Report — #5840

| Field | Value |
|-------|-------|
| Repository | mono/SkiaSharp |
| Analyzed | 2026-12-03T04:30:00Z |
| Type | type/bug (0.99 (99%)) |
| Area | area/Build (0.87 (87%)) |
| Suggested action | ready-to-fix (0.91 (91%)) |

**Issue Summary:** Publishing a net11.0 browser-WASM application with SkiaSharp 4.157.0 and RunAOTCompilation=true aborts in the Mono AOT compiler, while SkiaSharp 4.156.0 and 4.156.2 publish successfully.

**Analysis:** The source generator unconditionally emits UnmanagedCallConv(CallConvs = Cdecl) beside LibraryImport declarations. The issue's failure signature is the known Mono AOT assertion triggered by that metadata in the released .NET 11.0.0 WASM tooling, so SkiaSharp 4.157.0 cannot be AOT-published even though its native assets are otherwise selected for net11.0. The issue is actionable through the open PR that removes the incompatible attribute for browser-WASM AOT, or through a runtime servicing update containing the upstream Mono fix.

**Recommendations:** **ready-to-fix** — The regression boundary, triggering generated metadata, affected toolchain, and a focused open fix PR are all identified; only implementation validation and release remain.

---

## Classification

| Field | Value |
|-------|-------|
| Type | type/bug |
| Area | area/Build |
| Platforms | os/WASM |
| Backends | — |
| Tenets | tenet/compatibility, tenet/reliability |
| Perf | — |
| Partner | — |

## Evidence

### Reproduction

1. Use .NET SDK 11.0.100 with the wasm-tools workload.
2. Create a net11.0 browser-WASM project using Microsoft.NET.Sdk.BlazorWebAssembly and reference SkiaSharp 4.157.0.
3. Set RunAOTCompilation=true and run dotnet publish -c Release.
4. Observe the Mono AOT abort while precompiling SkiaSharp.dll; repeat with 4.156.0 or 4.156.2 to observe a successful publish.

**Environment:** Reproduced with .NET SDK 11.0.100 and Microsoft.NET.Runtime.WebAssembly.Sdk 11.0.0 on Linux x64 and Windows x64; the report also notes the same error on .NET 11.0 with x86.

**Repository links:**
- https://github.com/dotnet/runtime/issues/136351 — Upstream Mono AOT assertion involving P/Invoke methods annotated with UnmanagedCallConv.
- https://github.com/dotnet/runtime/issues/136627 — Upstream servicing fix reported by the issue for the Mono AOT bug.
- https://github.com/mono/SkiaSharp/pull/5963 — Open SkiaSharp pull request to strip UnmanagedCallConv for browser-WASM AOT compatibility.

### Bug Signals

| Field | Value |
|-------|-------|
| Severity | high |
| Regression claimed | True |
| Error type | build-error |
| Error message | Mono AOT assertion at mono/sgen/sgen-alloc.c:409; precompiling SkiaSharp.dll exits with code 134. |
| Repro quality | complete |
| Target frameworks | net11.0 |

**Stack trace:**

```text
Mono Ahead of Time compiler: Assertion at mono/sgen/sgen-alloc.c:409, condition `*p == NULL' not met; Aborted (core dumped); AOT of image SkiaSharp.dll failed.
```

### Version Analysis

| Field | Value |
|-------|-------|
| Mentioned versions | 4.157.0, 4.156.0, 4.156.2, .NET SDK 11.0.100, Microsoft.NET.Runtime.WebAssembly.Sdk 11.0.0 |
| Worked in | 4.156.0 / 4.156.2 |
| Broke in | 4.157.0 |
| Current relevance | likely |
| Relevance reason | The current generator still emits UnmanagedCallConv on LibraryImport methods, and the issue has an open fix PR rather than a shipped fix. |

### Regression

| Field | Value |
|-------|-------|
| Is regression | True |
| Confidence | 0.98 (98%) |
| Reason | The reporter provides a version boundary: 4.156.0 and 4.156.2 publish successfully, whereas 4.157.0 fails, and identifies the newly present UnmanagedCallConv metadata as the relevant difference. |
| Worked in version | 4.156.2 |
| Broke in version | 4.157.0 |

### Fix Status

| Field | Value |
|-------|-------|
| Likely fixed | False |
| Confidence | 0.94 (94%) |
| Reason | An open PR proposes the targeted fix, but no merged or released fix is identified in the issue evidence. |
| Related PRs | #5963 |
| Related commits | — |
| Fixed in version | — |

## Analysis

### Technical Summary

The source generator unconditionally emits UnmanagedCallConv(CallConvs = Cdecl) beside LibraryImport declarations. The issue's failure signature is the known Mono AOT assertion triggered by that metadata in the released .NET 11.0.0 WASM tooling, so SkiaSharp 4.157.0 cannot be AOT-published even though its native assets are otherwise selected for net11.0. The issue is actionable through the open PR that removes the incompatible attribute for browser-WASM AOT, or through a runtime servicing update containing the upstream Mono fix.

### Rationale

This is a reproducible regression in the package's build/publish compatibility rather than a usage question: the failure occurs during Mono AOT precompilation, is isolated by the 4.156-to-4.157 version boundary, and affects both Linux and Windows cross-AOT paths. The generator location is direct evidence, while the WASM asset targets and package documentation provide context that the platform is statically linked and net11.0 uses the Emscripten 6.0.2 asset line. The open PR makes ready-to-fix the most useful disposition, with high severity because AOT publishing is blocked for the affected toolchain.

### Key Signals

- "Reverting to 4.156.0 publishes fine; 4.157.0 aborts during SkiaSharp.dll AOT precompilation." — **issue body** (Strong regression boundary and complete reproduction signal.)
- "The generator writes [UnmanagedCallConv (CallConvs = new[] { typeof (CallConvCdecl) })] immediately after each [LibraryImport]." — **utils/SkiaSharpGenerator/Generate/Generator.cs:632-635** (Direct source path for the metadata change implicated by the report.)
- "The net11.0 WASM targets select the 6.0.2 native assets and require net9.0 or later." — **binding/IncludeNativeAssets.SkiaSharp.targets:77-116** (Confirms the reported target is an intentionally supported WASM packaging path, not an unsupported TFM.)
- "The issue links an open PR to strip UnmanagedCallConv for browser-WASM AOT." — **issue metadata** (A focused fix path exists, but it is not yet shipped.)

### Code Investigation

| File | Lines | Relevance | Finding |
|------|-------|-----------|---------|
| `utils/SkiaSharpGenerator/Generate/Generator.cs` | 632-635 | direct | When USE_LIBRARY_IMPORT is enabled, the generator emits LibraryImport followed unconditionally by UnmanagedCallConv with CallConvCdecl for each generated native binding. |
| `binding/SkiaSharp/Generated/SkiaApi_include_c_sk_general_h.generated.cs` | 19-20 | direct | Generated SkiaSharp interop methods use LibraryImport and the generated UnmanagedCallConv attribute, matching the metadata implicated in the AOT failure. |
| `binding/IncludeNativeAssets.SkiaSharp.targets` | 77-116 | related | The WASM packaging targets explicitly support Blazor/WebAssembly, select the 6.0.2 assets for net11.0, and reject only TFMs below net9.0. |
| `tests/Tests/ApiTests.cs` | 78-101 | related | The existing API test requires every LibraryImport method to carry the Cdecl UnmanagedCallConv attribute, so a WASM-specific generator change would need corresponding test coverage or conditional expectations. |
| `documentation/dev/packages.md` | 105-112 | context | Documentation describes WebAssembly as static linking and identifies the net11.0 Emscripten 6.0.2 asset line; it does not document the reported AOT limitation. |

**Error fingerprint:** `mono-aot-sgen-alloc-409-UnmanagedCallConv-browser-wasm`

### Workarounds

- Pin SkiaSharp and its related packages to the 4.156.0 or 4.156.2 line until the fix is released.
- Install a .NET 11 servicing SDK/WASM runtime containing the upstream Mono AOT fix, when available, and keep the WASM workload/runtime packs aligned.

### Next Questions

- Does the proposed attribute removal preserve the required Cdecl behavior on non-WASM LibraryImport targets?
- Should the release notes explicitly document the minimum .NET 11 servicing level for browser-WASM AOT?

### Resolution Proposals

**Hypothesis:** Mono AOT in the released .NET 11.0.0 WASM tooling aborts when precompiling SkiaSharp's generated LibraryImport methods carrying UnmanagedCallConv(CallConvCdecl), introduced in the 4.157.0 binding output.

1. **Strip UnmanagedCallConv for browser-WASM AOT** — fix, confidence 0.91 (91%), cost/s, validated=untested
   - Complete and merge the focused PR that removes or conditionally suppresses the incompatible UnmanagedCallConv metadata for the browser-WASM AOT path while preserving calling-convention correctness on runtimes that require it.
2. **Use a serviced .NET 11 WASM runtime** — workaround, confidence 0.86 (86%), cost/xs, validated=untested
   - Use a .NET 11 servicing SDK and matching wasm-tools/runtime packs containing the upstream Mono AOT fix; this avoids the runtime assertion without changing the SkiaSharp package.
3. **Pin the 4.156 package line** — workaround, confidence 0.98 (98%), cost/xs, validated=untested
   - Temporarily pin SkiaSharp and companion packages to 4.156.2, which the report identifies as publishing successfully with the affected AOT toolchain.

**Recommended proposal:** Strip UnmanagedCallConv for browser-WASM AOT

**Why:** The open PR directly addresses the newly introduced metadata and restores compatibility for users who cannot immediately move to a serviced runtime; the package fix should be verified against both WASM AOT and existing Cdecl API tests.

## Recommendations

### Actionability

| Field | Value |
|-------|-------|
| Suggested action | ready-to-fix |
| Confidence | 0.91 (91%) |
| Reason | The regression boundary, triggering generated metadata, affected toolchain, and a focused open fix PR are all identified; only implementation validation and release remain. |
| Suggested repro platform | linux |

### Automatable Actions

| Type | Risk | Confidence | Description | Details |
|------|------|------------|-------------|---------|
| update-labels | low | 0.98 (98%) | Apply the classified type, area, platform, tenet, and triage labels. | labels=type/bug, area/Build, os/WASM, tenet/compatibility, tenet/reliability, triage/triaged |
| link-related | low | 0.94 (94%) | Track the open focused fix PR for the generated UnmanagedCallConv metadata. | linkedIssue=#5963 |

<details>
<summary>Raw JSON</summary>

```json
{
  "meta": {
    "schemaVersion": "1.0",
    "number": 5840,
    "repo": "mono/SkiaSharp",
    "analyzedAt": "2026-12-03T04:30:00Z"
  },
  "summary": "Publishing a net11.0 browser-WASM application with SkiaSharp 4.157.0 and RunAOTCompilation=true aborts in the Mono AOT compiler, while SkiaSharp 4.156.0 and 4.156.2 publish successfully.",
  "classification": {
    "type": {
      "value": "type/bug",
      "confidence": 0.99
    },
    "area": {
      "value": "area/Build",
      "confidence": 0.87
    },
    "platforms": [
      "os/WASM"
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
      "errorType": "build-error",
      "errorMessage": "Mono AOT assertion at mono/sgen/sgen-alloc.c:409; precompiling SkiaSharp.dll exits with code 134.",
      "stackTrace": "Mono Ahead of Time compiler: Assertion at mono/sgen/sgen-alloc.c:409, condition `*p == NULL' not met; Aborted (core dumped); AOT of image SkiaSharp.dll failed.",
      "reproQuality": "complete",
      "targetFrameworks": [
        "net11.0"
      ]
    },
    "reproEvidence": {
      "stepsToReproduce": [
        "Use .NET SDK 11.0.100 with the wasm-tools workload.",
        "Create a net11.0 browser-WASM project using Microsoft.NET.Sdk.BlazorWebAssembly and reference SkiaSharp 4.157.0.",
        "Set RunAOTCompilation=true and run dotnet publish -c Release.",
        "Observe the Mono AOT abort while precompiling SkiaSharp.dll; repeat with 4.156.0 or 4.156.2 to observe a successful publish."
      ],
      "environmentDetails": "Reproduced with .NET SDK 11.0.100 and Microsoft.NET.Runtime.WebAssembly.Sdk 11.0.0 on Linux x64 and Windows x64; the report also notes the same error on .NET 11.0 with x86.",
      "relatedIssues": [],
      "repoLinks": [
        {
          "url": "https://github.com/dotnet/runtime/issues/136351",
          "description": "Upstream Mono AOT assertion involving P/Invoke methods annotated with UnmanagedCallConv."
        },
        {
          "url": "https://github.com/dotnet/runtime/issues/136627",
          "description": "Upstream servicing fix reported by the issue for the Mono AOT bug."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/pull/5963",
          "description": "Open SkiaSharp pull request to strip UnmanagedCallConv for browser-WASM AOT compatibility."
        }
      ]
    },
    "versionAnalysis": {
      "mentionedVersions": [
        "4.157.0",
        "4.156.0",
        "4.156.2",
        ".NET SDK 11.0.100",
        "Microsoft.NET.Runtime.WebAssembly.Sdk 11.0.0"
      ],
      "workedIn": "4.156.0 / 4.156.2",
      "brokeIn": "4.157.0",
      "currentRelevance": "likely",
      "relevanceReason": "The current generator still emits UnmanagedCallConv on LibraryImport methods, and the issue has an open fix PR rather than a shipped fix."
    },
    "regression": {
      "isRegression": true,
      "confidence": 0.98,
      "reason": "The reporter provides a version boundary: 4.156.0 and 4.156.2 publish successfully, whereas 4.157.0 fails, and identifies the newly present UnmanagedCallConv metadata as the relevant difference.",
      "workedInVersion": "4.156.2",
      "brokeInVersion": "4.157.0"
    },
    "fixStatus": {
      "likelyFixed": false,
      "confidence": 0.94,
      "reason": "An open PR proposes the targeted fix, but no merged or released fix is identified in the issue evidence.",
      "relatedPRs": [
        5963
      ]
    }
  },
  "analysis": {
    "summary": "The source generator unconditionally emits UnmanagedCallConv(CallConvs = Cdecl) beside LibraryImport declarations. The issue's failure signature is the known Mono AOT assertion triggered by that metadata in the released .NET 11.0.0 WASM tooling, so SkiaSharp 4.157.0 cannot be AOT-published even though its native assets are otherwise selected for net11.0. The issue is actionable through the open PR that removes the incompatible attribute for browser-WASM AOT, or through a runtime servicing update containing the upstream Mono fix.",
    "rationale": "This is a reproducible regression in the package's build/publish compatibility rather than a usage question: the failure occurs during Mono AOT precompilation, is isolated by the 4.156-to-4.157 version boundary, and affects both Linux and Windows cross-AOT paths. The generator location is direct evidence, while the WASM asset targets and package documentation provide context that the platform is statically linked and net11.0 uses the Emscripten 6.0.2 asset line. The open PR makes ready-to-fix the most useful disposition, with high severity because AOT publishing is blocked for the affected toolchain.",
    "keySignals": [
      {
        "text": "Reverting to 4.156.0 publishes fine; 4.157.0 aborts during SkiaSharp.dll AOT precompilation.",
        "source": "issue body",
        "interpretation": "Strong regression boundary and complete reproduction signal."
      },
      {
        "text": "The generator writes [UnmanagedCallConv (CallConvs = new[] { typeof (CallConvCdecl) })] immediately after each [LibraryImport].",
        "source": "utils/SkiaSharpGenerator/Generate/Generator.cs:632-635",
        "interpretation": "Direct source path for the metadata change implicated by the report."
      },
      {
        "text": "The net11.0 WASM targets select the 6.0.2 native assets and require net9.0 or later.",
        "source": "binding/IncludeNativeAssets.SkiaSharp.targets:77-116",
        "interpretation": "Confirms the reported target is an intentionally supported WASM packaging path, not an unsupported TFM."
      },
      {
        "text": "The issue links an open PR to strip UnmanagedCallConv for browser-WASM AOT.",
        "source": "issue metadata",
        "interpretation": "A focused fix path exists, but it is not yet shipped."
      }
    ],
    "codeInvestigation": [
      {
        "file": "utils/SkiaSharpGenerator/Generate/Generator.cs",
        "lines": "632-635",
        "finding": "When USE_LIBRARY_IMPORT is enabled, the generator emits LibraryImport followed unconditionally by UnmanagedCallConv with CallConvCdecl for each generated native binding.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp/Generated/SkiaApi_include_c_sk_general_h.generated.cs",
        "lines": "19-20",
        "finding": "Generated SkiaSharp interop methods use LibraryImport and the generated UnmanagedCallConv attribute, matching the metadata implicated in the AOT failure.",
        "relevance": "direct"
      },
      {
        "file": "binding/IncludeNativeAssets.SkiaSharp.targets",
        "lines": "77-116",
        "finding": "The WASM packaging targets explicitly support Blazor/WebAssembly, select the 6.0.2 assets for net11.0, and reject only TFMs below net9.0.",
        "relevance": "related"
      },
      {
        "file": "tests/Tests/ApiTests.cs",
        "lines": "78-101",
        "finding": "The existing API test requires every LibraryImport method to carry the Cdecl UnmanagedCallConv attribute, so a WASM-specific generator change would need corresponding test coverage or conditional expectations.",
        "relevance": "related"
      },
      {
        "file": "documentation/dev/packages.md",
        "lines": "105-112",
        "finding": "Documentation describes WebAssembly as static linking and identifies the net11.0 Emscripten 6.0.2 asset line; it does not document the reported AOT limitation.",
        "relevance": "context"
      }
    ],
    "workarounds": [
      "Pin SkiaSharp and its related packages to the 4.156.0 or 4.156.2 line until the fix is released.",
      "Install a .NET 11 servicing SDK/WASM runtime containing the upstream Mono AOT fix, when available, and keep the WASM workload/runtime packs aligned."
    ],
    "nextQuestions": [
      "Does the proposed attribute removal preserve the required Cdecl behavior on non-WASM LibraryImport targets?",
      "Should the release notes explicitly document the minimum .NET 11 servicing level for browser-WASM AOT?"
    ],
    "errorFingerprint": "mono-aot-sgen-alloc-409-UnmanagedCallConv-browser-wasm",
    "resolution": {
      "hypothesis": "Mono AOT in the released .NET 11.0.0 WASM tooling aborts when precompiling SkiaSharp's generated LibraryImport methods carrying UnmanagedCallConv(CallConvCdecl), introduced in the 4.157.0 binding output.",
      "proposals": [
        {
          "title": "Strip UnmanagedCallConv for browser-WASM AOT",
          "description": "Complete and merge the focused PR that removes or conditionally suppresses the incompatible UnmanagedCallConv metadata for the browser-WASM AOT path while preserving calling-convention correctness on runtimes that require it.",
          "category": "fix",
          "validated": "untested",
          "confidence": 0.91,
          "effort": "cost/s"
        },
        {
          "title": "Use a serviced .NET 11 WASM runtime",
          "description": "Use a .NET 11 servicing SDK and matching wasm-tools/runtime packs containing the upstream Mono AOT fix; this avoids the runtime assertion without changing the SkiaSharp package.",
          "category": "workaround",
          "validated": "untested",
          "confidence": 0.86,
          "effort": "cost/xs"
        },
        {
          "title": "Pin the 4.156 package line",
          "description": "Temporarily pin SkiaSharp and companion packages to 4.156.2, which the report identifies as publishing successfully with the affected AOT toolchain.",
          "category": "workaround",
          "validated": "untested",
          "confidence": 0.98,
          "effort": "cost/xs"
        }
      ],
      "recommendedProposal": "Strip UnmanagedCallConv for browser-WASM AOT",
      "recommendedReason": "The open PR directly addresses the newly introduced metadata and restores compatibility for users who cannot immediately move to a serviced runtime; the package fix should be verified against both WASM AOT and existing Cdecl API tests."
    }
  },
  "output": {
    "actionability": {
      "suggestedAction": "ready-to-fix",
      "confidence": 0.91,
      "reason": "The regression boundary, triggering generated metadata, affected toolchain, and a focused open fix PR are all identified; only implementation validation and release remain.",
      "suggestedReproPlatform": "linux"
    },
    "actions": [
      {
        "type": "update-labels",
        "description": "Apply the classified type, area, platform, tenet, and triage labels.",
        "risk": "low",
        "confidence": 0.98,
        "labels": [
          "type/bug",
          "area/Build",
          "os/WASM",
          "tenet/compatibility",
          "tenet/reliability",
          "triage/triaged"
        ]
      },
      {
        "type": "link-related",
        "description": "Track the open focused fix PR for the generated UnmanagedCallConv metadata.",
        "risk": "low",
        "confidence": 0.94,
        "linkedIssue": 5963
      }
    ]
  }
}
```

</details>
