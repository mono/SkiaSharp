# Support Policy (Draft)

## What's covered

This policy covers **SkiaSharp**, the .NET binding for [Google Skia](https://skia.org/) distributed from the [mono/SkiaSharp](https://github.com/mono/SkiaSharp) repository.

SkiaSharp makes Skia's 2D graphics capabilities — the same engine used by Chrome, ChromeOS, and Android — available to .NET applications across the platforms .NET supports.

This is a support policy specific to SkiaSharp. It is not governed by the .NET or .NET MAUI support lifecycles, and it defines its own terms below.

## Components and scope

SkiaSharp and the **Skia** engine it binds are two distinct pieces, and they are supported very differently.

### Skia (the engine)

Skia is Google's 2D graphics engine, developed as part of the Chromium project. SkiaSharp binds it but does not fork or re-implement it. Rendering output, performance, and the native code that produces them are determined by Skia. As a result, SkiaSharp **tracks** upstream Skia — new Skia releases are the source of new native capabilities and fixes — and **does not insulate** consumers from changes in Skia: behavioral changes upstream may surface as behavioral changes in SkiaSharp.

**Skia is not supported by this project.** Its behavior is owned by Google's upstream Skia project; we do not take support cases on the engine's behavior. Native fixes are delivered by moving forward to a Skia version that contains the fix (see [How fixes are delivered](#how-fixes-are-delivered)), never by patching or forking Skia.

### SkiaSharp (the binding)

SkiaSharp is the .NET library that exposes Skia to .NET, and the subject of this policy. For support purposes this includes the binding and its Views and integration packages (for example `SkiaSharp.Views.*` and `SkiaSharp.HarfBuzz`); they are treated as part of SkiaSharp and follow the channel-based support model described below.

**SkiaSharp is supported.** Support covers defects in the SkiaSharp library itself — the managed wrapper, the packaging, and how it surfaces the engine to .NET. Bugs in that layer are ours to fix.

In short: **we support our binding, not Google's engine.** The [No claim of fitness for a scenario](#no-claim-of-fitness-for-a-scenario) statement below follows directly from this boundary.

> **Note — HarfBuzzSharp.** The repository also produces **HarfBuzzSharp**, a .NET binding for the upstream [HarfBuzz](https://harfbuzz.github.io/) text-shaping engine, shipped alongside SkiaSharp as a convenience. **It does not fall under this support policy.** HarfBuzz maintains a stable ABI that rarely changes and is typically backwards compatible, so HarfBuzzSharp does not need the channel-based model used for SkiaSharp. Our only commitment is a **best effort** to keep the HarfBuzzSharp wrapper bound to the latest HarfBuzz release; we offer no guarantees for it.

## Release channels and support lifetime

SkiaSharp follows the [Chrome release channels](https://developer.chrome.com/docs/web-platform/chrome-release-channels) model: it publishes in step with Chrome's releases (at a small lag), and each SkiaSharp channel lines up with the Chrome channel that carries the same upstream Skia milestone. The supported version is always the **latest release in each channel** — there is no separate list of supported versions to maintain.

Chrome moves each Skia milestone through a sequence of channels, and the bar for what changes are accepted rises at each step. The live status of each milestone — which channel it is in, and what merges its branch still accepts — is published by Google on the [Chromium Dashboard branch status](https://chromiumdash.appspot.com/branches). The channels relevant to SkiaSharp are:

- **Beta** — the next milestone, cut and stabilizing ahead of its stable release. Its branch still accepts urgent regressions, release blockers, important security fixes (medium severity or higher), and emergency string changes. This is the milestone that becomes the next Stable.
- **Stable** — the milestone currently shipping to most users. Its branch has an extremely high bar: only urgent regressions, urgent release blockers, and important security fixes (medium severity or higher) requested by the security team.
- **Extended Stable** — the previous milestone, kept available for enterprises that update less often. Its branch accepts **only important security fixes (medium severity or higher)** requested by the security team, applicable to any platform Chrome supports — no features and no routine bug fixes.

> **Note.** Chrome also runs *Dev* and *Canary* development-tip channels ahead of Beta; SkiaSharp does not publish or track these.

SkiaSharp maps its two NuGet channels onto the above:

- **Stable** — production-ready releases. Tracks the Skia milestone in Chrome's **Stable** channel and continues supporting it through **Extended Stable**. Because that range spans two consecutive milestones, two stable releases can be supported at once during a transition: the current one, and the previous one still in Extended Stable (security fixes only).
- **Preview** — early access to the next stable release. Tracks the Skia milestone in Chrome's **Beta** channel — the next Stable — so SkiaSharp stays in step with what is coming. Only the latest Preview is supported.

**How long a release stays supported is determined by Google's release schedule, not by a fixed period that SkiaSharp commits to.** A release is supported while its Skia milestone is still in the Stable or Extended Stable channel; once that milestone leaves the window, the release is superseded by the one tracking the newer milestone and goes out of support. SkiaSharp does not service older releases in parallel beyond the Stable/Extended Stable overlap described above, and does not maintain older major or minor versions alongside the current ones.

Google documents this cadence: Chrome ships a new Stable major release every four weeks (with minor updates every two to three weeks) and updates the Extended Stable channel every eight weeks (see Google's [Chrome release channels](https://support.google.com/chrome/a/answer/9027636) reference). In practice a milestone therefore spends roughly four weeks as the current Stable release and a further four weeks in Extended Stable — roughly eight weeks in the combined window — before it is superseded. These cadences are Google's and may change; this policy states no fixed period of its own and lists no version numbers or dates. The authoritative, current state of each milestone is published by Google on the [Chromium Dashboard](https://chromiumdash.appspot.com/releases), [branch status](https://chromiumdash.appspot.com/branches), and [schedule](https://chromiumdash.appspot.com/schedule). The currently supported releases in each channel, along with their notes, are published on the [SkiaSharp release notes](https://mono.github.io/SkiaSharp/docs/releases) site.

### How fixes are delivered

Because SkiaSharp's native graphics code comes from upstream Skia, security and other native fixes are delivered by **moving a channel forward to a Skia version that contains the fix**, rather than by back-porting individual patches onto an older Skia version. SkiaSharp aims to publish promptly after the corresponding Chrome release but does not commit to a fixed release interval.

### Out of support

When a release is out of support:

- New fixes — security or otherwise — are not provided for that version.
- No further builds are published for that version line.

**"Out of support" does not mean "vulnerable."** SkiaSharp makes no claim about the security state of out-of-support versions. Consumers who require a supported, current build should move to a supported release.

## Versioning and compatibility

A SkiaSharp version is `major.minor.patch` — for example `4.148.0`. The **minor** is the upstream **Skia milestone** the release binds (here, Skia m148), which is what ties the version to the release channels and support window described above.

The **major** is a **signal to consumers that a breaking change may be present** in that release. A major increment can come from either source:

- **Upstream** — a Skia milestone carries a breaking change. This includes not only API-level breaks but **behavioral or rendering changes** we detect coming from upstream Skia. For example, if milestone 152 introduces a breaking change in Skia, it ships as `5.152`.
- **Binding** — SkiaSharp deliberately makes a breaking change in its own API (such as removing an API), independent of Skia. For example, if milestone 155 carries no upstream break but we remove a binding API, the major is still incremented (for example `6.155`).

The major is an **indicator, not the control factor for support**: what a release is supported is governed entirely by its milestone's channel status ([Release channels and support lifetime](#release-channels-and-support-lifetime) above), not by its version number. A higher major number does not, by itself, put an earlier release out of support.

We make a **best effort to detect behavioral or rendering changes** coming from upstream Skia and to signal them with a major increment. However, SkiaSharp does **not guarantee** behavioral or rendering compatibility across versions: rendering behavior is determined by the underlying Skia version, detection is best effort, and output may differ between SkiaSharp releases even without an API change. Consumers who depend on exact rendering output should pin to a specific SkiaSharp version and validate against their own test suite.

## Supported configurations and security considerations

### Supported platform configurations

SkiaSharp provides and tests binaries for the platforms and runtimes that .NET supports — including Windows, macOS, iOS, Mac Catalyst, Android, Tizen, Linux, and the browser via WebAssembly — and integrates with .NET MAUI and other UI frameworks. These are the supported platform configurations.

### No claim of fitness for a scenario

SkiaSharp makes **no claim of fitness for any particular scenario or use case.** SkiaSharp exposes the capabilities of upstream Skia; whether those capabilities — and their security and performance characteristics — are appropriate for a given scenario is determined by Skia itself. Consumers are responsible for evaluating whether **Skia** is suitable for their scenario.

### Untrusted input

SkiaSharp renders content using the underlying Skia graphics engine, which processes complex input formats including images, SVG, PDF, and fonts. Processing **untrusted input** — for example, files or data supplied by end users or third parties — carries the same risks as any native parser: a maliciously crafted input could trigger a vulnerability in the underlying Skia code.

- Applications that render **trusted, first-party content** (the typical case) need no special precautions.
- Applications that process **untrusted input**, or render in **multi-tenant, server-side** scenarios, are responsible for their own threat model. This includes sandboxing the rendering surface and tracking upstream Skia security advisories. SkiaSharp tracks the latest Skia release but does not provide an isolation boundary for untrusted content.

This is not a restriction on such use. It is a statement of where responsibility lies, consistent with how .NET libraries treat the processing of untrusted input generally.

## Reporting a security issue

Security issues in SkiaSharp should be reported through the Microsoft Security Response Center (MSRC) at [https://msrc.microsoft.com/](https://msrc.microsoft.com/). Please do not report security issues through public GitHub issues.

Reports are triaged through MSRC's standard process. Issues determined to originate in the underlying Skia code are coordinated with the upstream Skia maintainers and addressed as described under [How fixes are delivered](#how-fixes-are-delivered).

## References

- [Chrome release channels](https://developer.chrome.com/docs/web-platform/chrome-release-channels) and [Chrome Enterprise release channels](https://support.google.com/chrome/a/answer/9027636) — channel definitions, including Stable, Beta, and Extended Stable.
- [Chromium Dashboard](https://chromiumdash.appspot.com/releases) — the live, authoritative mapping of Chromium milestones to release channels and versions, maintained by Google.
