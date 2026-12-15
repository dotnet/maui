using System.Collections.Specialized;
using Microsoft.Maui.Controls.Handlers.Items;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests;

public class CarouselPositionHelperTests
{
	[Theory]
	[InlineData(NotifyCollectionChangedAction.Add, -1, 2, 3, 6, 3)] // item inserted before the current one
	[InlineData(NotifyCollectionChangedAction.Remove, 0, 2, 1, 4, 1)] // first item removed
	[InlineData(NotifyCollectionChangedAction.Remove, 3, 3, -1, 3, 2)] // current (last) item removed
	[InlineData(NotifyCollectionChangedAction.Remove, 1, 1, -1, 3, 1)] // current (middle) item removed
	[InlineData(NotifyCollectionChangedAction.Reset, -1, 2, -1, 1, 0)]
	[InlineData(NotifyCollectionChangedAction.Remove, 0, 0, -1, 0, 0)] // collection emptied
	public void PositionAfterCollectionChange(NotifyCollectionChangedAction action, int oldStartingIndex, int position, int currentItemIndex, int count, int expected)
	{
		Assert.Equal(expected, CarouselPositionHelper.GetPositionAfterCollectionChange(action, oldStartingIndex, position, currentItemIndex, count));
	}

	[Theory]
	[InlineData(10, 3, 4, 100, 11)] // next copy forward
	[InlineData(10, 0, 4, 100, 8)] // nearest copy backward
	[InlineData(1, 3, 4, 8, 3)] // no copy before the start
	[InlineData(7, 0, 4, 8, 4)] // no copy after the end
	[InlineData(-1, 0, 4, 8, -1)]
	public void NearestLoopIndex(int current, int target, int itemCount, int loopCount, int expected)
	{
		Assert.Equal(expected, CarouselPositionHelper.GetNearestLoopIndex(current, target, itemCount, loopCount));
	}
}
