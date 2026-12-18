#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Controls.Internals;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// A trigger that fires actions in response to a specified event on the associated element.
	/// </summary>
	[ContentProperty("Actions")]
	public sealed class EventTrigger : TriggerBase
	{
		static readonly MethodInfo s_handlerinfo = typeof(EventTrigger).GetRuntimeMethods().Single(mi => mi.Name == "OnEventTriggered" && mi.IsPublic == false);
		readonly List<WeakReference<BindableObject>> _associatedObjects = new List<WeakReference<BindableObject>>();
		readonly ConditionalWeakTable<BindableObject, List<(EventInfo EventInfo, Delegate Handler)>> _instanceEventSubscriptions = new();
		readonly ConditionalWeakTable<BindableObject, List<Delegate>> _staticEventHandlers = new();
		static readonly List<StaticEventSubscription> s_staticEventSubscriptions = new();
		static readonly object s_staticEventSubscriptionsLock = new();

		string _eventname;

		/// <summary>
		/// Initializes a new <see cref="EventTrigger" /> instance.
		/// </summary>
		public EventTrigger() : base(typeof(BindableObject))
		{
			Actions = new SealedList<TriggerAction>();
		}

		/// <summary>
		/// Gets the collection of <see cref="TriggerAction" /> objects to invoke when the event fires.
		/// </summary>
		public IList<TriggerAction> Actions { get; }

		/// <summary>
		/// Gets or sets the name of the event that triggers the actions.
		/// </summary>
		public string Event
		{
			get { return _eventname; }
			set
			{
				if (_eventname == value)
					return;
				if (IsSealed)
					throw new InvalidOperationException("Event cannot be changed once the Trigger has been applied");
				OnPropertyChanging();
				_eventname = value;
				OnPropertyChanged();
			}
		}

		internal override void OnAttachedTo(BindableObject bindable)
		{
			base.OnAttachedTo(bindable);
			_associatedObjects.RemoveAll(wr => !wr.TryGetTarget(out _));
			if (!string.IsNullOrEmpty(Event))
				AttachHandlerTo(bindable);
			_associatedObjects.Add(new WeakReference<BindableObject>(bindable));
		}

		internal override void OnDetachingFrom(BindableObject bindable)
		{
			_associatedObjects.RemoveAll(wr =>
			{
				if (!wr.TryGetTarget(out var target))
					return true;
				if (target == bindable)
				{
					DetachHandlerFrom(bindable);
					return true;
				}
				return false;
			});
			base.OnDetachingFrom(bindable);
		}

		internal override void OnSeal()
		{
			base.OnSeal();
			((SealedList<TriggerAction>)Actions).IsReadOnly = true;
		}

		void AttachHandlerTo(BindableObject bindable)
		{
			EventInfo eventInfo = null;
			Delegate handler = null;
			try
			{
				eventInfo = bindable.GetType().GetRuntimeEvent(Event);
				if (eventInfo.GetAddMethod(true).IsStatic)
				{
					var callback = new EventCallback(this);
					handler = ((EventHandler)callback.OnEventTriggered).Method.CreateDelegate(eventInfo.EventHandlerType, callback);
				}
				else
				{
					handler = ((EventHandler)OnEventTriggered).Method.CreateDelegate(eventInfo.EventHandlerType, this);
				}
			}
			catch (Exception)
			{
				MauiLogger<EventTrigger>.Log(LogLevel.Warning, $"Cannot attach EventTrigger to {bindable.GetType()}.{Event}. Check if the handler exists and if the signature is right.");
			}
			if (eventInfo is not null && handler is not null)
			{
				var isStatic = eventInfo.GetAddMethod(true).IsStatic;
				if (isStatic)
				{
					PruneDeadStaticEventSubscriptions(eventInfo);
				}
				eventInfo.AddEventHandler(bindable, handler);
				if (isStatic)
				{
					_staticEventHandlers.GetValue(bindable, _ => new()).Add(handler);
					lock (s_staticEventSubscriptionsLock)
						s_staticEventSubscriptions.Add(new StaticEventSubscription(this, bindable, eventInfo, handler));
				}
				else
				{
					_instanceEventSubscriptions.GetValue(bindable, _ => new()).Add((eventInfo, handler));
				}
			}
		}

		void DetachHandlerFrom(BindableObject bindable)
		{
			foreach (var subscription in GetStaticEventSubscriptions(bindable))
			{
				RemoveStaticEventSubscription(subscription);
			}
			_staticEventHandlers.Remove(bindable);
			if (_instanceEventSubscriptions.TryGetValue(bindable, out var subscriptions))
			{
				foreach (var (eventInfo, handler) in subscriptions)
					eventInfo.RemoveEventHandler(bindable, handler);
				_instanceEventSubscriptions.Remove(bindable);
			}
		}

		StaticEventSubscription[] GetStaticEventSubscriptions(BindableObject bindable)
		{
			lock (s_staticEventSubscriptionsLock)
				return s_staticEventSubscriptions.Where(subscription =>
					subscription.Owner.TryGetTarget(out var owner) && owner == this &&
					subscription.Target.TryGetTarget(out var target) && target == bindable).ToArray();
		}

		static void PruneDeadStaticEventSubscriptions(EventInfo eventInfo)
		{
			StaticEventSubscription[] deadSubscriptions;
			lock (s_staticEventSubscriptionsLock)
				deadSubscriptions = s_staticEventSubscriptions.Where(subscription =>
					subscription.EventInfo.Equals(eventInfo) &&
					(!subscription.Target.TryGetTarget(out _) || !subscription.Handler.TryGetTarget(out _))).ToArray();

			foreach (var subscription in deadSubscriptions)
			{
				try
				{
					RemoveStaticEventSubscription(subscription);
				}
				catch (Exception exception)
				{
					MauiLogger<EventTrigger>.Log(LogLevel.Warning, exception, $"Failed to remove a dead EventTrigger subscription from {eventInfo.DeclaringType}.{eventInfo.Name}.");
				}
			}
		}

		static void RemoveStaticEventSubscription(StaticEventSubscription subscription)
		{
			lock (s_staticEventSubscriptionsLock)
			{
				if (!s_staticEventSubscriptions.Remove(subscription))
					return;
			}

			if (!subscription.Handler.TryGetTarget(out var handler))
				return;

			try
			{
				subscription.EventInfo.RemoveEventHandler(null, handler);
			}
			catch
			{
				lock (s_staticEventSubscriptionsLock)
					s_staticEventSubscriptions.Add(subscription);
				throw;
			}
		}

		sealed class StaticEventSubscription
		{
			public StaticEventSubscription(EventTrigger owner, BindableObject target, EventInfo eventInfo, Delegate handler)
			{
				Owner = new WeakReference<EventTrigger>(owner);
				Target = new WeakReference<BindableObject>(target);
				EventInfo = eventInfo;
				Handler = new WeakReference<Delegate>(handler);
			}

			public WeakReference<EventTrigger> Owner { get; }
			public WeakReference<BindableObject> Target { get; }
			public EventInfo EventInfo { get; }
			public WeakReference<Delegate> Handler { get; }
		}

		sealed class EventCallback
		{
			readonly EventTrigger _trigger;

			public EventCallback(EventTrigger trigger) => _trigger = trigger;

			public void OnEventTriggered(object sender, EventArgs e) => _trigger.OnEventTriggered(sender, e);
		}

		void OnEventTriggered(object sender, EventArgs e)
		{
			var bindable = (BindableObject)sender;
			foreach (TriggerAction action in Actions)
				action.DoInvoke(bindable);
		}
	}
}