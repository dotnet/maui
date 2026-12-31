using Microsoft.Maui.Controls.BindingSourceGen;
using Xunit;

namespace BindingSourceGen.UnitTests;

public class EquatableArrayTests
{
	[Fact]
	public void ObjectEqualsComparesBoxedArrays()
	{
		object boxed = new EquatableArray<int>([1, 2, 3]);

		Assert.True(boxed.Equals(new EquatableArray<int>([1, 2, 3])));
	}
}
