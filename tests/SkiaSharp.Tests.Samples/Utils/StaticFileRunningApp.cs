using System.Collections.Concurrent;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;
using Xunit;

namespace SkiaSharp.Tests.Samples.Utils;

// Serves a published browser app, which has no host process of its own.
internal sealed class StaticFileRunningApp : RunningApp
{
    private readonly WebApplication app;
    private readonly ConcurrentQueue<string> requests;

    private StaticFileRunningApp(WebApplication app, ConcurrentQueue<string> requests, string diagnostics)
        : base(diagnostics)
    {
        this.app = app;
        this.requests = requests;
    }

    internal static async Task<StaticFileRunningApp> Start(string root, string diagnostics)
    {
        if (!File.Exists(Path.Combine(root, "index.html")))
            throw new FileNotFoundException("The published browser app has no index.html", Path.Combine(root, "index.html"));

        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        var app = builder.Build();

        var requests = new ConcurrentQueue<string>();
        app.Use(async (context, next) =>
        {
            var path = context.Request.Path;
            await next(context);
            requests.Enqueue($"{context.Request.Method} {path} {context.Response.StatusCode}");
        });
        var files = new PhysicalFileProvider(Path.GetFullPath(root));
        app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files });
        // The runtime loads files such as ICU .dat data that have no registered content type.
        app.UseStaticFiles(new StaticFileOptions { FileProvider = files, ServeUnknownFileTypes = true });

        await app.StartAsync(TestContext.Current.CancellationToken);
        return new(app, requests, diagnostics);
    }

    internal override Task<Uri> GetAddress() =>
        Task.FromResult(new Uri(Assert.Single(app.Urls)));

    internal override Task<(int ExitCode, string Output, string Error)> WaitForExit() =>
        throw new NotSupportedException("A static file host does not exit on its own.");

    protected override async Task Stop()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        await app.StopAsync(timeout.Token);
        await app.DisposeAsync();
    }

    protected override Task<(string Output, string Error)> ReadOutput() =>
        Task.FromResult((string.Join(Environment.NewLine, requests), ""));
}
