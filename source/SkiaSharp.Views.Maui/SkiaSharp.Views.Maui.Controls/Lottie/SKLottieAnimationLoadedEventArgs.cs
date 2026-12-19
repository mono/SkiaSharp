using System;
using Microsoft.Maui.Graphics;

namespace SkiaSharp.Views.Maui.Controls;

/// <summary>Describes a newly loaded Lottie animation.</summary>
public sealed class SKLottieAnimationLoadedEventArgs : EventArgs
{
	/// <summary>Creates animation metadata for a load notification.</summary>
	/// <param name="size">The intrinsic size of the composition.</param>
	/// <param name="duration">The duration of the full composition.</param>
	/// <param name="fps">The composition frame rate.</param>
	public SKLottieAnimationLoadedEventArgs (Size size, TimeSpan duration, double fps)
	{
		Size = size;
		Duration = duration;
		Fps = fps;
	}

	/// <summary>Gets the intrinsic size of the composition.</summary>
	public Size Size { get; }

	/// <summary>Gets the duration of the full composition.</summary>
	public TimeSpan Duration { get; }

	/// <summary>Gets the composition frame rate.</summary>
	public double Fps { get; }
}
