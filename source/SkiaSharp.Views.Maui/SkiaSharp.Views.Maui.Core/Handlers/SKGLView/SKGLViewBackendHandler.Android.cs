using Android.Opengl;
using Microsoft.Maui;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using SkiaSharp.Views.Android;
using SkiaSharp.Views.Maui.Platform;

namespace SkiaSharp.Views.Maui.Handlers
{
	// The default handler of SKGLView on Android: an SKGpuView draws with Vulkan where the device offers it and with
	// OpenGL ES otherwise (ISKGLView.Backend). Apps registering SKGLViewHandler themselves keep the OpenGL ES handler.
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
		private SKTouchHandler? touchHandler;
		// read on the render thread: copied here on the UI thread
		private volatile bool ignorePixelScaling;
		private float density = 1;

		public SKGLViewBackendHandler()
			: base(Mapper, CommandMapper)
		{
		}

		protected override SKGpuView CreatePlatformView() =>
			new SKGpuView(Context) { Backend = VirtualView?.Backend };

		protected override void ConnectHandler(SKGpuView platformView)
		{
			density = Context?.Resources?.DisplayMetrics?.Density ?? 1;
			platformView.PaintSurface += OnPaintSurface;

			base.ConnectHandler(platformView);
		}

		protected override void DisconnectHandler(SKGpuView platformView)
		{
			touchHandler?.Detach(platformView);
			touchHandler = null;

			platformView.PaintSurface -= OnPaintSurface;

			// the surface goes with the platform view: its context must not be reported after this
			if (lastGRContext != null)
			{
				lastGRContext = null;
				VirtualView?.OnGRContextChanged(null);
			}

			base.DisconnectHandler(platformView);
		}

		public static void OnInvalidateSurface(SKGLViewBackendHandler handler, ISKGLView view, object? args)
		{
			if (handler?.PlatformView == null)
				return;

			if (handler.PlatformView.RenderMode == Rendermode.WhenDirty)
				handler.PlatformView.RequestRender();
		}

		public static void MapIgnorePixelScaling(SKGLViewBackendHandler handler, ISKGLView view)
		{
			if (handler == null)
				return;

			handler.ignorePixelScaling = view.IgnorePixelScaling;
			handler.PlatformView?.RequestRender();
		}

		public static void MapHasRenderLoop(SKGLViewBackendHandler handler, ISKGLView view)
		{
			if (handler?.PlatformView == null)
				return;

			handler.PlatformView.RenderMode = view.HasRenderLoop
				? Rendermode.Continuously
				: Rendermode.WhenDirty;
		}

		public static void MapBackend(SKGLViewBackendHandler handler, ISKGLView view)
		{
			if (handler?.PlatformView == null)
				return;

			handler.PlatformView.Backend = view.Backend;
		}

		public static void MapEnableTouchEvents(SKGLViewBackendHandler handler, ISKGLView view)
		{
			if (handler?.PlatformView == null)
				return;

			handler.touchHandler ??= new SKTouchHandler(
				args => view.OnTouch(args),
				(x, y) => handler.OnGetScaledCoord(x, y));

			handler.touchHandler?.SetEnabled(handler.PlatformView, view.EnableTouchEvents);
		}

		private void OnPaintSurface(object? sender, Android.SKPaintGLSurfaceEventArgs e)
		{
			var view = VirtualView;
			if (ignorePixelScaling)
			{
				var userVisibleSize = new SKSizeI((int)(e.Info.Width / density), (int)(e.Info.Height / density));
				e.Surface.Canvas.Scale(density);
				e.Surface.Canvas.Save();
				e = new Android.SKPaintGLSurfaceEventArgs(e.Surface, e.BackendRenderTarget, e.Origin, e.Info.WithSize(userVisibleSize), e.Info);
			}

			var newCanvasSize = e.Info.Size;
			if (lastCanvasSize != newCanvasSize)
			{
				lastCanvasSize = newCanvasSize;
				view?.OnCanvasSizeChanged(newCanvasSize);
			}

			var newGRContext = PlatformView?.GRContext;
			if (lastGRContext != newGRContext)
			{
				lastGRContext = newGRContext;
				view?.OnGRContextChanged(newGRContext);
			}

			view?.OnPaintSurface(new SKPaintGLSurfaceEventArgs(e.Surface, e.BackendRenderTarget, e.Origin, e.Info, e.RawInfo));
		}

		private SKPoint OnGetScaledCoord(double x, double y)
		{
			if (VirtualView?.IgnorePixelScaling == true && Context != null)
			{
				x = Context.FromPixels(x);
				y = Context.FromPixels(y);
			}

			return new SKPoint((float)x, (float)y);
		}
	}
}
