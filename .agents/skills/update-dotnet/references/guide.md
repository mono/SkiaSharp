# .NET update reference

The detailed reference for the [`update-dotnet`](../SKILL.md) skill: what
changes in a .NET major update, the snippets, and the failure modes seen so far.
SkiaSharp ships full platform support for two .NET majors at a time. A .NET
update moves that window forward one release: the new major becomes current,
the current major becomes previous, and the old previous major is dropped.
The .NET 10 → 11 update ([#5875](https://github.com/dotnet/SkiaSharp/pull/5875))
is the reference example for everything below.

## The version window

All TFMs come from `source/SkiaSharp.Build.props`. Almost every project
derives its frameworks from these properties, so the bump is mostly a
single-file change plus everything that hard-codes a version.

| Property | Meaning | .NET 11 value |
|---|---|---|
| `TFMBase` | Lowest .NET for plain class libraries | `net6.0` |
| `TFMPrevious` | Previous major, all platform TFMs | `net10.0` |
| `TFMCurrent` | Current major, all platform TFMs | `net11.0` |
| `TPV<Platform>Previous` | Platform versions for `TFMPrevious` | Android `36.0`, Apple `26.0`, Tizen `10.0` |
| `TPV<Platform>Current` | Platform versions for `TFMCurrent` | Android `37.0`, Apple `27.2` |
| `MauiVersion` | MAUI package version per major | `11.0.10` / `10.0.110` |
| `SupportedOSPlatformVersion` | Minimum OS per platform | Android `24.0`, Mac Catalyst `17.0`, macOS `14.0` |

`netstandard2.0`, `netstandard2.1`, `net462` and `net48` are unaffected by a
.NET bump.

## 1. Gather the inputs

Collect every version before editing anything. Most failures in past bumps came
from a toolchain value that nobody looked up.

| Input | Where to find it | .NET 11 value |
|---|---|---|
| SDK (GA patch) | [.NET release notes](https://github.com/dotnet/core/tree/main/release-notes) | `11.0.100` |
| Workload set | `dotnet workload search version` with the new SDK | `11.0.100.1` |
| Xcode | `RecommendedXcodeVersion` in `packs/Microsoft.iOS.Sdk.<tfm>_<tpv>/*/targets/Microsoft.iOS.Sdk.Versions.props` | `27.2` |
| Apple TPVs | Same pack name (`Microsoft.iOS.Sdk.net11.0_27.2` → `27.2`) | `27.2` |
| Android API and sdkmanager ID | Android workload manifest; the sdkmanager package may be `platforms;android-<api>.0` | `37.0` |
| Minimum OS versions | Workload validation errors, or the workload manifests | Android `24`, Mac Catalyst `17`, macOS `14` |
| Emscripten | `Microsoft.NET.Runtime.Emscripten.<version>.*` packs in the SDK | `6.0.2` |
| MAUI | [MAUI releases](https://github.com/dotnet/maui/releases) | `11.0.10` |
| ASP.NET Core | Same band as the runtime | `11.0.0` |
| Uno.Sdk / Uno.WinUI | A **stable** Uno release built against the new GA workloads | `7.0.22` / `7.0.65` |
| Tizen | [Samsung/Tizen.NET](https://github.com/Samsung/Tizen.NET) — is there a workload for the new band? | none; Tizen stays on `net10.0` |
| Docker SDK tags | `docker manifest inspect mcr.microsoft.com/dotnet/sdk:<tag>` | `11.0.100-resolute`, `-nanoserver-ltsc2025` |
| Cross-build images | `mcr.microsoft.com/dotnet-buildtools/prereqs:azurelinux-3.0-net<major>.0-cross-*` | `net11.0` |

Every NuGet package must restore from the approved feeds
(`dotnet-public`, `dotnet-eng`). Check the new SDK's workload packs and any new
package versions there first, and request mirroring for anything missing.
`nuget.org` must not be added to `nuget.config`.

## 2. Find every reference

Do not trust a file list in this document. Inventory the repository instead:

```bash
# Every hard-coded reference to the current and previous majors, grouped by area
python3 .agents/skills/update-dotnet/scripts/find-dotnet-references.py 11 10
```

It reports TFMs (`net11.0`, `net11.0-android`, cross-image tags), SDK bands
(`11.0.100`), Docker tags (`sdk:11.0`), setup channels (`11.0.x`) and package
pins (`Version="11.0.0"`). The output ends with a list of **toolchain files**
that carry no version string but had to change in past bumps. Review all of
them.

Each hit needs a decision:

- **Current major → new major:** most hits. Example: `tests-netcore.cake` runs
  `net11.0`, so for .NET 12 it runs `net12.0`.
- **Current major → becomes previous:** keep it. Examples: consumer test
  matrices and the Blazor `TFMPrevious` package reference.
- **Previous major → drop:** remove it unless it is deliberately pinned
  (Tizen, the Emscripten mapping, API-diff packs with no newer release).
- **Coincidence or history:** leave it. Examples: `coverlet.msbuild` `10.0.0`,
  benchmark result comments, release notes.

Re-run the script at the end. Every remaining hit should be deliberate.

## 3. SDK and the TFM window

`global.json` — the SDK and the Arcade CLI stay in lockstep:

```json
"sdk": { "version": "11.0.100", "allowPrerelease": false, "rollForward": "latestPatch" },
"tools": { "dotnet": "11.0.100" }
```

Do not add `workloadVersion` to `global.json`. Native jobs skip workload
installation but still read `global.json`, so they would fail.

Arcade follows the SDK major. Move the Maestro subscription for `main` to the
new `.NET <N> Eng` channel with `darc update-subscription`; this opens a
`maestro-configuration` PR. Then run `darc trigger-subscriptions` and let the
Maestro PR update `eng/common` and the Arcade SDK. Do not hand-edit them.
See [Arcade toolset updates](../../../../documentation/dev/packages.md#arcade-toolset-updates).

`scripts/azure-templates-variables.yml` — the CI pins:

```yaml
XCODE_VERSION: '27.2'
XCODE_VERSION_NATIVE: '27.2'
DOTNET_VERSION: '11.0.100'
DOTNET_WORKLOAD_VERSION: '11.0.100.1'
EMSCRIPTEN_VERSION: 6.0.2
ANDROID_PLATFORM_VERSIONS: 24,36,37.0
```

`source/SkiaSharp.Build.props` — shift the window, copy the old current TPVs
into the previous slots, set the new ones, add the new `MauiVersion` and drop
the old one, then raise `SupportedOSPlatformVersion` to the new workload
minimums:

```xml
<TFMPrevious>net10.0</TFMPrevious>
<TFMCurrent>net11.0</TFMCurrent>
...
<MauiVersion Condition="$(TargetFramework.StartsWith('net11'))">11.0.10</MauiVersion>
<MauiVersion Condition="$(TargetFramework.StartsWith('net10'))">10.0.110</MauiVersion>
```

Also move the `UsePreviewTFM` block forward one release (it maps to the next
preview, for example `net11.0` / `net12.0`).

## 4. Platforms

### Apple: Xcode decides the agent image

The workload set's `RecommendedXcodeVersion` is enforced by
`_ValidateXcodeVersion` whenever an Apple app is built, so every test and
sample job needs that exact Xcode. Check that the macOS pools in
`scripts/azure-pipelines-complete.yml`, `-package.yml` and `-tests.yml`
provide it. Hosted Azure DevOps macOS images lag behind; SkiaSharp follows
dotnet/maui and uses `AcesShared` with an `ImageOverride` demand. A new image
may also need a one-time pool authorization for the internal pipelines.

Things that changed with a new image or Xcode last time:

- The oldest iOS simulator leg in `scripts/azure-templates-stages-tests.yml`
  must be a runtime the new Xcode ships.
- An arm64 image needs the arm64 JDK (`scripts/infra/managed/install-openjdk.ps1`).
- The tvOS simulator platform must be installed explicitly when the image
  lacks it (samples and native macOS templates).
- New SDK enforcement can break apps: Xcode 27 requires a
  `UIApplicationSceneManifest` (MT7199), so the Uno iOS heads declare one and
  register a `SceneDelegate` derived from `UnoUISceneDelegate`.
- A new macOS version changes text rendering, so the macOS sample goldens in
  `tests/Goldens/Samples/mac/` need re-baselining.

### Android

- Raise the oldest emulator leg to the new minimum API
  (`scripts/azure-templates-stages-tests.yml`).
- Add the new platform to `ANDROID_PLATFORM_VERSIONS` using the exact
  sdkmanager ID (`37.0`, not `37`), and update the build-tools versions in
  `scripts/azure-templates-jobs-bootstrapper.yml`.
- Remove hard-coded `uses-sdk` values from sample manifests; the SDK derives
  them from `SupportedOSPlatformVersion` (XA1036/XA4216).
- Check runtime-pack architectures. .NET 11 Android Release builds use CoreCLR,
  which has no 32-bit packs, so the sample is `android-arm64;android-x64`
  (NETSDK1181).

### Tizen

Tizen is Samsung's workload and may not exist for the new band. Then keep Tizen
on the last supported band: the NativeAssets Tizen projects target
`$(TFMPrevious)-tizen$(TPVTizenPrevious)` and `TPVTizenCurrent` is removed.
`DOTNET_TIZEN_MANIFEST_BAND` / `_VERSION` stay on Samsung's published band.

### WebAssembly: Emscripten mapping

Static libraries must match the Emscripten version that each SDK links with.
When a new SDK changes it:

1. Add a build matrix block (st, mt, simd, simd+mt) to
   `scripts/azure-templates-stages-native-wasm.yml` and register its
   `native_wasm_<version>_*` artifacts in both merger lists in
   `scripts/azure-templates-stages-native-merge.yml`.
2. Cap the previous entry and add an open-ended entry for the new one in all
   four targets files: the two `buildTransitive/*.targets` under
   `binding/*.NativeAssets.WebAssembly/` and
   `binding/IncludeNativeAssets.{SkiaSharp,HarfBuzzSharp}.targets`.

   ```xml
   <NativeFileReference Include="$(SkiaSharpStaticLibraryPath)/3.1.56/$(_SkiaSharpNativeBinaryType)/*.a"
     Condition="$([MSBuild]::VersionGreaterThanOrEquals($(TargetFrameworkVersion), '9.0')) and $([MSBuild]::VersionLessThan($(TargetFrameworkVersion), '11.0'))" />
   <NativeFileReference Include="$(SkiaSharpStaticLibraryPath)/6.0.2/$(_SkiaSharpNativeBinaryType)/*.a"
     Condition="$([MSBuild]::VersionGreaterThanOrEquals($(TargetFrameworkVersion), '11.0'))" />
   ```

   Keep the newest entry open-ended so a later SDK with the same toolchain
   needs no change. Packaging globs pick up the new folder automatically.
3. Update `EMSCRIPTEN_VERSION` and the emsdk build in
   `.github/workflows/build-site.yml`.
4. Extend the framework matrix in `tests/SkiaSharp.Tests.MSBuild` if needed.
   It evaluates the targets for every supported framework.

### Blazor

`SkiaSharp.Views.Blazor` lists `$(TFMPrevious)` first. The SDK packs static
web assets from the first listed TFM, and a .NET 11+ representative switches to
a JSON manifest layout that older SDKs cannot read. Keep the oldest supported
major first, and add the matching `Microsoft.AspNetCore.Components.Web` pin for
the new major. New Blazor analyzers may need suppressing in samples (BL0016 in
.NET 11).

## 5. Hard-coded frameworks

The inventory script finds these. Last time they were:

- **Test cake scripts:** `scripts/infra/tests/tests-{netcore,container,android,ios,maccatalyst,windows}.cake`.
- **Fuzzing:** `scripts/infra/security/fuzzing/fuzzing.cake`.
- **Native WinUI projection output path:** `native/winui/build.cake`. It follows `TFMPrevious`.
- **Integration tests:** `tests/SkiaSharp.Tests.Integration`. Update `BaseFramework`, `SdkVersion`, the MAUI test TFMs and `LinuxConsoleTests`.
- **Test projects that pin a framework:**
  - `tests/SkiaSharp.Tests.Samples`
  - `tests/SkiaSharp.Tests.MSBuild`
  - `tests/SkiaSharp.Tests.Wasm`
  - `tests/SkiaSharp.Gallery.Tests.Console`
  - `tests/SkiaSharp.Vulkan.Tests`
- **Samples:** every `samples/Basic/*` project, the Gallery, SkiaFiddle, and their `launchSettings.json` and READMEs.
- **Utilities and benchmarks:**
  - `utils/SkiaSharpGenerator`
  - `utils/NativeLibraryMiniTest`
  - `benchmarks/SkiaSharp.Benchmarks.Tracking*`
  - `.github/workflows/track-benchmarks.yml`

### Docker

- Pin every repository-context SDK image to the exact SDK patch, and keep its
  OS suffix unless the release moved base OS:
  - `scripts/infra/docs/docker`
  - `scripts/infra/tests/docker/*`
  - `tests/Dockerfile.linux`
  - fuzzing

  .NET 11 moved `-noble` → `-resolute` and `-nanoserver-ltsc2022` → `-ltsc2025`.
- Update `DOTNET_SDK_VERSION` in the native Dockerfiles under
  `scripts/infra/native/*/docker` and the `net<major>.0` cross-image tags. New
  cross images can lack tools that the old ones had gained (.NET 11 images
  had no `binutils`).
- Keep the isolated sample Dockerfiles (`samples/Basic/Docker*`) on the
  floating major tag, so they test the latest servicing release.

## 6. Dependencies

- **MAUI:** set `MauiVersion` in `source/SkiaSharp.Build.props`.
- **Uno:** update the `Uno.Sdk/<version>` project SDK in the Uno sample
  projects (Basic, Gallery, SkiaFiddle), `Uno.WinUI` in
  `SkiaSharp.Views.Uno.WinUI.csproj` and `scripts/VERSIONS.txt`, and
  `Uno.Monaco.Editor` in SkiaFiddle. Prerelease Uno builds compiled against a
  preview workload fail on GA (CS1705).
- **ASP.NET Core:** update the Blazor library, samples and WASM test pins.
- **API diffs:** move the MAUI and Apple reference packs in
  `scripts/infra/docs/api-diff-tools.cake` and `scripts/VERSIONS.txt` to the
  new major (`Microsoft.<platform>.Ref.net11.0_27.2`). Keep packs with no
  new-major release on their last version.

## 7. Automation, skills and docs

- **GitHub workflows:** most use `global-json-file: global.json`. Check
  hard-coded `-f net<major>` arguments (`build-site.yml`,
  `track-benchmarks.yml`) and emsdk versions.
- **Skills:** check the scripts and commands that pass a framework. For
  example, the `update-skia` skill runs tests with `-p:TargetFramework=net<major>.0`.
- **`AGENTS.md`:** update the test command.
- **Developer docs:** `documentation/dev/*` should point to the authoritative
  version files instead of repeating pins.

## 8. Validate

Locally (see `AGENTS.md`):

```bash
dotnet cake --target=externals-download          # C#-only bump; no native changes
dotnet build binding/SkiaSharp/SkiaSharp.csproj
dotnet test tests/SkiaSharp.Tests.Console.slnx -p:TargetFramework=net11.0 -p:TargetFrameworks=net11.0
```

In CI, a .NET bump touches every stage, so both pipelines must be green:

- **Public (dnceng-public, definition 345):** runs on the PR.
- **Internal (dnceng/internal):** runs package (1642), then tests (1630).
  PR branches don't trigger them automatically. Push the branch to the
  internal mirror and queue the package build; tests then run from its
  artifacts. Queue tests against an older package build to check
  infrastructure changes early. The skill's Phase 5 has the commands.

## Known failure modes

Each of these surfaced during the .NET 11 update.

| Symptom | Cause | Fix |
|---|---|---|
| `_ValidateXcodeVersion` fails on Apple builds | Workload set recommends a newer Xcode than the agent has | Move macOS jobs to an image with that Xcode |
| `invalid developer directory '/Applications/Xcode_<v>.app'` | Pool/image override lacks the pinned Xcode | Use the pool from the pipeline YAML; don't override to a hosted image |
| iOS oldest leg fails to boot | Simulator runtime not shipped with the new Xcode | Raise the oldest iOS leg |
| MT7199 on Uno iOS heads | New iOS SDK requires the scene lifecycle | Add `UIApplicationSceneManifest` and a `SceneDelegate` |
| `ApiTest.LibraryImportsUseCdeclCallingConvention` fails on Mac Catalyst | Debug arm64 Catalyst defaults to SDK-only trimming | `MtouchLink=None` for Debug in the device test project |
| `sdkmanager` can't find `platforms;android-<api>` | Package ID has a minor version | Use `<api>.0` in `ANDROID_PLATFORM_VERSIONS` |
| NETSDK1181 for `android-arm`/`android-x86` | No 32-bit CoreCLR Android runtime packs | Use 64-bit RIDs only |
| XA1036/XA4216 | Hard-coded `uses-sdk` below the new minimum | Remove it from the manifest |
| CS1705 Java.Interop mismatch | Prerelease Uno built against a preview workload | Move to a stable Uno release |
| Android API 36 job loses its agent | NativeAssets projects rebuilt on every build; the test step relinked while the emulator ran | Set `DebugType=None` for NativeAssets in `binding/Directory.Build.props` (fixed in #5875) |
| Windows Docker sample: `not enough space on the disk` | Bigger SDK/images fill C: on hosted agents | `free-disk-space.ps1` removes unused Windows toolchains |
| Windows MAUI device tests report zero results | MSIX app ignores `DOTNET_ROOT`; image has no machine-wide new runtime | `SelfContained=true` for the Windows device test app |
| Linux musl/glibc native builds fail with missing `ar` | New cross images lack `binutils` | Install `binutils` in the Dockerfiles |
| Blazor consumers fail with MSB4019 | Static web assets packed from a new-format TFM | List `TFMPrevious` first |
| Blazor samples never start on Linux agents | Chromium reports `en-US@posix`; new WASM runtime rejects it | Pin the Playwright `Locale` to `en-US` |
| macOS sample goldens differ by a few thousand pixels | New macOS text rasterization | Re-baseline the macOS goldens |
| Release API diffs show wrong inherited members | API-diff resolves new assemblies against old reference packs | Move API-diff packs to the new major |

## Reference

### CI SDK and workload provisioning

The bootstrapper (`scripts/azure-templates-jobs-bootstrapper.yml`) takes a
`dotnetSdks` list. Managed jobs request the workload set explicitly:

```yaml
dotnetSdks:
  - sdkVersion: $(DOTNET_VERSION)
    workloadSetVersion: $(DOTNET_WORKLOAD_VERSION)
    tizen:
      manifestBand: $(DOTNET_TIZEN_MANIFEST_BAND)
      manifestVersion: $(DOTNET_TIZEN_MANIFEST_VERSION)
```

`scripts/azure-templates-steps-dotnet.yml` expands each entry into a
`UseDotNet@2` install. Workloads come from
`scripts/infra/managed/install-dotnet-workloads.ps1`, which installs the exact
workload set (`dotnet workload install --version <set>`) and then Samsung's
pinned Tizen manifest separately. Entries without `workloadSetVersion` only
install an SDK. An empty list provisions nothing, for container jobs. Jobs
keep the repository `global.json` unless `jobSdkVersion` selects another SDK.

### Testing a preview

To try the next preview without upgrading:

- **WASM tests:** `--previewtfm=true` on the WASM tests sets
  `UsePreviewTFM=true`, which shifts the window to the preview.
- **Other jobs:** add a side-by-side `dotnetSdks` entry and select it with
  `jobSdkVersion`.

To land a preview upgrade, do the full update with `allowPrerelease: true` and
the preview SDK and workload set.
