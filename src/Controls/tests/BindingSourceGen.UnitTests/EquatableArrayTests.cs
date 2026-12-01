using System;
using Microsoft.Maui.Controls.BindingSourceGen;
using Xunit;

namespace BindingSourceGen.UnitTests;

public class EquatableArrayTests
{
	[Fact]
	public void DefaultBehavesLikeEmptyForLengthSpanAndEquality()
	{
		var defaultArray = default(EquatableArray<int>);
		var emptyArray = new EquatableArray<int>([]);

		Assert.Equal(0, defaultArray.Length);
		Assert.True(defaultArray.AsSpan().IsEmpty);
		Assert.True(defaultArray.AsImmutableArray().IsDefault);
		Assert.Equal(0, defaultArray.GetHashCode());
		Assert.True(defaultArray == emptyArray);
		Assert.Throws<InvalidOperationException>(() => defaultArray.Last());
		Assert.Throws<InvalidOperationException>(() => emptyArray.Last());
	}

	[Fact]
	public void ConstructorCopiesSourceArray()
	{
		int[] source = [1, 2, 3];
		var array = new EquatableArray<int>(source);

		source[0] = 42;

		Assert.Equal(1, array[0]);
		Assert.Equal(3, array.Last());
		Assert.Equal(new EquatableArray<int>([1, 2, 3]), array);
		Assert.Equal(new EquatableArray<int>([1, 2, 3]).GetHashCode(), array.GetHashCode());
		Assert.NotEqual(new EquatableArray<int>([1, 2, 4]), array);
	}
}
