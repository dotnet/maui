#nullable disable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Threading;
using Foundation;
using UIKit;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	internal class ObservableGroupedSource : IObservableItemsViewSource
	{
		readonly WeakReference<UICollectionViewController> _collectionViewController;
		UICollectionView _collectionView => _collectionViewController.TryGetTarget(out var controller) ? controller.CollectionView : null;
		readonly IList _liveGroupSource;
		// Native reloads use the displayed section order until this source applies an outer notification.
		IList _appliedGroupSource;
		int _queuedOuterChanges;
		int _outerSnapshotVersion;
		volatile bool _observeChanges = true;
		volatile bool _ignoredOuterChanges;
		// Set when a native reload applied live groups this source hasn't been notified of yet.
		bool _reloadAppliedUnnotifiedGroups;
		IList _groupSource => _ignoredOuterChanges ? _liveGroupSource : _appliedGroupSource ?? _liveGroupSource;
		WeakReference<ObservableGroupedSource> _weakSelf;
		readonly WeakNotifyCollectionChangedProxy _collectionChangedProxy = new();
		readonly NotifyCollectionChangedEventHandler _collectionChangedHandler;
		WeakEventProxyFinalizer _weakEventProxyFinalizer;
		bool _disposed;
		readonly Dictionary<int, ObservableItemsSource> _groups = new();
		Dictionary<int, (object Group, ListSource Items)> _deferredGroups;
		volatile bool _materializeDeferredGroups;

		internal bool MaterializesDeferredGroups => _materializeDeferredGroups;

		public ObservableGroupedSource(IEnumerable groupSource, UICollectionViewController collectionViewController, bool materializeDeferredGroups)
		{
			_collectionViewController = new(collectionViewController);
			_liveGroupSource = groupSource as IList ?? new ListSource(groupSource);
			if (_liveGroupSource is INotifyCollectionChanged)
				_appliedGroupSource = new ArrayList(_liveGroupSource);
			_materializeDeferredGroups = materializeDeferredGroups;
			_collectionChangedHandler = CollectionChanged;

			if (_liveGroupSource is INotifyCollectionChanged incc)
			{
				_collectionChangedProxy.Subscribe(incc, _collectionChangedHandler);
				WeakEventProxyFinalizer.Track(ref _weakEventProxyFinalizer, _collectionChangedProxy);
			}

			_groupCount = GroupsCount();
			ResetGroupTracking();

			if (_appliedGroupSource is not null && _collectionView is ReloadAwareCollectionView collectionView)
				collectionView.GroupedSource = _weakSelf ??= new(this);
		}

		public object this[NSIndexPath indexPath]
		{
			get
			{
				return GetGroupItemAt(indexPath.Section, (int)indexPath.Item);
			}
		}

		int _groupCount = 0;

		public int GroupCount => _ignoredOuterChanges ? GroupsCount() : _groupCount;

		public int ItemCount
		{
			get
			{
				var total = 0;

				for (int n = 0; n < _groupSource.Count; n++)
				{
					total += GetGroupCount(n);
				}

				return total;
			}
		}

		/// <summary>
		/// Returns the same result as <c>ItemCount == 0</c>, but stops at the first group that has
		/// an item instead of counting every item in every group.
		/// </summary>
		internal bool HasNoItems()
		{
			// Reading a group can materialize or invalidate deferred group snapshots. Only skip
			// groups when that read would have no side effects; otherwise count every group.
			if (_materializeDeferredGroups || _deferredGroups is { Count: > 0 })
				return ItemCount == 0;

			var groups = _groupSource;
			for (int n = 0; n < groups.Count; n++)
			{
				switch (groups[n])
				{
					case IList list:
						if (list.Count > 0)
							return false;
						break;
					case IEnumerable enumerable:
						var enumerator = enumerable.GetEnumerator();
						try
						{
							if (enumerator.MoveNext())
								return false;
						}
						finally
						{
							(enumerator as IDisposable)?.Dispose();
						}
						break;
				}
			}

			return true;
		}

		public bool ObserveChanges
		{
			get => _observeChanges;
			set
			{
				if (_observeChanges == value)
					return;

				if (value && _ignoredOuterChanges && !_disposed)
					RefreshAppliedGroupsForReload();
				_observeChanges = value;
			}
		}

		void RefreshAppliedGroupsForReload()
		{
			// The caller owns the native reload. Keep any unchanged deferred rows
			// while replacing child subscriptions for groups that changed.
			_appliedGroupSource = new ArrayList(_liveGroupSource);
			_ignoredOuterChanges = false;
			ReconcileDeferredGroups(followMovedGroups: true);
			ResetGroupTracking(keepUnchangedSections: true, followMovedGroups: true);
			_groupCount = GroupsCount();
		}

		internal void ReconcileOuterGroupsForReload()
		{
			// A reload while notifications are queued must still use the applied section order.
			if (_disposed || _ignoredOuterChanges || _appliedGroupSource is not { } applied ||
				Volatile.Read(ref _queuedOuterChanges) != 0)
				return;

			if (applied.Count == _liveGroupSource.Count)
			{
				var index = 0;
				while (index < applied.Count && IsSameGroup(applied[index], _liveGroupSource[index]))
					index++;

				if (index == applied.Count)
					return;
			}

			RefreshAppliedGroupsForReload();
			_reloadAppliedUnnotifiedGroups = true;
		}

		public NSIndexPath GetIndexForItem(object item)
		{
			for (int i = 0; i < _groupSource.Count; i++)
			{
				var j = IndexInGroup(item, GetGroupItems(i));

				if (j == -1)
				{
					continue;
				}

				return NSIndexPath.Create(i, j);
			}

			return NSIndexPath.Create(-1, -1);
		}

		public object Group(NSIndexPath indexPath)
		{
			return Group(indexPath.Section);
		}

		internal object Group(nint section)
		{
			return _groupSource[(int)section];
		}

		internal int IndexOfGroup(object group) => _groupSource.IndexOf(group);

		public IItemsViewSource GroupItemsViewSource(NSIndexPath indexPath)
		{
			return _groups.GetValueOrDefault(indexPath.Section);
		}

		public int ItemCountInGroup(nint group)
		{
			if (_materializeDeferredGroups && _groups.TryGetValue((int)group, out var child))
				child.ReconcileSuppressedChangesForReload();

			return GetGroupCount((int)group);
		}

		public void Dispose()
		{
			Dispose(true);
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
				_appliedGroupSource = null;
				InvalidateDeferredGroups();
				ClearGroupTracking();
				WeakEventProxyFinalizer.Untrack(_weakEventProxyFinalizer, _collectionChangedProxy);
				_collectionChangedProxy.Unsubscribe();
			}
		}

		void ClearGroupTracking()
		{
			foreach (var child in _groups.Values)
				child.Dispose();
			_groups.Clear();
		}

		internal void InvalidateDeferredGroups() => _deferredGroups?.Clear();

		internal void ReconcileDeferredGroups() => ReconcileDeferredGroups(followMovedGroups: false);

		void ReconcileDeferredGroups(bool followMovedGroups)
		{
			if (_deferredGroups is null)
				return;

			if (followMovedGroups)
			{
				// The reload shows sections that no notification has described yet, so a
				// group that moved must keep the rows it has already displayed.
				var previous = _deferredGroups;
				_deferredGroups = new(previous.Count);
				foreach (var (index, snapshot) in previous)
				{
					var section = FindMovedGroup(snapshot.Group, index, _deferredGroups);
					if (section >= 0)
						_deferredGroups.Add(section, snapshot);
				}
				return;
			}

			// Dictionary.Remove does not invalidate its enumerator on .NET.
			foreach (var (index, snapshot) in _deferredGroups)
			{
				if (index >= _groupSource.Count || !IsSameGroup(snapshot.Group, _groupSource[index]))
					_deferredGroups.Remove(index);
			}
		}

		int FindMovedGroup<T>(object group, int previousSection, Dictionary<int, T> claimed)
		{
			if (previousSection < _groupSource.Count && !claimed.ContainsKey(previousSection) &&
				IsSameGroup(group, _groupSource[previousSection]))
				return previousSection;

			for (var section = 0; section < _groupSource.Count; section++)
			{
				if (!claimed.ContainsKey(section) && IsSameGroup(group, _groupSource[section]))
					return section;
			}

			return -1;
		}

		void UpdateDeferredGroupIndices(NotifyCollectionChangedEventArgs args)
		{
			if (_deferredGroups is not { Count: > 0 })
				return;

			if (args.Action == NotifyCollectionChangedAction.Reset)
				return;

			var previous = _deferredGroups;
			_deferredGroups = new(previous.Count);
			foreach (var (index, snapshot) in previous)
			{
				var newPosition = MoveGroupIndex(index, args);
				if (newPosition >= 0)
					_deferredGroups.Add(newPosition, snapshot);
			}
		}

		static int MoveGroupIndex(int index, NotifyCollectionChangedEventArgs args)
		{
			var oldIndex = args.OldStartingIndex;
			var newIndex = args.NewStartingIndex;
			var oldCount = args.OldItems?.Count ?? 0;
			var newCount = args.NewItems?.Count ?? 0;
			if (args.Action == NotifyCollectionChangedAction.Reset ||
				(oldCount > 0 && oldIndex < 0) || (newCount > 0 && newIndex < 0))
				return -1;

			if (oldCount > 0 && index >= oldIndex)
			{
				if (index - oldIndex < oldCount)
					return args.Action == NotifyCollectionChangedAction.Move ? newIndex + index - oldIndex : -1;

				index -= oldCount;
			}

			return newCount > 0 && index >= newIndex ? index + newCount : index;
		}

		internal bool UpdateItemTapEnabled(bool enabled)
		{
			if (_materializeDeferredGroups == enabled)
				return false;

			_materializeDeferredGroups = enabled;
			InvalidateDeferredGroups();
			foreach (var group in _groupSource)
			{
				if (IsDeferredGroup(group))
				{
					foreach (var child in _groups.Values)
						child.ReconcileCountForReload();

					return true;
				}
			}

			return false;
		}

		void ResetGroupTracking(NotifyCollectionChangedEventArgs change = null, bool keepUnchangedSections = false, bool followMovedGroups = false)
		{
			if (!_collectionViewController.TryGetTarget(out var controller))
				return;

			Dictionary<int, ObservableItemsSource> retained = null;
			// Preserve the child that owns pending notifications when its section survives.
			foreach (var (oldSection, previous) in _groups)
			{
				var section = change is not null ? MoveGroupIndex(oldSection, change) : keepUnchangedSections ? oldSection : -1;
				if (followMovedGroups && previous.GroupSource is { } previousGroup)
					section = FindMovedGroup(previousGroup, oldSection, retained ??= new());
				if (section >= 0 && (keepUnchangedSections || _deferredGroups?.ContainsKey(section) == true))
					(retained ??= new()).Add(section, previous);
				else
					previous.Dispose();
			}
			_groups.Clear();

			for (int n = 0; n < _groupSource.Count; n++)
			{
				var group = _groupSource[n];

				if (group is INotifyCollectionChanged && group is IEnumerable list && group is not string)
				{
					if (retained?.Remove(n, out var previous) == true)
					{
						if (previous.TryReuseGroup(list, n, keepUnchangedSections))
						{
							_groups.Add(n, previous);
							continue;
						}
						previous.Dispose();
					}

					_weakSelf ??= new(this);
					_groups.Add(n, new ObservableItemsSource(list, controller, n, _weakSelf));
				}
			}

			if (retained is not null)
			{
				foreach (var previous in retained.Values)
					previous.Dispose();
			}
		}

		void InvalidateDeferredGroup(int index) => _deferredGroups?.Remove(index);

		internal bool InvalidateDeferredGroup(int index, IEnumerable group) =>
			_deferredGroups?.TryGetValue(index, out var snapshot) == true &&
			IsSameGroup(snapshot.Group, group) && _deferredGroups.Remove(index);

		internal bool DeferredGroupNeedsReload(int index, IEnumerable group, NotifyCollectionChangedEventArgs change,
			DeferredItemsSnapshot.CapturedChange captured)
		{
			if (_deferredGroups is null || !_deferredGroups.TryGetValue(index, out var snapshot) ||
				!IsSameGroup(snapshot.Group, group))
				return false;

			if (snapshot.Items.TryUpdateSnapshot(group, change, captured))
				return false;

			if (captured.Replacement is { } replacement)
				_deferredGroups[index] = (snapshot.Group, new ListSource((IList)replacement));
			else
				InvalidateDeferredGroup(index);
			return true;
		}

		void CollectionChanged(object sender, NotifyCollectionChangedEventArgs args)
		{
			if (!ObserveChanges)
			{
				// The caller can reload against the live groups even before re-enabling
				// observation. Queued edits must not replay against that source.
				Interlocked.Increment(ref _outerSnapshotVersion);
				_ignoredOuterChanges = true;
				return;
			}

			var reloadAppliedChange = _reloadAppliedUnnotifiedGroups;
			_reloadAppliedUnnotifiedGroups = false;
			var snapshotVersion = Volatile.Read(ref _outerSnapshotVersion);
			var onMainThread = ApplicationModel.MainThread.IsMainThread;
			var outerChangePending = Volatile.Read(ref _queuedOuterChanges) != 0;
			if (!onMainThread || outerChangePending)
			{
				Interlocked.Increment(ref _queuedOuterChanges);
				var dispatched = false;
				try
				{
					// The child adapters must be reconciled against the sections this edit produced.
					var groups = new ArrayList(_liveGroupSource);
					// Queue later UI-thread edits behind snapshots already awaiting dispatch.
					// The callback is static so that the synchronous path below doesn't allocate a closure.
					MainThreadDispatch.BeginInvokeOnMainRunLoop((Source: this, Args: args, Groups: groups, SnapshotVersion: snapshotVersion),
						static state => state.Source.ApplyDispatchedChange(state.Args, state.Groups, state.SnapshotVersion));
					dispatched = true;
				}
				finally
				{
					if (!dispatched)
						Interlocked.Decrement(ref _queuedOuterChanges);
				}
			}
			else
			{
				if (_appliedGroupSource is not null)
				{
					// A reload in an earlier subscriber of this notification has already shown its sections.
					if (reloadAppliedChange && AppliedGroupsMatchLive())
						return;

					SyncNativeCountsBeforeChange(args);
					_appliedGroupSource = new ArrayList(_liveGroupSource);
				}
				CollectionChanged(args);
			}
		}

		bool AppliedGroupsMatchLive()
		{
			var applied = _appliedGroupSource;
			if (applied.Count != _liveGroupSource.Count)
				return false;

			for (var index = 0; index < applied.Count; index++)
			{
				if (!IsSameGroup(applied[index], _liveGroupSource[index]))
					return false;
			}

			return true;
		}

		// A reload leaves UICollectionView's counts to be read again. Read them while the applied
		// sections are still those before the change, so the batch update starts from them.
		void SyncNativeCountsBeforeChange(NotifyCollectionChangedEventArgs args)
		{
			if (args.Action != NotifyCollectionChangedAction.Remove && args.Action != NotifyCollectionChangedAction.Reset &&
				_collectionViewController.TryGetTarget(out var controller))
			{
				UpdateSection(controller.CollectionView);
			}
		}

		void ApplyDispatchedChange(NotifyCollectionChangedEventArgs args, IList groups, int snapshotVersion)
		{
			try
			{
				if (_disposed || snapshotVersion != _outerSnapshotVersion)
					return;

				SyncNativeCountsBeforeChange(args);
				_appliedGroupSource = groups;
				CollectionChanged(args);
			}
			finally
			{
				Interlocked.Decrement(ref _queuedOuterChanges);
			}
		}

		void CollectionChanged(NotifyCollectionChangedEventArgs args)
		{
			if (_disposed || !_collectionViewController.TryGetTarget(out var controller))
				return;

			if (_deferredGroups is { Count: > 0 } &&
				((args.OldItems?.Count > 0 && args.OldStartingIndex < 0) ||
				 (args.NewItems?.Count > 0 && args.NewStartingIndex < 0)))
			{
				InvalidateDeferredGroups();
				Reload();
				return;
			}

			UpdateDeferredGroupIndices(args);

			// Force UICollectionView to get the internal accounting straight
			var collectionView = controller.CollectionView;
			// For Remove and Reset, the source has already changed while UICollectionView still has its old sections.
			if (args.Action != NotifyCollectionChangedAction.Remove && args.Action != NotifyCollectionChangedAction.Reset)
			{
				UpdateSection(collectionView);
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
					InvalidateDeferredGroups();
					Reload(true);
					break;
				default:
					throw new ArgumentOutOfRangeException();
			}

			// Calculate section and item counts after processing changes  
			// to ensure UICollectionView reflects the updated state 
			UpdateSection(collectionView);
		}

		void UpdateSection(UICollectionView collectionView)
		{
			if (!collectionView.Hidden)
			{
				var numberOfSections = collectionView.NumberOfSections();
				for (int section = 0; section < numberOfSections; section++)
				{
					collectionView.NumberOfItemsInSection(section);
				}
			}
		}
		void Reload(bool collectionWasReset = false, NotifyCollectionChangedEventArgs change = null)
		{
			ResetGroupTracking(change);

			_groupCount = GroupsCount();

			_collectionView.ReloadData();
			if (collectionWasReset)
			{
				_collectionView.LayoutIfNeeded();
			}

			_collectionView.CollectionViewLayout.InvalidateLayout();
		}

		NSIndexSet CreateIndexSetFrom(int startIndex, int count)
		{
			return NSIndexSet.FromNSRange(new NSRange(startIndex, count));
		}

		bool NotLoadedYet()
		{
			if (!_collectionViewController.TryGetTarget(out var controller))
				return false;
			// If the UICollectionView hasn't actually been loaded, then calling InsertSections or DeleteSections is 
			// going to crash or get in an unusable state; instead, ReloadData should be used
			return !controller.IsViewLoaded || controller.View.Window == null;
		}

		void Add(NotifyCollectionChangedEventArgs args)
		{
			if (NotLoadedYet())
			{
				Reload(change: args);
				return;
			}

			// Only count items that are actual groups (IEnumerable but not string); flat scalar items
			// must not increment _groupCount or trigger InsertSections on UICollectionView.
			// string implements IEnumerable<char> but represents a scalar value, not a group.
			int count = 0;

			foreach (var item in args.NewItems)
			{
				if (item is IEnumerable and not string)
				{
					count++;
				}
			}

			// None of the new items are groups; no section changes needed
			if (count == 0)
			{
				return;
			}

			var startIndex = args.NewStartingIndex > -1 ? args.NewStartingIndex : _groupSource.IndexOf(args.NewItems[0]);
			_groupCount += count;

			// Adding a group will change the section index for all subsequent groups, so the easiest thing to do
			// is to reset all the group tracking to get it up-to-date
			ResetGroupTracking(args);

			// Queue up the updates to the UICollectionView
			Update(() => _collectionView.InsertSections(CreateIndexSetFrom(startIndex, count)));
		}

		void Remove(NotifyCollectionChangedEventArgs args)
		{
			var startIndex = args.OldStartingIndex;

			if (startIndex < 0)
			{
				// INCC implementation isn't giving us enough information to know where the removed items were in the
				// collection. So the best we can do is a complete reload
				Reload();
				return;
			}

			if (ReloadRequired())
			{
				Reload(change: args);
				return;
			}

			// Only count items that are actual groups (IEnumerable but not string); flat scalar items
			// must not decrement _groupCount or trigger DeleteSections for sections that were never created.
			int count = 0;

			foreach (var item in args.OldItems)
			{
				if (item is IEnumerable and not string)
				{
					count++;
				}
			}

			// None of the removed items are groups; no section changes needed
			if (count == 0)
			{
				return;
			}

			// Removing a group will change the section index for all subsequent groups, so the easiest thing to do
			// is to reset all the group tracking to get it up-to-date
			ResetGroupTracking(args);

			// Since we have a start index, we can be more clever about removing the item(s) (and get the nifty animations)
			_groupCount -= count;

			// Queue up the updates to the UICollectionView
			Update(() => _collectionView.DeleteSections(CreateIndexSetFrom(startIndex, count)));
		}

		void Replace(NotifyCollectionChangedEventArgs args)
		{
			var newCount = args.NewItems.Count;

			if (newCount == args.OldItems.Count)
			{
				ResetGroupTracking(args);

				var startIndex = args.NewStartingIndex > -1 ? args.NewStartingIndex : _groupSource.IndexOf(args.NewItems[0]);

				// We are replacing one set of items with a set of equal size; we can do a simple item range update
				Update(() => _collectionView.ReloadSections(CreateIndexSetFrom(startIndex, newCount)));
				return;
			}

			// The original and replacement sets are of unequal size; this means that everything currently in view will 
			// have to be updated. So we just have to use ReloadData and let the UICollectionView update everything
			Reload(change: args);
		}

		void Move(NotifyCollectionChangedEventArgs args)
		{
			var count = args.NewItems.Count;

			ResetGroupTracking(args);

			if (count == 1)
			{
				// For a single item, we can use MoveSection and get the animation
				Update(() => _collectionView.MoveSection(args.OldStartingIndex, args.NewStartingIndex));
				return;
			}

			var start = Math.Min(args.OldStartingIndex, args.NewStartingIndex);
			var end = Math.Max(args.OldStartingIndex, args.NewStartingIndex) + count;

			Update(() => _collectionView.ReloadSections(CreateIndexSetFrom(start, end)));
		}

		object GetGroupItems(int groupIndex)
		{
			var group = _groupSource[groupIndex];
			if (!_materializeDeferredGroups || group is not IEnumerable items || !IsDeferredGroup(group))
			{
				InvalidateDeferredGroup(groupIndex);
				return group;
			}

			// A deferred group may produce different item instances on every enumeration.
			// Index by occurrence so a group boxed by an IList indexer keeps its displayed rows.
			_deferredGroups ??= new();
			if (!_deferredGroups.TryGetValue(groupIndex, out var snapshot) || !IsSameGroup(snapshot.Group, group))
			{
				// First materialization already includes edits waiting for their main-thread callbacks.
				var child = group is INotifyCollectionChanged &&
					_groups.TryGetValue(groupIndex, out var candidate) &&
					candidate.BeginDeferredGroupMaterialization(items) ? candidate : null;
				snapshot = (group, new ListSource(items));
				_deferredGroups[groupIndex] = snapshot;
				child?.SetDeferredGroupCount(snapshot.Items.Count);
			}

			return snapshot.Items;
		}

		internal static bool IsSameGroup(object expected, object current) =>
			ReferenceEquals(expected, current) || (expected is ValueType && Equals(expected, current));

		static bool IsDeferredGroup(object group) => group is IEnumerable and not (IList or string);

		int GetGroupCount(int groupIndex)
		{
			switch (GetGroupItems(groupIndex))
			{
				case IList list:
					return list.Count;
				case IEnumerable enumerable:
					var count = 0;
					var enumerator = enumerable.GetEnumerator();
					while (enumerator.MoveNext())
					{
						count += 1;
					}
					return count;
			}

			return 0;
		}

		object GetGroupItemAt(int groupIndex, int index)
		{
			switch (GetGroupItems(groupIndex))
			{
				case IList list:
					return list[index];
				case IEnumerable enumerable:
					var count = -1;
					var enumerator = enumerable.GetEnumerator();

					do
					{
						enumerator.MoveNext();
						count += 1;
					}
					while (count < index);

					return enumerator.Current;
			}

			return null;
		}

		int IndexInGroup(object item, object group)
		{
			switch (group)
			{
				case IList list:
					return list.IndexOf(item);
				case IEnumerable enumerable:
					var enumerator = enumerable.GetEnumerator();
					var index = 0;
					while (enumerator.MoveNext())
					{
						if (Equals(enumerator.Current, item))
						{
							return index;
						}

						index++;
					}
					return -1;
			}

			return -1;
		}

		bool ReloadRequired()
		{
			// If the UICollectionView has never been loaded, or doesn't yet have any sections, any insert/delete operations 
			// are gonna crash hard. We'll need to reload the data instead.

			return NotLoadedYet()
				|| _collectionView.NumberOfSections() == 0;
		}

		void Update(Action update)
		{
			if (_collectionView.Hidden)
			{
				return;
			}

			var observer = _collectionViewController.TryGetTarget(out var controller) ? controller as IItemsUpdateObserver : null;
			observer?.ItemsUpdating();
			try
			{
				update();
			}
			finally
			{
				observer?.ItemsUpdated();
			}
		}

		int GroupsCount()
		{
			int count = 0;
			if (_groupSource is IList list)
			{
				foreach (var group in list)
				{
					// Accept any IEnumerable except string (string implements IEnumerable<char>
					// but represents a scalar value, not a group).
					if (group is IEnumerable and not string)
					{
						count++;
					}
				}
				return count;
			}

			foreach (var item in _groupSource)
			{
				if (item is IEnumerable and not string)
				{
					count++;
				}
			}
			return count;
		}
	}
}
