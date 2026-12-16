#if ANDROID || (IOS && !MACCATALYST)
#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Xaml;
using Microsoft.Maui.Hosting;
using SkiaSharp.Tests;
using SkiaSharp.Views.Maui.Controls.Hosting;
using SkiaSharp.Views.Maui.Handlers;
using Xunit;

namespace SkiaSharp.Views.Maui.Controls.Tests;

public class SKGLViewBackendTests : SKUITests
{
#if ANDROID
	private const GRBackend PlatformDefault = GRBackend.Vulkan;
	private const GRBackend PlatformFallback = GRBackend.OpenGL;
	private const GRBackend Unsupported = GRBackend.Metal;
	private static readonly Type GpuViewType = typeof(SkiaSharp.Views.Android.SKGpuView);
	// Vulkan 1.1 hardware on a real device; emulators (QEMU) draw with OpenGL ES even when they report Vulkan
	private static bool DefaultIsAvailable() =>
		global::Android.App.Application.Context.PackageManager!.HasSystemFeature(global::Android.Content.PM.PackageManager.FeatureVulkanHardwareVersion, 0x401000)
		&& global::Android.OS.Build.Hardware is not ("ranchu" or "goldfish");
#else
	private const GRBackend PlatformDefault = GRBackend.Metal;
	private const GRBackend PlatformFallback = GRBackend.OpenGL;
	private const GRBackend Unsupported = GRBackend.Vulkan;
	private static readonly Type GpuViewType = typeof(SkiaSharp.Views.iOS.SKGpuView);
	private static bool DefaultIsAvailable() => Metal.MTLDevice.SystemDefault != null;
#endif

	[UIFact]
	public void UseSkiaSharpRegistersBackendHandler()
	{
		var handlerType = GetHandlerType(MauiApp.CreateBuilder().UseSkiaSharp());

		Assert.Equal("SKGLViewBackendHandler", handlerType.Name);
	}

	[UIFact]
	public void RegisteringSKGLViewHandlerAfterUseSkiaSharpKeepsIt()
	{
		var handlerType = GetHandlerType(MauiApp.CreateBuilder()
			.UseSkiaSharp()
#pragma warning disable CA1422
			.ConfigureMauiHandlers(handlers => handlers.AddHandler<SKGLView, SKGLViewHandler>()));
#pragma warning restore CA1422

#pragma warning disable CA1422
		Assert.Equal(typeof(SKGLViewHandler), handlerType);
#pragma warning restore CA1422
	}

	[UIFact]
	public void XamlSetsBackend()
	{
		var view = new SKGLView().LoadFromXaml(
			"<SKGLView xmlns=\"clr-namespace:SkiaSharp.Views.Maui.Controls;assembly=SkiaSharp.Views.Maui.Controls\" Backend=\"OpenGL\" />");

		Assert.Equal(GRBackend.OpenGL, view.Backend);
		Assert.Null(new SKGLView().Backend);
	}

	[UIFact]
	public async Task DefaultBackendDrawsWithPlatformDefault()
	{
		var backend = await DrawAndGetBackend(null);

		// a device that can draw with the default must draw with it, not silently with OpenGL ES
		Assert.Equal(DefaultIsAvailable() ? PlatformDefault : PlatformFallback, backend);
	}

	[UIFact]
	public async Task OpenGLBackendDrawsWithOpenGL()
	{
		Assert.Equal(GRBackend.OpenGL, await DrawAndGetBackend(GRBackend.OpenGL));
	}

	[UIFact]
	public async Task UnsupportedBackendFollowsPlatformDefault()
	{
		Assert.Equal(await DrawAndGetBackend(null), await DrawAndGetBackend(Unsupported));
	}

	[UIFact]
	public async Task ChangingBackendWhileShownDrawsWithNewBackend()
	{
		var view = new SKGLView { HasRenderLoop = true };
		var firstPaint = new TaskCompletionSource<GRBackend?>(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource<GRBackend?>? glPaint = null;
		view.PaintSurface += (s, e) =>
		{
			e.Surface.Canvas.Clear(SKColors.Red);
			// the backend of the context drawing this frame, not the requested one
			var actual = e.Surface.Context?.Backend;
			firstPaint.TrySetResult(actual);
			if (actual == GRBackend.OpenGL)
				Volatile.Read(ref glPaint)?.TrySetResult(actual);
		};

		var page = new ContentPage { Content = view };
		await CurrentPage.Navigation.PushAsync(page);
		try
		{
			await view.WaitForLoaded();
			await view.WaitForLayout();

			Assert.IsAssignableFrom(GpuViewType, view.Handler!.PlatformView);
			Assert.Equal(DefaultIsAvailable() ? PlatformDefault : PlatformFallback, await firstPaint.Task.WaitAsync(TimeSpan.FromSeconds(10)));

			Volatile.Write(ref glPaint, new TaskCompletionSource<GRBackend?>(TaskCreationOptions.RunContinuationsAsynchronously));
			view.Backend = GRBackend.OpenGL;

			Assert.Equal(GRBackend.OpenGL, await glPaint!.Task.WaitAsync(TimeSpan.FromSeconds(10)));
		}
		finally
		{
			await page.Navigation.PopAsync();
		}
	}

	private async Task<GRBackend?> DrawAndGetBackend(GRBackend? requested)
	{
		var view = new SKGLView { Backend = requested, HasRenderLoop = true };
		var painted = new TaskCompletionSource<GRBackend?>(TaskCreationOptions.RunContinuationsAsynchronously);
		view.PaintSurface += (s, e) =>
		{
			e.Surface.Canvas.Clear(SKColors.Red);
			painted.TrySetResult(e.Surface.Context?.Backend);
		};

		var page = new ContentPage { Content = view };
		await CurrentPage.Navigation.PushAsync(page);
		try
		{
			await view.WaitForLoaded();
			await view.WaitForLayout();

			return await painted.Task.WaitAsync(TimeSpan.FromSeconds(10));
		}
		finally
		{
			await page.Navigation.PopAsync();
		}
	}

	private static Type GetHandlerType(MauiAppBuilder builder)
	{
		using var app = builder.Build();
		return app.Services.GetRequiredService<IMauiHandlersFactory>().GetHandlerType(typeof(SKGLView))!;
	}
}
#endif
