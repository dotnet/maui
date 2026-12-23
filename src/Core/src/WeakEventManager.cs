#nullable enable
using System;
using System.Buffers;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;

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

			AddEventHandler(eventName, handler.Target, handler.GetMethodInfo());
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
			AddEventHandler(eventName, handler.Target, handler.GetMethodInfo());
		}

		// The typed overloads below let MAUI's own non-generic weak events avoid the Delegate overload.
		// Delegate.Method on an unknown delegate type makes Native AOT treat every delegate target in the app as reflectable.
		internal void AddEventHandler(EventHandler? handler, [CallerMemberName] string eventName = "")
		{
			ValidateArguments(handler, eventName);
			AddEventHandler(eventName, handler.Target, handler.GetMethodInfo());
		}

		internal void AddEventHandler(NotifyCollectionChangedEventHandler? handler, [CallerMemberName] string eventName = "")
		{
			ValidateArguments(handler, eventName);
			AddEventHandler(eventName, handler.Target, handler.GetMethodInfo());
		}

		internal void AddEventHandler(PropertyChangedEventHandler? handler, [CallerMemberName] string eventName = "")
		{
			ValidateArguments(handler, eventName);
			AddEventHandler(eventName, handler.Target, handler.GetMethodInfo());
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
		/// <param name="sender">The source of the event.</param>
		/// <param name="args">The event arguments.</param>
		/// <param name="eventName">The name of the event to raise.</param>
		public void HandleEvent(object? sender, object? args, string eventName)
		{
			if (!_eventHandlers.TryGetValue(eventName, out SubscriptionList? target) || target.Count == 0)
				return;

			int count = target.Count;

			// Snapshot the live handlers before invoking any of them, so that handlers
			// added or removed while the event is being raised don't affect this raise.
			var toRaise = ArrayPool<(object? Subscriber, object Handler)>.Shared.Rent(count);
			int raiseCount = 0;

			try
			{
				int write = 0;
				for (int i = 0; i < count; i++)
				{
					Subscription subscription = target[i];

					if (subscription.Subscriber is null)
					{
						// For a static method, we'll just pass null as the first parameter of MethodInfo.Invoke
						toRaise[raiseCount++] = (null, subscription.Handler);
					}
					else if (subscription.Subscriber.Target is object subscriber)
					{
						toRaise[raiseCount++] = (subscriber, subscription.Handler);
					}
					else
					{
						// The subscriber was collected, so there's no need to keep this subscription around
						continue;
					}

					if (write != i)
						target[write] = subscription;
					write++;
				}

				if (write < count)
				{
					target.RemoveRange(write, count - write);
					target.SubscriptionsRemoved();
				}

				object?[]? parameters = null;
				for (int i = 0; i < raiseCount; i++)
				{
					(var subscriber, var handler) = toRaise[i];
					if (handler is Action<object, object?, object?> invoke)
					{
						try
						{
							invoke(subscriber!, sender, args);
						}
						catch (Exception ex)
						{
							// Match the exception observed by callers of the reflective path.
							throw new TargetInvocationException(ex);
						}
					}
					else
					{
						parameters ??= new object?[2];
						parameters[0] = sender;
						parameters[1] = args;
						((MethodInfo)handler).Invoke(subscriber, parameters);
					}
				}
			}
			finally
			{
				// Clear the snapshot so the pool doesn't keep the subscribers alive
				toRaise.AsSpan(0, raiseCount).Clear();
				ArrayPool<(object? Subscriber, object Handler)>.Shared.Return(toRaise);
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

			RemoveEventHandler(eventName, handler.Target, handler.GetMethodInfo());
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
			RemoveEventHandler(eventName, handler.Target, handler.GetMethodInfo());
		}

		internal void RemoveEventHandler(EventHandler? handler, [CallerMemberName] string eventName = "")
		{
			ValidateArguments(handler, eventName);
			RemoveEventHandler(eventName, handler.Target, handler.GetMethodInfo());
		}

		internal void RemoveEventHandler(NotifyCollectionChangedEventHandler? handler, [CallerMemberName] string eventName = "")
		{
			ValidateArguments(handler, eventName);
			RemoveEventHandler(eventName, handler.Target, handler.GetMethodInfo());
		}

		internal void RemoveEventHandler(PropertyChangedEventHandler? handler, [CallerMemberName] string eventName = "")
		{
			ValidateArguments(handler, eventName);
			RemoveEventHandler(eventName, handler.Target, handler.GetMethodInfo());
		}

		static void ValidateArguments([NotNull] object? handler, string eventName)
		{
			if (IsNullOrEmpty(eventName))
				throw new ArgumentNullException(nameof(eventName));

			if (handler == null)
				throw new ArgumentNullException(nameof(handler));
		}

		// The callback must not capture the subscriber; it receives the weak target when raised.
		internal void AddWeakEventHandler(string eventName, object subscriber, Action<object, object?, object?> callback)
			=> AddEventHandler(eventName, subscriber, callback);

		internal void RemoveWeakEventHandler(string eventName, object subscriber, Action<object, object?, object?> callback)
			=> RemoveEventHandler(eventName, subscriber, callback);

		void AddEventHandler(string eventName, object? handlerTarget, object handler)
		{
			if (!_eventHandlers.TryGetValue(eventName, out SubscriptionList? targets))
			{
				targets = new SubscriptionList();
				_eventHandlers.Add(eventName, targets);
			}

			if (handlerTarget == null)
			{
				// This event handler is a static method
				targets.AddSubscription(new Subscription(null, handler));
				return;
			}

			targets.AddSubscription(new Subscription(new WeakReference(handlerTarget), handler));
		}

		void RemoveEventHandler(string eventName, object? handlerTarget, object handler)
		{
			if (!_eventHandlers.TryGetValue(eventName, out SubscriptionList? subscriptions))
				return;

			for (int n = subscriptions.Count - 1; n >= 0; n--)
			{
				Subscription current = subscriptions[n];

				if (current.Subscriber != null && !current.Subscriber.IsAlive)
				{
					// If not alive, remove and continue
					subscriptions.RemoveAt(n);
					continue;
				}

				if (current.Subscriber?.Target == handlerTarget &&
					(ReferenceEquals(current.Handler, handler) ||
						(current.Handler is MethodInfo currentMethod && handler is MethodInfo method && currentMethod.Name == method.Name)))
				{
					// Found the match, we can break
					subscriptions.RemoveAt(n);
					break;
				}
			}

			subscriptions.SubscriptionsRemoved();
		}

		readonly struct Subscription : IEquatable<Subscription>
		{
			/// <summary>
			/// Initializes a new <see cref="Subscription"/> with a weak reference to the subscriber and the handler method.
			/// </summary>
			/// <param name="subscriber">A weak reference to the subscriber object.</param>
			/// <param name="handler">The open callback or method info of the handler to invoke.</param>
			public Subscription(WeakReference? subscriber, object handler)
			{
				Subscriber = subscriber;
				Handler = handler ?? throw new ArgumentNullException(nameof(handler));
			}

			public readonly WeakReference? Subscriber;
			public readonly object Handler;

			public bool Equals(Subscription other) => Subscriber == other.Subscriber && Handler == other.Handler;

			public override bool Equals(object? obj) => obj is Subscription other && Equals(other);

			public override int GetHashCode() => Subscriber?.GetHashCode() ?? 0 ^ Handler.GetHashCode();
		}
	}
}
