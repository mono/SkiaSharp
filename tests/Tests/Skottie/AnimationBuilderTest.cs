using System;
using System.IO;
using SkiaSharp.Resources;
using SkiaSharp.SceneGraph;
using SkiaSharp.Skottie;
using Xunit;

namespace SkiaSharp.Tests
{
	public class AnimationBuilderTest : SKTest
	{
		public static TheoryData<string> DefaultLottieFiles =>
			AnimationTest.DefaultLottieFiles;

		public static TheoryData<string> Base64Files =>
			new TheoryData<string>
			{
				"lottie-base64_dotnet-bot.json",
				"lottie-base64_women-thinking.json",
			};

		[Theory]
		[MemberData(nameof(DefaultLottieFiles))]
		public void DefaultBuilderIsTheSameAsDefaultCreate(string filename)
		{
			var path = Path.Combine(PathToImages, filename);
			using var data = SKData.Create(path);
			var directAnimation = Animation.Create(data);

			var builderAnimation = Animation.CreateBuilder().Build(data);
			Assert.NotNull(builderAnimation);
			Assert.NotEqual(IntPtr.Zero, builderAnimation.Handle);
		
			Assert.Equal(directAnimation.Duration, builderAnimation.Duration);
			Assert.Equal(directAnimation.Fps, builderAnimation.Fps);
			Assert.Equal(directAnimation.InPoint, builderAnimation.InPoint);
			Assert.Equal(directAnimation.OutPoint, builderAnimation.OutPoint);
			Assert.Equal(directAnimation.Version, builderAnimation.Version);
			Assert.Equal(directAnimation.Size, builderAnimation.Size);
		}

		[Theory]
		[MemberData(nameof(DefaultLottieFiles))]
		public void DefaultBuilderHasStats(string filename)
		{
			var path = Path.Combine(PathToImages, filename);
			using var data = SKData.Create(path);

			var builder = Animation.CreateBuilder();
			var animation = builder.Build(data);
			Assert.NotNull(animation);
		
			var stats = builder.Stats;
			Assert.True(stats.SceneParseTime >= TimeSpan.Zero);
			Assert.True(stats.JsonParseTime >= TimeSpan.Zero);
			Assert.True(stats.TotalLoadTime >= TimeSpan.Zero);
			Assert.True(stats.JsonSize > 0);
			Assert.True(stats.AnimatorCount > 0);
		}

		[Theory]
		[MemberData(nameof(Base64Files))]
		public void CanLoadBase64ImagesFromData(string filename)
		{
			var path = Path.Combine(PathToImages, filename);
			using var data = SKData.Create(path);

			var animation = Animation
				.CreateBuilder()
				.SetResourceProvider(new DataUriResourceProvider())
				.Build(data);

			Assert.NotNull(animation);
			Assert.True(animation.Duration > TimeSpan.Zero);
		}

		[Theory]
		[MemberData(nameof(Base64Files))]
		public void CanLoadBase64ImagesFromFilename(string filename)
		{
			var path = Path.Combine(PathToImages, filename);

			var animation = Animation
				.CreateBuilder()
				.SetResourceProvider(new DataUriResourceProvider())
				.Build(path);

			Assert.NotNull(animation);
			Assert.True(animation.Duration > TimeSpan.Zero);
		}

		[Theory]
		[MemberData(nameof(Base64Files))]
		public void CanRenderWithBase64(string filename)
		{
			var animation = Animation
				.CreateBuilder()
				.SetResourceProvider(new DataUriResourceProvider())
				.Build(Path.Combine(PathToImages, filename));

			using var bmp = new SKBitmap((int)animation.Size.Width, (int)animation.Size.Height);
			bmp.Erase(SKColors.Red);
			var beforePixels = bmp.Pixels;

			using var canvas = new SKCanvas(bmp);
			animation.Seek(0.1);
			animation.Render(canvas, bmp.Info.Rect);
			var afterPixels = bmp.Pixels;

			Assert.NotEqual(beforePixels, afterPixels);
		}

		[Fact]
		public void CanRenderWithAnEmbeddedFontWithoutSystemFontFallback()
		{
			using var manager = SKFontManager.CreateDefault();
			using var provider = new DataUriResourceProvider(null, manager, preDecode: false);
			var font = Convert.ToBase64String(File.ReadAllBytes(Path.Combine(PathToFonts, "ReallyBigA.ttf")));
			const string json = """
				{"v":"5.7.4","fr":10,"ip":0,"op":10,"w":128,"h":128,"assets":[],
				 "fonts":{"list":[{"fName":"fixtureFont","fFamily":"fixtureFont","fStyle":"Regular",
				                    "fPath":"data:font/ttf;base64,FONT_DATA","ascent":75}]},
				 "layers":[{"ty":5,"ind":1,"ip":0,"op":10,"st":0,
				  "ks":{"o":{"a":0,"k":100},"r":{"a":0,"k":0},"p":{"a":0,"k":[10,80,0]},
				        "a":{"a":0,"k":[0,0,0]},"s":{"a":0,"k":[100,100,100]}},
				  "t":{"d":{"k":[{"t":0,"s":{"t":"A","f":"fixtureFont","s":40,"j":0,"tr":0,"lh":48,"fc":[1,0,0]}}]},"a":[]}}]}
				""";
			using var builder = Animation.CreateBuilder().SetResourceProvider(provider);
			using var data = SKData.CreateCopy(System.Text.Encoding.UTF8.GetBytes(json.Replace("FONT_DATA", font)));
			using var animation = builder.Build(data);
			Assert.NotNull(animation);
			using var bitmap = new SKBitmap(128, 128);
			bitmap.Erase(SKColors.Transparent);
			using var canvas = new SKCanvas(bitmap);
			animation.SeekFrame(0);
			animation.Render(canvas, bitmap.Info.Rect);
			Assert.Contains(bitmap.Pixels, pixel => pixel.Red == 255 && pixel.Alpha > 0);
		}

		[Fact]
		public void WrappedResourceManagersAreNotCollectedPrematurely()
		{
			var (builder, weak) = CreateBuilder();

			CollectGarbage();

			Assert.True(weak.IsAlive);

			using var animation = builder.Build(Path.Combine(PathToImages, "lottie-base64_dotnet-bot.json"));

			builder.Dispose();
			CollectGarbage();

			Assert.False(weak.IsAlive);

			static (AnimationBuilder, WeakReference) CreateBuilder()
			{
				var provider = new DataUriResourceProvider();

				var builder = Animation
					.CreateBuilder()
					.SetResourceProvider(provider);

				return (builder, new WeakReference(provider));
			}
		}

		[Fact]
		public void BuilderCanBeDisposedBeforeAnimationIsRendered()
		{
			Animation animation;
			using (var provider = new DataUriResourceProvider())
			using (var builder = Animation.CreateBuilder().SetResourceProvider(provider))
			{
				animation = builder.Build(Path.Combine(PathToImages, "lottie-base64_dotnet-bot.json"));
			}

			using (animation)
			{
				Assert.NotNull(animation);

				using var ic = new InvalidationController();
				ic.Begin();
				animation.Seek(0.25, ic);
				ic.End();

				using var bmp = new SKBitmap(64, 64);
				bmp.Erase(SKColors.Red);
				var beforePixels = bmp.Pixels;

				using var canvas = new SKCanvas(bmp);
				animation.Render(canvas, SKRect.Create(64, 64));
				var afterPixels = bmp.Pixels;

				Assert.NotEqual(beforePixels, afterPixels);
			}
		}
	}
}
