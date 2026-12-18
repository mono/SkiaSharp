#nullable enable
using System;

namespace SkiaSharp.Skottie;

/// <summary>Specifies a nonempty interval of composition time with an exclusive end.</summary>
internal readonly struct AnimationRange : IEquatable<AnimationRange>
{
	/// <summary>Creates an interval within nonnegative composition time.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The start is negative or the end is not after the start.</exception>
	public AnimationRange (TimeSpan start, TimeSpan end)
	{
		if (start < TimeSpan.Zero)
			throw new ArgumentOutOfRangeException (nameof (start));
		if (end <= start)
			throw new ArgumentOutOfRangeException (nameof (end));
		Start = start;
		End = end;
	}

	/// <summary>Gets the inclusive start in composition time.</summary>
	public TimeSpan Start { get; }

	/// <summary>Gets the exclusive end in composition time.</summary>
	public TimeSpan End { get; }

	/// <summary>Determines whether two ranges have identical endpoints.</summary>
	public bool Equals (AnimationRange other) => Start == other.Start && End == other.End;

	/// <inheritdoc />
	public override bool Equals (object? obj) => obj is AnimationRange other && Equals (other);

	/// <inheritdoc />
	public override int GetHashCode () => Start.GetHashCode () ^ (End.GetHashCode () * 397);

	/// <summary>Determines whether two ranges have identical endpoints.</summary>
	public static bool operator == (AnimationRange left, AnimationRange right) => left.Equals (right);

	/// <summary>Determines whether two ranges have different endpoints.</summary>
	public static bool operator != (AnimationRange left, AnimationRange right) => !left.Equals (right);
}
