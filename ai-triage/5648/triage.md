# Issue Triage Report — #5648

| Field | Value |
|-------|-------|
| Repository | mono/SkiaSharp |
| Analyzed | 2026-11-11T04:18:42Z |
| Type | type/bug (0.99 (99%)) |
| Area | area/libSkiaSharp.native (0.98 (98%)) |
| Suggested action | ready-to-fix (0.97 (97%)) |

**Issue Summary:** The iOS and tvOS NativeAssets device frameworks in SkiaSharp 4.153.1, 4.155.0, and a 4.158.0 preview contain an x86_64 simulator slice and simulator Info.plist, causing Apple App Store validation failures when consumers embed the frameworks unchanged.

**Analysis:** The native build scripts intentionally copy the x86_64 simulator archive into each device archive directory before calling CreateFatFramework. CreateFatFramework copies the first framework directory, including its Info.plist, and lipo-merges every binary it finds, so the resulting device package can inherit simulator metadata and contain a simulator architecture. The same pattern exists for libSkiaSharp and libHarfBuzzSharp on both iOS and tvOS.

**Recommendations:** **ready-to-fix** — The current scripts confirm the reported root cause and an open, directly linked PR provides a focused fix path.

---

## Classification

| Field | Value |
|-------|-------|
| Type | type/bug |
| Area | area/libSkiaSharp.native |
| Platforms | os/iOS, os/tvOS |
| Backends | — |
| Tenets | tenet/compatibility, tenet/reliability |
| Perf | — |
| Partner | — |

## Evidence

### Reproduction

1. Extract SkiaSharp.NativeAssets.iOS or SkiaSharp.NativeAssets.tvOS 4.155.0 or the cited 4.158.0 preview package.
2. Run lipo -archs on the device framework binary and observe x86_64 alongside arm64.
3. Inspect the framework Info.plist and observe iPhoneSimulator or AppleTVSimulator platform metadata.
4. Embed the unchanged framework in an Apple device application and submit it for App Store validation, which can reject the unsupported simulator architecture.

**Environment:** iOS and tvOS device frameworks; Unity 6000.3 with Xcode 27.2; also affects direct Xcode consumers. The reported packages are SkiaSharp.NativeAssets.iOS 4.153.1, 4.155.0, and 4.158.0-preview.1.26556.2, plus HarfBuzzSharp.NativeAssets.iOS 14.4.0.

**Related issues:** #2468, #3555, #5195

**Repository links:**
- https://github.com/mono/SkiaSharp/pull/2468 — Introduced the iOS device/simulator framework split whose device output is now polluted by an explicitly copied simulator archive.
- https://github.com/mono/SkiaSharp/issues/3555 — Previously fixed tvOS device/simulator output split; the current script still explicitly copies the simulator x86_64 archive into the device directory.
- https://github.com/mono/SkiaSharp/issues/5195 — Prior report confirming that an unthinned iOS framework can cause App Store validation errors.
- https://github.com/mono/SkiaSharp/pull/5649 — Open PR linked by the issue that proposes building Apple device frameworks from the device archive only.

**Code snippets:**

```csharp
lipo -archs libSkiaSharp
```

```csharp
vtool -arch x86_64 -show-build libSkiaSharp | grep platform
```

```csharp
plutil -extract CFBundleSupportedPlatforms json -o - Info.plist
```

### Bug Signals

| Field | Value |
|-------|-------|
| Severity | high |
| Regression claimed | False |
| Error type | platform-specific |
| Error message | ITMS-90087: embedded framework contains unsupported x86_64 architecture |
| Repro quality | complete |
| Target frameworks | — |

### Version Analysis

| Field | Value |
|-------|-------|
| Mentioned versions | 4.153.1, 4.155.0, 4.158.0-preview.1.26556.2, 14.4.0 |
| Worked in | — |
| Broke in | — |
| Current relevance | likely |
| Relevance reason | The current iOS and tvOS build scripts still copy the simulator x86_64 archive into the device output before assembling the framework. |

### Fix Status

| Field | Value |
|-------|-------|
| Likely fixed | False |
| Confidence | 0.99 (99%) |
| Reason | A directly linked PR (#5649) is open, but no merged or released fix is evidenced. |
| Related PRs | — |
| Related commits | — |
| Fixed in version | — |

## Analysis

### Technical Summary

The native build scripts intentionally copy the x86_64 simulator archive into each device archive directory before calling CreateFatFramework. CreateFatFramework copies the first framework directory, including its Info.plist, and lipo-merges every binary it finds, so the resulting device package can inherit simulator metadata and contain a simulator architecture. The same pattern exists for libSkiaSharp and libHarfBuzzSharp on both iOS and tvOS.

### Rationale

This is a high-impact native packaging defect rather than an application usage problem: the supplied inspection commands identify invalid device-framework contents, current build scripts directly create the mixed inputs, and affected consumers can receive an App Store rejection. The precise root cause and a directly linked open remediation PR make the issue ready to fix.

### Key Signals

- "The device frameworks contain an x86_64 iOS or tvOS simulator slice and a simulator Info.plist." — **issue body** (The packaged framework has incompatible device metadata and architecture for consumers that do not thin it.)
- "App Store Connect rejects the embedded framework with ITMS-90087 when the framework is embedded as-is." — **issue body and linked issue #5195** (The defect blocks distribution for affected consumers.)
- "Build Apple device frameworks from the device archive only" — **linked open PR #5649** (A focused remediation is already proposed but has not shipped.)

### Code Investigation

| File | Lines | Relevance | Finding |
|------|-------|-----------|---------|
| `native/ios/build.cake` | 15-23, 80-88 | direct | Both libSkiaSharp and libHarfBuzzSharp copy the iphonesimulator x86_64 archive into the ios device output before CreateFatFramework is invoked. |
| `native/tvos/build.cake` | 15-23, 69-77 | direct | Both tvOS libraries copy the appletvsimulator x86_64 archive into the tvos device output before CreateFatFramework is invoked. |
| `scripts/infra/native/apple/xcode.cake` | 95-106 | direct | CreateFatFramework copies the first framework directory, including metadata, then lipo-merges all framework binaries discovered under the archive directory. |

**Error fingerprint:** `apple-device-framework-simulator-x86_64-and-infoplist`

### Workarounds

- For .NET iOS and tvOS applications, set an explicit device RuntimeIdentifier so the .NET SDK can thin the embedded framework; this does not protect Unity or direct Xcode consumers that embed the framework unchanged.
- Use an updated NativeAssets package once the open fix is merged and released; this is the durable workaround for consumers that cannot rely on downstream thinning.

### Next Questions

- Verify that PR #5649 removes simulator archives from every iOS and tvOS device framework input, including HarfBuzzSharp.
- Verify generated packages with lipo and plutil for device-only architectures and device Info.plist metadata before release.

### Resolution Proposals

**Hypothesis:** Device archive directories are contaminated with simulator archives before CreateFatFramework enumerates and merges their contents.

1. **Build device frameworks from device archives only** — fix, confidence 0.98 (98%), cost/xs, validated=untested
   - Remove the explicit simulator-archive copies into ios and tvos device output directories for both native libraries, preserving simulator archives only in iossimulator and tvossimulator output directories. Verify package contents after the change.
2. **Use explicit .NET device runtime identifiers until release** — workaround, confidence 0.85 (85%), cost/xs, validated=untested
   - For affected .NET application builds, configure an explicit device RuntimeIdentifier so the SDK's framework-thinning path is used. This cannot remedy consumers that bundle the framework unchanged.

**Recommended proposal:** Build device frameworks from device archives only

**Why:** It eliminates the invalid architecture and metadata at their packaging source and matches the focused open fix PR.

## Recommendations

### Actionability

| Field | Value |
|-------|-------|
| Suggested action | ready-to-fix |
| Confidence | 0.97 (97%) |
| Reason | The current scripts confirm the reported root cause and an open, directly linked PR provides a focused fix path. |
| Suggested repro platform | macos |

### Automatable Actions

| Type | Risk | Confidence | Description | Details |
|------|------|------------|-------------|---------|
| update-labels | low | 0.99 (99%) | Apply the bug, native asset, iOS, tvOS, compatibility, and reliability labels. | labels=type/bug, area/libSkiaSharp.native, os/iOS, os/tvOS, tenet/compatibility, tenet/reliability |
| link-related | low | 0.92 (92%) | Link the previous iOS native-binary packaging report. | linkedIssue=#5195 |
| link-related | low | 0.88 (88%) | Link the prior tvOS device/simulator framework split fix. | linkedIssue=#3555 |

<details>
<summary>Raw JSON</summary>

```json
{
  "meta": {
    "schemaVersion": "1.0",
    "number": 5648,
    "repo": "mono/SkiaSharp",
    "analyzedAt": "2026-11-11T04:18:42Z",
    "currentLabels": []
  },
  "summary": "The iOS and tvOS NativeAssets device frameworks in SkiaSharp 4.153.1, 4.155.0, and a 4.158.0 preview contain an x86_64 simulator slice and simulator Info.plist, causing Apple App Store validation failures when consumers embed the frameworks unchanged.",
  "classification": {
    "type": {
      "value": "type/bug",
      "confidence": 0.99
    },
    "area": {
      "value": "area/libSkiaSharp.native",
      "confidence": 0.98
    },
    "platforms": [
      "os/iOS",
      "os/tvOS"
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
      "errorType": "platform-specific",
      "errorMessage": "ITMS-90087: embedded framework contains unsupported x86_64 architecture",
      "reproQuality": "complete"
    },
    "reproEvidence": {
      "stepsToReproduce": [
        "Extract SkiaSharp.NativeAssets.iOS or SkiaSharp.NativeAssets.tvOS 4.155.0 or the cited 4.158.0 preview package.",
        "Run lipo -archs on the device framework binary and observe x86_64 alongside arm64.",
        "Inspect the framework Info.plist and observe iPhoneSimulator or AppleTVSimulator platform metadata.",
        "Embed the unchanged framework in an Apple device application and submit it for App Store validation, which can reject the unsupported simulator architecture."
      ],
      "codeSnippets": [
        "lipo -archs libSkiaSharp",
        "vtool -arch x86_64 -show-build libSkiaSharp | grep platform",
        "plutil -extract CFBundleSupportedPlatforms json -o - Info.plist"
      ],
      "environmentDetails": "iOS and tvOS device frameworks; Unity 6000.3 with Xcode 27.2; also affects direct Xcode consumers. The reported packages are SkiaSharp.NativeAssets.iOS 4.153.1, 4.155.0, and 4.158.0-preview.1.26556.2, plus HarfBuzzSharp.NativeAssets.iOS 14.4.0.",
      "relatedIssues": [
        2468,
        3555,
        5195
      ],
      "repoLinks": [
        {
          "url": "https://github.com/mono/SkiaSharp/pull/2468",
          "description": "Introduced the iOS device/simulator framework split whose device output is now polluted by an explicitly copied simulator archive."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/3555",
          "description": "Previously fixed tvOS device/simulator output split; the current script still explicitly copies the simulator x86_64 archive into the device directory."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/issues/5195",
          "description": "Prior report confirming that an unthinned iOS framework can cause App Store validation errors."
        },
        {
          "url": "https://github.com/mono/SkiaSharp/pull/5649",
          "description": "Open PR linked by the issue that proposes building Apple device frameworks from the device archive only."
        }
      ]
    },
    "versionAnalysis": {
      "mentionedVersions": [
        "4.153.1",
        "4.155.0",
        "4.158.0-preview.1.26556.2",
        "14.4.0"
      ],
      "currentRelevance": "likely",
      "relevanceReason": "The current iOS and tvOS build scripts still copy the simulator x86_64 archive into the device output before assembling the framework."
    },
    "fixStatus": {
      "likelyFixed": false,
      "confidence": 0.99,
      "reason": "A directly linked PR (#5649) is open, but no merged or released fix is evidenced."
    }
  },
  "analysis": {
    "summary": "The native build scripts intentionally copy the x86_64 simulator archive into each device archive directory before calling CreateFatFramework. CreateFatFramework copies the first framework directory, including its Info.plist, and lipo-merges every binary it finds, so the resulting device package can inherit simulator metadata and contain a simulator architecture. The same pattern exists for libSkiaSharp and libHarfBuzzSharp on both iOS and tvOS.",
    "rationale": "This is a high-impact native packaging defect rather than an application usage problem: the supplied inspection commands identify invalid device-framework contents, current build scripts directly create the mixed inputs, and affected consumers can receive an App Store rejection. The precise root cause and a directly linked open remediation PR make the issue ready to fix.",
    "keySignals": [
      {
        "text": "The device frameworks contain an x86_64 iOS or tvOS simulator slice and a simulator Info.plist.",
        "source": "issue body",
        "interpretation": "The packaged framework has incompatible device metadata and architecture for consumers that do not thin it."
      },
      {
        "text": "App Store Connect rejects the embedded framework with ITMS-90087 when the framework is embedded as-is.",
        "source": "issue body and linked issue #5195",
        "interpretation": "The defect blocks distribution for affected consumers."
      },
      {
        "text": "Build Apple device frameworks from the device archive only",
        "source": "linked open PR #5649",
        "interpretation": "A focused remediation is already proposed but has not shipped."
      }
    ],
    "codeInvestigation": [
      {
        "file": "native/ios/build.cake",
        "lines": "15-23, 80-88",
        "finding": "Both libSkiaSharp and libHarfBuzzSharp copy the iphonesimulator x86_64 archive into the ios device output before CreateFatFramework is invoked.",
        "relevance": "direct"
      },
      {
        "file": "native/tvos/build.cake",
        "lines": "15-23, 69-77",
        "finding": "Both tvOS libraries copy the appletvsimulator x86_64 archive into the tvos device output before CreateFatFramework is invoked.",
        "relevance": "direct"
      },
      {
        "file": "scripts/infra/native/apple/xcode.cake",
        "lines": "95-106",
        "finding": "CreateFatFramework copies the first framework directory, including metadata, then lipo-merges all framework binaries discovered under the archive directory.",
        "relevance": "direct"
      }
    ],
    "errorFingerprint": "apple-device-framework-simulator-x86_64-and-infoplist",
    "workarounds": [
      "For .NET iOS and tvOS applications, set an explicit device RuntimeIdentifier so the .NET SDK can thin the embedded framework; this does not protect Unity or direct Xcode consumers that embed the framework unchanged.",
      "Use an updated NativeAssets package once the open fix is merged and released; this is the durable workaround for consumers that cannot rely on downstream thinning."
    ],
    "nextQuestions": [
      "Verify that PR #5649 removes simulator archives from every iOS and tvOS device framework input, including HarfBuzzSharp.",
      "Verify generated packages with lipo and plutil for device-only architectures and device Info.plist metadata before release."
    ],
    "resolution": {
      "hypothesis": "Device archive directories are contaminated with simulator archives before CreateFatFramework enumerates and merges their contents.",
      "proposals": [
        {
          "title": "Build device frameworks from device archives only",
          "description": "Remove the explicit simulator-archive copies into ios and tvos device output directories for both native libraries, preserving simulator archives only in iossimulator and tvossimulator output directories. Verify package contents after the change.",
          "category": "fix",
          "validated": "untested",
          "confidence": 0.98,
          "effort": "cost/xs"
        },
        {
          "title": "Use explicit .NET device runtime identifiers until release",
          "description": "For affected .NET application builds, configure an explicit device RuntimeIdentifier so the SDK's framework-thinning path is used. This cannot remedy consumers that bundle the framework unchanged.",
          "category": "workaround",
          "validated": "untested",
          "confidence": 0.85,
          "effort": "cost/xs"
        }
      ],
      "recommendedProposal": "Build device frameworks from device archives only",
      "recommendedReason": "It eliminates the invalid architecture and metadata at their packaging source and matches the focused open fix PR."
    }
  },
  "output": {
    "actionability": {
      "suggestedAction": "ready-to-fix",
      "confidence": 0.97,
      "reason": "The current scripts confirm the reported root cause and an open, directly linked PR provides a focused fix path.",
      "suggestedReproPlatform": "macos"
    },
    "actions": [
      {
        "type": "update-labels",
        "description": "Apply the bug, native asset, iOS, tvOS, compatibility, and reliability labels.",
        "risk": "low",
        "confidence": 0.99,
        "labels": [
          "type/bug",
          "area/libSkiaSharp.native",
          "os/iOS",
          "os/tvOS",
          "tenet/compatibility",
          "tenet/reliability"
        ]
      },
      {
        "type": "link-related",
        "description": "Link the previous iOS native-binary packaging report.",
        "risk": "low",
        "confidence": 0.92,
        "linkedIssue": 5195
      },
      {
        "type": "link-related",
        "description": "Link the prior tvOS device/simulator framework split fix.",
        "risk": "low",
        "confidence": 0.88,
        "linkedIssue": 3555
      }
    ]
  }
}
```

</details>
