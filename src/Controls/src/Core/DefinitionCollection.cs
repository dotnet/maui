#nullable disable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;

namespace Microsoft.Maui.Controls
{
	/// <summary>A definition whose <see cref="IDefinition.SizeChanged"/> subscribers a <see cref="DefinitionCollection{T}"/> can inspect.</summary>
	interface IDefinitionSizeChangedSource
	{
		EventHandler SizeChangedHandlers { get; }

		/// <summary>Removes one occurrence of <paramref name="handler"/>.</summary>
		/// <returns><see langword="true"/> if <paramref name="handler"/> was subscribed.</returns>
		bool TryRemoveSizeChangedHandler(EventHandler handler);
	}

	static class DefinitionSizeChangedSource
	{
		/// <summary>Atomically removes one occurrence of <paramref name="handler"/> from a field-like event.</summary>
		internal static bool TryRemove(ref EventHandler handlers, EventHandler handler)
		{
			var current = Volatile.Read(ref handlers);
			while (true)
			{
				var updated = (EventHandler)Delegate.Remove(current, handler);
				if (ReferenceEquals(updated, current))
				{
					return false;
				}

				var previous = Interlocked.CompareExchange(ref handlers, updated, current);
				if (ReferenceEquals(previous, current))
				{
					return true;
				}

				current = previous;
			}
		}
	}

	/// <summary>A collection subscribed to the <see cref="IDefinition.SizeChanged"/> events of its definitions.</summary>
	interface IDefinitionSizeChangedSubscriber
	{
		void OnDefinitionSizeChanged(object sender, EventArgs e);

		/// <summary>Replaces the collection's subscriptions with ones that do not keep it alive.</summary>
		void SubscribeWeakly();
	}

	/// <summary>
	/// Relays the <see cref="IDefinition.SizeChanged"/> events of a collection's definitions without keeping the collection alive.
	/// </summary>
	/// <remarks>
	/// The proxy references the collection's list, never the collection, so a <see cref="WeakEventProxyFinalizer"/> can
	/// unsubscribe it from every definition once the collection has been collected.
	/// </remarks>
	sealed class DefinitionSizeChangedProxy<T> : IWeakEventProxy where T : IDefinition
	{
		readonly WeakReference<IDefinitionSizeChangedSubscriber> _subscriber;
		readonly List<T> _items;

		public DefinitionSizeChangedProxy(IDefinitionSizeChangedSubscriber subscriber, List<T> items)
		{
			_subscriber = new WeakReference<IDefinitionSizeChangedSubscriber>(subscriber);
			_items = items;
			Handler = OnSizeChanged;
		}

		public EventHandler Handler { get; }

		void OnSizeChanged(object sender, EventArgs e)
		{
			if (_subscriber.TryGetTarget(out var subscriber))
			{
				subscriber.OnDefinitionSizeChanged(sender, e);
			}
			else if (sender is IDefinition definition)
			{
				definition.SizeChanged -= Handler;
			}
		}

		public void Unsubscribe()
		{
			// Called from the finalizer after the collection was collected, so nothing can modify the list any more.
			for (int i = 0; i < _items.Count; i++)
			{
				if (_items[i] is { } item)
				{
					item.SizeChanged -= Handler;
				}
			}
		}
	}

	public class DefinitionCollection<T> : IList<T>, ICollection<T>, IDefinitionSizeChangedSubscriber where T : IDefinition
	{
		readonly List<T> _internalList;
		WeakEventManager _weakEventManager;

		// A definition holds its collections through its SizeChanged event. Nearly every definition belongs to a single
		// collection and dies with it, so the collection subscribes directly. Once a definition is shared with another
		// collection, such as a static definition reused by many grids, it may outlive them, so all of its collections
		// switch to a proxy that holds them weakly and is unsubscribed when they are collected.
		DefinitionSizeChangedProxy<T> _weakSubscription;
		WeakEventProxyFinalizer _weakSubscriptionFinalizer;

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

		void SubscribeToItem(T item)
		{
			if (_weakSubscription is null && IsSharedWithAnotherCollection(item))
			{
				((IDefinitionSizeChangedSubscriber)this).SubscribeWeakly();
			}

			item.SizeChanged += _weakSubscription?.Handler ?? OnItemSizeChanged;
		}

		void UnsubscribeFromItem(T item)
			=> item.SizeChanged -= _weakSubscription?.Handler ?? OnItemSizeChanged;

		/// <summary>Whether another collection subscribes to <paramref name="item"/>, which it then subscribes to weakly too.</summary>
		bool IsSharedWithAnotherCollection(T item)
		{
			if (item is not IDefinitionSizeChangedSource source || source.SizeChangedHandlers is not { } handlers)
			{
				return false;
			}

			bool shared = false;
			foreach (var handler in Delegate.EnumerateInvocationList(handlers))
			{
				if (handler.Target is IDefinitionSizeChangedSubscriber other && !ReferenceEquals(other, this))
				{
					other.SubscribeWeakly();
					shared = true;
				}
				else if (handler.Target is DefinitionSizeChangedProxy<T>)
				{
					shared = true;
				}
			}

			return shared;
		}

		void IDefinitionSizeChangedSubscriber.SubscribeWeakly()
		{
			if (_weakSubscription is not null)
			{
				return;
			}

			var proxy = new DefinitionSizeChangedProxy<T>(this, _internalList);
			_weakSubscription = proxy;
			WeakEventProxyFinalizer.Track(ref _weakSubscriptionFinalizer, proxy);

			// Replace each existing subscription. An item that is not subscribed yet, such as one being added, is skipped.
			EventHandler strongHandler = OnItemSizeChanged;
			for (int i = 0; i < _internalList.Count; i++)
			{
				var item = _internalList[i];
				if (item is IDefinitionSizeChangedSource source && source.TryRemoveSizeChangedHandler(strongHandler))
				{
					item.SizeChanged += proxy.Handler;
				}
			}
		}

		void IDefinitionSizeChangedSubscriber.OnDefinitionSizeChanged(object sender, EventArgs e)
			=> OnItemSizeChanged(sender, e);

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
