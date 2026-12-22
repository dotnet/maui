using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Maui.Graphics;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{

	public class BoxViewUnitTests : BaseTestFixture
	{
		[Fact]
		public void TestConstructor()
		{
			var box = new BoxView
			{
				Color = new Color(0.2f, 0.3f, 0.4f),
				WidthRequest = 20,
				HeightRequest = 30,
				IsPlatformEnabled = true,
			};

			Assert.Equal(new Color(0.2f, 0.3f, 0.4f), box.Color);
			var request = box.Measure(double.PositiveInfinity, double.PositiveInfinity, MeasureFlags.None).Request;
			Assert.Equal(20, request.Width);
			Assert.Equal(30, request.Height);
		}

		[Fact]
		public void DefaultSize()
		{
			var box = new BoxView
			{
				IsPlatformEnabled = true,
			};

			var request = box.Measure(double.PositiveInfinity, double.PositiveInfinity, MeasureFlags.None).Request;
			Assert.Equal(40, request.Width);
			Assert.Equal(40, request.Height);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void RepeatedFillReadsDoNotAllocate(bool useBrush)
		{
			var box = new BoxView { Color = Colors.Blue };
			if (useBrush)
				box.Fill = new SolidColorBrush(Colors.Red);

			IShapeView shape = box;
			var paint = shape.Fill;
			long before = GC.GetAllocatedBytesForCurrentThread();
			for (int i = 0; i < 100; i++)
				paint = shape.Fill;
			long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

			GC.KeepAlive(box);
			Assert.Equal(0, allocated);
			Assert.Same(useBrush ? Colors.Red : Colors.Blue, Assert.IsType<SolidPaint>(paint).Color);
		}

		[Fact]
		public void FillPaintTracksBrushAndColorChanges()
		{
			var brush = new SolidColorBrush(Colors.Red);
			var box = new BoxView { Color = Colors.Blue, Fill = brush };
			IShapeView shape = box;
			var originalBrushPaint = Assert.IsType<SolidPaint>(shape.Fill);

			brush.Color = Colors.Green;
			Assert.Same(Colors.Green, Assert.IsType<SolidPaint>(shape.Fill).Color);
			Assert.Same(Colors.Red, originalBrushPaint.Color);

			box.Fill = null;
			var originalColorPaint = Assert.IsType<SolidPaint>(shape.Fill);
			Assert.Same(Colors.Blue, originalColorPaint.Color);
			box.Color = Colors.Purple;
			Assert.Same(Colors.Purple, Assert.IsType<SolidPaint>(shape.Fill).Color);
			Assert.Same(Colors.Blue, originalColorPaint.Color);

			box.Color = null;
			Assert.Null(shape.Fill);
		}

		[Fact]
		public void PathWithoutCornerRadiusIsRectangle()
		{
			var path = ((IShape)new BoxView()).PathForBounds(new Rect(0, 0, 20, 10));

			Assert.Equal(
				new[] { PathOperation.Move, PathOperation.Line, PathOperation.Line, PathOperation.Line, PathOperation.Close },
				path.SegmentTypes);
			Assert.Equal(
				new[] { new PointF(0, 0), new PointF(20, 0), new PointF(20, 10), new PointF(0, 10) },
				path.Points);
		}

		[Fact]
		public void PathWithOneRoundedCornerIsRounded()
		{
			var path = ((IShape)new BoxView { CornerRadius = new CornerRadius(0, 0, 0, 2) }).PathForBounds(new Rect(0, 0, 20, 10));

			Assert.Contains(PathOperation.Cubic, path.SegmentTypes);
		}

		[Fact]
		public void ReusablePathIsKeptUntilBoundsOrCornerRadiusChange()
		{
			var box = new BoxView();
			var shape = (IShapeWithReusablePath)box;
			var bounds = new Rect(0, 0, 20, 10);

			var path = shape.GetReusablePathForBounds(bounds);

			Assert.Same(path, shape.GetReusablePathForBounds(bounds));
			Assert.NotSame(path, ((IShape)box).PathForBounds(bounds));

			var resizedPath = shape.GetReusablePathForBounds(new Rect(0, 0, 20, 12));
			Assert.NotSame(path, resizedPath);
			Assert.Equal(new PointF(20, 12), resizedPath[2]);

			box.CornerRadius = 4;
			var roundedPath = shape.GetReusablePathForBounds(new Rect(0, 0, 20, 12));
			Assert.NotSame(resizedPath, roundedPath);
			Assert.Contains(PathOperation.Cubic, roundedPath.SegmentTypes);
		}

		[Fact]
		public void ReusablePathOfSubclassUsesItsPathForBounds()
		{
			var box = new EllipseBoxView();

			var path = ((IShapeWithReusablePath)box).GetReusablePathForBounds(new Rect(0, 0, 20, 10));

			Assert.Same(box.LastPath, path);
		}

		class EllipseBoxView : BoxView, IShape
		{
			public PathF LastPath { get; private set; }

			PathF IShape.PathForBounds(Rect bounds)
			{
				LastPath = new PathF();
				LastPath.AppendEllipse(bounds);
				return LastPath;
			}
		}
	}
}
