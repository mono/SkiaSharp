# Release Notes

Release notes for SkiaSharp. SkiaSharp ships as NuGet packages whose minor version is the Chrome/Skia milestone it builds on. Two release paths are supported — **stable** for production and **preview** for testing ahead of stable releases. Each path can include multiple supported milestone lines, as listed below. Everything else stays published for reference but is no longer serviced.

## Release cadence

SkiaSharp 4.x follows Chrome's release cycle. Each SkiaSharp minor version corresponds to a Chrome/Skia milestone and progresses through four phases:

| Chromium marker | SkiaSharp release | Purpose |
|---|---|---|
| Earliest Beta | Preview 1 | Merge upstream Skia, ship initial preview |
| Early Stable Cut | Preview 2 | Bug fixes and API additions from preview feedback |
| Stable Cut | RC 1 | Critical bug fixes only, no new features |
| Stable Date | Stable | Ship to NuGet.org, tag and create GitHub Release |

**Schedule for the two milestones currently in flight (m159 and m160), from the [Chromium release schedule](https://chromiumdash.appspot.com/schedule):**

| Date | Chromium marker | SkiaSharp release | Package |
|---|---|---|---|
| Nov 11 | m159 Earliest Beta | Preview 1 | `4.159.0-preview.1` |
| Nov 17 | m159 Early Stable Cut | Preview 2 | `4.159.0-preview.2` |
| Dec 1 | m159 Stable Cut | RC 1 | `4.159.0-rc.1` |
| Dec 2 | m160 Earliest Beta | Preview 1 | `4.160.0-preview.1` |
| Dec 8 | m159 Stable Date | Stable | `4.159.0` |
| Dec 8 | m160 Early Stable Cut | Preview 2 | `4.160.0-preview.2` |
| Dec 15 | m160 Stable Cut | RC 1 | `4.160.0-rc.1` |
| Jan 5 | m160 Stable Date | Stable | `4.160.0` |

Two milestones are always in flight. Stable for one milestone and Preview 2 for the next intentionally share the same release date.

> [!NOTE]
> [Starting with Chrome 153](https://developer.chrome.com/blog/chrome-two-week-release) (September 2026), Chrome ships milestones every two weeks. Each milestone still takes about three weeks from branch point to Stable, so adjacent release trains overlap.

### Versioning

Packages follow the scheme `4.{chrome_milestone}.{patch}` — the middle number **is** the Chrome milestone number. For example, `4.160.0` ships alongside Chrome 160's stable release.

- Preview: `4.160.0-preview.1`, `4.160.0-preview.2`
- Release candidate: `4.160.0-rc.1`
- Stable: `4.160.0`

Prerelease suffixes follow [NuGet semver conventions](https://learn.microsoft.com/nuget/concepts/package-versioning#pre-release-versions).

### Schedule reference

The full Chrome release calendar is published at [Chromium's release schedule](https://chromiumdash.appspot.com/schedule). SkiaSharp milestones are synced automatically from this schedule — check the [GitHub milestones](https://github.com/mono/SkiaSharp/milestones) for upcoming release dates.

## Support overview

- **Stable** — supported stable releases recommended for production apps.
- **Preview** — supported prerelease NuGets for testing ahead of their stable releases.
- **Out of support** — older 3.x / 4.x lines, still listed below for reference but no longer serviced.
- **Obsolete** — SkiaSharp 1.x and 2.x, no longer maintained.

| Path | Version line | Latest release |
|------|--------------|----------------|
| Stable | 4.158.x | [4.158.1](4.158.1.md) |
| Stable | 4.157.x | [4.157.2](4.157.2.md) |
| Stable | 4.156.x | [4.156.4](4.156.4.md) |
| Stable | 4.155.x | [4.155.4](4.155.4.md) |
| Preview | 4.159.x | [4.159.0](4.159.0.md) |

## Supported versions

- **Version 4.159.x** — Preview
  - [Version 4.159.1 (Unreleased)](4.159.1-unreleased.md)
  - [Version 4.159.0 (Unreleased)](4.159.0-unreleased.md)
  - [Version 4.159.0](4.159.0.md)
- **Version 4.158.x** — Stable
  - [Version 4.158.2 (Unreleased)](4.158.2-unreleased.md)
  - [Version 4.158.1](4.158.1.md)
  - [Version 4.158.0](4.158.0.md)
- **Version 4.157.x** — Stable
  - [Version 4.157.3 (Unreleased)](4.157.3-unreleased.md)
  - [Version 4.157.2](4.157.2.md)
  - [Version 4.157.1](4.157.1.md)
  - [Version 4.157.0](4.157.0.md)
- **Version 4.156.x** — Stable
  - [Version 4.156.5 (Unreleased)](4.156.5-unreleased.md)
  - [Version 4.156.4](4.156.4.md)
  - [Version 4.156.3](4.156.3.md)
  - [Version 4.156.2](4.156.2.md)
  - [Version 4.156.1](4.156.1.md)
  - [Version 4.156.0](4.156.0.md)
- **Version 4.155.x** — Stable
  - [Version 4.155.5 (Unreleased)](4.155.5-unreleased.md)
  - [Version 4.155.4](4.155.4.md)
  - [Version 4.155.3](4.155.3.md)
  - [Version 4.155.2](4.155.2.md)
  - [Version 4.155.1](4.155.1.md)
  - [Version 4.155.0](4.155.0.md)

## Out of support

These SkiaSharp 3.x and 4.x lines are no longer supported. They remain available for reference.

<details>
<summary>Show out-of-support releases</summary>

- **Version 4.154.x**
  - [Version 4.154.2 (Unreleased)](4.154.2-unreleased.md)
  - [Version 4.154.1](4.154.1.md)
  - [Version 4.154.0](4.154.0.md)
- **Version 4.153.x**
  - [Version 4.153.4 (Unreleased)](4.153.4-unreleased.md)
  - [Version 4.153.3](4.153.3.md)
  - [Version 4.153.2](4.153.2.md)
  - [Version 4.153.1](4.153.1.md)
  - [Version 4.153.0](4.153.0.md)
- **Version 4.152.x**
  - [Version 4.152.6 (Unreleased)](4.152.6-unreleased.md)
  - [Version 4.152.5](4.152.5.md)
  - [Version 4.152.4](4.152.4.md)
  - [Version 4.152.3](4.152.3.md)
  - [Version 4.152.2](4.152.2.md)
  - [Version 4.152.1](4.152.1.md)
  - [Version 4.152.0](4.152.0.md)
- **Version 4.151.x**
  - [Version 4.151.7 (Unreleased)](4.151.7-unreleased.md)
  - [Version 4.151.6](4.151.6.md)
  - [Version 4.151.5](4.151.5.md)
  - [Version 4.151.4](4.151.4.md)
  - [Version 4.151.3](4.151.3.md)
  - [Version 4.151.2](4.151.2.md)
  - [Version 4.151.1](4.151.1.md)
  - [Version 4.151.0](4.151.0.md)
- **Version 4.150.x**
  - [Version 4.150.8 (Unreleased)](4.150.8-unreleased.md)
  - [Version 4.150.7](4.150.7.md)
  - [Version 4.150.6](4.150.6.md)
  - [Version 4.150.5](4.150.5.md)
  - [Version 4.150.4](4.150.4.md)
  - [Version 4.150.3](4.150.3.md)
  - [Version 4.150.2](4.150.2.md)
  - [Version 4.150.1](4.150.1.md)
  - [Version 4.150.0](4.150.0.md)
- **Version 4.148.x**
  - [Version 4.148.1 (Unreleased)](4.148.1-unreleased.md)
  - [Version 4.148.0](4.148.0.md)
- **Version 4.147.x**
  - [Version 4.147.0](4.147.0.md)
- **Version 3.119.x**
  - [Version 3.119.5 (Unreleased)](3.119.5-unreleased.md)
  - [Version 3.119.4](3.119.4.md)
  - [Version 3.119.3](3.119.3.md)
  - [Version 3.119.2](3.119.2.md)
  - [Version 3.119.1](3.119.1.md)
  - [Version 3.119.0](3.119.0.md)
- **Version 3.118.x**
  - [Version 3.118.0](3.118.0.md)
- **Version 3.116.x**
  - [Version 3.116.1](3.116.1.md)
  - [Version 3.116.0](3.116.0.md)
- **Version 3.0.x**
  - [Version 3.0.0](3.0.0.md)

</details>

## Obsolete versions

SkiaSharp 1.x and 2.x are obsolete and no longer maintained.

<details>
<summary>Show obsolete releases</summary>

- **Version 2.88.x**
  - [Version 2.88.9](2.88.9.md)
  - [Version 2.88.8](2.88.8.md)
  - [Version 2.88.7](2.88.7.md)
  - [Version 2.88.6](2.88.6.md)
  - [Version 2.88.5](2.88.5.md)
  - [Version 2.88.4](2.88.4.md)
  - [Version 2.88.3](2.88.3.md)
  - [Version 2.88.2](2.88.2.md)
  - [Version 2.88.1](2.88.1.md)
  - [Version 2.88.0](2.88.0.md)
- **Version 2.80.x**
  - [Version 2.80.4](2.80.4.md)
  - [Version 2.80.3](2.80.3.md)
  - [Version 2.80.2](2.80.2.md)
  - [Version 2.80.1](2.80.1.md)
  - [Version 2.80.0](2.80.0.md)
- **Version 1.68.x**
  - [Version 1.68.3](1.68.3.md)
  - [Version 1.68.2.1](1.68.2.1.md)
  - [Version 1.68.2](1.68.2.md)
  - [Version 1.68.1.1](1.68.1.1.md)
  - [Version 1.68.1](1.68.1.md)
  - [Version 1.68.0](1.68.0.md)
- **Version 1.60.x**
  - [Version 1.60.3](1.60.3.md)
  - [Version 1.60.2](1.60.2.md)
  - [Version 1.60.1](1.60.1.md)
  - [Version 1.60.0](1.60.0.md)
- **Version 1.59.x**
  - [Version 1.59.3](1.59.3.md)
  - [Version 1.59.2](1.59.2.md)
  - [Version 1.59.1.1](1.59.1.1.md)
  - [Version 1.59.1](1.59.1.md)
  - [Version 1.59.0](1.59.0.md)
- **Version 1.58.x**
  - [Version 1.58.1.1](1.58.1.1.md)
  - [Version 1.58.1](1.58.1.md)
  - [Version 1.58.0](1.58.0.md)
- **Version 1.57.x**
  - [Version 1.57.1](1.57.1.md)
  - [Version 1.57.0](1.57.0.md)
- **Version 1.56.x**
  - [Version 1.56.2](1.56.2.md)
  - [Version 1.56.1](1.56.1.md)
  - [Version 1.56.0](1.56.0.md)
- **Version 1.55.x**
  - [Version 1.55.1](1.55.1.md)
  - [Version 1.55.0](1.55.0.md)
- **Version 1.54.x**
  - [Version 1.54.1.1](1.54.1.1.md)
  - [Version 1.54.1](1.54.1.md)
  - [Version 1.54.0](1.54.0.md)
- **Version 1.53.x**
  - [Version 1.53.2](1.53.2.md)
  - [Version 1.53.1.2](1.53.1.2.md)
  - [Version 1.53.1.1](1.53.1.1.md)
  - [Version 1.53.1](1.53.1.md)
  - [Version 1.53.0](1.53.0.md)
- **Version 1.49.x**
  - [Version 1.49.4](1.49.4.md)
  - [Version 1.49.3](1.49.3.md)
  - [Version 1.49.2.1](1.49.2.1.md)
  - [Version 1.49.2](1.49.2.md)
  - [Version 1.49.1](1.49.1.md)
  - [Version 1.49.0](1.49.0.md)

</details>
