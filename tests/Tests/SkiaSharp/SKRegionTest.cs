using System;
using System.Runtime.CompilerServices;
using Xunit;

namespace SkiaSharp.Tests
{
	public class SKRegionTest : SKTest
	{
		[Fact]
		[Trait(Traits.Category.Key, Traits.Category.Values.Smoke)]
		public void EmptyRegionIsEmpty()
		{
			using var region = new SKRegion();

			Assert.True(region.IsEmpty);
			Assert.False(region.IsRect);
			Assert.False(region.IsComplex);
		}

		[Fact]
		public void RectRegionIsRect()
		{
			using var region = new SKRegion(SKRectI.Create(10, 10, 100, 100));

			Assert.False(region.IsEmpty);
			Assert.True(region.IsRect);
			Assert.False(region.IsComplex);
		}

		[Fact]
		public void TwoRectRegionIsComplex()
		{
			using var region = new SKRegion(SKRectI.Create(10, 10, 100, 100));
			region.Op(SKRectI.Create(50, 50, 100, 100), SKRegionOperation.Union);

			Assert.False(region.IsEmpty);
			Assert.False(region.IsRect);
			Assert.True(region.IsComplex);
		}

		[Fact]
		public void QuickContainsIsCorrect()
		{
			using var region = new SKRegion(SKRectI.Create(10, 10, 100, 100));

			Assert.False(region.QuickContains(SKRectI.Create(50, 50, 100, 100)));
			Assert.True(region.QuickContains(SKRectI.Create(20, 20, 50, 50)));
			Assert.False(region.QuickContains(SKRectI.Create(200, 20, 50, 50)));
		}

		[Fact]
		public void QuickRejectIsCorrect()
		{
			using var region = new SKRegion(SKRectI.Create(10, 10, 100, 100));

			Assert.False(region.QuickReject(SKRectI.Create(50, 50, 100, 100)));
			Assert.False(region.QuickReject(SKRectI.Create(20, 20, 50, 50)));
			Assert.True(region.QuickReject(SKRectI.Create(200, 20, 50, 50)));
		}

		[Fact]
		public void GetBoundaryPathReturnsNotNullPath()
		{
			using var region = new SKRegion(SKRectI.Create(10, 10, 100, 100));
			region.Op(SKRectI.Create(50, 50, 100, 100), SKRegionOperation.Union);

			using var path = region.GetBoundaryPath();

			Assert.NotNull(path);
		}

		[Fact]
		public void FromPathWithoutClipDoesNotCreateEmptyRegion()
		{
			using var builder = new SKPathBuilder();
			builder.AddRect(SKRect.Create(10, 20, 30, 40));
			using var path = builder.Detach();

			using var region = new SKRegion(path);

			Assert.False(region.IsEmpty);
			Assert.NotEqual(SKRectI.Empty, region.Bounds);
			Assert.Equal(SKRectI.Truncate(path.Bounds), region.Bounds);
		}

		[Fact]
		public void SetPathWithoutClipDoesNotCreateEmptyRegion()
		{
			using var builder = new SKPathBuilder();
			builder.AddRect(SKRect.Create(10, 20, 30, 40));
			using var path = builder.Detach();

			using var region = new SKRegion();
			var isNonEmpty = region.SetPath(path);

			Assert.True(isNonEmpty);
			Assert.Equal(SKRectI.Truncate(path.Bounds), region.Bounds);
		}

		[Fact]
		public void SetPathWithEmptyClipDoesCreatesEmptyRegion()
		{
			using var builder = new SKPathBuilder();
			builder.AddRect(SKRect.Create(10, 20, 30, 40));
			using var path = builder.Detach();

			using var region = new SKRegion();
			var isNonEmpty = region.SetPath(path, new SKRegion());

			Assert.True(region.IsEmpty);
			Assert.False(isNonEmpty);
			Assert.Equal(SKRectI.Empty, region.Bounds);
		}

		[Fact]
		public void SetPathWithClipDoesCreatesCorrectRegion()
		{
			var clipRect = new SKRectI(25, 25, 50, 50);
			using var clip = new SKRegion();
			clip.SetRect(clipRect);

			var rect = new SKRectI(10, 20, 30, 40);
			using var builder = new SKPathBuilder();
			builder.AddRect(rect);
			using var path = builder.Detach();

			using var region = new SKRegion();
			var isNonEmpty = region.SetPath(path, clip);

			Assert.True(isNonEmpty);
			Assert.Equal(SKRectI.Intersect(clipRect, rect), region.Bounds);
		}

		[Fact]
		public void EmptyRegionDoesNotIntersectsWithRectI()
		{
			using var region = new SKRegion();

			var rect = new SKRectI(10, 20, 30, 40);

			Assert.False(region.Intersects(rect));
		}

		// This was added for https://github.com/dotnet/SkiaSharp/issues/770
		[Fact]
		public void RegionIntersectsWithRectI()
		{
			using var region = new SKRegion();
			region.SetRect(new SKRectI(25, 25, 50, 50));

			var rect = new SKRectI(10, 20, 30, 40);

			Assert.True(region.Intersects(rect));
		}

		[Fact]
		public void ContainsReturnsFalseIfItDoesNotContain()
		{
			using var region = new SKRegion(new SKRectI(30, 30, 40, 40));
			using var region2 = new SKRegion(new SKRectI(25, 25, 50, 50));

			Assert.False(region.Contains(region2));
		}

		[Fact]
		public void ContainsReturnsTrueIfItDoesContain()
		{
			using var region = new SKRegion(new SKRectI(25, 25, 50, 50));
			using var region2 = new SKRegion(new SKRectI(30, 30, 40, 40));

			Assert.True(region.Contains(region2));
		}

		[Fact]
		public void ContainsReturnsFalseIfItDoesNotContainPoint()
		{
			using var region = new SKRegion(new SKRectI(30, 30, 40, 40));

			Assert.False(region.Contains(60, 60));
		}

		[Fact]
		public void ContainsReturnsTrueIfItDoesContainPoint()
		{
			using var region = new SKRegion(new SKRectI(25, 25, 50, 50));

			Assert.True(region.Contains(40, 40));
		}

		[Fact]
		public void QuickContainsReturnsTrueIfItDoesContain()
		{
			using var region = new SKRegion(new SKRectI(25, 25, 50, 50));

			Assert.True(region.QuickContains(new SKRectI(30, 30, 40, 40)));
		}

		[Fact]
		public void RectIteratorHasCorrectRectsForEmpty()
		{
			using var region = new SKRegion();

			using var iterator = region.CreateRectIterator();

			Assert.False(iterator.Next(out var rect));
			Assert.Equal(SKRect.Empty, rect);

			Assert.False(iterator.Next(out rect));
			Assert.Equal(SKRect.Empty, rect);
		}

		[Fact]
		public void RectIteratorHasCorrectRects()
		{
			var rectA = SKRectI.Create(10, 10, 100, 100);
			var rectB = SKRectI.Create(50, 50, 100, 100);

			using var region = new SKRegion(rectA);
			region.Op(rectB, SKRegionOperation.Union);

			using var iterator = region.CreateRectIterator();

			Assert.True(iterator.Next(out var rect));
			Assert.Equal(SKRectI.Create(10, 10, 100, 40), rect);

			Assert.True(iterator.Next(out rect));
			Assert.Equal(SKRectI.Create(10, 50, 140, 60), rect);

			Assert.True(iterator.Next(out rect));
			Assert.Equal(SKRectI.Create(50, 110, 100, 40), rect);

			Assert.False(iterator.Next(out rect));
			Assert.Equal(SKRect.Empty, rect);

			Assert.False(iterator.Next(out rect));
			Assert.Equal(SKRect.Empty, rect);
		}

		[Fact]
		public void ClipIteratorHasCorrectRects()
		{
			var rectA = SKRectI.Create(10, 10, 100, 100);
			var rectB = SKRectI.Create(50, 50, 100, 100);

			using var region = new SKRegion(rectA);
			region.Op(rectB, SKRegionOperation.Union);

			using var iterator = region.CreateClipIterator(SKRectI.Create(5, 5, 65, 65));

			Assert.True(iterator.Next(out var rect));
			Assert.Equal(SKRectI.Create(10, 10, 100, 40), rect);

			Assert.True(iterator.Next(out rect));
			Assert.Equal(SKRectI.Create(10, 50, 140, 60), rect);

			Assert.False(iterator.Next(out rect));
			Assert.Equal(SKRect.Empty, rect);

			Assert.False(iterator.Next(out rect));
			Assert.Equal(SKRect.Empty, rect);
		}

		[Fact]
		public void SpanIteratorHasCorrectIntercepts()
		{
			var rectA = SKRectI.Create(10, 10, 100, 100);
			var rectB = SKRectI.Create(50, 50, 100, 100);

			using var region = new SKRegion(rectA);
			region.Op(rectB, SKRegionOperation.Union);

			using var iterator = region.CreateSpanIterator(30, 5, 200);

			Assert.True(iterator.Next(out var left, out var right));
			Assert.Equal(10, left);
			Assert.Equal(110, right);

			Assert.False(iterator.Next(out left, out right));
			Assert.Equal(0, left);
			Assert.Equal(0, right);

			Assert.False(iterator.Next(out left, out right));
			Assert.Equal(0, left);
			Assert.Equal(0, right);
		}

		// Regression test for the SKRegion.SpanIterator native use-after-free.
		//
		// The native SkRegion::Spanerator keeps a raw pointer into the region's run data, so
		// the managed SpanIterator must root its SKRegion for the iterator's whole lifetime -
		// exactly like the sibling RectIterator and ClipIterator already do. If it does not,
		// the region can be finalized while the iterator is still alive, freeing the native
		// runs the spanerator still points at -> use-after-free.
		[Fact]
		public void SpanIteratorKeepsItsRegionAlive()
		{
			var iterator = CreateDoomedSpanIterator(out var weakRegion);

			// Finalize anything unrooted. Without the fix the region has no root once the
			// helper returns, so it is collected here even though the iterator lives on.
			CollectGarbage();

			// The live iterator must keep its source region rooted (as its siblings do).
			Assert.True(weakRegion.IsAlive, "The SKRegion was collected while its SpanIterator was still alive.");

			// The iterator must also still be usable: reading it must not touch freed memory.
			Assert.True(iterator.Next(out var left, out var right));
			Assert.Equal(10, left);
			Assert.Equal(110, right);

			iterator.Dispose();
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		private static SKRegion.SpanIterator CreateDoomedSpanIterator(out WeakReference weakRegion)
		{
			// A two-rect (complex) region so the native spanerator points into real run data.
			var region = new SKRegion(SKRectI.Create(10, 10, 100, 100));
			region.Op(SKRectI.Create(50, 50, 100, 100), SKRegionOperation.Union);

			weakRegion = new WeakReference(region);

			// Only the returned iterator can keep `region` alive from here on.
			return region.CreateSpanIterator(30, 5, 200);
		}
	}
}
