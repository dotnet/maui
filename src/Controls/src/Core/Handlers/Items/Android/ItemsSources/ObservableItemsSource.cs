#nullable disable
using System;
using System.Collections;
using System.Collections.Specialized;
using System.Threading;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	internal class ObservableItemsSource : IItemsViewSource, IObservableItemsViewSource
	{
		readonly IEnumerable _itemsSource;
		readonly bool _disposeItemsSource;
		readonly BindableObject _container;
		readonly ICollectionChangedNotifier _notifier;
		readonly WeakNotifyCollectionChangedProxy _proxy = new();
		readonly NotifyCollectionChangedEventHandler _collectionChanged;
		long _itemsCount = -1;
		int _collectionVersion;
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
			// A subscriber registered before this proxy observes a mutation before our version
			// changes. Search the live sequence instead of a cached count in that callback.
			if (_itemsSource is not IList)
			{
				int version = Volatile.Read(ref _collectionVersion);
				int position = 0;
				int foundPosition = -1;
				foreach (object candidate in _itemsSource)
				{
					if (foundPosition < 0 && (candidate == item || (candidate != null && item != null && candidate.Equals(item))))
						foundPosition = position;
					position++;
				}

				// Only cache this result if no proxy-observed mutation occurred during enumeration.
				// This is still useful in an earlier subscriber, because the proxy has not incremented
				// its version yet and the caller's immediate ItemCount gate must see the live count.
				if (Volatile.Read(ref _collectionVersion) == version)
					Interlocked.Exchange(ref _itemsCount, ((long)version << 32) | (uint)position);
				return foundPosition < 0 ? -1 : AdjustPositionForHeader(foundPosition);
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
			// Reordering suppresses notifications, not changes to the underlying source.
			Interlocked.Increment(ref _collectionVersion);

			if (!ObserveChanges)
			{
				return;
			}

			_container.Dispatcher.DispatchIfRequired(() => CollectionChanged(args));
		}

		void CollectionChanged(NotifyCollectionChangedEventArgs args)
		{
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
					_notifier.NotifyDataSetChanged();
					break;
				default:
					throw new ArgumentOutOfRangeException();
			}
			CollectionItemsSourceChanged?.Invoke(this, args);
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
			var end = AdjustPositionForHeader(Math.Max(args.OldStartingIndex, args.NewStartingIndex) + count);
			_notifier.NotifyItemRangeChanged(this, start, end);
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

		void Replace(NotifyCollectionChangedEventArgs args)
		{
			var startIndex = args.NewStartingIndex > -1 ? args.NewStartingIndex : _itemsSource.IndexOf(args.NewItems[0]);
			startIndex = AdjustPositionForHeader(startIndex);
			var newCount = args.NewItems.Count;

			if (newCount == args.OldItems.Count)
			{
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
			if (_itemsSource is ICollection collection)
				return collection.Count;

			int version = Volatile.Read(ref _collectionVersion);
			long cached = Interlocked.Read(ref _itemsCount);
			if ((int)(cached >> 32) == version)
				return (int)cached;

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
			// A notification during enumeration must not make this count valid for the new version.
			Interlocked.Exchange(ref _itemsCount, ((long)version << 32) | (uint)count);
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
