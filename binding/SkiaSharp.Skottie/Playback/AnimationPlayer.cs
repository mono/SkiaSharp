#nullable enable
using System;

namespace SkiaSharp.Skottie;

/// <summary>Advances and renders one borrowed animation using elapsed time supplied by its host.</summary>
/// <remarks>The caller keeps the animation alive longer than the player and serializes all access to
/// the animation, player, and canvas. Disposing this player never disposes its animation.
/// After either is disposed, all operations except reading <see cref="State"/> and disposing the player
/// throw <see cref="ObjectDisposedException"/>.</remarks>
internal sealed class AnimationPlayer : IDisposable
{
	private Animation? animation;
	private readonly PlaybackTimeline timeline;
	private readonly double fps;
	private readonly SKSize size;
	private readonly float inPoint;
	private readonly float outPoint;
	private uint firstFrame;
	private uint lastFrame;
	private bool disposed;

	/// <summary>Creates a player for a fixed, borrowed animation and evaluates its initial frame.</summary>
	/// <exception cref="ArgumentNullException">The animation is null.</exception>
	/// <exception cref="ObjectDisposedException">The borrowed animation has already been disposed.</exception>
	/// <exception cref="ArgumentException">The animation's playback metadata cannot be represented safely.</exception>
	public AnimationPlayer (Animation animation)
	{
		this.animation = animation ?? throw new ArgumentNullException (nameof (animation));
		EnsureAnimation ();
		fps = animation.Fps;
		size = animation.Size;
		var rawIn = animation.InPoint;
		var rawOut = animation.OutPoint;
		if (!Finite (fps) || fps <= 0 ||
			!Finite (rawIn) || !Finite (rawOut) ||
			!Finite (size.Width) || !Finite (size.Height) ||
			size.Width <= 0 || size.Height <= 0 || rawOut < rawIn ||
			rawIn < -float.MaxValue || rawIn > float.MaxValue ||
			rawOut < -float.MaxValue || rawOut > float.MaxValue)
			throw new ArgumentException ("Animation playback metadata must be finite and representable.", nameof (animation));
		// Derive tick-precision duration from the frame domain rather than
		// TimeSpan.FromSeconds, which rounds to milliseconds on older frameworks.
		var ticksFromFrames = (rawOut - rawIn) / fps * TimeSpan.TicksPerSecond;
		if (!Finite (ticksFromFrames) || ticksFromFrames >= 9223372036854775808.0)
			throw new ArgumentException ("The animation duration exceeds TimeSpan's supported range.", nameof (animation));
		var duration = new TimeSpan ((long)Math.Round (ticksFromFrames));
		if (duration == TimeSpan.Zero && rawOut > rawIn)
			throw new ArgumentException ("A timed animation must have a representable nonzero duration.", nameof (animation));
		inPoint = (float)rawIn;
		outPoint = (float)rawOut;
		if (duration > TimeSpan.Zero && outPoint <= inPoint)
			throw new ArgumentException ("A timed animation must have a nonempty frame interval.", nameof (animation));

		timeline = new PlaybackTimeline (duration);
		if (duration > TimeSpan.Zero)
			(firstFrame, lastFrame) = FrameBounds (null);
		// Skottie does not define rendering until the first seek.
		animation.SeekFrame (0);
	}

	/// <summary>Occurs once when a finite run reaches its natural terminal position.</summary>
	/// <remarks>The state and final frame are committed before handlers run. Handlers may dispose or restart the player.</remarks>
	public event EventHandler? Completed;

	/// <summary>Gets the playback state, including <see cref="AnimationPlaybackState.Disposed"/> after disposal.</summary>
	public AnimationPlaybackState State => disposed ? AnimationPlaybackState.Disposed : timeline.State;

	/// <summary>Gets the full composition duration, regardless of the selected range.</summary>
	public TimeSpan Duration { get { EnsureAnimation (); return timeline.Duration; } }

	/// <summary>Gets the duration of the selected playback range.</summary>
	public TimeSpan PlaybackDuration { get { EnsureAnimation (); return timeline.PlaybackDuration; } }

	/// <summary>Gets the current position relative to the start of the full composition.</summary>
	public TimeSpan Position { get { EnsureAnimation (); return timeline.Position; } }

	/// <summary>Gets the asset's frame rate.</summary>
	public double Fps { get { EnsureAnimation (); return fps; } }

	/// <summary>Gets the intrinsic animation dimensions.</summary>
	public SKSize Size { get { EnsureAnimation (); return size; } }

	/// <summary>Gets or sets a finite signed playback multiplier; zero holds the current frame.</summary>
	/// <remarks>Changing sign starts a new directional run from the current position without resuming a paused or completed player.</remarks>
	public double Speed {
		get { EnsureAnimation (); return timeline.Speed; }
		set { EnsureAnimation (); timeline.Speed = value; }
	}

	/// <summary>Gets or sets the repeat policy, resetting its budget at the current position without resuming playback.</summary>
	public AnimationRepeat Repeat {
		get { EnsureAnimation (); return timeline.Repeat; }
		set { EnsureAnimation (); timeline.Repeat = value; }
	}

	/// <summary>Gets or sets the exclusive-end playback range; null selects the entire composition.</summary>
	/// <remarks>A change resets to the speed's outward edge and rewinds completed playback. A default
	/// <see cref="AnimationRange"/> is invalid, as is a range outside the composition or one without a representable native frame.</remarks>
	public AnimationRange? Range {
		get { EnsureAnimation (); return timeline.Range; }
		set {
			EnsureAnimation ();
			if (value == timeline.Range)
				return;
			// Validate both logical and native frame boundaries before mutating the timeline.
			if (value.HasValue &&
				(value.Value.Start < TimeSpan.Zero || value.Value.End <= value.Value.Start ||
				 value.Value.End > timeline.Duration))
				throw new ArgumentOutOfRangeException (nameof (value));
			var bounds = timeline.Duration == TimeSpan.Zero ? (0U, 0U) : FrameBounds (value);
			timeline.Range = value;
			(firstFrame, lastFrame) = bounds;
			Evaluate ();
		}
	}

	/// <summary>Starts or resumes the current run; completed playback starts a new run from its outward edge.</summary>
	/// <remarks>A zero-duration composition completes synchronously once per play run.</remarks>
	public void Play ()
	{
		EnsureAnimation ();
		var previous = timeline.State;
		var oldPosition = timeline.Position;
		var completed = timeline.Play ();
		if (timeline.Duration > TimeSpan.Zero && (previous == AnimationPlaybackState.Completed || oldPosition != timeline.Position))
			Evaluate ();
		if (completed)
			Completed?.Invoke (this, EventArgs.Empty);
	}

	/// <summary>Suspends playback without changing its position or remaining repeat budget.</summary>
	public void Pause () { EnsureAnimation (); timeline.Pause (); }

	/// <summary>Rewinds to the outward boundary and resets the repeat budget without completing.</summary>
	public void Stop ()
	{
		EnsureAnimation ();
		timeline.Stop ();
		if (timeline.Duration > TimeSpan.Zero)
			Evaluate ();
	}

	/// <summary>Clamps a composition-relative time to the range and evaluates it immediately.</summary>
	/// <remarks>Seeking prepares a fresh repeat run without completing or changing an active/paused state.
	/// Seeking after completion leaves the player paused.</remarks>
	public void Seek (TimeSpan position)
	{
		EnsureAnimation ();
		timeline.Seek (position);
		if (timeline.Duration > TimeSpan.Zero)
			Evaluate ();
	}

	/// <summary>Seeks to a frame offset relative to the composition's in-point, not an absolute native frame number.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The frame is not finite.</exception>
	public void SeekFrame (double relativeFrame)
	{
		EnsureAnimation ();
		if (!Finite (relativeFrame))
			throw new ArgumentOutOfRangeException (nameof (relativeFrame));
		if (timeline.Duration == TimeSpan.Zero) {
			Seek (TimeSpan.Zero);
			return;
		}
		var seconds = relativeFrame / fps;
		var durationSeconds = timeline.Duration.Ticks / (double)TimeSpan.TicksPerSecond;
		if (seconds <= 0)
			Seek (TimeSpan.Zero);
		else if (seconds >= durationSeconds)
			Seek (timeline.Duration);
		else
			Seek (new TimeSpan ((long)Math.Round (seconds * TimeSpan.TicksPerSecond)));
	}

	/// <summary>Advances by a nonnegative elapsed interval, evaluating the final frame at most once.</summary>
	/// <returns>True if the evaluated timeline position changed, indicating that the host may need to repaint.</returns>
	/// <exception cref="ArgumentOutOfRangeException">Elapsed time is negative.</exception>
	/// <exception cref="OverflowException">Elapsed time multiplied by speed is not representable in ticks.</exception>
	public bool Advance (TimeSpan elapsed)
	{
		EnsureAnimation ();
		var oldPosition = timeline.PrecisePosition;
		var completed = timeline.Advance (elapsed);
		var changed = oldPosition != timeline.PrecisePosition;
		if (changed)
			Evaluate ();
		if (completed)
			Completed?.Invoke (this, EventArgs.Empty);
		return changed;
	}

	/// <summary>Draws the evaluated frame into the supplied rectangle without clearing the canvas.</summary>
	public void Render (SKCanvas canvas, SKRect destination)
	{
		ValidateCanvas (canvas);
		animation!.Render (canvas, destination);
	}

	/// <summary>Draws the evaluated frame into the supplied rectangle using native render flags, without clearing the canvas.</summary>
	/// <exception cref="ArgumentNullException">The canvas is null.</exception>
	/// <exception cref="ObjectDisposedException">The player, animation, or canvas is disposed.</exception>
	public void Render (SKCanvas canvas, SKRect destination, AnimationRenderFlags flags)
	{
		ValidateCanvas (canvas);
		animation!.Render (canvas, destination, flags);
	}

	/// <summary>Disposes player state and event handlers, but never disposes the borrowed animation.</summary>
	public void Dispose ()
	{
		if (disposed)
			return;
		disposed = true;
		Completed = null;
		animation = null;
	}

	private void EnsureAnimation ()
	{
		if (disposed)
			throw new ObjectDisposedException (nameof (AnimationPlayer));
		if (animation!.Handle == IntPtr.Zero)
			throw new ObjectDisposedException (nameof (Animation));
	}

	private void ValidateCanvas (SKCanvas canvas)
	{
		EnsureAnimation ();
		if (canvas == null)
			throw new ArgumentNullException (nameof (canvas));
		if (canvas.Handle == IntPtr.Zero)
			throw new ObjectDisposedException (nameof (canvas));
	}

	private void Evaluate ()
	{
		EnsureAnimation ();
		if (timeline.Duration == TimeSpan.Zero) {
			animation!.SeekFrame (0);
			return;
		}
		var frame = timeline.PositionTicks * fps / TimeSpan.TicksPerSecond;
		var bits = FloatBits ((float)frame);
		if (frame <= 0 || bits < firstFrame)
			bits = firstFrame;
		if (frame >= timeline.Duration.Ticks * fps / TimeSpan.TicksPerSecond || bits > lastFrame)
			bits = lastFrame;
		animation!.SeekFrame (FromBits (bits));
	}

	private (uint First, uint Last) FrameBounds (AnimationRange? range)
	{
		var start = range?.Start.Ticks ?? 0;
		var end = range?.End.Ticks ?? timeline.Duration.Ticks;
		var firstTarget = (double)inPoint + start * fps / TimeSpan.TicksPerSecond;
		var endTarget = range.HasValue
			? Math.Min ((double)outPoint, (double)inPoint + end * fps / TimeSpan.TicksPerSecond)
			: outPoint;
		if (!Finite (firstTarget) || !Finite (endTarget) || endTarget <= firstTarget)
			throw new ArgumentOutOfRangeException (nameof (range), "The range cannot be represented as native frames.");
		var first = FirstAtOrAbove (firstTarget);
		var exclusiveEnd = FirstAtOrAbove (endTarget);
		if (exclusiveEnd == 0 || NativeFrame (exclusiveEnd) < endTarget || first >= exclusiveEnd ||
			NativeFrame (first) >= endTarget || NativeFrame (exclusiveEnd - 1) < firstTarget)
			throw new ArgumentOutOfRangeException (nameof (range), "The range contains no representable native frame.");
		return (first, exclusiveEnd - 1);
	}

	// Binary search the nonnegative float offsets that the C shim can actually pass to Skottie.
	// Test the rounded float sum, not just the offset: a large or negative in-point can
	// otherwise round an exclusive range end back into the following frame.
	private uint FirstAtOrAbove (double target)
	{
		uint low = 0, high = 0x7f7fffff;
		while (low < high) {
			var middle = low + (high - low) / 2;
			if (NativeFrame (middle) >= target)
				high = middle;
			else
				low = middle + 1;
		}
		return low;
	}

	private double NativeFrame (uint offsetBits) => (float)((double)inPoint + FromBits (offsetBits));

	private static unsafe uint FloatBits (float value) => *(uint*)&value;
	private static unsafe float FromBits (uint bits) => *(float*)&bits;
	private static bool Finite (double value) => !double.IsNaN (value) && !double.IsInfinity (value);
}
