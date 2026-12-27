using System.Reflection;
using Xunit;

namespace Microsoft.Maui.Graphics.Tests
{
	public class PathFArcTests
	{
		[Fact]
		public void PathWithoutArcsDoesNotCreateArcLists()
		{
			using var path = new PathF(0, 0);
			path.LineTo(10, 0).CurveTo(10, 10, 5, 10, 0, 10).Close();
			using var copy = new PathF(path);
			using var reversed = path.Reverse();

			foreach (var p in new[] { path, copy, reversed })
			{
				Assert.Null(GetField(p, "_arcAngles"));
				Assert.Null(GetField(p, "_arcClockwise"));
			}

			Assert.Equal(0, path.GetArcAngle(0));
			Assert.False(path.GetArcClockwise(0));
			path.SetArcAngle(0, 1);
			path.SetArcClockwise(0, true);
			Assert.Equal(0, path.GetArcAngle(0));
		}

		[Fact]
		public void ArcDataIsPreservedByCopyAndReverse()
		{
			using var path = new PathF(0, 0);
			path.AddArc(0, 0, 10, 10, 0, 90, true);
			path.AddArc(0, 0, 20, 20, 45, 180, false);

			using var copy = new PathF(path);
			Assert.True(path.Equals(copy));
			Assert.Equal(90, copy.GetArcAngle(1));
			Assert.False(copy.GetArcClockwise(1));

			copy.SetArcAngle(0, 30);
			Assert.Equal(0, path.GetArcAngle(0));

			using var reversed = path.Reverse();
			Assert.Equal(180, reversed.GetArcAngle(0));
			Assert.Equal(45, reversed.GetArcAngle(1));
			Assert.False(reversed.GetArcClockwise(0));
			Assert.True(reversed.GetArcClockwise(1));
		}

		[Fact]
		public void HashCodeDoesNotChangeWhenFirstArcIsAdded()
		{
			using var path = new PathF(0, 0);
			var hashCode = path.GetHashCode();

			path.AddArc(0, 0, 10, 10, 0, 90, true);

			Assert.Equal(hashCode, path.GetHashCode());
		}

		[Fact]
		public void RemovingSegmentsFromPathWithoutArcsSucceeds()
		{
			using var path = new PathF(0, 0);
			path.LineTo(10, 0).LineTo(10, 10).MoveTo(20, 20).LineTo(30, 30);

			path.RemoveAllSegmentsAfter(1);
			path.RemoveSegment(1);

			Assert.Equal(1, path.OperationCount);
		}

		static object GetField(PathF path, string name) =>
			typeof(PathF).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(path);
	}
}
