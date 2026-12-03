using System;
using System.Collections.Generic;
using Xunit;

namespace SkiaSharp.Tests
{
	public class EnumMappingsTest : SKTest
	{
		[Fact]
		public void GRBackendMappings()
		{
			foreach (GRBackend value in Enum.GetValues(typeof(GRBackend)))
			{
				if (value == GRBackend.Dawn)
					Assert.Equal("Unsupported", value.ToNative().ToString());
				else
					Assert.Equal(value.ToString(), value.ToNative().ToString());
			}

			foreach (GRBackendNative value in Enum.GetValues(typeof(GRBackendNative)))
			{
				Assert.Equal(value.ToString(), value.FromNative().ToString());
			}
		}

		[Theory]
		[MemberData(nameof(GetAllColorTypes))]
		public void SKColorTypeMappingsToNative(SKColorType value)
		{
			var native = value.ToNative();

			if (value == SKColorType.RgbaF16Clamped)
				Assert.Equal(SKColorTypeNative.RgbaF16Norm, native);
			else if (value == SKColorType.Alpha16)
				Assert.Equal(SKColorTypeNative.A16Unorm, native);
			else if (value == SKColorType.Rgba16161616)
				Assert.Equal(SKColorTypeNative.R16g16b16a16Unorm, native);
			else if (value == SKColorType.Rg1616)
				Assert.Equal(SKColorTypeNative.R16g16Unorm, native);
			else if (value == SKColorType.Rg88)
				Assert.Equal(SKColorTypeNative.R8g8Unorm, native);
			else if (value == SKColorType.AlphaF16)
				Assert.Equal(SKColorTypeNative.A16Float, native);
			else if (value == SKColorType.RgF16)
				Assert.Equal(SKColorTypeNative.R16g16Float, native);
			else if (value == SKColorType.RF16)
				Assert.Equal(SKColorTypeNative.R16Float, native);
			else if (value == SKColorType.Bgra10101010XR)
				Assert.Equal(SKColorTypeNative.Bgra10101010Xr, native);
			else if (value == SKColorType.RgbF16F16F16x)
				Assert.Equal(SKColorTypeNative.RgbF16f16f16x, native);
			else
				Assert.Equal(value.ToString(), native.ToString(), true);
		}

		[Fact]
		public void SKColorTypeMappingsFromNative()
		{
			foreach (SKColorTypeNative value in Enum.GetValues(typeof(SKColorTypeNative)))
			{
				var managed = value.FromNative();

				if (value == SKColorTypeNative.RgbaF16Norm)
					Assert.Equal(SKColorType.RgbaF16Clamped, managed);
				else if (value == SKColorTypeNative.A16Unorm)
					Assert.Equal(SKColorType.Alpha16, managed);
				else if (value == SKColorTypeNative.R16g16b16a16Unorm)
					Assert.Equal(SKColorType.Rgba16161616, managed);
				else if (value == SKColorTypeNative.R16g16Unorm)
					Assert.Equal(SKColorType.Rg1616, managed);
				else if (value == SKColorTypeNative.R8g8Unorm)
					Assert.Equal(SKColorType.Rg88, managed);
				else if (value == SKColorTypeNative.A16Float)
					Assert.Equal(SKColorType.AlphaF16, managed);
				else if (value == SKColorTypeNative.R16g16Float)
					Assert.Equal(SKColorType.RgF16, managed);
				else if (value == SKColorTypeNative.R16Float)
					Assert.Equal(SKColorType.RF16, managed);
				else if (value == SKColorTypeNative.Bgra10101010Xr)
					Assert.Equal(SKColorType.Bgra10101010XR, managed);
				else if (value == SKColorTypeNative.RgbF16f16f16x)
					Assert.Equal(SKColorType.RgbF16F16F16x, managed);
				else
					Assert.Equal(value.ToString(), managed.ToString(), true);
			}
		}

		[Theory]
		[MemberData(nameof(GetAllColorTypes))]
		public void GetBytesPerPixelIsCorrect(SKColorType value)
		{
			var byteSize = value.GetBytesPerPixel();

			if (value == SKColorType.Unknown)
				Assert.Equal(0, byteSize);
			else
				Assert.True(byteSize > 0);
		}

		[Theory]
		[MemberData(nameof(GetAllColorTypes))]
		public void GetBitShiftPerPixelIsCorrect(SKColorType value)
		{
			var byteSize = value.GetBytesPerPixel();
			var bitShift = value.GetBitShiftPerPixel();

			if (value == SKColorType.Unknown)
				Assert.Equal(0, bitShift);
			else
				Assert.Equal(byteSize, Math.Pow(2, bitShift));
		}

		[Theory]
		[MemberData(nameof(GetAllColorTypes))]
		public void GetAlphaTypeMappings(SKColorType value)
		{
			var alphaType = value.GetAlphaType();

			if (value == SKColorType.Unknown)
				Assert.Equal(SKAlphaType.Unknown, alphaType);
			else
				Assert.NotEqual(SKAlphaType.Unknown, alphaType);
		}

		[Fact]
		public void Bgr888xPropertiesAreCorrect()
		{
			Assert.Equal(SKColorTypeNative.Bgr888x, SKColorType.Bgr888x.ToNative());
			Assert.Equal(SKColorType.Bgr888x, SKColorTypeNative.Bgr888x.FromNative());
			Assert.Equal(4, SKColorType.Bgr888x.GetBytesPerPixel());
			Assert.Equal(2, SKColorType.Bgr888x.GetBitShiftPerPixel());
			Assert.Equal(SKAlphaType.Opaque, SKColorType.Bgr888x.GetAlphaType());
		}
	}
}
