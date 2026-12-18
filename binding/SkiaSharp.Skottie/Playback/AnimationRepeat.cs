#nullable enable
using System;

namespace SkiaSharp.Skottie;

/// <summary>Describes a finite or unbounded sequence of traversals through an animation range.</summary>
internal readonly struct AnimationRepeat : IEquatable<AnimationRepeat>
{
	private readonly bool pingPong;
	private readonly bool forever;
	private readonly int additional;

	private AnimationRepeat (bool pingPong, bool forever, int additional)
	{
		this.pingPong = pingPong;
		this.forever = forever;
		this.additional = additional;
	}

	/// <summary>Plays the range once. Also the value of <see langword="default"/>.</summary>
	public static AnimationRepeat Once => default;

	/// <summary>Restarts at the initial edge indefinitely.</summary>
	public static AnimationRepeat Forever => new AnimationRepeat (false, true, 0);

	/// <summary>Alternates outward and return traversals indefinitely.</summary>
	public static AnimationRepeat PingPongForever => new AnimationRepeat (true, true, 0);

	/// <summary>Plays once, then restarts for the specified number of additional traversals.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The count is negative.</exception>
	public static AnimationRepeat Restart (int additionalPlays)
	{
		if (additionalPlays < 0)
			throw new ArgumentOutOfRangeException (nameof (additionalPlays));
		return new AnimationRepeat (false, false, additionalPlays);
	}

	/// <summary>Plays an outward/return pair and the specified number of additional pairs.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The count is negative.</exception>
	public static AnimationRepeat PingPong (int additionalRoundTrips)
	{
		if (additionalRoundTrips < 0)
			throw new ArgumentOutOfRangeException (nameof (additionalRoundTrips));
		return new AnimationRepeat (true, false, additionalRoundTrips);
	}

	internal bool IsPingPong => pingPong;
	internal long Legs => forever ? -1 : (pingPong ? 2L : 1L) * (additional + 1L);

	/// <summary>Determines whether two repeat policies have identical behavior.</summary>
	public bool Equals (AnimationRepeat other) =>
		pingPong == other.pingPong && forever == other.forever && additional == other.additional;

	/// <inheritdoc />
	public override bool Equals (object? obj) => obj is AnimationRepeat other && Equals (other);

	/// <inheritdoc />
	public override int GetHashCode () => ((pingPong ? 1 : 0) | (forever ? 2 : 0)) ^ additional.GetHashCode ();

	/// <summary>Determines whether two repeat policies are equal.</summary>
	public static bool operator == (AnimationRepeat left, AnimationRepeat right) => left.Equals (right);

	/// <summary>Determines whether two repeat policies differ.</summary>
	public static bool operator != (AnimationRepeat left, AnimationRepeat right) => !left.Equals (right);
}
