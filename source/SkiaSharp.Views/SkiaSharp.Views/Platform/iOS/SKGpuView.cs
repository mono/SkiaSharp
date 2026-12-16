#if __IOS__ && !__MACCATALYST__
#nullable enable

using System;
using System.ComponentModel;
using System.Runtime.Versioning;
using CoreAnimation;
using CoreGraphics;
using Foundation;
using Metal;
using UIKit;

namespace SkiaSharp.Views.iOS
{
	/// <summary>A view that draws a hardware-accelerated <see cref="T:SkiaSharp.SKSurface" /> with Metal, or with OpenGL ES when <see cref="P:SkiaSharp.Views.iOS.SKGpuView.Backend" /> asks for it or Metal is not available.</summary>
	/// <remarks>The view hosts the drawing surface as its only subview and keeps the same events, settings and touch handling whichever backend draws.</remarks>
	[SupportedOSPlatform("ios")]
	[DesignTimeVisible(true)]
	[Register(nameof(SKGpuView))]
	public class SKGpuView : UIView
	{
		private UIView? surfaceView;
		private GRBackend? backend;
		private bool paused;
		private CADisplayLink? displayLink;
		private PaintProxy? paintProxyField;

		private PaintProxy paintProxy => paintProxyField ??= new PaintProxy(this);

		/// <summary>Initializes a new instance of the <see cref="T:SkiaSharp.Views.iOS.SKGpuView" /> class.</summary>
		public SKGpuView()
			: this(CGRect.Empty)
		{
		}

		/// <summary>Initializes a new instance of the <see cref="T:SkiaSharp.Views.iOS.SKGpuView" /> class with the specified frame.</summary>
		/// <param name="frame">The frame used by the view, expressed in iOS points.</param>
		public SKGpuView(CGRect frame)
			: base(frame)
		{
		}

		/// <summary>Initializes a new instance of the <see cref="T:SkiaSharp.Views.iOS.SKGpuView" /> class.</summary>
		/// <param name="p">Pointer to the native object.</param>
		public SKGpuView(IntPtr p)
			: base(new ObjCRuntime.NativeHandle(p))
		{
		}

		/// <inheritdoc />

		/// <summary>Gets or sets the GPU backend to draw with: <see langword="null" /> for the platform default (Metal), <see cref="F:SkiaSharp.GRBackend.Metal" /> or <see cref="F:SkiaSharp.GRBackend.OpenGL" />.</summary>
		/// <remarks>A backend the device cannot use falls back to the platform default. The backend actually used is <see cref="P:SkiaSharp.GRContext.Backend" /> of <see cref="P:SkiaSharp.Views.iOS.SKGpuView.GRContext" />.</remarks>
		public GRBackend? Backend
		{
			get => backend;
			set
			{
				if (backend == value)
					return;
				backend = value;
				if (surfaceView != null && Window != null)
					CreateSurfaceView();
			}
		}

		/// <summary>Gets or sets whether the view stops drawing every display refresh and draws only when <see cref="M:UIKit.UIView.SetNeedsDisplay" /> is called.</summary>
		public bool Paused
		{
			get => paused;
			set
			{
				paused = value;
				ApplyPaused();
			}
		}

		/// <summary>Gets the current canvas size.</summary>
		public SKSize CanvasSize => surfaceView switch
		{
			SKMetalView metal => metal.CanvasSize,
#pragma warning disable CA1422 // OpenGL ES is deprecated on iOS 12+, kept for apps that ask for it
			SKGLView gl => gl.CanvasSize,
#pragma warning restore CA1422
			_ => SKSize.Empty,
		};

		/// <summary>Gets the GPU context used to draw, or <see langword="null" /> before the first frame.</summary>
		public GRContext? GRContext => surfaceView switch
		{
			SKMetalView metal => metal.GRContext,
#pragma warning disable CA1422
			SKGLView gl => gl.GRContext,
#pragma warning restore CA1422
			_ => null,
		};

		/// <summary>Occurs when the surface needs to be redrawn.</summary>
		public event EventHandler<SKPaintGLSurfaceEventArgs>? PaintSurface;

		/// <summary>Implement this to draw on the canvas.</summary>
		/// <param name="e">The event arguments that contain the drawing surface and information.</param>
		protected virtual void OnPaintSurface(SKPaintGLSurfaceEventArgs e) =>
			PaintSurface?.Invoke(this, e);

		/// <inheritdoc />
		public override void SetNeedsDisplay()
		{
			base.SetNeedsDisplay();
			surfaceView?.SetNeedsDisplay();
		}

		/// <inheritdoc />
		public override void MovedToWindow()
		{
			base.MovedToWindow();
			// the drawing surface is made once the view is in a window, after its settings (Backend) are known
			if (Window == null)
				RemoveSurfaceView(); // made again when the view returns to a window
			else if (surfaceView == null)
				CreateSurfaceView();
			else
				ApplyPaused();
		}

		/// <inheritdoc />
		protected override void Dispose(bool disposing)
		{
			if (disposing)
				RemoveSurfaceView();
			base.Dispose(disposing);
		}

		private void CreateSurfaceView()
		{
			RemoveSurfaceView();

			UIView view;
			if (backend != GRBackend.OpenGL && CanUseMetal())
			{
				var metal = new SKMetalView(Bounds) { Opaque = false, BackgroundColor = UIColor.Clear };
				metal.PaintSurface += paintProxy.OnMetal;
				view = metal;
			}
			else
			{
#pragma warning disable CA1422
				var gl = new SKGLView(Bounds) { Opaque = false, BackgroundColor = UIColor.Clear };
				gl.PaintSurface += paintProxy.OnGL;
#pragma warning restore CA1422
				view = gl;
			}

			view.AutoresizingMask = UIViewAutoresizing.FlexibleDimensions;
			view.UserInteractionEnabled = false; // touches go to this view
			surfaceView = view;
			AddSubview(view);
			ApplyPaused();
		}

		private static bool? canUseMetal;

		// chosen when the surface is made: a Metal device with a command queue and a Skia context made on it.
		// A Metal failure after drawing started does not switch to OpenGL ES.
		private static bool CanUseMetal()
		{
			if (canUseMetal is { } known)
				return known;
			canUseMetal = false;
			var device = MTLDevice.SystemDefault;
			if (device == null)
				return false;
			using var queue = device.CreateCommandQueue();
			if (queue == null)
				return false;
			using var backendContext = new GRMtlBackendContext { Device = device, Queue = queue };
			using var context = GRContext.CreateMetal(backendContext);
			canUseMetal = context != null;
			return canUseMetal.Value;
		}

		private void RemoveSurfaceView()
		{
			StopDisplayLink();

			var view = surfaceView;
			if (view == null)
				return;
			surfaceView = null;

			switch (view)
			{
				case SKMetalView metal:
					metal.PaintSurface -= paintProxy.OnMetal;
					break;
#pragma warning disable CA1422
				case SKGLView gl:
					gl.PaintSurface -= paintProxy.OnGL;
					break;
#pragma warning restore CA1422
			}

			view.RemoveFromSuperview();
			view.Dispose();
		}

		private void ApplyPaused()
		{
			switch (surfaceView)
			{
				case SKMetalView metal:
					// no drawing outside a window
					metal.Paused = paused || Window == null;
					metal.EnableSetNeedsDisplay = paused;
					break;
#pragma warning disable CA1422
				case SKGLView:
#pragma warning restore CA1422
					// a GLKView has no loop of its own: draw on each display refresh while running and in a window
					if (!paused && Window != null)
						StartDisplayLink();
					else
						StopDisplayLink();
					break;
			}
		}

		private void StartDisplayLink()
		{
			if (displayLink != null)
				return;
			var weak = new WeakReference<SKGpuView>(this);
			displayLink = CADisplayLink.Create(() =>
			{
				if (weak.TryGetTarget(out var self) && self.surfaceView is { } v && v.Handle != IntPtr.Zero)
				{
#pragma warning disable CA1422
					(v as SKGLView)?.Display();
#pragma warning restore CA1422
				}
			});
			displayLink.AddToRunLoop(NSRunLoop.Main, NSRunLoopMode.Common);
		}

		private void StopDisplayLink()
		{
			displayLink?.Invalidate();
			displayLink?.Dispose();
			displayLink = null;
		}

		// The drawing child is a native subview of this view: a child event handler pointing straight at this view
		// would close a managed/native cycle (view -> subview -> handler -> view) that keeps both alive.
		// The child only holds this weak proxy.
		private sealed class PaintProxy
		{
			private readonly WeakReference<SKGpuView> owner;

			public PaintProxy(SKGpuView owner) =>
				this.owner = new WeakReference<SKGpuView>(owner);

			public void OnMetal(object? sender, SKPaintMetalSurfaceEventArgs e)
			{
				if (owner.TryGetTarget(out var view))
					view.OnPaintSurface(new SKPaintGLSurfaceEventArgs(e.Surface, e.BackendRenderTarget, e.Origin, e.Info, e.RawInfo));
			}

			public void OnGL(object? sender, SKPaintGLSurfaceEventArgs e)
			{
				if (owner.TryGetTarget(out var view))
					view.OnPaintSurface(e);
			}
		}
	}
}
#endif
