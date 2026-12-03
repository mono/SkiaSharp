DirectoryPath ROOT_PATH = MakeAbsolute(Directory("../../.."));

#load "../shared/shared.cake"
#load "../shared/msbuild.cake"
#load "tests-shared.cake"

////////////////////////////////////////////////////////////////////////////////////////////////////
// WINDOWS DEVICE TESTS
////////////////////////////////////////////////////////////////////////////////////////////////////

Task ("Default")
    .Description ("Run all Windows device tests.")
    .Does (() =>
{
    FilePath csproj = $"{ROOT_PATH}/tests/SkiaSharp.Tests.Devices/SkiaSharp.Tests.Devices.csproj";
    DirectoryPath results = $"{ROOT_PATH}/output/logs/testlogs/SkiaSharp.Tests.Devices.windows/{DATE_TIME_STR}";
    var tfm = "net11.0-windows10.0.19041.0";

    var properties = new Dictionary<string, string> {
        // Restrict restore too: --framework alone still restores the other platforms.
        { "TargetFramework", tfm },
        { "TargetFrameworks", tfm },
    };

    var cetMode = Argument("cetMode", EnvironmentVariable("SKIASHARP_TEST_CET_MODE") ?? "");
    if (!string.IsNullOrWhiteSpace(cetMode)) {
        if (SKIP_BUILD)
            throw new Exception("CET mode requires a fresh device test build; do not use --skipBuild.");
        properties["SkiaSharpTestCetMode"] = cetMode;
    }

    RunDeviceRunnersTest(csproj, results, configuration: "Debug", framework: tfm, noBuild: SKIP_BUILD, properties: properties);
});

RunTarget(TARGET);
