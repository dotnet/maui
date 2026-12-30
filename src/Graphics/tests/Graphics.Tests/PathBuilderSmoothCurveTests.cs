using Xunit;

namespace Microsoft.Maui.Graphics.Tests
{
	public class PathBuilderSmoothCurveTests
	{
		[Theory]
		[InlineData("M0 0 Q1 1 2 2 T4 4 t1 1", 2, 3, 3, 4, 4)]
		[InlineData("M0 0 Q1 1 2 2 T4 4 t1 1", 3, 5, 5, 5, 5)]
		[InlineData("M2 3 q1 2 3 5 t4 6 5 7", 3, 11, 17, 14, 21)]
		[InlineData("M2 3 T4 5", 1, 2, 3, 4, 5)]
		[InlineData("M0 0 C1 1 2 2 3 3 T5 5", 2, 3, 3, 5, 5)]
		[InlineData("M2 3 Q3 5 6 8 Z t4 5", 3, 2, 3, 6, 8)]
		public void SmoothQuadraticUsesPreviousQuadraticOrCurrentPoint(
			string definition, int segment, float controlX, float controlY, float endX, float endY)
		{
			var path = PathBuilder.Build(definition);

			Assert.Equal(PathOperation.Quad, path.GetSegmentType(segment));
			Assert.Equal(new[] { new PointF(controlX, controlY), new PointF(endX, endY) }, path.GetPointsForSegment(segment));
		}

		[Theory]
		[InlineData("M0 0 S5 5 10 0", 1, 0, 0, 5, 5, 10, 0)]
		[InlineData("M0 0 L1 1 s4 4 9 1", 2, 1, 1, 5, 5, 10, 2)]
		[InlineData("M0 0 Q1 1 2 2 S5 5 6 6", 2, 2, 2, 5, 5, 6, 6)]
		[InlineData("M0 0 C1 1 2 2 3 3 S5 5 6 6 8 8 9 9", 2, 4, 4, 5, 5, 6, 6)]
		[InlineData("M0 0 C1 1 2 2 3 3 S5 5 6 6 8 8 9 9", 3, 7, 7, 8, 8, 9, 9)]
		public void SmoothCubicUsesPreviousCubicOrCurrentPoint(
			string definition, int segment, float firstX, float firstY, float secondX, float secondY, float endX, float endY)
		{
			var path = PathBuilder.Build(definition);

			Assert.Equal(PathOperation.Cubic, path.GetSegmentType(segment));
			Assert.Equal(new[] { new PointF(firstX, firstY), new PointF(secondX, secondY), new PointF(endX, endY) },
				path.GetPointsForSegment(segment));
		}
	}
}
