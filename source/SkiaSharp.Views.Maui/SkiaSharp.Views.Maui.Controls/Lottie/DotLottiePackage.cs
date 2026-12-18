#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace SkiaSharp.Views.Maui.Controls;

internal sealed class DotLottiePackage : IDisposable
{
	private const int MaximumEntries = 1024;
	private const long MaximumExpandedBytes = 64 * 1024 * 1024;
	private readonly ZipArchive archive;
	private readonly Dictionary<string, ZipArchiveEntry> entries = new(StringComparer.Ordinal);
	private bool version2;

	internal DotLottiePackage(byte[] bytes)
	{
		archive = new ZipArchive(new MemoryStream(bytes, writable: false), ZipArchiveMode.Read);
		try
		{
			if (archive.Entries.Count > MaximumEntries)
				throw new InvalidDataException("The dotLottie package has too many entries.");
			var remaining = MaximumExpandedBytes;
			foreach (var entry in archive.Entries)
			{
				var path = entry.FullName;
				var directory = path.EndsWith('/');
				ValidatePath(directory ? path[..^1] : path);
				if (entry.Length < 0 || entry.Length > remaining || (directory && entry.Length != 0))
					throw new InvalidDataException("The expanded dotLottie package exceeds the allowed size.");
				remaining -= entry.Length;
				if (!entries.TryAdd(path, entry))
					throw new InvalidDataException($"The dotLottie package contains duplicate entry '{path}'.");
			}
		}
		catch
		{
			archive.Dispose();
			throw;
		}
	}

	internal async Task<Stream> OpenAnimationAsync(string? requestedId, CancellationToken cancellationToken)
	{
		using var manifestStream = OpenEntry("manifest.json");
		var manifest = LottieAnimationLoader.ParseJson(await LottieAnimationLoader
			.ReadAsync(manifestStream, 1024 * 1024, cancellationToken).ConfigureAwait(false));
		version2 = LottieAnimationLoader.GetString(manifest["version"]) switch
		{
			"1" or "1.0" => false,
			"2" or "2.0" => true,
			_ => throw new NotSupportedException("The dotLottie manifest version is not supported."),
		};
		if (manifest["animations"] is not JsonArray { Count: > 0 } animations)
			throw new InvalidDataException("The dotLottie manifest declares no animations.");

		var ids = new HashSet<string>(StringComparer.Ordinal);
		string? first = null;
		foreach (var animation in animations)
		{
			if (animation is not JsonObject item ||
				LottieAnimationLoader.GetString(item["id"]) is not { Length: > 0 } id)
				throw new InvalidDataException("A dotLottie animation must have an ID.");
			ValidatePath(id);
			if (id.Contains('/') || !ids.Add(id))
				throw new InvalidDataException($"The dotLottie animation ID '{id}' is invalid or duplicated.");
			first ??= id;
		}

		var initial = version2 ? null : LottieAnimationLoader.GetString(manifest["activeAnimationId"]);
		if (version2 && manifest["initial"] is JsonObject startup)
		{
			initial = LottieAnimationLoader.GetString(startup["animation"]);
			if (requestedId == null && initial == null && startup["stateMachine"] != null)
				throw new NotSupportedException("Select an animation ID to play a package whose initial entry is a state machine.");
		}
		if (initial != null && !ids.Contains(initial))
			throw new InvalidDataException($"The initial dotLottie animation '{initial}' is not declared.");

		var selected = requestedId ?? initial ?? first!;
		if (!ids.Contains(selected))
			throw new InvalidDataException($"The dotLottie animation '{selected}' is not declared.");
		return OpenEntry((version2 ? "a/" : "animations/") + selected + ".json");
	}

	internal Stream OpenAsset(string path, bool font)
	{
		var directory = font ? (version2 ? "f/" : "fonts/") : (version2 ? "i/" : "images/");
		var conventionalDirectory = font ? "fonts/" : "images/";
		if (path.StartsWith(directory, StringComparison.Ordinal))
			return OpenEntry(path);
		if (path.StartsWith(conventionalDirectory, StringComparison.Ordinal))
			path = path[conventionalDirectory.Length..];
		return OpenEntry(directory + path);
	}

	internal static void ValidatePath(string path)
	{
		if (path.Length == 0 || path.IndexOfAny(['\\', ':', '\0', '?', '#', '%']) >= 0)
			throw new InvalidDataException($"'{path}' is not a valid relative Lottie path.");
		foreach (var component in path.Split('/'))
		{
			if (component.Length == 0 || component is "." or "..")
				throw new InvalidDataException($"'{path}' is not a valid relative Lottie path.");
		}
	}

	private Stream OpenEntry(string path) =>
		entries.TryGetValue(path, out var entry) ? entry.Open() :
			throw new InvalidDataException($"The dotLottie package is missing '{path}'.");

	public void Dispose() => archive.Dispose();
}
