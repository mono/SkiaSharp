#nullable enable
using System;
using System.ComponentModel;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui;
using Microsoft.Maui.Controls;

namespace SkiaSharp.Views.Maui.Controls;

/// <summary>Describes a repeatably readable source of Lottie JSON or a dotLottie package for <see cref="SKLottieView"/>.</summary>
/// <remarks>
/// Each load obtains a fresh readable stream, whose ownership transfers to the loader.
/// A dotLottie package supplies its own assets. Standalone JSON can acquire external assets through
/// <see cref="OpenAsset"/>; the loader never follows asset URLs on its own.
/// </remarks>
[TypeConverter(typeof(SKLottieImageSourceConverter))]
public abstract class SKLottieImageSource : Element
{
	/// <summary>Identifies the bindable <see cref="AnimationId"/> property.</summary>
	public static readonly BindableProperty AnimationIdProperty = BindableProperty.Create(
		nameof(AnimationId), typeof(string), typeof(SKLottieImageSource), null,
		propertyChanged: static (source, _, _) => ((SKLottieImageSource)source).OnSourceChanged());

	/// <summary>Identifies the bindable <see cref="OpenAsset"/> property.</summary>
	public static readonly BindableProperty OpenAssetProperty = BindableProperty.Create(
		nameof(OpenAsset), typeof(Func<string, CancellationToken, Task<Stream>>), typeof(SKLottieImageSource), null,
		propertyChanged: static (source, _, _) => ((SKLottieImageSource)source).OnSourceChanged());

	private readonly WeakEventManager events = new();

	/// <summary>Gets or sets the animation to select from a dotLottie package.</summary>
	/// <remarks>When unset, the loader uses the package's initial animation or its first declared animation.</remarks>
	public string? AnimationId
	{
		get => (string?)GetValue(AnimationIdProperty);
		set => SetValue(AnimationIdProperty, value);
	}

	/// <summary>Gets or sets the factory for referenced resources in standalone Lottie JSON.</summary>
	/// <remarks>The factory receives a relative path or absolute HTTP(S) URL and transfers ownership of a fresh readable
	/// stream to the loader. It may run off the UI thread and must enforce the application's own file or network access policy.</remarks>
	public Func<string, CancellationToken, Task<Stream>>? OpenAsset
	{
		get => (Func<string, CancellationToken, Task<Stream>>?)GetValue(OpenAssetProperty);
		set => SetValue(OpenAssetProperty, value);
	}

	/// <summary>Gets whether this source currently has no content to load.</summary>
	public virtual bool IsEmpty => false;

	/// <summary>Occurs when the source content or its acquisition settings change.</summary>
	public event EventHandler SourceChanged
	{
		add => events.AddEventHandler(value);
		remove => events.RemoveEventHandler(value);
	}

	/// <summary>Opens a new readable stream and transfers its ownership to the loader.</summary>
	/// <param name="cancellationToken">Cancellation for acquiring the source.</param>
	/// <returns>A fresh stream that the loader disposes after reading, including on failure or cancellation.</returns>
	public abstract Task<Stream> OpenReadAsync(CancellationToken cancellationToken);

	/// <summary>Creates a source for an app-package asset or an absolute filesystem path.</summary>
	/// <param name="file">The package-relative filename or absolute filesystem path.</param>
	/// <returns>A new file source.</returns>
	public static SKLottieImageSource FromFile(string file)
	{
		if (string.IsNullOrWhiteSpace(file))
			throw new ArgumentException("A Lottie filename is required.", nameof(file));
		return new SKFileLottieImageSource { File = file };
	}

	/// <summary>Creates a source for an absolute HTTP or HTTPS URI.</summary>
	/// <param name="uri">The URI containing the Lottie JSON or dotLottie package.</param>
	/// <returns>A new URI source.</returns>
	/// <remarks>For custom headers, authentication or caching, use a stream factory with an application-owned HTTP client.</remarks>
	public static SKLottieImageSource FromUri(Uri uri)
	{
		if (uri == null)
			throw new ArgumentNullException(nameof(uri));
		return new SKUriLottieImageSource { Uri = uri };
	}

	/// <summary>Creates a source that acquires a fresh stream for each load.</summary>
	/// <param name="openStream">The stream factory. Each returned stream is disposed by the loader.</param>
	/// <returns>A new stream source.</returns>
	public static SKLottieImageSource FromStream(Func<Stream> openStream)
	{
		if (openStream == null)
			throw new ArgumentNullException(nameof(openStream));
		return FromStream(token =>
		{
			token.ThrowIfCancellationRequested();
			return Task.FromResult(openStream());
		});
	}

	/// <summary>Creates a source that asynchronously acquires a fresh stream for each load.</summary>
	/// <param name="openStream">The cancellable factory. Each returned stream is disposed by the loader.</param>
	/// <returns>A new stream source.</returns>
	public static SKLottieImageSource FromStream(Func<CancellationToken, Task<Stream>> openStream) =>
		new SKStreamLottieImageSource { Stream = openStream ?? throw new ArgumentNullException(nameof(openStream)) };

	/// <summary>Notifies consumers that the source must be reloaded.</summary>
	protected void OnSourceChanged() =>
		events.HandleEvent(this, EventArgs.Empty, nameof(SourceChanged));
}
