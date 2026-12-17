# SkiaSharp Support Policy

## What's covered

This policy covers **SkiaSharp**, the .NET binding for [Google Skia](https://skia.org/) distributed from the [dotnet/SkiaSharp](https://github.com/dotnet/SkiaSharp) repository.

SkiaSharp makes Skia's 2D graphics capabilities — the same engine used by Chrome, ChromeOS, and Android — available to .NET applications on the platform and runtime configurations this project supports.

This is a support policy specific to SkiaSharp. It is not governed by the .NET or .NET MAUI support lifecycles, and it defines its own terms below.

## Components and scope

SkiaSharp and the **Skia** engine it binds are two distinct pieces, and they are supported very differently.

### Skia (the engine)

Skia is Google's 2D graphics engine, developed as part of the Chromium project. SkiaSharp binds it through a C API and build integration maintained in the [dotnet/skia fork](https://github.com/dotnet/skia); it does not re-implement the engine. Rendering output and performance depend on the underlying Skia build and SkiaSharp's integration. As a result, SkiaSharp **tracks** upstream Skia — new Skia releases are the source of new native capabilities and fixes — and **does not insulate** consumers from changes in Skia: behavioral changes upstream may surface as behavioral changes in SkiaSharp.

**Skia's general engine behavior is not supported by this project.** It is owned by Google's upstream Skia project; we do not take support cases on that behavior. Native fixes are delivered by moving forward to a Skia version that contains the fix; SkiaSharp does not commit to patching Skia or back-porting fixes (see [How fixes are delivered](#how-fixes-are-delivered)).

### SkiaSharp (the binding)

SkiaSharp is the .NET library that exposes Skia to .NET, and the subject of this policy. For support purposes this includes the binding and its Views and integration packages (for example `SkiaSharp.Views.*` and `SkiaSharp.HarfBuzz`); they are treated as part of SkiaSharp and follow the channel-based support model described below.

**SkiaSharp is supported.** Support covers defects in the SkiaSharp library itself — the managed wrapper, the C API and build integration, the packaging, and how it surfaces the engine to .NET. Bugs in that layer are ours to fix.

In short: **we support our binding, not Google's engine.** The [No claim of fitness for a scenario](#no-claim-of-fitness-for-a-scenario) statement below follows directly from this boundary.

> **Note — HarfBuzzSharp.** The repository also produces **HarfBuzzSharp**, a .NET binding for the upstream [HarfBuzz](https://harfbuzz.github.io/) text-shaping engine, shipped alongside SkiaSharp as a convenience. **It does not fall under this support policy.** HarfBuzz maintains a stable ABI that rarely changes and is typically backwards compatible, so HarfBuzzSharp does not need the channel-based model used for SkiaSharp. Our only commitment is a **best effort** to keep the HarfBuzzSharp wrapper bound to the latest HarfBuzz release; we offer no guarantees for it.

## Release channels and support lifetime

SkiaSharp tracks upstream Skia milestones, using the [Chrome release channels](https://developer.chrome.com/docs/web-platform/chrome-release-channels) as a reference for development and updates. SkiaSharp releases may lag Chrome and do not necessarily ship every Chrome milestone. **Supported release lines are listed explicitly on the [SkiaSharp release notes](https://dotnet.github.io/SkiaSharp/docs/releases/) site**; support is not inferred automatically from Chrome's live channel status.

Chrome moves each Skia milestone through a sequence of channels, and the bar for what changes are accepted rises at each step. The live status of each milestone — which channel it is in, and what merges its branch still accepts — is published by Google on the [Chromium Dashboard branch status](https://chromiumdash.appspot.com/branches). The channels relevant to SkiaSharp are:

- **Beta** — an upcoming milestone being stabilized ahead of its Stable release.
- **Stable** — the milestone currently shipping to most users, with refreshes for security fixes and urgent regressions.
- **Extended Stable** — Google's slower enterprise browser channel. It selects every fourth milestone, not every milestone, so its milestone is not necessarily the immediately previous Stable milestone. Google back-ports important security fixes to it where technically possible; this is Google's commitment for its browser, not a SkiaSharp commitment.

> **Note.** Chrome also runs *Dev* and *Canary* development-tip channels ahead of Beta; SkiaSharp does not publish or track these.

SkiaSharp publishes on two NuGet release paths:

- **Stable** — production-ready releases. Only the stable lines listed on the release notes site are supported.
- **Preview** — early access to upcoming stable releases, including preview and release-candidate packages. Only the latest preview of each preview line listed on the release notes site is supported.

**A release line is supported only while it is listed on the release notes site, and within a supported line only the latest release is supported.** Maintainers decide when lines are added and retired. There is no minimum support period and no fixed number of supported lines, and a line may be retired at any time. Keeping a line listed — including longer than Chrome supports its milestone, or alongside other lines — does not create an obligation to keep it listed or to list other lines.

Google currently ships a new Stable milestone every two weeks and an Extended Stable milestone every eight weeks, with weekly refreshes. A milestone selected for Extended Stable shares its first two weeks with Stable and receives six additional weeks of maintenance; not every Stable milestone is selected. See Google's [Chrome release channels](https://support.google.com/chrome/a/answer/9027636) and [Extended Stable](https://support.google.com/chrome/a/answer/16942104) references. These cadences are Google's and may change; they do not automatically determine SkiaSharp's support lifetime. The current Chrome milestone status and dates are published on the [Chromium Dashboard](https://chromiumdash.appspot.com/releases), [branch status](https://chromiumdash.appspot.com/branches), and [schedule](https://chromiumdash.appspot.com/schedule).

### How fixes are delivered

Because SkiaSharp's native graphics code comes from upstream Skia, security and other native fixes are delivered by **moving forward to a Skia version that contains the fix**, in a new SkiaSharp release. SkiaSharp does **not** commit to back-porting fixes or security patches to older Skia versions or to older release lines. Maintainers may do so at their discretion in individual cases; doing so does not create an obligation for any other fix, release, or line. SkiaSharp aims to publish fixes promptly but does not commit to a fixed release interval.

### Out of support

When a release is out of support:

- New fixes — security or otherwise — are not provided for that version.
- No further builds are published for that version line.

**"Out of support" does not mean "vulnerable."** SkiaSharp makes no claim about the security state of out-of-support versions. Consumers who require a supported, current build should move to a supported release.

## Versioning and compatibility

A SkiaSharp version normally has three components, `major.milestone.release` — for example `4.148.0` — with an optional fourth revision for a small assembly or packaging fix. The **second component** identifies the upstream **Skia milestone** the release binds (here, Skia m148). See [Versioning](documentation/dev/versioning.md) for the full scheme, documented there as `major.skia.minor.patch`.

The **major** is a **signal to consumers that a breaking change may be present** in that release. A major increment can come from either source:

- **Upstream** — a Skia milestone carries a breaking change. This includes not only API-level breaks but **behavioral or rendering changes** we detect coming from upstream Skia. For example, if milestone 152 introduces a breaking change in Skia, it ships as `5.152`.
- **Binding** — SkiaSharp deliberately makes a breaking change in its own API (such as removing an API), independent of Skia. For example, if milestone 155 carries no upstream break but we remove a binding API, the major is still incremented (for example `6.155`).

The major is an **indicator, not the control factor for support**: whether a release is supported is determined by the published SkiaSharp support lists ([Release channels and support lifetime](#release-channels-and-support-lifetime) above), not by its major version or Chrome's current channel status. A higher major number does not, by itself, put an earlier release out of support.

We make a **best effort to detect behavioral or rendering changes** coming from upstream Skia and to signal them with a major increment. However, SkiaSharp does **not guarantee** behavioral or rendering compatibility across versions: rendering behavior depends on the underlying Skia build and SkiaSharp's integration, detection is best effort, and output may differ between SkiaSharp releases even without an API change. Consumers who depend on exact rendering output should pin to a specific SkiaSharp version and validate against their own test suite.

## Supported configurations and security considerations

### Supported platform configurations

SkiaSharp provides binaries for a defined set of operating system, architecture, and runtime configurations — including configurations on Windows, macOS, iOS, tvOS, Mac Catalyst, Android, Tizen, Linux, and the browser via WebAssembly — and integrates with .NET MAUI and other UI frameworks. This does not imply support for every configuration supported by .NET. Consult the [package and platform matrix](documentation/dev/packages.md#platform-packages) and the requirements of the selected package, .NET runtime, and workload.

### No claim of fitness for a scenario

SkiaSharp makes **no claim of fitness for any particular scenario or use case.** SkiaSharp exposes the capabilities of upstream Skia; their security and performance characteristics depend on the underlying Skia build, SkiaSharp's integration, and the application environment. Consumers are responsible for evaluating whether **Skia and SkiaSharp** are suitable for their scenario.

### Untrusted input

SkiaSharp renders content using the underlying Skia graphics engine, which processes complex input formats including images and fonts. The core PDF and SVG APIs generate document output; they do not provide general PDF or SVG document input parsers. Applications using separate parsers must also assess those components. Processing **untrusted input** — for example, files or data supplied by end users or third parties — carries the same risks as any native parser: a maliciously crafted input could trigger a vulnerability in the underlying Skia code or its dependencies.

- Applications that render **trusted, first-party content** must still assess their configuration and application-specific risks; trusted provenance is not a blanket security guarantee.
- Applications that process **untrusted input**, or render in **multi-tenant, server-side** scenarios, are responsible for their own threat model. This includes evaluating process isolation or sandboxing for rendering and tracking upstream Skia security advisories. SkiaSharp does not provide an isolation boundary for untrusted content.

This is not a restriction on such use. It is a statement of where responsibility lies, consistent with how .NET libraries treat the processing of untrusted input generally.

## Reporting a security issue

Security issues in SkiaSharp should be reported through the Microsoft Security Response Center (MSRC) at [https://msrc.microsoft.com/](https://msrc.microsoft.com/). Please do not report security issues through public GitHub issues.

Reports are triaged through MSRC's standard process. Issues determined to originate in the underlying Skia code are coordinated with the upstream Skia maintainers and addressed as described under [How fixes are delivered](#how-fixes-are-delivered).

## References

- [Chrome release channels](https://developer.chrome.com/docs/web-platform/chrome-release-channels) and [Chrome Enterprise release channels](https://support.google.com/chrome/a/answer/9027636) — channel definitions, including Stable, Beta, and Extended Stable.
- [Chrome's two-week release cycle](https://developer.chrome.com/blog/chrome-two-week-release) and [Extended Stable channel](https://support.google.com/chrome/a/answer/16942104) — current release cadence and milestone selection.
- [Chromium Dashboard](https://chromiumdash.appspot.com/releases) — the live, authoritative mapping of Chromium milestones to release channels and versions, maintained by Google.
