DirectoryPath ROOT_PATH = MakeAbsolute(Directory("../../.."));

#load "../shared/shared.cake"
#load "../shared/msbuild.cake"
#load "tests-shared.cake"

////////////////////////////////////////////////////////////////////////////////////////////////////
// CONTAINER TESTS — run the .NET test suites inside a container
//
// This target is invoked INSIDE a container by the bootstrapper's `docker:` feature
// (docker run <image> ... dotnet cake --target=tests-container). It does NOT build any native
// externals — the prebuilt libSkiaSharp is provided in the mounted repo's output/native (populated
// in CI from the `native` artifact; locally by externals-download).
//
// By default (--suite=console) it runs a single assembly (the cross-platform console suite) rather
// than the full tests-netcore set, so those container images stay minimal (no GTK4 / Vulkan /
// Direct3D dependencies). --suite=full runs the same assemblies as tests-netcore, for images that
// carry the GPU and GTK4 stack (docker/ubuntu-gpu).
//
// --nativePlatform selects which output/native/<platform>/<arch> build to run against. It is passed
// through to the native-asset targets as the SkiaSharp/HarfBuzzSharp NativePlatform MSBuild property,
// so the build copies that platform's library. This is how the Windows container runs against the
// nanoserver build (output/native/nanoserver/x64/libSkiaSharp.dll) and Alpine against the musl build,
// which the OS-derived defaults don't map.
//
//   dotnet cake --target=tests-container --nativePlatform=linux
//   dotnet cake --target=tests-container --nativePlatform=alpine
//   dotnet cake --target=tests-container --nativePlatform=nanoserver
//   dotnet cake --target=tests-container --nativePlatform=linux --suite=full
////////////////////////////////////////////////////////////////////////////////////////////////////

// Which output/native/<platform>/<arch> build to run against. The <arch> is derived from the host
// (OSArchitecture) by the native-asset targets, so only the platform is specified here.
var NATIVE_PLATFORM = Argument("nativePlatform", "");

// Which test assemblies to run: "console" (SkiaSharp.Tests.Console only) or "full" (tests-netcore).
var SUITE = Argument("suite", "console");

Task ("Default")
    .Description ("Run the .NET test suites (for containerized runs).")
    .Does (() =>
{
    CleanDirectories ($"{PACKAGE_CACHE_PATH}/skiasharp*");
    CleanDirectories ($"{PACKAGE_CACHE_PATH}/harfbuzzsharp*");

    var tfm = "net11.0";
    var testAssemblies = SUITE switch {
        "console" => new List<string> {
            "SkiaSharp.Tests.Console",
        },
        "full" => new List<string> {
            "SkiaSharp.Tests.Console",
            "SkiaSharp.Tests.SingletonInit.Console",
            "SkiaSharp.Testing.Tests",
            "SkiaSharp.Vulkan.Tests.Console",
            "SkiaSharp.Direct3D.Tests.Console",
            "SkiaSharp.Views.Gtk4.Tests",
        },
        _ => throw new ArgumentException ($"Unknown test suite '{SUITE}'. Expected 'console' or 'full'."),
    };

    var props = new Dictionary<string, string> {
        // TargetFrameworks (plural) collapses the multi-targeted binding projects to net11.0 only,
        // so the Android/iOS/etc. workloads are never restored/built — keeping the image lean.
        { "TargetFramework", tfm },
        { "TargetFrameworks", tfm },
        // The Windows-only sn.exe re-sign step isn't present in the Nano Server SDK image (and isn't
        // needed to run tests — PublicSign already gives the correct identity for InternalsVisibleTo).
        { "DisableStrongNameSigning", "true" },
    };

    // Select the native build: the native-asset targets copy this platform's library.
    if (!string.IsNullOrEmpty(NATIVE_PLATFORM)) {
        props["SkiaSharpNativePlatform"] = NATIVE_PLATFORM;
        props["HarfBuzzSharpNativePlatform"] = NATIVE_PLATFORM;
    }

    var failedTests = 0;
    foreach (var testAssembly in testAssemblies) {
        var csproj = $"{ROOT_PATH}/tests/{testAssembly}/{testAssembly}.csproj";

        if (!SKIP_BUILD) {
            RunDotNetBuild (csproj, properties: props);
        }

        var results = $"{ROOT_PATH}/output/logs/testlogs/{testAssembly}/{DATE_TIME_STR}/{tfm}";
        try {
            RunDotNetTest (csproj, results, properties: props);
        } catch {
            failedTests++;
            if (THROW_ON_FIRST_TEST_FAILURE)
                throw;
        }
    }

    if (failedTests > 0) {
        throw new Exception ($"There were {failedTests} failed test runs.");
    }

    if (COVERAGE) {
        RunCodeCoverage ($"{ROOT_PATH}/output/logs/testlogs/**/Coverage/**/*.xml", $"{ROOT_PATH}/output/coverage");
    }
});

RunTarget(TARGET);
