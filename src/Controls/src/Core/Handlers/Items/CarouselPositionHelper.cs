using System;
using System.Collections.Specialized;

namespace Microsoft.Maui.Controls.Handlers.Items;

/// <summary>
/// Platform-agnostic CarouselView position rules shared by the platform handlers.
/// </summary>
internal static class CarouselPositionHelper
{
	/// <summary>
	/// Returns the position that keeps the carousel on its current item after a collection change,
	/// before <see cref="ItemsUpdatingScrollMode"/> is applied. <paramref name="count"/> is the item count
	/// after the change and <paramref name="currentItemIndex"/> is CurrentItem's index after the change,
	/// or -1 if it was removed.
	/// </summary>
	public static int GetPositionAfterCollectionChange(NotifyCollectionChangedAction action, int oldStartingIndex, int position, int currentItemIndex, int count)
	{
		if (count <= 0)
			return 0;

		if (currentItemIndex == -1)
			return action == NotifyCollectionChangedAction.Reset ? 0 : Math.Clamp(position, 0, count - 1);

		if (action == NotifyCollectionChangedAction.Add || oldStartingIndex == 0)
			return currentItemIndex;

		return position;
	}

	public static int ApplyItemsUpdatingScrollMode(int position, int count, ItemsUpdatingScrollMode scrollMode)
	{
		if (count <= 0)
			return 0;

		return scrollMode switch
		{
			ItemsUpdatingScrollMode.KeepItemsInView => 0,
			ItemsUpdatingScrollMode.KeepLastItemInView => count - 1,
			_ => position
		};
	}

	/// <summary>
	/// Returns the index in a looped (repeated) source that shows <paramref name="targetItemIndex"/>
	/// and is closest to <paramref name="currentLoopIndex"/>, or -1 if there is none.
	/// </summary>
	public static int GetNearestLoopIndex(int currentLoopIndex, int targetItemIndex, int itemCount, int loopCount)
	{
		if (currentLoopIndex < 0 || loopCount <= 0 || itemCount <= 0)
			return -1;

		var currentCycleStart = currentLoopIndex - (currentLoopIndex % itemCount);
		var bestPosition = -1;
		var bestDistance = int.MaxValue;

		for (var cycleOffset = -1; cycleOffset <= 1; cycleOffset++)
		{
			var candidate = currentCycleStart + targetItemIndex + (cycleOffset * itemCount);

			if (candidate < 0 || candidate >= loopCount)
				continue;

			var distance = Math.Abs(candidate - currentLoopIndex);
			if (distance < bestDistance)
			{
				bestPosition = candidate;
				bestDistance = distance;
			}
		}

		return bestPosition;
	}
}
