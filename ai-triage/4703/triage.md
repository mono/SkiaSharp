# Issue Triage Report — #4703

| Field | Value |
|-------|-------|
| Repository | mono/SkiaSharp |
| Analyzed | 2026-11-30T04:20:59Z |
| Type | type/feature-request (0.96 (96%)) |
| Area | area/Build (0.91 (91%)) |
| Suggested action | needs-investigation (0.86 (86%)) |

**Issue Summary:** The reporter asks why SkiaSharp does not automatically reference its Linux, NanoServer, UWP, and WebAssembly NativeAssets packages, after a Blazor WebAssembly application built without an explicit WebAssembly native-assets reference but failed during startup with a SkiaSharp type-initialization exception.

**Analysis:** The core package deliberately does not include every NativeAssets variant. Its project file conditionally references assets for Android, iOS, Mac Catalyst, macOS, Tizen, tvOS, and Win32, but not Linux or WebAssembly. Linux has multiple mutually exclusive deployment choices, including fontconfig and NoDependencies variants, so the application must choose the correct package. WebAssembly is different again: its static .a libraries and MSBuild targets are passed to the Emscripten linker at application build time, rather than loaded as a runtime native library. The repository documentation states that Linux and WebAssembly assets must be added manually, while the Blazor views project already references the WebAssembly assets transitively.

**Recommendations:** **needs-investigation** — The package behavior is intentional and documented, but the reporter identifies a real usability gap and a plausible opportunity for clearer diagnostics or safe conditional WebAssembly dependency handling.

---

## Classification

| Field | Value |
|-------|-------|
| Type | type/feature-request |
| Area | area/Build |
| Platforms | os/Linux, os/WASM, os/Windows-Nano-Server, os/Windows-Universal-UWP |
| Backends | — |
| Tenets | tenet/compatibility, tenet/reliability |
| Perf | — |
| Partner | — |
| Current labels | type/feature-request |

## Evidence

### Reproduction

**Environment:** The issue references a .NET WebAssembly application and dotnet/runtime#131874. The reported startup log contains ManagedError: AggregateException_ctor_DefaultMessage (TypeInitialization_Type, SkiaSharp.SkiaApi).

**Related issues:** #3422, #1194, #2746

**Repository links:**
- https://github.com/dotnet/runtime/issues/131874 — Runtime issue cited by the reporter as the original WebAssembly context.
- https://github.com/mono/SkiaSharp/issues/3422 — Related Blazor WebAssembly startup/load failures; comments document explicit WebAssembly NativeAssets references and SDK/workload configuration as mitigations.
- https://github.com/mono/SkiaSharp/issues/2746 — Related UWP support request, now addressed by the modern UWP support work.

## Analysis

### Technical Summary

The core package deliberately does not include every NativeAssets variant. Its project file conditionally references assets for Android, iOS, Mac Catalyst, macOS, Tizen, tvOS, and Win32, but not Linux or WebAssembly. Linux has multiple mutually exclusive deployment choices, including fontconfig and NoDependencies variants, so the application must choose the correct package. WebAssembly is different again: its static .a libraries and MSBuild targets are passed to the Emscripten linker at application build time, rather than loaded as a runtime native library. The repository documentation states that Linux and WebAssembly assets must be added manually, while the Blazor views project already references the WebAssembly assets transitively.

### Rationale

This is a request to change package dependency and build integration behavior, not a defect in a SkiaSharp API. The requested all-target dependency would be unsafe or ineffective because native assets are selected by application target/RID and Linux has alternative packages, while WebAssembly requires SDK/linker integration. The issue remains a valid compatibility/usability enhancement because a direct SkiaSharp consumer can receive an opaque startup failure when the application omits the required WebAssembly package or workload configuration.

### Key Signals

- "The question: Why are these packages not dependencies of SkiaSharp?" — **issue body** (The primary request is a package/dependency design enhancement.)
- "WebAssembly uses static linking, not P/Invoke; the .a files are linked into dotnet.wasm at build time." — **documentation/dev/packages.md** (The WebAssembly package cannot be treated like an ordinary runtime native dependency.)
- "For Linux, WebAssembly, NanoServer, and WinUI you must add the NativeAssets package manually." — **documentation/dev/packages.md** (The current documented package contract matches the reported missing dependency.)
- "SkiaSharp.Views.Blazor includes a project reference to SkiaSharp.NativeAssets.WebAssembly." — **source/SkiaSharp.Views/SkiaSharp.Views.Blazor/SkiaSharp.Views.Blazor.csproj:43** (The supported Blazor views package already supplies the WebAssembly asset dependency.)
- "An explicit SkiaSharp.NativeAssets.WebAssembly reference resolved the load failure for some reporters in related issue #3422." — **issue #3422 comment** (A direct application reference is a practical workaround, although workload and SDK settings can also affect the result.)

### Code Investigation

| File | Lines | Relevance | Finding |
|------|-------|-----------|---------|
| `binding/SkiaSharp/SkiaSharp.csproj` | 17-25 | direct | The core managed package conditionally references NativeAssets for Android, iOS, Mac Catalyst, macOS, Tizen, tvOS, and Win32, but has no Linux or WebAssembly project reference. |
| `binding/SkiaSharp.NativeAssets.WebAssembly/SkiaSharp.NativeAssets.WebAssembly.csproj` | 6-22 | direct | The WebAssembly package ships static libSkiaSharp .a files and build-transitive MSBuild files rather than a normal runtime library. |
| `binding/SkiaSharp.NativeAssets.WebAssembly/buildTransitive/SkiaSharp.targets` | 4-46 | direct | The WebAssembly targets add NativeFileReference items for Emscripten libraries and enable native WASM compilation only for supported SDK/WebAssembly projects and .NET 9 or later. |
| `source/SkiaSharp.Views/SkiaSharp.Views.Blazor/SkiaSharp.Views.Blazor.csproj` | 40-44 | related | The Blazor views package references SkiaSharp.NativeAssets.WebAssembly, providing the expected transitive dependency for consumers of that views package. |
| `documentation/dev/packages.md` | 87-105 | context | The package guide requires NativeAssets packages in the application project and documents Linux package choice and WebAssembly static-link behavior. |

### Workarounds

- For a direct Blazor WebAssembly consumer, add SkiaSharp.NativeAssets.WebAssembly at the same version as SkiaSharp in the application project, or consume SkiaSharp.Views.Blazor, which includes the WebAssembly asset project.
- For Linux, add the appropriate NativeAssets package directly to the executable project: NativeAssets.Linux when fontconfig/system font enumeration is required, or NativeAssets.Linux.NoDependencies for minimal containers.
- Ensure the WebAssembly workload and supported .NET SDK are installed, and do not disable WasmBuildNative when using the WebAssembly NativeAssets targets.

### Next Questions

- Can the core package expose a clearer build-time error when a direct WebAssembly consumer lacks NativeAssets.WebAssembly, without introducing incompatible transitive assets?
- Should the package README and NuGet dependency metadata make the application-project requirement more prominent for direct WebAssembly and Linux consumers?
- Would conditional WebAssembly dependencies be safe for all supported SDKs and for applications that do not use the Blazor/WebAssembly SDK?

### Resolution Proposals

**Hypothesis:** The startup failure occurs because a direct WebAssembly application did not include the static NativeAssets package/build targets, or because the WebAssembly workload/build configuration prevented those targets from passing libSkiaSharp.a to the linker; the omission from core SkiaSharp is intentional to preserve application-specific target selection.

1. **Improve package diagnostics and documentation** — fix, confidence 0.84 (84%), cost/s, validated=untested
   - Document the application-project requirement and add a clear build-time diagnostic for WebAssembly projects that reference SkiaSharp without the required NativeAssets package, while preserving the current explicit package model.
2. **Evaluate conditional WebAssembly dependency inclusion** — investigation, confidence 0.77 (77%), cost/m, validated=untested
   - Investigate whether the core package can conditionally include WebAssembly NativeAssets only for supported WebAssembly SDK/TFM combinations without affecting non-WebAssembly consumers or linker behavior.

**Recommended proposal:** Improve package diagnostics and documentation

**Why:** It addresses the opaque startup failure without bundling mutually exclusive Linux assets or applying WebAssembly linker targets to unrelated applications; conditional dependency inclusion needs compatibility testing across SDK and TFM combinations first.

## Recommendations

### Actionability

| Field | Value |
|-------|-------|
| Suggested action | needs-investigation |
| Confidence | 0.86 (86%) |
| Reason | The package behavior is intentional and documented, but the reporter identifies a real usability gap and a plausible opportunity for clearer diagnostics or safe conditional WebAssembly dependency handling. |
| Suggested repro platform | linux |

### Automatable Actions

| Type | Risk | Confidence | Description | Details |
|------|------|------------|-------------|---------|
| update-labels | low | 0.95 (95%) | Apply feature-request, build, WebAssembly/Linux/Windows target, compatibility, and reliability labels, then mark the issue triaged. | labels=type/feature-request, area/Build, os/Linux, os/WASM, os/Windows-Nano-Server, os/Windows-Universal-UWP, tenet/compatibility, tenet/reliability, triage/triaged |

<details>
<summary>Raw JSON</summary>

```json
{
  "meta": {
    "schemaVersion": "1.0",
    "number": 4703,
    "repo": "mono/SkiaSharp",
    "analyzedAt": "2026-11-30T04:20:59Z",
    "currentLabels": [
      "type/feature-request"
    ]
  },
  "summary": "The reporter asks why SkiaSharp does not automatically reference its Linux, NanoServer, UWP, and WebAssembly NativeAssets packages, after a Blazor WebAssembly application built without an explicit WebAssembly native-assets reference but failed during startup with a SkiaSharp type-initialization exception.",
  "classification": {
    "type": {
      "value": "type/feature-request",
      "confidence": 0.96
    },
    "area": {
      "value": "area/Build",
      "confidence": 0.91
    },
    "platforms": [
      "os/Linux",
      "os/WASM",
      "os/Windows-Nano-Server",
      "os/Windows-Universal-UWP"
    ],
    "tenets": [
      "tenet/compatibility",
      "tenet/reliability"
    ]
  },
  "evidence": {
    "reproEvidence": {
      "environmentDetails": "The issue references a .NET WebAssembly application and dotnet/runtime#131874. The reported startup log contains ManagedError: AggregateException_ctor_DefaultMessage (TypeInitialization_Type, SkiaSharp.SkiaApi).",
      "relatedIssues": [
        3422,
        1194,
        2746
      ],
      "repoLinks": [
        {
          "url": "https://github.com/dotnet/runtime/issues/131874",
          "description": "Runtime issue cited by the reporter as the original WebAssembly context."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/3422",
          "description": "Related Blazor WebAssembly startup/load failures; comments document explicit WebAssembly NativeAssets references and SDK/workload configuration as mitigations."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/2746",
          "description": "Related UWP support request, now addressed by the modern UWP support work."
        }
      ]
    }
  },
  "analysis": {
    "summary": "The core package deliberately does not include every NativeAssets variant. Its project file conditionally references assets for Android, iOS, Mac Catalyst, macOS, Tizen, tvOS, and Win32, but not Linux or WebAssembly. Linux has multiple mutually exclusive deployment choices, including fontconfig and NoDependencies variants, so the application must choose the correct package. WebAssembly is different again: its static .a libraries and MSBuild targets are passed to the Emscripten linker at application build time, rather than loaded as a runtime native library. The repository documentation states that Linux and WebAssembly assets must be added manually, while the Blazor views project already references the WebAssembly assets transitively.",
    "rationale": "This is a request to change package dependency and build integration behavior, not a defect in a SkiaSharp API. The requested all-target dependency would be unsafe or ineffective because native assets are selected by application target/RID and Linux has alternative packages, while WebAssembly requires SDK/linker integration. The issue remains a valid compatibility/usability enhancement because a direct SkiaSharp consumer can receive an opaque startup failure when the application omits the required WebAssembly package or workload configuration.",
    "keySignals": [
      {
        "text": "The question: Why are these packages not dependencies of SkiaSharp?",
        "source": "issue body",
        "interpretation": "The primary request is a package/dependency design enhancement."
      },
      {
        "text": "WebAssembly uses static linking, not P/Invoke; the .a files are linked into dotnet.wasm at build time.",
        "source": "documentation/dev/packages.md",
        "interpretation": "The WebAssembly package cannot be treated like an ordinary runtime native dependency."
      },
      {
        "text": "For Linux, WebAssembly, NanoServer, and WinUI you must add the NativeAssets package manually.",
        "source": "documentation/dev/packages.md",
        "interpretation": "The current documented package contract matches the reported missing dependency."
      },
      {
        "text": "SkiaSharp.Views.Blazor includes a project reference to SkiaSharp.NativeAssets.WebAssembly.",
        "source": "source/SkiaSharp.Views/SkiaSharp.Views.Blazor/SkiaSharp.Views.Blazor.csproj:43",
        "interpretation": "The supported Blazor views package already supplies the WebAssembly asset dependency."
      },
      {
        "text": "An explicit SkiaSharp.NativeAssets.WebAssembly reference resolved the load failure for some reporters in related issue #3422.",
        "source": "issue #3422 comment",
        "interpretation": "A direct application reference is a practical workaround, although workload and SDK settings can also affect the result."
      }
    ],
    "codeInvestigation": [
      {
        "file": "binding/SkiaSharp/SkiaSharp.csproj",
        "lines": "17-25",
        "finding": "The core managed package conditionally references NativeAssets for Android, iOS, Mac Catalyst, macOS, Tizen, tvOS, and Win32, but has no Linux or WebAssembly project reference.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp.NativeAssets.WebAssembly/SkiaSharp.NativeAssets.WebAssembly.csproj",
        "lines": "6-22",
        "finding": "The WebAssembly package ships static libSkiaSharp .a files and build-transitive MSBuild files rather than a normal runtime library.",
        "relevance": "direct"
      },
      {
        "file": "binding/SkiaSharp.NativeAssets.WebAssembly/buildTransitive/SkiaSharp.targets",
        "lines": "4-46",
        "finding": "The WebAssembly targets add NativeFileReference items for Emscripten libraries and enable native WASM compilation only for supported SDK/WebAssembly projects and .NET 9 or later.",
        "relevance": "direct"
      },
      {
        "file": "source/SkiaSharp.Views/SkiaSharp.Views.Blazor/SkiaSharp.Views.Blazor.csproj",
        "lines": "40-44",
        "finding": "The Blazor views package references SkiaSharp.NativeAssets.WebAssembly, providing the expected transitive dependency for consumers of that views package.",
        "relevance": "related"
      },
      {
        "file": "documentation/dev/packages.md",
        "lines": "87-105",
        "finding": "The package guide requires NativeAssets packages in the application project and documents Linux package choice and WebAssembly static-link behavior.",
        "relevance": "context"
      }
    ],
    "workarounds": [
      "For a direct Blazor WebAssembly consumer, add SkiaSharp.NativeAssets.WebAssembly at the same version as SkiaSharp in the application project, or consume SkiaSharp.Views.Blazor, which includes the WebAssembly asset project.",
      "For Linux, add the appropriate NativeAssets package directly to the executable project: NativeAssets.Linux when fontconfig/system font enumeration is required, or NativeAssets.Linux.NoDependencies for minimal containers.",
      "Ensure the WebAssembly workload and supported .NET SDK are installed, and do not disable WasmBuildNative when using the WebAssembly NativeAssets targets."
    ],
    "nextQuestions": [
      "Can the core package expose a clearer build-time error when a direct WebAssembly consumer lacks NativeAssets.WebAssembly, without introducing incompatible transitive assets?",
      "Should the package README and NuGet dependency metadata make the application-project requirement more prominent for direct WebAssembly and Linux consumers?",
      "Would conditional WebAssembly dependencies be safe for all supported SDKs and for applications that do not use the Blazor/WebAssembly SDK?"
    ],
    "resolution": {
      "hypothesis": "The startup failure occurs because a direct WebAssembly application did not include the static NativeAssets package/build targets, or because the WebAssembly workload/build configuration prevented those targets from passing libSkiaSharp.a to the linker; the omission from core SkiaSharp is intentional to preserve application-specific target selection.",
      "proposals": [
        {
          "title": "Improve package diagnostics and documentation",
          "description": "Document the application-project requirement and add a clear build-time diagnostic for WebAssembly projects that reference SkiaSharp without the required NativeAssets package, while preserving the current explicit package model.",
          "category": "fix",
          "validated": "untested",
          "confidence": 0.84,
          "effort": "cost/s"
        },
        {
          "title": "Evaluate conditional WebAssembly dependency inclusion",
          "description": "Investigate whether the core package can conditionally include WebAssembly NativeAssets only for supported WebAssembly SDK/TFM combinations without affecting non-WebAssembly consumers or linker behavior.",
          "category": "investigation",
          "validated": "untested",
          "confidence": 0.77,
          "effort": "cost/m"
        }
      ],
      "recommendedProposal": "Improve package diagnostics and documentation",
      "recommendedReason": "It addresses the opaque startup failure without bundling mutually exclusive Linux assets or applying WebAssembly linker targets to unrelated applications; conditional dependency inclusion needs compatibility testing across SDK and TFM combinations first."
    }
  },
  "output": {
    "actionability": {
      "suggestedAction": "needs-investigation",
      "confidence": 0.86,
      "reason": "The package behavior is intentional and documented, but the reporter identifies a real usability gap and a plausible opportunity for clearer diagnostics or safe conditional WebAssembly dependency handling.",
      "suggestedReproPlatform": "linux"
    },
    "actions": [
      {
        "type": "update-labels",
        "description": "Apply feature-request, build, WebAssembly/Linux/Windows target, compatibility, and reliability labels, then mark the issue triaged.",
        "risk": "low",
        "confidence": 0.95,
        "labels": [
          "type/feature-request",
          "area/Build",
          "os/Linux",
          "os/WASM",
          "os/Windows-Nano-Server",
          "os/Windows-Universal-UWP",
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
