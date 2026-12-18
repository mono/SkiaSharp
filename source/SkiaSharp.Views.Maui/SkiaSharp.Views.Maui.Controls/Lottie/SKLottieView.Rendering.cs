#nullable enable

using System;
using System.Diagnostics;
using Microsoft.Maui;
using SkiaSharp.Skottie;

namespace SkiaSharp.Views.Maui.Controls;

public partial class SKLottieView
{
	private void OnSoftwarePaint (object? sender, SKPaintSurfaceEventArgs e) =>
		Paint (e.Surface.Canvas, e.Info.Width, e.Info.Height, sender);

	private void OnGpuPaint (object? sender, SKPaintGLSurfaceEventArgs e) =>
		Paint (e.Surface.Canvas, e.Info.Width, e.Info.Height, sender);

	private void Paint (SKCanvas canvas, int width, int height, object? sender)
	{
		FrameSnapshot? snapshot = null;
		Exception? failure = null;
		int failureGeneration = 0;
		int failureRevision = 0;
		lock (nativeGate) {
			if (viewDisposed || (sender != softwareSurface && sender != gpuSurface))
				return;
			canvas.Clear (SKColors.Transparent);
			var current = player;
			if (current == null || width <= 0 || height <= 0)
				return;
			try {
				var previous = current.State;
				ApplyPending (current);
				AdvanceFrame (current);
				RenderAnimation (current, canvas, width, height);
				var complete = current.State == AnimationPlaybackState.Completed;
				snapshot = new FrameSnapshot (sourceGeneration, runRevision, current.Position, complete,
					complete && previous != AnimationPlaybackState.Completed);
			} catch (Exception exception) {
				failure = exception;
				failureGeneration = sourceGeneration;
				player?.Dispose ();
				player = null;
				lease?.Dispose ();
				lease = null;
				runRevision++;
				failureRevision = runRevision;
				Reanchor ();
			}
		}
		if (snapshot is { } result)
			QueueSnapshot (result);
		if (failure != null) {
			if (!Dispatcher.Dispatch (() => {
				if (viewDisposed || sourceGeneration != failureGeneration || runRevision != failureRevision)
					return;
				ResetMetadata ();
				if (viewDisposed || sourceGeneration != failureGeneration || runRevision != failureRevision)
					return;
				SetValue (LastErrorPropertyKey, failure);
				if (viewDisposed || sourceGeneration != failureGeneration || runRevision != failureRevision)
					return;
				UpdateDriver ();
				if (!viewDisposed && sourceGeneration == failureGeneration && runRevision == failureRevision)
					AnimationFailed?.Invoke (this, new SKLottieAnimationFailedEventArgs (failure));
			}))
				Trace.TraceError ("The MAUI dispatcher rejected a Lottie rendering failure: {0}", failure);
		}
	}

	private void RenderAnimation (AnimationPlayer current, SKCanvas canvas, int width, int height)
	{
		var size = current.Size;
		var sourceWidth = size.Width;
		var sourceHeight = size.Height;
		var scaleX = width / sourceWidth;
		var scaleY = height / sourceHeight;
		var aspect = requestedAspect;
		var alignment = requestedAlignment;
		canvas.Save ();
		try {
			canvas.ClipRect (SKRect.Create (width, height));
			if (aspect == Aspect.Fill) {
				canvas.Scale (scaleX, scaleY);
				current.Render (canvas, SKRect.Create (sourceWidth, sourceHeight));
			} else {
				var scale = aspect == Aspect.Center ? 1f :
					aspect == Aspect.AspectFill ? Math.Max (scaleX, scaleY) : Math.Min (scaleX, scaleY);
				var drawnWidth = sourceWidth * scale;
				var drawnHeight = sourceHeight * scale;
				var x = (float)((width - drawnWidth) * alignment.X);
				var y = (float)((height - drawnHeight) * alignment.Y);
				current.Render (canvas, SKRect.Create (x, y, drawnWidth, drawnHeight));
			}
		} finally {
			canvas.Restore ();
		}
	}
}
