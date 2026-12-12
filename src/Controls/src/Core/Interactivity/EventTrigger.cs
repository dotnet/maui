#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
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
		readonly WeakList<BindableObject> _associatedObjects = new();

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
			_associatedObjects.Add(bindable);
		}

		internal override void OnDetachingFrom(BindableObject bindable)
		{
			var count = 0;
			foreach (var target in _associatedObjects)
			{
				if (target == bindable)
					count++;
			}
			for (int i = 0; i < count; i++)
			{
				DetachHandlerFrom(bindable);
				_associatedObjects.Remove(bindable);
			}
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
				_eventinfo.AddEventHandler(bindable, _handlerdelegate);
		}

		void DetachHandlerFrom(BindableObject bindable)
		{
			if (_eventinfo != null && _handlerdelegate != null)
				_eventinfo.RemoveEventHandler(bindable, _handlerdelegate);
		}

		void OnEventTriggered(object sender, EventArgs e)
		{
			var bindable = (BindableObject)sender;
			foreach (TriggerAction action in Actions)
				action.DoInvoke(bindable);
		}
	}
}