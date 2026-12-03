#nullable disable
using System;
using System.Collections;
using System.Collections.Generic;

namespace Microsoft.Maui.Controls
{
	public class DefinitionCollection<T> : IList<T>, ICollection<T> where T : IDefinition
	{
		readonly List<T> _internalList;
		WeakEventManager _weakEventManager;

		// The grid that owns this collection, notified directly instead of through ItemSizeChanged. Subscribing
		// through WeakEventManager costs a dictionary, a list and a reflected MethodInfo per grid, while nearly
		// every collection belongs to exactly one grid. Grids sharing a collection fall back to the event.
		WeakReference<Grid> _owner;

		internal DefinitionCollection() => _internalList = new List<T>();

		internal DefinitionCollection(params T[] items) : this(new List<T>(items), copy: false)
		{
		}

		internal DefinitionCollection(List<T> items, bool copy)
		{
			_internalList = copy ? new List<T>(items) : items;
			for (int i = 0; i < _internalList.Count; i++)
				_internalList[i].SizeChanged += OnItemSizeChanged;
		}

		public void Add(T item)
		{
			_internalList.Add(item);
			item.SizeChanged += OnItemSizeChanged;
			OnItemSizeChanged(this, EventArgs.Empty);
		}

		public void Clear()
		{
			foreach (T item in _internalList)
				item.SizeChanged -= OnItemSizeChanged;
			_internalList.Clear();
			OnItemSizeChanged(this, EventArgs.Empty);
		}

		public bool Contains(T item)
		{
			return _internalList.Contains(item);
		}

		public void CopyTo(T[] array, int arrayIndex)
		{
			_internalList.CopyTo(array, arrayIndex);
		}

		public int Count
		{
			get { return _internalList.Count; }
		}

		public bool IsReadOnly
		{
			get { return false; }
		}

		public bool Remove(T item)
		{
			item.SizeChanged -= OnItemSizeChanged;
			bool success = _internalList.Remove(item);
			if (success)
				OnItemSizeChanged(this, EventArgs.Empty);
			return success;
		}

		IEnumerator IEnumerable.GetEnumerator()
		{
			return _internalList.GetEnumerator();
		}

		public IEnumerator<T> GetEnumerator()
		{
			return _internalList.GetEnumerator();
		}

		public int IndexOf(T item)
		{
			return _internalList.IndexOf(item);
		}

		public void Insert(int index, T item)
		{
			_internalList.Insert(index, item);
			item.SizeChanged += OnItemSizeChanged;
			OnItemSizeChanged(this, EventArgs.Empty);
		}

		public T this[int index]
		{
			get { return _internalList[index]; }
			set
			{
				if (index < _internalList.Count && index >= 0 && _internalList[index] != null)
					_internalList[index].SizeChanged -= OnItemSizeChanged;

				_internalList[index] = value;
				value.SizeChanged += OnItemSizeChanged;
				OnItemSizeChanged(this, EventArgs.Empty);
			}
		}

		public void RemoveAt(int index)
		{
			T item = _internalList[index];
			_internalList.RemoveAt(index);
			item.SizeChanged -= OnItemSizeChanged;
			OnItemSizeChanged(this, EventArgs.Empty);
		}

		public event EventHandler ItemSizeChanged
		{
			add => (_weakEventManager ??= new WeakEventManager()).AddEventHandler(value);
			remove => _weakEventManager?.RemoveEventHandler(value);
		}

		/// <summary>Makes <paramref name="grid"/> the owner notified of changes, unless another live grid already is.</summary>
		/// <returns><see langword="true"/> if <paramref name="grid"/> is now the owner; otherwise it must subscribe to <see cref="ItemSizeChanged"/>.</returns>
		internal bool TryAttachOwner(Grid grid)
		{
			if (_owner is not null && _owner.TryGetTarget(out var owner))
			{
				return ReferenceEquals(owner, grid);
			}

			// The owner is notified before ItemSizeChanged subscribers. Once anyone has subscribed, a new grid
			// subscribes too, so that it is notified in the order it attached, as it would have been before.
			if (_weakEventManager is not null)
			{
				return false;
			}

			if (_owner is null)
			{
				_owner = new WeakReference<Grid>(grid);
			}
			else
			{
				_owner.SetTarget(grid);
			}

			return true;
		}

		/// <summary>Stops notifying <paramref name="grid"/> if it is the owner.</summary>
		/// <returns><see langword="true"/> if <paramref name="grid"/> was the owner; otherwise it must unsubscribe from <see cref="ItemSizeChanged"/>.</returns>
		internal bool DetachOwner(Grid grid)
		{
			if (_owner is not null && _owner.TryGetTarget(out var owner) && ReferenceEquals(owner, grid))
			{
				_owner = null;
				return true;
			}

			return false;
		}

		void OnItemSizeChanged(object sender, EventArgs e)
		{
			if (_owner is not null && _owner.TryGetTarget(out var owner))
			{
				owner.DefinitionsChanged(this, e);
			}

			_weakEventManager?.HandleEvent(this, e, nameof(ItemSizeChanged));
		}
	}
}
