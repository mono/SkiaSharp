using System;

namespace SkiaSharp.Views.Maui.Controls;

/// <summary>Describes a failed Lottie animation load or evaluation.</summary>
public sealed class SKLottieAnimationFailedEventArgs : EventArgs
{
	/// <summary>Creates a failure notification.</summary>
	/// <param name="exception">The non-null exception that caused the failure.</param>
	/// <exception cref="ArgumentNullException">The exception is null.</exception>
	public SKLottieAnimationFailedEventArgs (Exception exception) =>
		Exception = exception ?? throw new ArgumentNullException (nameof (exception));

	/// <summary>Gets the failure with its original cause intact.</summary>
	public Exception Exception { get; }
}
