#nullable disable
using System;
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

		internal IEnumerable OriginalCollection => (_itemsSource as MarshalingObservableCollection)?.OriginalCollection;
		internal IEnumerable SourceCollection => OriginalCollection ?? _itemsSource;
		internal MarshalingObservableCollection Snapshot => _itemsSource as MarshalingObservableCollection;
		internal int GroupOccurrenceVersion { get; set; }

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
				var elementByIndex = ElementAt(n);
				var isEqual = elementByIndex == item || (elementByIndex != null && item != null && elementByIndex.Equals(item));

				if (isEqual)
				{
					return AdjustPositionForHeader(n);
				}
			}

			return -1;
		}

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
			if (_itemsSource is not MarshalingObservableCollection && (dispatcher.IsDispatchRequired || HasQueuedDeferredChanges))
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
			else
			{
				CollectionChanged(args, overlappingSnapshot: CaptureOverlappingSnapshot(subscription, args));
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

			var logicalChange = (args as MarshalingObservableCollection.ResetNotifyCollectionChangedEventArgs)?.OriginalChange;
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
					Replace(args);
					break;
				case NotifyCollectionChangedAction.Move:
					Move(args);
					break;
				case NotifyCollectionChangedAction.Reset:
					_notifier.NotifyDataSetChanged(logicalChange is { Action: NotifyCollectionChangedAction.Add, NewItems.Count: > 0 });
					break;
				default:
					throw new ArgumentOutOfRangeException();
			}
			// An unequal replacement triggers a full rebind; its old holder positions are not safe to seed.
			if (overlappingSnapshot is not null && _deferredItems is not null && !IsUnequalReplace(args))
				DeferredSnapshotNeedsSeeding?.Invoke();
			// A snapshot refresh may still represent an Add or Replace to CarouselView.
			CollectionItemsSourceChanged?.Invoke(this,
				logicalChange is { Action: NotifyCollectionChangedAction.Add or NotifyCollectionChangedAction.Replace } ? logicalChange : args);
		}

		void Move(NotifyCollectionChangedEventArgs args)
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
			// A recovered source index is useful for replay but cannot describe an
			// insertion into every virtual cycle of a looping adapter.
			if (args is MarshalingObservableCollection.RecoveredAddEventArgs &&
				_container is CarouselView { Loop: true } && _notifier is AdapterNotifier { UsesCarouselAdapter: true })
			{
				_notifier.NotifyDataSetChanged(itemsInserted: true);
				return;
			}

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

			// Removing a source item changes its mapping in every virtual cycle, not the
			// virtual adapter count by the number of items in this notification.
			if (startIndex < 0 || (_container is CarouselView { Loop: true } && _notifier is AdapterNotifier { UsesCarouselAdapter: true }))
			{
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

		void Replace(NotifyCollectionChangedEventArgs args)
		{
			// A live looping carousel cannot infer which virtual cells changed from an indexless notification.
			if (args.NewStartingIndex < 0 && HasLiveCount && _container is CarouselView { Loop: true })
			{
				_notifier.NotifyDataSetChanged();
				return;
			}

			var startIndex = args.NewStartingIndex > -1 ? args.NewStartingIndex : _itemsSource.IndexOf(args.NewItems[0]);
			startIndex = AdjustPositionForHeader(startIndex);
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
