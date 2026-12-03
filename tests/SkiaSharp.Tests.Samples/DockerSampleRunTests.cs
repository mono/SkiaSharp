using SkiaSharp.Tests.Shared;
using SkiaSharp.Tests.Samples.Utils;
using Xunit;

namespace SkiaSharp.Tests.Samples;

[Trait("Category", "Docker")]
[RunGroup(SampleRunGroup.Docker)]
[Collection(nameof(DockerSampleCollection))]
public class DockerSampleRunTests(DockerSampleFixture docker) : DockerSampleTestBase(docker)
{
    [Fact]
    [Trait("Category", "SampleRun")]
    public Task ConsoleSampleRuns() =>
        RunSample("Basic/DockerConsole", ["SkiaSharp", "--output", "output.png"], VerifyConsoleOutput);

    [Fact]
    [Trait("Category", "SampleRun")]
    public Task ConsoleSampleRunsWithNativeAot()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "There is no Windows NativeAOT Dockerfile; Windows Docker hosts run Windows containers.");
        return RunSample("Basic/DockerConsole", "linux-aot.Dockerfile", ["SkiaSharp", "--output", "output.png"], VerifyConsoleOutput);
    }

    private static async Task VerifyConsoleOutput(DockerRunningApp app)
    {
        var result = await app.WaitForExit();
        Assert.Equal(0, result.ExitCode);
        Assert.Contains("Rendering \"SkiaSharp\" to output.png", result.Output);
        Assert.Contains("Saved ", result.Output);

        var image = Path.Combine(app.Diagnostics, "output.png");
        Directory.CreateDirectory(app.Diagnostics);

        var output = OperatingSystem.IsWindows() ? @"C:\app\output.png" : "/app/output.png";
        await app.DownloadFile(output, image);

        SampleImage.Container("Console/output").Verify(
            GoldenInput.Path(image),
            new(expectedSize: new(800, 600)));
    }

    [Fact]
    [Trait("Category", "SampleRun")]
    public Task WebApiSampleReturnsImage() =>
        RunSample("Basic/DockerWebApi", [], async app =>
        {
            using var health = await app.WaitForResponse("/health");
            Assert.Equal(System.Net.HttpStatusCode.OK, health.StatusCode);
            Assert.Equal("text/plain", health.Content.Headers.ContentType?.MediaType);
            Assert.Equal("Healthy", await health.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

            using var response = await app.GetResponse("/api/images");
            Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
            var png = await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
            SampleImage.Container("Web/output").Verify(
                GoldenInput.Bytes(png, "output.png"),
                new(expectedSize: new(800, 600)));
        });
}
