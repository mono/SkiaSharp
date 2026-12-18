#nullable enable
using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;

namespace SkiaSharp.Views.Maui.Controls;

/// <summary>Loads self-contained Lottie JSON from an absolute HTTP or HTTPS URI.</summary>
/// <remarks>This MAUI convenience source uses a shared client without cookies.
/// For application-specific headers, credentials or caching, use a stream factory or custom source instead.</remarks>
public sealed class SKUriLottieImageSource : SKLottieImageSource
{
	private static readonly HttpClient Client = new(new HttpClientHandler { UseCookies = false });

	/// <summary>Identifies the <see cref="Uri"/> bindable property.</summary>
	public static readonly BindableProperty UriProperty = BindableProperty.Create(
		nameof(Uri), typeof(Uri), typeof(SKUriLottieImageSource), null,
		validateValue: (_, value) => value == null || value is Uri uri && IsSupported(uri),
		propertyChanged: (source, _, _) => ((SKUriLottieImageSource)source).OnSourceChanged());

	/// <summary>Gets or sets the absolute HTTP or HTTPS URI.</summary>
	public Uri? Uri
	{
		get => (Uri?)GetValue(UriProperty);
		set
		{
			if (value != null && !IsSupported(value))
				throw new ArgumentException("A Lottie URI must be absolute HTTP or HTTPS.", nameof(value));
			SetValue(UriProperty, value);
		}
	}

	/// <inheritdoc/>
	public override bool IsEmpty => Uri == null;

	/// <inheritdoc/>
	public override async Task<Stream> OpenReadAsync(CancellationToken cancellationToken)
	{
		var uri = Uri ?? throw new InvalidDataException("The Lottie URI source is empty.");
		var response = await Client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
		var transferred = false;
		try
		{
			response.EnsureSuccessStatusCode();
			if (response.Content.Headers.ContentLength > LottieAnimationLoader.MaximumSourceBytes)
				throw new InvalidDataException("The Lottie source exceeds the 32 MiB limit.");
			var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
			cancellationToken.ThrowIfCancellationRequested();
			var result = new ResponseStream(stream, response);
			transferred = true;
			return result;
		}
		finally
		{
			if (!transferred)
				response.Dispose();
		}
	}

	private static bool IsSupported(Uri uri) =>
		uri.IsAbsoluteUri && (uri.Scheme == System.Uri.UriSchemeHttp || uri.Scheme == System.Uri.UriSchemeHttps);

	private sealed class ResponseStream(Stream stream, HttpResponseMessage response) : Stream
	{
		public override bool CanRead => stream.CanRead;
		public override bool CanSeek => false;
		public override bool CanWrite => false;
		public override long Length => throw new NotSupportedException();
		public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
		public override int Read(byte[] buffer, int offset, int count) => stream.Read(buffer, offset, count);
		public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
			stream.ReadAsync(buffer, offset, count, cancellationToken);
		public override void Flush() => throw new NotSupportedException();
		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
		public override void SetLength(long value) => throw new NotSupportedException();
		public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
		protected override void Dispose(bool disposing)
		{
			if (disposing)
				response.Dispose();
			base.Dispose(disposing);
		}
	}
}
