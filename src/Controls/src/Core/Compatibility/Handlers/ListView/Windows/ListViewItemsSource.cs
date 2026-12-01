#nullable disable
using System;
using System.Collections;
using System.Collections.ObjectModel;
using System.Collections.Specialized;

namespace Microsoft.Maui.Controls.Platform.Compatibility
{
	// Keep the collection crossing the WinRT ABI in this assembly so CsWinRT can generate its vtables.
	internal sealed partial class ListViewItemsSource : ObservableCollection<object>, IDisposable
	{
		IEnumerable _source;
		readonly bool _grouped;
		readonly WeakNotifyCollectionChangedProxy _proxy;
		readonly NotifyCollectionChangedEventHandler _collectionChanged;

		internal ListViewItemsSource(IEnumerable source, bool grouped = false)
		{
			_source = source;
			_grouped = grouped;
			ResetItems();

			if (source is INotifyCollectionChanged observable)
			{
				_collectionChanged = OnCollectionChanged;
				_proxy = new WeakNotifyCollectionChangedProxy(observable, _collectionChanged);
			}
		}

		~ListViewItemsSource() => _proxy?.Unsubscribe();

		internal IEnumerable Source => _source;

		internal bool IsGrouped => _grouped;

		object Wrap(object item) => _grouped && item is IEnumerable group ? new ListViewItemsSource(group) : item;

		void DisposeItem(object item)
		{
			if (_grouped && item is ListViewItemsSource group)
				group.Dispose();
		}

		void ResetItems()
		{
			for (var i = 0; i < Count; i++)
				DisposeItem(this[i]);

			Clear();
			if (_source != null)
			{
				foreach (var item in _source)
					Add(Wrap(item));
			}
		}

		void OnCollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
		{
			switch (e.Action)
			{
				case NotifyCollectionChangedAction.Add when e.NewStartingIndex >= 0:
					for (var i = 0; i < e.NewItems.Count; i++)
						Insert(e.NewStartingIndex + i, Wrap(e.NewItems[i]));
					break;
				case NotifyCollectionChangedAction.Remove when e.OldStartingIndex >= 0:
					for (var i = 0; i < e.OldItems.Count; i++)
					{
						DisposeItem(this[e.OldStartingIndex]);
						RemoveAt(e.OldStartingIndex);
					}
					break;
				case NotifyCollectionChangedAction.Replace when e.NewStartingIndex >= 0 && e.NewItems.Count == e.OldItems.Count:
					for (var i = 0; i < e.NewItems.Count; i++)
					{
						var index = e.NewStartingIndex + i;
						DisposeItem(this[index]);
						this[index] = Wrap(e.NewItems[i]);
					}
					break;
				case NotifyCollectionChangedAction.Move when e.OldStartingIndex >= 0 && e.NewStartingIndex >= 0:
					if (e.OldStartingIndex < e.NewStartingIndex)
					{
						for (var i = e.OldItems.Count - 1; i >= 0; i--)
							Move(e.OldStartingIndex + i, e.NewStartingIndex + i);
					}
					else
					{
						for (var i = 0; i < e.OldItems.Count; i++)
							Move(e.OldStartingIndex + i, e.NewStartingIndex + i);
					}
					break;
				default:
					ResetItems();
					break;
			}
		}

		public void Dispose()
		{
			_proxy?.Unsubscribe();
			for (var i = 0; i < Count; i++)
				DisposeItem(this[i]);
			_source = null;
			GC.SuppressFinalize(this);
		}
	}
}
