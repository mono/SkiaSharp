using System;
using System.Runtime.InteropServices;
using ElmSharp;
using SkiaSharp.Views.GlesInterop;
using SkiaSharp.Views.Tizen.Interop;
using Tizen;

namespace SkiaSharp.Views.Tizen
{
	/// <summary>A hardware-accelerated view that can be drawn on using SkiaSharp drawing commands.</summary>
	/// <remarks />
	[Obsolete ("ElmSharp was deprecated in Tizen API12. Use SkiaSharp.Views.Tizen.NUI.SKGLSurfaceView instead.")]
	public class SKGLSurfaceView : CustomRenderingView
	{
		private const GRSurfaceOrigin surfaceOrigin = GRSurfaceOrigin.BottomLeft;
		private static readonly SKColorType colorType = SKImageInfo.PlatformColorType;

		private readonly Evas.Config glConfig;

		private IntPtr glConfigPtr;
		private IntPtr glEvas;
		private IntPtr glContext;
		private IntPtr glSurface;

		private GRContext context;
		private GRGlFramebufferInfo glInfo;
		private GRBackendRenderTarget renderTarget;
		private SKSurface surface;
		private SKCanvas canvas;
		private SKSizeI surfaceSize;

		/// <summary>Initializes a new instance of the <see cref="T:SkiaSharp.Views.Tizen.SKGLSurfaceView" /> class.</summary>
		/// <param name="parent">The parent object.</param>
		/// <remarks>Use this constructor when creating the view programmatically from code.</remarks>
		public SKGLSurfaceView(EvasObject parent)
			: base(parent)
		{
			glConfig = new Evas.Config
			{
				color_format = Evas.ColorFormat.RGBA_8888,
				depth_bits = Evas.DepthBits.BIT_24,
				stencil_bits = Evas.StencilBits.BIT_8,
				options_bits = Evas.OptionsBits.NONE,
				multisample_bits = Evas.MultisampleBits.HIGH,
				gles_version = default(int)
			};
		}

		/// <summary>Occurs when the surface needs to be redrawn.</summary>
		/// <remarks><format type="text/markdown"><![CDATA[
		/// ## Remarks
		///
		/// There are two ways to draw on this surface: by overriding the
		/// <xref:SkiaSharp.Views.Tizen.SKGLSurfaceView.OnDrawFrame(SkiaSharp.Views.Tizen.SKPaintGLSurfaceEventArgs)>
		/// method, or by attaching a handler to the
		/// <xref:SkiaSharp.Views.Tizen.SKGLSurfaceView.PaintSurface>
		/// event.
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

		/// <summary>Gets the current GPU context.</summary>
		/// <value>The current GPU context.</value>
		/// <remarks />
		public GRContext GRContext => context;

		/// <summary>Implemented by derived <see cref="T:SkiaSharp.Views.Tizen.CustomRenderingView" /> types to provide the dimensions of the current drawing surface.</summary>
		/// <returns>Returns the current drawing surface dimensions.</returns>
		/// <remarks />
		protected override SKSizeI GetSurfaceSize() => surfaceSize;

		/// <summary>Implement this to draw on the canvas.</summary>
		/// <param name="e">The event arguments that contain the drawing surface and information.</param>
		/// <remarks><format type="text/markdown"><![CDATA[
		/// ## Remarks
		///
		/// There are two ways to draw on this surface: by overriding the
		/// <xref:SkiaSharp.Views.Tizen.SKGLSurfaceView.OnDrawFrame(SkiaSharp.Views.Tizen.SKPaintGLSurfaceEventArgs)>
		/// method, or by attaching a handler to the
		/// <xref:SkiaSharp.Views.Tizen.SKGLSurfaceView.PaintSurface>
		/// event.
		///
		/// > [!IMPORTANT]
		/// > If this method is overridden, then the base must be called, otherwise the
		/// > event will not be fired.
		///
		/// ## Examples
		///
		/// ```csharp
		/// protected override void OnDrawFrame (SKPaintGLSurfaceEventArgs e)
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
		protected virtual void OnDrawFrame(SKPaintGLSurfaceEventArgs e)
		{
			PaintSurface?.Invoke(this, e);
		}

		/// <summary>Implemented by derived <see cref="T:SkiaSharp.Views.Tizen.CustomRenderingView" /> types to create the native resources which should be present throughout whole life of the control.</summary>
		/// <param name="parent">The parent object.</param>
		/// <remarks />
		protected sealed override void CreateNativeResources(EvasObject parent)
		{
			if (glEvas == IntPtr.Zero)
			{
				// initialize the OpenGL (the EFL way)
				glEvas = Evas.evas_gl_new(Evas.evas_object_evas_get(parent));

				// copy the configuration to the native side
				glConfigPtr = Marshal.AllocHGlobal(Marshal.SizeOf(glConfig));
				Marshal.StructureToPtr(glConfig, glConfigPtr, false);

				// try initialize the context with Open GL ES 3.x first
				glContext = Evas.evas_gl_context_version_create(glEvas, IntPtr.Zero, Evas.GLContextVersion.EVAS_GL_GLES_3_X);

				// if we could not get 3.x, try 2.x
				if (glContext == IntPtr.Zero)
				{
					Log.Debug("SKGLSurfaceView", "OpenGL ES 3.x was not available, trying 2.x.");
					glContext = Evas.evas_gl_context_version_create(glEvas, IntPtr.Zero, Evas.GLContextVersion.EVAS_GL_GLES_2_X);
				}

				// if that is not available, the default
				if (glContext == IntPtr.Zero)
				{
					Log.Debug("SKGLSurfaceView", "OpenGL ES 2.x was not available, trying the default.");
					glContext = Evas.evas_gl_context_create(glEvas, IntPtr.Zero);
				}
			}
		}

		/// <summary>Implemented by derived <see cref="T:SkiaSharp.Views.Tizen.CustomRenderingView" /> types to destroy the native resources.</summary>
		/// <remarks />
		protected sealed override void DestroyNativeResources()
		{
			if (glEvas != IntPtr.Zero)
			{
				// destroy the context
				Evas.evas_gl_context_destroy(glEvas, glContext);
				glContext = IntPtr.Zero;

				// release the unmanaged memory
				Marshal.FreeHGlobal(glConfigPtr);
				glConfigPtr = IntPtr.Zero;

				// destroy the EFL wrapper
				Evas.evas_gl_free(glEvas);
				glEvas = IntPtr.Zero;
			}
		}

		/// <summary>Implemented by derived <see cref="T:SkiaSharp.Views.Tizen.CustomRenderingView" /> types to draw the next frame or paint the control.</summary>
		/// <remarks />
		protected sealed override void OnDrawFrame()
		{
			if (glSurface != IntPtr.Zero)
			{
				Gles.glClear(Gles.GL_COLOR_BUFFER_BIT | Gles.GL_DEPTH_BUFFER_BIT | Gles.GL_STENCIL_BUFFER_BIT);

				if (surface != null && renderTarget != null && context != null)
				{
					using (new SKAutoCanvasRestore(canvas, true))
					{
						// draw using SkiaSharp
						OnDrawFrame(new SKPaintGLSurfaceEventArgs(surface, renderTarget, surfaceOrigin, colorType));
					}

					// flush the SkiaSharp contents to GL
					canvas.Flush();
					context.Flush();
				}
			}
		}

		/// <summary>Implemented by derived <see cref="T:SkiaSharp.Views.Tizen.CustomRenderingView" /> types to update the drawing surface dimensions.</summary>
		/// <param name="geometry">The current geometry of the control.</param>
		/// <returns>Returns <see langword="true" /> if the size has changed, otherwise <see langword="false" />.</returns>
		/// <remarks />
		protected sealed override bool UpdateSurfaceSize(Rect geometry)
		{
			var changed =
				geometry.Width != surfaceSize.Width ||
				geometry.Height != surfaceSize.Height;

			if (changed)
			{
				// size has changed, update geometry
				surfaceSize.Width = geometry.Width;
				surfaceSize.Height = geometry.Height;
			}

			return changed;
		}

		/// <summary>Implemented by derived <see cref="T:SkiaSharp.Views.Tizen.CustomRenderingView" /> types to construct the drawing surface.</summary>
		/// <remarks />
		protected sealed override void CreateDrawingSurface()
		{
			if (glSurface == IntPtr.Zero)
			{
				// create the surface
				glSurface = Evas.evas_gl_surface_create(glEvas, glConfigPtr, surfaceSize.Width, surfaceSize.Height);

				// copy the native surface to the image
				Evas.evas_gl_native_surface_get(glEvas, glSurface, out var nativeSurface);
				Evas.evas_object_image_native_surface_set(evasImage, ref nativeSurface);

				// switch to the current OpenGL context
				Evas.evas_gl_make_current(glEvas, glSurface, glContext);

				// resize the viewport
				Gles.glViewport(0, 0, surfaceSize.Width, surfaceSize.Height);

				// create the interface using the function pointers provided by the EFL
				var glInterface = GRGlInterface.CreateEvas(glEvas);
				if (glInterface == null)
					Log.Error("SKGLSurfaceView", "Unable to create GRGlInterface.");
				if (!glInterface.Validate())
					Log.Error("SKGLSurfaceView", "The created GRGlInterface was not valid.");
				context?.Dispose();
				context = GRContext.CreateGl(glInterface);
				if (context == null)
					Log.Error("SKGLSurfaceView", "Unable to create the GRContext.");

				// create the render target
				renderTarget?.Dispose();
				int framebuffer = 0, stencil = 0, samples = 0;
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
				renderTarget = new GRBackendRenderTarget(surfaceSize.Width, surfaceSize.Height, samples, stencil, glInfo);

				// create the surface
				surface?.Dispose();
				surface = SKSurface.Create(context, renderTarget, surfaceOrigin, colorType);
				canvas = surface.Canvas;
			}
		}

		/// <summary>Implemented by derived <see cref="T:SkiaSharp.Views.Tizen.CustomRenderingView" /> types to destroy the drawing surface.</summary>
		/// <remarks />
		protected sealed override void DestroyDrawingSurface()
		{
			if (glSurface != IntPtr.Zero)
			{
				// dispose the unmanaged memory
				canvas = null;
				surface?.Dispose();
				surface = null;
				renderTarget?.Dispose();
				renderTarget = null;
				context?.Dispose();
				context = null;

				// disconnect the surface from the image
				Evas.evas_object_image_native_surface_set(evasImage, IntPtr.Zero);

				// destroy the surface
				Evas.evas_gl_surface_destroy(glEvas, glSurface);
				glSurface = IntPtr.Zero;
			}
		}
	}
}
