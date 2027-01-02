#nullable disable
using System;
using System.Buffers;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Threading;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	internal class ObservableItemsSource : IItemsViewSource, IObservableItemsViewSource
	{
		const int Observing = 0;
		const int ObservationPaused = 1;
		const int ObservationPausedWithChanges = 2;

		readonly IEnumerable _itemsSource;
		readonly bool _disposeItemsSource;
		readonly BindableObject _container;
		readonly ICollectionChangedNotifier _notifier;
		ChangeSubscription _subscription;
		bool _disposed;
		volatile List<object> _deferredItems;
		int _queuedDeferredChanges;
		int _queuedDeferredPositionChanges;
		int _observationState;
		int _snapshotVersion;

		~ObservableItemsSource() => _subscription?.Detach(_itemsSource);

		public ObservableItemsSource(IEnumerable itemSource, BindableObject container, ICollectionChangedNotifier notifier, bool disposeItemsSource = false)
		{
			_itemsSource = itemSource;
			_disposeItemsSource = disposeItemsSource;
			_container = container;
			_notifier = notifier;
			_subscription = new(this);
			_subscription.Attach(itemSource);
		}


		internal event NotifyCollectionChangedEventHandler CollectionItemsSourceChanged;
		internal event Action<int, int> ItemsInvalidating;
		internal event Action DeferredChangesDrained;
		internal event Action DeferredSnapshotNeedsSeeding;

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

		public bool ObserveChanges
		{
			get => Volatile.Read(ref _observationState) == Observing;
			set
			{
				if (!value)
				{
					Interlocked.CompareExchange(ref _observationState, ObservationPaused, Observing);
					return;
				}

				if (Interlocked.Exchange(ref _observationState, Observing) == ObservationPausedWithChanges)
				{
					Interlocked.Increment(ref _snapshotVersion);
					ReleaseDeferredItems();
				}
			}
		}

		internal bool HasLiveCount => _itemsSource is not MarshalingObservableCollection;
		internal bool HasPendingLayoutChanges => _itemsSource is MarshalingObservableCollection { HasPendingLayoutChanges: true };
		internal bool HasDeferredItems => _itemsSource is not IList;
		internal bool HasQueuedDeferredChanges => Volatile.Read(ref _queuedDeferredChanges) != 0;
		internal bool HasQueuedDeferredPositionChanges => Volatile.Read(ref _queuedDeferredPositionChanges) != 0;
		internal bool IsDisposed => _disposed;
		internal IList DeferredGroupSnapshot => _deferredItems;

		bool ShouldMaterializeItems => _container is SelectableItemsView { IsItemTapEnabled: true };

		internal void InitializeDeferredItems() => GetOrCreateDeferredItems();

		internal void KeepDisplayedItem(int position, object item)
		{
			var snapshot = GetOrCreateDeferredItems();
			if (snapshot is null)
				return;

			var index = AdjustIndexForHeader(position);
			if ((uint)index < (uint)snapshot.Count)
				snapshot[index] = item;
		}

		internal void ReleaseDeferredItems()
		{
			_deferredItems = null;
		}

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
			if (_deferredItems is { } snapshot)
			{
				var index = snapshot.IndexOf(item);
				return index < 0 ? -1 : AdjustPositionForHeader(index);
			}

			if (_itemsSource is not IList)
			{
				int position = 0;
				foreach (object candidate in _itemsSource)
				{
					if (candidate == item || (candidate != null && item != null && candidate.Equals(item)))
						return AdjustPositionForHeader(position);
					position++;
				}

				return -1;
			}

			for (int n = 0; n < ItemsCount(); n++)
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
				_subscription.Detach(_itemsSource);
				ItemsInvalidating = null;
				DeferredChangesDrained = null;
				DeferredSnapshotNeedsSeeding = null;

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

		void CollectionChanged(ChangeSubscription subscription, NotifyCollectionChangedEventArgs args)
		{
			var snapshotVersion = Volatile.Read(ref _snapshotVersion);
			var deferred = HasDeferredItems;
			if (_disposed || (!ObserveChanges && (!deferred ||
				Interlocked.CompareExchange(ref _observationState, ObservationPausedWithChanges, ObservationPaused) != Observing)))
				return;

			var dispatcher = _container.Dispatcher;
			if (dispatcher.IsDispatchRequired || HasQueuedDeferredChanges)
			{
				DispatchCollectionChanged(dispatcher, subscription, args, snapshotVersion, deferred);
			}
			else
			{
				CollectionChanged(args, overlappingSnapshot: CaptureOverlappingSnapshot(subscription, args));
			}
		}

		// Kept separate from CollectionChanged: the closure below captures the parameters, and the compiler
		// allocates it on entry to the method that declares them, even on the synchronous path.
		void DispatchCollectionChanged(Microsoft.Maui.Dispatching.IDispatcher dispatcher, ChangeSubscription subscription,
			NotifyCollectionChangedEventArgs args, int snapshotVersion, bool deferred)
		{
			var positionsChange = deferred &&
				(args.Action != NotifyCollectionChangedAction.Replace || IsUnequalReplace(args));
			if (deferred)
				Interlocked.Increment(ref _queuedDeferredChanges);
			if (positionsChange)
				Interlocked.Increment(ref _queuedDeferredPositionChanges);
			var dispatched = false;
			try
			{
				var overlappingSnapshot = CaptureOverlappingSnapshot(subscription, args);
				var captured = overlappingSnapshot is null && _deferredItems is not null
					? DeferredItemsSnapshot.CaptureChange(_itemsSource, args)
					: default;
				dispatched = dispatcher.Dispatch(() =>
				{
					try
					{
						if (!_disposed && snapshotVersion == _snapshotVersion)
							CollectionChanged(args, captured, overlappingSnapshot);
						else if (!_disposed && Volatile.Read(ref _queuedDeferredChanges) == 1)
							_notifier.NotifyDataSetChanged();
					}
					finally
					{
						if (positionsChange)
							Interlocked.Decrement(ref _queuedDeferredPositionChanges);
						if (deferred)
							Interlocked.Decrement(ref _queuedDeferredChanges);
					}

					if (deferred && !HasQueuedDeferredChanges && !_disposed)
					{
						DeferredChangesDrained?.Invoke();
						if (_notifier is ObservableGroupedSource grouped)
							grouped.OnChildDeferredChangesDrained(this);
					}
				});
			}
			finally
			{
				if (!dispatched)
				{
					if (positionsChange)
						Interlocked.Decrement(ref _queuedDeferredPositionChanges);
					if (deferred)
						Interlocked.Decrement(ref _queuedDeferredChanges);
				}
			}
		}

		List<object> CaptureOverlappingSnapshot(ChangeSubscription subscription, NotifyCollectionChangedEventArgs args)
		{
			if (ReferenceEquals(subscription, Volatile.Read(ref _subscription)) ||
				(args.Action is not (NotifyCollectionChangedAction.Add or NotifyCollectionChangedAction.Remove or NotifyCollectionChangedAction.Move) &&
					!IsUnequalReplace(args)) ||
				_deferredItems is not { } snapshot)
				return null;

			if (args.Action != NotifyCollectionChangedAction.Move && snapshot.Count != LiveItemsCount())
				return null;

			return args.Action == NotifyCollectionChangedAction.Move
				? DeferredItemsSnapshot.CaptureOverlappingMove(snapshot, _itemsSource, args)
				: MaterializeItems();
		}

		static bool IsUnequalReplace(NotifyCollectionChangedEventArgs args) =>
			args.Action == NotifyCollectionChangedAction.Replace && args.NewItems.Count != args.OldItems.Count;

		void CollectionChanged(NotifyCollectionChangedEventArgs args, DeferredItemsSnapshot.CapturedChange captured = default,
			List<object> overlappingSnapshot = null)
		{
			if (_disposed)
				return;

			if (captured.Replacement is { } replacement)
			{
				_deferredItems = _deferredItems is not null || ShouldMaterializeItems ? replacement : null;
				_notifier.NotifyDataSetChanged();
				CollectionItemsSourceChanged?.Invoke(this, args);
				return;
			}

			if (overlappingSnapshot is not null)
				_deferredItems = _deferredItems is not null || ShouldMaterializeItems ? overlappingSnapshot : null;
			else if (_deferredItems is not null && !DeferredItemsSnapshot.TryUpdate(_deferredItems, _itemsSource, args, captured))
				_deferredItems = null;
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
			// An unequal replacement triggers a full rebind; its old holder positions are not safe to seed.
			if (overlappingSnapshot is not null && _deferredItems is not null && !IsUnequalReplace(args))
				DeferredSnapshotNeedsSeeding?.Invoke();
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
			var affectedCount = Math.Abs(args.OldStartingIndex - args.NewStartingIndex) + count;
			ItemsInvalidating?.Invoke(start, affectedCount);
			if (HasDeferredItems && _notifier is ObservableGroupedSource grouped)
				grouped.NotifyChildItemsChanged(this, start, affectedCount);
			else
				_notifier.NotifyItemRangeChanged(this, start, affectedCount);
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
			if (HasDeferredItems && _notifier is ObservableGroupedSource grouped)
			{
				ItemsInvalidating?.Invoke(startIndex, count);
				grouped.NotifyChildItemsRemoved(this, startIndex, count);
				return;
			}

			ItemsInvalidating?.Invoke(startIndex, count);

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
				if (HasDeferredItems && _notifier is ObservableGroupedSource grouped)
				{
					ItemsInvalidating?.Invoke(startIndex, newCount);
					grouped.NotifyChildItemsChanged(this, startIndex, newCount);
					return;
				}

				ItemsInvalidating?.Invoke(startIndex, newCount);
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
			// While edits are queued, advertise the same applied rows as ElementAt.
			if (_deferredItems is { } snapshot)
				return snapshot.Count;

			return LiveItemsCount();
		}

		int LiveItemsCount()
		{
			if (_itemsSource is ICollection collection)
				return collection.Count;

			// An earlier CollectionChanged subscriber can read the adapter's count before this proxy runs.
			int count = 0;
			var enumerator = _itemsSource.GetEnumerator();
			try
			{
				while (enumerator.MoveNext())
					count++;
			}
			finally
			{
				(enumerator as IDisposable)?.Dispose();
			}
			return count;
		}

		internal object ElementAt(int index)
		{
			if (_itemsSource is IList list)
				return (index >= 0 && index < list.Count) ? list[index] : null;

			var snapshot = _deferredItems ?? (ShouldMaterializeItems ? GetOrCreateDeferredItems() : null);
			if (snapshot is not null)
				return (uint)index < (uint)snapshot.Count ? snapshot[index] : null;

			int count = 0;
			foreach (var item in _itemsSource)
			{
				if (count == index)
					return item;
				count++;
			}

			return null;
		}

		List<object> GetOrCreateDeferredItems()
		{
			if (_deferredItems is { } existing)
				return existing;

			// A live snapshot already includes queued changes; do not replay them into it or seed it with old holder positions.
			if (HasQueuedDeferredChanges)
				return null;

			_deferredItems = MaterializeItems();
			// A notification already invoking an earlier subscriber still reaches the old
			// subscription. Future notifications belong to the snapshot's new subscription.
			var subscription = new ChangeSubscription(this);
			var previous = Interlocked.Exchange(ref _subscription, subscription);
			previous.Detach(_itemsSource);
			subscription.Attach(_itemsSource);
			return _deferredItems;
		}

		sealed class ChangeSubscription(ObservableItemsSource owner)
		{
			readonly WeakReference<ObservableItemsSource> _owner = new(owner);

			internal void Attach(IEnumerable source) => ((INotifyCollectionChanged)source).CollectionChanged += OnCollectionChanged;

			internal void Detach(IEnumerable source) => ((INotifyCollectionChanged)source).CollectionChanged -= OnCollectionChanged;

			void OnCollectionChanged(object sender, NotifyCollectionChangedEventArgs args)
			{
				if (_owner.TryGetTarget(out var source))
					source.CollectionChanged(this, args);
			}
		}

		List<object> MaterializeItems()
		{
			var snapshot = new List<object>();
			foreach (var item in _itemsSource)
				snapshot.Add(item);
			return snapshot;
		}
	}
}
