using System;

namespace SkiaSharp.Skottie;

// Integral ticks stay exact even at TimeSpan.MaxValue. Sub-tick accumulation is
// separate so a small advance is not rounded away at a large playback position.
internal sealed class PlaybackTimeline
{
	private readonly TimeSpan duration;
	private AnimationRange? range;
	private AnimationRepeat repeat;
	private AnimationPlaybackState state;
	private double speed = 1;
	private decimal offset;
	private decimal fractionalTicks;
	private double subDecimalTicks;
	private int direction = 1;
	private int outwardDirection = 1;
	private long legs;
	private bool positioned;

	internal PlaybackTimeline (TimeSpan duration)
	{
		if (duration < TimeSpan.Zero)
			throw new ArgumentOutOfRangeException (nameof (duration));
		this.duration = duration;
		legs = repeat.Legs;
	}

	internal AnimationPlaybackState State => state;
	internal TimeSpan Duration => duration;
	internal TimeSpan PlaybackDuration => range?.End - range?.Start ?? duration;
	internal TimeSpan Position {
		get {
			var start = range?.Start.Ticks ?? 0;
			var ticks = start + (long)offset;
			var aboveHalf = CompareFraction (fractionalTicks - 0.5m, subDecimalTicks);
			var belowHalf = CompareFraction (fractionalTicks + 0.5m, subDecimalTicks);
			if (aboveHalf > 0 || (aboveHalf == 0 && (ticks & 1) != 0))
				ticks++;
			else if (belowHalf < 0 || (belowHalf == 0 && (ticks & 1) != 0))
				ticks--;
			return new TimeSpan (ticks);
		}
	}

	internal double PositionTicks => (double)((range?.Start.Ticks ?? 0) + offset) + (double)fractionalTicks + subDecimalTicks;
	internal (decimal Whole, decimal Fraction, double SubFraction) PrecisePosition =>
		(offset, fractionalTicks, subDecimalTicks);
	internal double Speed {
		get => speed;
		set {
			if (double.IsNaN (value) || double.IsInfinity (value))
				throw new ArgumentOutOfRangeException (nameof (value), "Speed must be finite.");
			if (value != 0 && Math.Sign (value) != outwardDirection) {
				outwardDirection = Math.Sign (value);
				direction = outwardDirection;
				legs = repeat.Legs;
				// An unpositioned stop still chooses its new outward edge on Play.
			}
			speed = value;
		}
	}

	internal AnimationRepeat Repeat {
		get => repeat;
		set {
			if (repeat == value)
				return;
			repeat = value;
			legs = repeat.Legs;
			// Reconfiguration starts an outward phase in the retained speed direction.
			direction = outwardDirection;
		}
	}

	internal AnimationRange? Range {
		get => range;
		set {
			if (value.HasValue &&
				(value.Value.Start < TimeSpan.Zero ||
				 value.Value.End <= value.Value.Start ||
				 value.Value.End > duration))
				throw new ArgumentOutOfRangeException (nameof (value), "The range must be nonempty and within the composition.");
			if (range == value)
				return;
			range = value;
			Reset ();
			if (state == AnimationPlaybackState.Completed)
				state = AnimationPlaybackState.Stopped;
		}
	}

	/// <summary>Starts or resumes playback; returns true only when a static composition completes immediately.</summary>
	internal bool Play ()
	{
		if (state == AnimationPlaybackState.Playing)
			return false;
		if (state == AnimationPlaybackState.Completed) {
			Reset ();
			state = AnimationPlaybackState.Stopped;
		}
		if (!positioned) {
			offset = direction > 0 ? 0 : PlaybackDuration.Ticks;
			fractionalTicks = 0;
			subDecimalTicks = 0;
			legs = repeat.Legs;
		}
		positioned = true;
		if (duration == TimeSpan.Zero) {
			state = AnimationPlaybackState.Completed;
			return true;
		}
		state = AnimationPlaybackState.Playing;
		return false;
	}

	internal void Pause ()
	{
		if (state == AnimationPlaybackState.Playing)
			state = AnimationPlaybackState.Paused;
	}

	internal void Stop ()
	{
		Reset ();
		state = AnimationPlaybackState.Stopped;
	}

	internal void Seek (TimeSpan position)
	{
		var start = range?.Start.Ticks ?? 0;
		var end = range?.End.Ticks ?? duration.Ticks;
		offset = position.Ticks <= start ? 0 : position.Ticks >= end ? end - start : position.Ticks - start;
		fractionalTicks = 0;
		subDecimalTicks = 0;
		legs = repeat.Legs;
		direction = outwardDirection;
		positioned = true;
		if (state == AnimationPlaybackState.Completed)
			state = AnimationPlaybackState.Paused;
	}

	/// <summary>Advances by host-supplied time and returns true on the sole natural completion transition.</summary>
	/// <exception cref="ArgumentOutOfRangeException">Elapsed time is negative.</exception>
	/// <exception cref="OverflowException">The scaled elapsed time cannot be represented as ticks.</exception>
	internal bool Advance (TimeSpan elapsed)
	{
		if (elapsed < TimeSpan.Zero)
			throw new ArgumentOutOfRangeException (nameof (elapsed));
		if (state != AnimationPlaybackState.Playing || elapsed == TimeSpan.Zero || speed == 0)
			return false;

		var delta = elapsed.Ticks * Math.Abs (speed);
		if (double.IsInfinity (delta) || delta > TimeSpan.MaxValue.Ticks)
			throw new OverflowException ("Scaled elapsed time exceeds the supported TimeSpan tick range.");

		decimal wholeDelta;
		decimal fractionalDelta;
		var tinyFraction = subDecimalTicks;
		if (Math.Abs (speed) >= 1e-28) {
			var preciseDelta = (decimal)elapsed.Ticks * (decimal)Math.Abs (speed);
			if (preciseDelta > TimeSpan.MaxValue.Ticks)
				throw new OverflowException ("Scaled elapsed time exceeds the supported TimeSpan tick range.");
			wholeDelta = decimal.Truncate (preciseDelta);
			fractionalDelta = preciseDelta - wholeDelta;
		} else {
			// Accumulate speeds too small for decimal separately, carrying any
			// representable part into the ordinary fraction without rounding to zero.
			wholeDelta = 0;
			var tiny = tinyFraction + direction * delta;
			var represented = (decimal)tiny;
			tinyFraction = tiny - (double)represented;
			fractionalDelta = direction * represented;
		}

		var fraction = fractionalTicks + direction * fractionalDelta;
		var carry = decimal.Truncate (fraction);
		var position = offset + direction * wholeDelta + carry;
		fraction -= carry;
		var length = PlaybackDuration.Ticks;
		var beforeEdge = direction > 0
			? position < length || (position == length && CompareFraction (fraction, tinyFraction) < 0)
			: position > 0 || (position == 0 && CompareFraction (fraction, tinyFraction) > 0);
		if (beforeEdge) {
			offset = position;
			fractionalTicks = fraction;
			subDecimalTicks = tinyFraction;
			return false;
		}

		var remaining = direction > 0 ? position - length : -position;
		fraction *= direction;
		tinyFraction *= direction;
		if (legs == 1) {
			CompleteAt (direction);
			return true;
		}
		if (legs > 0)
			legs--;
		if (repeat.IsPingPong)
			direction = -direction;

		var whole = decimal.Truncate (remaining / length);
		var remainder = remaining - whole * length;
		if (remainder == 0 && CompareFraction (fraction, tinyFraction) < 0) {
			whole--;
			remainder = length;
		}
		if (legs > 0 && whole >= legs) {
			var finalDirection = repeat.IsPingPong && (legs - 1) % 2 != 0 ? -direction : direction;
			CompleteAt (finalDirection);
			return true;
		}
		if (legs > 0)
			legs -= (long)whole;
		if (repeat.IsPingPong && whole % 2 != 0)
			direction = -direction;
		offset = direction > 0 ? remainder : length - remainder;
		fractionalTicks = direction * fraction;
		subDecimalTicks = direction * tinyFraction;
		return false;
	}

	private static int CompareFraction (decimal fraction, double tinyFraction) =>
		tinyFraction == 0 ? Math.Sign (fraction) : Math.Sign ((double)fraction + tinyFraction);

	private void Reset ()
	{
		direction = outwardDirection;
		offset = direction > 0 ? 0 : PlaybackDuration.Ticks;
		fractionalTicks = 0;
		subDecimalTicks = 0;
		legs = repeat.Legs;
		positioned = false;
	}

	private void CompleteAt (int finalDirection)
	{
		offset = finalDirection > 0 ? PlaybackDuration.Ticks : 0;
		fractionalTicks = 0;
		subDecimalTicks = 0;
		state = AnimationPlaybackState.Completed;
	}
}
