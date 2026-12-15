using Microsoft.Maui;
using Microsoft.Maui.Handlers;
using SkiaSharp.Views.iOS;
using SkiaSharp.Views.Maui.Platform;
using UIKit;

namespace SkiaSharp.Views.Maui.Handlers
{
	// The default handler of SKGLView on iOS: an SKGpuView draws with Metal, or with OpenGL ES when
	// ISKGLView.Backend asks for it. Apps registering SKGLViewHandler themselves keep the OpenGL ES handler.
	internal partial class SKGLViewBackendHandler : ViewHandler<ISKGLView, SKGpuView>
	{
		public static PropertyMapper<ISKGLView, SKGLViewBackendHandler> Mapper =
			new PropertyMapper<ISKGLView, SKGLViewBackendHandler>(ViewHandler.ViewMapper)
			{
				[nameof(ISKGLView.EnableTouchEvents)] = MapEnableTouchEvents,
				[nameof(ISKGLView.IgnorePixelScaling)] = MapIgnorePixelScaling,
				[nameof(ISKGLView.HasRenderLoop)] = MapHasRenderLoop,
				[nameof(ISKGLView.Backend)] = MapBackend,
			};

		public static CommandMapper<ISKGLView, SKGLViewBackendHandler> CommandMapper =
			new CommandMapper<ISKGLView, SKGLViewBackendHandler>(ViewHandler.ViewCommandMapper)
			{
				[nameof(ISKGLView.InvalidateSurface)] = OnInvalidateSurface,
			};

		private SKSizeI lastCanvasSize;
		private GRContext? lastGRContext;
		private SKTouchHandlerProxy? touchProxy;
		private PaintProxy? paintProxy;

		public SKGLViewBackendHandler()
			: base(Mapper, CommandMapper)
		{
		}

		protected override SKGpuView CreatePlatformView() =>
			new MauiSKGpuView
			{
				Backend = VirtualView?.Backend,
				BackgroundColor = UIColor.Clear,
				Opaque = false,
			};

		protected override void ConnectHandler(SKGpuView platformView)
		{
			paintProxy = new PaintProxy(this);
			platformView.PaintSurface += paintProxy.OnPaintSurface;
			touchProxy = new();
			touchProxy.Connect(VirtualView, platformView);

			base.ConnectHandler(platformView);
		}

		protected override void DisconnectHandler(SKGpuView platformView)
		{
			if (paintProxy != null)
				platformView.PaintSurface -= paintProxy.OnPaintSurface;
			paintProxy = null;
			touchProxy?.Disconnect(platformView);
			touchProxy = null;
			platformView.Paused = true;

			if (lastGRContext != null)
			{
				lastGRContext = null;
				VirtualView?.OnGRContextChanged(null);
			}

			base.DisconnectHandler(platformView);
		}

		public static void OnInvalidateSurface(SKGLViewBackendHandler handler, ISKGLView view, object? args)
		{
			if (handler?.PlatformView is { Paused: true } pv)
				pv.SetNeedsDisplay();
		}

		public static void MapIgnorePixelScaling(SKGLViewBackendHandler handler, ISKGLView view)
		{
			if (handler?.PlatformView is MauiSKGpuView pv)
			{
				pv.IgnorePixelScaling = view.IgnorePixelScaling;
				pv.SetNeedsDisplay();
			}
		}

		public static void MapHasRenderLoop(SKGLViewBackendHandler handler, ISKGLView view)
		{
			if (handler?.PlatformView != null)
				handler.PlatformView.Paused = !view.HasRenderLoop;
		}

		public static void MapBackend(SKGLViewBackendHandler handler, ISKGLView view)
		{
			if (handler?.PlatformView != null)
				handler.PlatformView.Backend = view.Backend;
		}

		public static void MapEnableTouchEvents(SKGLViewBackendHandler handler, ISKGLView view)
		{
			if (handler?.PlatformView != null)
				handler.touchProxy?.UpdateEnableTouchEvents(handler.PlatformView, view.EnableTouchEvents);
		}

		private void OnPaintSurface(object? sender, iOS.SKPaintGLSurfaceEventArgs e)
		{
			if (VirtualView is not { } view)
				return;

			var newCanvasSize = e.Info.Size;
			if (lastCanvasSize != newCanvasSize)
			{
				lastCanvasSize = newCanvasSize;
				view.OnCanvasSizeChanged(newCanvasSize);
			}

			var newGRContext = PlatformView?.GRContext;
			if (lastGRContext != newGRContext)
			{
				lastGRContext = newGRContext;
				view.OnGRContextChanged(newGRContext);
			}

			view.OnPaintSurface(new SKPaintGLSurfaceEventArgs(e.Surface, e.BackendRenderTarget, e.Origin, e.Info, e.RawInfo));
		}

		// The platform view must not hold the handler: a weak proxy, like SKEventProxy in the other Apple handlers
		private sealed class PaintProxy
		{
			private readonly System.WeakReference<SKGLViewBackendHandler> handler;

			public PaintProxy(SKGLViewBackendHandler handler) =>
				this.handler = new System.WeakReference<SKGLViewBackendHandler>(handler);

			public void OnPaintSurface(object? sender, iOS.SKPaintGLSurfaceEventArgs e)
			{
				if (handler.TryGetTarget(out var h))
					h.OnPaintSurface(sender, e);
			}
		}

		private class MauiSKGpuView : SKGpuView
		{
			public bool IgnorePixelScaling { get; set; }

			protected override void OnPaintSurface(iOS.SKPaintGLSurfaceEventArgs e)
			{
				if (IgnorePixelScaling)
				{
					var userVisibleSize = new SKSizeI((int)Bounds.Width, (int)Bounds.Height);
					var canvas = e.Surface.Canvas;
					canvas.Scale((float)ContentScaleFactor);
					canvas.Save();

					e = new iOS.SKPaintGLSurfaceEventArgs(e.Surface, e.BackendRenderTarget, e.Origin, e.Info.WithSize(userVisibleSize), e.Info);
				}

				base.OnPaintSurface(e);
			}
		}
	}
}
