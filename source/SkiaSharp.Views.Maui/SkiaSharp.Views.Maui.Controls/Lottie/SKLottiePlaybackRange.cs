#nullable enable

using System;

namespace SkiaSharp.Views.Maui.Controls;

/// <summary>Represents a nonempty interval of composition-relative time with an exclusive end.</summary>
public readonly struct SKLottiePlaybackRange : IEquatable<SKLottiePlaybackRange>
{
	/// <summary>Creates a nonempty playback range.</summary>
	/// <param name="start">The inclusive start, relative to the beginning of the composition.</param>
	/// <param name="end">The exclusive end, relative to the beginning of the composition.</param>
	/// <exception cref="ArgumentOutOfRangeException">The start is negative or the end is not after the start.</exception>
	public SKLottiePlaybackRange (TimeSpan start, TimeSpan end)
	{
		if (start < TimeSpan.Zero)
			throw new ArgumentOutOfRangeException (nameof (start));
		if (end <= start)
			throw new ArgumentOutOfRangeException (nameof (end));
		Start = start;
		End = end;
	}

	/// <summary>Gets the inclusive start of this interval.</summary>
	public TimeSpan Start { get; }

	/// <summary>Gets the exclusive end of this interval.</summary>
	public TimeSpan End { get; }

	/// <summary>Determines whether both endpoints match another range.</summary>
	/// <param name="other">The range to compare.</param>
	/// <returns><see langword="true"/> if both endpoints match.</returns>
	public bool Equals (SKLottiePlaybackRange other) => Start == other.Start && End == other.End;

	/// <inheritdoc />
	public override bool Equals (object? obj) => obj is SKLottiePlaybackRange other && Equals (other);

	/// <inheritdoc />
	public override int GetHashCode () => HashCode.Combine (Start, End);

	/// <summary>Compares two ranges for equality.</summary>
	/// <param name="left">The first range.</param>
	/// <param name="right">The second range.</param>
	/// <returns><see langword="true"/> if the ranges match.</returns>
	public static bool operator == (SKLottiePlaybackRange left, SKLottiePlaybackRange right) => left.Equals (right);

	/// <summary>Compares two ranges for inequality.</summary>
	/// <param name="left">The first range.</param>
	/// <param name="right">The second range.</param>
	/// <returns><see langword="true"/> if the ranges differ.</returns>
	public static bool operator != (SKLottiePlaybackRange left, SKLottiePlaybackRange right) => !left.Equals (right);
}
