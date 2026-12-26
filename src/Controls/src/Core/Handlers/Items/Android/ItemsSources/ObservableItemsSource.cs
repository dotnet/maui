#nullable disable
using System;
using System.Buffers;
using System.Collections;
using System.Collections.Specialized;
using System.Threading;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	internal class ObservableItemsSource : IItemsViewSource, IObservableItemsViewSource
	{
		// Opt out of the historical first match for ambiguous queued indexless replacements.
		const string StrictIndexlessItemReplaceSwitch = "Microsoft.Maui.Controls.Android.UseStrictIndexlessItemReplace";
		// Opt out of in-bounds queued move callbacks after a full refresh.
		const string SuppressQueuedItemMoveSwitch = "Microsoft.Maui.Controls.Android.SuppressQueuedItemMoveAfterRefresh";

		readonly IEnumerable _itemsSource;
		readonly bool _disposeItemsSource;
		readonly BindableObject _container;
		readonly ICollectionChangedNotifier _notifier;
		WeakNotifyCollectionChangedProxy _proxy = new();
		readonly NotifyCollectionChangedEventHandler _collectionChanged;
		int _changeEpoch;
		int _countVersion;
		int _pendingCountChanges;
		int _cachedCountVersion = -1;
		int _cachedItemCount;
		bool _disposed;

		~ObservableItemsSource() => _proxy.Unsubscribe();

		public ObservableItemsSource(IEnumerable itemSource, BindableObject container, ICollectionChangedNotifier notifier, bool disposeItemsSource = false)
		{
			_itemsSource = itemSource;
			_disposeItemsSource = disposeItemsSource;
			_container = container;
			_notifier = notifier;
			_collectionChanged = CollectionChanged;
			_proxy.Subscribe((INotifyCollectionChanged)itemSource, _collectionChanged);
		}


		internal event NotifyCollectionChangedEventHandler CollectionItemsSourceChanged;

		internal void MoveCollectionChangedSubscriptionToEnd(bool suppressInFlightReplacement)
		{
			if (_disposeItemsSource && _itemsSource is MarshalingObservableCollection marshaled)
				marshaled.MoveCollectionChangedSubscriptionToEnd(suppressInFlightReplacement);
			else if (suppressInFlightReplacement)
				_proxy = _proxy.MoveToEnd();
			else
				_proxy.Subscribe((INotifyCollectionChanged)_itemsSource, _collectionChanged);
		}

		public int Count => ItemsCount() + (HasHeader ? 1 : 0) + (HasFooter ? 1 : 0);

		public bool HasHeader { get; set; }
		public bool HasFooter { get; set; }

		public bool ObserveChanges { get; set; } = true;

		public void Dispose()
		{
			Dispose(true);
		}

		public bool IsFooter(int index)
		{
			return HasFooter && index == Count - 1;
		}

		public bool IsHeader(int index)
		{
			return HasHeader && index == 0;
		}

		public int GetPosition(object item)
		{
			if (_itemsSource is IList list)
			{
				var count = list.Count;
				for (int n = 0; n < count; n++)
				{
					if (IsSameItem(list[n], item))
					{
						return AdjustPositionForHeader(n);
					}
				}

				return -1;
			}

			int index = 0;
			foreach (var elementByIndex in _itemsSource)
			{
				if (IsSameItem(elementByIndex, item))
				{
					return AdjustPositionForHeader(index);
				}

				index++;
			}

			return -1;
		}

		static bool IsSameItem(object elementByIndex, object item) =>
			elementByIndex == item || (elementByIndex != null && item != null && elementByIndex.Equals(item));

		public object GetItem(int position)
		{
			return ElementAt(AdjustIndexForHeader(position));
		}

		protected virtual void Dispose(bool disposing)
		{
			if (_disposed)
			{
				return;
			}

			_disposed = true;

			if (disposing)
			{
				_proxy.Unsubscribe();

				if (_disposeItemsSource)
				{
					if (_itemsSource is MarshalingObservableCollection marshalingObservableCollection)
						marshalingObservableCollection.Dispose();
					else if (_itemsSource is IDisposable disposableCollection)
						disposableCollection.Dispose();
				}
			}
		}

		int AdjustIndexForHeader(int index)
		{
			return index - (HasHeader ? 1 : 0);
		}

		int AdjustPositionForHeader(int position)
		{
			return position + (HasHeader ? 1 : 0);
		}

		void CollectionChanged(object sender, NotifyCollectionChangedEventArgs args)
		{
			if (!ObserveChanges)
			{
				return;
			}

			var epoch = Volatile.Read(ref _changeEpoch);
			var changesCount = args.Action is NotifyCollectionChangedAction.Add or NotifyCollectionChangedAction.Remove or NotifyCollectionChangedAction.Reset
				|| args.Action == NotifyCollectionChangedAction.Replace && args.NewItems?.Count != args.OldItems?.Count;
			if (changesCount && _itemsSource is not ICollection)
				Interlocked.Increment(ref _countVersion);

			var trackPendingCountChange = changesCount && CountRequiresEnumeration && _notifier is ObservableGroupedSource;
			if (trackPendingCountChange)
				Interlocked.Increment(ref _pendingCountChanges);
			_container.Dispatcher.DispatchIfRequired(() =>
			{
				if (trackPendingCountChange)
					Interlocked.Decrement(ref _pendingCountChanges);
				CollectionChanged(args, epoch);
			});
		}

		void CollectionChanged(NotifyCollectionChangedEventArgs args, int epoch)
		{
			if (_disposed)
				return;

			var afterRefresh = epoch != Volatile.Read(ref _changeEpoch);
			var replacementIndex = args.NewStartingIndex;
			// Replaying Reset only republishes the current state; unlike queued
			// structural edits, it never applies a stale position or count delta.
			if (afterRefresh && args.Action == NotifyCollectionChangedAction.Move)
			{
				if (AppContext.TryGetSwitch(SuppressQueuedItemMoveSwitch, out var suppress) && suppress
					|| args.NewItems is not { Count: > 0 } moved
					|| !IsPublishedItemRange(args.OldStartingIndex, moved.Count)
					|| !IsPublishedItemRange(args.NewStartingIndex, moved.Count))
					return;
			}
			else if (afterRefresh && args.Action != NotifyCollectionChangedAction.Reset)
			{
				replacementIndex = GetReplacementIndexAfterRefresh(args);
				if (replacementIndex < 0)
					return;
			}

			switch (args.Action)
			{
				case NotifyCollectionChangedAction.Add:
					Add(args);
					break;
				case NotifyCollectionChangedAction.Remove:
					Remove(args);
					break;
				case NotifyCollectionChangedAction.Replace:
					Replace(args, replacementIndex, afterRefresh);
					break;
				case NotifyCollectionChangedAction.Move:
					Move(args, afterRefresh);
					break;
				case NotifyCollectionChangedAction.Reset:
					_notifier.NotifyDataSetChanged();
					break;
				default:
					throw new ArgumentOutOfRangeException();
			}
			CollectionItemsSourceChanged?.Invoke(this, args);
		}

		int GetReplacementIndexAfterRefresh(NotifyCollectionChangedEventArgs args)
		{
			// A refresh absorbs pending count changes, but a count-neutral
			// replacement can still invalidate an existing range without shifting positions.
			if (args.Action != NotifyCollectionChangedAction.Replace
				|| args.NewItems is not { Count: > 0 } items || items.Count != args.OldItems?.Count)
				return -1;

			var index = args.NewStartingIndex;
			if (index < 0)
			{
				var inPlace = true;
				for (int n = 0; n < items.Count; n++)
				{
					if (!ReferenceEquals(items[n], args.OldItems[n]))
					{
						inPlace = false;
						break;
					}
				}

				// Single-row changes do not move holders; keep the historical
				// first match even when the refreshed source contains duplicates.
				index = items.Count == 1
					? _itemsSource.IndexOf(items[0])
					: FindReplacementRange(items, inPlace);
				return IsPublishedItemRange(index, items.Count) ? index : -1;
			}

			return IsPublishedItemRange(index, items.Count) && index <= GetCurrentItemCount() - items.Count ? index : -1;
		}

		int FindReplacementRange(IList items, bool inPlace)
		{
			// A replacement with multiple matches is ambiguous without the old
			// positions, but a refresh already published the final rows.
			var strict = !inPlace && AppContext.TryGetSwitch(StrictIndexlessItemReplaceSwitch, out var enabled) && enabled;
			int[] rented = null;
			Span<int> prefixes = items.Count <= 32
				? stackalloc int[items.Count]
				: (rented = ArrayPool<int>.Shared.Rent(items.Count));
			try
			{
				prefixes[0] = 0;
				for (int n = 1; n < items.Count; n++)
					prefixes[n] = AdvanceRangeMatch(items, prefixes, prefixes[n - 1], items[n]);

				var start = -1;
				var matched = 0;
				var index = 0;
				foreach (var item in _itemsSource)
				{
					matched = AdvanceRangeMatch(items, prefixes, matched, item);
					if (matched == items.Count)
					{
						if (start >= 0)
							return -1;

						start = index - matched + 1;
						if (!strict)
							return start;
						matched = prefixes[matched - 1];
					}
					index++;
				}
				return start;
			}
			finally
			{
				if (rented != null)
					ArrayPool<int>.Shared.Return(rented);
			}
		}

		bool IsPublishedItemRange(int start, int count) =>
			start >= 0 && (_notifier is ObservableGroupedSource grouped
				? grouped.ContainsPublishedItemRange(this, start, count)
				: _cachedCountVersion == Volatile.Read(ref _countVersion) && start <= _cachedItemCount - count);

		static int AdvanceRangeMatch(IList items, ReadOnlySpan<int> prefixes, int matched, object item)
		{
			while (!IsSameItem(item, items[matched]))
			{
				if (matched == 0)
					return 0;
				matched = prefixes[matched - 1];
			}
			return matched + 1;
		}

		int GetReplacementIndex(NotifyCollectionChangedEventArgs args) =>
			args.NewStartingIndex >= 0 ? args.NewStartingIndex : _itemsSource.IndexOf(args.NewItems[0]);

		void Move(NotifyCollectionChangedEventArgs args, bool afterRefresh)
		{
			var count = args.NewItems.Count;

			if (count == 1)
			{
				// For a single item, we can use NotifyItemMoved and get the animation
				_notifier.NotifyItemMoved(this, AdjustPositionForHeader(args.OldStartingIndex), AdjustPositionForHeader(args.NewStartingIndex));
				return;
			}

			var start = AdjustPositionForHeader(Math.Min(args.OldStartingIndex, args.NewStartingIndex));
			var end = Math.Max(args.OldStartingIndex, args.NewStartingIndex) + count;
			if (afterRefresh)
			{
				var rangeCount = end - Math.Min(args.OldStartingIndex, args.NewStartingIndex);
				if (_notifier is ObservableGroupedSource grouped)
					grouped.NotifyRefreshedItemRangeChanged(this, start, rangeCount, preserveLegacyMoveRange: true);
				else
					_notifier.NotifyItemRangeChanged(this, start, rangeCount);
			}
			else
			{
				_notifier.NotifyItemRangeChanged(this, start, AdjustPositionForHeader(end));
			}
		}

		void Add(NotifyCollectionChangedEventArgs args)
		{
			var startIndex = args.NewStartingIndex > -1 ? args.NewStartingIndex : _itemsSource.IndexOf(args.NewItems[0]);
			startIndex = AdjustPositionForHeader(startIndex);
			var count = args.NewItems.Count;

			if (count == 1)
			{
				_notifier.NotifyItemInserted(this, startIndex);
				return;
			}

			_notifier.NotifyItemRangeInserted(this, startIndex, count);
		}

		void Remove(NotifyCollectionChangedEventArgs args)
		{
			var startIndex = args.OldStartingIndex;

			if (startIndex < 0)
			{
				// INCC implementation isn't giving us enough information to know where the removed items were in the
				// collection. So the best we can do is a NotifyDataSetChanged()
				_notifier.NotifyDataSetChanged();
				return;
			}

			startIndex = AdjustPositionForHeader(startIndex);

			// If we have a start index, we can be more clever about removing the item(s) (and get the nifty animations)
			var count = args.OldItems.Count;

			if (count == 1)
			{
				_notifier.NotifyItemRemoved(this, startIndex);
				return;
			}

			_notifier.NotifyItemRangeRemoved(this, startIndex, count);
		}

		void Replace(NotifyCollectionChangedEventArgs args, int replacementIndex, bool afterRefresh)
		{
			var startIndex = AdjustPositionForHeader(afterRefresh ? replacementIndex : GetReplacementIndex(args));
			var newCount = args.NewItems.Count;

			if (newCount == args.OldItems.Count)
			{
				// We are replacing one set of items with a set of equal size; we can do a simple item or range 
				// notification to the adapter
				if (newCount == 1)
				{
					_notifier.NotifyItemChanged(this, startIndex);
				}
				else if (afterRefresh && _notifier is ObservableGroupedSource grouped)
				{
					grouped.NotifyRefreshedItemRangeChanged(this, startIndex, newCount,
						useRefreshedChildCount: args.NewStartingIndex >= 0);
				}
				else
				{
					_notifier.NotifyItemRangeChanged(this, startIndex, newCount);
				}

				return;
			}

			// The original and replacement sets are of unequal size; this means that everything currently in view will 
			// have to be updated. So we just have to use NotifyDataSetChanged and let the RecyclerView update everything
			_notifier.NotifyDataSetChanged();
		}

		internal bool HasItems()
		{
			if (_itemsSource is ICollection collection)
				return collection.Count > 0;

			var enumerator = _itemsSource.GetEnumerator();
			try
			{
				return enumerator.MoveNext();
			}
			finally
			{
				(enumerator as IDisposable)?.Dispose();
			}
		}

		internal bool CountRequiresEnumeration => _itemsSource is not IList;

		internal int CountItemsUpTo(int limit)
		{
			if (_itemsSource is ICollection collection)
				return Math.Min(limit, collection.Count);

			var count = 0;
			var enumerator = _itemsSource.GetEnumerator();
			try
			{
				while (count < limit && enumerator.MoveNext())
					count++;
			}
			finally
			{
				(enumerator as IDisposable)?.Dispose();
			}

			return count;
		}

		internal int RefreshCount(int publishedCount, bool invalidateInFlightEvents)
		{
			_cachedCountVersion = Volatile.Read(ref _countVersion);
			Interlocked.Increment(ref _changeEpoch);
			_cachedItemCount = ItemsCount();
			var count = _cachedItemCount + (HasHeader ? 1 : 0) + (HasFooter ? 1 : 0);
			if (invalidateInFlightEvents || count != publishedCount || Volatile.Read(ref _pendingCountChanges) != 0)
			{
				// An earlier collection listener can trigger a refresh before our listener
				// runs. A queued count change may also cancel that in-flight mutation.
				_proxy.Unsubscribe();
				_proxy = new((INotifyCollectionChanged)_itemsSource, _collectionChanged);
			}
			return count;
		}

		internal int GetCurrentCount() => GetCurrentItemCount() + (HasHeader ? 1 : 0) + (HasFooter ? 1 : 0);

		int GetCurrentItemCount()
		{
			if (_itemsSource is ICollection collection)
				return collection.Count;

			var version = Volatile.Read(ref _countVersion);
			if (_cachedCountVersion != version)
			{
				_cachedItemCount = ItemsCount();
				_cachedCountVersion = version;
			}
			return _cachedItemCount;
		}

		internal int ItemsCount()
		{
			if (_itemsSource is IList list)
				return list.Count;

			int count = 0;
			foreach (var item in _itemsSource)
				count++;
			return count;
		}

		internal object ElementAt(int index)
		{
			if (_itemsSource is IList list)
				return (index >= 0 && index < list.Count) ? list[index] : null;

			int count = 0;
			foreach (var item in _itemsSource)
			{
				if (count == index)
					return item;
				count++;
			}

			return null;
		}
	}
}
