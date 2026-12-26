using Xunit;

namespace Microsoft.Maui.Graphics.Tests
{
	public class PathHashRegressionTests
	{
		[Fact]
		public void EqualPathsCanBeUsedAsDictionaryKeys()
		{
			var path = new PathF(0, 0);
			path.LineTo(1, 2);
			path.AddArc(0, 0, 10, 10, 0, 90, true);
			var copy = new PathF(path);
			Assert.Equal(path, copy);
			Assert.Equal(path.GetHashCode(), copy.GetHashCode());
			var paths = new System.Collections.Generic.HashSet<PathF> { path };
			Assert.False(paths.Add(copy));
		}

		[Fact]
		public void RemovingMoveBeforeArcPreservesHashLookup()
		{
			var path = new PathF(0, 0).AddArc(0, 0, 10, 10, 0, 0, false);

			path.RemoveSegment(0);

			var expected = new PathF(10, 10);
			Assert.True(path.Equals(expected));
			Assert.True(expected.Equals(path));
			var paths = new System.Collections.Generic.HashSet<PathF> { path };
			Assert.Contains(expected, paths);
		}

		[Fact]
		public void RemovingMoveBeforeArcPreservesOtherArcs()
		{
			var expected = new PathF().AddArc(0, 0, 10, 10, 15, 75, true);
			expected.Close();
			var path = new PathF(expected);
			var moveIndex = path.OperationCount;
			path.MoveTo(20, 20).AddArc(20, 20, 30, 30, 30, 90, true);
			path.AddArc(30, 30, 40, 40, 45, 135, false);
			expected.MoveTo(30, 30).AddArc(30, 30, 40, 40, 45, 135, false);

			path.RemoveSegment(moveIndex);

			Assert.Equal(expected, path);
		}
	}
}
