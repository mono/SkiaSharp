using System;
using System.Threading;
using Android.OS;
using Android.Views;
using Android.Widget;
using AndroidX.Fragment.App;

using SkiaSharp;
using SkiaSharp.Views.Android;

namespace SkiaSharpSample;

// SKGpuView picks the GPU backend: Vulkan where the device has it, OpenGL ES otherwise.
// Tap the label to cycle the requested backend: default, Vulkan, OpenGL.
public class GpuViewFragment : Fragment
{
	// same shader and colors as the Texture page
	private const string SkslSource = GpuTextureFragment.SkslSource;
	private static readonly float[] blobColors = GpuTextureFragment.blobColors;

	private readonly FpsCounter fpsCounter = new();

	private SKGpuView skiaView;
	private GRBackend? requested;
	// bumped on each backend change and on teardown: label updates from older frames are dropped
	private int generation;
	private TextView fpsLabel;
	private Lazy<SKRuntimeShaderBuilder> shaderBuilder;
	private SKPoint touchPos;
	private bool touchActive;

	public override View OnCreateView(LayoutInflater inflater, ViewGroup container, Bundle savedInstanceState)
	{
		var view = inflater.Inflate(Resource.Layout.fragment_gpu_view, container, false);
		skiaView = view.FindViewById<SKGpuView>(Resource.Id.skiaView);
		fpsLabel = view.FindViewById<TextView>(Resource.Id.fpsLabel);

		// the requested backend can also come from the launch intent: adb shell am start ... --es backend Vulkan|OpenGL
		if (Enum.TryParse<GRBackend>(Activity?.Intent?.GetStringExtra("backend"), true, out var fromIntent))
			requested = fromIntent;
		skiaView.Backend = requested;
		fpsLabel.Click += OnLabelClick;
		skiaView.PaintSurface += OnPaintSurface;
		skiaView.Touch += OnTouch;

		shaderBuilder = new Lazy<SKRuntimeShaderBuilder>(() => SKRuntimeEffect.BuildShader(SkslSource));
		fpsCounter.Start();
		return view;
	}

	private void OnPaintSurface(object sender, SKPaintGLSurfaceEventArgs e)
	{
		var canvas = e.Surface.Canvas;
		var width = e.BackendRenderTarget.Width;
		var height = e.BackendRenderTarget.Height;

		var builder = shaderBuilder.Value;

		builder.Uniforms["iTime"] = fpsCounter.ElapsedSeconds;
		builder.Uniforms["iResolution"] = new float[] { (float)width, (float)height };
		builder.Uniforms["iTouchPos"] = new float[] { touchPos.X, touchPos.Y };
		builder.Uniforms["iTouchActive"] = touchActive ? 1f : 0f;
		builder.Uniforms["iColors"] = blobColors;

		using var shader = builder.Build();
		using var paint = new SKPaint { Shader = shader };
		canvas.DrawRect(0, 0, width, height, paint);

		if (fpsCounter.Tick() is double fps)
		{
			// the backend of the context drawing this frame
			var actual = e.Surface.Context?.Backend;
			var asked = requested?.ToString() ?? "Default";
			var gen = Volatile.Read(ref generation);
			Activity?.RunOnUiThread(() =>
			{
				if (gen == generation && fpsLabel?.IsAttachedToWindow == true)
					fpsLabel.Text = $"{asked} \u2192 {actual} \u00b7 FPS: {fps:F0}";
			});
			global::Android.Util.Log.Info("SkiaSharpSample", $"SKGpuView requested={asked} actual={actual} fps={fps:F0}");
		}
	}

	private void OnLabelClick(object sender, EventArgs e)
	{
		requested = requested switch
		{
			null => GRBackend.Vulkan,
			GRBackend.Vulkan => GRBackend.OpenGL,
			_ => null,
		};
		Interlocked.Increment(ref generation);
		skiaView.Backend = requested;
		fpsLabel.Text = "FPS: --";
	}

	private void OnTouch(object sender, View.TouchEventArgs e)
	{
		switch (e.Event.Action)
		{
			case MotionEventActions.Down:
			case MotionEventActions.Move:
				touchActive = true;
				if (skiaView.Width > 0 && skiaView.Height > 0)
					touchPos = new SKPoint(e.Event.GetX() / skiaView.Width, e.Event.GetY() / skiaView.Height);
				break;
			case MotionEventActions.Up:
			case MotionEventActions.Cancel:
				touchActive = false;
				break;
		}
		e.Handled = true;
	}

	public override void OnDestroyView()
	{
		Interlocked.Increment(ref generation);
		if (skiaView != null)
		{
			skiaView.PaintSurface -= OnPaintSurface;
			fpsLabel.Click -= OnLabelClick;
			skiaView.Touch -= OnTouch;
			skiaView = null;
		}
		if (shaderBuilder?.IsValueCreated == true)
			shaderBuilder.Value.Dispose();
		shaderBuilder = null;
		base.OnDestroyView();
	}
}
