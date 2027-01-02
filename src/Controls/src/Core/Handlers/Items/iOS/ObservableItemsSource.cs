#nullable disable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Threading;
using Foundation;
using ObjCRuntime;
using UIKit;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	internal class ObservableItemsSource : IObservableItemsViewSource
	{
		const int Observing = 0;
		const int ObservationPaused = 1;
		const int ObservationPausedWithChanges = 2;

		readonly WeakReference<UICollectionViewController> _collectionViewController;
		readonly bool _grouped;
		int _section;
		readonly IEnumerable _itemsSource;
		readonly WeakReference<ObservableGroupedSource> _groupedSource;
		WeakNotifyCollectionChangedProxy _collectionChangedProxy = new();
		readonly NotifyCollectionChangedEventHandler _collectionChangedHandler;
		WeakEventProxyFinalizer _weakEventProxyFinalizer;
		bool _disposed;
		volatile List<object> _deferredItems;
		int _snapshotVersion;
		int _queuedDeferredChanges;
		int _observationState;

		public ObservableItemsSource(IEnumerable itemSource, UICollectionViewController collectionViewController, int group = -1,
			WeakReference<ObservableGroupedSource> groupedSource = null, bool materializeDeferredItems = false)
		{
			_collectionViewController = new(collectionViewController);

			_section = group < 0 ? 0 : group;
			_grouped = group >= 0;

			_itemsSource = itemSource;
			_groupedSource = groupedSource;
			if (materializeDeferredItems && itemSource is not IList)
				_deferredItems = MaterializeItems();
			_collectionChangedHandler = CollectionChanged;

			Count = ItemsCount();

			_collectionChangedProxy.Subscribe((INotifyCollectionChanged)itemSource, _collectionChangedHandler);
			WeakEventProxyFinalizer.Track(ref _weakEventProxyFinalizer, _collectionChangedProxy);
		}

		internal event NotifyCollectionChangedEventHandler CollectionViewUpdating;
		internal event NotifyCollectionChangedEventHandler CollectionViewUpdated;

		internal UICollectionView CollectionView => _collectionViewController.TryGetTarget(out var controller) ? controller.CollectionView : null;

		public int Count { get; private set; }

		public int Section => _section;

		internal IEnumerable GroupSource => _grouped ? _itemsSource : null;

		internal bool TryReuseGroup(IEnumerable group, int section, bool keepUnchangedSections)
		{
			if (!_grouped || (!keepUnchangedSections && _itemsSource is IList) ||
				!ObservableGroupedSource.IsSameGroup(_itemsSource, group))
				return false;

			_section = section;
			return true;
		}

		internal bool BeginDeferredGroupMaterialization(IEnumerable group)
		{
			if (!ObservableGroupedSource.IsSameGroup(_itemsSource, group))
				return false;

			// This snapshot includes changes already made by an earlier event subscriber.
			RefreshChangeSubscription();
			return true;
		}

		internal void SetDeferredGroupCount(int count) => Count = count;

		public object this[int index] => ElementAt(index);

		public void Dispose()
		{
			Dispose(true);
		}

		protected virtual void Dispose(bool disposing)
		{
			if (!_disposed)
			{
				if (disposing)
				{
					WeakEventProxyFinalizer.Untrack(_weakEventProxyFinalizer, _collectionChangedProxy);
					_collectionChangedProxy.Unsubscribe();
				}

				_disposed = true;
			}
		}

		public int ItemCountInGroup(nint group)
		{
			ReconcileSuppressedChangesForReload();
			return Count;
		}

		public object Group(NSIndexPath indexPath)
		{
			return null;
		}

		public IItemsViewSource GroupItemsViewSource(NSIndexPath indexPath)
		{
			return null;
		}

		public NSIndexPath GetIndexForItem(object item)
		{
			int index = IndexOfItem(item);
			return index < 0 ? NSIndexPath.Create(-1, -1) : NSIndexPath.Create(_section, index);
		}

		/// <summary>
		/// Returns the row <see cref="GetIndexForItem(object)"/> would report, or -1, without allocating an <see cref="NSIndexPath"/>.
		/// </summary>
		internal int IndexOfItem(object item) =>
			_deferredItems?.IndexOf(item) ?? ItemsSourceHelper.IndexOf(_itemsSource, item, Count);

		public int GroupCount => 1;

		public int ItemCount => Count;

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

				if (Interlocked.Exchange(ref _observationState, Observing) == ObservationPausedWithChanges && !_disposed)
					RefreshAfterSuppressedChanges();
			}
		}

		public object this[NSIndexPath indexPath]
		{
			get
			{
				if (indexPath.Section != _section)
				{
					throw new ArgumentOutOfRangeException(nameof(indexPath));
				}

				return this[(int)indexPath.Item];
			}
		}

		void CollectionChanged(object sender, NotifyCollectionChangedEventArgs args)
		{
			var snapshotVersion = Volatile.Read(ref _snapshotVersion);
			var deferred = _itemsSource is not IList;
			// A worker must mark the snapshot dirty before the UI thread can resume observation.
			if (!ObserveChanges && (!deferred ||
				Interlocked.CompareExchange(ref _observationState, ObservationPausedWithChanges, ObservationPaused) != Observing))
				return;

			var onMainThread = ApplicationModel.MainThread.IsMainThread;
			if (!onMainThread || Volatile.Read(ref _queuedDeferredChanges) != 0)
			{
				if (deferred)
					Interlocked.Increment(ref _queuedDeferredChanges);
				var dispatched = false;
				try
				{
					var captured = deferred && (_deferredItems is not null ||
						(_groupedSource?.TryGetTarget(out var grouped) == true && grouped.MaterializesDeferredGroups))
						? DeferredItemsSnapshot.CaptureChange(_itemsSource, args)
						: default;
					// Unlike MainThread.BeginInvokeOnMainThread, this also queues calls from the UI thread.
					// The callback is static so that the synchronous path below doesn't allocate a closure.
					MainThreadDispatch.BeginInvokeOnMainRunLoop(
						(Source: this, Args: args, SnapshotVersion: snapshotVersion, Captured: captured, Deferred: deferred),
						static state =>
						{
							try
							{
								state.Source.CollectionChanged(state.Args, state.SnapshotVersion, state.Captured);
							}
							finally
							{
								if (state.Deferred)
									Interlocked.Decrement(ref state.Source._queuedDeferredChanges);
							}
						});
					dispatched = true;
				}
				finally
				{
					if (deferred && !dispatched)
						Interlocked.Decrement(ref _queuedDeferredChanges);
				}
			}
			else
			{
				CollectionChanged(args, snapshotVersion);
			}
		}

		void CollectionChanged(NotifyCollectionChangedEventArgs args, int snapshotVersion,
			DeferredItemsSnapshot.CapturedChange captured = default)
		{
			if (_disposed || snapshotVersion != _snapshotVersion || !_collectionViewController.TryGetTarget(out var controller))
				return;

			// Force UICollectionView to get the internal accounting straight
			var collectionView = controller.CollectionView;
			if (!collectionView.Hidden)
				collectionView.NumberOfItemsInSection(_section);

			if (snapshotVersion != _snapshotVersion)
				return;

			if (_deferredItems is not null && !DeferredItemsSnapshot.TryUpdate(_deferredItems, _itemsSource, args, captured))
			{
				_deferredItems = captured.Replacement ?? MaterializeItems();
				Reload();
				return;
			}

			if (_itemsSource is not IList && _groupedSource?.TryGetTarget(out var groupedSource) == true &&
				groupedSource.DeferredGroupNeedsReload(_section, _itemsSource, args, captured))
			{
				Reload();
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
					Replace(args);
					break;
				case NotifyCollectionChangedAction.Move:
					Move(args);
					break;
				case NotifyCollectionChangedAction.Reset:
					Reload();
					break;
				default:
					throw new ArgumentOutOfRangeException();
			}
		}

		void Reload()
		{
			if (!_collectionViewController.TryGetTarget(out var controller))
				return;

			var args = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset);

			Count = ItemsCount();

			OnCollectionViewUpdating(args);

			if (_groupedSource?.TryGetTarget(out var groupedSource) == true)
				groupedSource.ReconcileDeferredGroups();

			var collectionView = controller.CollectionView;
			collectionView.ReloadData();
			collectionView.CollectionViewLayout.InvalidateLayout();

			OnCollectionViewUpdated(args);
		}

		protected virtual NSIndexPath[] CreateIndexesFrom(int startIndex, int count)
		{
			return IndexPathHelpers.GenerateIndexPathRange(_section, startIndex, count);
		}

		private protected virtual bool ShouldReload(NotifyCollectionChangedEventArgs args)
		{
			if (args.Action == NotifyCollectionChangedAction.Remove)
			{
				// INCC implementation isn't giving us enough information to know where the removed items were in the
				// collection. So the best we can do is a ReloadData()
				var startIndex = args.OldStartingIndex;
				if (startIndex < 0)
				{
					return true;
				}
			}
			return false;
		}

		void Add(NotifyCollectionChangedEventArgs args)
		{
			if (ShouldReload(args))
			{
				Reload();
				return;
			}

			var count = args.NewItems.Count;
			Count += count;
			var startIndex = args.NewStartingIndex > -1 ? args.NewStartingIndex : IndexOf(args.NewItems[0]);

			// Queue up the updates to the UICollectionView
			Update(c => c.InsertItems(CreateIndexesFrom(startIndex, count)), args);
		}

		void Remove(NotifyCollectionChangedEventArgs args)
		{
			var startIndex = args.OldStartingIndex;

			if (ShouldReload(args))
			{
				Reload();
				return;
			}

			// If we have a start index, we can be more clever about removing the item(s) (and get the nifty animations)
			var count = args.OldItems.Count;
			Count -= count;

			Update(c => c.DeleteItems(CreateIndexesFrom(startIndex, count)), args);
		}

		void Replace(NotifyCollectionChangedEventArgs args)
		{
			var newCount = args.NewItems.Count;

			if (newCount == args.OldItems.Count)
			{
				var startIndex = args.NewStartingIndex > -1 ? args.NewStartingIndex : IndexOf(args.NewItems[0]);

				// We are replacing one set of items with a set of equal size; we can do a simple item range update

				Update(c => c.ReloadItems(CreateIndexesFrom(startIndex, newCount)), args);
				return;
			}

			// The original and replacement sets are of unequal size; this means that everything currently in view will 
			// have to be updated. So we just have to use ReloadData and let the UICollectionView update everything
			Reload();
		}

		void Move(NotifyCollectionChangedEventArgs args)
		{
			var count = args.NewItems.Count;

			if (count == 1)
			{
				// For a single item, we can use MoveItem and get the animation
				var oldPath = NSIndexPath.Create(_section, args.OldStartingIndex);
				var newPath = NSIndexPath.Create(_section, args.NewStartingIndex);

				Update(c => c.MoveItem(oldPath, newPath), args);
				return;
			}

			var start = Math.Min(args.OldStartingIndex, args.NewStartingIndex);
			var end = Math.Max(args.OldStartingIndex, args.NewStartingIndex) + count;

			Update(c => c.ReloadItems(CreateIndexesFrom(start, end - start)), args);
		}

		internal int ItemsCount()
		{
			if (_deferredItems is not null)
				return _deferredItems.Count;

			return LiveItemsCount();
		}

		int LiveItemsCount()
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
			if (_deferredItems is not null)
				return (index >= 0 && index < _deferredItems.Count) ? _deferredItems[index] : null;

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

		internal int IndexOf(object item)
		{
			if (_deferredItems is not null)
				return _deferredItems.IndexOf(item);

			if (_itemsSource is IList list)
				return list.IndexOf(item);

			int count = 0;
			foreach (var i in _itemsSource)
			{
				if (Equals(i, item))
					return count;
				count++;
			}

			return -1;
		}

		internal bool UpdateItemTapEnabled(bool enabled)
		{
			if (_itemsSource is IList || _grouped || (_deferredItems is not null) == enabled)
				return false;

			_deferredItems = enabled ? MaterializeItems() : null;
			ReconcileCountForReload();
			return true;
		}

		internal void ReconcileCountForReload()
		{
			RefreshChangeSubscription();
			Count = ItemsCount();
		}

		internal void ReconcileSuppressedChangesForReload()
		{
			// UIKit can request new rows before the caller resumes notifications.
			if (Volatile.Read(ref _observationState) == ObservationPausedWithChanges && !_disposed &&
				Interlocked.CompareExchange(ref _observationState, ObservationPaused, ObservationPausedWithChanges) == ObservationPausedWithChanges)
				RefreshAfterSuppressedChanges();
		}

		void RefreshAfterSuppressedChanges()
		{
			var materialized = _deferredItems is not null;
			var groupedSnapshot = _groupedSource?.TryGetTarget(out var grouped) == true &&
				grouped.InvalidateDeferredGroup(_section, _itemsSource);
			if (!materialized && !groupedSnapshot)
				return;

			// The caller owns the native reload, but it must see the current projection.
			RefreshChangeSubscription();
			if (materialized)
				_deferredItems = MaterializeItems();
			Count = ItemsCount();
		}

		void RefreshChangeSubscription()
		{
			// The reload already includes pending edits, even if the notification is still
			// in an earlier subscriber. Only the new proxy can update the new snapshot.
			InvalidateQueuedChanges();
			WeakEventProxyFinalizer.Untrack(_weakEventProxyFinalizer, _collectionChangedProxy);
			_collectionChangedProxy.Unsubscribe();
			_collectionChangedProxy = new((INotifyCollectionChanged)_itemsSource, _collectionChangedHandler);
			WeakEventProxyFinalizer.Track(ref _weakEventProxyFinalizer, _collectionChangedProxy);
		}

		void InvalidateQueuedChanges() => Interlocked.Increment(ref _snapshotVersion);

		List<object> MaterializeItems()
		{
			var items = new List<object>();
			foreach (var item in _itemsSource)
				items.Add(item);
			return items;
		}

		void Update(Action<UICollectionView> update, NotifyCollectionChangedEventArgs args)
		{
			if (!_collectionViewController.TryGetTarget(out var controller))
				return;

			var collectionView = controller.CollectionView;
			if (collectionView.Hidden)
			{
				return;
			}

			OnCollectionViewUpdating(args);
			var observer = controller as IItemsUpdateObserver;
			observer?.ItemsUpdating();
			try
			{
				update(collectionView);
			}
			finally
			{
				observer?.ItemsUpdated();
			}
			OnCollectionViewUpdated(args);
		}

		void OnCollectionViewUpdating(NotifyCollectionChangedEventArgs args)
		{
			CollectionViewUpdating?.Invoke(this, args);
		}

		void OnCollectionViewUpdated(NotifyCollectionChangedEventArgs args)
		{
			if (!ApplicationModel.MainThread.IsMainThread)
			{
				MainThreadDispatch.BeginInvokeOnMainThread((Source: this, Args: args),
					static state => state.Source.CollectionViewUpdated?.Invoke(state.Source, state.Args));
			}
			else
			{
				CollectionViewUpdated?.Invoke(this, args);
			}
		}
	}
}
