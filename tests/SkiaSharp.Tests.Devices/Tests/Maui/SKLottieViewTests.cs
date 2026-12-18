#nullable enable
using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Internals;
using Xunit;

namespace SkiaSharp.Views.Maui.Controls.Tests;

[Trait("Category", "Lottie")]
public class SKLottieViewTests : SKUITests
{
	private const string Json = """
		{"v":"5.7.4","fr":10,"ip":20,"op":40,"w":32,"h":32,"assets":[],
		 "layers":[
		  {"ty":1,"ind":1,"ip":20,"op":30,"st":0,"sw":32,"sh":32,"sc":"#ff0000",
		   "ks":{"o":{"a":0,"k":100},"r":{"a":0,"k":0},"p":{"a":0,"k":[0,0,0]},"a":{"a":0,"k":[0,0,0]},"s":{"a":0,"k":[100,100,100]}}},
		  {"ty":1,"ind":2,"ip":30,"op":40,"st":0,"sw":32,"sh":32,"sc":"#00ff00",
		   "ks":{"o":{"a":0,"k":100},"r":{"a":0,"k":0},"p":{"a":0,"k":[0,0,0]},"a":{"a":0,"k":[0,0,0]},"s":{"a":0,"k":[100,100,100]}}}]}
		""";

	[UIFact]
	public async Task SourceAssignedBeforeAttachmentLoadsAndDisposesItsStream()
	{
		TrackingStream? opened = null;
		using var view = CreateView();
		view.Source = SKLottieImageSource.FromStream(() => opened = new TrackingStream(Json));
		var loadedOnUi = false;
		view.AnimationLoaded += (_, _) => loadedOnUi = MainThread.IsMainThread;

		await Attach(view);
		await AssertEx.Eventually(() => loadedOnUi, timeout: 5000);
		Assert.Equal(TimeSpan.FromSeconds(2), view.Duration);
		Assert.Equal(10, view.Fps);
		Assert.False(view.IsPlaying);
		Assert.NotNull(opened);
		Assert.True(opened.Disposed);
	}

	[UIFact]
	public async Task SeekThenPlayKeepsTheRequestedPosition()
	{
		using var view = CreateView();
		await Attach(view);
		view.Seek(TimeSpan.FromSeconds(1.5));
		view.Play();

		await AssertEx.Eventually(() => view.IsPlaying && view.Progress >= TimeSpan.FromSeconds(1.5), timeout: 5000);
		Assert.Null(view.LastError);
		view.Stop();
		await AssertEx.Eventually(() => view.Progress == TimeSpan.Zero && !view.IsPlaying, timeout: 5000);
	}

	[UIFact]
	public async Task CompletionHandlerCanReplaceTheSource()
	{
		using var view = CreateView();
		await Attach(view);
		var replacement = Source(Json.Replace("\"fr\":10", "\"fr\":20"));
		var completions = 0;
		var stateCommitted = false;
		var eventOnUi = false;
		view.AnimationCompleted += (_, _) =>
		{
			completions++;
			stateCommitted = view.IsComplete;
			eventOnUi = MainThread.IsMainThread;
			view.Pause();
			view.Source = replacement;
		};
		view.Seek(TimeSpan.FromSeconds(1.95));
		view.Play();

		await AssertEx.Eventually(() => completions == 1 && view.IsAnimationLoaded && view.Fps == 20, timeout: 8000);
		Assert.True(stateCommitted);
		Assert.True(eventOnUi);
		Assert.Equal(TimeSpan.FromSeconds(1), view.Duration);
		Assert.False(view.IsComplete);
		Assert.False(view.IsPlaying);
		Assert.Null(view.LastError);
	}

	[UIFact]
	public async Task CompletionHandlerCanDisposeTheView()
	{
		using var view = CreateView();
		await Attach(view);
		var completed = false;
		view.AnimationCompleted += (_, _) =>
		{
			completed = true;
			view.Dispose();
		};
		view.Seek(TimeSpan.FromSeconds(1.95));
		view.Play();

		await AssertEx.Eventually(() => completed, timeout: 8000);
		Assert.False(view.IsPlaying);
		Assert.False(view.IsAnimationLoaded);
	}

	[UIFact]
	public async Task AStaleSourceResultIsDisposedInsteadOfInstalled()
	{
		var pending = new TaskCompletionSource<Stream>(TaskCreationOptions.RunContinuationsAsynchronously);
		var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		using var view = CreateView();
		view.Source = SKLottieImageSource.FromStream(_ =>
		{
			started.TrySetResult(true);
			return pending.Task;
		});
		CurrentPage.Content = view;
		await view.WaitForLoaded(timeout: 5000);
		await started.Task.WaitAsync(TimeSpan.FromSeconds(5));

		view.Source = Source(Json.Replace("\"fr\":10", "\"fr\":20"));
		await AssertEx.Eventually(() => view.IsAnimationLoaded && view.Fps == 20, timeout: 5000);
		var staleStream = new TrackingStream(Json);
		pending.SetResult(staleStream);

		await AssertEx.Eventually(() => staleStream.Disposed, timeout: 5000);
		Assert.Equal(20, view.Fps);
		Assert.Null(view.LastError);
	}

	[UIFact]
	public async Task CancelledExplicitReloadClearsLoadingAndCanBeRetried()
	{
		var pending = new TaskCompletionSource<Stream>(TaskCreationOptions.RunContinuationsAsynchronously);
		using var view = CreateView();
		await Attach(view);
		view.Source = SKLottieImageSource.FromStream(token => pending.Task.WaitAsync(token));
		using var cancellation = new CancellationTokenSource();
		var load = view.ReloadAsync(cancellation.Token);
		cancellation.Cancel();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => load);
		Assert.False(view.IsLoading);
		Assert.Null(view.LastError);

		view.Source = Source(Json);
		await AssertEx.Eventually(() => view.IsAnimationLoaded, timeout: 5000);
		Assert.Null(view.LastError);
	}

	[UIFact]
	public async Task InvalidJsonReportsAnErrorAndExplicitReloadFaults()
	{
		using var view = CreateView();
		await Attach(view);
		var failedOnUi = false;
		view.AnimationFailed += (_, e) => failedOnUi = MainThread.IsMainThread && e.Exception is InvalidDataException;
		view.Source = Source("{broken");
		await AssertEx.Eventually(() => failedOnUi, timeout: 5000);

		Assert.False(view.IsAnimationLoaded);
		Assert.NotNull(view.LastError);
		await Assert.ThrowsAsync<InvalidDataException>(() => view.ReloadAsync());
		Assert.False(view.IsLoading);
	}

	[UIFact]
	public async Task ReloadingAnEmptySourceClearsWithoutCancellingOrFailing()
	{
		using var view = CreateView();
		await Attach(view);
		view.Source = null;
		await view.ReloadAsync();
		Assert.False(view.IsLoading);
		Assert.False(view.IsAnimationLoaded);
		Assert.Null(view.LastError);
		Assert.Equal(TimeSpan.Zero, view.Duration);
	}

	[UIFact]
	public async Task ErrorStatusCallbackCanReplaceTheFailedSource()
	{
		using var view = CreateView();
		await Attach(view);
		var replacement = Source(Json.Replace("\"fr\":10", "\"fr\":20"));
		view.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName == nameof(view.LastError) && view.LastError != null)
				view.Source = replacement;
		};
		view.Source = Source("{invalid");
		await AssertEx.Eventually(() => view.IsAnimationLoaded && view.Fps == 20, timeout: 5000);
		Assert.Null(view.LastError);
		Assert.False(view.IsLoading);
	}

	[UIFact]
	public async Task EmbeddedImageSourceLoadsWithoutExternalAssetResolution()
	{
		using var view = CreateView();
		view.Source = SKLottieImageSource.FromFile(Path.Combine(PathToImages, "lottie-base64_dotnet-bot.json"));
		await Attach(view);
		Assert.True(view.Duration > TimeSpan.Zero);
		Assert.Null(view.LastError);
	}

	[UIFact]
	public async Task InvalidPackagesAndUnresolvedAssetsAreExplicitFailures()
	{
		using var view = CreateView();
		await Attach(view);
		foreach (var json in new[]
		{
			"PK\u0003\u0004",
			Json.Replace("\"assets\":[]", "\"assets\":[{\"id\":\"img\",\"p\":\"missing.png\",\"u\":\"images/\"}]"),
			Json.Replace("\"assets\":[]", "\"assets\":[],\"fonts\":{\"list\":[{\"fName\":\"font\",\"fPath\":\"https://example.invalid/font.ttf\"}]}"),
			Json.Replace("\"assets\":[]", "\"assets\":[],\"chars\":[{}],\"fonts\":{\"list\":[{\"fName\":\"font\",\"fPath\":\"data:font/ttf;base64,AA==\"}]}")
		})
		{
			view.Source = Source(json);
			await Assert.ThrowsAsync<InvalidDataException>(() => view.ReloadAsync());
			Assert.False(view.IsAnimationLoaded);
			Assert.IsType<InvalidDataException>(view.LastError);
		}
	}

	[UIFact]
	public Task ExternalImageIsResolvedAndRendered() => RenderImage(0);

	[UIFact]
	public Task DotLottieV1ImageIsRendered() => RenderImage(1);

	[UIFact]
	public Task DotLottieV2ImageIsRendered() => RenderImage(2);

	private async Task RenderImage(int packageVersion)
	{
		using var bitmap = new SKBitmap(1, 1);
		bitmap.Erase(SKColors.Lime);
		using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
		const string assetJson = """
			{"v":"5.7.4","fr":10,"ip":0,"op":10,"w":32,"h":32,
			 "assets":[{"id":"image","w":32,"h":32,"u":"images/","p":"green.png"}],
			 "layers":[{"ty":2,"ind":1,"refId":"image","ip":0,"op":10,"st":0,
			  "ks":{"o":{"a":0,"k":100},"r":{"a":0,"k":0},"p":{"a":0,"k":[0,0,0]},
			        "a":{"a":0,"k":[0,0,0]},"s":{"a":0,"k":[3200,3200,100]}}}]}
			""";
		var imageBytes = png.ToArray();
		SKLottieImageSource source;
		if (packageVersion == 0)
		{
			source = Source(assetJson);
			source.OpenAsset = (path, _) =>
			{
				Assert.Equal("images/green.png", path);
				return Task.FromResult<Stream>(new MemoryStream(imageBytes));
			};
		}
		else
		{
			using var bytes = new MemoryStream();
			using (var zip = new ZipArchive(bytes, ZipArchiveMode.Create, leaveOpen: true))
			{
				WriteEntry(zip, "manifest.json", $$"""{"version":"{{packageVersion}}","animations":[{"id":"test"}]}""");
				WriteEntry(zip, packageVersion == 1 ? "animations/test.json" : "a/test.json", assetJson);
				using var image = zip.CreateEntry(packageVersion == 1 ? "images/green.png" : "i/green.png").Open();
				image.Write(imageBytes);
			}
			var package = bytes.ToArray();
			source = SKLottieImageSource.FromStream(() => new MemoryStream(package));
		}
		using var view = CreateView();
		view.Source = source;
		var result = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var surface = new SKCanvasView();
		view.ControlTemplate = SurfaceTemplate(surface);
		surface.PaintSurface += (_, e) => CaptureGreen(e.Surface, e.Info, result);
		await Attach(view);
		Assert.True(await result.Task.WaitAsync(TimeSpan.FromSeconds(5)));
	}

	[UIFact]
	public async Task DotLottieSelectsDefaultAndReloadsWhenIdChanges()
	{
		foreach (var version in new[] { "1", "2" })
		{
			var directory = version == "1" ? "animations/" : "a/";
			var initial = version == "2" ? ",\"initial\":{\"animation\":\"second\"}" : ",\"activeAnimationId\":\"second\"";
			using var bytes = new MemoryStream();
			using (var zip = new ZipArchive(bytes, ZipArchiveMode.Create, leaveOpen: true))
			{
				WriteEntry(zip, "manifest.json", $$"""{"version":"{{version}}","animations":[{"id":"first"},{"id":"second"}]{{initial}}}""");
				WriteEntry(zip, directory + "first.json", Json);
				WriteEntry(zip, directory + "second.json", Json.Replace("\"fr\":10", "\"fr\":20"));
			}
			var package = bytes.ToArray();
			var source = SKLottieImageSource.FromStream(() => new MemoryStream(package));
			using var view = CreateView();
			view.Source = source;
			await Attach(view);
			Assert.Equal(20, view.Fps);
			source.AnimationId = "first";
			await AssertEx.Eventually(() => view.IsAnimationLoaded && view.Fps == 10, timeout: 5000);
			source.AnimationId = "missing";
			await Assert.ThrowsAsync<InvalidDataException>(() => view.ReloadAsync());
			Assert.False(view.IsAnimationLoaded);
		}
	}

	[UIFact]
	public async Task ReplacingSourceCancelsPendingAssetResolution()
	{
		using var view = CreateView();
		await Attach(view);
		var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var cancelled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var source = Source(Json.Replace("\"assets\":[]", "\"assets\":[{\"id\":\"img\",\"p\":\"pending.png\"}]"));
		source.OpenAsset = async (_, token) =>
		{
			using var registration = token.Register(() => cancelled.TrySetResult(true));
			started.TrySetResult(true);
			await Task.Delay(Timeout.Infinite, token);
			throw new InvalidOperationException("The pending asset read was not cancelled.");
		};
		view.Source = source;
		await started.Task.WaitAsync(TimeSpan.FromSeconds(5));

		view.Source = Source(Json.Replace("\"fr\":10", "\"fr\":20"));
		Assert.True(await cancelled.Task.WaitAsync(TimeSpan.FromSeconds(5)));
		await AssertEx.Eventually(() => view.IsAnimationLoaded && view.Fps == 20, timeout: 5000);
		Assert.Null(view.LastError);
	}

	private static void WriteEntry(ZipArchive zip, string path, string value)
	{
		using var writer = new StreamWriter(zip.CreateEntry(path).Open(), Encoding.UTF8);
		writer.Write(value);
	}

	[UIFact]
	public async Task UnsafeDuplicateAndOversizedPackageDirectoriesAreRejected()
	{
		using var view = CreateView();
		await Attach(view);
		foreach (var invalid in new[] { "../bad.png", "a/test.json", null })
		{
			using var bytes = new MemoryStream();
			using (var zip = new ZipArchive(bytes, ZipArchiveMode.Create, leaveOpen: true))
			{
				WriteEntry(zip, "manifest.json", """{"version":"2","animations":[{"id":"test"}]}""");
				WriteEntry(zip, "a/test.json", Json);
				if (invalid != null)
					zip.CreateEntry(invalid);
				else
					for (var i = 0; i < 1024; i++)
						zip.CreateEntry($"i/{i}.png");
			}
			var package = bytes.ToArray();
			view.Source = SKLottieImageSource.FromStream(() => new MemoryStream(package));
			await Assert.ThrowsAsync<InvalidDataException>(() => view.ReloadAsync());
			Assert.False(view.IsAnimationLoaded);
		}
	}

	[UIFact]
	public async Task ProgressPublicationDoesNotDiscardAReentrantSeek()
	{
		using var view = CreateView();
		await Attach(view);
		var changed = false;
		view.PropertyChanged += (_, e) =>
		{
			if (!changed && e.PropertyName == nameof(view.Progress) && view.Progress > TimeSpan.Zero)
			{
				changed = true;
				view.Seek(TimeSpan.FromSeconds(1.5));
				view.Pause();
			}
		};
		view.Play();

		await AssertEx.Eventually(() => changed && !view.IsPlaying && view.Progress == TimeSpan.FromSeconds(1.5), timeout: 5000);
		Assert.Null(view.LastError);
	}

	[UIFact]
	public async Task HiddenAncestorSuspendsAndResumingDoesNotConsumeHiddenTime()
	{
		using var view = CreateView();
		view.RepeatCount = -1;
		var parent = new Grid();
		parent.Children.Add(view);
		CurrentPage.Content = parent;
		await view.WaitForLoaded(timeout: 5000);
		await AssertEx.Eventually(() => view.IsAnimationLoaded, timeout: 5000);
		view.Play();
		await AssertEx.Eventually(() => view.IsPlaying && view.Progress > TimeSpan.Zero, timeout: 5000);
		parent.IsVisible = false;
		await AssertEx.Eventually(() => !view.IsPlaying, timeout: 5000);
		var position = view.Progress;
		await Task.Delay(150);
		Assert.Equal(position, view.Progress);

		parent.IsVisible = true;
		await AssertEx.Eventually(() => view.IsPlaying, timeout: 5000);
		view.Pause();
		Assert.Null(view.LastError);
	}

	[UIFact]
	public async Task DetachingAndReattachingReloadsWithoutPermanentDisposal()
	{
		using var view = CreateView();
		await Attach(view);
		CurrentPage.Content = new Label { Text = "Detached" };
		await AssertEx.Eventually(() => !view.IsLoaded && !view.IsPlaying, timeout: 5000);

		CurrentPage.Content = view;
		await view.WaitForLoaded(timeout: 5000);
		await AssertEx.Eventually(() => view.IsAnimationLoaded, timeout: 5000);
		view.Seek(TimeSpan.FromSeconds(1.5));
		Assert.Null(view.LastError);
	}

	[UIFact]
	public async Task SoftwareTemplateRendersTheRequestedFrame()
	{
		using var view = CreateView();
		var surface = new SKCanvasView();
		view.ControlTemplate = SurfaceTemplate(surface);
		await Attach(view);
		var result = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		surface.PaintSurface += (_, e) => CaptureGreen(e.Surface, e.Info, result);
		view.Seek(TimeSpan.FromSeconds(1.5));
		Assert.True(await result.Task.WaitAsync(TimeSpan.FromSeconds(5)));
		Assert.Null(view.LastError);
	}

	[UIFact]
	public async Task GpuTemplateRendersAndCanReturnToSoftware()
	{
		using var view = CreateView();
		var surface = new SKGLView();
#if IOS
		// GLKit's default multisampled renderbuffer cannot be read directly.
		// A non-MSAA drawable lets this test verify pixels on the real GL handler.
		surface.HandlerChanged += (_, _) =>
		{
			if (surface.Handler?.PlatformView is GLKit.GLKView nativeSurface)
				nativeSurface.DrawableMultisample = GLKit.GLKViewDrawableMultisample.None;
		};
#endif
		view.ControlTemplate = SurfaceTemplate(surface);
		await Attach(view);
		var result = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		surface.PaintSurface += (_, e) => CaptureGreen(e.Surface, e.Info, result);
		view.Seek(TimeSpan.FromSeconds(1.5));
		Assert.True(await result.Task.WaitAsync(TimeSpan.FromSeconds(8)));

		view.Play();
		await AssertEx.Eventually(() => surface.HasRenderLoop, timeout: 5000);
		var software = new SKCanvasView();
		view.ControlTemplate = SurfaceTemplate(software);
		await AssertEx.Eventually(() => !surface.HasRenderLoop, timeout: 5000);
		view.Pause();
		Assert.Null(view.LastError);
	}

	[UIFact]
	public async Task InvalidPlaybackPropertiesAreRejected()
	{
		using var view = CreateView();
		await Attach(view);
		Assert.ThrowsAny<ArgumentException>(() => view.AnimationSpeed = double.NaN);
		Assert.ThrowsAny<ArgumentException>(() => view.RepeatCount = -2);
		Assert.ThrowsAny<ArgumentException>(() => view.PlaybackRange = default(SKLottiePlaybackRange));
		Assert.ThrowsAny<ArgumentException>(() => view.PlaybackRange =
			new SKLottiePlaybackRange(TimeSpan.Zero, TimeSpan.FromSeconds(3)));
		Assert.Null(view.PlaybackRange);
	}

	private static SKLottieView CreateView() => new()
	{
		Source = Source(Json),
		IsAnimationEnabled = false,
		WidthRequest = 160,
		HeightRequest = 160,
		AutomationId = "LottieUnderTest"
	};

	private async Task Attach(SKLottieView view)
	{
		CurrentPage.Content = view;
		await view.WaitForLoaded(timeout: 5000);
		await view.WaitForLayout(timeout: 5000);
		await AssertEx.Eventually(() => view.IsAnimationLoaded || view.LastError != null, timeout: 5000);
		Assert.Null(view.LastError);
		Assert.True(view.IsAnimationLoaded);
	}

	private static SKLottieImageSource Source(string json) =>
		SKLottieImageSource.FromStream(() => new MemoryStream(Encoding.UTF8.GetBytes(json)));

	private static ControlTemplate SurfaceTemplate(View surface) => new(() =>
	{
		var root = new Grid();
		var names = new NameScope();
		NameScope.SetNameScope(root, names);
		((INameScope)names).RegisterName("PART_DrawingSurface", surface);
		root.Children.Add(surface);
		return root;
	});

	private static void CaptureGreen(SKSurface surface, SKImageInfo info, TaskCompletionSource<bool> result)
	{
		if (result.Task.IsCompleted)
			return;
		try
		{
			using var bitmap = new SKBitmap(new SKImageInfo(info.Width, info.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
			if (!surface.ReadPixels(bitmap.Info, bitmap.GetPixels(), bitmap.RowBytes, 0, 0))
				throw new InvalidOperationException("The drawing surface could not read back its pixels.");
			if (bitmap.GetPixel(bitmap.Width / 2, bitmap.Height / 2) == SKColors.Lime)
				result.TrySetResult(true);
		}
		catch (Exception error)
		{
			result.TrySetException(error);
		}
	}

	private sealed class TrackingStream(string json) : MemoryStream(Encoding.UTF8.GetBytes(json))
	{
		public bool Disposed { get; private set; }
		protected override void Dispose(bool disposing)
		{
			Disposed = true;
			base.Dispose(disposing);
		}
	}
}
