using System;
using System.IO;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Xunit;

namespace SkiaSharp.Tests
{
	public class SKCodecTest : SKTest
	{
		[Fact]
		public void MinBufferedBytesNeededHasAValue()
		{
			Assert.True(SKCodec.MinBufferedBytesNeeded > 0);
		}

		// Each header makes the decoder fail through libjpeg's/libpng's
		// setjmp/longjmp error recovery, which used to kill the process on win-x64.
		[Theory]
		// JPEG SOF0 with a zero height.
		[InlineData(SKCodecResult.InvalidInput, new byte[] {
			0xFF, 0xD8, 0xFF, 0xC0, 0x00, 0x0B, 0x08, 0x00, 0x00, 0x00, 0x10, 0x01, 0x01, 0x11, 0x00, 0xFF, 0xD9 })]
		// PNG IHDR with a zero width (valid CRC).
		[InlineData(SKCodecResult.IncompleteInput, new byte[] {
			0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52,
			0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x01, 0x08, 0x02, 0x00, 0x00, 0x00, 0x7F, 0xB5, 0x38, 0xE0 })]
		public void Issue_5645_MalformedHeaderReturnsNull(SKCodecResult expectedResult, byte[] bytes)
		{
			using var stream = new SKMemoryStream(bytes);
			using var codec = SKCodec.Create(stream, out var result);

			Assert.Null(codec);
			Assert.Equal(expectedResult, result);
		}

		[Fact]
		public void DngIsNotDecoded()
		{
			var path = Path.Combine(PathToImages, "adobe-dng.dng");

			using var fileCodec = SKCodec.Create(path, out var fileResult);
			Assert.Null(fileCodec);
			Assert.Equal(SKCodecResult.Unimplemented, fileResult);

			using var stream = File.OpenRead(path);
			using var streamCodec = SKCodec.Create(stream, out var streamResult);
			Assert.Null(streamCodec);
			Assert.Equal(SKCodecResult.Unimplemented, streamResult);

			using var data = SKData.Create(path);
			using var dataCodec = SKCodec.Create(data);
			using var bitmap = SKBitmap.Decode(data);
			using var image = SKImage.FromEncodedData(data);
			Assert.Null(dataCodec);
			Assert.Null(bitmap);
			Assert.Null(image);
		}

		[Fact]
		public unsafe void ImageCanBeDecodedManyTimes()
		{
			var codec = SKCodec.Create(Path.Combine(PathToImages, "color-wheel.png"));

			for (var i = 0; i < 1000; ++i)
			{
				Assert.Equal(SKCodecResult.Success, codec.GetPixels(out _));
			}
		}

		[Theory]
		[InlineData("P8211052.JPG", SKEncodedOrigin.LeftBottom)]
		[InlineData("PA010741.JPG", SKEncodedOrigin.LeftBottom)]
		public void CodecCanLoadCorrectOrigin(string image, SKEncodedOrigin origin)
		{
			var codec = SKCodec.Create(Path.Combine(PathToImages, image));

			Assert.Equal(origin, codec.EncodedOrigin);
		}

		[Fact]
		public unsafe void ReleaseDataWasInvokedOnlyAfterTheCodecWasFinished()
		{
			var path = Path.Combine(PathToImages, "color-wheel.png");
			var bytes = File.ReadAllBytes(path);

			var released = false;

			fixed (byte* b = bytes)
			{
				var data = SKData.Create((IntPtr)b, bytes.Length, (addr, ctx) => released = true);

				var codec = SKCodec.Create(data);
				Assert.NotEqual(SKImageInfo.Empty, codec.Info);

				data.Dispose();
				Assert.False(released, "The SKDataReleaseDelegate was called too soon.");

				codec.Dispose();
				Assert.True(released, "The SKDataReleaseDelegate was not called at all.");
			}
		}

		[Fact]
		public unsafe void StreamLosesOwnershipToCodecButIsNotForgotten()
		{
			var bytes = File.ReadAllBytes(Path.Combine(PathToImages, "color-wheel.png"));
			var stream = new SKMemoryStream(bytes);
			var handle = stream.Handle;

			Assert.True(stream.OwnsHandle);
			Assert.True(SKObject.GetInstance<SKMemoryStream>(handle, out _));

			var codec = SKCodec.Create(stream);
			Assert.False(stream.OwnsHandle);

			stream.Dispose();
			Assert.True(SKObject.GetInstance<SKMemoryStream>(handle, out _));

			Assert.Equal(SKCodecResult.Success, codec.GetPixels(out var pixels));
			Assert.NotEmpty(pixels);
		}

		[Fact]
		public unsafe void StreamLosesOwnershipAndCanBeDisposedButIsNotActually()
		{
			var path = Path.Combine(PathToImages, "color-wheel.png");
			var stream = new SKMemoryStream(File.ReadAllBytes(path));
			var handle = stream.Handle;

			Assert.True(stream.OwnsHandle);
			Assert.False(stream.IgnorePublicDispose);
			Assert.True(SKObject.GetInstance<SKMemoryStream>(handle, out _));

			var codec = SKCodec.Create(stream);
			Assert.False(stream.OwnsHandle);
			Assert.True(stream.IgnorePublicDispose);

			stream.Dispose();
			Assert.True(SKObject.GetInstance<SKMemoryStream>(handle, out var inst));
			Assert.Same(stream, inst);

			Assert.Equal(SKCodecResult.Success, codec.GetPixels(out var pixels));
			Assert.NotEmpty(pixels);

			codec.Dispose();
			SKHandleDictionaryTestHelpers.AssertDeregistered(handle, stream);
		}

		[Fact]
		public unsafe void InvalidStreamIsDisposedImmediately()
		{
			var stream = CreateTestSKStream();
			var handle = stream.Handle;

			Assert.True(stream.OwnsHandle);
			Assert.False(stream.IgnorePublicDispose);
			Assert.True(SKObject.GetInstance<SKStream>(handle, out _));

			Assert.Null(SKCodec.Create(stream));

			// Failed Create has no new native owner, so RevokeOwnership(null) runs
			// DisposeInternal(): the wrapper is genuinely disposed and deregistered,
			// not merely public-dispose-guarded. Hence IsDisposed (not IgnorePublicDispose).
			Assert.False(stream.OwnsHandle);
			Assert.True(stream.IsDisposed);
			SKHandleDictionaryTestHelpers.AssertDeregistered(handle, stream);
		}

		[Fact]
		public unsafe void StreamLosesOwnershipAndCanBeGarbageCollected()
		{
			SkipOnMono();

			var bytes = File.ReadAllBytes(Path.Combine(PathToImages, "color-wheel.png"));

			DoWork(out var codecH, out var weakCodec, out var streamH, out var weakStream);

			CollectGarbage();

			SKHandleDictionaryTestHelpers.AssertCollected(streamH, weakStream);
			SKHandleDictionaryTestHelpers.AssertCollected(codecH, weakCodec);

			[MethodImpl(MethodImplOptions.NoInlining)]
			void DoWork(out IntPtr codecHandle, out WeakReference codecRef, out IntPtr streamHandle, out WeakReference streamRef)
			{
				var codec = CreateCodec(out streamHandle, out streamRef);
				SKHandleDictionaryTestHelpers.Track(codec, out codecHandle, out codecRef);

				CollectGarbage();

				Assert.Equal(SKCodecResult.Success, codec.GetPixels(out var pixels));
				Assert.NotEmpty(pixels);

				Assert.True(SKObject.GetInstance<SKMemoryStream>(streamHandle, out var stream));
				Assert.False(stream.OwnsHandle);
				Assert.True(stream.IgnorePublicDispose);

				GC.KeepAlive(codec);
			}

			[MethodImpl(MethodImplOptions.NoInlining)]
			SKCodec CreateCodec(out IntPtr streamHandle, out WeakReference streamRef)
			{
				var stream = new SKMemoryStream(bytes);
				SKHandleDictionaryTestHelpers.Track(stream, out streamHandle, out streamRef);

				Assert.True(stream.OwnsHandle);
				Assert.False(stream.IgnorePublicDispose);
				Assert.True(SKObject.GetInstance<SKMemoryStream>(streamHandle, out _));

				return SKCodec.Create(stream);
			}
		}

		[Fact]
		[Trait(Traits.Category.Key, Traits.Category.Values.Smoke)]
		public void CanCreateStreamCodec()
		{
			var stream = new SKFileStream(Path.Combine(PathToImages, "color-wheel.png"));
			Assert.True(stream.IsValid);

			using var codec = SKCodec.Create(stream);

			Assert.Equal(SKEncodedImageFormat.Png, codec.EncodedFormat);
			Assert.Equal(128, codec.Info.Width);
			Assert.Equal(128, codec.Info.Height);
			Assert.Equal(SKAlphaType.Unpremul, codec.Info.AlphaType);
			Assert.Equal(SKImageInfo.PlatformColorType, codec.Info.ColorType);
		}

		[Fact]
		public void CanCreateStreamCodecWithResult()
		{
			var stream = new SKFileStream(Path.Combine(PathToImages, "color-wheel.png"));
			Assert.True(stream.IsValid);

			using var codec = SKCodec.Create(stream, out var result);

			Assert.Equal(SKCodecResult.Success, result);
			Assert.Equal(SKEncodedImageFormat.Png, codec.EncodedFormat);
			Assert.Equal(128, codec.Info.Width);
			Assert.Equal(128, codec.Info.Height);
			Assert.Equal(SKAlphaType.Unpremul, codec.Info.AlphaType);
			Assert.Equal(SKImageInfo.PlatformColorType, codec.Info.ColorType);
		}

		[Fact]
		public void GetGifFrames()
		{
			const int FrameCount = 16;

			var stream = new SKFileStream(Path.Combine(PathToImages, "animated-heart.gif"));
			using (var codec = SKCodec.Create(stream))
			{
				Assert.Equal(-1, codec.RepetitionCount);

				var frameInfos = codec.FrameInfo;
				Assert.Equal(FrameCount, frameInfos.Length);

				Assert.Equal(-1, frameInfos[0].RequiredFrame);

				var cachedFrames = new SKBitmap[FrameCount];
				var info = new SKImageInfo(codec.Info.Width, codec.Info.Height);

				var decode = new Action<SKBitmap, int, int>((bm, cachedIndex, index) =>
				{
					var decodeInfo = info;
					if (index > 0)
					{
						decodeInfo = info.WithAlphaType(frameInfos[index].AlphaType);
					}
					Assert.True(bm.TryAllocPixels(decodeInfo));
					if (cachedIndex != -1)
					{
						Assert.True(cachedFrames[cachedIndex].CopyTo(bm));
					}
					var opts = new SKCodecOptions(index, cachedIndex);
					var result = codec.GetPixels(decodeInfo, bm.GetPixels(), opts);
					if (cachedIndex != -1 && frameInfos[cachedIndex].DisposalMethod == SKCodecAnimationDisposalMethod.RestorePrevious)
					{
						Assert.Equal(SKCodecResult.InvalidParameters, result);
					}
					Assert.Equal(SKCodecResult.Success, result);
				});

				for (var i = 0; i < FrameCount; i++)
				{
					var cachedFrame = cachedFrames[i] = new SKBitmap();
					decode(cachedFrame, -1, i);

					var uncachedFrame = new SKBitmap();
					decode(uncachedFrame, frameInfos[i].RequiredFrame, i);

					var cachedBytes = cachedFrame.Bytes;
					var uncachedBytes = uncachedFrame.Bytes;
					Assert.Equal(cachedBytes, uncachedBytes);
				}
			}
		}

		[Theory]
		[InlineData("baboon.jpg", false, 0)]
		[InlineData("animated-heart.gif", false, 16)]
		[InlineData("animated-heart.gif", true, 14)]
		public void BulkFrameInfoMatchesIndexedMetadata(string image, bool truncate, int expectedCount)
		{
			var bytes = File.ReadAllBytes(Path.Combine(PathToImages, image));
			if (truncate)
				Array.Resize(ref bytes, bytes.Length / 2);

			using var data = SKData.CreateCopy(bytes);
			using var codec = SKCodec.Create(data);
			Assert.NotNull(codec);
			Assert.Equal(expectedCount, codec.FrameCount);

			var frames = codec.FrameInfo;
			Assert.Equal(expectedCount, frames.Length);
			for (var i = 0; i < frames.Length; i++)
			{
				Assert.True(codec.GetFrameInfo(i, out var frame));
				Assert.Equal(frame, frames[i]);
			}
		}

		[Fact]
		public void GetEncodedInfo()
		{
			var stream = new SKFileStream(Path.Combine(PathToImages, "color-wheel.png"));
			using (var codec = SKCodec.Create(stream))
			{
				Assert.Equal(SKImageInfo.PlatformColorType, codec.Info.ColorType);
				Assert.Equal(SKAlphaType.Unpremul, codec.Info.AlphaType);
				Assert.Equal(32, codec.Info.BitsPerPixel);
			}
		}

		[Fact]
		public void CanGetPixels()
		{
			var stream = new SKFileStream(Path.Combine(PathToImages, "baboon.png"));
			using (var codec = SKCodec.Create(stream))
			{
				var pixels = codec.Pixels;
				Assert.Equal(codec.Info.BytesSize, pixels.Length);
			}
		}

		[Fact]
		public void DecodeImageScanlines()
		{
			var path = Path.Combine(PathToImages, "CMYK.jpg");
			var imageHeight = 516;

			var fileData = File.ReadAllBytes(path);
			var correctBitmap = SKBitmap.Decode(path);

			var stream = new SKFileStream(path);
			using (var codec = SKCodec.Create(stream))
			{
				var info = new SKImageInfo(codec.Info.Width, codec.Info.Height);
				using (var scanlineBitmap = new SKBitmap(info))
				{
					scanlineBitmap.Erase(SKColors.Fuchsia);

					var result = codec.StartScanlineDecode(info);
					Assert.Equal(SKCodecResult.Success, result);

					Assert.Equal(SKCodecScanlineOrder.TopDown, codec.ScanlineOrder);
					Assert.Equal(0, codec.NextScanline);

					// only decode every second line
					for (int y = 0; y < info.Height; y += 2)
					{
						Assert.Equal(1, codec.GetScanlines(scanlineBitmap.GetAddress(0, y), 1, info.RowBytes));
						Assert.Equal(y + 1, codec.NextScanline);
						if (codec.SkipScanlines(1))
							Assert.Equal(y + 2, codec.NextScanline);
						else
							Assert.Equal(imageHeight, codec.NextScanline); // reached the end
					}

					Assert.False(codec.SkipScanlines(1));
					Assert.Equal(imageHeight, codec.NextScanline);

					for (var x = 0; x < info.Width; x++)
					{
						for (var y = 0; y < info.Height; y++)
						{
							if (y % 2 == 0)
								Assert.Equal(correctBitmap.GetPixel(x, y), scanlineBitmap.GetPixel(x, y));
							else
								Assert.Equal(SKColors.Fuchsia, scanlineBitmap.GetPixel(x, y));
						}
					}
				}
			}
		}

		[Fact]
		public void DecodePartialImage()
		{
			// read the data here, so we can fake a throttle/download
			var path = Path.Combine(PathToImages, "baboon.png");
			var fileData = File.ReadAllBytes(path);
			SKColor[] correctBytes;
			using (var bitmap = SKBitmap.Decode(path))
			{
				correctBytes = bitmap.Pixels;
			}

			int offset = 0;
			int maxCount = 1024 * 4;

			// the "download" stream needs some data
			var downloadStream = new MemoryStream();
			downloadStream.Write(fileData, offset, maxCount);
			downloadStream.Position -= maxCount;
			offset += maxCount;

			using (var codec = SKCodec.Create(new SKManagedStream(downloadStream)))
			{
				var info = new SKImageInfo(codec.Info.Width, codec.Info.Height);

				// the bitmap to be decoded
				using (var incremental = new SKBitmap(info))
				{

					// start decoding
					IntPtr length;
					var pixels = incremental.GetPixels(out length);
					var result = codec.StartIncrementalDecode(info, pixels, info.RowBytes);

					// make sure the start was successful
					Assert.Equal(SKCodecResult.Success, result);
					result = SKCodecResult.IncompleteInput;

					while (result == SKCodecResult.IncompleteInput)
					{
						// decode the rest
						int rowsDecoded = 0;
						result = codec.IncrementalDecode(out rowsDecoded);

						// write some more data to the stream
						maxCount = Math.Min(maxCount, fileData.Length - offset);
						downloadStream.Write(fileData, offset, maxCount);
						downloadStream.Position -= maxCount;
						offset += maxCount;
					}

					// compare to original
					Assert.Equal(correctBytes, incremental.Pixels);
				}
			}
		}

		[Fact]
		public void BitmapDecodesCorrectly()
		{
			byte[] codecPixels;
			byte[] bitmapPixels;

			using (var codec = SKCodec.Create(new SKFileStream(Path.Combine(PathToImages, "baboon.png"))))
			{
				codecPixels = codec.Pixels;
			}

			using (var bitmap = SKBitmap.Decode(Path.Combine(PathToImages, "baboon.png")))
			{
				bitmapPixels = bitmap.Bytes;
			}

			Assert.Equal(codecPixels, bitmapPixels);
		}

		[Fact]
		public void BitmapDecodesCorrectlyWithManagedStream()
		{
			byte[] codecPixels;
			byte[] bitmapPixels;

			var stream = File.OpenRead(Path.Combine(PathToImages, "baboon.png"));
			using (var codec = SKCodec.Create(new SKManagedStream(stream)))
			{
				codecPixels = codec.Pixels;
			}

			using (var bitmap = SKBitmap.Decode(Path.Combine(PathToImages, "baboon.png")))
			{
				bitmapPixels = bitmap.Bytes;
			}

			Assert.Equal(codecPixels, bitmapPixels);
		}

		[Fact]
		public void CanReadManagedStream()
		{
			using (var stream = File.OpenRead(Path.Combine(PathToImages, "baboon.png")))
			using (var codec = SKCodec.Create(stream))
				Assert.NotNull(codec);
		}

		[Fact(Skip = "This keeps breaking CI for some reason.")]
		public async Task DownloadedStream()
		{
			var httpClient = new HttpClient();
			using (var stream = await httpClient.GetStreamAsync(new Uri("http://www.gstatic.com/webp/gallery/2.webp")))
			using (var bitmap = SKBitmap.Decode(stream))
				Assert.NotNull(bitmap);
		}

		[Fact]
		public void ReadOnlyStream()
		{
			using (var stream = File.OpenRead(Path.Combine(PathToImages, "baboon.png")))
			using (var nonSeekable = new NonSeekableReadOnlyStream(stream))
			using (var bitmap = SKBitmap.Decode(nonSeekable))
				Assert.NotNull(bitmap);
		}

		[Theory]
		[InlineData("CMYK.jpg")]
		[InlineData("baboon.png")]
		[InlineData("color-wheel.png")]
		public void CanDecodePath(string image)
		{
			var path = Path.Combine(PathToImages, image);

			using var codec = SKCodec.Create(path);
			Assert.NotNull(codec);

			Assert.Equal(SKCodecResult.Success, codec.GetPixels(out var pixels));
			Assert.NotEmpty(pixels);
		}

		[Theory]
		[InlineData("CMYK.jpg")]
		[InlineData("baboon.png")]
		[InlineData("color-wheel.png")]
		public void CanDecodeData(string image)
		{
			var path = Path.Combine(PathToImages, image);

			using var data = SKData.Create(path);
			Assert.NotNull(data);

			using var codec = SKCodec.Create(data);
			Assert.NotNull(codec);

			Assert.Equal(SKCodecResult.Success, codec.GetPixels(out var pixels));
			Assert.NotEmpty(pixels);
		}

		[Fact]
		public void CanDecodeManagedStreamAfterCreate()
		{
			// Regression: SKCodec.Create(Stream) wraps the managed .NET stream and the
			// codec decodes lazily. The underlying managed stream MUST stay readable
			// until the codec is disposed — the singleton/lifecycle rework must not let
			// the reparented wrapper's ownership transfer eagerly close the .NET stream.
			using var stream = new MemoryStream(File.ReadAllBytes(Path.Combine(PathToImages, "baboon.png")));
			using var codec = SKCodec.Create(stream);
			Assert.NotNull(codec);

			Assert.Equal(SKCodecResult.Success, codec.GetPixels(out var pixels));
			Assert.NotEmpty(pixels);
		}

		[Fact]
		public void CanDecodeNonSeekableManagedStreamAfterCreate()
		{
			// Non-seekable managed streams route through SKFrontBufferedManagedStream
			// (a nested SKManagedStream). The lazy decode must still reach the underlying
			// .NET stream through the front buffer + nested wrapper without it being
			// closed early by the ownership transfer.
			using var backing = new MemoryStream(File.ReadAllBytes(Path.Combine(PathToImages, "baboon.png")));
			using var nonSeekable = new NonSeekableReadOnlyStream(backing);
			using var codec = SKCodec.Create(nonSeekable);
			Assert.NotNull(codec);

			Assert.Equal(SKCodecResult.Success, codec.GetPixels(out var pixels));
			Assert.NotEmpty(pixels);
		}
	}
}
