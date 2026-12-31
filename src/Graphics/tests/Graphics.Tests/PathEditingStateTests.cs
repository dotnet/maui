using Xunit;

namespace Microsoft.Maui.Graphics.Tests;

public class PathEditingStateTests
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void TruncationPreservesRemainingFigureState(bool closed)
	{
		var path = new PathF(0, 0).LineTo(10, 10);
		if (closed)
			path.Close();
		var remaining = path.OperationCount;
		path.MoveTo(20, 20).LineTo(30, 30);

		path.RemoveAllSegmentsAfter(remaining);

		Assert.Equal(remaining, path.OperationCount);
		Assert.Equal(1, path.SubPathCount);
		Assert.Equal(closed, path.IsSubPathClosed(0));
		Assert.Equal(closed, path.Closed);
		path.Close();
		Assert.True(path.IsSubPathClosed(0));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void TruncationPreservesStandaloneArc(bool closed)
	{
		var path = new PathF().AddArc(0, 0, 20, 30, 10, 120, true);
		if (closed)
			path.Close();
		var remaining = path.OperationCount;
		path.MoveTo(40, 40).LineTo(50, 50);

		path.RemoveAllSegmentsAfter(remaining);

		Assert.Equal(1, path.SubPathCount);
		Assert.Equal(closed, path.IsSubPathClosed(0));
		Assert.Equal(10, path.GetArcAngle(0));
		Assert.Equal(120, path.GetArcAngle(1));
		Assert.True(path.GetArcClockwise(0));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void RemovingLastMoveUpdatesFigureCount(bool previousFigure)
	{
		var path = new PathF();
		if (previousFigure)
			path.MoveTo(0, 0).LineTo(10, 10);
		path.MoveTo(20, 20);

		path.RemoveSegment(path.OperationCount - 1);

		Assert.Equal(previousFigure ? 1 : 0, path.SubPathCount);
		Assert.False(path.IsSubPathClosed(0));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void RemovingOnlyArcOfClosedFigureKeepsPreviousFigureClosedWhenOpened(bool previousFigure)
	{
		var path = new PathF();
		if (previousFigure)
		{
			path.MoveTo(0, 0).LineTo(10, 0).LineTo(10, 10).LineTo(0, 10);
			path.Close();
		}
		var arcIndex = path.OperationCount;
		path.AddArc(20, 20, 40, 40, 0, 90, false);
		path.Close();

		path.RemoveSegment(arcIndex);

		var figureIndex = previousFigure ? 1 : 0;
		Assert.Equal(arcIndex + 1, path.OperationCount);
		Assert.Equal(PathOperation.Close, path.GetSegmentType(arcIndex));
		Assert.Equal(figureIndex, path.SubPathCount);
		Assert.Equal(figureIndex, path.Separate().Count);
		Assert.Equal(arcIndex, path.Reverse().OperationCount);
		path.Open();

		Assert.Equal(arcIndex, path.OperationCount);
		Assert.Equal(figureIndex, path.SubPathCount);
		Assert.False(path.IsSubPathClosed(figureIndex));
		Assert.Equal(previousFigure, path.Closed);
		if (previousFigure)
		{
			Assert.Equal(PathOperation.Close, path.GetSegmentType(arcIndex - 1));
			Assert.True(path.IsSubPathClosed(0));
			Assert.Equal(new RectF(0, 0, 10, 10), path.GetBoundsByFlattening());
		}
		else
		{
			path.LineTo(50, 50);
			Assert.Equal(new[] { PathOperation.Move }, path.SegmentTypes);
			Assert.Equal(new[] { new PointF(50, 50) }, path.Points);
		}
	}

	[Theory]
	[InlineData(1)]
	[InlineData(2)]
	public void RemovingRealCloseDoesNotPromoteCloseOfDeletedArcOnlyFigure(int deletedFigures)
	{
		var path = new PathF(0, 0).LineTo(10, 0).LineTo(10, 10).LineTo(0, 10);
		var closeIndex = path.OperationCount;
		path.Close();
		for (var i = 0; i < deletedFigures; i++)
		{
			var arcIndex = path.OperationCount;
			path.AddArc(20, 20, 40, 40, 0, 90, false);
			path.Close();
			path.RemoveSegment(arcIndex);
		}

		path.RemoveSegment(closeIndex);

		Assert.False(path.Closed);
		Assert.Equal(1, path.SubPathCount);
		Assert.False(path.IsSubPathClosed(0));
		Assert.Equal(new[] { PathOperation.Move, PathOperation.Line, PathOperation.Line, PathOperation.Line }, path.SegmentTypes);
	}

	[Fact]
	public void FlatteningSkipsCloseOfDeletedArcOnlyFigure()
	{
		var path = new PathF().AddArc(20, 20, 40, 40, 0, 90, false);
		path.Close();
		path.MoveTo(0, 0).LineTo(10, 10);
		path.Close();

		path.RemoveSegment(0);

		var flattened = path.GetFlattenedPath();
		Assert.Equal(new[] { PathOperation.Move, PathOperation.Line, PathOperation.Close }, flattened.SegmentTypes);
		Assert.Equal(new[] { new PointF(0, 0), new PointF(10, 10) }, flattened.Points);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void RemovingLeadingArcKeepsRemainingFigureOpenable(bool previousFigure)
	{
		var path = new PathF();
		if (previousFigure)
		{
			path.MoveTo(0, 0).LineTo(10, 10);
			path.Close();
		}
		var arcIndex = path.OperationCount;
		path.AddArc(20, 20, 40, 60, 0, 90, false).LineTo(50, 50);
		path.Close();

		path.RemoveSegment(arcIndex);

		var figureIndex = previousFigure ? 1 : 0;
		Assert.True(path.IsSubPathClosed(figureIndex));
		path.Open();

		Assert.Equal(arcIndex + 2, path.OperationCount);
		Assert.Equal(figureIndex + 1, path.SubPathCount);
		Assert.Equal(PathOperation.Move, path.GetSegmentType(arcIndex));
		Assert.Equal(PathOperation.Line, path.GetSegmentType(arcIndex + 1));
		Assert.Equal(new PointF(30, 20), path[path.Count - 2]);
		Assert.Equal(new PointF(50, 50), path[path.Count - 1]);
		Assert.Equal(previousFigure, path.IsSubPathClosed(0));
		Assert.False(path.IsSubPathClosed(figureIndex));
		Assert.False(path.Closed);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void RemovingStandaloneArcUpdatesFigureCount(bool previousFigure)
	{
		var path = new PathF();
		if (previousFigure)
		{
			path.MoveTo(0, 0).LineTo(10, 10);
			path.Close();
		}
		path.AddArc(20, 20, 40, 40, 0, 90, false);

		path.RemoveSegment(path.OperationCount - 1);

		Assert.Equal(previousFigure ? 1 : 0, path.SubPathCount);
		Assert.Equal(previousFigure, path.IsSubPathClosed(0));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	public void RemovingCloseReopensOnlyItsFigure(int figure)
	{
		var path = new PathF(0, 0).LineTo(10, 10);
		path.Close();
		path.MoveTo(20, 20).LineTo(30, 30);
		path.Close();

		path.RemoveSegment(figure == 0 ? 2 : 5);

		Assert.Equal(2, path.SubPathCount);
		Assert.Equal(figure != 0, path.IsSubPathClosed(0));
		Assert.Equal(figure != 1, path.IsSubPathClosed(1));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void RemovingCloseJoinsFollowingArcToThePreviousFigure(bool firstFigureStartsWithArc)
	{
		var path = new PathF();
		if (firstFigureStartsWithArc)
			path.AddArc(0, 0, 10, 10, 15, 120, true);
		else
			path.MoveTo(0, 0).LineTo(10, 0).LineTo(10, 10);
		var closeIndex = path.OperationCount;
		var pointIndex = path.Count;
		path.Close();
		path.AddArc(20, 30, 40, 60, 90, 180, false);
		path.Close();
		var arcAngleIndex = firstFigureStartsWithArc ? 2 : 0;

		path.RemoveSegment(closeIndex);

		Assert.Equal(1, path.SubPathCount);
		Assert.True(path.IsSubPathClosed(0));
		Assert.Equal(PathOperation.Arc, path.GetSegmentType(closeIndex));
		Assert.Equal(PathOperation.Close, path.GetSegmentType(closeIndex + 1));
		Assert.Equal(new PointF(20, 30), path[pointIndex]);
		Assert.Equal(new PointF(40, 60), path[pointIndex + 1]);
		Assert.Equal(90, path.GetArcAngle(arcAngleIndex));
		Assert.Equal(180, path.GetArcAngle(arcAngleIndex + 1));
		Assert.False(path.GetArcClockwise(arcAngleIndex / 2));
	}

	[Fact]
	public void RemovingCloseThenArcAtSameIndexKeepsOtherArcMetadata()
	{
		var path = new PathF(0, 0).LineTo(10, 10);
		path.Close();
		path.AddArc(20, 20, 40, 40, 0, 90, false);
		path.MoveTo(60, 60).AddArc(60, 60, 80, 80, 180, 270, true);

		path.RemoveSegment(2);
		path.RemoveSegment(2);

		Assert.Equal(new[] { PathOperation.Move, PathOperation.Line, PathOperation.Move, PathOperation.Arc }, path.SegmentTypes);
		Assert.Equal(180, path.GetArcAngle(0));
		Assert.Equal(270, path.GetArcAngle(1));
		Assert.True(path.GetArcClockwise(0));
	}

	[Fact]
	public void RemovingArcFromJoinedFigureDoesNotIntroduceAnArcStartPoint()
	{
		var path = new PathF(0, 0).LineTo(10, 10);
		path.Close();
		path.AddArc(20, 20, 40, 40, 0, 90, false).LineTo(50, 50);
		path.Close();

		path.RemoveSegment(2);
		path.RemoveSegment(2);

		Assert.Equal(new[] { PathOperation.Move, PathOperation.Line, PathOperation.Line, PathOperation.Close }, path.SegmentTypes);
		Assert.Equal(new[] { new PointF(0, 0), new PointF(10, 10), new PointF(50, 50) }, path.Points);
		Assert.Equal(1, path.SubPathCount);
		Assert.True(path.IsSubPathClosed(0));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void EmptyPathCanBeOpenedAndClosed(bool truncate)
	{
		var path = new PathF();
		if (truncate)
		{
			path.MoveTo(0, 0).LineTo(10, 10);
			path.Close();
			path.RemoveAllSegmentsAfter(0);
		}

		path.Open();
		path.Close();

		Assert.Equal(0, path.OperationCount);
		Assert.Equal(0, path.SubPathCount);
		Assert.False(path.Closed);
	}
}
