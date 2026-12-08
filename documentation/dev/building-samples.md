# Building and validating samples

The sample suite builds generated applications against produced NuGet packages
and runs supported Console, Web API, browser and Docker samples.

## Prepare packages

Install the repository SDK and required workloads. Docker tests require a
running daemon in Windows-container mode on Windows or Linux-container mode on
macOS/Linux.

Bootstrap before staging packages because bootstrap resets `output/`:

```sh
# Managed-only changes
dotnet cake --target=externals-download
```

Native or Skia changes must build natives from source instead; see
[AGENTS.md](../../AGENTS.md).

Stage all non-symbol packages from one producing build in `output/nugets/`.
Package base versions must match `scripts/VERSIONS.txt`. To download a PR build:

```powershell
$pr = 1234
pwsh scripts/get-skiasharp-pr.ps1 $pr -SuccessfulOnly -Force
New-Item output/nugets -ItemType Directory -Force | Out-Null
Copy-Item "$HOME/.skiasharp/hives/pr-$pr/packages/*.nupkg" output/nugets/
```

Run the suite with the package suffix:

```sh
dotnet cake --target=samples --previewLabel=pr.1234 --buildNumber=26509.10
```

Use `--runGroup=Build`, `--runGroup=Host` or `--runGroup=Docker` for one
execution group. Omit it for the full suite.

## IDE and direct runs

Generate the sample projects once after staging packages:

```sh
dotnet cake --target=samples-generate --previewLabel=pr.1234 --buildNumber=26509.10
dotnet test tests/SkiaSharp.Tests.Samples.slnx \
  -p:TargetFramework=net11.0 -p:TargetFrameworks=net11.0 -- --report-trx
```

Keep both framework properties so the runner uses only .NET 11 dependencies.
Sample projects still build their declared target frameworks.

`BuildSample`, `DotNet.Build` and `DotNet.Run` accept an optional
`DotNetOptions` record for framework, configuration, additional properties,
working directory and timeouts.

## Browser runs

Build the runner and install its matching Chromium:

```sh
dotnet build tests/SkiaSharp.Tests.Samples/SkiaSharp.Tests.Samples.csproj
# Linux only: provision the browser's system libraries
bash scripts/infra/tests/install-chrome.sh --dependencies-only
# Ubuntu 26.04 only: Playwright 1.55 has no Ubuntu 26 browser manifest
export PLAYWRIGHT_HOST_PLATFORM_OVERRIDE=ubuntu24.04-x64
pwsh tests/SkiaSharp.Tests.Samples/bin/Debug/net11.0/playwright.ps1 \
  install chromium
dotnet test tests/SkiaSharp.Tests.Samples/SkiaSharp.Tests.Samples.csproj \
  -- --filter-trait Category=Browser --report-trx
```

Use the Release script path for Release builds. CI installs Playwright's matching
Chromium for Host and unfiltered runs. Filtered runs do not replace the full suite.

Browser sample tests use Playwright's bundled Chromium so the browser revision
matches the Playwright package and screenshot goldens. On Ubuntu 24.04/26.04 or
Azure Linux, install the browser's system libraries with
`scripts/infra/tests/install-chrome.sh --dependencies-only`, then install
Chromium without Playwright's `--with-deps` option. The pinned Playwright version
does not support Ubuntu 26.04's dependency installer or native browser manifest.
For Ubuntu 26.04, Playwright uses its Ubuntu 24.04 Chromium build via
`PLAYWRIGHT_HOST_PLATFORM_OVERRIDE=ubuntu24.04-x64`; the installed `t64`
libraries provide its runtime dependencies. CI sets the override automatically.
Windows and macOS do not need the Linux dependency step. The WASM test job uses
the pinned system Chrome from `scripts/infra/tests/install-chrome.sh`.

## Test groups and diagnostics

| Group | Coverage | CI hosts |
| --- | --- | --- |
| Build | Generated sample compilation and infrastructure checks | Windows, macOS, Linux |
| Host | Console, Web API and browser execution | Windows, macOS, Linux |
| Docker | Container builds and execution | Windows, Linux |

Choose a `RunGroup` by execution target. Each test requires exactly one typed
attribute such as `[RunGroup(SampleRunGroup.Build)]`; place it on the class only
when every test uses the same group.

Keep build, run and infrastructure checks in the existing purpose-based test
classes. Browser and Docker workloads use their existing shared collections.

Find output, binlogs, results and images under
`output/logs/testlogs/samples/` or CI's `sample_logs_*` artifacts. For restore
failures, confirm the generated versions match the staged package set.

## Sample golden images

References live under `tests/Goldens/Samples/{profile}/`. Host profiles are
`mac`, `linux` and `windows`; Docker uses `docker-linux` and `docker-windows`.
Cases use paths such as `Console/output`, `Web/page` and
`Blazor/drawing-drawn`.

The Linux Host references are captured by `Samples linux (Host)` on Azure Linux
3. Font shaping and browser text rasterization depend on the host's fonts and
font configuration, so do not regenerate these references from a generic
Ubuntu host. The full Linux desktop test suite runs in the Ubuntu GPU Docker
image; Docker sample tests use their separate `docker-linux` references. Use
the Linux Host CI output to review or refresh the `linux` sample references.

Use the sample helpers to select the profile:

```csharp
SampleImage.Host("Console/output").Verify(
    GoldenInput.Path(actualPath),
    new(expectedSize: new(800, 600)));

SampleImage.Host("Web/output").Verify(
    GoldenInput.Bytes(png, "output.png"),
    new(expectedSize: new(512, 512)));

await SampleImage.Browser("Blazor/cpu").VerifyAsync(
    GoldenInput.Capture(app.Screenshot),
    cancellationToken: TestContext.Current.CancellationToken);
```

Samples use zero channel tolerance and allow 0.075% differing pixels by
default. Animated GPU pages may use a 6% mean RGBA error limit. Browser
references use the operating-system architecture because Playwright selects its
bundled browser for the host hardware independently of the managed process
architecture.

See [golden-image tests](golden-image-tests.md) for lookup, packaging,
diagnostics and reference review.
