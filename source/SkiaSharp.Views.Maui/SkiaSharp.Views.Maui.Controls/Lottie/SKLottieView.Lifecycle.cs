#nullable enable

using System;
using System.Collections.Generic;
using System.ComponentModel;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using SkiaSharp.Skottie;

namespace SkiaSharp.Views.Maui.Controls;

public partial class SKLottieView
{
	private const string DrawingSurfacePart = "PART_DrawingSurface";

	private static readonly BindableProperty ObservedWindowProperty =
		BindableProperty.Create ("ObservedWindow", typeof (Window), typeof (SKLottieView), null,
			propertyChanged: (b, oldValue, newValue) => ((SKLottieView)b).ObserveWindow ((Window?)oldValue, (Window?)newValue));

	private readonly List<Element> observedAncestors = new ();
	private readonly ControlTemplate defaultTemplate;
	private SKCanvasView? defaultSurface;
	private SKCanvasView? softwareSurface;
	private SKGLView? gpuSurface;
	private Window? activeWindow;
	private IDispatcherTimer? frameTimer;
	private bool windowStopped;
	private bool viewDisposed;

	/// <inheritdoc />
	protected override void OnApplyTemplate ()
	{
		DetachDrawingSurface ();
		base.OnApplyTemplate ();
		var surface = GetTemplateChild (DrawingSurfacePart);
		if (surface == null && ReferenceEquals (ControlTemplate, defaultTemplate))
			surface = defaultSurface;
		if (surface is SKCanvasView software) {
			softwareSurface = software;
			software.PaintSurface += OnSoftwarePaint;
		} else if (surface is SKGLView gpu) {
			gpuSurface = gpu;
			gpu.PaintSurface += OnGpuPaint;
		}
		UpdateDriver ();
		InvalidateDrawingSurface ();
	}

	private void DetachDrawingSurface ()
	{
		lock (nativeGate)
			Reanchor ();
		if (softwareSurface != null) {
			softwareSurface.PaintSurface -= OnSoftwarePaint;
			softwareSurface = null;
		}
		if (gpuSurface != null) {
			gpuSurface.PaintSurface -= OnGpuPaint;
			gpuSurface.HasRenderLoop = false;
			gpuSurface = null;
		}
		frameTimer?.Stop ();
	}

	private void ObserveWindow (Window? oldWindow, Window? newWindow)
	{
		if (oldWindow != null) {
			oldWindow.Stopped -= OnWindowStopped;
			oldWindow.Resumed -= OnWindowResumed;
			oldWindow.Destroying -= OnWindowDestroying;
		}
		activeWindow = newWindow;
		windowStopped = false;
		if (newWindow != null && !viewDisposed && IsLoaded && Handler != null) {
			newWindow.Stopped += OnWindowStopped;
			newWindow.Resumed += OnWindowResumed;
			newWindow.Destroying += OnWindowDestroying;
		}
		UpdateDriver ();
		if (newWindow != null)
			RestartAfterAttach ();
		else
			ReleaseOnDetach ();
	}

	private void OnWindowStopped (object? sender, EventArgs e)
	{
		windowStopped = true;
		UpdateDriver ();
	}

	private void OnWindowResumed (object? sender, EventArgs e)
	{
		windowStopped = false;
		UpdateDriver ();
		InvalidateDrawingSurface ();
	}

	private void OnWindowDestroying (object? sender, EventArgs e)
	{
		windowStopped = true;
		ReleaseOnDetach ();
	}

	private void OnViewLoaded (object? sender, EventArgs e)
	{
		ObserveWindow (activeWindow, Window);
		ObserveAncestors ();
		RestartAfterAttach ();
		UpdateDriver ();
		InvalidateDrawingSurface ();
	}

	private void OnViewUnloaded (object? sender, EventArgs e)
	{
		ReleaseOnDetach ();
	}

	private void OnViewHandlerChanged (object? sender, EventArgs e)
	{
		if (Handler == null)
			ReleaseOnDetach ();
		else {
			if (IsLoaded)
				ObserveWindow (activeWindow, Window);
			RestartAfterAttach ();
		}
		UpdateDriver ();
	}

	private void OnViewParentChanged (object? sender, EventArgs e)
	{
		ObserveAncestors ();
		UpdateDriver ();
	}

	private void OnViewPropertyChanged (object? sender, PropertyChangedEventArgs e)
	{
		if (e.PropertyName == nameof (IsVisible) || e.PropertyName == nameof (Width) || e.PropertyName == nameof (Height)) {
			UpdateDriver ();
			if (e.PropertyName != nameof (IsVisible))
				InvalidateDrawingSurface ();
		}
	}

	private void ObserveAncestors ()
	{
		foreach (var ancestor in observedAncestors) {
			ancestor.PropertyChanged -= OnAncestorPropertyChanged;
			ancestor.ParentChanged -= OnAncestorParentChanged;
		}
		observedAncestors.Clear ();
		if (viewDisposed || !IsLoaded)
			return;
		for (var ancestor = Parent; ancestor != null; ancestor = ancestor.Parent) {
			observedAncestors.Add (ancestor);
			ancestor.PropertyChanged += OnAncestorPropertyChanged;
			ancestor.ParentChanged += OnAncestorParentChanged;
		}
	}

	private void OnAncestorPropertyChanged (object? sender, PropertyChangedEventArgs e)
	{
		if (e.PropertyName == nameof (IsVisible))
			UpdateDriver ();
	}

	private void OnAncestorParentChanged (object? sender, EventArgs e)
	{
		ObserveAncestors ();
		UpdateDriver ();
	}

	private bool CanAdvance ()
	{
		if (viewDisposed || !IsLoaded || Handler == null || activeWindow == null || windowStopped ||
			!IsVisible || Width <= 0 || Height <= 0 || !IsAnimationEnabled || AnimationSpeed == 0 ||
			!IsAnimationLoaded || (softwareSurface == null && gpuSurface == null))
			return false;
		lock (nativeGate) {
			if (player == null || player.State == AnimationPlaybackState.Completed)
				return false;
		}
		for (var i = 0; i < observedAncestors.Count; i++) {
			if (observedAncestors[i] is VisualElement visual && !visual.IsVisible)
				return false;
		}
		return (softwareSurface?.Handler != null || gpuSurface?.Handler != null);
	}

	private void UpdateDriver ()
	{
		var playing = CanAdvance ();
		FrameSnapshot? suspended = null;
		lock (nativeGate) {
			if (nativeCanAdvance != playing) {
				if (!playing && player != null) {
					suspended = new FrameSnapshot (sourceGeneration, runRevision, player.Position,
						player.State == AnimationPlaybackState.Completed, false);
					if (pendingSnapshot is { } pending && pending.SourceGeneration == sourceGeneration &&
						pending.RunRevision == runRevision)
						pendingSnapshot = pending with { Position = suspended.Value.Position };
				}
				if (playing && pendingCommands.Count == 0 && nativePlayIntent)
					pendingCommands.Enqueue ((PlaybackCommand.Play, TimeSpan.Zero));
				nativeCanAdvance = playing;
				Reanchor ();
			}
		}
		if (suspended is { } stopped) {
			if (!IsCurrentSnapshot (stopped))
				return;
			PublishProgress (stopped.Position);
			if (!IsCurrentSnapshot (stopped))
				return;
		}
		if (IsPlaying != playing)
			SetValue (IsPlayingPropertyKey, playing);
		if (viewDisposed || playing != CanAdvance ())
			return;
		if (gpuSurface != null)
			gpuSurface.HasRenderLoop = playing;
		if (softwareSurface != null && playing) {
			frameTimer ??= CreateFrameTimer ();
			if (!frameTimer.IsRunning)
				frameTimer.Start ();
		} else {
			frameTimer?.Stop ();
		}
	}

	private IDispatcherTimer CreateFrameTimer ()
	{
		var timer = Dispatcher.CreateTimer ();
		timer.Interval = TimeSpan.FromMilliseconds (16);
		timer.IsRepeating = true;
		timer.Tick += OnFrameTick;
		return timer;
	}

	private void OnFrameTick (object? sender, EventArgs e)
	{
		if (CanAdvance ())
			InvalidateDrawingSurface ();
		else
			UpdateDriver ();
	}

	private void InvalidateDrawingSurface ()
	{
		if (viewDisposed)
			return;
		softwareSurface?.InvalidateSurface ();
		gpuSurface?.InvalidateSurface ();
	}

	private void RestartAfterAttach ()
	{
		if (!viewDisposed && IsLoaded && Handler != null && activeWindow != null &&
			Source is { IsEmpty: false } && !IsLoading && !IsAnimationLoaded)
			StartAutomaticLoad ();
	}

	private void ReleaseOnDetach ()
	{
		if (viewDisposed)
			return;
		if (activeWindow != null) {
			activeWindow.Stopped -= OnWindowStopped;
			activeWindow.Resumed -= OnWindowResumed;
			activeWindow.Destroying -= OnWindowDestroying;
			activeWindow = null;
		}
		DetachAncestorObservers ();
		if (frameTimer != null) {
			frameTimer.Stop ();
			frameTimer.Tick -= OnFrameTick;
			frameTimer = null;
		}
		CancelLoad ();
		ReleaseAnimation ();
		ResetMetadata ();
		UpdateDriver ();
	}

	private void DisposeView ()
	{
		if (viewDisposed)
			return;
		viewDisposed = true;
		Loaded -= OnViewLoaded;
		Unloaded -= OnViewUnloaded;
		HandlerChanged -= OnViewHandlerChanged;
		PropertyChanged -= OnViewPropertyChanged;
		ParentChanged -= OnViewParentChanged;
		if (activeWindow != null) {
			activeWindow.Stopped -= OnWindowStopped;
			activeWindow.Resumed -= OnWindowResumed;
			activeWindow.Destroying -= OnWindowDestroying;
			activeWindow = null;
		}
		DetachAncestorObservers ();
		if (observedSource != null)
			observedSource.SourceChanged -= OnCurrentSourceChanged;
		observedSource = null;
		DetachDrawingSurface ();
		if (frameTimer != null) {
			frameTimer.Tick -= OnFrameTick;
			frameTimer = null;
		}
		CancelLoad ();
		ReleaseAnimation ();
		ResetMetadata ();
		SetValue (IsPlayingPropertyKey, false);
	}

	private void DetachAncestorObservers ()
	{
		foreach (var ancestor in observedAncestors) {
			ancestor.PropertyChanged -= OnAncestorPropertyChanged;
			ancestor.ParentChanged -= OnAncestorParentChanged;
		}
		observedAncestors.Clear ();
	}
}
