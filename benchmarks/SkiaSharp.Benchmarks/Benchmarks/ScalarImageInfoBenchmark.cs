using System;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;

namespace SkiaSharp.Benchmarks;

[MemoryDiagnoser]
[GroupBenchmarksBy (BenchmarkLogicalGroupRule.ByCategory)]
[CategoriesColumn]
public unsafe class ScalarImageInfoBenchmark
{
	private SKColorSpace colorSpace;
	private SKBitmap bitmap;
	private SKPixmap pixmap;

	[Params (false, true)]
	public bool IsPixmap { get; set; }

	[Params (false, true)]
	public bool HasColorSpace { get; set; }

	[GlobalSetup]
	public void Setup ()
	{
		if (HasColorSpace)
			colorSpace = SKColorSpace.CreateRgb (SKColorSpaceTransferFn.Srgb, SKColorSpaceXyz.AdobeRgb);
		var info = new SKImageInfo (640, 480, SKColorType.Rgba8888, SKAlphaType.Premul, colorSpace);
		bitmap = new SKBitmap (info);
		pixmap = bitmap.PeekPixels ();

		if (FullInfoWidth () != ScalarWidth () || FullInfoMetadata () != ScalarMetadata ())
			throw new InvalidOperationException ("The full and scalar image-info paths disagree.");
	}

	[GlobalCleanup]
	public void Cleanup ()
	{
		pixmap.Dispose ();
		bitmap.Dispose ();
		colorSpace?.Dispose ();
	}

	[Benchmark (Baseline = true)]
	[BenchmarkCategory ("Width")]
	public int FullInfoWidth () => IsPixmap ? GetPixmapInfo ().Width : GetBitmapInfo ().Width;

	[Benchmark]
	[BenchmarkCategory ("Width")]
	public int ScalarWidth () => IsPixmap ? pixmap.Width : bitmap.Width;

	[Benchmark (Baseline = true)]
	[BenchmarkCategory ("Metadata")]
	public int FullInfoMetadata () => IsPixmap
		? GetPixmapInfo ().Width + GetPixmapInfo ().Height + (int)GetPixmapInfo ().ColorType + (int)GetPixmapInfo ().AlphaType
		: GetBitmapInfo ().Width + GetBitmapInfo ().Height + (int)GetBitmapInfo ().ColorType + (int)GetBitmapInfo ().AlphaType;

	[Benchmark]
	[BenchmarkCategory ("Metadata")]
	public int ScalarMetadata () => IsPixmap
		? pixmap.Width + pixmap.Height + (int)pixmap.ColorType + (int)pixmap.AlphaType
		: bitmap.Width + bitmap.Height + (int)bitmap.ColorType + (int)bitmap.AlphaType;

	private SKImageInfo GetBitmapInfo ()
	{
		SKImageInfoNative info;
		SkiaApi.sk_bitmap_get_info (bitmap.Handle, &info);
		GC.KeepAlive (bitmap);
		return ReleaseColorSpace (ref info);
	}

	private SKImageInfo GetPixmapInfo ()
	{
		SKImageInfoNative info;
		SkiaApi.sk_pixmap_get_info (pixmap.Handle, &info);
		GC.KeepAlive (pixmap);
		return ReleaseColorSpace (ref info);
	}

	// Match the previous scalar getters, which obtained and immediately released a native reference.
	private static SKImageInfo ReleaseColorSpace (ref SKImageInfoNative info)
	{
		if (info.colorspace != IntPtr.Zero) {
			SkiaApi.sk_colorspace_unref (info.colorspace);
			info.colorspace = IntPtr.Zero;
		}
		return SKImageInfoNative.ToManagedWithoutColorSpace (ref info);
	}
}
