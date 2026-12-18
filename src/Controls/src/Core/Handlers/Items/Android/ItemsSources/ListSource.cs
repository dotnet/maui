#nullable disable
using System;
using System.Collections;
using System.Collections.Generic;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	sealed class ListSource : IItemsViewSource, IList
	{
		IList _itemsSource;
		internal IEnumerable OriginalSource { get; }

		public ListSource()
		{
		}

		public ListSource(IList list)
		{
			_itemsSource = list;
			OriginalSource = list;
			HasLiveCount = true;
		}

		public ListSource(IEnumerable<object> enumerable)
		{
			OriginalSource = enumerable;
			HasDeferredItems = true;
			_itemsSource = new List<object>(enumerable);
		}

		public ListSource(IEnumerable enumerable)
		{
			OriginalSource = enumerable;
			HasDeferredItems = true;
			Materialize(enumerable);
		}

		void Materialize(IEnumerable enumerable)
		{
			var items = new List<object>();
			if (enumerable != null)
				foreach (object item in enumerable)
					items.Add(item);
			_itemsSource = items;
		}

		internal void RefreshMaterializedItems()
		{
			if (!HasLiveCount)
				Materialize(OriginalSource);
		}

		internal void StageBeforeReorder(int index, object item, bool removed)
		{
			var previous = new List<object>(_itemsSource.Count + (removed ? 1 : -1));
			for (int i = 0; i < _itemsSource.Count; i++)
				if (removed || i != index)
					previous.Add(_itemsSource[i]);
			if (removed)
				previous.Insert(index, item);
			_itemsSource = previous;
		}

		internal void ResumeLiveItems() => _itemsSource = (IList)OriginalSource;

		public int Count => _itemsSource.Count + (HasHeader ? 1 : 0) + (HasFooter ? 1 : 0);

		internal bool WrapsList(object list) => ReferenceEquals(_itemsSource, list);

		internal IList WrappedList => _itemsSource;

		internal bool HasLiveCount { get; }
		internal bool HasDeferredItems { get; }

		public bool HasHeader { get; set; }
		public bool HasFooter { get; set; }

		public bool IsReadOnly => _itemsSource.IsReadOnly;

		public bool IsFixedSize => _itemsSource.IsFixedSize;

		public object SyncRoot => _itemsSource.SyncRoot;

		public bool IsSynchronized => _itemsSource.IsSynchronized;

		object IList.this[int index] { get => _itemsSource[index]; set => _itemsSource[index] = value; }

		public void Dispose()
		{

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
			for (int n = 0; n < _itemsSource.Count; n++)
			{
				var elementByIndex = _itemsSource[n];
				var isEqual = elementByIndex == item || (elementByIndex != null && item != null && elementByIndex.Equals(item));

				if (isEqual)
				{
					return AdjustPosition(n);
				}
			}

			return -1;
		}

		public object GetItem(int position)
		{
			return _itemsSource[AdjustIndexRequest(position)];
		}

		int AdjustIndexRequest(int index)
		{
			return index - (HasHeader ? 1 : 0);
		}

		int AdjustPosition(int index)
		{
			return index + (HasHeader ? 1 : 0);
		}
		public int Add(object value)
		{
			return _itemsSource.Add(value);
		}

		public bool Contains(object value)
		{
			return _itemsSource.Contains(value);
		}

		public void Clear()
		{
			_itemsSource.Clear();
		}

		public int IndexOf(object value)
		{
			return _itemsSource.IndexOf(value);
		}

		public void Insert(int index, object value)
		{
			_itemsSource.Insert(index, value);
		}

		public void Remove(object value)
		{
			_itemsSource.Remove(value);
		}

		public void RemoveAt(int index)
		{
			_itemsSource.RemoveAt(index);
		}

		public void CopyTo(Array array, int index)
		{
			_itemsSource.CopyTo(array, index);
		}

		public IEnumerator GetEnumerator()
		{
			return _itemsSource.GetEnumerator();
		}
	}
}