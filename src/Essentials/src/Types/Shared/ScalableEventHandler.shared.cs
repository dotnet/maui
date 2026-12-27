#nullable enable
using System;
using System.Buffers;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;

namespace Microsoft.Maui
{
	/// <summary>
	/// Backing store for an event that can collect many handlers: for example, the ancestry and source
	/// events that every RelativeSource ancestor binding in an items layout subscribes to on shared elements.
	/// </summary>
	/// <remarks>
	/// A few handlers are kept in a multicast delegate, as with a field-like event. Past
	/// <see cref="ScalableEventHandler.ListThreshold"/> handlers they move to a list. Then adding a handler
	/// doesn't copy the whole invocation list, and removing one doesn't allocate a new one, so subscribing
	/// and unsubscribing n handlers is no longer quadratic in allocations. Handlers are invoked in subscription
	/// order on a snapshot taken when the event is raised. Removal removes the last matching subscription, like
	/// <see cref="Delegate.Remove(Delegate, Delegate)"/>.
	/// Adding and removing handlers is thread-safe, as with a field-like event.
	/// </remarks>
	internal struct ScalableEventHandler<T> where T : Delegate
	{
		// null, a T, or a List<T> of single-target handlers.
		// Like a field-like event, adding and removing handlers is thread-safe: the delegate state and the
		// transitions between states are updated with compare-and-swap, and a list is only mutated while
		// holding its lock after checking that it is still the current state. A list stops being the current
		// state only under its own lock, when it has fewer than two handlers left.
		object? _handlers;

		internal object? Handlers => Volatile.Read(ref _handlers);

		public bool HasHandlers => Handlers is not null;

		/// <summary>Returns the currently subscribed handlers in invocation order.</summary>
		internal Delegate[] GetInvocationList()
		{
			switch (Handlers)
			{
				case T handler:
					return handler.GetInvocationList();
				case List<T> list:
					lock (list)
						return list.ToArray();
				default:
					return Array.Empty<Delegate>();
			}
		}

		public void Add(T? value)
		{
			if (value is null)
				return;

			while (true)
			{
				var current = Volatile.Read(ref _handlers);
				switch (current)
				{
					case null:
						if (Interlocked.CompareExchange(ref _handlers, value, null) is null)
							return;
						break;
					case T handler:
						object updated;
						if (InvocationCount(handler) + InvocationCount(value) <= ScalableEventHandler.ListThreshold)
						{
							updated = Delegate.Combine(handler, value);
						}
						else
						{
							var newList = new List<T>(ScalableEventHandler.ListThreshold * 2);
							AddRange(newList, handler);
							AddRange(newList, value);
							updated = newList;
						}
						if (ReferenceEquals(Interlocked.CompareExchange(ref _handlers, updated, handler), handler))
							return;
						break;
					case List<T> list:
						lock (list)
						{
							if (ReferenceEquals(Volatile.Read(ref _handlers), list))
							{
								AddRange(list, value);
								return;
							}
						}
						break;
				}
			}
		}

		public void Remove(T? value)
		{
			if (value is null)
				return;

			while (true)
			{
				var current = Volatile.Read(ref _handlers);
				switch (current)
				{
					case null:
						return;
					case T handler:
						var updated = Delegate.Remove(handler, value);
						if (ReferenceEquals(updated, handler) || ReferenceEquals(Interlocked.CompareExchange(ref _handlers, updated, handler), handler))
							return;
						break;
					case List<T> list:
						lock (list)
						{
							if (!ReferenceEquals(Volatile.Read(ref _handlers), list))
								break;

							RemoveFromList(list, value);
							if (list.Count == 0)
								Volatile.Write(ref _handlers, null);
							else if (list.Count == 1)
								Volatile.Write(ref _handlers, list[0]);
							return;
						}
				}
			}
		}

		static void RemoveFromList(List<T> list, T value)
		{
			if (value.HasSingleTarget)
			{
				var target = value.Target;
				for (var i = list.Count - 1; i >= 0; i--)
				{
					var item = list[i];
					if (ReferenceEquals(item, value) || (ReferenceEquals(item.Target, target) && item.Equals(value)))
					{
						list.RemoveAt(i);
						return;
					}
				}
				return;
			}

			// Removing a multicast delegate removes its whole invocation list as a contiguous run;
			// defer to Delegate.Remove for that rare case.
			var remaining = (T?)Delegate.Remove(Delegate.Combine(list.ToArray()), value);
			list.Clear();
			if (remaining is not null)
				AddRange(list, remaining);
		}

		static int InvocationCount(T handler)
		{
			if (handler.HasSingleTarget)
				return 1;

			var count = 0;
			foreach (var _ in Delegate.EnumerateInvocationList(handler))
				count++;
			return count;
		}

		static void AddRange(List<T> list, T handler)
		{
			if (handler.HasSingleTarget)
			{
				list.Add(handler);
				return;
			}

			foreach (var item in Delegate.EnumerateInvocationList(handler))
				list.Add(item);
		}
	}

	internal static class ScalableEventHandler
	{
		internal const int ListThreshold = 8;

		public static void Invoke(this ref ScalableEventHandler<EventHandler> handlers, object? sender, EventArgs e)
		{
			switch (handlers.Handlers)
			{
				case EventHandler handler:
					handler(sender, e);
					break;
				case List<EventHandler> list:
					var snapshot = RentSnapshot(list, out var count);
					try
					{
						for (var i = 0; i < count; i++)
							snapshot[i](sender, e);
					}
					finally
					{
						ReturnSnapshot(snapshot, count);
					}
					break;
			}
		}

		public static void Invoke(this ref ScalableEventHandler<PropertyChangedEventHandler> handlers, object? sender, PropertyChangedEventArgs e)
		{
			switch (handlers.Handlers)
			{
				case PropertyChangedEventHandler handler:
					handler(sender, e);
					break;
				case List<PropertyChangedEventHandler> list:
					var snapshot = RentSnapshot(list, out var count);
					try
					{
						for (var i = 0; i < count; i++)
							snapshot[i](sender, e);
					}
					finally
					{
						ReturnSnapshot(snapshot, count);
					}
					break;
			}
		}

		public static void Invoke<TEventArgs>(this ref ScalableEventHandler<EventHandler<TEventArgs>> handlers, object? sender, TEventArgs e)
		{
			switch (handlers.Handlers)
			{
				case EventHandler<TEventArgs> handler:
					handler(sender, e);
					break;
				case List<EventHandler<TEventArgs>> list:
					var snapshot = RentSnapshot(list, out var count);
					try
					{
						for (var i = 0; i < count; i++)
							snapshot[i](sender, e);
					}
					finally
					{
						ReturnSnapshot(snapshot, count);
					}
					break;
			}
		}

		// Handlers often unsubscribe or resubscribe while the event is raised; invoke a snapshot.
		// Taken under the list's lock, so it can't observe a concurrent Add or Remove half done.
		internal static T[] RentSnapshot<T>(List<T> list, out int count)
		{
			lock (list)
			{
				count = list.Count;
				var snapshot = ArrayPool<T>.Shared.Rent(count);
				list.CopyTo(snapshot);
				return snapshot;
			}
		}

		internal static void ReturnSnapshot<T>(T[] snapshot, int count)
		{
			Array.Clear(snapshot, 0, count);
			ArrayPool<T>.Shared.Return(snapshot);
		}
	}
}
