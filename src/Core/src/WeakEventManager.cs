#nullable enable
using System;
using System.Buffers;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;

using static System.String;
namespace Microsoft.Maui
{
	/// <summary>
	/// Manages weak event subscriptions, preventing memory leaks by maintaining weak references to handlers.
	/// </summary>
	/// <remarks>
	/// Collected subscriptions are periodically pruned when handlers are added, even if the event is never raised.
	/// </remarks>
	public class WeakEventManager
	{
		readonly Dictionary<string, SubscriptionList> _eventHandlers = new(StringComparer.Ordinal);

		sealed class SubscriptionList : List<Subscription>
		{
			int _additionsUntilCleanup = 16;

			public void AddSubscription(Subscription subscription)
			{
				if (--_additionsUntilCleanup == 0)
				{
					RemoveAll(static subscription => subscription.Subscriber is { IsAlive: false });
					// Budget by survivors so quiet sources stay bounded without scanning on every add.
					_additionsUntilCleanup = Math.Max(16, Count);
				}

				Add(subscription);
			}

			public void SubscriptionsRemoved()
				=> _additionsUntilCleanup = Math.Min(_additionsUntilCleanup, Math.Max(16, Count));
		}

		internal bool HasSubscriber<T>(string eventName)
		{
			if (_eventHandlers.TryGetValue(eventName, out var subscriptions))
			{
				foreach (var subscription in subscriptions)
				{
					if (subscription.Subscriber?.Target is T)
						return true;
				}
			}

			return false;
		}

		/// <summary>
		/// Adds an event handler for the specified event, storing a weak reference to the handler's target.
		/// </summary>
		/// <typeparam name="TEventArgs">The type of the event arguments.</typeparam>
		/// <param name="handler">The event handler to add.</param>
		/// <param name="eventName">The name of the event.</param>
		/// <exception cref="ArgumentNullException">Thrown if <paramref name="eventName"/> is null or empty.</exception>
		/// <exception cref="ArgumentNullException">Thrown if <paramref name="handler"/> is null.</exception>
		public void AddEventHandler<TEventArgs>(EventHandler<TEventArgs> handler, [CallerMemberName] string eventName = "")
			where TEventArgs : EventArgs
		{
			if (IsNullOrEmpty(eventName))
				throw new ArgumentNullException(nameof(eventName));

			if (handler == null)
				throw new ArgumentNullException(nameof(handler));

			AddEventHandler(eventName, handler, GenericEventHandlerInvoker<TEventArgs>.Instance);
		}

		/// <summary>
		/// Adds an event handler for the specified event, storing a weak reference to the handler's target.
		/// </summary>
		/// <param name="handler">The event handler to add.</param>
		/// <param name="eventName">The name of the event.</param>
		/// <exception cref="ArgumentNullException">Thrown if <paramref name="eventName"/> is null or empty.</exception>
		/// <exception cref="ArgumentNullException">Thrown if <paramref name="handler"/> is null.</exception>
		/// <remarks>
		/// Prefer <see cref="AddEventHandler{TEventArgs}(EventHandler{TEventArgs}, string)"/> when possible.
		/// Reading the method of a delegate whose type is not known statically makes Native AOT keep
		/// reflection metadata for the target of every delegate created in the app, which increases its size.
		/// </remarks>
		public void AddEventHandler(Delegate? handler, [CallerMemberName] string eventName = "")
		{
			ValidateArguments(handler, eventName);
			AddEventHandler(eventName, handler, DynamicInvoker);
		}

		// The typed overloads below let MAUI's own non-generic weak events avoid the Delegate overload.
		// Delegate.Method on an unknown delegate type makes Native AOT treat every delegate target in the app as reflectable.
		internal void AddEventHandler(EventHandler? handler, [CallerMemberName] string eventName = "")
		{
			ValidateArguments(handler, eventName);
			AddEventHandler(eventName, handler, EventHandlerInvoker);
		}

		internal void AddEventHandler(NotifyCollectionChangedEventHandler? handler, [CallerMemberName] string eventName = "")
		{
			ValidateArguments(handler, eventName);
			AddEventHandler(eventName, handler, CollectionChangedInvoker);
		}

		internal void AddEventHandler(PropertyChangedEventHandler? handler, [CallerMemberName] string eventName = "")
		{
			ValidateArguments(handler, eventName);
			AddEventHandler(eventName, handler, PropertyChangedInvoker);
		}

		/// <summary>
		/// Returns whether any handler is registered for the specified event, so callers can skip
		/// building event arguments nobody receives. Handlers whose targets were collected but not yet
		/// pruned still count.
		/// </summary>
		internal bool HasSubscriptions(string eventName)
			=> _eventHandlers.TryGetValue(eventName, out SubscriptionList? target) && target.Count != 0;

		/// <summary>
		/// Invokes the handlers registered for the specified event. Removes handlers whose targets have been garbage collected.
		/// </summary>
		/// <remarks>Exceptions thrown by handlers are wrapped in a <see cref="TargetInvocationException"/>.</remarks>
		/// <param name="sender">The source of the event.</param>
		/// <param name="args">The event arguments.</param>
		/// <param name="eventName">The name of the event to raise.</param>
		public void HandleEvent(object? sender, object? args, string eventName)
			=> HandleEventCore(sender, args, eventName, false);

		internal void HandleEventWithoutWrapping(object? sender, object? args, string eventName)
			=> HandleEventCore(sender, args, eventName, true);

		void HandleEventCore(object? sender, object? args, string eventName, bool doNotWrapExceptions)
		{
			if (!_eventHandlers.TryGetValue(eventName, out SubscriptionList? target) || target.Count == 0)
				return;

			int count = target.Count;

			// Snapshot the live handlers before invoking any of them, so that handlers
			// added or removed while the event is being raised don't affect this raise.
			var toRaise = ArrayPool<(object Target, object Handler)>.Shared.Rent(count);
			int raiseCount = 0;

			try
			{
				int write = 0;
				for (int i = 0; i < count; i++)
				{
					Subscription subscription = target[i];

					if (subscription.GetTarget() is not object raiseTarget)
					{
						// The subscriber was collected, so there's no need to keep this subscription around
						continue;
					}

					toRaise[raiseCount++] = (raiseTarget, subscription.Handler);

					if (write != i)
						target[write] = subscription;
					write++;
				}

				if (write < count)
				{
					target.RemoveRange(write, count - write);
					target.SubscriptionsRemoved();
				}

				for (int i = 0; i < raiseCount; i++)
				{
					(var raiseTarget, var handler) = toRaise[i];
					switch (handler)
					{
						case DelegateInvoker invoker:
							invoker.Invoke((Delegate)raiseTarget, sender, args);
							break;
						case StaticHandler staticHandler:
							staticHandler.Invoker.Invoke(staticHandler.Handler, sender, args);
							break;
						default:
							try
							{
								((Action<object, object?, object?>)handler)(raiseTarget, sender, args);
							}
							catch (Exception ex)
							{
								// Match the exception observed by callers of delegate handlers.
								throw new TargetInvocationException(ex);
							}
							break;
					}
				}
			}
			finally
			{
				// Clear the snapshot so the pool doesn't keep the subscribers alive
				toRaise.AsSpan(0, raiseCount).Clear();
				ArrayPool<(object Target, object Handler)>.Shared.Return(toRaise);
			}
		}

		/// <summary>
		/// Removes a previously added event handler for the specified event.
		/// </summary>
		/// <typeparam name="TEventArgs">The type of the event arguments.</typeparam>
		/// <param name="handler">The event handler to remove.</param>
		/// <param name="eventName">The name of the event.</param>
		/// <exception cref="ArgumentNullException">Thrown if <paramref name="eventName"/> is null or empty.</exception>
		/// <exception cref="ArgumentNullException">Thrown if <paramref name="handler"/> is null.</exception>
		public void RemoveEventHandler<TEventArgs>(EventHandler<TEventArgs> handler, [CallerMemberName] string eventName = "")
			where TEventArgs : EventArgs
		{
			if (IsNullOrEmpty(eventName))
				throw new ArgumentNullException(nameof(eventName));

			if (handler == null)
				throw new ArgumentNullException(nameof(handler));

			RemoveEventHandler(eventName, handler);
		}

		/// <summary>
		/// Removes a previously added event handler for the specified event.
		/// </summary>
		/// <param name="handler">The event handler to remove.</param>
		/// <param name="eventName">The name of the event.</param>
		/// <exception cref="ArgumentNullException">Thrown if <paramref name="eventName"/> is null or empty.</exception>
		/// <exception cref="ArgumentNullException">Thrown if <paramref name="handler"/> is null.</exception>
		/// <remarks>
		/// Prefer <see cref="RemoveEventHandler{TEventArgs}(EventHandler{TEventArgs}, string)"/> when possible.
		/// Reading the method of a delegate whose type is not known statically makes Native AOT keep
		/// reflection metadata for the target of every delegate created in the app, which increases its size.
		/// </remarks>
		public void RemoveEventHandler(Delegate? handler, [CallerMemberName] string eventName = "")
		{
			ValidateArguments(handler, eventName);
			RemoveEventHandler(eventName, handler);
		}

		internal void RemoveEventHandler(EventHandler? handler, [CallerMemberName] string eventName = "")
		{
			ValidateArguments(handler, eventName);
			RemoveEventHandler(eventName, handler);
		}

		internal void RemoveEventHandler(NotifyCollectionChangedEventHandler? handler, [CallerMemberName] string eventName = "")
		{
			ValidateArguments(handler, eventName);
			RemoveEventHandler(eventName, handler);
		}

		internal void RemoveEventHandler(PropertyChangedEventHandler? handler, [CallerMemberName] string eventName = "")
		{
			ValidateArguments(handler, eventName);
			RemoveEventHandler(eventName, handler);
		}

		static void ValidateArguments([NotNull] object? handler, string eventName)
		{
			if (IsNullOrEmpty(eventName))
				throw new ArgumentNullException(nameof(eventName));

			if (handler == null)
				throw new ArgumentNullException(nameof(handler));
		}

		// Handlers used to be stored as their target and MethodInfo and raised through reflection. Reading
		// Delegate.Method is slow on Native AOT (the first call builds a reverse lookup of every method address),
		// so the delegate itself is kept alive exactly as long as its target and invoked directly instead.
		// The value is the target's only handler delegate, or a List<Delegate> once it has several distinct ones.
		static readonly ConditionalWeakTable<object, object> s_liveHandlers = new();
		static readonly Lock s_liveHandlersLock = new();

		// MethodInfo.Invoke wrapped handler exceptions; the direct invokers keep that contract.
		abstract class DelegateInvoker
		{
			public void Invoke(Delegate handler, object? sender, object? args)
			{
				try
				{
					InvokeCore(handler, sender, args);
				}
				catch (Exception ex) when (WrapsExceptions)
				{
					throw new TargetInvocationException(ex);
				}
			}

			protected virtual bool WrapsExceptions => true;

			protected abstract void InvokeCore(Delegate handler, object? sender, object? args);
		}

		sealed class EventHandlerDelegateInvoker : DelegateInvoker
		{
			protected override void InvokeCore(Delegate handler, object? sender, object? args) => ((EventHandler)handler)(sender, (EventArgs)args!);
		}

		sealed class GenericEventHandlerInvoker<TEventArgs> : DelegateInvoker
		{
			public static readonly GenericEventHandlerInvoker<TEventArgs> Instance = new();

			protected override void InvokeCore(Delegate handler, object? sender, object? args) => ((EventHandler<TEventArgs>)handler)(sender, (TEventArgs)args!);
		}

		sealed class CollectionChangedDelegateInvoker : DelegateInvoker
		{
			protected override void InvokeCore(Delegate handler, object? sender, object? args) => ((NotifyCollectionChangedEventHandler)handler)(sender, (NotifyCollectionChangedEventArgs)args!);
		}

		sealed class PropertyChangedDelegateInvoker : DelegateInvoker
		{
			protected override void InvokeCore(Delegate handler, object? sender, object? args) => ((PropertyChangedEventHandler)handler)(sender, (PropertyChangedEventArgs)args!);
		}

		sealed class DynamicDelegateInvoker : DelegateInvoker
		{
			// DynamicInvoke already wraps handler exceptions in TargetInvocationException.
			protected override bool WrapsExceptions => false;

			protected override void InvokeCore(Delegate handler, object? sender, object? args) => handler.DynamicInvoke(sender, args);
		}

		static readonly DelegateInvoker EventHandlerInvoker = new EventHandlerDelegateInvoker();
		static readonly DelegateInvoker CollectionChangedInvoker = new CollectionChangedDelegateInvoker();
		static readonly DelegateInvoker PropertyChangedInvoker = new PropertyChangedDelegateInvoker();
		static readonly DelegateInvoker DynamicInvoker = new DynamicDelegateInvoker();

		/// <summary>A handler for a static method, which has no target to hold it weakly.</summary>
		sealed class StaticHandler(Delegate handler, DelegateInvoker invoker)
		{
			public Delegate Handler { get; } = handler;

			public DelegateInvoker Invoker { get; } = invoker;
		}

		// The callback must not capture the subscriber; it receives the weak target when raised.
		internal void AddWeakEventHandler(string eventName, object subscriber, Action<object, object?, object?> callback)
			=> GetOrAddSubscriptions(eventName).AddSubscription(new Subscription(new WeakReference(subscriber), callback));

		internal void RemoveWeakEventHandler(string eventName, object subscriber, Action<object, object?, object?> callback)
		{
			if (!_eventHandlers.TryGetValue(eventName, out SubscriptionList? subscriptions))
				return;

			for (int n = subscriptions.Count - 1; n >= 0; n--)
			{
				Subscription current = subscriptions[n];

				if (current.GetTarget() is not object target)
				{
					subscriptions.RemoveAt(n);
					continue;
				}

				if (ReferenceEquals(current.Handler, callback) && ReferenceEquals(target, subscriber))
				{
					subscriptions.RemoveAt(n);
					break;
				}
			}

			subscriptions.SubscriptionsRemoved();
		}

		SubscriptionList GetOrAddSubscriptions(string eventName)
		{
			if (!_eventHandlers.TryGetValue(eventName, out SubscriptionList? targets))
			{
				targets = new SubscriptionList();
				_eventHandlers.Add(eventName, targets);
			}

			return targets;
		}

		void AddEventHandler(string eventName, Delegate handler, DelegateInvoker invoker)
		{
			SubscriptionList targets = GetOrAddSubscriptions(eventName);

			if (!handler.HasSingleTarget)
			{
				// A multicast delegate references all of its targets, so keeping it alive through one of them would
				// keep the others alive too. Subscribe each invocation separately so each lives only as long as its target.
				foreach (Delegate single in handler.GetInvocationList())
					AddSingleCastEventHandler(targets, single, invoker);
				return;
			}

			AddSingleCastEventHandler(targets, handler, invoker);
		}

		static void AddSingleCastEventHandler(SubscriptionList targets, Delegate handler, DelegateInvoker invoker)
		{
			if (handler.Target is not object handlerTarget)
			{
				// This event handler is a static method
				targets.AddSubscription(new Subscription(null, new StaticHandler(handler, invoker)));
				return;
			}

			targets.AddSubscription(new Subscription(new WeakReference(KeepAliveWithTarget(handlerTarget, handler)), invoker));
		}

		/// <summary>
		/// Keeps <paramref name="handler"/> alive as long as <paramref name="target"/>. Returns an equal delegate that is
		/// already kept alive when there is one, so a long-lived target keeps one delegate per distinct handler,
		/// however many sources it subscribes to.
		/// </summary>
		static Delegate KeepAliveWithTarget(object target, Delegate handler)
		{
			lock (s_liveHandlersLock)
			{
				if (!s_liveHandlers.TryGetValue(target, out object? live))
				{
					s_liveHandlers.Add(target, handler);
					return handler;
				}

				if (live is Delegate single)
				{
					if (single.Equals(handler))
						return single;

					s_liveHandlers.AddOrUpdate(target, new List<Delegate>(2) { single, handler });
					return handler;
				}

				var handlers = (List<Delegate>)live;
				int index = handlers.IndexOf(handler);
				if (index >= 0)
					return handlers[index];

				handlers.Add(handler);
				return handler;
			}
		}

		void RemoveEventHandler(string eventName, Delegate handler)
		{
			if (!_eventHandlers.TryGetValue(eventName, out SubscriptionList? subscriptions))
				return;

			if (!handler.HasSingleTarget)
			{
				foreach (Delegate single in handler.GetInvocationList())
					RemoveSingleCastEventHandler(subscriptions, single);
				return;
			}

			RemoveSingleCastEventHandler(subscriptions, handler);
		}

		static void RemoveSingleCastEventHandler(SubscriptionList subscriptions, Delegate handler)
		{
			for (int n = subscriptions.Count - 1; n >= 0; n--)
			{
				Subscription current = subscriptions[n];

				if (current.GetTarget() is not object target)
				{
					// If not alive, remove and continue
					subscriptions.RemoveAt(n);
					continue;
				}

				Delegate? currentHandler = current.Handler switch
				{
					DelegateInvoker => (Delegate)target,
					StaticHandler staticHandler => staticHandler.Handler,
					_ => null,
				};

				if (currentHandler is not null && currentHandler.Equals(handler))
				{
					// Found the match, we can break
					subscriptions.RemoveAt(n);
					break;
				}
			}

			subscriptions.SubscriptionsRemoved();
		}

		/// <summary>
		/// A subscription. A delegate handler is held weakly by <see cref="Subscriber"/> (kept alive by its target through
		/// <see cref="s_liveHandlers"/>) with its <see cref="DelegateInvoker"/> as <see cref="Handler"/>; a static handler is a
		/// <see cref="StaticHandler"/>; and an open callback is held by <see cref="Handler"/> and receives the weakly held subscriber.
		/// </summary>
		readonly struct Subscription(WeakReference? subscriber, object handler)
		{
			public readonly WeakReference? Subscriber = subscriber;
			public readonly object Handler = handler;

			/// <summary>Returns the handler delegate or the subscriber to raise with; <see langword="null"/> once collected.</summary>
			public object? GetTarget() => Subscriber is null ? Handler : Subscriber.Target;
		}
	}
}
