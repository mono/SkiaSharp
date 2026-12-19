#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics;
using Microsoft.Maui;
using Microsoft.Maui.Graphics;
using SkiaSharp.Skottie;

namespace SkiaSharp.Views.Maui.Controls;

public partial class SKLottieView
{
	private enum PlaybackCommand { None, Play, Pause, Stop, Seek }

	private readonly object nativeGate = new ();
	private readonly Queue<(PlaybackCommand Command, TimeSpan Position)> pendingCommands = new ();
	private double requestedSpeed = 1;
	private int requestedRepeats;
	private SKLottieRepeatMode requestedRepeatMode;
	private SKLottiePlaybackRange? requestedRange;
	private Aspect requestedAspect = Aspect.AspectFit;
	private Point requestedAlignment = new (0.5, 0.5);
	private bool nativePlayIntent = true;
	private bool settingsDirty = true;
	private bool nativeCanAdvance;
	private bool publishingProgress;
	private TimeSpan publishedPosition;
	private long lastFrameStamp;
	private FrameSnapshot? pendingSnapshot;
	private bool snapshotDispatchQueued;

	private readonly record struct FrameSnapshot (int SourceGeneration, int RunRevision, TimeSpan Position,
		bool Complete, bool CompletedNaturally);

	private void SetPlayIntent (bool enabled, bool restartCompleted = false)
	{
		if (viewDisposed)
			return;
		if (IsAnimationEnabled != enabled) {
			IsAnimationEnabled = enabled;
			return;
		}
		lock (nativeGate)
			nativePlayIntent = enabled;
		if (restartCompleted)
			QueueCommand (PlaybackCommand.Play, TimeSpan.Zero);
		else {
			QueueCommand (enabled ? PlaybackCommand.Play : PlaybackCommand.Pause, TimeSpan.Zero);
		}
	}

	private void SettingsChanged ()
	{
		if (viewDisposed)
			return;
		lock (nativeGate) {
			requestedSpeed = AnimationSpeed;
			requestedRepeats = RepeatCount;
			requestedRepeatMode = RepeatMode;
			requestedRange = PlaybackRange;
			settingsDirty = true;
			runRevision++;
			Reanchor ();
		}
		InvalidateDrawingSurface ();
		UpdateDriver ();
	}

	private void SetAspect (Aspect aspect)
	{
		lock (nativeGate)
			requestedAspect = aspect;
		InvalidateDrawingSurface ();
	}

	private void SetAlignment (Point alignment)
	{
		lock (nativeGate)
			requestedAlignment = alignment;
		InvalidateDrawingSurface ();
	}

	private void OnProgressChanged (TimeSpan position)
	{
		if (viewDisposed || (publishingProgress && position == publishedPosition))
			return;
		QueueCommand (PlaybackCommand.Seek, position);
	}

	private void PublishProgress (TimeSpan position)
	{
		if (Progress == position)
			return;
		publishingProgress = true;
		publishedPosition = position;
		try {
			SetValue (ProgressProperty, position);
		} finally {
			publishingProgress = false;
		}
	}

	private void QueueCommand (PlaybackCommand command, TimeSpan position)
	{
		if (viewDisposed)
			return;
		lock (nativeGate) {
			pendingCommands.Enqueue ((command, position));
			runRevision++;
			Reanchor ();
		}
		UpdateDriver ();
		InvalidateDrawingSurface ();
	}

	private void ApplySettings (AnimationPlayer current)
	{
		current.Speed = requestedSpeed;
		current.Repeat = requestedRepeats == -1
			? requestedRepeatMode == SKLottieRepeatMode.Reverse ? AnimationRepeat.PingPongForever : AnimationRepeat.Forever
			: requestedRepeatMode == SKLottieRepeatMode.Reverse
				? AnimationRepeat.PingPong (requestedRepeats) : AnimationRepeat.Restart (requestedRepeats);
		current.Range = requestedRange is { } range ? new AnimationRange (range.Start, range.End) : null;
		settingsDirty = false;
	}

	private void ApplyPending (AnimationPlayer current)
	{
		if (settingsDirty)
			ApplySettings (current);
		while (pendingCommands.TryDequeue (out var pending)) {
			switch (pending.Command) {
				case PlaybackCommand.Play:
					current.Play ();
					break;
				case PlaybackCommand.Pause:
					current.Pause ();
					break;
				case PlaybackCommand.Stop:
					current.Stop ();
					break;
				case PlaybackCommand.Seek:
					current.Seek (pending.Position);
					if (nativeCanAdvance && current.State != AnimationPlaybackState.Playing)
						current.Play ();
					break;
			}
		}
		if (nativeCanAdvance && nativePlayIntent && current.State == AnimationPlaybackState.Stopped)
			current.Play ();
	}

	private void Reanchor () => lastFrameStamp = 0;

	private void AdvanceFrame (AnimationPlayer current)
	{
		var now = Stopwatch.GetTimestamp ();
		if (nativeCanAdvance && current.State == AnimationPlaybackState.Playing && lastFrameStamp != 0) {
			var elapsed = Stopwatch.GetElapsedTime (lastFrameStamp, now);
			current.Advance (elapsed);
		}
		lastFrameStamp = now;
	}

	private void QueueSnapshot (FrameSnapshot snapshot)
	{
		bool dispatch;
		lock (nativeGate) {
			if (pendingSnapshot is { CompletedNaturally: true } previous &&
				previous.SourceGeneration == snapshot.SourceGeneration && previous.RunRevision == snapshot.RunRevision)
				snapshot = snapshot with { CompletedNaturally = true };
			pendingSnapshot = snapshot;
			dispatch = !snapshotDispatchQueued;
			snapshotDispatchQueued = true;
		}
		if (!dispatch)
			return;
		if (!Dispatcher.Dispatch (PublishFrameSnapshot)) {
			lock (nativeGate) {
				snapshotDispatchQueued = false;
				pendingSnapshot = null;
			}
			Trace.TraceError ("The MAUI dispatcher rejected a Lottie playback notification.");
		}
	}

	private void PublishFrameSnapshot ()
	{
		FrameSnapshot? snapshot;
		lock (nativeGate) {
			snapshot = pendingSnapshot;
			pendingSnapshot = null;
			snapshotDispatchQueued = false;
		}
		if (snapshot is not { } state || !IsCurrentSnapshot (state))
			return;
		var previouslyComplete = IsComplete;
		SetValue (IsCompletePropertyKey, state.Complete);
		if (!IsCurrentSnapshot (state))
			return;
		PublishProgress (state.Position);
		if (!IsCurrentSnapshot (state))
			return;
		UpdateDriver ();
		if (!IsCurrentSnapshot (state))
			return;
		if (state.CompletedNaturally && !previouslyComplete && state.Complete)
			AnimationCompleted?.Invoke (this, EventArgs.Empty);
	}

	private bool IsCurrentSnapshot (FrameSnapshot snapshot) =>
		!viewDisposed && snapshot.SourceGeneration == sourceGeneration && snapshot.RunRevision == runRevision;
}
