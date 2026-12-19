namespace SkiaSharp.Views.Maui.Controls;

/// <summary>Specifies how a Lottie animation repeats after its first traversal.</summary>
public enum SKLottieRepeatMode
{
	/// <summary>Return to the starting edge for each additional traversal.</summary>
	Restart = 0,

	/// <summary>Alternate outward and return traversals (ping-pong playback).</summary>
	Reverse = 1,
}
