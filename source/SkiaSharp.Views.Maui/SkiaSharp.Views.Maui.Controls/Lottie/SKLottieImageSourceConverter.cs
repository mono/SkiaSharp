#nullable enable
using System;
using System.ComponentModel;
using System.Globalization;
using System.IO;

namespace SkiaSharp.Views.Maui.Controls;

/// <summary>Converts a filename or HTTP/HTTPS URI string to a Lottie source.</summary>
public sealed class SKLottieImageSourceConverter : TypeConverter
{
	/// <inheritdoc/>
	public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType) =>
		sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);

	/// <inheritdoc/>
	public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType) =>
		destinationType == typeof(string) || base.CanConvertTo(context, destinationType);

	/// <inheritdoc/>
	public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
	{
		if (value is not string text)
			return base.ConvertFrom(context, culture, value);
		if (string.IsNullOrWhiteSpace(text))
			throw new ArgumentException("A Lottie filename or URI is required.", nameof(value));
		if (Path.IsPathRooted(text))
			return SKLottieImageSource.FromFile(text);
		if (Uri.TryCreate(text, UriKind.Absolute, out var uri))
			return uri.IsFile ? SKLottieImageSource.FromFile(uri.LocalPath) : SKLottieImageSource.FromUri(uri);
		return SKLottieImageSource.FromFile(text);
	}

	/// <inheritdoc/>
	public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
	{
		if (destinationType == typeof(string))
		{
			if (value is SKFileLottieImageSource file)
				return file.File;
			if (value is SKUriLottieImageSource uri)
				return uri.Uri?.ToString();
		}
		return base.ConvertTo(context, culture, value, destinationType);
	}
}
