#nullable enable
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Storage;

namespace SkiaSharp.Views.Maui.Controls;

/// <summary>Loads Lottie JSON from an app-package asset or an absolute filesystem path.</summary>
public sealed class SKFileLottieImageSource : SKLottieImageSource
{
	/// <summary>Identifies the <see cref="File"/> bindable property.</summary>
	public static readonly BindableProperty FileProperty = BindableProperty.Create(
		nameof(File), typeof(string), typeof(SKFileLottieImageSource), null,
		propertyChanged: (source, _, _) => ((SKFileLottieImageSource)source).OnSourceChanged());

	/// <summary>Gets or sets the package-relative filename or absolute filesystem path.</summary>
	public string? File
	{
		get => (string?)GetValue(FileProperty);
		set => SetValue(FileProperty, value);
	}

	/// <inheritdoc/>
	public override bool IsEmpty => string.IsNullOrWhiteSpace(File);

	/// <inheritdoc/>
	public override async Task<Stream> OpenReadAsync(CancellationToken cancellationToken)
	{
		var file = File;
		if (string.IsNullOrWhiteSpace(file))
			throw new InvalidDataException("The Lottie file source is empty.");
		cancellationToken.ThrowIfCancellationRequested();

		Stream stream = Path.IsPathRooted(file)
			? System.IO.File.OpenRead(file)
			: await FileSystem.Current.OpenAppPackageFileAsync(file).ConfigureAwait(false);
		if (cancellationToken.IsCancellationRequested)
		{
			stream.Dispose();
			cancellationToken.ThrowIfCancellationRequested();
		}
		return stream;
	}
}
