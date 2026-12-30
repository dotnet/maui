using Xunit;

namespace Microsoft.Maui.Graphics.Tests;

public class PathReverseTests
{
	[Fact]
	public void ReversingCurvesSwapsCubicControlsAndPreservesQuadraticControl()
	{
		var path = new PathF(0, 0).QuadTo(1, 2, 3, 4).CurveTo(5, 6, 7, 8, 9, 10);
		var reversed = path.Reverse();
		Assert.Equal(new PathF(9, 10).CurveTo(7, 8, 5, 6, 3, 4).QuadTo(1, 2, 0, 0), reversed);
		Assert.Equal(path, reversed.Reverse());
	}

	[Fact]
	public void ReversingALineFollowingAnArcUsesTheArcEndpoint()
	{
		var path = new PathF().AddArc(0, 0, 20, 20, 0, 90, false).LineTo(50, 50);
		var reversed = path.Reverse();
		Assert.Equal(new PointF(50, 50), reversed.FirstPoint);
		Assert.Equal(10, reversed[1].X, 4);
		Assert.Equal(0, reversed[1].Y, 4);
		Assert.Equal(PathOperation.Arc, reversed.GetSegmentType(2));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ReversePreservesFlattenedCurveJoinedToArc(bool cubic)
	{
		var path = new PathF(32, 10);
		if (cubic)
			path.CurveTo(28, 10, 24, 10, 20, 10);
		else
			path.QuadTo(26, 10, 20, 10);
		path.AddArc(0, 0, 20, 20, 0, 90, false);

		var bounds = path.GetBoundsByFlattening();
		var reversedBounds = path.Reverse().GetBoundsByFlattening();
		Assert.Equal(10, reversedBounds.Bottom, 4);
		AssertPointsNear(new PointF(bounds.Left, bounds.Top), new PointF(reversedBounds.Left, reversedBounds.Top));
		AssertPointsNear(new PointF(bounds.Right, bounds.Bottom), new PointF(reversedBounds.Right, reversedBounds.Bottom));
	}

	[Fact]
	public void ReversingTwicePreservesExplicitMoveAtArcStart()
	{
		var path = new PathF(20, 10).AddArc(0, 0, 20, 20, 0, 90, false);
		Assert.Equal(path, path.Reverse().Reverse());
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ReversePreservesConnectionFromMoveToArc(bool closed)
	{
		var path = new PathF(10, 10).AddArc(10, 10, 100, 100, 0, 180, true);
		if (closed)
			path.Close();

		var reversed = path.Reverse();
		Assert.Equal(closed
			? new[] { PathOperation.Arc, PathOperation.Line, PathOperation.Close }
			: new[] { PathOperation.Arc, PathOperation.Line }, reversed.SegmentTypes);
		Assert.Equal(new PointF(10, 10), reversed.LastPoint);
		Assert.Equal(closed, reversed.Closed);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ReversedArcKeepsBoundsAndReversesDirection(bool closed)
	{
		var path = new PathF().AddArc(2, 4, 12, 24, 10, 120, true);
		if (closed)
			path.Close();
		var reversed = path.Reverse();
		Assert.Equal(1, reversed.SubPathCount);
		Assert.Equal(closed, reversed.IsSubPathClosed(0));
		Assert.Equal(path[0], reversed[0]);
		Assert.Equal(path[1], reversed[1]);
		Assert.Equal(120, reversed.GetArcAngle(0));
		Assert.Equal(10, reversed.GetArcAngle(1));
		Assert.False(reversed.GetArcClockwise(0));
		Assert.Equal(path, reversed.Reverse());
	}

	[Theory]
	[InlineData(10, 120, true, 245)]
	[InlineData(120, 10, false, 245)]
	[InlineData(10, -100, true, -45)]
	[InlineData(0, 360, false, 180)]
	[InlineData(0, 360, true, -180)]
	public void ReversedArcFlattensAlongTheSameSweep(float start, float end, bool clockwise, float midpoint)
	{
		var path = new PathF().AddArc(2, 4, 12, 24, start, end, clockwise);
		var reversed = path.Reverse();
		var flattened = path.GetFlattenedPath();
		var flattenedReversed = reversed.GetFlattenedPath();

		var startPoint = GeometryUtil.EllipseAngleToPoint(2, 4, 10, 20, -start);
		var endPoint = GeometryUtil.EllipseAngleToPoint(2, 4, 10, 20, -end);
		var midpointOnArc = GeometryUtil.EllipseAngleToPoint(2, 4, 10, 20, -midpoint);
		AssertPointsNear(startPoint, flattened.FirstPoint);
		AssertPointsNear(endPoint, flattened.LastPoint);
		AssertPointsNear(endPoint, flattenedReversed.FirstPoint);
		AssertPointsNear(startPoint, flattenedReversed.LastPoint);
		AssertPointsNear(midpointOnArc, flattened[flattened.Count / 2]);
		AssertPointsNear(midpointOnArc, flattenedReversed[flattenedReversed.Count / 2]);

		var bounds = path.GetBoundsByFlattening();
		var reversedBounds = reversed.GetBoundsByFlattening();
		AssertPointsNear(new PointF(bounds.Left, bounds.Top), new PointF(reversedBounds.Left, reversedBounds.Top));
		AssertPointsNear(new PointF(bounds.Right, bounds.Bottom), new PointF(reversedBounds.Right, reversedBounds.Bottom));
	}

	static void AssertPointsNear(PointF expected, PointF actual)
	{
		Assert.Equal(expected.X, actual.X, tolerance: 0.01f);
		Assert.Equal(expected.Y, actual.Y, tolerance: 0.01f);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ReverseKeepsEachFigureSeparate(bool closed)
	{
		var first = new PathF(1, 2).LineTo(3, 4);
		if (closed)
			first.Close();
		first.MoveTo(5, 6).LineTo(7, 8);
		var parts = first.Reverse().Separate();
		Assert.Equal(2, parts.Count);
		Assert.Equal(new PointF(7, 8), parts[0].FirstPoint);
		Assert.Equal(new PointF(5, 6), parts[0].LastPoint);
		Assert.False(parts[0].Closed);
		Assert.Equal(new PointF(3, 4), parts[1].FirstPoint);
		Assert.Equal(new PointF(1, 2), parts[1].LastPoint);
		Assert.Equal(closed, parts[1].Closed);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ReverseKeepsClosedStandaloneArcSeparateFromOpenFigure(bool openFigureIsArc)
	{
		var path = new PathF().AddArc(0, 0, 20, 20, 0, 90, false);
		path.Close();
		if (openFigureIsArc)
			path.AddArc(30, 30, 50, 50, 0, 90, false);
		else
			path.MoveTo(30, 30).LineTo(40, 40);

		var reversed = path.Reverse();
		Assert.Equal(2, reversed.SubPathCount);
		var parts = reversed.Separate();
		Assert.Equal(2, parts.Count);
		Assert.False(parts[0].Closed);
		Assert.Equal(openFigureIsArc
			? new[] { PathOperation.Arc }
			: new[] { PathOperation.Move, PathOperation.Line }, parts[0].SegmentTypes);
		Assert.True(parts[1].Closed);
		Assert.Equal(10, parts[1].FirstPoint.X, 4);
		Assert.Equal(0, parts[1].FirstPoint.Y, 4);
		Assert.Equal(PathOperation.Arc, parts[1].GetSegmentType(1));
	}

	[Fact]
	public void FlatteningReversedClosedFiguresKeepsStandaloneArcSeparate()
	{
		var path = new PathF().AddArc(0, 0, 20, 20, 0, 90, false);
		path.Close();
		path.AppendRectangle(30, 30, 20, 20);

		var parts = path.Reverse().GetFlattenedPath(includeSubPaths: true).Separate();
		Assert.Equal(2, parts.Count);
		Assert.True(parts[0].Closed);
		Assert.True(parts[1].Closed);
		AssertPointsNear(new PointF(10, 0), parts[1].FirstPoint);
		AssertPointsNear(new PointF(20, 10), parts[1].LastPoint);
	}
}
