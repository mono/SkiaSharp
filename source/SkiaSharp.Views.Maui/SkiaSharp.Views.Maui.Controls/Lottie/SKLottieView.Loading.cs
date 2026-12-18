#nullable enable

using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using SkiaSharp.Skottie;

namespace SkiaSharp.Views.Maui.Controls;

public partial class SKLottieView
{
	private SKLottieImageSource? observedSource;
	private CancellationTokenSource? loadCancellation;
	private LottieAnimationLease? lease;
	private AnimationPlayer? player;
	private int sourceGeneration;
	private int runRevision;

	/// <inheritdoc />
	protected override void OnBindingContextChanged ()
	{
		base.OnBindingContextChanged ();
		if (Source != null)
			SetInheritedBindingContext (Source, BindingContext);
	}

	private void OnSourceChanged (SKLottieImageSource? previous, SKLottieImageSource? current)
	{
		if (previous != null)
			previous.SourceChanged -= OnCurrentSourceChanged;
		if (viewDisposed)
			return;
		observedSource = current;
		if (current != null) {
			SetInheritedBindingContext (current, BindingContext);
			current.SourceChanged += OnCurrentSourceChanged;
		}
		if (!viewDisposed)
			RefreshSource ();
	}

	private void OnCurrentSourceChanged (object? sender, EventArgs e)
	{
		if (viewDisposed)
			return;
		if (Dispatcher.IsDispatchRequired) {
			if (!Dispatcher.Dispatch (() => {
				if (!viewDisposed && ReferenceEquals (sender, Source))
					RefreshSource ();
			}))
				Trace.TraceError ("The MAUI dispatcher cannot process a changed Lottie source.");
		} else if (ReferenceEquals (sender, Source)) {
			RefreshSource ();
		}
	}

	private void RefreshSource ()
	{
		if (IsLoaded && Handler != null && activeWindow != null) {
			StartAutomaticLoad ();
			return;
		}
		var hadAnimation = player != null || IsLoading;
		CancelLoad ();
		ReleaseAnimation ();
		ResetMetadata (resetProgress: hadAnimation || Source is null || Source.IsEmpty);
		UpdateDriver ();
	}

	private void StartAutomaticLoad ()
	{
		if (!IsLoaded || Handler == null || activeWindow == null || viewDisposed)
			return;
		var task = StartLoad (CancellationToken.None, reportFailureToCaller: false);
		_ = task.ContinueWith (failed => Trace.TraceError ("Lottie load notification failed: {0}", failed.Exception),
			CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
	}

	private Task StartLoad (CancellationToken cancellationToken, bool reportFailureToCaller)
	{
		if (viewDisposed)
			throw new ObjectDisposedException (nameof (SKLottieView));
		cancellationToken.ThrowIfCancellationRequested ();
		var hadAnimation = player != null || IsLoading;
		var generation = CancelLoad ();
		if (sourceGeneration != generation || viewDisposed)
			return Task.FromCanceled (new CancellationToken (true));
		ReleaseAnimation ();
		ResetMetadata (resetProgress: hadAnimation || Source is null || Source.IsEmpty);
		if (sourceGeneration != generation || viewDisposed)
			return Task.FromCanceled (new CancellationToken (true));
		var source = Source;
		if (source == null || source.IsEmpty) {
			UpdateDriver ();
			InvalidateDrawingSurface ();
			return Task.CompletedTask;
		}
		var cts = CancellationTokenSource.CreateLinkedTokenSource (cancellationToken);
		loadCancellation = cts;
		SetValue (IsLoadingPropertyKey, true);
		if (sourceGeneration != generation || viewDisposed) {
			if (ReferenceEquals (loadCancellation, cts)) {
				loadCancellation = null;
				cts.Cancel ();
			}
			cts.Dispose ();
			return Task.FromCanceled (new CancellationToken (true));
		}
		UpdateDriver ();
		InvalidateDrawingSurface ();
		return LoadAsync (source, generation, cts, reportFailureToCaller);
	}

	private async Task LoadAsync (SKLottieImageSource source, int generation, CancellationTokenSource cts, bool reportFailureToCaller)
	{
		LottieAnimationLease? loaded = null;
		SKLottieAnimationLoadedEventArgs? loadedArgs = null;
		var acceptedRevision = 0;
		try {
			loaded = await LottieAnimationLoader.LoadAsync (source, cts.Token).ConfigureAwait (false);
			cts.Token.ThrowIfCancellationRequested ();
			await DispatchToUiAsync (() => {
				if (!IsCurrentLoad (source, generation, cts))
					return;
				AnimationPlayer? candidate = null;
				AnimationPlayer installedPlayer;
				TimeSpan duration;
				double fps;
				SKSize size;
				try {
					lock (nativeGate) {
						candidate = new AnimationPlayer (loaded.Animation);
						ApplySettings (candidate);
						if (Progress != TimeSpan.Zero)
							candidate.Seek (Progress);
						cts.Token.ThrowIfCancellationRequested ();
						duration = candidate.Duration;
						fps = candidate.Fps;
						size = candidate.Size;
						lease = loaded;
						player = candidate;
						installedPlayer = candidate;
						candidate = null;
						loaded = null;
						pendingCommands.Clear ();
						if (IsAnimationEnabled)
							pendingCommands.Enqueue ((PlaybackCommand.Play, TimeSpan.Zero));
						Reanchor ();
						runRevision++;
						acceptedRevision = runRevision;
					}
				} finally {
					candidate?.Dispose ();
				}
				loadCancellation = null;
				SetValue (IsLoadingPropertyKey, false);
				if (!IsCurrentAnimation (source, generation, installedPlayer))
					return;
				SetValue (DurationPropertyKey, duration);
				if (!IsCurrentAnimation (source, generation, installedPlayer))
					return;
				SetValue (FpsPropertyKey, fps);
				if (!IsCurrentAnimation (source, generation, installedPlayer))
					return;
				SetValue (IsAnimationLoadedPropertyKey, true);
				if (!IsCurrentAnimation (source, generation, installedPlayer))
					return;
				SetValue (LastErrorPropertyKey, null);
				if (!IsCurrentAnimation (source, generation, installedPlayer))
					return;
				acceptedRevision = runRevision;
				loadedArgs = new SKLottieAnimationLoadedEventArgs (
					new Microsoft.Maui.Graphics.Size (size.Width, size.Height), duration, fps);
				UpdateDriver ();
				InvalidateDrawingSurface ();
			}).ConfigureAwait (false);
			if (loadedArgs == null) {
				cts.Cancel ();
				cts.Token.ThrowIfCancellationRequested ();
			}
		} catch (OperationCanceledException) when (cts.IsCancellationRequested) {
			await DispatchToUiAsync (() => {
				if (!viewDisposed && sourceGeneration == generation &&
					ReferenceEquals (source, Source) && ReferenceEquals (loadCancellation, cts)) {
					loadCancellation = null;
					SetValue (IsLoadingPropertyKey, false);
					UpdateDriver ();
				}
			}).ConfigureAwait (false);
			if (reportFailureToCaller)
				throw;
		} catch (Exception exception) {
			await DispatchToUiAsync (() => {
				if (!IsCurrentLoad (source, generation, cts))
					return;
				loadCancellation = null;
				ReleaseAnimation ();
				SetValue (IsLoadingPropertyKey, false);
				if (viewDisposed || sourceGeneration != generation || !ReferenceEquals (source, Source))
					return;
				SetValue (LastErrorPropertyKey, exception);
				if (viewDisposed || sourceGeneration != generation || !ReferenceEquals (source, Source))
					return;
				UpdateDriver ();
				var revision = runRevision;
				if (IsCurrentRun (source, generation, revision))
					AnimationFailed?.Invoke (this, new SKLottieAnimationFailedEventArgs (exception));
			}).ConfigureAwait (false);
			if (reportFailureToCaller)
				throw;
		} finally {
			loaded?.Dispose ();
			cts.Dispose ();
		}
		if (loadedArgs != null)
			await DispatchToUiAsync (() => {
				if (IsCurrentRun (source, generation, acceptedRevision))
					AnimationLoaded?.Invoke (this, loadedArgs);
			}).ConfigureAwait (false);
	}

	private bool IsCurrentLoad (SKLottieImageSource source, int generation, CancellationTokenSource cts) =>
		!viewDisposed && sourceGeneration == generation && ReferenceEquals (source, Source) && ReferenceEquals (loadCancellation, cts) &&
		!cts.IsCancellationRequested;

	private bool IsCurrentRun (SKLottieImageSource source, int generation, int revision) =>
		!viewDisposed && sourceGeneration == generation && ReferenceEquals (source, Source) && runRevision == revision;

	private bool IsCurrentAnimation (SKLottieImageSource source, int generation, AnimationPlayer expected)
	{
		lock (nativeGate)
			return !viewDisposed && sourceGeneration == generation && ReferenceEquals (source, Source) &&
				ReferenceEquals (player, expected);
	}

	private Task DispatchToUiAsync (Action action)
	{
		if (!Dispatcher.IsDispatchRequired) {
			action ();
			return Task.CompletedTask;
		}
		var completion = new TaskCompletionSource<bool> (TaskCreationOptions.RunContinuationsAsynchronously);
		if (!Dispatcher.Dispatch (() => {
			try {
				action ();
				completion.TrySetResult (true);
			} catch (Exception error) {
				completion.TrySetException (error);
			}
		}))
			completion.TrySetException (new InvalidOperationException ("The MAUI dispatcher is unavailable."));
		return completion.Task;
	}

	private int CancelLoad ()
	{
		var generation = ++sourceGeneration;
		var previous = loadCancellation;
		loadCancellation = null;
		previous?.Cancel ();
		if (sourceGeneration == generation)
			SetValue (IsLoadingPropertyKey, false);
		return generation;
	}

	private void ReleaseAnimation ()
	{
		lock (nativeGate) {
			runRevision++;
			pendingSnapshot = null;
			pendingCommands.Clear ();
			player?.Dispose ();
			player = null;
			lease?.Dispose ();
			lease = null;
			Reanchor ();
		}
	}

	private void ResetMetadata (bool resetProgress = true)
	{
		var generation = sourceGeneration;
		var revision = runRevision;
		bool Current () => generation == sourceGeneration && revision == runRevision;
		SetValue (DurationPropertyKey, TimeSpan.Zero);
		if (!Current ())
			return;
		SetValue (FpsPropertyKey, 0d);
		if (!Current ())
			return;
		SetValue (IsCompletePropertyKey, false);
		if (!Current ())
			return;
		SetValue (IsAnimationLoadedPropertyKey, false);
		if (!Current ())
			return;
		SetValue (LastErrorPropertyKey, null);
		if (!Current ())
			return;
		if (resetProgress)
			PublishProgress (TimeSpan.Zero);
	}
}
