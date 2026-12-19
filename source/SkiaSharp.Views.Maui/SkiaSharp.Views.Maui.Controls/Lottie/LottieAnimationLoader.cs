#nullable enable
using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using SkiaSharp.Resources;
using SkiaSharp.Skottie;

namespace SkiaSharp.Views.Maui.Controls;

internal static class LottieAnimationLoader
{
	internal const int MaximumSourceBytes = 32 * 1024 * 1024;
	private const long MaximumImagePixels = 16 * 1024 * 1024;

	internal static async Task<LottieAnimationLease> LoadAsync(SKLottieImageSource source, CancellationToken token)
	{
		var animationId = source.AnimationId;
		var openAsset = source.OpenAsset;
		using var stream = await source.OpenReadAsync(token).ConfigureAwait(false)
			?? throw new InvalidDataException("The Lottie source returned no stream.");
		var bytes = await ReadAsync(stream, MaximumSourceBytes, token).ConfigureAwait(false);
		return await Task.Run(async () =>
		{
			var archive = bytes.AsSpan().StartsWith("PK\x03\x04"u8) || bytes.AsSpan().StartsWith("PK\x05\x06"u8);
			using var package = archive ? new DotLottiePackage(bytes) : null;
			if (package != null)
			{
				using var entry = await package.OpenAnimationAsync(animationId, token).ConfigureAwait(false);
				bytes = await ReadAsync(entry, MaximumSourceBytes, token).ConfigureAwait(false);
			}
			else if (animationId != null)
			{
				throw new InvalidDataException("AnimationId is only supported for dotLottie packages.");
			}
			var json = ParseJson(bytes);
			var hasFontFiles = await EmbedAssetsAsync(json, package, openAsset, token).ConfigureAwait(false);
			return Build(json, hasFontFiles, token);
		}, token).ConfigureAwait(false);
	}

	internal static async Task<byte[]> ReadAsync(Stream stream, int maximumBytes, CancellationToken token)
	{
		token.ThrowIfCancellationRequested();
		if (!stream.CanRead)
			throw new InvalidDataException("The Lottie stream is not readable.");

		using var buffer = new MemoryStream();
		var chunk = new byte[81920];
		while (true)
		{
			var read = await stream.ReadAsync(chunk, 0, chunk.Length, token).ConfigureAwait(false);
			if (read == 0)
				break;
			if (buffer.Length + read > maximumBytes)
				throw new InvalidDataException("The Lottie input exceeds the allowed size.");
			buffer.Write(chunk, 0, read);
		}
		return buffer.ToArray();
	}

	private static LottieAnimationLease Build(JsonObject json, bool hasFontFiles, CancellationToken token)
	{
		token.ThrowIfCancellationRequested();
		var embeddedGlyphs = json["chars"] is JsonArray { Count: > 0 };
		using var buffer = new MemoryStream();
		using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { MaxDepth = 128 }))
			json.WriteTo(writer);
		using var data = SKData.CreateCopy(buffer.GetBuffer().AsSpan(0, (int)buffer.Length));
		var dataUri = hasFontFiles
			? new DataUriResourceProvider(null, SKFontManager.Default, preDecode: true)
			: new DataUriResourceProvider(preDecode: true);
		CachingResourceProvider? cache = null;
		SkiaSharp.Skottie.Animation? animation = null;
		var transferred = false;
		try
		{
			cache = new CachingResourceProvider(dataUri);
			using var builder = SkiaSharp.Skottie.Animation.CreateBuilder(
				embeddedGlyphs ? AnimationBuilderFlags.PreferEmbeddedFonts : AnimationBuilderFlags.None);
			builder.SetResourceProvider(cache).SetFontManager(SKFontManager.Default);
			token.ThrowIfCancellationRequested();
			animation = builder.Build(data) ?? throw new InvalidDataException("Unable to build the Lottie animation.");
			token.ThrowIfCancellationRequested();
			var lease = new LottieAnimationLease(animation, cache, dataUri);
			transferred = true;
			return lease;
		}
		finally
		{
			if (!transferred)
			{
				animation?.Dispose();
				cache?.Dispose();
				dataUri.Dispose();
			}
		}
	}

	internal static JsonObject ParseJson(ReadOnlySpan<byte> bytes)
	{
		try
		{
			if (bytes.StartsWith("\uFEFF"u8))
				bytes = bytes[3..];
			return JsonNode.Parse(bytes, documentOptions: new JsonDocumentOptions { MaxDepth = 128 }) as JsonObject
				?? throw new InvalidDataException("A Lottie JSON document must contain an object.");
		}
		catch (JsonException exception)
		{
			throw new InvalidDataException("The Lottie source is not valid UTF-8 JSON.", exception);
		}
	}

	private static async Task<bool> EmbedAssetsAsync(
		JsonObject root, DotLottiePackage? package, Func<string, CancellationToken, Task<Stream>>? openAsset,
		CancellationToken token)
	{
		if (root["segments"] is JsonArray { Count: > 0 })
			throw new NotSupportedException("Segmented JSON exports require an importer. Use a complete Lottie JSON animation.");

		var remaining = MaximumSourceBytes;
		long pixels = 0;
		if (root["assets"] is JsonArray assets)
		{
			foreach (var item in assets)
			{
				token.ThrowIfCancellationRequested();
				if (item is not JsonObject asset || !asset.ContainsKey("p"))
					continue;
				var path = GetString(asset["p"]);
				if (string.IsNullOrEmpty(path))
					throw new InvalidDataException("A Lottie image asset is missing its path.");
				var embedded = path.StartsWith("data:image/", StringComparison.Ordinal);
				var directory = GetString(asset["u"]);
				var location = string.IsNullOrEmpty(directory) || IsHttpUri(path)
					? path : directory.TrimEnd('/') + "/" + path;
				var bytes = embedded ? DecodeDataUri(path) :
					await ReadAssetAsync(location, font: false).ConfigureAwait(false);
				if (embedded)
					Charge(bytes.Length);
				using var imageData = SKData.CreateCopy(bytes);
				using var codec = SKCodec.Create(imageData) ??
					throw new InvalidDataException("A Lottie image asset has an unsupported or invalid format.");
				pixels += (long)codec.Info.Width * codec.Info.Height;
				if (codec.Info.Width <= 0 || codec.Info.Height <= 0 || pixels > MaximumImagePixels)
					throw new InvalidDataException("The combined Lottie image dimensions exceed the allowed pixel count.");
				using var decoded = new SKBitmap(new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
				if (codec.GetPixels(decoded.Info, decoded.GetPixels()) != SKCodecResult.Success)
					throw new InvalidDataException("A Lottie image asset could not be decoded completely.");
				if (!embedded)
					asset["p"] = "data:image/octet-stream;base64," + Convert.ToBase64String(bytes);
				asset["u"] = "";
				asset["e"] = 1;
			}
		}

		var hasFontFiles = false;
		if (root["fonts"] is JsonObject fonts && fonts["list"] is JsonArray list)
		{
			foreach (var item in list)
			{
				token.ThrowIfCancellationRequested();
				if (item is not JsonObject font || GetString(font["fPath"]) is not { Length: > 0 } path)
					continue;
				var embedded = path.StartsWith("data:font/", StringComparison.Ordinal);
				var bytes = embedded ? DecodeDataUri(path) : await ReadAssetAsync(path, font: true).ConfigureAwait(false);
				if (embedded)
					Charge(bytes.Length);
				using var fontData = SKData.CreateCopy(bytes);
				using var typeface = SKTypeface.FromData(fontData) ??
					throw new InvalidDataException("A Lottie font asset has an unsupported or invalid format.");
				if (!embedded)
					font["fPath"] = "data:font/octet-stream;base64," + Convert.ToBase64String(bytes);
				hasFontFiles = true;
			}
		}
		return hasFontFiles;

		async Task<byte[]> ReadAssetAsync(string path, bool font)
		{
			if (package != null || !IsHttpUri(path))
				DotLottiePackage.ValidatePath(path);
			using var stream = package != null ? package.OpenAsset(path, font) :
				openAsset != null ? await openAsset(path, token).ConfigureAwait(false) : null;
			if (stream == null)
				throw new InvalidDataException($"No stream was provided for Lottie asset '{path}'.");
			var bytes = await ReadAsync(stream, remaining, token).ConfigureAwait(false);
			Charge(bytes.Length);
			return bytes;
		}

		void Charge(int count)
		{
			if (count <= 0 || count > remaining)
				throw new InvalidDataException("A Lottie asset is empty or the combined asset size exceeds the allowed limit.");
			remaining -= count;
		}
	}

	private static byte[] DecodeDataUri(string text)
	{
		var comma = text.IndexOf(',');
		if (comma < 0 || !text.AsSpan(0, comma).EndsWith(";base64", StringComparison.OrdinalIgnoreCase))
			throw new InvalidDataException("Embedded Lottie assets must use base64 data URIs.");
		try
		{
			return Convert.FromBase64String(text[(comma + 1)..]);
		}
		catch (FormatException exception)
		{
			throw new InvalidDataException("An embedded Lottie asset has invalid base64 data.", exception);
		}
	}

	internal static string? GetString(JsonNode? node) =>
		node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

	private static bool IsHttpUri(string value) =>
		Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
		(uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);
}

internal sealed class LottieAnimationLease(
	SkiaSharp.Skottie.Animation animation,
	CachingResourceProvider cache,
	DataUriResourceProvider dataUri) : IDisposable
{
	private SkiaSharp.Skottie.Animation? animation = animation;

	internal SkiaSharp.Skottie.Animation Animation =>
		animation ?? throw new ObjectDisposedException(nameof(LottieAnimationLease));

	public void Dispose()
	{
		var owned = Interlocked.Exchange(ref animation, null);
		if (owned == null)
			return;
		owned.Dispose();
		cache.Dispose();
		dataUri.Dispose();
	}
}
