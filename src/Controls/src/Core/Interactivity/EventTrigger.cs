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
		readonly ConditionalWeakTable<BindableObject, StaticEventSubscriptions> _staticEventSubscriptions = new();

		EventInfo _eventinfo;

		string _eventname;
		Delegate _handlerdelegate;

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
			if (!string.IsNullOrEmpty(Event))
				AttachHandlerTo(bindable);
			_associatedObjects.Add(new WeakReference<BindableObject>(bindable));
		}

		internal override void OnDetachingFrom(BindableObject bindable)
		{
			_associatedObjects.RemoveAll(wr =>
			{
				if (wr.TryGetTarget(out var target) && target == bindable)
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
			try
			{
				_eventinfo = bindable.GetType().GetRuntimeEvent(Event);
				_handlerdelegate = ((EventHandler)OnEventTriggered).Method.CreateDelegate(_eventinfo.EventHandlerType, this);
			}
			catch (Exception)
			{
				MauiLogger<EventTrigger>.Log(LogLevel.Warning, $"Cannot attach EventTrigger to {bindable.GetType()}.{Event}. Check if the handler exists and if the signature is right.");
			}
			if (_eventinfo != null && _handlerdelegate != null)
			{
				_eventinfo.AddEventHandler(bindable, _handlerdelegate);
				if (_eventinfo.GetAddMethod(true).IsStatic)
				{
					_staticEventSubscriptions.GetValue(bindable, _ => new StaticEventSubscriptions()).Add(_eventinfo, _handlerdelegate);
				}
			}
		}

		void DetachHandlerFrom(BindableObject bindable)
		{
			if (_staticEventSubscriptions.TryGetValue(bindable, out var subscriptions))
			{
				subscriptions.UnsubscribeAll();
				_staticEventSubscriptions.Remove(bindable);
			}
			else if (_eventinfo is not null && _handlerdelegate is not null && !_eventinfo.GetAddMethod(true).IsStatic)
			{
				_eventinfo.RemoveEventHandler(bindable, _handlerdelegate);
			}
		}

		sealed class StaticEventSubscriptions
		{
			readonly List<(EventInfo EventInfo, Delegate Handler)> _registrations = new();

			~StaticEventSubscriptions() => UnsubscribeAll();

			public void Add(EventInfo eventInfo, Delegate handler) => _registrations.Add((eventInfo, handler));

			public void UnsubscribeAll()
			{
				foreach (var (eventInfo, handler) in _registrations)
				{
					eventInfo.RemoveEventHandler(null, handler);
				}

				_registrations.Clear();
				GC.SuppressFinalize(this);
			}
		}

		void OnEventTriggered(object sender, EventArgs e)
		{
			var bindable = (BindableObject)sender;
			foreach (TriggerAction action in Actions)
				action.DoInvoke(bindable);
		}
	}
}