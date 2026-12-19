#nullable enable

using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;
using SkiaSharp.Skottie;

namespace SkiaSharp.Views.Maui.Controls;

/// <summary>Displays a self-contained Lottie JSON animation on a MAUI Skia canvas.</summary>
/// <remarks>The default template uses <see cref="SKCanvasView"/>. A custom template can name an
/// <see cref="SKCanvasView"/> or <see cref="SKGLView"/> <c>PART_DrawingSurface</c>. Register the
/// standard SkiaSharp MAUI handlers with <c>UseSkiaSharp()</c>. Native animation state is private
/// to the view; source streams must be fresh on every open. Access control methods and bindable
/// properties on the MAUI dispatcher. Dispose the view when it will not be reused.</remarks>
public partial class SKLottieView : TemplatedView, IDisposable
{
	/// <summary>Identifies the <see cref="Source"/> property.</summary>
	public static readonly BindableProperty SourceProperty =
		BindableProperty.Create (nameof (Source), typeof (SKLottieImageSource), typeof (SKLottieView), null,
			propertyChanged: (b, oldValue, newValue) => ((SKLottieView)b).OnSourceChanged ((SKLottieImageSource?)oldValue, (SKLottieImageSource?)newValue));

	/// <summary>Identifies the <see cref="IsAnimationEnabled"/> property.</summary>
	public static readonly BindableProperty IsAnimationEnabledProperty =
		BindableProperty.Create (nameof (IsAnimationEnabled), typeof (bool), typeof (SKLottieView), true,
			propertyChanged: (b, _, value) => ((SKLottieView)b).SetPlayIntent ((bool)value));

	/// <summary>Identifies the <see cref="AnimationSpeed"/> property.</summary>
	public static readonly BindableProperty AnimationSpeedProperty =
		BindableProperty.Create (nameof (AnimationSpeed), typeof (double), typeof (SKLottieView), 1d,
			validateValue: (_, value) => double.IsFinite ((double)value),
			propertyChanged: (b, _, _) => ((SKLottieView)b).SettingsChanged ());

	/// <summary>Identifies the <see cref="RepeatCount"/> property.</summary>
	public static readonly BindableProperty RepeatCountProperty =
		BindableProperty.Create (nameof (RepeatCount), typeof (int), typeof (SKLottieView), 0,
			validateValue: (_, value) => (int)value >= -1,
			propertyChanged: (b, _, _) => ((SKLottieView)b).SettingsChanged ());

	/// <summary>Identifies the <see cref="RepeatMode"/> property.</summary>
	public static readonly BindableProperty RepeatModeProperty =
		BindableProperty.Create (nameof (RepeatMode), typeof (SKLottieRepeatMode), typeof (SKLottieView), SKLottieRepeatMode.Restart,
			validateValue: (_, value) => (SKLottieRepeatMode)value is SKLottieRepeatMode.Restart or SKLottieRepeatMode.Reverse,
			propertyChanged: (b, _, _) => ((SKLottieView)b).SettingsChanged ());

	/// <summary>Identifies the two-way <see cref="Progress"/> property.</summary>
	public static readonly BindableProperty ProgressProperty =
		BindableProperty.Create (nameof (Progress), typeof (TimeSpan), typeof (SKLottieView), TimeSpan.Zero,
			BindingMode.TwoWay, propertyChanged: (b, _, value) => ((SKLottieView)b).OnProgressChanged ((TimeSpan)value));

	/// <summary>Identifies the <see cref="PlaybackRange"/> property.</summary>
	public static readonly BindableProperty PlaybackRangeProperty =
		BindableProperty.Create (nameof (PlaybackRange), typeof (SKLottiePlaybackRange?), typeof (SKLottieView), null,
			validateValue: (bindable, value) => value is null || (value is SKLottiePlaybackRange range &&
				range.Start >= TimeSpan.Zero && range.End > range.Start &&
				(!((SKLottieView)bindable).IsAnimationLoaded || range.End <= ((SKLottieView)bindable).Duration)),
			propertyChanged: (b, _, _) => ((SKLottieView)b).SettingsChanged ());

	/// <summary>Identifies the <see cref="Aspect"/> property.</summary>
	public static readonly BindableProperty AspectProperty =
		BindableProperty.Create (nameof (Aspect), typeof (Aspect), typeof (SKLottieView), Aspect.AspectFit,
			validateValue: (_, value) => value is Aspect.AspectFit or Aspect.AspectFill or Aspect.Fill or Aspect.Center,
			propertyChanged: (b, _, value) => ((SKLottieView)b).SetAspect ((Aspect)value));

	/// <summary>Identifies the <see cref="ContentAlignment"/> property.</summary>
	public static readonly BindableProperty ContentAlignmentProperty =
		BindableProperty.Create (nameof (ContentAlignment), typeof (Point), typeof (SKLottieView), new Point (0.5, 0.5),
			validateValue: (_, value) => value is Point p && double.IsFinite (p.X) && double.IsFinite (p.Y) &&
				p.X >= 0 && p.X <= 1 && p.Y >= 0 && p.Y <= 1,
			propertyChanged: (b, _, value) => ((SKLottieView)b).SetAlignment ((Point)value));

	private static readonly BindablePropertyKey DurationPropertyKey =
		BindableProperty.CreateReadOnly (nameof (Duration), typeof (TimeSpan), typeof (SKLottieView), TimeSpan.Zero, BindingMode.OneWayToSource);
	/// <summary>Identifies the read-only <see cref="Duration"/> property.</summary>
	public static readonly BindableProperty DurationProperty = DurationPropertyKey.BindableProperty;

	private static readonly BindablePropertyKey FpsPropertyKey =
		BindableProperty.CreateReadOnly (nameof (Fps), typeof (double), typeof (SKLottieView), 0d, BindingMode.OneWayToSource);
	/// <summary>Identifies the read-only <see cref="Fps"/> property.</summary>
	public static readonly BindableProperty FpsProperty = FpsPropertyKey.BindableProperty;

	private static readonly BindablePropertyKey IsCompletePropertyKey =
		BindableProperty.CreateReadOnly (nameof (IsComplete), typeof (bool), typeof (SKLottieView), false, BindingMode.OneWayToSource);
	/// <summary>Identifies the read-only <see cref="IsComplete"/> property.</summary>
	public static readonly BindableProperty IsCompleteProperty = IsCompletePropertyKey.BindableProperty;

	private static readonly BindablePropertyKey IsPlayingPropertyKey =
		BindableProperty.CreateReadOnly (nameof (IsPlaying), typeof (bool), typeof (SKLottieView), false, BindingMode.OneWayToSource);
	/// <summary>Identifies the read-only <see cref="IsPlaying"/> property.</summary>
	public static readonly BindableProperty IsPlayingProperty = IsPlayingPropertyKey.BindableProperty;

	private static readonly BindablePropertyKey IsLoadingPropertyKey =
		BindableProperty.CreateReadOnly (nameof (IsLoading), typeof (bool), typeof (SKLottieView), false, BindingMode.OneWayToSource);
	/// <summary>Identifies the read-only <see cref="IsLoading"/> property.</summary>
	public static readonly BindableProperty IsLoadingProperty = IsLoadingPropertyKey.BindableProperty;

	private static readonly BindablePropertyKey IsAnimationLoadedPropertyKey =
		BindableProperty.CreateReadOnly (nameof (IsAnimationLoaded), typeof (bool), typeof (SKLottieView), false, BindingMode.OneWayToSource);
	/// <summary>Identifies the read-only <see cref="IsAnimationLoaded"/> property.</summary>
	public static readonly BindableProperty IsAnimationLoadedProperty = IsAnimationLoadedPropertyKey.BindableProperty;

	private static readonly BindablePropertyKey LastErrorPropertyKey =
		BindableProperty.CreateReadOnly (nameof (LastError), typeof (Exception), typeof (SKLottieView), null, BindingMode.OneWayToSource);
	/// <summary>Identifies the read-only <see cref="LastError"/> property.</summary>
	public static readonly BindableProperty LastErrorProperty = LastErrorPropertyKey.BindableProperty;

	/// <summary>Creates a software-rendered Lottie view.</summary>
	public SKLottieView ()
	{
		defaultTemplate = new ControlTemplate (() => {
			defaultSurface = new SKCanvasView ();
			var names = new NameScope ();
			((INameScope)names).RegisterName (DrawingSurfacePart, defaultSurface);
			NameScope.SetNameScope (defaultSurface, names);
			return defaultSurface;
		});
		ControlTemplate = defaultTemplate;
		Loaded += OnViewLoaded;
		Unloaded += OnViewUnloaded;
		HandlerChanged += OnViewHandlerChanged;
		PropertyChanged += OnViewPropertyChanged;
		ParentChanged += OnViewParentChanged;
		SetBinding (ObservedWindowProperty, Binding.Create (static (SKLottieView view) => view.Window, source: this));
	}

	/// <summary>Gets or sets the animation source; null or empty clears the animation.</summary>
	public SKLottieImageSource? Source { get => (SKLottieImageSource?)GetValue (SourceProperty); set => SetValue (SourceProperty, value); }

	/// <summary>Gets or sets the desired playback intent, including before the source is loaded. Defaults to true.</summary>
	public bool IsAnimationEnabled { get => (bool)GetValue (IsAnimationEnabledProperty); set => SetValue (IsAnimationEnabledProperty, value); }

	/// <summary>Gets or sets a finite signed playback multiplier. Zero holds the frame; the default is 1.</summary>
	public double AnimationSpeed {
		get => (double)GetValue (AnimationSpeedProperty);
		set {
			if (!double.IsFinite (value))
				throw new ArgumentOutOfRangeException (nameof (value), "Animation speed must be finite.");
			SetValue (AnimationSpeedProperty, value);
		}
	}

	/// <summary>Gets or sets additional traversals (or additional outward/return pairs in reverse mode).
	/// Zero plays once (one pair in reverse mode); -1 repeats indefinitely. Values below -1 are invalid.</summary>
	public int RepeatCount {
		get => (int)GetValue (RepeatCountProperty);
		set {
			if (value < -1)
				throw new ArgumentOutOfRangeException (nameof (value), "Repeat count must be -1 or nonnegative.");
			SetValue (RepeatCountProperty, value);
		}
	}

	/// <summary>Gets or sets restart or alternating reverse playback. The default is restart.</summary>
	public SKLottieRepeatMode RepeatMode {
		get => (SKLottieRepeatMode)GetValue (RepeatModeProperty);
		set {
			if (value is not (SKLottieRepeatMode.Restart or SKLottieRepeatMode.Reverse))
				throw new ArgumentOutOfRangeException (nameof (value));
			SetValue (RepeatModeProperty, value);
		}
	}

	/// <summary>Gets or sets the position relative to the start of the full composition, independently of the range.</summary>
	/// <remarks>Seeking clamps to the loaded range. A binding may set this before loading to choose the initial frame.</remarks>
	public TimeSpan Progress { get => (TimeSpan)GetValue (ProgressProperty); set => SetValue (ProgressProperty, value); }

	/// <summary>Gets or sets an optional nonempty interval in composition time with an exclusive end.</summary>
	/// <remarks>When loaded, the end must not exceed <see cref="Duration"/>.</remarks>
	public SKLottiePlaybackRange? PlaybackRange {
		get => (SKLottiePlaybackRange?)GetValue (PlaybackRangeProperty);
		set {
			if (value is { } range && (range.Start < TimeSpan.Zero || range.End <= range.Start ||
				(IsAnimationLoaded && range.End > Duration)))
				throw new ArgumentOutOfRangeException (nameof (value), "Playback range must be nonempty and within the composition.");
			SetValue (PlaybackRangeProperty, value);
		}
	}

	/// <summary>Gets or sets the scaling policy. Defaults to <see cref="Microsoft.Maui.Aspect.AspectFit"/>.</summary>
	public Aspect Aspect {
		get => (Aspect)GetValue (AspectProperty);
		set {
			if (value is not (Aspect.AspectFit or Aspect.AspectFill or Aspect.Fill or Aspect.Center))
				throw new ArgumentOutOfRangeException (nameof (value));
			SetValue (AspectProperty, value);
		}
	}

	/// <summary>Gets or sets normalized horizontal and vertical alignment, each between zero and one. Defaults to center.</summary>
	public Point ContentAlignment {
		get => (Point)GetValue (ContentAlignmentProperty);
		set {
			if (!double.IsFinite (value.X) || !double.IsFinite (value.Y) ||
				value.X < 0 || value.X > 1 || value.Y < 0 || value.Y > 1)
				throw new ArgumentOutOfRangeException (nameof (value));
			SetValue (ContentAlignmentProperty, value);
		}
	}

	/// <summary>Gets the duration of the loaded full composition, or zero when no animation is loaded.</summary>
	public TimeSpan Duration => (TimeSpan)GetValue (DurationProperty);

	/// <summary>Gets the frame rate of the loaded animation, or zero when none is loaded.</summary>
	public double Fps => (double)GetValue (FpsProperty);

	/// <summary>Gets whether a finite run naturally reached its terminal position.</summary>
	public bool IsComplete => (bool)GetValue (IsCompleteProperty);

	/// <summary>Gets whether frames are currently advancing; false when suspended, detached, completed, or speed-zero.</summary>
	public bool IsPlaying => (bool)GetValue (IsPlayingProperty);

	/// <summary>Gets whether the current source is being loaded.</summary>
	public bool IsLoading => (bool)GetValue (IsLoadingProperty);

	/// <summary>Gets whether a ready native animation belongs to the current source.</summary>
	public bool IsAnimationLoaded => (bool)GetValue (IsAnimationLoadedProperty);

	/// <summary>Gets the last loading or rendering failure, or null after a successful load or source replacement.</summary>
	public Exception? LastError => (Exception?)GetValue (LastErrorProperty);

	/// <summary>Occurs when the current source's native animation is ready.</summary>
	public event EventHandler<SKLottieAnimationLoadedEventArgs>? AnimationLoaded;

	/// <summary>Occurs when the current source fails to load or render; replacement cancellation is not a failure.</summary>
	public event EventHandler<SKLottieAnimationFailedEventArgs>? AnimationFailed;

	/// <summary>Occurs once after a finite run completes naturally, after its final state is published.</summary>
	public event EventHandler? AnimationCompleted;

	/// <summary>Starts or resumes playback. A completed animation restarts from its configured edge.</summary>
	public void Play () => SetPlayIntent (true, restartCompleted: true);

	/// <summary>Suspends playback without rewinding.</summary>
	public void Pause () => IsAnimationEnabled = false;

	/// <summary>Stops playback and rewinds to the range's starting edge.</summary>
	public void Stop ()
	{
		IsAnimationEnabled = false;
		QueueCommand (PlaybackCommand.Stop, TimeSpan.Zero);
	}

	/// <summary>Seeks to composition-relative time, clamped to the current playback range.</summary>
	/// <param name="position">The requested time relative to the beginning of the composition.</param>
	public void Seek (TimeSpan position)
	{
		if (Progress == position)
			QueueCommand (PlaybackCommand.Seek, position);
		else
			Progress = position;
	}

	/// <summary>Reopens the current source and replaces its native animation.</summary>
	/// <returns>A task that completes after installation, or faults on a load error.</returns>
	public Task ReloadAsync () => ReloadAsync (CancellationToken.None);

	/// <summary>Reopens the current source and replaces its native animation.</summary>
	/// <param name="cancellationToken">Cancels this load, without raising a failure event.</param>
	/// <returns>A task that completes after installation, faults on failure, or cancels when replaced.</returns>
	public async Task ReloadAsync (CancellationToken cancellationToken) =>
		await StartLoad (cancellationToken, reportFailureToCaller: true);

	/// <summary>Stops frame production and releases the player, native animation, and subscriptions.</summary>
	public void Dispose () => DisposeView ();
}
