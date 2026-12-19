using System;
using Microsoft.Maui.Controls;
using SkiaSharp.Views.Maui.Controls;

namespace SkiaSharpSample;

public partial class LottiePage : ContentPage
{
	public LottiePage()
	{
		InitializeComponent();
	}

	private void OnPlay(object? sender, EventArgs e) => animation.Play();

	private void OnPause(object? sender, EventArgs e) => animation.Pause();

	private void OnStop(object? sender, EventArgs e) => animation.Stop();

	private void OnRestart(object? sender, EventArgs e)
	{
		animation.Stop();
		animation.Play();
	}

	private void OnSpeedChanged(object? sender, ValueChangedEventArgs e) =>
		animation.AnimationSpeed = e.NewValue;

	private void OnLoopChanged(object? sender, ToggledEventArgs e) =>
		animation.RepeatCount = e.Value ? -1 : 0;

	private void OnAnimationLoaded(object? sender, SKLottieAnimationLoadedEventArgs e) =>
		status.Text = $"{e.Size.Width:0} x {e.Size.Height:0}, {e.Duration.TotalSeconds:0.##} seconds, {e.Fps:0.##} FPS";

	private void OnAnimationFailed(object? sender, SKLottieAnimationFailedEventArgs e) =>
		status.Text = $"Unable to load animation: {e.Exception.Message}";

	private void OnAnimationCompleted(object? sender, EventArgs e) =>
		status.Text = "Animation completed.";
}
