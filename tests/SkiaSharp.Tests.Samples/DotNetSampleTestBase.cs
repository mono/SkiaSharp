using SkiaSharp.Tests.Samples.Utils;

namespace SkiaSharp.Tests.Samples;

// Prepares and builds each sample in one owned workspace.
public abstract class DotNetSampleTestBase : IDisposable
{
    private SampleWorkspace? workspace;
    private string? preparedFolder;
    private readonly string samplesDir;

    protected DotNetSampleTestBase()
        : this(Repo.SamplesDir)
    {
    }

    protected DotNetSampleTestBase(string samplesDir)
    {
        this.samplesDir = samplesDir;
    }

    protected SampleWorkspace PrepareSample(string folder)
    {
        if (workspace is not null && preparedFolder != folder)
            throw new InvalidOperationException("A test case may only prepare one sample workspace.");

        preparedFolder = folder;
        workspace ??= new SampleWorkspace(folder, samplesDir, Repo.PackagesDir, Repo.WorkspacesDir, Repo.ArtifactsDir);
        return workspace;
    }

    protected async Task<SampleWorkspace> BuildSample(string folder, string solution, DotNetOptions? options = null)
    {
        options ??= new();
        options.Validate();
        var prepared = PrepareSample(folder);

        var project = Path.Combine(prepared.Root, "samples", folder, solution);
        if (!File.Exists(project))
            throw new FileNotFoundException("Selected sample solution is missing", project);

        var diagnostics = Path.Combine(prepared.DiagnosticsRoot, "builds", folder, Path.GetFileNameWithoutExtension(solution), options.Configuration);
        if (options.Framework is not null)
            diagnostics = Path.Combine(diagnostics, options.Framework);

        await DotNet.GetVersion(prepared);

        await DotNet.Build(prepared, project, diagnostics, options);
        return prepared;
    }

    private protected async Task RunSample(string folder, IEnumerable<string> arguments, Func<DotNetRunningApp, string, Task> test)
    {
        folder = folder.Replace('\\', '/').Replace('/', Path.DirectorySeparatorChar);
        var sample = SampleLookup.Discover(Repo.SamplesDir, SampleLookup.HostPlatform)
            .Single(sample => sample.Folder == folder && !sample.Kind.HasFlag(SampleLookup.EntryKind.Docker));
        var options = new DotNetOptions();
        var workspace = await BuildSample(folder, sample.FileName, options);
        var project = Path.Combine(workspace.Root, "samples", folder, "SkiaSharpSample", "SkiaSharpSample.csproj");
        await DotNet.Run(workspace, project, arguments, app => test(app, project), options);
    }

    // Samples do not opt into AOT themselves; these tests enable NativeAOT and make
    // every trimming and AOT warning an error so regressions fail the build.
    private protected static readonly IReadOnlyDictionary<string, string> NativeAotProperties = new Dictionary<string, string>
    {
        ["PublishAot"] = "true",
        ["ILLinkTreatWarningsAsErrors"] = "true",
        ["IlcTreatWarningsAsErrors"] = "true",
        ["TrimmerSingleWarn"] = "false",
    };

    // Browser WebAssembly cannot use NativeAOT, so these tests enable Mono AOT
    // instead, again making every trimming warning an error.
    private protected static readonly IReadOnlyDictionary<string, string> WasmAotProperties = new Dictionary<string, string>
    {
        ["RunAOTCompilation"] = "true",
        ["ILLinkTreatWarningsAsErrors"] = "true",
        ["TrimmerSingleWarn"] = "false",
    };

    // Mono is the browser default through .NET 11; CoreCLR reads package link inputs differently.
    private protected static readonly IReadOnlyDictionary<string, string> WasmCoreClrProperties = new Dictionary<string, string>
    {
        ["UseMonoRuntime"] = "false",
    };

    private async Task<(SampleWorkspace Workspace, string Output, string Diagnostics, DotNetOptions Options)> PublishSample(
        string folder, IReadOnlyDictionary<string, string> properties, string name = "publish")
    {
        var options = new DotNetOptions { Properties = properties };
        var workspace = PrepareSample(folder);
        var project = Path.Combine(workspace.Root, "samples", folder, "SkiaSharpSample", "SkiaSharpSample.csproj");
        var diagnostics = Path.Combine(workspace.DiagnosticsRoot, name, folder, options.Configuration);
        var output = Path.Combine(workspace.Root, "publish");

        await DotNet.GetVersion(workspace);
        await DotNet.Publish(workspace, project, diagnostics, output, options);
        return (workspace, output, diagnostics, options);
    }

    // Publishes the sample with NativeAOT and runs the native executable directly.
    private protected async Task RunNativeAotSample(string folder, IEnumerable<string> arguments, Func<DotNetRunningApp, string, Task> test)
    {
        folder = folder.Replace('\\', '/').Replace('/', Path.DirectorySeparatorChar);
        var (workspace, output, _, options) = await PublishSample(folder, NativeAotProperties);

        var executable = Path.Combine(output, OperatingSystem.IsWindows() ? "SkiaSharpSample.exe" : "SkiaSharpSample");
        if (!File.Exists(executable))
            throw new FileNotFoundException("The published sample has no native executable", executable);
        if (File.Exists(Path.Combine(output, "SkiaSharpSample.dll")))
            throw new InvalidOperationException($"The published sample contains a managed assembly, so it was not compiled with NativeAOT: {output}");

        var runDiagnostics = Path.Combine(workspace.DiagnosticsRoot, "run");
        Directory.CreateDirectory(runDiagnostics);
        using var process = ProcessRunner.Start(executable, arguments, output, start => DotNet.ConfigureProcess(start, workspace));
        var app = new DotNetRunningApp(process, runDiagnostics, options.Timeout);
        await app.Run(() => test(app, output));
    }

    private protected Task RunBrowserSample(string folder, IEnumerable<string> arguments, Func<BrowserRunningApp, Task> test) =>
        RunSample(folder, arguments, (app, _) => BrowserRunningApp.Run(app, test));

    // Publishes the browser sample with Mono AOT and serves its static output.
    private protected async Task RunWasmAotBrowserSample(string folder, Func<BrowserRunningApp, Task> test)
    {
        folder = folder.Replace('\\', '/').Replace('/', Path.DirectorySeparatorChar);

        // Publish without AOT first: switching an existing app to AOT must still apply
        // the trimming changes that the AOT compiler depends on.
        var interpreted = WasmAotProperties.Where(p => p.Key != "RunAOTCompilation").ToDictionary();
        await PublishSample(folder, interpreted, "publish-interpreted");
        var (workspace, output, diagnostics, _) = await PublishSample(folder, WasmAotProperties);

        // Prove the regression surface ran: SkiaSharp itself must be AOT-compiled, not interpreted.
        var log = await File.ReadAllTextAsync(Path.Combine(diagnostics, "publish.stdout.log"));
        if (!log.Contains("SkiaSharp.dll -> SkiaSharp.dll.bc", StringComparison.Ordinal))
            throw new InvalidOperationException($"The published sample did not AOT-compile SkiaSharp.dll; see {diagnostics}");

        var runDiagnostics = Path.Combine(workspace.DiagnosticsRoot, "run");
        Directory.CreateDirectory(runDiagnostics);
        var app = await StaticFileRunningApp.Start(Path.Combine(output, "wwwroot"), runDiagnostics);
        await app.Run(() => BrowserRunningApp.Run(app, test));
    }

    // Publishes the browser sample on CoreCLR and serves its static output.
    private protected async Task RunWasmCoreClrBrowserSample(string folder, Func<BrowserRunningApp, Task> test)
    {
        folder = folder.Replace('\\', '/').Replace('/', Path.DirectorySeparatorChar);
        var (workspace, output, _, _) = await PublishSample(folder, WasmCoreClrProperties);

        // Prove the regression surface ran: the CoreCLR link must include Dawn's JS libraries once, in load order.
        var obj = Path.Combine(workspace.Root, "samples", folder, "SkiaSharpSample", "obj");
        var rsp = Directory.EnumerateFiles(obj, "emcc-link.rsp", SearchOption.AllDirectories)
            .Single(path => path.Contains("for-publish", StringComparison.Ordinal));
        var link = await File.ReadAllTextAsync(rsp);
        if (!link.Contains("libcoreclr_static.a", StringComparison.Ordinal))
            throw new InvalidOperationException($"The published sample was not linked with CoreCLR: {rsp}");
        var libraries = System.Text.RegularExpressions.Regex.Matches(link, @"library_webgpu\w*\.js").Select(m => m.Value);
        string[] expected = ["library_webgpu_enum_tables.js", "library_webgpu_generated_struct_info.js",
            "library_webgpu_generated_sig_info.js", "library_webgpu.js"];
        if (!libraries.SequenceEqual(expected))
            throw new InvalidOperationException($"The CoreCLR link did not include Dawn's JS libraries once, in order: {rsp}");
        if (Directory.EnumerateFiles(output, "library_webgpu*.js", SearchOption.AllDirectories).Any())
            throw new InvalidOperationException($"Dawn's JS libraries are link inputs and must not be published: {output}");

        var runDiagnostics = Path.Combine(workspace.DiagnosticsRoot, "run");
        Directory.CreateDirectory(runDiagnostics);
        var app = await StaticFileRunningApp.Start(Path.Combine(output, "wwwroot"), runDiagnostics);
        await app.Run(() => BrowserRunningApp.Run(app, test));
    }

    public void Dispose() =>
        workspace?.Dispose();
}
