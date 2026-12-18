#nullable enable
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;

namespace SkiaSharp.Views.Maui.Controls;

/// <summary>Loads Lottie JSON using an application-supplied factory that returns a fresh stream for each request.</summary>
public sealed class SKStreamLottieImageSource : SKLottieImageSource
{
	/// <summary>Identifies the <see cref="Stream"/> bindable property.</summary>
	public static readonly BindableProperty StreamProperty = BindableProperty.Create(
		nameof(Stream), typeof(Func<CancellationToken, Task<Stream>>), typeof(SKStreamLottieImageSource), null,
		propertyChanged: (source, _, _) => ((SKStreamLottieImageSource)source).OnSourceChanged());

	/// <summary>Gets or sets the factory that transfers a new readable stream to the loader on each request.</summary>
	public Func<CancellationToken, Task<Stream>>? Stream
	{
		get => (Func<CancellationToken, Task<Stream>>?)GetValue(StreamProperty);
		set => SetValue(StreamProperty, value);
	}

	/// <inheritdoc/>
	public override bool IsEmpty => Stream == null;

	/// <inheritdoc/>
	public override async Task<Stream> OpenReadAsync(CancellationToken cancellationToken)
	{
		var factory = Stream ?? throw new InvalidDataException("The Lottie stream source is empty.");
		cancellationToken.ThrowIfCancellationRequested();
		var stream = await factory(cancellationToken).ConfigureAwait(false)
			?? throw new InvalidDataException("The Lottie stream factory returned null.");
		if (cancellationToken.IsCancellationRequested)
		{
			stream.Dispose();
			cancellationToken.ThrowIfCancellationRequested();
		}
		return stream;
	}
}
