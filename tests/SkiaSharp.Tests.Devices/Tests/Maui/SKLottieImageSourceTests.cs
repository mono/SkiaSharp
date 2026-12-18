#nullable enable
using System;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace SkiaSharp.Views.Maui.Controls.Tests;

[Trait("Category", "Lottie")]
public class SKLottieImageSourceTests
{
	[Fact]
	public void SourceConversionDistinguishesFilesUrisAndUnsupportedSchemes()
	{
		var converter = new SKLottieImageSourceConverter();
		var file = Assert.IsType<SKFileLottieImageSource>(converter.ConvertFromInvariantString("Animations/spinner.json"));
		Assert.Equal("Animations/spinner.json", file.File);
		var uri = Assert.IsType<SKUriLottieImageSource>(converter.ConvertFromInvariantString("https://example.invalid/animation.json"));
		Assert.Equal("https://example.invalid/animation.json", converter.ConvertTo(null, CultureInfo.InvariantCulture, uri, typeof(string)));
		Assert.Throws<ArgumentException>(() => converter.ConvertFromInvariantString("ftp://example.invalid/animation.json"));
		Assert.Throws<ArgumentException>(() => converter.ConvertFromInvariantString(" "));
	}

	[Fact]
	public async Task StreamFactoryProducesIndependentReadableStreams()
	{
		var count = 0;
		var source = SKLottieImageSource.FromStream(() =>
		{
			count++;
			return new MemoryStream(new byte[] { 1, 2, 3 });
		});
		using var first = await source.OpenReadAsync(CancellationToken.None);
		using var second = await source.OpenReadAsync(CancellationToken.None);
		Assert.NotSame(first, second);
		Assert.Equal(2, count);
		Assert.Equal(1, first.ReadByte());
		Assert.Equal(1, second.ReadByte());
	}

	[Fact]
	public async Task CancelledFactoryDisposesItsLateStream()
	{
		var completion = new TaskCompletionSource<Stream>(TaskCreationOptions.RunContinuationsAsynchronously);
		var source = SKLottieImageSource.FromStream(_ => completion.Task);
		using var cancellation = new CancellationTokenSource();
		var request = source.OpenReadAsync(cancellation.Token);
		cancellation.Cancel();
		var stream = new MemoryStream(new byte[] { 1 });
		completion.SetResult(stream);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request);
		Assert.False(stream.CanRead);
	}

	[Fact]
	public void MutableSourcesNotifyAndFactoriesValidate()
	{
		var source = new SKFileLottieImageSource();
		var count = 0;
		source.SourceChanged += (_, _) => count++;
		Assert.True(source.IsEmpty);
		source.File = "first.json";
		source.File = "second.json";
		Assert.Equal(2, count);
		Assert.False(source.IsEmpty);
		Assert.Throws<ArgumentNullException>(() => SKLottieImageSource.FromStream((Func<Stream>)null!));
		Assert.Throws<ArgumentNullException>(() => SKLottieImageSource.FromUri(null!));
	}
}
