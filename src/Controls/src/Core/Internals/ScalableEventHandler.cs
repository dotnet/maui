#nullable enable
using System;
using System.Buffers;
using System.Collections.Generic;
using System.ComponentModel;

namespace Microsoft.Maui.Controls.Internals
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
	/// Like the rest of <see cref="BindableObject"/>, this isn't thread-safe.
	/// </remarks>
	internal struct ScalableEventHandler<T> where T : Delegate
	{
		// null, a T, or a List<T> of single-target handlers.
		object? _handlers;

		internal readonly object? Handlers => _handlers;

		public readonly bool HasHandlers => _handlers is not null;

		public void Add(T? value)
		{
			if (value is null)
				return;

			switch (_handlers)
			{
				case null:
					_handlers = value;
					break;
				case T handler:
					if (InvocationCount(handler) + InvocationCount(value) <= ScalableEventHandler.ListThreshold)
					{
						_handlers = Delegate.Combine(handler, value);
					}
					else
					{
						var list = new List<T>(ScalableEventHandler.ListThreshold * 2);
						AddRange(list, handler);
						AddRange(list, value);
						_handlers = list;
					}
					break;
				case List<T> list:
					AddRange(list, value);
					break;
			}
		}

		public void Remove(T? value)
		{
			if (value is null)
				return;

			switch (_handlers)
			{
				case T handler:
					_handlers = Delegate.Remove(handler, value);
					break;
				case List<T> list:
					if (value.HasSingleTarget)
					{
						for (var i = list.Count - 1; i >= 0; i--)
						{
							var item = list[i];
							if (ReferenceEquals(item, value) || item.Equals(value))
							{
								list.RemoveAt(i);
								break;
							}
						}
					}
					else
					{
						// Removing a multicast delegate removes its whole invocation list as a contiguous run;
						// defer to Delegate.Remove for that rare case.
						var remaining = (T?)Delegate.Remove(Delegate.Combine(list.ToArray()), value);
						list.Clear();
						if (remaining is not null)
							AddRange(list, remaining);
					}

					if (list.Count == 0)
						_handlers = null;
					break;
			}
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

		public static void Invoke(this in ScalableEventHandler<EventHandler> handlers, object? sender, EventArgs e)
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

		public static void Invoke(this in ScalableEventHandler<PropertyChangedEventHandler> handlers, object? sender, PropertyChangedEventArgs e)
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

		// Handlers often unsubscribe or resubscribe while the event is raised; invoke a snapshot.
		static T[] RentSnapshot<T>(List<T> list, out int count)
		{
			count = list.Count;
			var snapshot = ArrayPool<T>.Shared.Rent(count);
			list.CopyTo(snapshot);
			return snapshot;
		}

		static void ReturnSnapshot<T>(T[] snapshot, int count)
		{
			Array.Clear(snapshot, 0, count);
			ArrayPool<T>.Shared.Return(snapshot);
		}
	}
}
