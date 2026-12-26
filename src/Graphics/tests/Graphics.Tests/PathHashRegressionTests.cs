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
	}
}
