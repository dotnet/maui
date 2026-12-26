#nullable disable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;

namespace Microsoft.Maui.Controls
{
	// Used by the SelectableItemsView to keep track of (and respond to changes in) the SelectedItems property
	internal class SelectionList : IList<object>
	{
		static readonly IList<object> s_empty = new List<object>(0);
		readonly SelectableItemsView _selectableItemsView;
		readonly IList<object> _internal;
		readonly WeakNotifyCollectionChangedProxy _proxy;
		readonly NotifyCollectionChangedEventHandler _collectionChangedHandler;
		// Unsubscribes _proxy once this list is collected. Only created alongside _proxy, so a SelectionList
		// that wraps no INotifyCollectionChanged (e.g. the SelectedItems default value) is not finalizable.
		readonly WeakEventProxyFinalizer _proxyFinalizer;
		// Snapshot of the selection before the latest change. When we own _internal (no items were passed in),
		// it can only change through this class, so the snapshot of the initially empty list is created lazily.
		IList<object> _shadow;
		bool _externalChange;

		public SelectionList(SelectableItemsView selectableItemsView, IList<object> items = null)
		{
			_selectableItemsView = selectableItemsView ?? throw new ArgumentNullException(nameof(selectableItemsView));

			if (items is null)
			{
				_internal = new List<object>();
				return;
			}

			_internal = items;
			_shadow = Copy();

			// Subscribe via a weak proxy so a long-lived user collection (e.g. an ObservableCollection
			// stored in a ViewModel) does not keep this SelectionList - and through it the
			// SelectableItemsView/page - rooted in memory. See issue #35497.
			if (items is INotifyCollectionChanged incc)
			{
				_collectionChangedHandler = OnCollectionChanged;
				_proxy = new WeakNotifyCollectionChangedProxy(incc, _collectionChangedHandler);
				WeakEventProxyFinalizer.Track(ref _proxyFinalizer, _proxy);
			}
		}

		IList<object> Shadow => _shadow ??= new List<object>();

		public object this[int index] { get => _internal[index]; set => _internal[index] = value; }

		public int Count => _internal.Count;

		public bool IsReadOnly => false;

		// Other IList implementations may use a custom Contains policy.
		internal bool UsesDefaultContains => _internal is object[] ||
			_internal.GetType() == typeof(List<object>) ||
			_internal.GetType() == typeof(ObservableCollection<object>);

		public void Add(object item)
		{
			_externalChange = true;
			_internal.Add(item);
			_externalChange = false;

			_selectableItemsView.SelectedItemsPropertyChanged(Shadow, _internal);
			Shadow.Add(item);
		}

		public void Clear()
		{
			_externalChange = true;
			_internal.Clear();
			_externalChange = false;

			_selectableItemsView.SelectedItemsPropertyChanged(Shadow, s_empty);
			Shadow.Clear();
		}

		public bool Contains(object item)
		{
			return _internal.Contains(item);
		}

		public void CopyTo(object[] array, int arrayIndex)
		{
			_internal.CopyTo(array, arrayIndex);
		}

		public IEnumerator<object> GetEnumerator()
		{
			return _internal.GetEnumerator();
		}

		public int IndexOf(object item)
		{
			return _internal.IndexOf(item);
		}

		public void Insert(int index, object item)
		{
			_externalChange = true;
			_internal.Insert(index, item);
			_externalChange = false;

			_selectableItemsView.SelectedItemsPropertyChanged(Shadow, _internal);
			Shadow.Insert(index, item);
		}

		public bool Remove(object item)
		{
			_externalChange = true;
			var removed = _internal.Remove(item);
			_externalChange = false;

			if (removed)
			{
				_selectableItemsView.SelectedItemsPropertyChanged(Shadow, _internal);
				Shadow.Remove(item);
			}

			return removed;
		}

		public void RemoveAt(int index)
		{
			_externalChange = true;
			_internal.RemoveAt(index);
			_externalChange = false;

			_selectableItemsView.SelectedItemsPropertyChanged(Shadow, _internal);
			Shadow.RemoveAt(index);
		}

		IEnumerator IEnumerable.GetEnumerator()
		{
			return _internal.GetEnumerator();
		}

		List<object> Copy()
		{
			var items = new List<object>();
			for (int n = 0; n < _internal.Count; n++)
			{
				items.Add(_internal[n]);
			}

			return items;
		}

		void OnCollectionChanged(object sender, NotifyCollectionChangedEventArgs args)
		{
			if (_externalChange)
			{
				// If this change was initiated by a renderer or direct manipulation of ColllectionView.SelectedItems,
				// we don't need to send a selection change notification
				return;
			}

			// This change is coming from a bound viewmodel property
			// Emit a selection change notification, then bring the shadow copy up-to-date
			_selectableItemsView.SelectedItemsPropertyChanged(Shadow, _internal);
			_shadow = Copy();
		}
	}
}
