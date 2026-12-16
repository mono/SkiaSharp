#if !__MACCATALYST__

using System;
using System.ComponentModel;
using System.Runtime.Versioning;
using CoreAnimation;
using CoreGraphics;
using Foundation;
using GLKit;
using OpenGLES;
using SkiaSharp.Views.GlesInterop;

#if __TVOS__
namespace SkiaSharp.Views.tvOS
#elif __IOS__
namespace SkiaSharp.Views.iOS
#endif
{
	/// <summary>A hardware-accelerated view that can be drawn on using SkiaSharp drawing commands.</summary>
	/// <remarks />
	[ObsoletedOSPlatform("ios12.0", "Use 'Metal' instead.")]
	[ObsoletedOSPlatform("tvos12.0", "Use 'Metal' instead.")]
	[SupportedOSPlatform("ios")]
	[SupportedOSPlatform("tvos")]
	[UnsupportedOSPlatform("macos")]
	[DesignTimeVisible(true)]
	[Register(nameof(SKGLView))]
	public
	class SKGLView : GLKView, IGLKViewDelegate, IComponent
	{
		private const SKColorType colorType = SKColorType.Rgba8888;
		private const GRSurfaceOrigin surfaceOrigin = GRSurfaceOrigin.BottomLeft;

		// for IComponent
#pragma warning disable 67
		private event EventHandler DisposedInternal;
#pragma warning restore 67
		/// <summary>Gets or sets the site that provides design-time services for this component.</summary>
		/// <value>The site for this component, or <see langword="null" /> if the component is not sited.</value>
		/// <remarks />
		ISite IComponent.Site { get; set; }

		/// <summary>Occurs when the component is disposed.</summary>
		/// <remarks><format type="text/markdown"><![CDATA[
		/// Use this event to release resources associated with this component.
		/// ]]></format></remarks>
		event EventHandler IComponent.Disposed
		{
			add { DisposedInternal += value; }
			remove { DisposedInternal -= value; }
		}

		private bool designMode;

		private GRContext context;
		private GRGlFramebufferInfo glInfo;
		private GRBackendRenderTarget renderTarget;
		private SKSurface surface;
		private SKCanvas canvas;

		private SKSizeI lastSize;

		// created in code
		/// <summary>Initializes a new instance of the <see cref="SKGLView" /> class.</summary>
		/// <remarks />
		public SKGLView()
		{
			Initialize();
		}

		// created in code
		/// <summary>Initializes the <see cref="SKGLView" /> with the specified frame.</summary>
		/// <param name="frame">The frame used by the view, expressed in points.</param>
		/// <remarks />
		public SKGLView(CGRect frame)
			: base(frame)
		{
			Initialize();
		}

		// created via designer
		/// <summary>Initializes a new instance of the <see cref="SKGLView" /> class from a native handle.</summary>
		/// <param name="p">The pointer (handle) to the unmanaged object.</param>
		/// <remarks><format type="text/markdown"><![CDATA[
		/// This constructor is used by the platform runtime when creating managed
		/// representations of unmanaged objects. It is not intended to be called
		/// directly from user code.
		/// ]]></format></remarks>
		public SKGLView(IntPtr p)
			: base(p)
		{
		}

		// created via designer
		/// <summary>Called after the object has been loaded from the nib file. Overriders must call the base method.</summary>
		/// <remarks />
		public override void AwakeFromNib()
		{
			Initialize();
		}

		private void Initialize()
		{
			designMode = ((IComponent)this).Site?.DesignMode == true || !EnvironmentExtensions.IsValidEnvironment;

			if (designMode)
				return;

			// create the GL context
			Context = new EAGLContext(EAGLRenderingAPI.OpenGLES2);
			DrawableColorFormat = GLKViewDrawableColorFormat.RGBA8888;
			DrawableDepthFormat = GLKViewDrawableDepthFormat.Format24;
			DrawableStencilFormat = GLKViewDrawableStencilFormat.Format8;
			DrawableMultisample = GLKViewDrawableMultisample.Sample4x;

			// hook up the drawing 
			Delegate = this;
		}

		/// <summary>Gets the current canvas size.</summary>
		/// <value>The current canvas size in pixels.</value>
		/// <remarks><format type="text/markdown"><![CDATA[
		/// The canvas size may be different to the view size as a result of the current
		/// device's pixel density.
		/// ]]></format></remarks>
		public SKSize CanvasSize => lastSize;

		/// <summary>Gets or sets the GPU backend requested for this view.</summary>
		/// <value><see langword="null" /> (the default) or a <see cref="T:SkiaSharp.GRBackend" />.</value>
		/// <remarks>This view draws with OpenGL ES only, so every request draws with OpenGL ES. The backend in use is <see cref="P:SkiaSharp.GRContext.Backend" /> of <see cref="GRContext" />. Use <c>SKMetalView</c> to draw with Metal.</remarks>
		public GRBackend? Backend { get; set; }

		/// <summary>Gets the current GPU context.</summary>
		/// <value>The current GPU context.</value>
		/// <remarks />
		public GRContext GRContext => context;

		/// <summary>Draws the view within the passed-in rectangle.</summary>
		/// <param name="view">The view to draw on.</param>
		/// <param name="rect">The rectangle to draw.</param>
		/// <remarks />
		public new void DrawInRect(GLKView view, CGRect rect)
		{
			if (designMode)
				return;

			// create the contexts if not done already
			if (context == null)
			{
				var glInterface = GRGlInterface.Create();
				context = GRContext.CreateGl(glInterface);
			}

			// get the new surface size
			var newSize = new SKSizeI((int)DrawableWidth, (int)DrawableHeight);

			// manage the drawing surface
			if (renderTarget == null || lastSize != newSize || !renderTarget.IsValid)
			{
				// create or update the dimensions
				lastSize = newSize;

				// read the info from the buffer
				int framebuffer, stencil, samples;
				unsafe
				{
					Gles.glGetIntegerv(Gles.GL_FRAMEBUFFER_BINDING, &framebuffer);
					Gles.glGetIntegerv(Gles.GL_STENCIL_BITS, &stencil);
					Gles.glGetIntegerv(Gles.GL_SAMPLES, &samples);
				}
				var maxSamples = context.GetMaxSurfaceSampleCount(colorType);
				if (samples > maxSamples)
					samples = maxSamples;
				glInfo = new GRGlFramebufferInfo((uint)framebuffer, colorType.ToGlSizedFormat());

				// destroy the old surface
				surface?.Dispose();
				surface = null;
				canvas = null;

				// re-create the render target
				renderTarget?.Dispose();
				renderTarget = new GRBackendRenderTarget(newSize.Width, newSize.Height, samples, stencil, glInfo);
			}

			// create the surface
			if (surface == null)
			{
				surface = SKSurface.Create(context, renderTarget, surfaceOrigin, colorType);
				canvas = surface.Canvas;
			}

			using (new SKAutoCanvasRestore(canvas, true))
			{
				// start drawing
				var e = new SKPaintGLSurfaceEventArgs(surface, renderTarget, surfaceOrigin, colorType);
				OnPaintSurface(e);
			}

			// flush the SkiaSharp contents to GL
			canvas.Flush();
			context.Flush();
		}

		/// <summary>Occurs when the surface needs to be redrawn.</summary>
		/// <remarks><format type="text/markdown"><![CDATA[
		/// ## Remarks
		///
		/// There are two ways to draw on this surface: by overriding the
		/// `OnPaintSurface` method, or by attaching a handler to the
		/// `PaintSurface` event.
		///
		/// ## Examples
		///
		/// ```csharp
		/// myView.PaintSurface += (sender, e) => {
		///     var surface = e.Surface;
		///     var surfaceWidth = e.BackendRenderTarget.Width;
		///     var surfaceHeight = e.BackendRenderTarget.Height;
		///
		///     var canvas = surface.Canvas;
		///
		///     // draw on the canvas
		///
		///     canvas.Flush ();
		/// };
		/// ```
		/// ]]></format></remarks>
		public event EventHandler<SKPaintGLSurfaceEventArgs> PaintSurface;

		/// <summary>Implement this to draw on the canvas.</summary>
		/// <param name="e">The event arguments that contain the drawing surface and information.</param>
		/// <remarks><format type="text/markdown"><![CDATA[
		/// ## Remarks
		///
		/// There are two ways to draw on this surface: by overriding the
		/// `OnPaintSurface` method, or by attaching a handler to the
		/// `PaintSurface` event.
		///
		/// > [!IMPORTANT]
		/// > If this method is overridden, then the base must be called, otherwise the
		/// > event will not be fired.
		///
		/// ## Examples
		///
		/// ```csharp
		/// protected override void OnPaintSurface (SKPaintGLSurfaceEventArgs e)
		/// {
		///     // call the base method
		///     base.OnPaintSurface (e);
		///
		///     var surface = e.Surface;
		///     var surfaceWidth = e.BackendRenderTarget.Width;
		///     var surfaceHeight = e.BackendRenderTarget.Height;
		///
		///     var canvas = surface.Canvas;
		///
		///     // draw on the canvas
		///
		///     canvas.Flush ();
		/// }
		/// ```
		/// ]]></format></remarks>
		protected virtual void OnPaintSurface(SKPaintGLSurfaceEventArgs e)
		{
			PaintSurface?.Invoke(this, e);
		}

		/// <summary>Gets or sets the view's frame rectangle.</summary>
		/// <value>The view's frame rectangle.</value>
		/// <remarks />
		public override CGRect Frame
		{
			get { return base.Frame; }
			set
			{
				base.Frame = value;
				SetNeedsDisplay();
			}
		}
	}
}

#endif
