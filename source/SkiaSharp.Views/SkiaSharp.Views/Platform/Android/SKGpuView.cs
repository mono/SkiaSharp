#nullable enable
using System;
using Android.Content;
using Android.Opengl;
using Android.Util;
using Android.Views;
using Android.Widget;

namespace SkiaSharp.Views.Android
{
	/// <summary>A view that draws a hardware-accelerated <see cref="T:SkiaSharp.SKSurface" /> with the best GPU backend the device offers: Vulkan where it is available, OpenGL ES otherwise.</summary>
	/// <remarks>
	/// The view hosts the drawing surface as its only child. When Vulkan is not available, or fails while the view runs,
	/// the view switches to OpenGL ES by itself and keeps the same events, settings and touch handling.
	/// Set <see cref="P:SkiaSharp.Views.Android.SKGpuView.Backend" /> to <see cref="F:SkiaSharp.GRBackend.OpenGL" /> to always draw with OpenGL ES.
	/// </remarks>
	public class SKGpuView : FrameLayout
	{
		private View? surfaceView;
		private GRBackend? backend;
		private Rendermode renderMode = Rendermode.Continuously;

		/// <summary>Initializes a new instance of the <see cref="T:SkiaSharp.Views.Android.SKGpuView" /> class.</summary>
		/// <param name="context">The <see cref="T:Android.Content.Context" /> the view is running in.</param>
		public SKGpuView(Context context)
			: base(context)
		{
		}

		/// <summary>Initializes a new instance of the <see cref="T:SkiaSharp.Views.Android.SKGpuView" /> class.</summary>
		/// <param name="context">The <see cref="T:Android.Content.Context" /> the view is running in.</param>
		/// <param name="attrs">The attributes of the XML tag that is inflating the view.</param>
		public SKGpuView(Context context, IAttributeSet attrs)
			: base(context, attrs)
		{
		}

		/// <summary>Gets or sets the GPU backend to draw with: <see langword="null" /> for the platform default (Vulkan, falling back to OpenGL ES), <see cref="F:SkiaSharp.GRBackend.Vulkan" /> or <see cref="F:SkiaSharp.GRBackend.OpenGL" />.</summary>
		/// <remarks>A backend the device cannot use falls back to the platform default. The backend actually used is <see cref="P:SkiaSharp.GRContext.Backend" /> of <see cref="P:SkiaSharp.Views.Android.SKGpuView.GRContext" />.</remarks>
		public GRBackend? Backend
		{
			get => backend;
			set
			{
				if (backend == value)
					return;
				backend = value;
				if (surfaceView != null)
					CreateSurfaceView();
			}
		}

		/// <summary>Gets the current canvas size.</summary>
		public SKSize CanvasSize => surfaceView switch
		{
			SKGLTextureView gl => gl.CanvasSize,
			SKVulkanTextureView vk => vk.CanvasSize,
			_ => SKSize.Empty,
		};

		/// <summary>Gets the GPU context used to draw, or <see langword="null" /> before the first frame.</summary>
		public GRContext? GRContext => surfaceView switch
		{
			SKGLTextureView gl => gl.GRContext,
			SKVulkanTextureView vk => vk.GRContext,
			_ => null,
		};

		/// <summary>Gets or sets whether the surface is drawn continuously or only when <see cref="M:SkiaSharp.Views.Android.SKGpuView.RequestRender" /> is called.</summary>
		public Rendermode RenderMode
		{
			get => renderMode;
			set
			{
				renderMode = value;
				switch (surfaceView)
				{
					case SKGLTextureView gl:
						gl.RenderMode = value;
						break;
					case SKVulkanTextureView vk:
						vk.RenderMode = value;
						break;
				}
			}
		}

		/// <summary>Occurs when the surface needs to be redrawn.</summary>
		public event EventHandler<SKPaintGLSurfaceEventArgs>? PaintSurface;

		/// <summary>Requests that the surface be redrawn.</summary>
		public void RequestRender()
		{
			switch (surfaceView)
			{
				case SKGLTextureView gl:
					gl.RequestRender();
					break;
				case SKVulkanTextureView vk:
					vk.RequestRender();
					break;
			}
		}

		/// <summary>Implement this to draw on the canvas.</summary>
		/// <param name="e">The event arguments that contain the drawing surface and information.</param>
		protected virtual void OnPaintSurface(SKPaintGLSurfaceEventArgs e) =>
			PaintSurface?.Invoke(this, e);

		/// <inheritdoc />
		protected override void OnAttachedToWindow()
		{
			base.OnAttachedToWindow();
			if (surfaceView == null)
				CreateSurfaceView();
		}

		/// <inheritdoc />
		protected override void OnDetachedFromWindow()
		{
			// the drawing surface and its render thread go with the window; attaching again makes a new one
			RemoveSurfaceView();
			base.OnDetachedFromWindow();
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

			View view;
			if (backend != GRBackend.OpenGL && VulkanGpu.IsAvailable)
			{
				var vk = new SKVulkanTextureView(Context!);
				vk.PaintSurface += OnChildPaintSurface;
				vk.VulkanFailed += OnVulkanFailed;
				vk.RenderMode = renderMode;
				view = vk;
			}
			else
			{
				var gl = new SKGLTextureView(Context!);
				gl.SetOpaque(false);
				gl.PaintSurface += OnChildPaintSurface;
				gl.RenderMode = renderMode;
				view = gl;
			}

			surfaceView = view;
			AddView(view, new LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
		}

		private void RemoveSurfaceView()
		{
			var view = surfaceView;
			if (view == null)
				return;
			surfaceView = null;

			switch (view)
			{
				case SKGLTextureView gl:
					gl.PaintSurface -= OnChildPaintSurface;
					break;
				case SKVulkanTextureView vk:
					vk.PaintSurface -= OnChildPaintSurface;
					vk.VulkanFailed -= OnVulkanFailed;
					break;
			}

			RemoveView(view);
			view.Dispose();
		}

		private void OnChildPaintSurface(object? sender, SKPaintGLSurfaceEventArgs e) =>
			OnPaintSurface(e);

		// Vulkan failed on this device (it stays off for the process): draw with OpenGL ES from now on
		private void OnVulkanFailed(object? sender, string why)
		{
			if (sender == surfaceView)
				CreateSurfaceView();
		}
	}
}
