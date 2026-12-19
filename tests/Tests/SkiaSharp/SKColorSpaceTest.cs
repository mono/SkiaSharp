using System;
using System.IO;
using System.Linq;
using Xunit;

namespace SkiaSharp.Tests
{
	public class SKColorSpaceTest : SKTest
	{
		[Fact]
		[Trait(Traits.Category.Key, Traits.Category.Values.Smoke)]
		public void CanCreateSrgb()
		{
			var colorspace = SKColorSpace.CreateSrgb();

			Assert.NotNull(colorspace);
			Assert.True(SKColorSpace.Equal(colorspace, colorspace));
		}

		[Fact]
		public void StaticSrgbIsReturnedAsTheStaticInstance()
		{
			var expected = SKColorSpace.CreateSrgb();
			var handle = SkiaApi.sk_colorspace_new_srgb();
			try
			{
				var cs = SKColorSpace.GetObject(handle, unrefExisting: false);
				Assert.Same(expected, cs);
				Assert.True(cs.IgnorePublicDispose);
			}
			finally
			{
				SkiaApi.sk_refcnt_safe_unref(handle);
			}
		}

		[Fact]
		public void ImageInfoHasColorSpace()
		{
			var colorspace = SKColorSpace.CreateSrgb();

			var info = new SKImageInfo(100, 100, SKImageInfo.PlatformColorType, SKAlphaType.Premul, colorspace);
			Assert.Same(colorspace, info.ColorSpace);

			var image = SKImage.Create(info);
			Assert.Same(colorspace, image.PeekPixels().ColorSpace);
		}

		[Fact]
		public void ImageInfoColorSpaceIsReferencedCorrectly()
		{
			SkipOnMono();

			var img = DoWork(out var colorspaceHandle);

			CollectGarbage();

			Assert.Equal(2, colorspaceHandle.GetReferenceCount(false));

			Check();

			CollectGarbage();

			Assert.Equal(2, colorspaceHandle.GetReferenceCount(false));

			GC.KeepAlive(img);

			void Check()
			{
				var peek = img.PeekPixels();
				Assert.Equal(3, colorspaceHandle.GetReferenceCount(false));

				// get the info and color space
				var info1 = peek.Info;
				var cs1 = info1.ColorSpace;
				Assert.Equal(4, colorspaceHandle.GetReferenceCount(false));
				Assert.NotNull(cs1);

				// get the info and color space again and make sure we are all using the same things
				var info2 = peek.Info;
				var cs2 = info2.ColorSpace;
				Assert.Equal(4, colorspaceHandle.GetReferenceCount(false));
				Assert.NotNull(cs2);

				Assert.Same(cs1, cs2);
			}

			SKImage DoWork(out IntPtr handle)
			{
				var colorspace = SKColorSpace.CreateRgb(
					new SKColorSpaceTransferFn { A = 0.6f, B = 0.5f, C = 0.4f, D = 0.3f, E = 0.2f, F = 0.1f },
					SKColorSpaceXyz.Identity);

				Assert.NotNull(colorspace);

				handle = colorspace.Handle;
				Assert.Equal(1, handle.GetReferenceCount(false));

				var info = new SKImageInfo(100, 100, SKImageInfo.PlatformColorType, SKAlphaType.Premul, colorspace);
				Assert.Equal(1, handle.GetReferenceCount(false));

				var image = SKImage.Create(info);
				Assert.Equal(3, handle.GetReferenceCount(false));

				return image;
			}
		}

		[Fact]
		public void BitmapAndPixmapScalarPropertiesDoNotWrapColorSpace()
		{
			var colorspace = SKColorSpace.CreateRgb(
				new SKColorSpaceTransferFn { A = 0.15f, B = 0.25f, C = 0.35f, D = 0.45f, E = 0.55f, F = 0.65f },
				SKColorSpaceXyz.Identity);
			var handle = colorspace.Handle;

			using var bitmap = new SKBitmap(new SKImageInfo(3, 2, SKColorType.Rgba8888, SKAlphaType.Premul, colorspace));
			using var pixmap = bitmap.PeekPixels();
			colorspace.Dispose();

			var refs = handle.GetReferenceCount(false);
			Assert.False(SKObject.GetInstance<SKColorSpace>(handle, out _));

			Assert.Equal(3, bitmap.Width);
			Assert.Equal(2, bitmap.Height);
			Assert.Equal(SKColorType.Rgba8888, bitmap.ColorType);
			Assert.Equal(SKAlphaType.Premul, bitmap.AlphaType);
			Assert.Equal(4, bitmap.BytesPerPixel);
			Assert.False(bitmap.IsEmpty);
			Assert.Equal(6, bitmap.Pixels.Length);
			Assert.Equal(4, bitmap.GetPixelSpan(2, 1).Length);
			bitmap.SetPixel(0, 0, SKColors.Red);
			bitmap.Pixels = new SKColor[6];

			Assert.Equal(3, pixmap.Width);
			Assert.Equal(2, pixmap.Height);
			Assert.Equal(new SKSizeI(3, 2), pixmap.Size);
			Assert.Equal(SKColorType.Rgba8888, pixmap.ColorType);
			Assert.Equal(SKAlphaType.Premul, pixmap.AlphaType);
			Assert.Equal(4, pixmap.BytesPerPixel);
			Assert.Equal(24, pixmap.BytesSize);
			Assert.Equal(24L, pixmap.BytesSize64);
			Assert.Equal(2, pixmap.BitShiftPerPixel);
			Assert.Equal(24, pixmap.GetPixelSpan().Length);
			Assert.Equal(6, pixmap.GetPixelSpan<uint>().Length);

			Assert.False(SKObject.GetInstance<SKColorSpace>(handle, out _));
			Assert.Equal(refs, handle.GetReferenceCount(false));

			using var wrapped = bitmap.ColorSpace;
			Assert.NotNull(wrapped);
			Assert.Equal(handle, wrapped.Handle);
		}

		[Theory]
		[InlineData(false, SKColorType.Bgra8888)]
		[InlineData(true, SKColorType.Bgra8888)]
		[InlineData(true, SKColorType.RgbaF16)]
		public unsafe void NativeBitmapAndPixmapScalarInfoMatchesFullInfo(bool hasColorSpace, SKColorType colorType)
		{
			using var colorSpace = hasColorSpace
				? SKColorSpace.CreateRgb(SKColorSpaceTransferFn.Srgb, SKColorSpaceXyz.AdobeRgb)
				: null;
			var expected = new SKImageInfo(3, 2, colorType, SKAlphaType.Premul, colorSpace);
			using var bitmap = new SKBitmap(expected);
			using var pixmap = bitmap.PeekPixels();
			var handle = colorSpace?.Handle ?? IntPtr.Zero;
			var refs = colorSpace == null ? 0 : handle.GetReferenceCount(false);
			Assert.Equal(expected, bitmap.Info);
			Assert.Equal(expected, pixmap.Info);

			SKImageInfoNative info;
			SkiaApi.sk_bitmap_get_info_without_colorspace(bitmap.Handle, &info);
			Assert.Equal(IntPtr.Zero, info.colorspace);
			Assert.Equal(expected.WithColorSpace(null), SKImageInfoNative.ToManagedWithoutColorSpace(ref info));
			SkiaApi.sk_pixmap_get_info_without_colorspace(pixmap.Handle, &info);
			Assert.Equal(IntPtr.Zero, info.colorspace);
			Assert.Equal(expected.WithColorSpace(null), SKImageInfoNative.ToManagedWithoutColorSpace(ref info));

			if (colorSpace != null)
				Assert.Equal(refs, handle.GetReferenceCount(false));
		}

		[Fact]
		public unsafe void ReferencesCountedCorrectly()
		{
			var colorspace = SKColorSpace.CreateRgb(
				new SKColorSpaceTransferFn { A = 0.1f, B = 0.2f, C = 0.3f, D = 0.4f, E = 0.5f, F = 0.6f },
				SKColorSpaceXyz.Identity);
			var handle = colorspace.Handle;
			Assert.Equal(1, handle.GetReferenceCount(false));

			var info = new SKImageInfo(1, 1, SKImageInfo.PlatformColorType, SKAlphaType.Premul, colorspace);
			Assert.Equal(1, handle.GetReferenceCount(false));

			var pixels = new byte[info.BytesSize];
			fixed (byte* p = pixels)
			{
				var pixmap = new SKPixmap(info, (IntPtr)p);
				Assert.Equal(2, handle.GetReferenceCount(false));

				pixmap.Dispose();
				Assert.Equal(1, handle.GetReferenceCount(false));
			}

			GC.KeepAlive(colorspace);
		}

		[Fact]
		public void ColorSpaceIsNotDisposedPrematurely()
		{
			SkipOnMono();

			var img = DoWork(out var colorSpaceHandle, out var weakColorspace);

			CollectGarbage();

			Assert.Null(weakColorspace.Target);
			Assert.Equal(2, colorSpaceHandle.GetReferenceCount(false));

			CheckExistingImage(3, img, colorSpaceHandle);

			CollectGarbage();

			Assert.Null(weakColorspace.Target);
			Assert.Equal(2, colorSpaceHandle.GetReferenceCount(false));

			CollectGarbage();

			Assert.Equal(2, colorSpaceHandle.GetReferenceCount(false));

			GC.KeepAlive(img);

			void CheckExistingImage(int expected, SKImage image, IntPtr csh)
			{
				var peek = image.PeekPixels();
				Assert.Equal(expected, csh.GetReferenceCount(false));

				var info = peek.Info;
				Assert.InRange(csh.GetReferenceCount(false), expected, expected + 1);

				var cs = info.ColorSpace;
				Assert.InRange(csh.GetReferenceCount(false), expected, expected + 1);
				Assert.NotNull(cs);
			}

			SKImage DoWork(out IntPtr handle, out WeakReference weak)
			{
				var colorspace = SKColorSpace.CreateRgb(
					new SKColorSpaceTransferFn { A = 0.1f, B = 0.2f, C = 0.3f, D = 0.4f, E = 0.5f, F = 0.6f },
					SKColorSpaceXyz.Identity);

				Assert.NotNull(colorspace);

				handle = colorspace.Handle;
				weak = new WeakReference(colorspace);

				Assert.Equal(1, handle.GetReferenceCount(false));

				var info = new SKImageInfo(100, 100, SKImageInfo.PlatformColorType, SKAlphaType.Premul, colorspace);

				Assert.Equal(1, handle.GetReferenceCount(false));

				var image = SKImage.Create(info);

				Assert.Equal(3, handle.GetReferenceCount(false));
				Assert.NotNull(weak.Target);

				CollectGarbage();
				CheckExistingImage(4, image, handle);
				GC.KeepAlive(colorspace);

				return image;
			}
		}

		[Fact]
		public void AdobeRGB1998IsRGB()
		{
			var icc = Path.Combine(PathToImages, "AdobeRGB1998.icc");

			var colorspace = SKColorSpace.CreateIcc(File.ReadAllBytes(icc));

			Assert.Equal(SKColorSpaceXyz.AdobeRgb, colorspace.ToColorSpaceXyz());

			var fnValues = new[] { 2.2f, 1f, 0f, 0f, 0f, 0f, 0f };
			Assert.True(colorspace.GetNumericalTransferFunction(out var fn));
			Assert.Equal(fnValues, fn.Values);

			var toXYZ = new[]
			{
				0.60974f, 0.20528f, 0.14919f,
				0.31111f, 0.62567f, 0.06322f,
				0.01947f, 0.06087f, 0.74457f,
			};
			Assert.True(colorspace.ToColorSpaceXyz(out var xyz));
			AssertSimilar(toXYZ, xyz.Values, 3);
		}

		[Fact]
		public void USWebCoatedSWOPIsUnsupportedCMYK()
		{
			var path = Path.Combine(PathToImages, "USWebCoatedSWOP.icc");
			var data = File.ReadAllBytes(path);

			var icc = SKColorSpaceIccProfile.Create(data);
			Assert.NotNull(icc);

			var colorspace = SKColorSpace.CreateIcc(icc);
			Assert.Null(colorspace);
		}

		[Fact]
		public void SrgbColorSpaceIsCloseToSrgb()
		{
			var colorspace = SKColorSpace.CreateSrgb();

			Assert.True(colorspace.GammaIsCloseToSrgb);
		}

		[Fact]
		public void ColorSpaceCorrectlyReferencesSrgbSingleton()
		{
			var handle1 = SkiaApi.sk_colorspace_new_srgb();

			var colorspace1 = SKColorSpace.CreateSrgb();

			Assert.Equal(colorspace1.Handle, handle1);

			var colorspace2 = SKColorSpace.CreateSrgb();

			Assert.Same(colorspace1, colorspace2);
			Assert.Equal(handle1, colorspace2.Handle);

			colorspace2.Dispose();
			Assert.False(colorspace2.IsDisposed);
			Assert.False(colorspace1.IsDisposed);

			SkiaApi.sk_refcnt_safe_unref(handle1);
		}

		[Fact]
		public void SrgbColorSpaceIsCorrect()
		{
			var colorspace = SKColorSpace.CreateSrgb();

			Assert.True(colorspace.IsSrgb);
			Assert.True(colorspace.GammaIsCloseToSrgb);
			Assert.False(colorspace.GammaIsLinear);
			Assert.Equal(SKColorSpaceTransferFn.Srgb, colorspace.GetNumericalTransferFunction());
			Assert.Equal(SKColorSpaceXyz.Srgb, colorspace.ToColorSpaceXyz());
		}

		[Fact]
		public void LinearSrgbColorSpaceIsCorrect()
		{
			var colorspace = SKColorSpace.CreateSrgbLinear();

			Assert.False(colorspace.IsSrgb);
			Assert.False(colorspace.GammaIsCloseToSrgb);
			Assert.True(colorspace.GammaIsLinear);
			Assert.Equal(SKColorSpaceTransferFn.Linear, colorspace.GetNumericalTransferFunction());
			Assert.Equal(SKColorSpaceXyz.Srgb, colorspace.ToColorSpaceXyz());
		}

		[Fact]
		public void CicpSrgbColorSpaceIsCorrect()
		{
			var colorspace = SKColorSpace.CreateCicp(
				SKColorspacePrimariesCicp.Rec709,
				SKColorspaceTransferFnCicp.Iec6196621);

			Assert.NotNull(colorspace);
			Assert.True(colorspace.IsSrgb);
			Assert.True(colorspace.GammaIsCloseToSrgb);
			Assert.False(colorspace.GammaIsLinear);
			Assert.Equal(SKColorSpaceTransferFn.Srgb, colorspace.GetNumericalTransferFunction());
			Assert.Equal(SKColorSpaceXyz.Srgb, colorspace.ToColorSpaceXyz());
		}

		[Fact]
		public void CicpPqRec2020CreatesHdrColorSpace()
		{
			var colorspace = SKColorSpace.CreateCicp(
				SKColorspacePrimariesCicp.Rec2020,
				SKColorspaceTransferFnCicp.Pq);

			Assert.NotNull(colorspace);
			Assert.False(colorspace.IsSrgb);
			Assert.False(colorspace.GammaIsCloseToSrgb);
			Assert.False(colorspace.GammaIsLinear);

			// PQ (Perceptual Quantizer) is not sRGB
			var trfn = colorspace.GetNumericalTransferFunction();
			Assert.NotEqual(SKColorSpaceTransferFn.Srgb, trfn);

			// Rec2020 primaries differ from sRGB
			Assert.NotEqual(SKColorSpaceXyz.Srgb, colorspace.ToColorSpaceXyz());
		}

		[Fact]
		public void CicpHlgDisplayP3CreatesHdrColorSpace()
		{
			var colorspace = SKColorSpace.CreateCicp(
				SKColorspacePrimariesCicp.SmpteEg4321,
				SKColorspaceTransferFnCicp.Hlg);

			Assert.NotNull(colorspace);
			Assert.False(colorspace.IsSrgb);
			Assert.False(colorspace.GammaIsCloseToSrgb);
			Assert.False(colorspace.GammaIsLinear);
		}

		[Fact]
		public void CicpRec2020LinearCreatesWideGamutLinearColorSpace()
		{
			var colorspace = SKColorSpace.CreateCicp(
				SKColorspacePrimariesCicp.Rec2020,
				SKColorspaceTransferFnCicp.Linear);

			Assert.NotNull(colorspace);
			Assert.False(colorspace.IsSrgb);
			Assert.True(colorspace.GammaIsLinear);

			// Rec2020 primaries differ from sRGB
			Assert.NotEqual(SKColorSpaceXyz.Srgb, colorspace.ToColorSpaceXyz());
		}

		[Fact]
		public void CicpUnknownPrimariesReturnsNull()
		{
			var colorspace = SKColorSpace.CreateCicp(
				SKColorspacePrimariesCicp.Unknown,
				SKColorspaceTransferFnCicp.Iec6196621);

			Assert.Null(colorspace);
		}

		[Fact]
		public void CicpUnknownTransferFnReturnsNull()
		{
			var colorspace = SKColorSpace.CreateCicp(
				SKColorspacePrimariesCicp.Rec709,
				SKColorspaceTransferFnCicp.Unknown);

			Assert.Null(colorspace);
		}

		[Fact]
		public void CicpPqPngImageHasPqTransferFunction()
		{
			var path = Path.Combine(PathToImages, "cicp_pq.png");

			using var codec = SKCodec.Create(path);
			Assert.NotNull(codec);

			var info = codec.Info;
			Assert.NotNull(info.ColorSpace);

			// The image has a CICP chunk with PQ transfer function — it should not be plain sRGB
			Assert.False(info.ColorSpace.IsSrgb);
		}

		private static void AssertMatrix(float[] expected, SKMatrix44 actual)
		{
			var actualArray = actual
				.ToRowMajor()
				.Select(x => (float)Math.Round(x, 5))
				.ToArray();

			Assert.Equal(expected, actualArray);
		}
	}
}
