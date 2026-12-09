#nullable disable
using System;
using System.Collections;
using System.Collections.Generic;

namespace Microsoft.Maui.Controls
{
	/// <summary>A collection subscribed to the <see cref="IDefinition.SizeChanged"/> events of its definitions.</summary>
	interface IDefinitionSizeChangedSubscriber
	{
		/// <summary>
		/// Unsubscribes from the definitions if nothing can observe this collection any more, so a definition
		/// shared by many grids does not keep every collection it was ever part of alive.
		/// </summary>
		void DetachFromItemsIfUnobserved();
	}

	/// <summary>Prunes collections that no longer observe a shared definition.</summary>
	static class DefinitionSizeChangedSubscribers
	{
		/// <summary>Detaches the unobserved collections subscribed to <paramref name="handlers"/>.</summary>
		/// <remarks>Called before a handler is added, so the event of a shared definition stays bounded by its live collections.</remarks>
		internal static void PruneUnobserved(EventHandler handlers)
		{
			if (handlers is null)
			{
				return;
			}

			foreach (var handler in Delegate.EnumerateInvocationList(handlers))
			{
				if (handler.Target is IDefinitionSizeChangedSubscriber subscriber)
				{
					subscriber.DetachFromItemsIfUnobserved();
				}
			}
		}
	}

	public class DefinitionCollection<T> : IList<T>, ICollection<T>, IDefinitionSizeChangedSubscriber where T : IDefinition
	{
		readonly List<T> _internalList;
		WeakEventManager _weakEventManager;

		// Set when an unobserved collection unsubscribed from its definitions; it resubscribes when observed again.
		bool _itemsDetached;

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
				SubscribeToItem(_internalList[i]);
		}

		public void Add(T item)
		{
			_internalList.Add(item);
			SubscribeToItem(item);
			OnItemSizeChanged(this, EventArgs.Empty);
		}

		public void Clear()
		{
			foreach (T item in _internalList)
				UnsubscribeFromItem(item);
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
			UnsubscribeFromItem(item);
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
			SubscribeToItem(item);
			OnItemSizeChanged(this, EventArgs.Empty);
		}

		public T this[int index]
		{
			get { return _internalList[index]; }
			set
			{
				if (index < _internalList.Count && index >= 0 && _internalList[index] != null)
					UnsubscribeFromItem(_internalList[index]);

				_internalList[index] = value;
				SubscribeToItem(value);
				OnItemSizeChanged(this, EventArgs.Empty);
			}
		}

		public void RemoveAt(int index)
		{
			T item = _internalList[index];
			_internalList.RemoveAt(index);
			UnsubscribeFromItem(item);
			OnItemSizeChanged(this, EventArgs.Empty);
		}

		public event EventHandler ItemSizeChanged
		{
			add
			{
				AttachToItems();
				(_weakEventManager ??= new WeakEventManager()).AddEventHandler(value);
			}
			remove => _weakEventManager?.RemoveEventHandler(value);
		}

		/// <summary>Makes <paramref name="grid"/> the owner notified of changes, unless another live grid already is.</summary>
		/// <returns><see langword="true"/> if <paramref name="grid"/> is now the owner; otherwise it must subscribe to <see cref="ItemSizeChanged"/>.</returns>
		internal bool TryAttachOwner(Grid grid)
		{
			AttachToItems();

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
				// Keep the cleared reference: a collection that had an owner can be pruned from shared definitions.
				_owner.SetTarget(null);
				return true;
			}

			return false;
		}

		void IDefinitionSizeChangedSubscriber.DetachFromItemsIfUnobserved()
		{
			// A collection that never had an owner, such as one a grid has not used yet, is kept subscribed.
			if (_itemsDetached || _owner is null || _owner.TryGetTarget(out _) ||
				(_weakEventManager is not null && _weakEventManager.HasSubscriptions(nameof(ItemSizeChanged))))
			{
				return;
			}

			_itemsDetached = true;
			for (int i = 0; i < _internalList.Count; i++)
				_internalList[i].SizeChanged -= OnItemSizeChanged;
		}

		void AttachToItems()
		{
			if (!_itemsDetached)
			{
				return;
			}

			_itemsDetached = false;
			for (int i = 0; i < _internalList.Count; i++)
				SubscribeToItem(_internalList[i]);
		}

		void SubscribeToItem(T item)
		{
			if (_itemsDetached)
			{
				return;
			}

			item.SizeChanged += OnItemSizeChanged;

			// Subscribing may have pruned this collection from its other definitions.
			if (_itemsDetached)
			{
				item.SizeChanged -= OnItemSizeChanged;
			}
		}

		void UnsubscribeFromItem(T item)
		{
			if (!_itemsDetached)
			{
				item.SizeChanged -= OnItemSizeChanged;
			}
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
