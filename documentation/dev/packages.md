# NuGet Packages

Reference for all NuGet packages produced by SkiaSharp — purpose, contents, and usage guidance.

> **Related:** [Adding Libraries](adding-libraries.md) | [Architecture](architecture.md)

## Contents

- [Core Managed Packages](#core-managed-packages) — SkiaSharp, HarfBuzzSharp, and extensions
- [Views Packages](#views-packages) — UI controls for each platform
- [GPU Backend Packages](#gpu-backend-packages) — Vulkan and Direct3D support
- [Native Assets](#native-assets) — Platform-specific native binaries for SkiaSharp and HarfBuzzSharp
  - [Platform Packages](#platform-packages) — Per-platform package details
  - [Auto-Included NativeAssets](#auto-included-nativeassets) — What's pulled in automatically by TFM
  - [Linux Package Selection Guide](#linux-package-selection-guide) — Which Linux package to use
- [Build and Publishing](#build-and-publishing) — Signing, transport, symbols, and Arcade
- [Deployment & Containers](#deployment--containers) — Container and publishing guidance
  - [Container Deployment](#container-deployment) — Which Linux package to use in containers
  - [Publishing Modes](#publishing-modes) — Framework-dependent, self-contained, single-file
- [Obsolete Packages](#obsolete-packages) — Deprecated, do not use
- [Troubleshooting: Native Loading](#troubleshooting-native-loading) — Diagnosing DllNotFoundException on Linux

---

## Core Managed Packages

These contain the managed C# assemblies. The `SkiaSharp` and `HarfBuzzSharp` core packages automatically include the appropriate NativeAssets for most platforms (see [Auto-Included NativeAssets](#auto-included-nativeassets)). For Linux, WebAssembly, NanoServer, and WinUI you must add the NativeAssets package manually.

| Package | Description |
|---------|-------------|
| **SkiaSharp** | Cross-platform 2D graphics API. Managed C# bindings to Google's Skia library. Core types: `SKCanvas`, `SKPaint`, `SKBitmap`, `SKImage`, `SKPath`, `SKSurface`. |
| **HarfBuzzSharp** | Managed C# bindings to the HarfBuzz text shaping engine. Provides `Buffer`, `Font`, `Face` for complex text layout. |
| **SkiaSharp.HarfBuzz** | Integration bridge — adds HarfBuzz text shaping to SkiaSharp via `SKShaper`. Depends on both SkiaSharp and HarfBuzzSharp. |
| **SkiaSharp.Skottie** | Lottie/Bodymovin animation playback. Renders After Effects animations. Depends on SkiaSharp, SkiaSharp.SceneGraph, and SkiaSharp.Resources. |
| **SkiaSharp.SceneGraph** | Scene graph API for complex rendering pipelines. Depends on SkiaSharp. Used by Skottie internally. |
| **SkiaSharp.Resources** | Resource provider implementations. Depends on SkiaSharp. Used by Skottie for asset loading. |

---

## Views Packages

Platform-specific UI controls for rendering SkiaSharp content. These provide ready-to-use views/controls that handle the platform-specific rendering surface setup.

| Package | Description |
|---------|-------------|
| **SkiaSharp.Views** | Platform views for iOS, tvOS, macOS, Mac Catalyst, Android, and Tizen. Provides `SKCanvasView` and `SKGLView`. |
| **SkiaSharp.Views.Desktop.Common** | Common base classes for desktop views (netstandard2.0+, net462+). |
| **SkiaSharp.Views.WindowsForms** | Windows Forms controls: `SKControl`, `SKGLControl`. net462+ and net6.0-windows+. Depends on OpenTK. |
| **SkiaSharp.Views.WPF** | WPF control: `SKElement`. net462+ and net6.0-windows+. Depends on OpenTK. |
| **SkiaSharp.Views.WinUI** | WinUI 3 controls: `SKXamlCanvas`, `SKSwapChainPanel`. net6.0-windows+. Depends on Microsoft.WindowsAppSDK. Auto-includes SkiaSharp.NativeAssets.WinUI. |
| **SkiaSharp.Views.UWP** | Modern UWP (.NET) controls: `SKXamlCanvas`, `SKSwapChainPanel`. net10.0-windows10.0.26100.0, min Windows 10 1809. Auto-includes SkiaSharp.NativeAssets.UWP. |
| **SkiaSharp.Views.Gtk3** | GTK# 3 control: `SKDrawingArea`. netstandard2.0+. For Linux desktop apps. Depends on GtkSharp. |
| **SkiaSharp.Views.Blazor** | Blazor WebAssembly controls: `SKCanvasView`, `SKGLView`. net6.0+ (WASM native assets require net9.0+). Auto-includes SkiaSharp.NativeAssets.WebAssembly. |
| **SkiaSharp.Views.Maui.Core** | .NET MAUI shared view infrastructure. net8.0+. Depends on Microsoft.Maui.Core. |
| **SkiaSharp.Views.Maui.Controls** | .NET MAUI controls: `SKCanvasView`, `SKGLView`. net8.0+. Depends on SkiaSharp.Views.Maui.Core and Microsoft.Maui.Controls. |
| **SkiaSharp.Views.Uno.WinUI** | Uno Platform controls: `SKXamlCanvas`, and `SKSwapChainPanel`, which is GPU-accelerated on Windows and renders on the CPU elsewhere (Uno's own `SKCanvasElement` is the GPU-backed control there). net10.0+, Uno Platform 7+. Depends on Uno.WinUI; uses SkiaSharp.Views.WinUI on Windows targets. The Uno.Sdk supplies the native assets. |

---

## GPU Backend Packages

Optional packages for hardware-accelerated rendering via specific GPU APIs.

| Package | Description |
|---------|-------------|
| **SkiaSharp.Vulkan.SharpVk** | Vulkan GPU backend. netstandard2.0+, net462+, net6.0+. Depends on [SharpVk](https://github.com/FacticiusVir/SharpVk) 0.4.2. |
| **SkiaSharp.Direct3D.Vortice** | Direct3D 12 GPU backend. net8.0 only. Windows-only due to [Vortice.Direct3D12](https://github.com/amerkoleci/Vortice.Windows) 3.5.0 dependency. |

---

## Native Assets

Each platform has a pair of NativeAssets packages containing pre-built native binaries:

- `SkiaSharp.NativeAssets.{Platform}` — contains `libSkiaSharp`
- `HarfBuzzSharp.NativeAssets.{Platform}` — contains `libHarfBuzzSharp`

Both follow the same platform matrix and architectures. HarfBuzzSharp does **not** have Linux.NoDependencies, NanoServer, or WinUI variants.

Apple native assets built from this source require macOS 12+, iOS 15+, tvOS 15+
or Mac Catalyst 15+. This raises the previous macOS 11 and iOS/tvOS/Catalyst 14
native minimums for Xcode 27 compatibility.
The application's .NET/Apple workload may require a higher OS version; see
[Xcode 27 build requirements](building.md#xcode-27). These native minimums also
apply when consuming the assets from older or platform-neutral managed TFMs.

> **Important:** Library projects should depend on `SkiaSharp` only. NativeAssets packages belong in the **application** (executable) project so the correct binary is deployed. See [Deployment & Containers](#deployment--containers).

### Platform Packages

| Package | Description |
|---------|-------------|
| **SkiaSharp.NativeAssets.Win32**<br/>**HarfBuzzSharp.NativeAssets.Win32** | Windows (x64, x86, arm64). Auto-included. |
| **SkiaSharp.NativeAssets.macOS**<br/>**HarfBuzzSharp.NativeAssets.macOS** | macOS universal binary (Intel + Apple Silicon). Auto-included. |
| **SkiaSharp.NativeAssets.Linux**<br/>**HarfBuzzSharp.NativeAssets.Linux** | Linux (x64, x86, arm, arm64, riscv64, loongarch64). Both glibc and musl (Alpine) variants. **Must add manually.** Requires fontconfig (`libfontconfig.so.1`) for system font enumeration. |
| **SkiaSharp.NativeAssets.Linux.NoDependencies** | Linux (same architectures as above, glibc + musl). **SkiaSharp only. Must add manually.** No fontconfig, no third-party deps — only requires libc/libm/libpthread/libdl. **Designed for minimal containers.** Fonts must be loaded explicitly. |
| **SkiaSharp.NativeAssets.NanoServer** | Windows Nano Server containers (x64 only). **SkiaSharp only. Must add manually.** |
| **SkiaSharp.NativeAssets.WinUI** | ANGLE rendering surface for WinUI 3 apps (x64, x86, arm64). **SkiaSharp only.** Contains `SkiaSharp.Views.WinUI.Native.dll`, `libEGL.dll`, and `libGLESv2.dll` for hardware-accelerated OpenGL ES — this is **not** a Skia binary. Auto-included by SkiaSharp.Views.WinUI. |
| **SkiaSharp.NativeAssets.UWP** | ANGLE rendering surface for modern UWP (.NET) apps (x64, x86, arm64). **SkiaSharp only.** Contains `SkiaSharp.Views.UWP.Native.dll`, `libEGL.dll`, and `libGLESv2.dll`, built for UWP. Uses the Win32 `libSkiaSharp`. Auto-included by SkiaSharp.Views.UWP. |
| **SkiaSharp.NativeAssets.Android**<br/>**HarfBuzzSharp.NativeAssets.Android** | Android (x86, x64, arm, arm64). Auto-included. |
| **SkiaSharp.NativeAssets.iOS**<br/>**HarfBuzzSharp.NativeAssets.iOS** | iOS framework bundle (arm64 device + simulator). Auto-included. |
| **SkiaSharp.NativeAssets.MacCatalyst**<br/>**HarfBuzzSharp.NativeAssets.MacCatalyst** | Mac Catalyst universal framework bundle. Auto-included. |
| **SkiaSharp.NativeAssets.tvOS**<br/>**HarfBuzzSharp.NativeAssets.tvOS** | Apple tvOS framework bundle (arm64, device only). Auto-included. |
| **SkiaSharp.NativeAssets.Tizen**<br/>**HarfBuzzSharp.NativeAssets.Tizen** | Samsung Tizen (armel, x86). Auto-included. |
| **SkiaSharp.NativeAssets.WebAssembly**<br/>**HarfBuzzSharp.NativeAssets.WebAssembly** | Emscripten static library (`.a`). **Static linking, not P/Invoke** — linked into `dotnet.wasm` at build time via MSBuild `NativeFileReference`. Includes Emscripten 3.1.56 (net9.0/net10.0) and 6.0.2 (net11.0+), with threading (st/mt) and SIMD variants. **Requires net9.0+.** Must add manually (or use SkiaSharp.Views.Blazor / SkiaSharp.Views.Uno.WinUI). |

> **⚠️ WASM is NOT dynamic loading.** Unlike all other platforms, WebAssembly uses static linking at compile time. The `.a` files are passed to the Emscripten linker which embeds them into the final `dotnet.wasm` binary. `DllImport("libSkiaSharp")` still works — the .NET WASM runtime resolves it to statically linked symbols.

For .NET 11, use a package containing the Emscripten 6.0.2 assets and matching framework selection.
SkiaSharp.Views.Blazor 4.153.1 selects older native assets and can fail to link with undefined
`saveSetjmp` and `testSetjmp` symbols. Upgrade the SkiaSharp packages together, then delete the
application's `bin` and `obj` directories before rebuilding to remove cached native WASM outputs.
Do not suppress undefined-symbol errors.

> **Unity WebGL:** Unity WebGL also uses Emscripten. While not officially supported, the same static linking principle applies. Unity-specific integration may require manual configuration beyond the standard NativeFileReference approach.

### Auto-Included NativeAssets

The core `SkiaSharp` and `HarfBuzzSharp` packages automatically include NativeAssets for most platforms via TFM-conditional dependencies:

| Packages | Auto-included when targeting |
|----------|------------------------------|
| SkiaSharp.NativeAssets.Win32<br/>HarfBuzzSharp.NativeAssets.Win32 | Windows TFM (`net8.0-windows`) or non-platform TFM (`net6.0`, `net8.0`, `netstandard2.0`, `netstandard2.1`, `net462`) |
| SkiaSharp.NativeAssets.macOS<br/>HarfBuzzSharp.NativeAssets.macOS | macOS TFM (`net8.0-macos`) or non-platform TFM (`net6.0`, `net8.0`, `netstandard2.0`, `netstandard2.1`, `net462`) |
| SkiaSharp.NativeAssets.Android<br/>HarfBuzzSharp.NativeAssets.Android | Android TFM (`net8.0-android`) |
| SkiaSharp.NativeAssets.iOS<br/>HarfBuzzSharp.NativeAssets.iOS | iOS TFM (`net8.0-ios`) |
| SkiaSharp.NativeAssets.MacCatalyst<br/>HarfBuzzSharp.NativeAssets.MacCatalyst | Mac Catalyst TFM (`net8.0-maccatalyst`) |
| SkiaSharp.NativeAssets.tvOS<br/>HarfBuzzSharp.NativeAssets.tvOS | tvOS TFM (`net8.0-tvos`) |
| SkiaSharp.NativeAssets.Tizen<br/>HarfBuzzSharp.NativeAssets.Tizen | Tizen TFM (`net8.0-tizen`) |

**Must be added manually** (not auto-included):

- `SkiaSharp.NativeAssets.Linux` / `HarfBuzzSharp.NativeAssets.Linux` — for Linux server/desktop
- `SkiaSharp.NativeAssets.Linux.NoDependencies` — for minimal Linux containers (SkiaSharp only)
- `SkiaSharp.NativeAssets.WebAssembly` / `HarfBuzzSharp.NativeAssets.WebAssembly` — for Blazor/Uno WASM. `SkiaSharp.NativeAssets.WebAssembly` is auto-included by `SkiaSharp.Views.Blazor`, and the Uno.Sdk adds it to Uno Platform apps; `HarfBuzzSharp.NativeAssets.WebAssembly` must always be added manually.
- `SkiaSharp.NativeAssets.NanoServer` — for Windows Nano Server (SkiaSharp only)
- `SkiaSharp.NativeAssets.WinUI` — for WinUI 3 apps (SkiaSharp only; auto-included by `SkiaSharp.Views.WinUI`)
- `SkiaSharp.NativeAssets.UWP` — for modern UWP (.NET) apps (SkiaSharp only; auto-included by `SkiaSharp.Views.UWP`)

### Linux Package Selection Guide

| Scenario | Package | Why |
|----------|---------|-----|
| Standard Linux server/desktop | `SkiaSharp.NativeAssets.Linux` | Full fontconfig integration for system font access |
| Docker containers (Debian/Ubuntu) | `SkiaSharp.NativeAssets.Linux.NoDependencies` | No system library dependencies beyond glibc |
| Alpine Docker containers | `SkiaSharp.NativeAssets.Linux.NoDependencies` | Includes `linux-musl-*` variants, no deps |
| Minimal/distroless containers | `SkiaSharp.NativeAssets.Linux.NoDependencies` | Zero third-party deps |
| App needs system font enumeration | `SkiaSharp.NativeAssets.Linux` | Fontconfig required for `SKFontManager` system fonts |

---

## Build and Publishing

`dotnet cake --target=nuget` produces the raw package directories and the
prepared Arcade release views in one dependency graph. The Package stage
publishes:

- `nuget` — product packages and explicit `.symbols.nupkg` packages;
- `nuget_special` — unsigned `_NuGets` and `_NativeAssets*` transport packages.

It also publishes the deterministic release inputs created by Cake:

- `arcade_shipping` — product and explicit symbol packages ready for signing;
- `arcade_nonshipping` — the run's single unsigned transport family: PR-versioned
  for PR artifact validation or branch-versioned for official BAR registration;
- `PdbArtifacts` — loose implementation/runtime PDBs for product packages that
  do not have an explicit symbol package. This is marked `isProduction: false`
  for 1ES artifact metadata; it does not change Arcade shipping classification.

Each build creates one transport family. Public PR validation creates
PR-versioned packages for structural validation; all other builds create one
branch-versioned package per transport ID. The same family appears in
`nuget_special` and `arcade_nonshipping`, so BAR never receives duplicate IDs.

Public CI ends after deterministic build, package, test, and artifact validation.
The internal signing stage downloads only `arcade_shipping`, signs it, and
republishes it as `arcade_shipping_signed`; transport packages never enter the
signing job. A separate authenticated stage combines the signed Shipping and
already-prepared NonShipping views by artifact download, generates the Arcade
V3 manifest, and registers one BAR. Standard downstream Arcade stages validate
the BAR and invoke Darc default-channel promotion. API Scan is an independent
internal stage. This keeps package layout, transport filtering, PDB extraction,
and artifact inspection public while internal jobs perform only operations that
require protected identities or services.

`eng/Signing.props` defines product signing. Normal and explicit symbol packages
are signed together; dSYM DWARF files are not signing targets. PDBs are extracted
before signing because package signing does not alter their contents.

`eng/Publishing.props` publishes Shipping packages, NonShipping transport, and
symbol blobs. `eng/SignCheckExclusionsFile.txt` marks transport packages
`DO-NOT-SIGN, DO-NOT-UNPACK`.

Official BARs publish one branch-versioned transport package per ID.

### Arcade toolset updates

`eng/common/**`, `eng/Version.Details.xml`, `eng/Version.Details.props`, and the
`Microsoft.DotNet.Arcade.Sdk` entry in `global.json` are owned by Maestro.
Do not edit them by hand. `main` subscribes to the Arcade channel that matches
the .NET SDK in `global.json` (currently `.NET 11 Eng`). Maestro opens a weekly
`[main] Update dependencies from dotnet/arcade` PR and merges it once its checks
pass. `.NET Eng - Latest` is not used because it carries Arcade `main`, which
requires the next major's preview SDK. The VMR (`dotnet/dotnet`, `.NET 11.0.1xx SDK`)
is not used either: its flow pins unreleased servicing SDKs (for example
`11.0.102-servicing.*`) in `global.json`. Arcade `release/11.0` pins only
released SDKs. Release branches are not subscribed.

Subscriptions are stored as configuration in
[`maestro-configuration`](https://dev.azure.com/dnceng/internal/_git/maestro-configuration)
(`configuration/subscriptions/dotnet-skiasharp.yml`). Darc changes open a PR
there that needs approval from Maestro Configuration Approvers:

```sh
darc get-subscriptions --target-repo https://github.com/dotnet/SkiaSharp
darc trigger-subscriptions --id <subscription-id>   # pull the latest build now
darc update-subscription --id <subscription-id>     # e.g. change the channel
```

See the [Release Guide](releasing.md) for the maintainer workflow and
[Release process internals](release-process-internals.md) for branch, BAR,
signing, testing, and publication mechanics.

---

## Deployment & Containers

### Application vs Library References

NativeAssets packages must be referenced in the **application project** (the one that produces the executable), not in library projects. The .NET runtime resolves native binaries from the application's output directory using runtime identifiers (RIDs).

If a NativeAssets package is only referenced in a transitive library, the native binary may not be copied to the final output — causing `DllNotFoundException` at runtime.

### Container Deployment

For containers, use `SkiaSharp.NativeAssets.Linux.NoDependencies` unless you specifically need fontconfig for system font enumeration. This package has zero third-party dependencies and works in minimal base images (`mcr.microsoft.com/dotnet/aspnet`, Alpine, distroless).

### Publishing Modes

| Mode | Native Binary Handling |
|------|----------------------|
| Framework-dependent | Binaries in `runtimes/{rid}/native/` resolved at runtime |
| Self-contained | Binaries copied to publish output for the specified RID |
| Single-file | Binaries extracted alongside the executable at runtime |

### Native Assets in Build and Publish Output

The desktop native asset packages (`SkiaSharp.NativeAssets.Win32`, `.NanoServer`,
`.macOS`, `.Linux`, `.Linux.NoDependencies` and the matching HarfBuzzSharp packages)
ship `buildTransitive` targets that choose which `runtimes/{rid}/native` folders a
.NET (`.NETCoreApp`) consumer copies when no `RuntimeIdentifier` is set:

| Scenario | Native assets in the output |
|----------|-----------------------------|
| `dotnet build` / `dotnet run` without a RID | Only the SDK host RID and its fallback chain (for example `osx` on macOS, `win-x64` on 64-bit Windows, `linux-musl-x64` plus `linux-x64` on Alpine x64). An architecture `PlatformTarget` (`x86`, `x64`, `arm64`) replaces the host architecture. |
| `dotnet publish` without a RID | Every variant (portable output), unless the properties below are set. |
| `dotnet publish` with `SkiaSharpNativeRuntimeIdentifiers` | The listed RIDs and their fallback chains, in one output folder. |
| `RuntimeIdentifier` set (`-r`, or in the project) | Unchanged: the SDK selects the single matching variant. |
| .NET Framework, Android, iOS, Mac Catalyst, tvOS, WebAssembly | Unchanged. |

```xml
<PropertyGroup>
  <!-- Publish only the Linux glibc and musl x64 natives. -->
  <SkiaSharpNativeRuntimeIdentifiers>linux-x64;linux-musl-x64</SkiaSharpNativeRuntimeIdentifiers>
  <!-- Optional; defaults to SkiaSharpNativeRuntimeIdentifiers. -->
  <HarfBuzzSharpNativeRuntimeIdentifiers>linux-x64;linux-musl-x64</HarfBuzzSharpNativeRuntimeIdentifiers>
</PropertyGroup>
```

On the command line, escape the list separator:
`dotnet publish -p:SkiaSharpNativeRuntimeIdentifiers=linux-x64%3Blinux-musl-x64`.

- RIDs are case-insensitive. A RID is matched together with its fallback chain, so
  `linux-musl-x64` also keeps `linux-x64`, and `osx-arm64` keeps the universal `osx` folder.
- If any listed RID is not recognized, every asset of that library is kept rather
  than risking a missing native library.
- The properties only apply to `dotnet publish` (detected with `_IsPublishing`, which
  Visual Studio also sets). A build ignores them, and `msbuild -t:Publish` behaves like
  a build.
- Only SkiaSharp and HarfBuzzSharp native assets are filtered; other packages are not
  affected. Package precedence (for example `Linux.NoDependencies` over `Linux`) is
  unchanged.

---

## Obsolete Packages

These packages are no longer actively maintained. Use the listed replacement.

| Package | Replacement |
|---------|-------------|
| SkiaSharp.NativeAssets.watchOS | *(none — watchOS not supported)* |
| HarfBuzzSharp.NativeAssets.UWP | HarfBuzzSharp.NativeAssets.Win32 |
| HarfBuzzSharp.NativeAssets.watchOS | *(none)* |
| SkiaSharp.Views.NativeAssets.UWP | SkiaSharp.Views.WinUI |
| SkiaSharp.Views.Forms | SkiaSharp.Views.Maui.Controls |
| SkiaSharp.Views.Forms.WPF | SkiaSharp.Views.WPF |
| SkiaSharp.Views.Forms.GTK | SkiaSharp.Views.Gtk3 |
| SkiaSharp.Views.Gtk2 | SkiaSharp.Views.Gtk3 |
| SkiaSharp.Views.Uno | SkiaSharp.Views.Uno.WinUI |
| SkiaSharp.Views.Maui.Controls.Compatibility | SkiaSharp.Views.Maui.Controls |

## Troubleshooting: Native Loading

### Understanding DllNotFoundException on Linux

On Linux, `DllNotFoundException` errors from `dlopen()` have two distinct failure modes with different root causes:

| Error pattern | What happened | Fix |
|---------------|---------------|-----|
| `libSkiaSharp.so: cannot open shared object file: No such file or directory` | The `.so` file was **not found** at any search path | Add `SkiaSharp.NativeAssets.Linux` (or `.NoDependencies`) as a `PackageReference` in the **executable** project, not a library |
| `libfontconfig.so.1: cannot open shared object file` (or another dependency OF libSkiaSharp) | A `.so` **was found** and loaded, but it has a dependency that isn't installed | Either install the missing library (e.g. fontconfig) or switch to `NoDependencies` (see below) |

### Wrong Binary Deployed

`SkiaSharp.NativeAssets.Linux.NoDependencies` ships a `.so` with **zero** external dependencies — only libc/libm/libpthread/libdl. If you reference `NoDependencies` but see errors about missing fontconfig, uuid, or other libraries:

1. The binary being loaded is **not** from `NoDependencies` — it's from `NativeAssets.Linux` (or another source)
2. Check for a transitive `SkiaSharp.NativeAssets.Linux` reference conflicting with `NoDependencies`
3. Check that `NoDependencies` is in the **executable** project (not a library project)
4. Check your container build tool (e.g. .NET Aspire, Docker SDK) — it may deploy the wrong RID variant

You can verify which binary is loaded by running `ldd` on the `libSkiaSharp.so` in your publish output. The `NoDependencies` variant will show only libc/libm/libpthread/libdl.

### Reading .NET Native Loading Errors

The .NET runtime tries multiple paths to load a native library and reports ALL failures. Focus on the **first** error — subsequent lines are fallback attempts:

```
System.DllNotFoundException: Unable to load shared library 'libSkiaSharp'
  libfontconfig.so.1: cannot open shared object file     ← LOOK HERE (binary found, dependency missing)
  /usr/share/dotnet/.../libSkiaSharp.so: cannot open      ← fallback path, file not found
  /app/liblibSkiaSharp.so: cannot open                    ← fallback path, file not found
```

### Container Deployment Checklist

| Problem | Cause | Fix |
|---------|-------|-----|
| `DllNotFoundException: libSkiaSharp` | Native binary not in output | Add `NativeAssets.Linux.NoDependencies` (or `.Linux`) as a direct `PackageReference` in the application project |
| `libfontconfig.so.1: cannot open` | Using `NativeAssets.Linux` in a minimal container | Switch to `NoDependencies`, or install fontconfig in your Dockerfile |
| Wrong binary for container arch | RID mismatch (glibc vs musl) | Alpine needs `linux-musl-*` RIDs — `NoDependencies` includes both glibc and musl variants |
| Trimming removes native deps | .NET trimmer strips unused assemblies | Add the NativeAssets package as a direct `PackageReference` |

---

## Related Documentation

- [Adding Libraries](adding-libraries.md) — Creating new packages
- [Architecture](architecture.md) — Three-layer design
- [Dependencies](dependencies.md) — Native dependency tracking
