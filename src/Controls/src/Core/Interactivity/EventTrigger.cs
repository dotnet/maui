#nullable disable
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Controls.Internals;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// A trigger that fires actions in response to a specified event on the associated element.
	/// </summary>
	/// <remarks>
	/// Source-generated XAML can use <see cref="Create{TTarget, TEventHandler}" /> instead of
	/// the parameterless constructor. These triggers pass the associated element to actions,
	/// fix <see cref="Event" /> at creation, and only attach to their generated target type or a derived type.
	/// To preserve sender forwarding, change the event before attachment, or share a trigger across unrelated
	/// target types, create a parameterless trigger in code or set <c>Inflator="Runtime"</c> on the
	/// corresponding <c>MauiXaml</c> item. Both alternatives use reflection and require event metadata.
	/// </remarks>
	[ContentProperty("Actions")]
	public sealed class EventTrigger : TriggerBase
	{
		readonly IEventSubscription _eventSubscription;
		readonly bool _eventIsMutable;
		string _eventname;

		/// <summary>
		/// Initializes a new <see cref="EventTrigger" /> instance.
		/// </summary>
		[RequiresDynamicCode("EventTrigger resolves event delegates at runtime. Use EventTrigger.Create to subscribe without dynamic code.")]
		[RequiresUnreferencedCode("EventTrigger resolves events by name at runtime. Use EventTrigger.Create to preserve event metadata.")]
		public EventTrigger() : this(typeof(BindableObject), null, new ReflectionEventSubscription(forwardSender: true), true)
		{
		}

		EventTrigger(Type targetType, string eventName, IEventSubscription eventSubscription, bool eventIsMutable) : base(targetType)
		{
			Actions = new SealedList<TriggerAction>();
			_eventname = eventName;
			_eventSubscription = eventSubscription;
			_eventIsMutable = eventIsMutable;
		}

		/// <summary>
		/// Creates an <see cref="EventTrigger" /> that subscribes to an event with supplied compile-time delegates.
		/// </summary>
		/// <typeparam name="TTarget">The type that owns the event.</typeparam>
		/// <typeparam name="TEventHandler">The exact delegate type of the event.</typeparam>
		/// <param name="eventName">The event name stored by the trigger.</param>
		/// <param name="addHandler">Adds an event handler to a target instance.</param>
		/// <param name="removeHandler">Removes an event handler from a target instance.</param>
		/// <param name="createHandler">Creates an event handler that invokes the supplied action.</param>
		/// <param name="isStaticEvent"><see langword="true" /> when the event is static.</param>
		/// <returns>A new event trigger whose <see cref="Event" /> value is fixed.</returns>
		/// <remarks>
		/// This method is intended for generated code. Exact <typeparamref name="TTarget" /> instances use no reflection.
		/// For derived runtime types, the supplied delegates are used unless the derived type hides the event
		/// and hidden-event reflection is enabled. NativeAOT uses the supplied delegates. When publishing a
		/// trimmed app, set the runtime host configuration option <c>Microsoft.Maui.EventTrigger.HiddenEventReflectionSupported</c>
		/// to <c>false</c> to avoid looking up hidden events, or generate a trigger for the derived target directly.
		/// </remarks>
		public static EventTrigger Create<TTarget, TEventHandler>(
			string eventName,
			Action<TTarget, TEventHandler> addHandler,
			Action<TTarget, TEventHandler> removeHandler,
			Func<Action, TEventHandler> createHandler,
			bool isStaticEvent = false)
			where TTarget : BindableObject
			where TEventHandler : Delegate
		{
			if (string.IsNullOrEmpty(eventName))
				throw new ArgumentException("The event name cannot be null or empty.", nameof(eventName));
			if (addHandler is null)
				throw new ArgumentNullException(nameof(addHandler));
			if (removeHandler is null)
				throw new ArgumentNullException(nameof(removeHandler));
			if (createHandler is null)
				throw new ArgumentNullException(nameof(createHandler));

			return new EventTrigger(
				typeof(TTarget),
				eventName,
				new StaticEventSubscription<TTarget, TEventHandler>(addHandler, removeHandler, createHandler, isStaticEvent),
				eventIsMutable: false);
		}

		/// <summary>
		/// Gets the collection of <see cref="TriggerAction" /> objects to invoke when the event fires.
		/// </summary>
		public IList<TriggerAction> Actions { get; }

		/// <summary>
		/// Gets or sets the name of the event that triggers the actions.
		/// </summary>
		/// <remarks>The value cannot be changed after an <see cref="EventTrigger" /> is applied, or after it is created with <see cref="Create{TTarget, TEventHandler}" />.</remarks>
		public string Event
		{
			get { return _eventname; }
			set
			{
				if (_eventname == value)
					return;
				if (IsSealed)
					throw new InvalidOperationException("Event cannot be changed once the Trigger has been applied");
				if (!_eventIsMutable)
					throw new InvalidOperationException("Event cannot be changed on an EventTrigger created with Create");
				OnPropertyChanging();
				_eventname = value;
				OnPropertyChanged();
			}
		}

		internal override void OnAttachedTo(BindableObject bindable)
		{
			base.OnAttachedTo(bindable);
			_eventSubscription.Attach(this, bindable);
		}

		internal override void OnDetachingFrom(BindableObject bindable)
		{
			_eventSubscription.Detach(this, bindable);
			base.OnDetachingFrom(bindable);
		}

		internal override void OnSeal()
		{
			base.OnSeal();
			((SealedList<TriggerAction>)Actions).IsReadOnly = true;
		}

		void InvokeActions(BindableObject bindable)
		{
			foreach (TriggerAction action in Actions)
				action.DoInvoke(bindable);
		}

		interface IEventSubscription
		{
			void Attach(EventTrigger trigger, BindableObject bindable);
			void Detach(EventTrigger trigger, BindableObject bindable);
		}

		sealed class StaticEventSubscription<TTarget, TEventHandler>(
			Action<TTarget, TEventHandler> addHandler,
			Action<TTarget, TEventHandler> removeHandler,
			Func<Action, TEventHandler> createHandler,
			bool isStaticEvent) : IEventSubscription
			where TTarget : BindableObject
			where TEventHandler : Delegate
		{
			readonly ConditionalWeakTable<TTarget, HandlerRegistration> _registrations = new();
			ReflectionEventSubscription _reflectionEventSubscription;

			public void Attach(EventTrigger trigger, BindableObject bindable)
			{
				var runtimeType = bindable.GetType();
				if (runtimeType != typeof(TTarget) && HiddenEventReflectionSupported
					&& TryAttachHiddenEvent(trigger, bindable, runtimeType))
				{
					return;
				}

				var target = (TTarget)bindable;
				if (_registrations.TryGetValue(target, out _))
					return;

				var weakTarget = new WeakReference<TTarget>(target);
				var weakTrigger = new WeakReference<EventTrigger>(trigger);
				var remove = removeHandler;
				var staticEvent = isStaticEvent;
				HandlerRegistration registration = null;
				var handler = createHandler(() =>
				{
					if (weakTarget.TryGetTarget(out var associatedTarget) && weakTrigger.TryGetTarget(out var associatedTrigger))
						associatedTrigger.InvokeActions(associatedTarget);
					else if (staticEvent)
						registration?.Remove(remove);
				});

				if (handler is null)
					throw new InvalidOperationException("The generated event handler factory returned null.");

				registration = new HandlerRegistration(handler);
				addHandler(target, handler);
				_registrations.Add(target, registration);
			}

			[RequiresDynamicCode("Hidden EventTrigger subscriptions resolve delegates at runtime.")]
			[RequiresUnreferencedCode("Hidden EventTrigger subscriptions reflect on events declared by runtime types.")]
			bool TryAttachHiddenEvent(EventTrigger trigger, BindableObject bindable, Type runtimeType)
			{
				for (var type = runtimeType; type != typeof(TTarget); type = type.BaseType)
				{
					var declaredEvent = type.GetEvent(trigger.Event, BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly);
					if (declaredEvent?.AddMethod is { } accessor)
					{
						if (accessor.GetBaseDefinition().DeclaringType.IsAssignableFrom(typeof(TTarget)))
							return false;

						(_reflectionEventSubscription ??= new ReflectionEventSubscription(forwardSender: false)).Attach(trigger, bindable, declaredEvent);
						return true;
					}
				}

				return false;
			}

			public void Detach(EventTrigger trigger, BindableObject bindable)
			{
				_reflectionEventSubscription?.Detach(trigger, bindable);
				var target = (TTarget)bindable;
				if (!_registrations.TryGetValue(target, out var registration))
					return;

				removeHandler(target, registration.Handler);
				_registrations.Remove(target);
			}

			sealed class HandlerRegistration(TEventHandler handler)
			{
				int _removed;

				public TEventHandler Handler { get; } = handler;

				public void Remove(Action<TTarget, TEventHandler> removeHandler)
				{
					if (Interlocked.Exchange(ref _removed, 1) == 0)
						removeHandler(default, Handler);
				}
			}
		}

		const string HiddenEventReflectionSwitch = "Microsoft.Maui.EventTrigger.HiddenEventReflectionSupported";

		[FeatureSwitchDefinition(HiddenEventReflectionSwitch)]
		static bool HiddenEventReflectionEnabled =>
			!AppContext.TryGetSwitch(HiddenEventReflectionSwitch, out var enabled) || enabled;

		[FeatureGuard(typeof(RequiresDynamicCodeAttribute))]
		[FeatureGuard(typeof(RequiresUnreferencedCodeAttribute))]
		[UnconditionalSuppressMessage("Trimming", "IL4000", Justification = "Trimmed apps can disable hidden event reflection using the feature switch.")]
		static bool HiddenEventReflectionSupported =>
			System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported && HiddenEventReflectionEnabled;

		sealed class ReflectionEventSubscription(bool forwardSender) : IEventSubscription
		{
			readonly ConditionalWeakTable<BindableObject, HandlerRegistration> _registrations = new();

			public void Attach(EventTrigger trigger, BindableObject bindable) => Attach(trigger, bindable, null);

			[UnconditionalSuppressMessage("AOT", "IL3050", Justification = "The parameterless constructor is annotated, and generated subscriptions reach this strategy only for a hidden event on a runtime-derived target.")]
			[UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "The parameterless constructor is annotated, and generated subscriptions reach this strategy only for a hidden event on a runtime-derived target.")]
			public void Attach(EventTrigger trigger, BindableObject bindable, EventInfo eventInfo)
			{
				if (string.IsNullOrEmpty(trigger.Event) || _registrations.TryGetValue(bindable, out _))
					return;

				eventInfo ??= bindable.GetType().GetRuntimeEvent(trigger.Event);
				if (eventInfo?.EventHandlerType is null)
				{
					LogAttachmentFailure(trigger, bindable);
					return;
				}

				var callback = new ReflectionEventCallback(trigger, bindable, forwardSender);
				Delegate handler;
				try
				{
					handler = ((EventHandler)callback.OnEventTriggered).Method.CreateDelegate(eventInfo.EventHandlerType, callback);
				}
				catch (ArgumentException)
				{
					LogAttachmentFailure(trigger, bindable);
					return;
				}

				object eventTarget = eventInfo.AddMethod?.IsStatic == true ? null : bindable;
				var registration = new HandlerRegistration(eventInfo, eventTarget is null ? null : new WeakReference<object>(eventTarget), handler);
				callback.Registration = registration;
				try
				{
					eventInfo.AddEventHandler(eventTarget, handler);
				}
				catch (Exception ex) when (ex is ArgumentException or MethodAccessException or TargetException or TargetInvocationException)
				{
					LogAttachmentFailure(trigger, bindable);
					return;
				}

				_registrations.Add(bindable, registration);
			}

			public void Detach(EventTrigger trigger, BindableObject bindable)
			{
				if (!_registrations.TryGetValue(bindable, out var registration))
					return;

				registration.Detach();
				_registrations.Remove(bindable);
			}

			static void LogAttachmentFailure(EventTrigger trigger, BindableObject bindable)
				=> MauiLogger<EventTrigger>.Log(LogLevel.Warning, $"Cannot attach EventTrigger to {bindable.GetType()}.{trigger.Event}. Check if the handler exists and if the signature is right.");

			// The event publisher roots this registration through the handler, and a forwarded event's publisher
			// can outlive the associated element, so an instance event target is only weakly referenced.
			sealed class HandlerRegistration(EventInfo eventInfo, WeakReference<object> weakEventTarget, Delegate handler)
			{
				int _detached;

				public EventInfo EventInfo { get; } = eventInfo;
				public Delegate Handler { get; } = handler;

				public void Detach()
				{
					object eventTarget = null;
					if (weakEventTarget is not null && !weakEventTarget.TryGetTarget(out eventTarget))
						return;

					if (Interlocked.Exchange(ref _detached, 1) == 0)
						EventInfo.RemoveEventHandler(eventTarget, Handler);
				}
			}

			sealed class ReflectionEventCallback(EventTrigger trigger, BindableObject bindable, bool forwardSender)
			{
				readonly WeakReference<EventTrigger> _weakTrigger = new(trigger);
				readonly WeakReference<BindableObject> _weakBindable = new(bindable);

				public HandlerRegistration Registration { get; set; }

				public void OnEventTriggered(object sender, EventArgs args)
				{
					if (_weakTrigger.TryGetTarget(out var associatedTrigger) && _weakBindable.TryGetTarget(out var associatedBindable))
					{
						associatedTrigger.InvokeActions((forwardSender ? sender as BindableObject : null) ?? associatedBindable);
						return;
					}

					Registration?.Detach();
				}
			}
		}
	}
}