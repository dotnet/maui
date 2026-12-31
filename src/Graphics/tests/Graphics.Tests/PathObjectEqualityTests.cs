using Xunit;

namespace Microsoft.Maui.Graphics.Tests;

public class PathObjectEqualityTests
{
	[Theory]
	[InlineData(null)]
	[InlineData("path")]
	[InlineData(42)]
	public void UnrelatedObjectsAreNotEqual(object other)
	{
		var path = new PathF(0, 0).LineTo(10, 20);
		Assert.False(path.Equals(other));
		Assert.False(path.Equals(other, 0.1f));
	}

	[Fact]
	public void EquivalentPathsAndToleranceStillWork()
	{
		var path = new PathF(0, 0).LineTo(10, 20);
		Assert.True(path.Equals(new PathF(path)));
		var nearby = new PathF(0, 0).LineTo(10.05f, 20);
		Assert.False(path.Equals(nearby));
		Assert.True(path.Equals(nearby, 0.1f));
	}
}
