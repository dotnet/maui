using System;
using System.Globalization;
using System.Text;
using Xunit;

namespace Microsoft.Maui.Graphics.Tests
{
	public class PathBuilderTests
	{
		[Theory]
		[InlineData("M0,0 L10,10 Z", "M(0,0) L(10,10) Z closed")]
		[InlineData("M 10 20 L 30 40", "M(10,20) L(30,40)")]
		[InlineData("M0 0L10 0L10 10z", "M(0,0) L(10,0) L(10,10) Z closed")]
		[InlineData("M1-2L-3-4", "M(1,-2) L(-3,-4)")]
		[InlineData("M1.5.5 3", "M(1.5,3)")]
		[InlineData("M0,0L.5.5 1", "M(0,0) L(0.5,1)")]
		[InlineData("M1-.5", "M(1,-0.5)")]
		[InlineData("M0 0 L1e-2-3", "M(0,0) L(0.01,-3)")]
		[InlineData("M 0 0 L 1e-5 2.5E-3", "M(0,0) L(1E-05,0.0025)")]
		[InlineData("M0 0 L1E-2,3e-1", "M(0,0) L(0.01,0.3)")]
		[InlineData("M0 0 L1 1 2 2 3 3", "M(0,0) L(1,1) L(2,2) L(3,3)")]
		[InlineData("M0 0 1 1 2 2", "M(0,0) M(1,1) M(2,2) Z closed")]
		[InlineData("m1 1 2 2 l3 3 4 4", "M(1,1) M(3,3) L(6,6) L(10,10) Z closed")]
		[InlineData("M0 0 H10 V10 h-5 v-5 Z", "M(0,0) L(10,0) L(10,10) L(5,10) L(5,5) Z closed")]
		[InlineData("M0 0 C1 1 2 2 3 3 S5 5 6 6", "M(0,0) C(1,1)(2,2)(3,3) C(4,4)(5,5)(6,6)")]
		[InlineData("M0 0 c1 1 2 2 3 3 s5 5 6 6", "M(0,0) C(1,1)(2,2)(3,3) C(4,4)(8,8)(9,9)")]
		[InlineData("M0 0 C1 1 2 2 3 3 4 4 5 5 6 6", "M(0,0) C(1,1)(2,2)(3,3) C(4,4)(5,5)(6,6)")]
		[InlineData("M0 0 Q1 1 2 2 T4 4 t1 1", "M(0,0) Q(1,1)(2,2) Q(2,2)(4,4) Q(4,4)(5,5)")]
		[InlineData("M0 0 q1 1 2 2 3 3 4 4", "M(0,0) Q(1,1)(2,2) Q(5,5)(6,6)")]
		[InlineData("M0 0 C1 1 2 2 Z", "M(0,0) Q(1,1)(2,2) Z closed")]
		[InlineData("\tM0\r\n0\nL 5,5", "M(0,0) L(5,5)")]
		[InlineData("M-Infinity 0 L Infinity,5", "M(-0,0) L(0,5)")]
		[InlineData("M5% 6#", "M(5,6)")]
		[InlineData("M0 0 L10 0 L0 0 M5 5 L6 6", "M(0,0) L(10,0) L(0,0) M(5,5) L(6,6) Z closed")]
		[InlineData("M0 0 L10 0 L10 10 Z M20 20 l5 5 z", "M(0,0) L(10,0) L(10,10) Z M(20,20) L(25,25) Z closed")]
		[InlineData("M 1,2 ,3,4", "M(1,2) M(3,4) Z closed")]
		[InlineData("M0-0.5-.5-1e-1", "M(0,-0.5) M(-0.5,-0.1) Z closed")]
		public void BuildsExpectedPath(string definition, string expected)
		{
			Assert.Equal(expected, Describe(PathBuilder.Build(definition)));
		}

		[Fact]
		public void ArcFlagsAreParsedAsSeparateTokens()
		{
			// "0011" is a single token, so it is read as a false large-arc flag and the following
			// values are consumed as the sweep flag and end point.
			var expected = Describe(PathBuilder.Build("M0 0 A10 10 0 0 0 5 6"));
			Assert.Equal(expected, Describe(PathBuilder.Build("M0 0 A10 10 0 0011 5 5 6")));

			Assert.Equal(
				Describe(PathBuilder.Build("M0 0 A 10 10 0 1 0 20 20")),
				Describe(PathBuilder.Build("M0 0 a10,10 0 1,0 20,20")));
		}

		[Theory]
		[InlineData(null)]
		[InlineData("")]
		public void NullOrEmptyDefinitionReturnsEmptyPath(string definition)
		{
			var path = PathBuilder.Build(definition);
			Assert.NotNull(path);
			Assert.Equal(0, path.OperationCount);
		}

		[Fact]
		public void BuilderCanBeReused()
		{
			var builder = new PathBuilder();
			var first = Describe(builder.BuildPath("M0 0 L10 10 Z"));
			var second = Describe(builder.BuildPath("M0 0 L10 10 Z"));
			Assert.Equal(first, second);
		}

		[Theory]
		[InlineData("5", 5f)]
		[InlineData("-3.5", -3.5f)]
		[InlineData("1e-5", 1e-5f)]
		[InlineData("5.96.88", 5.96f)]
		[InlineData(".5.5", 0.5f)]
		[InlineData("12px", 12f)]
		[InlineData("1,5", 15f)]
		public void ParseFloatHandlesMalformedNumbers(string value, float expected)
		{
			Assert.Equal(expected, PathBuilder.ParseFloat(value));
		}

		[Theory]
		[InlineData("abc")]
		[InlineData("-")]
		public void ParseFloatThrowsForInvalidNumbers(string value)
		{
			Assert.ThrowsAny<Exception>(() => PathBuilder.ParseFloat(value));
		}

		internal static string Describe(PathF path)
		{
			if (path is null)
				return "null";

			var sb = new StringBuilder();
			for (int i = 0; i < path.OperationCount; i++)
			{
				if (i > 0)
					sb.Append(' ');

				sb.Append(path.GetSegmentType(i) switch
				{
					PathOperation.Move => 'M',
					PathOperation.Line => 'L',
					PathOperation.Quad => 'Q',
					PathOperation.Cubic => 'C',
					PathOperation.Arc => 'A',
					_ => 'Z',
				});

				foreach (var point in path.GetPointsForSegment(i))
					sb.Append(CultureInfo.InvariantCulture, $"({point.X},{point.Y})");
			}

			if (path.Closed)
				sb.Append(" closed");

			return sb.ToString();
		}
	}
}
