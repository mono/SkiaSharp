namespace SkiaSharp.Skottie;

/// <summary>Describes the playback state of an animation player.</summary>
internal enum AnimationPlaybackState
{
	/// <summary>Playback has not started or has been stopped.</summary>
	Stopped,
	/// <summary>Playback is advancing when the host supplies elapsed time.</summary>
	Playing,
	/// <summary>Playback is suspended at its current position.</summary>
	Paused,
	/// <summary>The finite playback run has reached its terminal boundary.</summary>
	Completed,
	/// <summary>The player has been disposed.</summary>
	Disposed,
}
