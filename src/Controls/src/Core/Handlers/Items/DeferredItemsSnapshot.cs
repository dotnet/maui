using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;

namespace Microsoft.Maui.Controls.Handlers.Items;

internal static class DeferredItemsSnapshot
{
	internal readonly record struct CapturedChange(object[]? Inserted, List<object>? Replacement);

	internal static List<object> CaptureOverlappingMove(List<object>? snapshot, IEnumerable source, NotifyCollectionChangedEventArgs change)
	{
		var replacement = new List<object>();
		foreach (var item in source)
			replacement.Add(item);

		if (snapshot is not null && snapshot.Count == replacement.Count && change.OldItems is { Count: > 0 } moved &&
			change.NewItems?.Count == moved.Count && change.OldStartingIndex >= 0 && change.NewStartingIndex >= 0)
		{
			var start = System.Math.Min(change.OldStartingIndex, change.NewStartingIndex);
			var end = System.Math.Max(change.OldStartingIndex, change.NewStartingIndex);
			if (end <= snapshot.Count - moved.Count)
			{
				// Neither possible snapshot order changes the positions outside the moved span.
				for (var i = 0; i < start; i++)
					replacement[i] = snapshot[i];
				for (var i = end + moved.Count; i < snapshot.Count; i++)
					replacement[i] = snapshot[i];
			}
		}

		return replacement;
	}

	internal static CapturedChange CaptureChange(IEnumerable source, NotifyCollectionChangedEventArgs change)
	{
		// Read projected rows while the collection still reflects this notification.
		var count = change.NewItems?.Count ?? 0;
		if (change.Action != NotifyCollectionChangedAction.Reset &&
			(change.OldItems is not { Count: > 0 } || change.OldStartingIndex >= 0))
		{
			if (count == 0 || change.Action == NotifyCollectionChangedAction.Move)
				return default;

			if (change.NewStartingIndex >= 0)
			{
				var inserted = new object[count];
				if (TryReadRange(source, change.NewStartingIndex, inserted))
					return new(inserted, null);
			}
		}

		var replacement = new List<object>();
		foreach (var item in source)
			replacement.Add(item);
		return new(null, replacement);
	}

	internal static bool TryUpdate(List<object> items, IEnumerable source, NotifyCollectionChangedEventArgs change,
		CapturedChange captured = default)
	{
		if (change.Action == NotifyCollectionChangedAction.Reset || captured.Replacement is not null)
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

		var inserted = captured.Inserted ?? new object[newCount];
		if (change.Action == NotifyCollectionChangedAction.Move)
		{
			items.CopyTo(oldStart, inserted, 0, newCount);
		}
		else if (captured.Inserted is null && !TryReadRange(source, newStart, inserted))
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
		if (source is IReadOnlyList<object> list)
		{
			if (start < 0 || start > list.Count - items.Length)
				return false;

			for (var i = 0; i < items.Length; i++)
				items[i] = list[start + i];
			return true;
		}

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
