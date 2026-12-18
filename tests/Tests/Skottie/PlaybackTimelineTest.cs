using System;
using SkiaSharp.Skottie;
using Xunit;

namespace SkiaSharp.Tests;

public class PlaybackTimelineTest
{
	private static readonly TimeSpan Second = TimeSpan.FromSeconds (1);
	private static TimeSpan Seconds (double value) => TimeSpan.FromSeconds (value);

	[Fact]
	public void ValueTypesValidateAndCompareByValue ()
	{
		var range = new AnimationRange (Second, Seconds (2));
		Assert.Equal (Second, range.Start);
		Assert.Equal (Seconds (2), range.End);
		Assert.Equal (range, new AnimationRange (Second, Seconds (2)));
		Assert.True (range == new AnimationRange (Second, Seconds (2)));
		Assert.True (range != new AnimationRange (Second, Seconds (3)));
		Assert.Equal (range.GetHashCode (), new AnimationRange (Second, Seconds (2)).GetHashCode ());
		Assert.Throws<ArgumentOutOfRangeException> (() => new AnimationRange (-Second, Second));
		Assert.Throws<ArgumentOutOfRangeException> (() => new AnimationRange (Second, Second));
		Assert.Throws<ArgumentOutOfRangeException> (() => new AnimationRange (Second, TimeSpan.Zero));
		Assert.Equal (AnimationRepeat.Once, default (AnimationRepeat));
		Assert.Equal (AnimationRepeat.Once, AnimationRepeat.Restart (0));
		Assert.Equal (AnimationRepeat.Once.GetHashCode (), AnimationRepeat.Restart (0).GetHashCode ());
		Assert.Equal (AnimationRepeat.PingPong (int.MaxValue), AnimationRepeat.PingPong (int.MaxValue));
		Assert.NotEqual (AnimationRepeat.PingPongForever, AnimationRepeat.Forever);
		Assert.NotEqual (AnimationRepeat.PingPong (0), AnimationRepeat.Once);
		Assert.Throws<ArgumentOutOfRangeException> (() => AnimationRepeat.Restart (-1));
		Assert.Throws<ArgumentOutOfRangeException> (() => AnimationRepeat.PingPong (-1));
	}

	[Fact]
	public void OnceCompletesAtExactBoundaryOnlyWhenAdvancing ()
	{
		var t = new PlaybackTimeline (Second);
		Assert.Equal (AnimationPlaybackState.Stopped, t.State);
		Assert.Equal (TimeSpan.Zero, t.Position);
		Assert.False (t.Advance (Second));
		Assert.False (t.Play ());
		Assert.False (t.Play ());
		Assert.False (t.Advance (TimeSpan.Zero));
		Assert.False (t.Advance (Seconds (0.5)));
		Assert.Equal (Seconds (0.5), t.Position);
		t.Pause ();
		Assert.Equal (AnimationPlaybackState.Paused, t.State);
		Assert.False (t.Advance (Second));
		t.Play ();
		Assert.True (t.Advance (Seconds (0.5)));
		Assert.Equal (Second, t.Position);
		Assert.Equal (AnimationPlaybackState.Completed, t.State);
		Assert.False (t.Advance (Second));
		t.Play ();
		Assert.Equal (TimeSpan.Zero, t.Position);
		Assert.Equal (AnimationPlaybackState.Playing, t.State);
	}

	[Fact]
	public void PreparedSeekPersistsThroughPlayAndResetsBudget ()
	{
		var t = new PlaybackTimeline (Second);
		t.Repeat = AnimationRepeat.Restart (1);
		t.Seek (Seconds (0.5));
		Assert.Equal (AnimationPlaybackState.Stopped, t.State);
		t.Play ();
		Assert.False (t.Advance (Seconds (0.5)));
		Assert.Equal (TimeSpan.Zero, t.Position);
		Assert.True (t.Advance (Second));
		t.Seek (Seconds (0.25));
		Assert.Equal (AnimationPlaybackState.Paused, t.State);
		Assert.Equal (Seconds (0.25), t.Position);
		t.Play ();
		Assert.False (t.Advance (Seconds (0.75)));
		Assert.Equal (TimeSpan.Zero, t.Position);
	}

	[Fact]
	public void RestartCarriesOvershootAndConsumesOnlyAdditionalTraversals ()
	{
		var t = new PlaybackTimeline (Second);
		t.Repeat = AnimationRepeat.Restart (2);
		t.Play ();
		Assert.False (t.Advance (Seconds (2.25)));
		Assert.Equal (Seconds (0.25), t.Position);
		Assert.True (t.Advance (Second));
		Assert.Equal (Second, t.Position);
		Assert.Equal (AnimationPlaybackState.Completed, t.State);
		t.Stop ();
		Assert.Equal (TimeSpan.Zero, t.Position);
		Assert.Equal (AnimationPlaybackState.Stopped, t.State);
	}

	[Fact]
	public void PingPongChangesDirectionAtExactEndsAndCompletesOnReturn ()
	{
		var t = new PlaybackTimeline (Second);
		t.Repeat = AnimationRepeat.PingPong (1);
		t.Play ();
		Assert.False (t.Advance (Second));
		Assert.Equal (Second, t.Position);
		Assert.False (t.Advance (Second));
		Assert.Equal (TimeSpan.Zero, t.Position);
		Assert.False (t.Advance (Seconds (1.25)));
		Assert.Equal (Seconds (0.75), t.Position);
		Assert.True (t.Advance (Second));
		Assert.Equal (TimeSpan.Zero, t.Position);
	}

	[Fact]
	public void ReversePlaybackWithinRangeAndSeekAtEnd ()
	{
		var t = new PlaybackTimeline (Seconds (4));
		t.Speed = -1;
		t.Range = new AnimationRange (Second, Seconds (3));
		Assert.Equal (Seconds (3), t.Position);
		Assert.Equal (Seconds (2), t.PlaybackDuration);
		t.Seek (Seconds (5));
		t.Play ();
		Assert.False (t.Advance (Seconds (0.5)));
		Assert.Equal (Seconds (2.5), t.Position);
		Assert.True (t.Advance (Seconds (4)));
		Assert.Equal (Second, t.Position);
		t.Stop ();
		Assert.Equal (Seconds (3), t.Position);
		t.Repeat = AnimationRepeat.PingPong (0);
		t.Play ();
		Assert.False (t.Advance (Seconds (2)));
		Assert.Equal (Second, t.Position);
		Assert.True (t.Advance (Seconds (2)));
		Assert.Equal (Seconds (3), t.Position);
	}

	[Fact]
	public void ReverseRestartCarriesAcrossExactBoundary ()
	{
		var t = new PlaybackTimeline (Seconds (4));
		t.Speed = -1;
		t.Range = new AnimationRange (Second, Seconds (3));
		t.Repeat = AnimationRepeat.Restart (1);
		t.Play ();
		Assert.False (t.Advance (Seconds (2)));
		Assert.Equal (Seconds (3), t.Position);
		Assert.True (t.Advance (Seconds (2)));
		Assert.Equal (Second, t.Position);
	}

	[Fact]
	public void RepeatResetAtCurrentPositionDoesNotAutoResume ()
	{
		var t = new PlaybackTimeline (Second);
		t.Play ();
		Assert.True (t.Advance (Second));
		t.Repeat = AnimationRepeat.Restart (2);
		Assert.Equal (AnimationPlaybackState.Completed, t.State);
		Assert.Equal (Second, t.Position);
		t.Seek (Seconds (0.5));
		t.Play ();
		Assert.False (t.Advance (Seconds (2)));
		Assert.Equal (Seconds (0.5), t.Position);
		Assert.True (t.Advance (Second));
	}

	[Fact]
	public void PlaybackContractKeepsBudgetWhenRepeatIsUnchanged ()
	{
		var t = new PlaybackTimeline (Second) { Repeat = AnimationRepeat.Restart (1) };
		t.Play ();
		Assert.False (t.Advance (Second));

		t.Repeat = AnimationRepeat.Restart (1);
		Assert.True (t.Advance (Second));
		Assert.Equal (AnimationPlaybackState.Completed, t.State);
	}

	[Fact]
	public void FreshReversePlaySelectsEndButDirectionalChangePreservesPosition ()
	{
		var t = new PlaybackTimeline (Second);
		t.Speed = -1;
		Assert.Equal (TimeSpan.Zero, t.Position);
		t.Play ();
		Assert.Equal (Second, t.Position);
		t.Seek (Seconds (0.25));
		t.Speed = 1;
		Assert.Equal (Seconds (0.25), t.Position);
		Assert.True (t.Advance (Second));
		Assert.Equal (Second, t.Position);
	}

	[Fact]
	public void SpeedZeroAndMagnitudePreservePhaseAndAccumulatedFractionalTicks ()
	{
		var t = new PlaybackTimeline (TimeSpan.FromTicks (100));
		t.Repeat = AnimationRepeat.PingPong (0);
		t.Play ();
		Assert.False (t.Advance (TimeSpan.FromTicks (110)));
		Assert.Equal (TimeSpan.FromTicks (90), t.Position);
		t.Speed = 0;
		Assert.False (t.Advance (Second));
		t.Speed = 0.1;
		for (var i = 0; i < 100; i++)
			Assert.False (t.Advance (TimeSpan.FromTicks (1)));
		Assert.Equal (TimeSpan.FromTicks (80), t.Position);
		t.Speed = 1;
		Assert.True (t.Advance (TimeSpan.FromTicks (80)));
		Assert.Equal (TimeSpan.Zero, t.Position);
	}

	[Theory]
	[InlineData(0.0001, 1)]
	[InlineData(-0.0001, -1)]
	public void SmallAdvancesAccumulateAtLargePositions (double speed, long ticks)
	{
		var start = TimeSpan.FromDays (12);
		var t = new PlaybackTimeline (TimeSpan.FromDays (14)) { Speed = speed };
		t.Seek (start);
		t.Play ();

		for (var i = 0; i < 10000; i++)
			Assert.False (t.Advance (TimeSpan.FromTicks (1)));

		Assert.Equal (start + TimeSpan.FromTicks (ticks), t.Position);
	}

	[Fact]
	public void SmallAdvancesNearMaximumTimeSpanDoNotRoundToCompletion ()
	{
		var t = new PlaybackTimeline (TimeSpan.MaxValue);
		var start = TimeSpan.FromTicks (long.MaxValue - 3);
		t.Seek (start);
		Assert.Equal (start, t.Position);
		t.Play ();

		Assert.False (t.Advance (TimeSpan.FromTicks (1)));
		Assert.Equal (TimeSpan.FromTicks (long.MaxValue - 2), t.Position);
		Assert.True (t.Advance (TimeSpan.FromTicks (2)));
		Assert.Equal (TimeSpan.MaxValue, t.Position);
	}

	[Fact]
	public void SubDecimalSpeedsAreNotSilentlyTreatedAsZero ()
	{
		var t = new PlaybackTimeline (TimeSpan.FromTicks (10)) { Speed = 0.5 };
		t.Play ();
		Assert.False (t.Advance (TimeSpan.FromTicks (1)));
		Assert.Equal (TimeSpan.Zero, t.Position);

		t.Speed = 1e-30;
		Assert.False (t.Advance (TimeSpan.FromTicks (1)));
		Assert.Equal (TimeSpan.FromTicks (1), t.Position);
		Assert.Equal (AnimationPlaybackState.Playing, t.State);
	}

	[Theory]
	[InlineData(false, -1, 0.1)]
	[InlineData(false, 3, -0.1)]
	[InlineData(true, -1, -0.1)]
	[InlineData(true, 3, 0.1)]
	[InlineData(false, -1, -0.5)]
	[InlineData(true, -1, 0.125)]
	[InlineData(false, 3, 2.0)]
	[InlineData(true, 3, -2.0)]
	public void ClosedFormAdvanceMatchesSmallSteppingReference (bool pingPong, int repeats, double speed)
	{
		var repeat = repeats < 0
			? (pingPong ? AnimationRepeat.PingPongForever : AnimationRepeat.Forever)
			: (pingPong ? AnimationRepeat.PingPong (repeats) : AnimationRepeat.Restart (repeats));
		var timeline = new PlaybackTimeline (TimeSpan.FromTicks (100)) {
			Speed = speed,
			Repeat = repeat,
			Range = new AnimationRange (TimeSpan.FromTicks (20), TimeSpan.FromTicks (28))
		};
		timeline.Play ();
		var direction = Math.Sign (speed);
		decimal position = direction > 0 ? 20 : 28;
		var legs = repeats < 0 ? -1 : (repeats + 1) * (pingPong ? 2 : 1);
		var complete = false;
		var random = new Random (731);

		for (var i = 0; i < 200; i++) {
			var elapsed = random.Next (0, 41);
			var delta = elapsed * (decimal)Math.Abs (speed);
			var justCompleted = false;
			while (delta > 0 && !complete) {
				var edge = direction > 0 ? 28 : 20;
				var distance = Math.Abs (edge - position);
				if (delta < distance) {
					position += direction * delta;
					break;
				}
				delta -= distance;
				position = edge;
				if (legs == 1) {
					complete = justCompleted = true;
				} else {
					if (legs > 0)
						legs--;
					if (pingPong)
						direction = -direction;
					else
						position = direction > 0 ? 20 : 28;
				}
			}

			Assert.Equal (justCompleted, timeline.Advance (TimeSpan.FromTicks (elapsed)));
			Assert.Equal (TimeSpan.FromTicks ((long)decimal.Round (position)), timeline.Position);
			Assert.Equal (complete ? AnimationPlaybackState.Completed : AnimationPlaybackState.Playing, timeline.State);
		}
	}

	[Fact]
	public void ReverseSignResetsBudgetWithoutResumingCompletedOrPaused ()
	{
		var t = new PlaybackTimeline (Second);
		t.Play ();
		Assert.True (t.Advance (Second));
		t.Speed = -1;
		Assert.Equal (AnimationPlaybackState.Completed, t.State);
		t.Play ();
		Assert.Equal (Second, t.Position);
		t.Pause ();
		t.Speed = 1;
		Assert.Equal (AnimationPlaybackState.Paused, t.State);
		Assert.False (t.Advance (Second));
	}

	[Fact]
	public void RangeMutationsAreAtomicAndResetState ()
	{
		var t = new PlaybackTimeline (Seconds (4));
		t.Play ();
		t.Range = new AnimationRange (Second, Seconds (2));
		Assert.Equal (Second, t.Position);
		Assert.Equal (AnimationPlaybackState.Playing, t.State);
		Assert.Throws<ArgumentOutOfRangeException> (() => t.Range = default (AnimationRange));
		Assert.Throws<ArgumentOutOfRangeException> (() => t.Range = new AnimationRange (Second, Seconds (5)));
		Assert.Equal (Second, t.Position);
		Assert.Equal (new AnimationRange (Second, Seconds (2)), t.Range);
		Assert.True (t.Advance (Second));
		t.Range = null;
		Assert.Equal (TimeSpan.Zero, t.Position);
		Assert.Equal (AnimationPlaybackState.Stopped, t.State);
		t.Play ();
		t.Pause ();
		t.Range = new AnimationRange (Second, Seconds (3));
		Assert.Equal (AnimationPlaybackState.Paused, t.State);
		Assert.Equal (Second, t.Position);
	}

	[Fact]
	public void InvalidAdvanceAndSpeedDoNotMutatePlayback ()
	{
		var t = new PlaybackTimeline (Second);
		Assert.Throws<ArgumentOutOfRangeException> (() => t.Advance (-Second));
		t.Play ();
		Assert.Throws<ArgumentOutOfRangeException> (() => t.Speed = double.NaN);
		Assert.Throws<ArgumentOutOfRangeException> (() => t.Speed = double.PositiveInfinity);
		t.Speed = double.MaxValue;
		Assert.Throws<OverflowException> (() => t.Advance (Second));
		Assert.Equal (TimeSpan.Zero, t.Position);
		Assert.Equal (AnimationPlaybackState.Playing, t.State);
		t.Speed = 1;
		Assert.True (t.Advance (Second));
		Assert.Throws<ArgumentOutOfRangeException> (() => t.Advance (-Second));
		Assert.Equal (AnimationPlaybackState.Completed, t.State);
	}

	[Fact]
	public void StaticDurationCompletesOncePerPlayWithoutRepetition ()
	{
		var t = new PlaybackTimeline (TimeSpan.Zero);
		Assert.Equal (TimeSpan.Zero, t.Position);
		Assert.True (t.Play ());
		Assert.Equal (AnimationPlaybackState.Completed, t.State);
		Assert.False (t.Advance (Second));
		t.Seek (Second);
		Assert.Equal (AnimationPlaybackState.Paused, t.State);
		Assert.True (t.Play ());
		Assert.Throws<ArgumentOutOfRangeException> (() => t.Range = new AnimationRange (TimeSpan.Zero, Second));
	}

	[Fact]
	public void HugeDeltaAndMaximumFiniteRepeatStayBounded ()
	{
		var t = new PlaybackTimeline (Second);
		t.Repeat = AnimationRepeat.Restart (int.MaxValue);
		t.Play ();
		Assert.True (t.Advance (TimeSpan.MaxValue));
		Assert.Equal (Second, t.Position);
		t.Stop ();
		t.Repeat = AnimationRepeat.PingPong (int.MaxValue);
		t.Play ();
		Assert.True (t.Advance (TimeSpan.MaxValue));
		Assert.Equal (TimeSpan.Zero, t.Position);
		t.Stop ();
		t.Repeat = AnimationRepeat.Forever;
		t.Play ();
		Assert.False (t.Advance (Seconds (100001.25)));
		Assert.Equal (Seconds (0.25), t.Position);
		t.Stop ();
		t.Repeat = AnimationRepeat.PingPongForever;
		t.Play ();
		Assert.False (t.Advance (Seconds (100001.25)));
		Assert.Equal (Seconds (0.75), t.Position);
		var tick = new PlaybackTimeline (TimeSpan.FromTicks (1));
		tick.Repeat = AnimationRepeat.PingPongForever;
		tick.Play ();
		Assert.False (tick.Advance (TimeSpan.MaxValue));
		Assert.Equal (TimeSpan.FromTicks (1), tick.Position);
	}
}
