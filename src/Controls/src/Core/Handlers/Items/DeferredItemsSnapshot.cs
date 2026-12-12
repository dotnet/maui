using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;

namespace Microsoft.Maui.Controls.Handlers.Items;

internal static class DeferredItemsSnapshot
{
	internal static bool TryUpdate(List<object> items, IEnumerable source, NotifyCollectionChangedEventArgs change)
	{
		if (change.Action == NotifyCollectionChangedAction.Reset)
			return false;

		var oldCount = change.OldItems?.Count ?? 0;
		var newCount = change.NewItems?.Count ?? 0;
		var oldStart = change.OldStartingIndex;
		var newStart = change.NewStartingIndex;
		var survivorCount = items.Count - oldCount;
		if (survivorCount < 0 ||
			(oldCount > 0 && (uint)oldStart > (uint)survivorCount) ||
			(newCount > 0 && (uint)newStart > (uint)survivorCount))
			return false;

		if (newCount == 0)
		{
			if (oldCount > 0)
				items.RemoveRange(oldStart, oldCount);
			return true;
		}

		var inserted = new object[newCount];
		if (change.Action == NotifyCollectionChangedAction.Move)
		{
			items.CopyTo(oldStart, inserted, 0, newCount);
		}
		else if (!TryReadRange(source, newStart, inserted))
		{
			return false;
		}

		if (change.Action == NotifyCollectionChangedAction.Replace && oldStart == newStart && oldCount == newCount)
		{
			for (var i = 0; i < inserted.Length; i++)
				items[newStart + i] = inserted[i];
			return true;
		}

		if (oldCount > 0)
			items.RemoveRange(oldStart, oldCount);
		items.InsertRange(newStart, inserted);
		return true;
	}

	internal static bool TryReadRange(IEnumerable source, int start, object[] items)
	{
		if (items.Length == 0)
			return true;

		// Notifications describe the changed positions, but may carry backing values rather than projected rows.
		var end = start + items.Length;
		var index = 0;
		foreach (var item in source)
		{
			if (index >= start)
				items[index - start] = item;
			if (++index == end)
				return true;
		}
		return false;
	}
}
