using System;
using System.Globalization;
using System.Text;
using SkiaSharp.Skottie;
using Xunit;

namespace SkiaSharp.Tests;

public class AnimationPlayerRenderingTest : SKTest
{
	[Theory]
	[InlineData(20, 10)]
	[InlineData(-20, 10)]
	[InlineData(13.25, 23.5)]
	public void NativeFrameSeeksAreRelativeAndTheOutPointIsExclusive(double inPoint, double fps)
	{
		using var animation = CreateAnimation(inPoint, fps, 2);

		animation.SeekFrame(0);
		Assert.Equal(SKColors.Red, Render(animation));

		animation.SeekFrame(fps);
		Assert.Equal(SKColors.Lime, Render(animation));

		animation.SeekFrame(2 * fps);
		Assert.Equal(SKColors.Lime, Render(animation));

		animation.SeekFrameTime(0);
		Assert.Equal(SKColors.Red, Render(animation));
		animation.SeekFrameTime(1);
		Assert.Equal(SKColors.Lime, Render(animation));
	}

	[Fact]
	public void ConstructionEvaluatesAFrameAndDisposalDoesNotOwnTheAnimation()
	{
		using var animation = CreateAnimation(20, 10, 2);
		var handle = animation.Handle;
		using (var player = new AnimationPlayer(animation))
		{
			Assert.Equal(AnimationPlaybackState.Stopped, player.State);
			Assert.Equal(TimeSpan.Zero, player.Position);
			Assert.Equal(TimeSpan.FromSeconds(2), player.Duration);
			Assert.Equal(10, player.Fps);
			Assert.Equal(new SKSize(16, 16), player.Size);
			Assert.Equal(SKColors.Red, Render(player));
		}

		Assert.Equal(handle, animation.Handle);
		animation.SeekFrame(10);
		Assert.Equal(SKColors.Lime, Render(animation));
	}

	[Theory]
	[InlineData(20, 10)]
	[InlineData(-20, 10)]
	[InlineData(13.25, 23.5)]
	public void CompletingASubrangeDoesNotRenderItsExclusiveEnd(double inPoint, double fps)
	{
		using var animation = CreateAnimation(inPoint, fps, 2);
		using var player = new AnimationPlayer(animation)
		{
			Range = new AnimationRange(TimeSpan.FromSeconds(0.25), TimeSpan.FromSeconds(1))
		};
		var completions = 0;
		player.Completed += (_, _) => completions++;

		player.Play();
		Assert.True(player.Advance(TimeSpan.FromSeconds(3)));

		Assert.Equal(AnimationPlaybackState.Completed, player.State);
		Assert.Equal(TimeSpan.FromSeconds(1), player.Position);
		Assert.Equal(TimeSpan.FromSeconds(0.75), player.PlaybackDuration);
		Assert.Equal(SKColors.Red, Render(player));
		Assert.Equal(1, completions);
		Assert.False(player.Advance(TimeSpan.FromSeconds(3)));
		Assert.Equal(1, completions);
	}

	[Theory]
	[InlineData(20, 10)]
	[InlineData(-20, 10)]
	[InlineData(13.25, 23.5)]
	public void ReverseStartsBelowTheExclusiveEndAndFinishesAtTheRangeStart(double inPoint, double fps)
	{
		using var animation = CreateAnimation(inPoint, fps, 2);
		using var player = new AnimationPlayer(animation)
		{
			Speed = -1,
			Range = new AnimationRange(TimeSpan.FromSeconds(0.25), TimeSpan.FromSeconds(1))
		};

		player.Play();
		Assert.Equal(TimeSpan.FromSeconds(1), player.Position);
		Assert.Equal(SKColors.Red, Render(player));

		player.Advance(TimeSpan.FromSeconds(3));
		Assert.Equal(TimeSpan.FromSeconds(0.25), player.Position);
		Assert.Equal(AnimationPlaybackState.Completed, player.State);
		Assert.Equal(SKColors.Red, Render(player));
	}

	[Fact]
	public void AnUnrepresentableNativeRangeIsRejectedWithoutChangingThePlayer()
	{
		using var animation = CreateAnimation(20, 10, 2);
		using var player = new AnimationPlayer(animation);
		player.Seek(TimeSpan.FromSeconds(1.5));

		// No native float lies in [29.999999, 30) composition frames.
		var range = new AnimationRange(
			TimeSpan.FromTicks(TimeSpan.TicksPerSecond - 1),
			TimeSpan.FromSeconds(1));
		Assert.Throws<ArgumentOutOfRangeException>(() => player.Range = range);
		Assert.Null(player.Range);
		Assert.Equal(TimeSpan.FromSeconds(1.5), player.Position);
		Assert.Equal(SKColors.Lime, Render(player));
	}

	[Fact]
	public void InvalidFrameAndSpeedDoNotMutateAnEvaluatedFrame()
	{
		using var animation = CreateAnimation(20, 10, 2);
		using var player = new AnimationPlayer(animation);
		player.Seek(TimeSpan.FromSeconds(1.5));

		Assert.Throws<ArgumentOutOfRangeException>(() => player.SeekFrame(double.NaN));
		Assert.Throws<ArgumentOutOfRangeException>(() => player.SeekFrame(double.PositiveInfinity));
		Assert.Throws<ArgumentOutOfRangeException>(() => player.Speed = double.NegativeInfinity);

		Assert.Equal(1, player.Speed);
		Assert.Equal(TimeSpan.FromSeconds(1.5), player.Position);
		Assert.Equal(SKColors.Lime, Render(player));
	}

	[Theory]
	[InlineData(10)]
	[InlineData(23.5)]
	[InlineData(29.97)]
	public void FrameSeekingPreservesFractionalOffsets(double fps)
	{
		using var animation = CreateAnimation(20, fps, 2);
		using var player = new AnimationPlayer(animation);

		player.SeekFrame(player.Fps * 0.5);
		Assert.Equal(SKColors.Red, Render(player));
		Assert.Equal(AnimationPlaybackState.Stopped, player.State);

		player.SeekFrame(player.Fps * 1.5);
		Assert.Equal(SKColors.Lime, Render(player));
		Assert.Equal(1.5, player.Position.TotalSeconds, 6);
	}

	[Fact]
	public void RepeatOvershootRendersTheNewTraversalRatherThanItsOldEnd()
	{
		using var animation = CreateAnimation(20, 10, 2);
		using var player = new AnimationPlayer(animation)
		{
			Repeat = AnimationRepeat.Restart(1)
		};

		player.Play();
		player.Advance(TimeSpan.FromSeconds(2.5));
		Assert.Equal(TimeSpan.FromSeconds(0.5), player.Position);
		Assert.Equal(SKColors.Red, Render(player));

		player.Advance(TimeSpan.FromSeconds(1.5));
		Assert.Equal(AnimationPlaybackState.Completed, player.State);
		Assert.Equal(SKColors.Lime, Render(player));
	}

	[Fact]
	public void PlaybackContractReportsRedrawBeforeCompletion()
	{
		using var animation = CreateAnimation(20, 10, 2);
		using var player = new AnimationPlayer(animation);

		Assert.False(player.Advance(TimeSpan.FromSeconds(0.5)));
		player.Play();
		Assert.True(player.Advance(TimeSpan.FromSeconds(0.5)));
		Assert.Equal(AnimationPlaybackState.Playing, player.State);
		Assert.False(player.Advance(TimeSpan.Zero));

		player.Repeat = AnimationRepeat.Forever;
		Assert.False(player.Advance(TimeSpan.FromSeconds(2)));
		Assert.Equal(TimeSpan.FromSeconds(0.5), player.Position);
	}

	[Fact]
	public void PauseSeekAndStopEvaluateWithoutCompleting()
	{
		using var animation = CreateAnimation(20, 10, 2);
		using var player = new AnimationPlayer(animation);
		var completions = 0;
		player.Completed += (_, _) => completions++;
		player.Play();
		player.Advance(TimeSpan.FromSeconds(0.5));
		player.Pause();

		Assert.False(player.Advance(TimeSpan.FromSeconds(5)));
		Assert.Equal(SKColors.Red, Render(player));
		player.Seek(TimeSpan.FromSeconds(1.5));
		Assert.Equal(AnimationPlaybackState.Paused, player.State);
		Assert.Equal(SKColors.Lime, Render(player));

		player.Stop();
		Assert.Equal(TimeSpan.Zero, player.Position);
		Assert.Equal(SKColors.Red, Render(player));
		Assert.Equal(0, completions);
	}

	[Fact]
	public void StaticCompositionCompletesOnPlayWithoutScheduling()
	{
		using var animation = CreateAnimation(20, 10, 0);
		using var player = new AnimationPlayer(animation)
		{
			Repeat = AnimationRepeat.Forever
		};
		var completions = 0;
		player.Completed += (_, _) => completions++;

		Assert.Equal(TimeSpan.Zero, player.Duration);
		Assert.Equal(SKColors.Blue, Render(player));
		player.Play();
		Assert.Equal(AnimationPlaybackState.Completed, player.State);
		Assert.Equal(1, completions);
		Assert.False(player.Advance(TimeSpan.FromDays(1)));
		Assert.Equal(1, completions);
	}

	[Fact]
	public void CompletionCanDisposeBothPlayerAndBorrowedAnimation()
	{
		using var animation = CreateAnimation(20, 10, 2);
		using var player = new AnimationPlayer(animation);
		var completions = 0;
		player.Completed += (_, _) =>
		{
			Assert.Equal(AnimationPlaybackState.Completed, player.State);
			Assert.Equal(player.Duration, player.Position);
			completions++;
			player.Dispose();
			animation.Dispose();
		};

		player.Play();
		player.Advance(TimeSpan.FromSeconds(3));
		Assert.Equal(1, completions);
		Assert.Equal(AnimationPlaybackState.Disposed, player.State);
		Assert.Equal(IntPtr.Zero, animation.Handle);
	}

	[Fact]
	public void CompletionCanRestartWithoutTheOldAdvanceOverwritingIt()
	{
		using var animation = CreateAnimation(20, 10, 2);
		using var player = new AnimationPlayer(animation);
		var completions = 0;
		player.Completed += (_, _) =>
		{
			if (++completions == 1)
				player.Play();
		};

		player.Play();
		player.Advance(TimeSpan.FromSeconds(3));
		Assert.Equal(1, completions);
		Assert.Equal(AnimationPlaybackState.Playing, player.State);
		Assert.Equal(TimeSpan.Zero, player.Position);
		Assert.Equal(SKColors.Red, Render(player));

		player.Advance(TimeSpan.FromSeconds(2));
		Assert.Equal(2, completions);
		Assert.Equal(AnimationPlaybackState.Completed, player.State);
	}

	[Fact]
	public void CompletionCanSeekWithoutTheOldAdvanceOverwritingTheFrame()
	{
		using var animation = CreateAnimation(20, 10, 2);
		using var player = new AnimationPlayer(animation);
		player.Completed += (_, _) => player.Seek(TimeSpan.FromSeconds(0.5));

		player.Play();
		player.Advance(TimeSpan.FromSeconds(3));
		Assert.Equal(AnimationPlaybackState.Paused, player.State);
		Assert.Equal(TimeSpan.FromSeconds(0.5), player.Position);
		Assert.Equal(SKColors.Red, Render(player));
	}

	[Fact]
	public void RenderingPreservesCanvasContentsTransformAndSaveCount()
	{
		using var animation = CreateAnimation(20, 10, 2);
		using var player = new AnimationPlayer(animation);
		using var bitmap = new SKBitmap(16, 16);
		using var canvas = new SKCanvas(bitmap);
		canvas.Clear(SKColors.Blue);
		canvas.Translate(2, 3);
		var matrix = canvas.TotalMatrix;
		var saves = canvas.SaveCount;

		player.Render(canvas, SKRect.Create(8, 8), AnimationRenderFlags.DisableTopLevelClipping);

		Assert.Equal(matrix, canvas.TotalMatrix);
		Assert.Equal(saves, canvas.SaveCount);
		Assert.Equal(SKColors.Blue, bitmap.GetPixel(0, 0));
		Assert.Equal(SKColors.Red, bitmap.GetPixel(4, 5));
	}

	[Fact]
	public void PlayersRejectNullOrDisposedNativeObjects()
	{
		Assert.Throws<ArgumentNullException>(() => new AnimationPlayer(null!));
		using var animation = CreateAnimation(20, 10, 2);
		using var player = new AnimationPlayer(animation);
		using var bitmap = new SKBitmap(16, 16);
		using var canvas = new SKCanvas(bitmap);

		Assert.Throws<ArgumentNullException>(() => player.Render(null!, bitmap.Info.Rect));
		canvas.Dispose();
		Assert.Throws<ObjectDisposedException>(() => player.Render(canvas, bitmap.Info.Rect));

		animation.Dispose();
		Assert.Throws<ObjectDisposedException>(() => new AnimationPlayer(animation));
		Assert.Throws<ObjectDisposedException>(() => player.Seek(TimeSpan.Zero));
		Assert.Throws<ObjectDisposedException>(() => player.Play());
		Assert.Throws<ObjectDisposedException>(() => player.Advance(TimeSpan.FromSeconds(1)));
	}

	[Fact]
	public void TimedCompositionsCannotSilentlyBecomeStaticThroughRounding()
	{
		using var animation = CreateAnimation(0, 1e9, 1e-9);
		Assert.True(animation.OutPoint > animation.InPoint);
		Assert.Throws<ArgumentException>(() => new AnimationPlayer(animation));
	}

	[Fact]
	public void DurationUsesFrameMetadataWithoutMillisecondRounding()
	{
		using var animation = CreateAnimation(0, 1, 0.00025);
		using var player = new AnimationPlayer(animation);
		var ticks = (long)Math.Round((animation.OutPoint - animation.InPoint) / animation.Fps * TimeSpan.TicksPerSecond);
		Assert.Equal(TimeSpan.FromTicks(ticks), player.Duration);
		Assert.NotEqual(TimeSpan.Zero, player.Duration);
	}

	private static SKColor Render(Animation animation)
	{
		using var bitmap = new SKBitmap(16, 16);
		using var canvas = new SKCanvas(bitmap);
		canvas.Clear(SKColors.Transparent);
		animation.Render(canvas, bitmap.Info.Rect);
		return bitmap.GetPixel(8, 8);
	}

	private static SKColor Render(AnimationPlayer player)
	{
		using var bitmap = new SKBitmap(16, 16);
		using var canvas = new SKCanvas(bitmap);
		canvas.Clear(SKColors.Transparent);
		player.Render(canvas, bitmap.Info.Rect);
		return bitmap.GetPixel(8, 8);
	}

	private static Animation CreateAnimation(double inPoint, double fps, double duration)
	{
		var midpoint = inPoint + fps * duration / 2;
		var outPoint = inPoint + fps * duration;
		var json = """
			{
			  "v":"5.7.4","fr":$fps,"ip":$in,"op":$out,"w":16,"h":16,
			  "assets":[],
			  "layers":[
			    {"ty":1,"ind":1,"ip":$in,"op":$mid,"st":0,"sw":16,"sh":16,"sc":"#ff0000",
			     "ks":{"o":{"a":0,"k":100},"r":{"a":0,"k":0},"p":{"a":0,"k":[0,0,0]},"a":{"a":0,"k":[0,0,0]},"s":{"a":0,"k":[100,100,100]}}},
			    {"ty":1,"ind":2,"ip":$mid,"op":$out,"st":0,"sw":16,"sh":16,"sc":"#00ff00",
			     "ks":{"o":{"a":0,"k":100},"r":{"a":0,"k":0},"p":{"a":0,"k":[0,0,0]},"a":{"a":0,"k":[0,0,0]},"s":{"a":0,"k":[100,100,100]}}},
			    {"ty":1,"ind":3,"ip":$out,"op":$after,"st":0,"sw":16,"sh":16,"sc":"#0000ff",
			     "ks":{"o":{"a":0,"k":100},"r":{"a":0,"k":0},"p":{"a":0,"k":[0,0,0]},"a":{"a":0,"k":[0,0,0]},"s":{"a":0,"k":[100,100,100]}}}
			  ]
			}
			"""
			.Replace("$fps", fps.ToString("R", CultureInfo.InvariantCulture))
			.Replace("$in", inPoint.ToString("R", CultureInfo.InvariantCulture))
			.Replace("$mid", midpoint.ToString("R", CultureInfo.InvariantCulture))
			.Replace("$out", outPoint.ToString("R", CultureInfo.InvariantCulture))
			.Replace("$after", (outPoint + 100).ToString("R", CultureInfo.InvariantCulture));
		using var data = SKData.CreateCopy(Encoding.UTF8.GetBytes(json));
		var animation = Animation.Create(data);
		Assert.NotNull(animation);
		return animation;
	}
}
