#nullable disable
using System;
using System.Buffers;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Dispatching;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// Provides a mechanism to propagate data changes from one object to another. Enables validation, type coercion, and an event system.
	/// </summary>
	/// <remarks>The <see cref="BindableObject" /> class provides a data storage mechanism that enables the application developer to synchronize data between objects in response to changes, for example, between the View and View Model in the MVVM design pattern. All of the visual elements in the <c>Microsoft.Maui.Controls</c> namespace inherit from <see cref="BindableObject" /> class, so they can all be used to bind the data behind their user interface.</remarks>
	[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicEvents)]
	public abstract partial class BindableObject : INotifyPropertyChanged, IDynamicResourceHandler
	{
		// Keep common property-store snapshots off the pool; larger stores use a cleared rental below.
		const int SmallStackedPropertyContexts = 8;
		const int MaxStackedPropertyContexts = 32;

		IDispatcher _dispatcher;

		/// <summary>
		/// Gets the dispatcher that was available when this bindable object was created,
		/// otherwise tries to find the nearest available dispatcher (probably the window's/app's).
		/// </summary>
		public IDispatcher Dispatcher =>
			_dispatcher ??= this.FindDispatcher();

		/// <summary>
		/// Initializes a new instance of the <see cref="BindableObject"/> class.
		/// </summary>
		public BindableObject()
		{
			// try use the current thread's dispatcher
			_dispatcher = Dispatching.Dispatcher.GetForCurrentThread();
			_tracksPropertySets = this is Element;
		}

		internal ushort _triggerCount = 0;
		internal Dictionary<TriggerBase, SetterSpecificity> _triggerSpecificity;
		PropertyContextStore _properties;
		bool _applying;
		// Only elements forward sets to a handler; plain bindable objects skip the notification marker and completion hook.
		readonly bool _tracksPropertySets;
		WeakReference _inheritedContext;

		/// <summary>Bindable property for <see cref="BindingContext"/>.</summary>
		[BindableProperty<object>]
		public static readonly BindableProperty BindingContextProperty =
			BindableProperty<object>.CreateCompatible(nameof(BindingContext), typeof(BindableObject), propertyChanged: BindingContextPropertyChanged);

		/// <summary>
		/// Gets or sets an object that contains the properties that will be targeted by the bound properties that belong to this <see cref="BindableObject" />.
		/// This is a bindable property.
		/// </summary>
		public object BindingContext
		{
			get => _inheritedContext?.Target ?? GetValue(BindingContextProperty);
			set => SetValue(BindingContextProperty, value);
		}

		/// <summary>
		/// Occurs when a property value changes.
		/// </summary>
		public event PropertyChangedEventHandler PropertyChanged
		{
			add => _propertyChanged.Add(value);
			remove => _propertyChanged.Remove(value);
		}

		// Every binding whose source is this object subscribes here, e.g. one per item for a RelativeSource binding
		// to a shared ancestor.
		ScalableEventHandler<PropertyChangedEventHandler> _propertyChanged;

		internal Delegate[] GetPropertyChangedInvocationList() => _propertyChanged.GetInvocationList();

		/// <summary>
		/// Occurs when a property value is changing.
		/// </summary>
		public event PropertyChangingEventHandler PropertyChanging
		{
			add => _propertyChanging.Add(value);
			remove => _propertyChanging.Remove(value);
		}

		ScalableEventHandler<PropertyChangingEventHandler> _propertyChanging;

		/// <summary>
		/// Occurs when the value of the <see cref="BindingContext"/> property changes.
		/// </summary>
		public event EventHandler BindingContextChanged
		{
			add => _bindingContextChanged.Add(value);
			remove => _bindingContextChanged.Remove(value);
		}

		// Every RelativeSource ancestor binding in an items layout subscribes to its shared ancestors.
		ScalableEventHandler<EventHandler> _bindingContextChanged;

		/// <summary>
		/// Clears any value that is previously set for a bindable property.
		/// </summary>
		/// <param name="property">The <see cref="BindableProperty"/> to clear the value for.</param>
		/// <exception cref="ArgumentNullException">Thrown when <paramref name="property"/> is <see langword="null"/>.</exception>
		/// <remarks>When <paramref name="property"/> is read-only, nothing will happen.</remarks>
		public void ClearValue(BindableProperty property)
		{
			if (property == null)
				throw new ArgumentNullException(nameof(property));

			if (property.IsReadOnly)
			{
				MauiLogger<BindableObject>.Log(LogLevel.Warning, $"Cannot set the BindableProperty \"{property.PropertyName}\" because it is readonly.");
				return;
			}

			ClearValueCore(property, SetterSpecificity.ManualValueSetter);
		}

		internal void ClearValue(BindableProperty property, SetterSpecificity specificity)
		{
			if (property == null)
				throw new ArgumentNullException(nameof(property));

			if (property.IsReadOnly)
			{
				MauiLogger<BindableObject>.Log(LogLevel.Warning, $"Cannot set the BindableProperty \"{property.PropertyName}\" because it is readonly.");
				return;
			}

			ClearValueCore(property, specificity);
		}

		/// <summary>
		/// Clears any value that is previously set for a bindable property, identified by its key.
		/// </summary>
		/// <param name="propertyKey">The key that identifies the bindable property to clear the value for.</param>
		/// <exception cref="ArgumentNullException">Thrown when <paramref name="propertyKey"/> is <see langword="null"/>.</exception>
		/// <exception cref="InvalidOperationException">Thrown when <paramref name="propertyKey"/> is a read-only property.</exception>
		public void ClearValue(BindablePropertyKey propertyKey)
		{
			if (propertyKey == null)
				throw new ArgumentNullException(nameof(propertyKey));

			ClearValueCore(propertyKey.BindableProperty, SetterSpecificity.ManualValueSetter);
		}

		void ClearValueCore(BindableProperty property, SetterSpecificity specificity)
		{

			BindablePropertyContext bpcontext = GetContextForUpdate(property);
			if (bpcontext == null)
				return;

			if (property.KeepHandlerValueOnShadowedWrite != null && bpcontext.DelayedSetters is { } pending)
			{
				// A clear supersedes pending raw writes at the same specificity, not the other queued setters.
				foreach (var setter in pending)
				{
					if (setter is { CoerceOnReplay: true } && setter.Specificity == specificity)
						setter.IsCanceled = true;
				}
			}

			if (bpcontext.IsTyped && !property.RecoerceAfterPropertyChanging)
			{
				property.ClearTypedValue(this, bpcontext, specificity);
				return;
			}

			var original = bpcontext.Values.GetSpecificityAndValue();
			if (original.Key == SetterSpecificity.FromHandler)
			{
				bpcontext.Values.Remove(SetterSpecificity.FromHandler);
			}

			var fallback = bpcontext.Values.GetClearedValue(specificity);
			var newValue = CoerceValueForClear(property, fallback);
			var changed = !IsSameValue(property, original.Value, newValue);
			var oldValue = original.Value;
			if (changed)
			{
				var beforeChanging = property.RecoerceAfterPropertyChanging ? bpcontext.Values.GetValue() : null;
				property.PropertyChanging?.Invoke(this, original.Value, newValue);
				NotifyPropertyChanging(property);

				if (property.RecoerceAfterPropertyChanging)
				{
					var afterChanging = bpcontext.Values.GetValue();
					if (!IsSameValue(property, beforeChanging, afterChanging))
						oldValue = afterChanging;
				}
			}

			bpcontext.Values.Remove(specificity);

			if (property.RecoerceAfterPropertyChanging)
			{
				newValue = bpcontext.Values.GetValue();
				changed = !IsSameValue(property, oldValue, newValue);
			}

			if (changed)
				bpcontext.Attributes &= ~BindableContextAttributes.CheckCoercibleBindingWrite;

			//there's some side effect implemented in CoerceValue (see IsEnabled) that we need to trigger here
			if (property.CoerceValue != null)
				property.CoerceValue(this, fallback);

			OnBindablePropertySet(property, oldValue, newValue, changed, changed);
		}

		// VisualStateGroupList has value equality, but each style application owns its own clone
		// and must be notified when swapped (#16569).
		static bool IsSameValue(BindableProperty property, object value, object original)
			=> property.CompareByReference || ReferenceEquals(property, BindingContextProperty) || ReferenceEquals(property, VisualStateManager.VisualStateGroupsProperty)
				? ReferenceEquals(value, original)
				: Equals(value, original);

		/// <summary>
		/// Returns the value that is contained in the given bindable property.
		/// </summary>
		/// <param name="property">The bindable property for which to get the value.</param>
		/// <returns>The value that is contained in the <see cref="BindableProperty" />.</returns>
		/// <exception cref="ArgumentNullException">Thrown when <paramref name="property"/> is <see langword="null"/>.</exception>
		/// <remarks>
		/// <see cref="GetValue(BindableProperty)" /> and <see cref="SetValue(BindableProperty, object)" /> are used to access the values of properties that are implemented by a <see cref="BindableProperty" />.
		/// That is, application developers typically provide an interface for a bound property by defining a <see langword="public" /> property whose <see langword="get" /> accessor casts the result of <see cref="GetValue(BindableProperty)" /> to the appropriate type and returns it, and whose <see langword="set" /> accessor uses <see cref="SetValue(BindableProperty, object)" /> to set the value on the correct property.
		/// Application developers should perform no other steps in the public property that defines the interface of the bound property.
		/// </remarks>
		public object GetValue(BindableProperty property)
		{
			if (property == null)
				throw new ArgumentNullException(nameof(property));

			if (!_properties.TryGetValue(property.InternalId, out var context))
			{
				if (property.DefaultValueCreator == null)
					return property.HasInstanceDefault ? property.GetDefaultValue(this) : property.DefaultValue;
				context = CreateContext(property);
			}

			EnsureDefaultValueForRead(context);
			return context.GetValueAsObject();
		}

		// Used by Visual Studio Live Property Explorer via reflection; do not remove without coordinating with VS.
		internal LocalValueEnumerator GetLocalValueEnumerator() => new LocalValueEnumerator(this);

		// Stored values first, then the properties the object holds itself (BindableProperty<T>.InstanceDefault, such as
		// X, Y, Width, Height and Navigation) that count as set but aren't stored, so tooling lists them as before.
		internal sealed class LocalValueEnumerator : IEnumerator<LocalValueEntry>
		{
			readonly BindableObject _bindableObject;
			int _propertyIndex;
			int _instanceDefaultIndex;

			internal LocalValueEnumerator(BindableObject bindableObject)
			{
				_bindableObject = bindableObject;
			}

			object IEnumerator.Current => Current;
			public LocalValueEntry Current { get; private set; }

			public bool MoveNext()
			{
				var contexts = _bindableObject._properties.Contexts;
				if (_propertyIndex < contexts.Length)
				{
					var context = contexts[_propertyIndex++];
					if ((context.Attributes & BindableContextAttributes.IsDefaultValueDeferred) != 0 && context.Values.GetSpecificity() == SetterSpecificity.DefaultValue)
						_bindableObject.CreateDeferredDefaultValue(context);
					Current = new LocalValueEntry(context.Property, context.Values.GetValue(), context.Attributes);
					return true;
				}

				var instanceDefaults = BindableProperty.InstanceDefaultProperties;
				while (_instanceDefaultIndex < instanceDefaults.Length)
				{
					var property = instanceDefaults[_instanceDefaultIndex++];
					if (property.DeclaringType.IsInstanceOfType(_bindableObject)
						&& _bindableObject.GetContext(property) is null
						&& property.IsInstanceDefaultSet(_bindableObject))
					{
						Current = new LocalValueEntry(property, property.GetDefaultValue(_bindableObject), default);
						return true;
					}
				}

				Current = null;
				return false;
			}

			public void Dispose()
			{
			}

			void IEnumerator.Reset()
			{
				_propertyIndex = 0;
				_instanceDefaultIndex = 0;
				Current = null;
			}
		}

		internal sealed class LocalValueEntry
		{
			internal LocalValueEntry(BindableProperty property, object value, BindableContextAttributes attributes)
			{
				Property = property;
				Value = value;
				Attributes = attributes;
			}

			public BindableProperty Property { get; }
			public object Value { get; }
			public BindableContextAttributes Attributes { get; }
		}

		/// <summary>Gets the value of <paramref name="property"/> if it has one other than its default value.</summary>
		internal bool TryGetNonDefaultValue<T>(BindableProperty property, out T value)
		{
			if (_properties.TryGetValue(property.InternalId, out var context))
			{
				var pair = context.Values.GetSpecificityAndValue();
				if (pair.Key != SetterSpecificity.DefaultValue)
				{
					value = (T)pair.Value;
					return true;
				}
			}

			value = default;
			return false;
		}

		/// <summary>
		/// Determines whether or not a bindable property exists and has a value set.
		/// </summary>
		/// <param name="targetProperty">The bindable property to check if a value is currently set.</param>
		/// <returns><see langword="true"/> if the target property exists and has been set. Otherwise <see langword="false"/>.</returns>
		/// <exception cref="ArgumentNullException">Thrown when <paramref name="targetProperty"/> is <see langword="null"/>.</exception>
		public bool IsSet(BindableProperty targetProperty)
		{
			// Only the specificity is read: a deferred default value stays deferred.
			if (!_properties.TryGetValue((targetProperty ?? throw new ArgumentNullException(nameof(targetProperty))).InternalId, out var bpcontext))
				return targetProperty.HasInstanceDefault && targetProperty.IsInstanceDefaultSet(this);
			if ((bpcontext.Attributes & BindableContextAttributes.IsDefaultValueCreated) == BindableContextAttributes.IsDefaultValueCreated)
				return true;
			return bpcontext.Values.GetSpecificity() != SetterSpecificity.DefaultValue;
		}

		/// <summary>
		/// Determines whether a bindable property has been set by a local value, style, binding, or other non-default specificity.
		/// Unlike IsSet, default-value creation does not count as explicit.
		/// </summary>
		/// <param name="targetProperty">The bindable property to check if a value is explicitly set.</param>
		/// <returns><see langword="true"/> if the target property exists and has been explicitly set. Otherwise <see langword="false"/>.</returns>
		/// <exception cref="ArgumentNullException">Thrown when <paramref name="targetProperty"/> is <see langword="null"/>.</exception>
		internal bool IsSetExplicitly(BindableProperty targetProperty)
		{
			return _properties.TryGetValue((targetProperty ?? throw new ArgumentNullException(nameof(targetProperty))).InternalId, out var bpcontext)
				&& bpcontext.Values.GetSpecificity() != SetterSpecificity.DefaultValue;
		}


		/// <summary>
		/// Removes a previously set binding from a bindable property.
		/// </summary>
		/// <param name="property">The bindable property from which to remove bindings.</param>
		/// <exception cref="ArgumentNullException">Thrown when <paramref name="property"/> is <see langword="null"/>.</exception>
		/// <remarks>When <paramref name="property" /> is not currently bound, nothing will happen.</remarks>
		public void RemoveBinding(BindableProperty property)
		{
			BindablePropertyContext context = GetContext(property ?? throw new ArgumentNullException(nameof(property)));
			if (this is Element element && element.AppThemeSetterValues?.RemoveBinding(property) == true)
				return;

			var specificity = SetterSpecificity.FromBinding;
			if (context != null && context.Bindings.Count > 0)
				specificity = context.Bindings.GetSpecificity();

			RemoveBinding(property, specificity);
		}

		internal void RemoveBinding(BindableProperty property, SetterSpecificity specificity)
		{
			BindablePropertyContext context = GetContextForUpdate(property ?? throw new ArgumentNullException(nameof(property)));

			if (context != null && context.Bindings.Count > 0)
				RemoveBinding(property, context, specificity);
		}

		/// <summary>
		/// Assigns a binding to a bindable property.
		/// </summary>
		/// <param name="targetProperty">The bindable property on which to apply <paramref name="binding"/>.</param>
		/// <param name="binding">The binding to set for <paramref name="targetProperty"/>.</param>
		public void SetBinding(BindableProperty targetProperty, BindingBase binding)
			=> SetBinding(targetProperty, (IBinding)binding);

		/// <summary>Assigns a binding to a bindable property.</summary>
		/// <param name="targetProperty">The bindable property on which to apply <paramref name="binding"/>.</param>
		/// <param name="binding">
		/// A <see cref="BindingBase"/>, or a slim binding such as <see cref="Internals.OneWayBindingSlim{TSource, TProperty}"/> for a
		/// <see cref="BindableProperty{T}"/> of its value type.
		/// </param>
		/// <exception cref="ArgumentException"><paramref name="binding"/> can't be assigned to <paramref name="targetProperty"/>.</exception>
		public void SetBinding(BindableProperty targetProperty, IBinding binding)
			=> SetBinding(targetProperty, binding, binding != null && targetProperty != null && binding.GetRealizedMode(targetProperty) == BindingMode.TwoWay ? SetterSpecificity.FromHandler : SetterSpecificity.FromBinding);

		internal void SetBinding(BindableProperty targetProperty, IBinding binding, SetterSpecificity specificity)
		{
			if (targetProperty == null)
				throw new ArgumentNullException(nameof(targetProperty));

			if (targetProperty.IsReadOnly && binding.Mode == BindingMode.OneWay)
			{
				MauiLogger<BindableObject>.Log(LogLevel.Warning, $"Cannot set the a OneWay Binding \"{targetProperty.PropertyName}\" because it is readonly.");
				return;
			}

			var context = GetOrCreateContext(targetProperty);

			if (this is Element element &&
				element.AppThemeSetterValues is { } themeSetters &&
				themeSetters.TryTakeBinding(targetProperty, out var themeBinding, out var themeSpecificity))
			{
				// The themed value is already set. Restore the binding entry without running property callbacks again.
				context.Rare.Bindings.SetValue(themeSpecificity, themeBinding);
				themeBinding.AttachToExistingValue(element, targetProperty, themeSpecificity);
			}

			//if the value is manually set (has highest specificity than FromBinding), we reassign the specificity so it'll get replaced when the binding is applied.
			//Style bindings have a lower specificity than FromBinding and must not demote higher values (e.g. VSM setters), or those values could never be unapplied (#16569)
			var currentSpecificity = context.Values.GetSpecificity();
			// Only a binding that will actually become effective can end a hold or a claim; one stored beneath a
			// higher-priority binding must not veto the animation.
			var bindingWillApply = context.Bindings.Count == 0 || specificity >= context.Bindings.GetSpecificity();
			if (currentSpecificity == SetterSpecificity.Animation)
				currentSpecificity = bindingWillApply ? PrepareBindingUnderAnimation(context, binding) : context.Values.GetClearedSpecificity();
			else if (context.AnimationOwner is not null && bindingWillApply)
				RelinquishClaimForBinding(context, binding);

			if (currentSpecificity > SetterSpecificity.FromBinding && specificity >= SetterSpecificity.FromBinding)
			{
				context.Values.CopyValue(currentSpecificity, SetterSpecificity.FromBinding);
				context.Values.Remove(currentSpecificity);
				// Also remove any ManualValueSetter entries that might interfere with binding value comparison.
				// This fixes issue #29459 where switching bindings didn't trigger propertyChanged.
				//
				// Intentional trade-off: if a higher-priority setter (e.g. Trigger, VisualStateSetter) was
				// the active specificity while a ManualValueSetter entry also existed, both are cleaned up
				// here. The manual fallback value is discarded when switching bindings. This is acceptable
				// because keeping stale TwoWay write-back values would silently suppress propertyChanged
				// notifications on subsequent binding switches, which is the original bug.
				if (currentSpecificity != SetterSpecificity.ManualValueSetter)
				{
					context.Values.Remove(SetterSpecificity.ManualValueSetter);
				}
			}

			IBinding oldBinding = null;
			SetterSpecificity oldSpecificity = default;
			if (context.Bindings.Count > 0)
			{
				var b_p = context.Bindings.GetSpecificityAndValue();
				oldSpecificity = b_p.Key;
				oldBinding = b_p.Value;
			}

			if (oldBinding != null && specificity < oldSpecificity)
			{
				context.Rare.Bindings.SetValue(specificity, binding);
				return;
			}

			oldBinding?.Unapply();

			context.Rare.Bindings.SetValue(specificity, binding ?? throw new ArgumentNullException(nameof(binding)));

			// A binding of the binding context reads the context inherited from the parent, which it keeps once it's bound (#10792).
			if (ReferenceEquals(targetProperty, BindingContextProperty) && _inheritedContext?.Target is { } inherited)
				context.InheritedBindingContext = inherited;

			binding.Apply(GetBindingSource(context), this, targetProperty, false, specificity);
		}

		/// <summary>
		/// Sets the inherited context to a nested element.
		/// </summary>
		/// <param name="bindable">The object on which to set the inherited binding context.</param>
		/// <param name="value">The inherited context to set.</param>
		/// <remarks>For internal use only. This API can be changed or removed without notice at any time.</remarks>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public static void SetInheritedBindingContext(BindableObject bindable, object value)
		{
			// I wonder if we couldn't treat BindingContext with specificities
			BindablePropertyContext bpContext = bindable.GetContext(BindingContextProperty);
			if (bpContext != null && bpContext.Values.GetSpecificity() >= SetterSpecificity.ManualValueSetter)
				return;

			if (bpContext is { Bindings.Count: > 0 })
			{
				if (ReferenceEquals(bpContext.InheritedBindingContext, value))
					return;

				bpContext.InheritedBindingContext = value;
				WeakReferenceExtensions.SetWeakTarget(ref bindable._inheritedContext, null);
				// OnBindingContextChanged fires from within BindingContextProperty propertyChanged callback
				bindable.ApplyBinding(bpContext, fromBindingContextChanged: true, useInheritedContext: true);
			}
			else
			{
				if (ReferenceEquals(bindable._inheritedContext?.Target, value))
					return;

				WeakReferenceExtensions.SetWeakTarget(ref bindable._inheritedContext, value);
				bindable.ApplyBindings(fromBindingContextChanged: true);
				bindable.OnBindingContextChanged();
			}
		}

		internal object GetInheritedBindingContext()
		{
			var binding = GetContext(BindingContextProperty)?.Bindings.GetValue();
			return binding is null ? _inheritedContext?.Target : binding.Context;
		}

		/// <summary>
		/// Applies all the current bindings to <see cref="BindingContext" />.
		/// </summary>
		protected void ApplyBindings()
		{
			(this as Element)?.AppThemeSetterValues?.Resume();
			BindablePropertyContext bpContext = GetContext(BindingContextProperty);
			var binding = bpContext?.Bindings.GetValue();
			if (binding != null)
			{
				ApplyBinding(bpContext, fromBindingContextChanged: false);
			}
			else
			{
				ApplyBindings(fromBindingContextChanged: false);
			}
		}

		/// <summary>
		/// Raises the <see cref="BindingContextChanged"/> event.
		/// </summary>
		protected virtual void OnBindingContextChanged()
		{
			_bindingContextChanged.Invoke(this, EventArgs.Empty);
		}

		/// <summary>
		/// Raises the <see cref="PropertyChanged"/> event.
		/// </summary>
		/// <param name="propertyName">The name of the property that has changed.</param>
		protected virtual void OnPropertyChanged([CallerMemberName] string propertyName = null)
		{
			if (_propertyChanged.HasHandlers)
				_propertyChanged.Invoke(this, ChangedEventArgsFor(propertyName));
		}

		/// <summary>
		/// Raises the <see cref="PropertyChanging"/> event.
		/// </summary>
		/// <param name="propertyName">The name of the property that is changing.</param>
		protected virtual void OnPropertyChanging([CallerMemberName] string propertyName = null)
		{
			switch (_propertyChanging.Handlers)
			{
				case PropertyChangingEventHandler handler:
					handler(this, ChangingEventArgsFor(propertyName));
					break;
				case List<PropertyChangingEventHandler> list:
					var snapshot = ScalableEventHandler.RentSnapshot(list, out var count);
					try
					{
						var args = ChangingEventArgsFor(propertyName);
						for (var i = 0; i < count; i++)
							snapshot[i](this, args);
					}
					finally
					{
						ScalableEventHandler.ReturnSnapshot(snapshot, count);
					}
					break;
			}
		}

		// The BindableProperty currently being notified, if any. OnPropertyChanged/OnPropertyChanging take a name
		// rather than a property, and they are public API that dozens of controls override, so the property cannot
		// simply be passed down as an argument. Parking it here instead lets the args come straight off the property
		// while the virtual is still dispatched exactly as before, so every override keeps working.
		BindableProperty _notifyingProperty;

		void NotifyPropertyChanged(BindableProperty property)
		{
			// Saved and restored rather than cleared, because a handler is free to set another property from inside
			// this notification, and the outer one has to still be parked when that nested call returns.
			var previous = _notifyingProperty;
			_notifyingProperty = property;

			try
			{
				OnPropertyChanged(property.PropertyName);
			}
			finally
			{
				_notifyingProperty = previous;
			}
		}

		void NotifyPropertyChanging(BindableProperty property)
		{
			var previous = _notifyingProperty;
			_notifyingProperty = property;

			try
			{
				OnPropertyChanging(property.PropertyName);
			}
			finally
			{
				_notifyingProperty = previous;
			}
		}

		// All three notification sites pass property.PropertyName itself, so the parked property is the right one
		// exactly when the reference matches. An override that calls base.OnPropertyChanged with some other name —
		// or any notification that never came from a BindableProperty at all — falls through to the keyed cache.
		internal PropertyChangedEventArgs ChangedEventArgsFor(string propertyName)
		{
			var property = _notifyingProperty;

			return property is not null && ReferenceEquals(property.PropertyName, propertyName)
				? property.ChangedEventArgs
				: BindableProperty.GetCachedPropertyChangedEventArgs(propertyName);
		}

		PropertyChangingEventArgs ChangingEventArgsFor(string propertyName)
		{
			var property = _notifyingProperty;

			return property is not null && ReferenceEquals(property.PropertyName, propertyName)
				? property.ChangingEventArgs
				: BindableProperty.GetCachedPropertyChangingEventArgs(propertyName);
		}

		/// <summary>
		/// Removes all current bindings from the current context.
		/// </summary>
		protected void UnapplyBindings()
		{
			foreach (var context in _properties.Contexts)
				context.Bindings.GetValue()?.Unapply();
			(this as Element)?.AppThemeSetterValues?.Suspend();
		}

		internal bool GetIsBound(BindableProperty targetProperty)
		{
			if (targetProperty == null)
				throw new ArgumentNullException(nameof(targetProperty));

			BindablePropertyContext bpcontext = GetContext(targetProperty);
			return bpcontext != null && bpcontext.Bindings.Count > 0;
		}

		internal bool HasBindingsOtherThan(Func<BindableProperty, BindingBase, bool> isIgnored = null)
		{
			foreach (var context in _properties.Values)
			{
				if (context.Bindings.GetValue() is { } binding && isIgnored?.Invoke(context.Property, binding) != true)
					return true;
			}

			return false;
		}

		/// <summary>
		/// Forces the binding for the specified property to apply immediately.
		/// This is used when one property depends on another and needs the dependent
		/// property's binding to resolve before proceeding.
		/// See https://github.com/dotnet/maui/issues/31939
		/// </summary>
		internal void ForceBindingApply(BindableProperty targetProperty)
		{
			if (targetProperty == null)
				throw new ArgumentNullException(nameof(targetProperty));

			BindablePropertyContext bpcontext = GetContext(targetProperty);
			if (bpcontext == null || bpcontext.Bindings.Count == 0)
				return;

			// Force the binding to apply now
			ApplyBinding(bpcontext, fromBindingContextChanged: false);
		}

		internal void RefreshBindingFromContext(BindableProperty property)
		{
			var context = GetContext(property);
			if (property == BindingContextProperty ||
				context?.Bindings.GetValue() is not { } binding ||
				binding is Binding { Source: not null } or TypedBindingBase { Source: not null } ||
				binding.GetRealizedMode(property) is BindingMode.OneTime or BindingMode.OneWayToSource)
			{
				return;
			}

			var wasApplying = _applying;
			_applying = true;
			try
			{
				if (binding is MultiBinding multiBinding)
					multiBinding.RefreshBindingsFromContext();
				else
					ApplyBinding(context, fromBindingContextChanged: false);
			}
			finally
			{
				_applying = wasApplying;
			}
		}

		internal bool IsApplyingBindingWriteback(BindableProperty property) =>
			ReferenceEquals(_applyingBindingWritebackProperty, property);

		internal virtual bool OnRemoveDynamicResource(BindableProperty property, SetterSpecificity specificity)
		{
			return true;
		}

		internal virtual void OnSetDynamicResource(BindableProperty property, string key, SetterSpecificity specificity)
		{
		}

		internal virtual bool TracksDynamicResources => false;

		internal virtual bool HasDynamicResourceSetterRegistration(BindableProperty property) => false;

		internal void RemoveDynamicResource(BindableProperty property)
			=> RemoveDynamicResource(property, SetterSpecificity.DynamicResourceSetter);

		internal void RemoveDynamicResource(BindableProperty property, SetterSpecificity specificity)
		{
			if (property == null)
				throw new ArgumentNullException(nameof(property));

			// A lower-specificity registration may still be live for this property (a style's,
			// under a visual state's); only clear the flag once the last one is gone.
			if (OnRemoveDynamicResource(property, specificity))
			{
				BindablePropertyContext context = TracksDynamicResources && property.DefaultValueCreator == null
					? GetContext(property)
					: GetOrCreateContext(property);
				if (context != null)
					context.Attributes &= ~BindableContextAttributes.IsDynamicResource;
			}
		}

		void IDynamicResourceHandler.SetDynamicResource(BindableProperty property, string key)
			=> SetDynamicResource(property, key, SetterSpecificity.DynamicResourceSetter);

		internal void SetDynamicResource(BindableProperty property, string key)
			=> SetDynamicResource(property, key, SetterSpecificity.DynamicResourceSetter);

		internal void SetDynamicResource(BindableProperty property, string key, SetterSpecificity specificity)
		{
			if (property == null)
				throw new ArgumentNullException(nameof(property));
			if (string.IsNullOrEmpty(key))
				throw new ArgumentNullException(nameof(key));

			if (specificity == SetterSpecificity.DynamicResourceSetter)
			{
				// A default creator can update the resource. Registering it first would re-enter context creation.
				BindablePropertyContext context = TracksDynamicResources && property.DefaultValueCreator == null
					? GetContext(property)
					: GetOrCreateContext(property);
				if (context != null)
					context.Attributes |= BindableContextAttributes.IsDynamicResource;
			}
			OnSetDynamicResource(property, key, specificity);
		}

		/// <summary>
		/// Sets the value of the specified bindable property.
		/// </summary>
		/// <param name="property">The bindable property on which to assign a value.</param>
		/// <param name="value">The value to set.</param>
		/// <exception cref="ArgumentNullException">Thrown when <paramref name="property"/> is <see langword="null"/>.</exception>
		/// <remarks>If <paramref name="property"/> is read-only, nothing will happen.</remarks>
		public void SetValue(BindableProperty property, object value)
		{
			if (property == null)
				throw new ArgumentNullException(nameof(property));

			if (value is BindingBase binding && !property.ReturnType.IsAssignableFrom(typeof(BindingBase)))
			{
				SetBinding(property, binding);
				return;
			}

			if (property.IsReadOnly)
			{
				MauiLogger<BindableObject>.Log(LogLevel.Warning, $"Cannot set the BindableProperty \"{property.PropertyName}\" because it is readonly.");
				return;
			}
			SetValueCore(property, value, SetValueFlags.ClearOneWayBindings | SetValueFlags.ClearDynamicResource, SetValuePrivateFlags.Default, SetterSpecificity.ManualValueSetter);
		}

		/// <summary>
		/// Sets the value of the specified bindable property.
		/// </summary>
		/// <param name="propertyKey">The key that identifies the bindable property to assign the value to.</param>
		/// <param name="value">The value to set.</param>
		/// <exception cref="ArgumentNullException">Thrown when <paramref name="propertyKey"/> is <see langword="null"/>.</exception>
		/// <exception cref="InvalidOperationException">Thrown when the bindable property identified by <paramref name="propertyKey"/> is read-only.</exception>
		public void SetValue(BindablePropertyKey propertyKey, object value)
		{
			if (propertyKey == null)
				throw new ArgumentNullException(nameof(propertyKey));

			SetValueCore(propertyKey.BindableProperty, value, SetValueFlags.ClearOneWayBindings | SetValueFlags.ClearDynamicResource, SetValuePrivateFlags.Default, SetterSpecificity.ManualValueSetter);
		}

		internal void SetValue(BindableProperty property, object value, SetterSpecificity specificity, SetValuePrivateFlags privateAttributes = SetValuePrivateFlags.Default)
		{
			if (property == null)
				throw new ArgumentNullException(nameof(property));

			if (property.IsReadOnly)
			{
				MauiLogger<BindableObject>.Log(LogLevel.Warning, $"Cannot set the BindableProperty \"{property.PropertyName}\" because it is readonly.");
				return;
			}

			SetValueCore(property, value, SetValueFlags.ClearOneWayBindings | SetValueFlags.ClearDynamicResource, privateAttributes, specificity);
		}

		internal void SetValue(BindablePropertyKey propertyKey, object value, SetterSpecificity specificity)
		{
			if (propertyKey == null)
				throw new ArgumentNullException(nameof(propertyKey));

			SetValueCore(propertyKey.BindableProperty, value, SetValueFlags.ClearOneWayBindings | SetValueFlags.ClearDynamicResource, SetValuePrivateFlags.Default, specificity);

		}

		/// <summary>
		/// Sets <paramref name="value"/> like <see cref="SetValue(BindablePropertyKey, object)"/>, without boxing it when
		/// that call would change nothing.
		/// </summary>
		/// <remarks>
		/// The call changes nothing when the property already holds a manually set value with the same bits, and
		/// nothing defers or intercepts the write: it raises no notifications and only stores an equal box.
		/// </remarks>
		internal void SetValueIfChanged(BindablePropertyKey propertyKey, double value)
		{
			var context = GetContext(propertyKey.BindableProperty);
			if (context is not null
				&& (context.Attributes & (BindableContextAttributes.IsBeingSet | BindableContextAttributes.IsDynamicResource | BindableContextAttributes.IsDefaultValueCreated)) == 0
				&& context.Values.GetSpecificityAndValue() is { Key: var specificity, Value: double current }
				&& specificity == SetterSpecificity.ManualValueSetter
				&& BitConverter.DoubleToInt64Bits(current) == BitConverter.DoubleToInt64Bits(value))
			{
				return;
			}

			SetValue(propertyKey, value);
		}

		/// <summary>
		/// Method for internal use to set the value of the specified property.
		/// </summary>
		/// <param name="property">The bindable property to assign a value to.</param>
		/// <param name="value">The value to set.</param>
		/// <param name="attributes">The flags that are applied for setting this value.</param>
		/// <remarks>For internal use only. This API can be changed or removed without notice at any time.</remarks>
		[EditorBrowsable(EditorBrowsableState.Never)]
		[Obsolete("go away")]
		internal void SetValueCore(BindableProperty property, object value, SetValueFlags attributes = SetValueFlags.None)
			=> SetValueCore(property, value, attributes, SetValuePrivateFlags.Default, new SetterSpecificity());

		//FIXME: GO AWAY
		internal void SetValueCore(BindableProperty property, object value, SetValueFlags attributes, SetValuePrivateFlags privateAttributes)
			=> SetValueCore(property, value, attributes, privateAttributes, new SetterSpecificity());

		internal void SetValueCore(BindableProperty property, object value, SetValueFlags attributes, SetValuePrivateFlags privateAttributes, SetterSpecificity specificity, IBinding refreshOnQueue = null)
		{
			if (property == null)
				throw new ArgumentNullException(nameof(property));

			bool converted = (privateAttributes & SetValuePrivateFlags.Converted) != 0;

			if (!converted && !property.TryConvert(ref value))
			{
				MauiLogger<BindableObject>.Log(LogLevel.Warning, $"Cannot convert {value} to type '{property.ReturnType}'");
				return;
			}

			if ((privateAttributes & SetValuePrivateFlags.Validated) == 0 && !ValidateValue(property, value))
			{
				CancelQueuedBindingRefresh(property, refreshOnQueue);
				return;
			}

			if (property.CoerceValueForSet is { } coerceForSet)
			{
				bool animationCommit = (privateAttributes & SetValuePrivateFlags.AnimationCommit) != 0;
				if (GetShadowedProjectionContext(property, specificity, animationCommit) is { } pendingContext)
				{
					SetValueCoreAfterCoerce(property, pendingContext, value, attributes, privateAttributes, specificity, coerceOnReplay: true, refreshOnQueue: refreshOnQueue);
					return;
				}
				var coerced = coerceForSet(this, value, specificity);
				if (RetainsStyleRequest(property, specificity, animationCommit))
				{
					var styleContext = GetOrCreateContextForWrite(property);
					ReplaceDeferredDefaultValue(styleContext, specificity);
					SetValueCoreAfterCoerce(property, styleContext, coerced, attributes, privateAttributes, specificity, styleRequest: value, refreshOnQueue: refreshOnQueue);
					return;
				}
				value = coerced;
			}
			else if (property.CoerceValue != null)
				value = property.CoerceValue(this, value);

			var context = GetOrCreateContextForWrite(property);
			ReplaceDeferredDefaultValue(context, specificity);
			// A BindableProperty<T> stores values unboxed: hand it the whole write instead of paying for the object view on every step.
			// Silent and RaiseOnEqual writes are rare and only the object pipeline implements them.
			if (context.IsTyped && (privateAttributes & SetValuePrivateFlags.Silent) == 0 && (attributes & SetValueFlags.RaiseOnEqual) == 0)
				SetTypedValue(property, (TypedBindablePropertyContext)context, value, attributes, privateAttributes, specificity, refreshOnQueue);
			else
				SetValueCoreAfterCoerce(property, context, value, attributes, privateAttributes, specificity, refreshOnQueue: refreshOnQueue);
		}

		bool RetainsStyleRequest(BindableProperty property, SetterSpecificity specificity, bool animationCommit = false)
			=> (specificity.StyleInfo.Style != 0 || specificity.IsBinding || specificity.IsDynamicResource ||
				specificity == SetterSpecificity.ManualValueSetter || specificity.IsTrigger ||
				specificity == SetterSpecificity.VisualStateSetter ||
				(animationCommit && specificity == SetterSpecificity.DefaultValue))
				&& property.KeepHandlerValueOnShadowedWrite?.Invoke(this) == true;

		// A reentrant clear or animation release can make a shadowed write effective before the queue is drained.
		BindablePropertyContext GetShadowedProjectionContext(BindableProperty property, SetterSpecificity specificity, bool animationCommit = false)
		{
			if (specificity.IsHandler || GetContext(property) is not { } context ||
				(context.Attributes & BindableContextAttributes.IsBeingSet) == 0 ||
				property.KeepHandlerValueOnShadowedWrite?.Invoke(this) != true)
				return null;

			var current = context.Values.GetSpecificity();
			if (current.IsHandler)
				current = context.Values.GetClearedSpecificity();
			// Replay sees the incoming setter, but an animation commit still targets the slot it captured.
			var incoming = context.NotifyingSetterSpecificity;
			if (!animationCommit && incoming > current)
				current = incoming;
			if ((current.IsAnimation && (context.Attributes & BindableContextAttributes.IsNotifyingProjectedClear) == 0) ||
				specificity >= current || ReplacesManualValueWithDynamicResource(context, specificity, current))
				return null;
			return context;
		}

		ProjectedSetterNotification TrackProjectedSetterNotification(BindablePropertyContext context, SetterSpecificity specificity)
			=> !specificity.IsHandler && !specificity.IsAnimation &&
				context.Property.KeepHandlerValueOnShadowedWrite?.Invoke(this) == true
				? new(context, specificity)
				: default;

		readonly ref struct ProjectedSetterNotification
		{
			readonly BindablePropertyContext _context;
			readonly SetterSpecificity _previous;

			public ProjectedSetterNotification(BindablePropertyContext context, SetterSpecificity specificity)
			{
				_context = context;
				var state = context.Rare;
				_previous = state.NotifyingSetterSpecificity;
				state.NotifyingSetterSpecificity = specificity;
			}

			public void Dispose()
			{
				if (_context is null)
					return;

				var state = _context.Rare;
				state.NotifyingSetterSpecificity = _previous;
				if (state.DeferredProjectedClear is { } specificity)
				{
					state.DeferredProjectedClear = null;
					_context.Values.Remove(specificity);
				}
			}
		}

		internal bool ValidateValue(BindableProperty property, object value)
		{
			if (property.ValidateValue != null && !property.ValidateValue(this, value))
			{
				MauiLogger<BindableObject>.Log(LogLevel.Warning, $"Value is an invalid value for {property.PropertyName}");
				return false;
			}
			return true;
		}

		// A set that coerces the value of a TwoWay binding into the value that its target already holds changes nothing, so it
		// doesn't write the coerced value back to the source as a set that changes the target does
		// (https://github.com/dotnet/maui/issues/42276). Only TwoWay bindings to a property that coerces its values bracket
		// their writes with these, and write the coerced value back themselves.

		/// <summary>Returns whether the binding checks its write with EndCoercibleBindingWrite.</summary>
		internal bool BeginCoercibleBindingWrite(BindablePropertyContext context)
		{
			// Source echoes don't need a check, and nested writes can only request a refresh once queued.
			if (_applying || (context.Attributes & (BindableContextAttributes.IsBeingSet | BindableContextAttributes.RefreshingSourceEcho)) != 0)
				return false;

			context.Attributes |= BindableContextAttributes.CheckCoercibleBindingWrite;
			return true;
		}

		internal bool BeginCoercibleBindingWrite(BindablePropertyContext context, out object original)
		{
			original = null;
			if (!BeginCoercibleBindingWrite(context))
				return false;

			original = context.Values.GetValue();
			return true;
		}

		/// <summary>
		/// Writes the value of the target back to the source of <paramref name="binding"/> when coercion turned
		/// <paramref name="requested"/> into the value that the target held before the write.
		/// </summary>
		internal void EndCoercibleBindingWrite(BindablePropertyContext context, IBinding binding, SetterSpecificity specificity, object original, object requested)
		{
			if (!CanWriteBackCoercedValue(context, binding, specificity))
				return;

			var value = context.Values.GetValue();
			if (IsSameValue(context.Property, value, original) && !IsSameValue(context.Property, value, requested))
				ApplyBindingFromTarget(binding);
		}

		// Whether the write that the binding checks stored its value, as the highest one, and the binding still updates the target.
		bool CanWriteBackCoercedValue(BindablePropertyContext context, IBinding binding, SetterSpecificity specificity)
		{
			bool checkCoercion = (context.Attributes & BindableContextAttributes.CheckCoercibleBindingWrite) != 0;
			context.Attributes &= ~BindableContextAttributes.CheckCoercibleBindingWrite;
			if (!checkCoercion || _applying || context.Values.GetSpecificity() != specificity)
				return false;

			return GetActiveBinding(context, binding) is not null;
		}

		static IBinding GetActiveBinding(BindablePropertyContext context, IBinding binding)
		{
			var activeBinding = context.Bindings.GetValue();
			if (ReferenceEquals(activeBinding, binding))
				return activeBinding;

			var innerBinding = activeBinding;
			if (activeBinding is BindingSlimAdapter adapter)
			{
				innerBinding = adapter.Binding;
				if (ReferenceEquals(innerBinding, binding))
					return activeBinding;
			}

			return innerBinding is SourcedBindingSlim sourced && ReferenceEquals(sourced.Binding, binding)
				? activeBinding : null;
		}

		internal void RequestBindingRefresh(BindablePropertyContext context, IBinding binding)
		{
			if (GetActiveBinding(context, binding) is { } activeBinding)
			{
				context.Rare.BindingToRefresh = activeBinding;
				context.Attributes |= BindableContextAttributes.RefreshBindingWhenSetSettles;
				if (_applying)
					context.Attributes |= BindableContextAttributes.RefreshIsSourceEcho;
				else
					context.Attributes &= ~BindableContextAttributes.RefreshIsSourceEcho;
			}
		}

		void CancelQueuedBindingRefresh(BindableProperty property, IBinding binding)
		{
			// A later rejected write must not be retried by an earlier queued write's settle read.
			if (binding is not null && GetContext(property) is { } context &&
				(context.Attributes & BindableContextAttributes.RefreshBindingWhenSetSettles) != 0 &&
				ReferenceEquals(context.Rare.BindingToRefresh, binding))
			{
				context.Attributes &= ~(BindableContextAttributes.RefreshBindingWhenSetSettles | BindableContextAttributes.RefreshIsSourceEcho);
				context.Rare.BindingToRefresh = null;
			}
		}

		void ApplyBindingFromTarget(IBinding binding)
		{
			_applying = true;
			try
			{
				binding.Apply(true);
			}
			finally
			{
				_applying = false;
			}
		}

		// Out of line so the untyped object path keeps its inlining.
		[MethodImpl(MethodImplOptions.NoInlining)]
		void SetTypedValue(BindableProperty property, TypedBindablePropertyContext context, object value, SetValueFlags attributes, SetValuePrivateFlags privateAttributes, SetterSpecificity specificity, IBinding refreshOnQueue)
		{
			// What the typed algorithm leaves to the object pipeline (re-entrancy, dynamic resources, animations, handler
			// writes) goes there with the caller's box, rather than unboxed and boxed again.
			if (RequiresObjectPipeline(context, specificity, context.GetSpecificity()))
				SetValueTypedFallback(property, context, value, attributes, privateAttributes, specificity, refreshOnQueue: refreshOnQueue);
			// Writing back the stored instance (a handler refresh, a re-applied setter, the same Color from a theme
			// binding) changes nothing: skip unboxing, comparing and storing it.
			else if (context.IsTopInstance(value, specificity))
				SetSameTypedValue(property, context);
			else if (!context.TrySetBelowTheTwoHighest(specificity, value))
				property.SetCoercedValue(this, context, value, attributes, privateAttributes, specificity);
		}

		// What a typed write of the value it already holds does after storing it (see SetValueTypedGuarded and
		// SetValueActual<T>): no PropertyChanging/PropertyChanged, only the completion notification, under the same guard.
		[MethodImpl(MethodImplOptions.NoInlining)]
		void SetSameTypedValue(BindableProperty property, BindablePropertyContext context)
		{
			bool currentlyApplying = _applying;
			(BindableContextAttributes Attributes, IBinding Binding) settled;
			context.Attributes |= BindableContextAttributes.IsBeingSet;
			try
			{
				context.Attributes &= ~BindableContextAttributes.IsDefaultValueCreated;
				if (_tracksPropertySets)
					OnBindablePropertySetCompleted(property, false);

				Queue<SetValueArgs> delayQueue = context.DelayedSetters;
				if (delayQueue != null)
					ApplyDelayedSetters(delayQueue);
			}
			finally
			{
				_applying = currentlyApplying;
				context.DelayedSetters = null;
				settled = EndPropertySet(context);
			}
			if (settled != default)
				OnPropertySetSettled(context, settled);
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		internal void SetValueCoreAfterCoerce(BindableProperty property, BindablePropertyContext context, object value, SetValueFlags attributes, SetValuePrivateFlags privateAttributes, SetterSpecificity specificity, bool coerceOnReplay = false, object styleRequest = null, bool isValueProjection = false, bool onlyIfNull = false, IBinding refreshOnQueue = null)
		{
			bool currentlyApplying = _applying;

			if ((context.Attributes & BindableContextAttributes.IsBeingSet) != 0)
			{
				Queue<SetValueArgs> delayQueue = context.DelayedSetters;
				if (delayQueue == null)
					context.DelayedSetters = delayQueue = new Queue<SetValueArgs>();

				var pending = new SetValueArgs(property, context, value, currentlyApplying, attributes, specificity, coerceOnReplay, styleRequest, onlyIfNull: onlyIfNull)
				{
					IsValueProjection = isValueProjection
				};
				if (isValueProjection)
					context.EnqueueValueProjection(pending);
				else
					delayQueue.Enqueue(pending);

				if (refreshOnQueue is not null && !currentlyApplying)
					RequestBindingRefresh(context, refreshOnQueue);
			}
			else
			{
				var silent = (privateAttributes & SetValuePrivateFlags.Silent) != 0;
				SetValueObjectGuarded(property, context, value, currentlyApplying, attributes, specificity, silent, styleRequest, isValueProjection, onlyIfNull);
			}
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		void SetValueObjectGuarded(BindableProperty property, BindablePropertyContext context, object value, bool currentlyApplying, SetValueFlags attributes, SetterSpecificity specificity, bool silent, object styleRequest, bool isValueProjection, bool onlyIfNull)
		{
			(BindableContextAttributes Attributes, IBinding Binding) settled;
			context.Attributes |= BindableContextAttributes.IsBeingSet;
			try
			{
				SetValueActual(property, context, value, currentlyApplying, attributes, specificity, silent, styleRequest: styleRequest, isValueProjection: isValueProjection, onlyIfNull: onlyIfNull);
				if (context.DelayedSetters is { } delayQueue)
					ApplyDelayedSetters(delayQueue, silent);
			}
			finally
			{
				_applying = currentlyApplying;
				context.DelayedSetters = null;
				settled = EndPropertySet(context);
			}
			if (settled != default)
				OnPropertySetSettled(context, settled);
		}

		private protected void NotifyWhenPropertySetSettles(BindableProperty property)
		{
			if (!TryDeferUntilPropertySetSettles(property))
				OnPropertySetSettled(property);
		}

		private protected bool TryDeferUntilPropertySetSettles(BindableProperty property)
		{
			if (GetContext(property) is { } context && (context.Attributes & BindableContextAttributes.IsBeingSet) != 0)
			{
				context.Attributes |= BindableContextAttributes.NotifyWhenSetSettles;
				return true;
			}

			return false;
		}

		// Returns the work that waits for the set to settle.
		static (BindableContextAttributes Attributes, IBinding Binding) EndPropertySet(BindablePropertyContext context)
		{
			const BindableContextAttributes settleRequests = BindableContextAttributes.NotifyWhenSetSettles |
				BindableContextAttributes.RefreshBindingWhenSetSettles | BindableContextAttributes.RefreshIsSourceEcho;
			var attributes = context.Attributes;
			context.Attributes = attributes & ~(BindableContextAttributes.IsBeingSet | settleRequests);
			IBinding binding = null;
			if ((attributes & BindableContextAttributes.RefreshBindingWhenSetSettles) != 0)
			{
				var state = context.Rare;
				binding = state.BindingToRefresh;
				state.BindingToRefresh = null;
			}
			return (attributes & settleRequests, binding);
		}

		void OnPropertySetSettled(BindablePropertyContext context, (BindableContextAttributes Attributes, IBinding Binding) requests)
		{
			if (requests.Binding is { } binding && ReferenceEquals(context.Bindings.GetValue(), binding))
			{
				// The source setter's notification still gets a read, but it isn't a new request to write back.
				const BindableContextAttributes sourceEcho = BindableContextAttributes.RefreshingSourceEcho;
				var previous = context.Attributes & sourceEcho;
				if ((requests.Attributes & BindableContextAttributes.RefreshIsSourceEcho) != 0)
					context.Attributes |= sourceEcho;
				else
					context.Attributes &= ~sourceEcho;
				try
				{
					binding.Apply(fromTarget: false);
				}
				finally
				{
					context.Attributes = (context.Attributes & ~sourceEcho) | previous;
				}
			}
			if ((requests.Attributes & BindableContextAttributes.NotifyWhenSetSettles) != 0)
				OnPropertySetSettled(context.Property);
		}

		private protected virtual void OnPropertySetSettled(BindableProperty property)
		{
		}

		void SetValueActual(BindableProperty property, BindablePropertyContext context, object value, bool currentlyApplying, SetValueFlags attributes, SetterSpecificity specificity, bool silent = false, SetValueArgs deferredProjection = null, object styleRequest = null, bool isValueProjection = false, bool onlyIfNull = false)
		{
			// One body, specialized per store: untyped contexts touch ObjectValues directly, with no per-operation IsTyped branch.
			if (context.IsTyped)
				SetValueActual(new ValuesViewStore(context.Values), property, context, value, currentlyApplying, attributes, specificity, silent, deferredProjection, styleRequest, isValueProjection, onlyIfNull);
			else
				SetValueActual(new ObjectValuesStore(context), property, context, value, currentlyApplying, attributes, specificity, silent, deferredProjection, styleRequest, isValueProjection, onlyIfNull);
		}

		void SetValueActual<TStore>(TStore values, BindableProperty property, BindablePropertyContext context, object value, bool currentlyApplying, SetValueFlags attributes, SetterSpecificity specificity, bool silent, SetValueArgs deferredProjection, object styleRequest, bool isValueProjection, bool onlyIfNull)
			where TStore : struct, IValueStore
		{
			var specificityAndValue = values.GetSpecificityAndValue();
			if (ShouldCreateDeferredDefaultValue(context, specificityAndValue.Key) && IsSameValue(property, value, specificityAndValue.Value))
			{
				CreateDeferredDefaultValue(context);
				specificityAndValue = values.GetSpecificityAndValue();
			}
			var original = specificityAndValue.Value;
			var originalSpecificity = specificityAndValue.Key;
			bool handlerWrite = specificity.IsHandler && !isValueProjection;
			bool normalizingAnimation = specificity == SetterSpecificity.Animation;
			var animationVersion = normalizingAnimation ? context.AnimationVersion : 0;
			if (normalizingAnimation && !context.StillHoldsAnimationFrame(animationVersion))
				return;

			// Guarded: only while an animation holds this property (see BindableObject.Animations.cs).
			bool holdLostToHandler = false;

			// User input during a run's begin delay (owned, nothing shown yet) ends the run's claim as well.
			if (handlerWrite && context.AnimationOwner is not null && originalSpecificity != SetterSpecificity.Animation)
			{
				// An echo of the displayed value is dropped, as during a hold: neither stored nor ending the claim.
				if (IsSameValue(property, value, original))
					return;

				holdLostToHandler = true;
			}

			if (originalSpecificity == SetterSpecificity.Animation && specificity != SetterSpecificity.Animation)
			{
				if (isValueProjection)
				{
					if (context.AnimationOwner is { } owner && !IsSameValue(property, value, original))
						RaiseAnimationChange(context, original, value, AnimationMutation.Store, owner);
					return;
				}

				if (specificity != SetterSpecificity.FromHandler)
				{
					SetValueBeneathAnimation(context, value, currentlyApplying, attributes, specificity, styleRequest ?? deferredProjection?.Value);
					return;
				}

				// A handler echoing the displayed value back neither ends the hold nor is stored.
				if (IsSameValue(property, value, original))
					return;

				// User input beats animation: the hold ends and the handler's value stands. The animated value stays in
				// place through PropertyChanging (subscribers read what was on screen) and is removed just before the
				// handler's value is stored, below.
				holdLostToHandler = true;
			}

			bool removeProjection = false;
			if (specificity != SetterSpecificity.FromHandler && originalSpecificity == SetterSpecificity.FromHandler)
			{
				if (property.KeepHandlerValueOnShadowedWrite?.Invoke(this) != true)
				{
					values.Remove(SetterSpecificity.FromHandler);
					originalSpecificity = values.GetSpecificity();
				}
				else
				{
					var underlying = context.Values.GetClearedSpecificity();
					if (specificity >= underlying || ReplacesManualValueWithDynamicResource(context, specificity, underlying))
					{
						removeProjection = true;
						originalSpecificity = underlying;
					}
				}
			}

			if (ReplacesManualValueWithDynamicResource(context, specificity, originalSpecificity))
			{
				values.Remove(SetterSpecificity.ManualValueSetter);
				originalSpecificity = removeProjection ? context.Values.GetClearedSpecificity() : values.GetSpecificity();
			}

			//We keep setter of lower specificity so we can unapply
			if (specificity < originalSpecificity)
			{
				if (removeProjection)
					values.Remove(SetterSpecificity.FromHandler);
				values.SetValue(specificity, value);
				if (styleRequest != null || deferredProjection != null)
					context.RecordStyleRequest(specificity, value, styleRequest);
				return;
			}

			bool clearDynamicResources = (attributes & SetValueFlags.ClearDynamicResource) != 0;
			// bool clearOneWayBindings = (attributes & SetValueFlags.ClearOneWayBindings) != 0 && specificity != SetterSpecificity.FromHandler;
			// bool clearTwoWayBindings = (attributes & SetValueFlags.ClearTwoWayBindings) != 0 && specificity != SetterSpecificity.FromHandler;

			bool sameValue = IsSameValue(context.Property, value, original);
			var pendingProjection = isValueProjection ? context.PendingValueProjection : null;
			bool notifyChanging = !silent && (!sameValue || raiseOnEqual);
			bool trackChangingValue = notifyChanging && property.RecoerceAfterPropertyChanging;
			var beforeChanging = trackChangingValue ? values.GetSpecificityAndValue().Value : null;
			var afterChanging = beforeChanging;
			if (holdLostToHandler)
			{
				// Guarded: only for a handler write that ends an animation hold or claim. Ownership ends first, so nothing
				// a PropertyChanging handler does can commit, release or reclaim through the ended hold; the animated value
				// itself stays visible to those handlers. However PropertyChanging ends, the value goes and the former owner
				// is told, so a throwing handler can't leave either behind.
				var formerOwner = context.AnimationOwner;
				context.AnimationOwner = null;
				try
				{
					if (notifyChanging)
					{
						property.PropertyChanging?.Invoke(this, original, value);
						NotifyPropertyChanging(property);
						if (trackChangingValue)
							afterChanging = values.GetSpecificityAndValue().Value;
					}
				}
				finally
				{
					values.Remove(SetterSpecificity.Animation);
					formerOwner?.OnHoldLost(this, property, Microsoft.Maui.Controls.Animations.AnimationHoldLossReason.HandlerWrite);
				}
			}
			else if (notifyChanging)
			{
				using var notification = TrackProjectedSetterNotification(context, specificity);
				property.PropertyChanging?.Invoke(this, original, value);

				NotifyPropertyChanging(property);
				if (trackChangingValue)
					afterChanging = values.GetSpecificityAndValue().Value;
			}

			if (normalizingAnimation && !context.StillHoldsAnimationFrame(animationVersion))
				return;

			// PropertyChanging can clear or hide the slot while a conditional write is in progress.
			if (onlyIfNull && !PrepareNullSlotWrite(context, specificity, value))
				return;

			if (property.RecoerceAfterPropertyChanging && (!sameValue || notifyChanging))
			{
				value = property.CoerceValue(this, value);
				// A reentrant ClearValue may already have published the new effective value.
				if (trackChangingValue && !IsSameValue(property, beforeChanging, afterChanging))
					original = afterChanging;
				sameValue = IsSameValue(property, value, original);
			}

			// A grid change during PropertyChanging queued a replacement for this projection.
			if (isValueProjection && !ReferenceEquals(pendingProjection, context.PendingValueProjection))
				return;

			// A projected selection is still the effective old value during PropertyChanging.
			if (removeProjection)
				values.Remove(SetterSpecificity.FromHandler);
			values.SetValue(specificity, deferredProjection == null ? value : deferredProjection.Value);
			if (!sameValue)
				context.Attributes &= ~BindableContextAttributes.CheckCoercibleBindingWrite;
			if (styleRequest != null || deferredProjection != null)
				context.RecordStyleRequest(specificity, value, styleRequest);
			if (specificity.IsHandler)
			{
				bool wasHandler = originalSpecificity.IsHandler && !context.HasValueProjection;
				if ((isValueProjection && !wasHandler) ||
					(currentlyApplying && sameValue && originalSpecificity.IsHandler && context.HasValueProjection))
					context.Attributes |= BindableContextAttributes.IsValueProjection;
				else
					context.Attributes &= ~BindableContextAttributes.IsValueProjection;
			}
			if (deferredProjection != null && !IsSameValue(property, value, deferredProjection.Value))
			{
				values.SetValue(SetterSpecificity.FromHandler, value);
				context.Attributes |= BindableContextAttributes.IsValueProjection;
			}

			context.Attributes &= ~BindableContextAttributes.IsDefaultValueCreated;

			if ((context.Attributes & BindableContextAttributes.IsDynamicResource) != 0
				&& clearDynamicResources
				&& (specificity == SetterSpecificity.ManualValueSetter
					|| (!currentlyApplying && (specificity == SetterSpecificity.FromHandler || specificity.IsBinding))))
				RemoveDynamicResource(property);

			IBinding binding = context.Bindings.GetValue();

			if (notify)
			{
				// Animated values are presentation only: they never reach a binding source.
				if (binding != null && !currentlyApplying && specificity != SetterSpecificity.Animation)
				{
					var previousApplying = _applying;
					var previousApplyingBindingWritebackProperty = _applyingBindingWritebackProperty;
					_applying = true;
					try
					{
						binding.Apply(true);
					}
					finally
					{
						_applying = currentlyApplying;
					}
				}

				OnBindablePropertySet(property, original, value, !sameValue, true);
			}
			else
			{
				OnBindablePropertySet(property, original, value, !sameValue, false);
#if ANDROID
				// Explicit Pan can override a native window mode even though it equals the bindable default.
				if (!silent && specificityAndValue.Key == SetterSpecificity.DefaultValue &&
					specificity != SetterSpecificity.DefaultValue && this is Application application &&
					property == PlatformConfiguration.AndroidSpecific.Application.WindowSoftInputModeAdjustProperty)
				{
					application.Handler?.UpdateValue(property.PropertyName);
				}
#endif
			}

		}

		internal static bool ReplacesManualValueWithDynamicResource(BindablePropertyContext context, SetterSpecificity incoming, SetterSpecificity current)
			=> incoming == SetterSpecificity.DynamicResourceSetter
				&& current == SetterSpecificity.ManualValueSetter
				&& (context.Attributes & BindableContextAttributes.IsDynamicResource) != 0;

		void OnBindablePropertySet(BindableProperty property, object original, object value, bool didChange, bool willFirePropertyChanged)
		{
			if (!_tracksPropertySets)
			{
				if (willFirePropertyChanged)
				{
					NotifyPropertyChanged(property);
					property.PropertyChanged?.Invoke(this, original, value);
				}
				return;
			}

			if (willFirePropertyChanged)
			{
				// A throwing notification must not leave the name marked: later OnPropertyChanged calls for the
				// property would never reach the handler.
				var outer = EnterPropertySetNotification(property.PropertyName);
				try
				{
					NotifyPropertyChanged(property);
					property.PropertyChanged?.Invoke(this, original, value);
				}
				finally
				{
					ExitPropertySetNotification(outer);
				}
			}
			OnBindablePropertySetCompleted(property, didChange);
		}

		// Typed counterpart: same order, the typed callback receives the unboxed values.
		void OnBindablePropertySet<T>(BindableProperty<T> property, T original, T value)
		{
			if (!_tracksPropertySets)
			{
				NotifyPropertyChanged(property);
				property.TypedPropertyChanged?.Invoke(this, original, value);
				return;
			}

			var outer = EnterPropertySetNotification(property.PropertyName);
			try
			{
				NotifyPropertyChanged(property);
				property.TypedPropertyChanged?.Invoke(this, original, value);
			}
			finally
			{
				ExitPropertySetNotification(outer);
			}
			OnBindablePropertySetCompleted(property, true);
		}

		// Name of the innermost property whose set is raising PropertyChanged and the changed callback on this object.
		// When sets nest (a style or binding context set applying other properties, a callback setting another
		// property), the enclosing names go to a per-thread stack of (object, name) frames shared by all objects.
		// Sets run synchronously and Enter/Exit are paired through try/finally, so frames unwind in LIFO order on
		// the thread that pushed them. The stack is reused, so nesting allocates nothing once it has grown.
		string _propertySetNotificationName;

		[ThreadStatic]
		static OuterPropertySetNotification[] t_outerPropertySetNotifications;
		[ThreadStatic]
		static int t_outerPropertySetNotificationCount;

		readonly struct OuterPropertySetNotification
		{
			public OuterPropertySetNotification(BindableObject owner, string name)
			{
				Owner = owner;
				Name = name;
			}

			public BindableObject Owner { get; }
			public string Name { get; }
		}

		internal static int OuterPropertySetNotificationCount => t_outerPropertySetNotificationCount;

		string EnterPropertySetNotification(string name)
		{
			var outer = _propertySetNotificationName;
			if (outer is not null)
				PushOuterPropertySetNotificationName(outer);
			_propertySetNotificationName = name;
			return outer;
		}

		void ExitPropertySetNotification(string outer)
		{
			_propertySetNotificationName = outer;
			if (outer is not null)
				PopOuterPropertySetNotificationName();
		}

		void PushOuterPropertySetNotificationName(string outer)
		{
			var frames = t_outerPropertySetNotifications;
			var count = t_outerPropertySetNotificationCount;
			if (frames is null)
				t_outerPropertySetNotifications = frames = new OuterPropertySetNotification[4];
			else if (count == frames.Length)
			{
				Array.Resize(ref frames, count * 2);
				t_outerPropertySetNotifications = frames;
			}

			frames[count] = new OuterPropertySetNotification(this, outer);
			t_outerPropertySetNotificationCount = count + 1;
		}

		void PopOuterPropertySetNotificationName()
		{
			var frames = t_outerPropertySetNotifications;
			var last = t_outerPropertySetNotificationCount - 1;
			System.Diagnostics.Debug.Assert(last >= 0 && ReferenceEquals(frames[last].Owner, this));
			// Clear the frame so the stack does not keep the object alive.
			frames[last] = default;
			t_outerPropertySetNotificationCount = last;
		}

		bool IsOuterPropertySetNotificationName(string propertyName)
		{
			var frames = t_outerPropertySetNotifications;
			for (var i = t_outerPropertySetNotificationCount - 1; i >= 0; i--)
			{
				var frame = frames[i];
				if (ReferenceEquals(frame.Owner, this) && string.Equals(frame.Name, propertyName, StringComparison.Ordinal))
					return true;
			}
			return false;
		}

		// A null name (a broadcast) is never a property being set, so it always reaches the handler. Outer names only
		// exist while an inner set on this object is raising its notification, so they are only searched then.
		private protected bool IsRaisingPropertySetNotification(string propertyName)
		{
			var current = _propertySetNotificationName;
			return propertyName is not null
				&& current is not null
				&& (string.Equals(current, propertyName, StringComparison.Ordinal)
					|| IsOuterPropertySetNotificationName(propertyName));
		}

		// A context was created for a property whose value the object held itself (BindableProperty<T>.InstanceDefault):
		// from now on the stored value is the property's value.
		internal void OnInstanceDefaultContextCreatedCore(BindableProperty property, BindablePropertyContext context)
			=> OnInstanceDefaultContextCreated(property, context);

		private protected virtual void OnInstanceDefaultContextCreated(BindableProperty property, BindablePropertyContext context)
		{
		}

		/// <summary>Runs after PropertyChanged and the property's changed callback were raised for a set.</summary>
		private protected virtual void OnBindablePropertySetCompleted(BindableProperty property, bool didChange)
		{
		}

		private protected virtual void ApplyBindings(bool fromBindingContextChanged)
		{
			// With no bound context, ApplyBinding would be a no-op for every context and could not run
			// user code, so skipping the snapshot is equivalent.
			bool hasBinding = false;
			foreach (var context in _properties.Contexts)
			{
				if (context.Bindings.Count != 0 && !ReferenceEquals(context.Property, BindingContextProperty))
				{
					hasBinding = true;
					break;
				}
			}

			if (!hasBinding)
				return;

			var propertyCount = _properties.Count;
			if (propertyCount <= SmallStackedPropertyContexts)
			{
				SmallPropertyContextBuffer propertyContextBuffer = default;
				ApplyBindings(propertyContextBuffer, propertyCount, fromBindingContextChanged);
				return;
			}

			if (propertyCount <= MaxStackedPropertyContexts)
			{
				PropertyContextBuffer propertyContextBuffer = default;
				ApplyBindings(propertyContextBuffer, propertyCount, fromBindingContextChanged);
				return;
			}

			var propertyContexts = ArrayPool<BindablePropertyContext>.Shared.Rent(propertyCount);
			try
			{
				ApplyBindings(propertyContexts, propertyCount, fromBindingContextChanged);
			}
			finally
			{
				ArrayPool<BindablePropertyContext>.Shared.Return(propertyContexts, clearArray: true);
			}
		}

		void ApplyBindings(Span<BindablePropertyContext> propertyContexts, int propertyCount, bool fromBindingContextChanged)
		{
			// Snapshot every context: applying a binding can add contexts or bind an existing one.
			var index = 0;
			foreach (var propertyContext in _properties.Contexts)
				propertyContexts[index++] = propertyContext;

			for (int i = 0; i < propertyCount; i++)
			{
				BindablePropertyContext context = propertyContexts[i];
				if (ReferenceEquals(context.Property, BindingContextProperty))
				{
					BindablePropertyContext context = prop[i];
					if (ReferenceEquals(context.Property, BindingContextProperty))
					{
						// BindingContextProperty Binding is handled separately within SetInheritedBindingContext
						continue;
					}

					ApplyBinding(context, fromBindingContextChanged);
				}
			}
			finally
			{
				IsApplyingBindingContext = wasApplyingBindingContext;
			}

			if (fromBindingContextChanged)
				OnBindingContextApplied();
		}

		// True while the bindings move to a new BindingContext, one property at a time: some properties have the
		// new context's values and others still the old one's.
		private protected bool IsApplyingBindingContext { get; private set; }

		// Called when all bindings have moved to the new BindingContext, before OnBindingContextChanged
		private protected virtual void OnBindingContextApplied()
		{
		}

		// Re-resolves the RelativeSource bindings set on this object, e.g. when the element a behavior is attached to changes.
		internal void ReapplyRelativeSourceBindings()
		{
			List<BindablePropertyContext> contexts = null;
			foreach (var context in _properties.Contexts)
			{
				if (context.Bindings.Count != 0
					&& context.Bindings.GetSpecificityAndValue().Value is Binding { Source: RelativeBindingSource } or TypedBindingBase { Source: RelativeBindingSource } or SourcedBindingSlim { HasRelativeSource: true })
				{
					(contexts ??= new()).Add(context);
				}
			}

			if (contexts is null)
				return;

			foreach (var context in contexts)
				ApplyBinding(context, fromBindingContextChanged: false);
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		void ApplyBinding(BindablePropertyContext context, bool fromBindingContextChanged, bool useInheritedContext = false)
		{
			var bindings = context.Bindings;
			if (bindings.Count == 0)
			{
				return;
			}

			var kvp = bindings.GetSpecificityAndValue();
			var binding = kvp.Value;

			if (binding == null)
			{
				return;
			}

			var specificity = kvp.Key;
			binding.Unapply(fromBindingContextChanged);
			binding.Apply(useInheritedContext ? context.InheritedBindingContext : GetBindingSource(context),
				this, context.Property, fromBindingContextChanged, specificity);
		}

		// The binding of BindingContextProperty reads the context inherited from the parent, not the value that it sets.
		// Without an inherited context, it reads the one of this object.
		object GetBindingSource(BindablePropertyContext context)
			=> ReferenceEquals(context.Property, BindingContextProperty) ? context.InheritedBindingContext ?? BindingContext : BindingContext;

		static void BindingContextPropertyChanged(BindableObject bindable, object oldvalue, object newvalue)
		{
			WeakReferenceExtensions.SetWeakTarget(ref bindable._inheritedContext, null);
			bindable.ApplyBindings(fromBindingContextChanged: true);
			bindable.OnBindingContextChanged();
		}

		// For reads of the effective value and its specificity: a deferred default value is created only while it is the
		// effective value. Anything that reads or exposes a lower value (clearing, removing a binding, animations) uses
		// GetContextForUpdate.
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		internal BindablePropertyContext GetContext(BindableProperty property)
		{
			if (!_properties.TryGetValue(property.InternalId, out var context))
				return null;
			EnsureDefaultValueForRead(context);
			return context;
		}

		// Creates a deferred default value: the caller may read or expose values below the effective one.
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		BindablePropertyContext GetContextForUpdate(BindableProperty property)
		{
			if (!_properties.TryGetValue(property.InternalId, out var context))
				return null;
			if ((context.Attributes & BindableContextAttributes.IsDefaultValueDeferred) != 0)
				CreateDeferredDefaultValue(context);
			return context;
		}

		/// <summary>Whether <paramref name="property"/> has been read or stored on this object, without creating anything.</summary>
		internal bool HasContext(BindableProperty property) => _properties.TryGetValue(property.InternalId, out _);

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		internal BindablePropertyContext GetOrCreateContext(BindableProperty property)
		{
			if (_properties.TryGetValue(property.InternalId, out var context))
			{
				if ((context.Attributes & BindableContextAttributes.IsDefaultValueDeferred) != 0)
					CreateDeferredDefaultValue(context);
				return context;
			}

			// Do not use CollectionsMarshal.GetValueRefOrAddDefault: CreateContext invokes
			// DefaultValueCreator, which is arbitrary user code and may mutate other
			// BindableProperties, resizing _properties and invalidating the returned ref.
			// See dotnet/maui#36744.
			context = property.CreateContext(this);
			StoreContext(property, context);
			return context;
		}

		// For writes: an existing context is returned as is, even with its default value deferred, and a new one defers
		// its default value when the property allows it. Writes handle a deferred default themselves (see
		// ShouldCreateDeferredDefaultValue).
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		BindablePropertyContext GetOrCreateContextForWrite(BindableProperty property)
			=> _properties.TryGetValue(property.InternalId, out var context) ? context : CreateContextForWrite(property);

		// The creating half of GetOrCreateContextForWrite, out of line so typed accessors don't repeat it for every T.
		[MethodImpl(MethodImplOptions.NoInlining)]
		BindablePropertyContext CreateContextForWrite(BindableProperty property)
		{
			var context = property.CreateContext(this, deferDefaultValue: property.DefersDefaultValueCreation);
			StoreContext(property, context);
			return context;
		}

		// The creating half of GetValue<T>'s lookup, out of line so typed accessors don't repeat it for every T.
		[MethodImpl(MethodImplOptions.NoInlining)]
		BindablePropertyContext CreateContext(BindableProperty property)
		{
			var context = property.CreateContext(this);
			StoreContext(property, context);
			return context;
		}

		// Elements typically hold between five and twenty contexts; other bindable objects (definitions, brushes, gradient
		// stops) one or two.
		void StoreContext(BindableProperty property, BindablePropertyContext context)
		{
			_properties.Set(property.InternalId, context, _tracksPropertySets ? 8 : 2);
			if (property.HasInstanceDefault)
				OnInstanceDefaultContextCreatedCore(property, context);
		}

		/// <summary>
		/// The contexts of the properties read or stored on an object, in insertion order, keyed by
		/// <see cref="BindableProperty.InternalId"/>. Most objects hold a few to twenty contexts, which a vectorized scan
		/// of the ids finds as fast as hashing, without a dictionary's object, buckets and entries. Above
		/// <see cref="IndexThreshold"/> a small open-addressing table of positions keeps lookups constant time. Contexts
		/// are never removed.
		/// </summary>
		struct PropertyContextStore
		{
			const int IndexThreshold = 16;

			int[] _ids;
			BindablePropertyContext[] _contexts;
			// Position + 1 of each id at slot (id & mask) or the next free one; 0 is empty. Twice the capacity, a power
			// of two. Ids are assigned sequentially, so their low bits spread well. Keep the compact representation
			// until a position no longer fits, then promote to int positions so every previous context remains indexed.
			Array _index;
			int _count;

			public readonly ReadOnlySpan<BindablePropertyContext> Contexts
			{
				[MethodImpl(MethodImplOptions.AggressiveInlining)]
				get => new ReadOnlySpan<BindablePropertyContext>(_contexts, 0, _count);
			}

			public readonly int Count => _count;

			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			public readonly bool TryGetValue(int id, out BindablePropertyContext context)
			{
				int position = IndexOf(id);
				if (position >= 0)
				{
					context = _contexts[position];
					return true;
				}

				context = null;
				return false;
			}

			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			readonly int IndexOf(int id)
			{
				var index = _index;
				if (index is null)
					return new ReadOnlySpan<int>(_ids, 0, _count).IndexOf(id);

				if (index is not ushort[] compactIndex)
					return IndexOf(id, (int[])index);

				var ids = _ids;
				int mask = compactIndex.Length - 1;
				int slot = id & mask;
				while (true)
				{
					int position = compactIndex[slot] - 1;
					if (position < 0 || ids[position] == id)
						return position;
					slot = (slot + 1) & mask;
				}
			}

			readonly int IndexOf(int id, int[] index)
			{
				int mask = index.Length - 1;
				int slot = id & mask;
				while (true)
				{
					int position = index[slot] - 1;
					if (position < 0 || _ids[position] == id)
						return position;
					slot = (slot + 1) & mask;
				}
			}

			// Replaces the context of an id that is already stored, as the dictionary indexer did: creating a context can
			// run a DefaultValueCreator that stores the same property re-entrantly.
			public void Set(int id, BindablePropertyContext context, int initialCapacity)
			{
				int position = IndexOf(id);
				if (position >= 0)
				{
					_contexts[position] = context;
					return;
				}

				var ids = _ids;
				int count = _count;
				if (ids is null || count == ids.Length)
					ids = Grow(ids is null ? initialCapacity : ids.Length * 2);

				_contexts[count] = context;
				ids[count] = id;
				_count = count + 1;

				if (_index is null)
				{
					if (_count > IndexThreshold)
						BuildIndex();
				}
				else if (_index is ushort[] index)
				{
					if (count < ushort.MaxValue)
						AddToIndex(index, id, count);
					else
						BuildIndex();
				}
				else
					AddToIndex((int[])_index, id, count);
			}

			[MethodImpl(MethodImplOptions.NoInlining)]
			int[] Grow(int capacity)
			{
				var contexts = new BindablePropertyContext[capacity];
				var ids = new int[capacity];
				int count = _count;
				if (count != 0)
				{
					Array.Copy(_contexts, contexts, count);
					Array.Copy(_ids, ids, count);
				}

				_contexts = contexts;
				_ids = ids;
				if (_index is not null)
					BuildIndex();
				return ids;
			}

			void BuildIndex()
			{
				if (_count <= ushort.MaxValue)
				{
					var index = new ushort[_ids.Length * 2];
					for (int position = 0; position < _count; position++)
						AddToIndex(index, _ids[position], position);
					_index = index;
				}
				else
				{
					var index = new int[_ids.Length * 2];
					for (int position = 0; position < _count; position++)
						AddToIndex(index, _ids[position], position);
					_index = index;
				}
			}

			static void AddToIndex(ushort[] index, int id, int position)
			{
				int mask = index.Length - 1;
				int slot = id & mask;
				while (index[slot] != 0)
					slot = (slot + 1) & mask;
				index[slot] = checked((ushort)(position + 1));
			}

			static void AddToIndex(int[] index, int id, int position)
			{
				int mask = index.Length - 1;
				int slot = id & mask;
				while (index[slot] != 0)
					slot = (slot + 1) & mask;
				index[slot] = position + 1;
			}
		}

		// A read of the effective value observes the default only while nothing is stored above it.
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		void EnsureDefaultValueForRead(BindablePropertyContext context)
		{
			if ((context.Attributes & BindableContextAttributes.IsDefaultValueDeferred) != 0 && context.Values.GetSpecificity() == SetterSpecificity.DefaultValue)
				CreateDeferredDefaultValue(context);
		}

		// A write over a deferred default compares the new value with the placeholder. Only an equal value could make it
		// behave differently than over the created default (no change raised), so the default is created for that one.
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		static bool ShouldCreateDeferredDefaultValue(BindablePropertyContext context, SetterSpecificity originalSpecificity)
			=> (context.Attributes & BindableContextAttributes.IsDefaultValueDeferred) != 0 && originalSpecificity == SetterSpecificity.DefaultValue;

		[MethodImpl(MethodImplOptions.NoInlining)]
		void CreateDeferredDefaultValue(BindablePropertyContext context)
		{
			// Cleared first: the creator is arbitrary code and may read this property. Restored if it throws, so a later
			// attempt creates the default instead of exposing the placeholder.
			context.Attributes &= ~BindableContextAttributes.IsDefaultValueDeferred;
			object value;
			try
			{
				value = context.Property.DefaultValueCreator(this);
			}
			catch
			{
				context.Attributes |= BindableContextAttributes.IsDefaultValueDeferred;
				throw;
			}
			context.Values.SetValue(SetterSpecificity.DefaultValue, value);
		}

		// A write at the default specificity replaces the placeholder: the written value is the default from now on.
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		static void ReplaceDeferredDefaultValue(BindablePropertyContext context, SetterSpecificity specificity)
		{
			if (specificity == SetterSpecificity.DefaultValue)
				context.Attributes &= ~BindableContextAttributes.IsDefaultValueDeferred;
		}

		void RemoveBinding(BindableProperty property, BindablePropertyContext context, SetterSpecificity specificity)
		{
			var count = context.Bindings.Count;

			if (count == 0)
				return; //used to fail;

			var currentbinding = context.Bindings.GetValue();
			var binding = context.Bindings.GetValue(specificity);
			var isCurrent = binding == currentbinding;

			if (isCurrent)
			{
				binding.Unapply();

				currentbinding = null;
				if (count > 1)
					currentbinding = context.Bindings.GetClearedValue();

				// A TwoWay / OneWayToSource fallback promoted under an animation would read and write back the
				// animated value; the hold or claim ends first, as it does when such a binding is set.
				if (currentbinding is not null && context.AnimationOwner is not null)
				{
					if (context.Values.GetSpecificity() == SetterSpecificity.Animation)
						PrepareBindingUnderAnimation(context, currentbinding);
					else
						RelinquishClaimForBinding(context, currentbinding);
				}

				currentbinding?.Apply(GetBindingSource(context), this, property, false, context.Bindings.GetClearedSpecificity());
			}

			context.Rare.Bindings.Remove(specificity);
		}

		/// <summary>
		/// Coerces the value of the specified bindable property.
		/// This is done by invoking <see cref="BindableProperty.CoerceValueDelegate"/> of the specified bindable property.
		/// </summary>
		/// <param name="property">The bindable property to coerce the value of.</param>
		/// <exception cref="ArgumentNullException">Thrown when <paramref name="property"/> is <see langword="null"/>.</exception>
		/// <exception cref="InvalidOperationException">Thrown when <paramref name="property"/> is read-only.</exception>
		/// <exception cref="ArgumentException">Thrown when the value is invalid according to the assigned logic in <see cref="BindableProperty.ValidateValueDelegate"/>.</exception>
		/// <remarks>If <see cref="BindableProperty.CoerceValueDelegate"/> is not assigned to, nothing will happen.</remarks>
		public void CoerceValue(BindableProperty property) => CoerceValue(property, checkAccess: true);

		/// <summary>
		/// Coerces the value of the specified bindable property.
		/// This is done by invoking <see cref="BindableProperty.CoerceValueDelegate"/> of the specified bindable property.
		/// </summary>
		/// <param name="propertyKey">The key that identifies the bindable property to coerce the value of.</param>
		/// <exception cref="ArgumentNullException">Thrown when <paramref name="propertyKey"/> is <see langword="null"/>.</exception>
		/// <exception cref="InvalidOperationException">Thrown when the bindable property identified by <paramref name="propertyKey"/> is read-only.</exception>
		/// <exception cref="ArgumentException">Thrown when the value is invalid according to the assigned logic in <see cref="BindableProperty.ValidateValueDelegate"/>.</exception>
		/// <remarks>If <see cref="BindableProperty.CoerceValueDelegate"/> is not assigned to, nothing will happen.</remarks>
		public void CoerceValue(BindablePropertyKey propertyKey)
		{
			if (propertyKey == null)
				throw new ArgumentNullException(nameof(propertyKey));

			CoerceValue(propertyKey.BindableProperty, checkAccess: false);
		}

		void CoerceValue(BindableProperty property, bool checkAccess)
		{
			if (property == null)
				throw new ArgumentNullException(nameof(property));

			if (checkAccess && property.IsReadOnly)
				throw new InvalidOperationException($"The BindableProperty \"{property.PropertyName}\" is readonly.");

			BindablePropertyContext bpcontext = GetContext(property);
			if (bpcontext == null)
				return;

			object currentValue = bpcontext.Values.GetValue();

			if (property.ValidateValue != null && !property.ValidateValue(this, currentValue))
				throw new ArgumentException($"Value is an invalid value for {property.PropertyName}", nameof(currentValue));

			property.CoerceValue?.Invoke(this, currentValue);
		}

		internal interface IValueStore
		{
			KeyValuePair<SetterSpecificity, object> GetSpecificityAndValue();
			SetterSpecificity GetSpecificity();
			void SetValue(SetterSpecificity specificity, object value);
			void Remove(SetterSpecificity specificity);
		}

		internal sealed class ObjectBindablePropertyContext : BindablePropertyContext
		{
			public SetterSpecificityList<object> Store;

			public ObjectBindablePropertyContext() : base(isTyped: false) { }
		}

		/// <summary>
		/// The T-independent half of <see cref="BindablePropertyContext{T}"/>: which specificities are set, and the rare
		/// entries below the two highest. Only the two highest values are stored unboxed, in the derived class, so all the
		/// bookkeeping and the whole object view are shared by every T.
		/// </summary>
		internal abstract class TypedBindablePropertyContext : BindablePropertyContext
		{
			public int Count
			{
				[MethodImpl(MethodImplOptions.AggressiveInlining)]
				get => TypedCount;
				[MethodImpl(MethodImplOptions.AggressiveInlining)]
				set => TypedCount = value;
			}

			public SetterSpecificity TopSpecificity;
			public SetterSpecificity SecondSpecificity;

			// Entries below the two highest, highest first, are in Rare.Overflow. Fewer than 1% of contexts ever have
			// them, so they are boxed.

			private protected TypedBindablePropertyContext(bool boxesValues, bool keepsBoxes, bool cachesBoxes) : base(isTyped: true, boxesValues, keepsBoxes, cachesBoxes) { }

			public SetterSpecificity GetSpecificity() => Count >= 1 ? TopSpecificity : default;
			public SetterSpecificity GetClearedSpecificity() => Count >= 2 ? SecondSpecificity : default;

			public KeyValuePair<SetterSpecificity, object> GetEntryAt(int index)
			{
				if (index == Count - 1)
					return new(TopSpecificity, GetBoxedValue());
				if (index == Count - 2)
					return new(SecondSpecificity, GetBoxedSlot(1));
				return new(Rare.Overflow.GetSpecificityAt(index), Rare.Overflow.GetValueAt(index));
			}

			// The only per-T members of the object view. slot: 0 is the highest value, 1 the second one, anything else default(T).
			private protected abstract object GetBoxedSlot(int slot);
			private protected abstract void SetBoxedValueCore(SetterSpecificity specificity, object value);

			public void SetBoxedValue(SetterSpecificity specificity, object value)
			{
				if (TrySetBelowTheTwoHighest(specificity, value))
					return;

				bool readThroughObjects = TopBox is not null;
				SetBoxedValueCore(specificity, value);
				if (readThroughObjects && KeepsBoxes && value is not null && TopSpecificity == specificity)
					TopBox = value;
			}

			// Whether the highest value was read through the object API since it was stored.
			public bool HasTopBox => TopBox is not null;

			// The box of an object write that just stored the highest value.
			public void AdoptTopBox(object box) => TopBox = box;

			// Below the two highest values everything is stored boxed anyway: keep the caller's box rather than unbox and
			// box the value again. Only an exact instance of the property type, which is what unboxing would accept. Such a
			// write changes nothing visible (no notifications, no callbacks), unless the highest value is the handler's,
			// which every other write removes first.
			public bool TrySetBelowTheTwoHighest(SetterSpecificity specificity, object value)
			{
				if (!KeepsBoxes || Count < 2 || specificity >= SecondSpecificity || TopSpecificity == SetterSpecificity.FromHandler
					|| value is null || value.GetType() != Property.ReturnType)
					return false;

				SetOverflow(specificity, value);
				return true;
			}

			public abstract void Remove(SetterSpecificity specificity);

			/// <summary>Stores the value at one specificity at another one too.</summary>
			public abstract void CopyValue(SetterSpecificity from, SetterSpecificity to);

			// Copies through objects, for values that only the object pipeline stores.
			private protected void CopyBoxedValue(SetterSpecificity from, SetterSpecificity to) => SetBoxedValue(to, GetBoxedValue(from));

			// The highest value is default(T) while Count is 0, so slot 0 covers that case too.
			[MethodImpl(MethodImplOptions.NoInlining)]
			internal object BoxTop()
			{
				var box = GetBoxedSlot(0);
				if (CachesBoxes)
					TopBox = box;
				return box;
			}

			// Whether value is the very instance stored as the highest value at specificity: an object write of it can't
			// change anything. Not for null, which a value type stores as a missing box, nor for a box a mutable struct may
			// have been changed through.
			public bool IsTopInstance(object value, SetterSpecificity specificity)
				=> value is not null && ReferenceEquals(value, TopBox) && (KeepsBoxes || !BoxesValues) && Count >= 1 && TopSpecificity == specificity;

			public object GetBoxedClearedValue() => GetBoxedSlot(Count >= 2 ? 1 : -1);

			// Removing a lower or absent specificity leaves the effective value unchanged.
			public object GetBoxedClearedValue(SetterSpecificity specificity)
				=> Count == 0 || specificity == TopSpecificity ? GetBoxedClearedValue() : GetBoxedValue();

			public object GetValueBelow(SetterSpecificity upper, SetterSpecificity excluded)
			{
				if (Count >= 1 && TopSpecificity < upper && TopSpecificity != excluded)
					return GetBoxedValue();
				if (Count >= 2 && SecondSpecificity < upper && SecondSpecificity != excluded)
					return GetBoxedSlot(1);
				return Count >= 3 ? Rare.Overflow.GetValueBelow(upper, excluded) : null;
			}

			public object GetBoxedValue(SetterSpecificity specificity)
			{
				if (Count >= 1 && TopSpecificity == specificity)
					return GetBoxedValue();
				if (Count >= 2 && SecondSpecificity == specificity)
					return GetBoxedSlot(1);
				if (Count >= 3)
				{
					ref var overflow = ref Rare.Overflow;
					for (int i = 0; i < overflow.Count; i++)
					{
						if (overflow.GetSpecificityAt(i) == specificity)
							return overflow.GetValueAt(i);
					}
				}
				return GetBoxedSlot(-1);
			}

			[MethodImpl(MethodImplOptions.NoInlining)]
			private protected void SetOverflow(SetterSpecificity specificity, object value)
			{
				ref var overflow = ref Rare.Overflow;
				int count = overflow.Count;
				overflow.SetValue(specificity, value);
				Count += overflow.Count - count;
			}

			[MethodImpl(MethodImplOptions.NoInlining)]
			private protected object PopOverflow(out SetterSpecificity specificity)
			{
				ref var overflow = ref Rare.Overflow;
				var top = overflow.GetSpecificityAndValue();
				overflow.Remove(top.Key);
				Count--;
				specificity = top.Key;
				return top.Value;
			}

			[MethodImpl(MethodImplOptions.NoInlining)]
			private protected void RemoveOverflow(SetterSpecificity specificity)
			{
				ref var overflow = ref Rare.Overflow;
				int count = overflow.Count;
				overflow.Remove(specificity);
				Count -= count - overflow.Count;
			}
		}

		readonly struct ObjectValuesStore : IValueStore
		{
			readonly BindablePropertyContext _context;
			public ObjectValuesStore(BindablePropertyContext context) => _context = context;
			public KeyValuePair<SetterSpecificity, object> GetSpecificityAndValue() => _context.ObjectValues.GetSpecificityAndValue();
			public SetterSpecificity GetSpecificity() => _context.ObjectValues.GetSpecificity();
			public void SetValue(SetterSpecificity specificity, object value)
			{
				if (specificity == SetterSpecificity.Animation)
					_context.IncrementAnimationVersion();
				_context.ObjectValues.SetValue(specificity, value);
			}

			public void Remove(SetterSpecificity specificity) => _context.ObjectValues.Remove(specificity);
		}

		readonly struct ValuesViewStore : IValueStore
		{
			readonly BindablePropertyContext.ValuesView _values;
			public ValuesViewStore(BindablePropertyContext.ValuesView values) => _values = values;
			public KeyValuePair<SetterSpecificity, object> GetSpecificityAndValue() => _values.GetSpecificityAndValue();
			public SetterSpecificity GetSpecificity() => _values.GetSpecificity();
			public void SetValue(SetterSpecificity specificity, object value) => _values.SetValue(specificity, value);
			public void Remove(SetterSpecificity specificity) => _values.Remove(specificity);
		}

		[Flags]
		internal enum BindableContextAttributes : ushort
		{
			IsValueProjection = 1 << 0,
			IsBeingSet = 1 << 1,
			//GO AWAY
			IsDynamicResource = 1 << 2,
			IsSetFromStyle = 1 << 3,
			IsNotifyingProjectedClear = 1 << 4,
			IsDefaultValueCreated = 1 << 5,
			// The default slot holds the property's DefaultValue as a placeholder: DefaultValueCreator hasn't run yet
			// (see BindableProperty.DefersDefaultValueCreation).
			IsDefaultValueDeferred = 1 << 6,
			NotifyWhenSetSettles = 1 << 7,
			// The requesting binding reads its source again once the set settles.
			RefreshBindingWhenSetSettles = 1 << 8,
			// The current TwoWay write is a candidate for unchanged-coercion write-back. Validation rejection
			// or an effective value change cancels it, even if a queued setter later restores the original value.
			CheckCoercibleBindingWrite = 1 << 9,
			RefreshIsSourceEcho = 1 << 10,
			RefreshingSourceEcho = 1 << 11,
		}

		internal abstract class BindablePropertyContext
		{
			public BindableContextAttributes Attributes;
			public bool HasValueProjection => (Attributes & BindableContextAttributes.IsValueProjection) != 0;

			public BindableProperty Property;

			// Bindings, delayed setters, animation state and the typed overflow entries. Fewer than one context in ten
			// ever needs any of them, so they live in a side object that is only allocated on first write.
			RareState _rare;

			internal sealed class RareState
			{
				public SetterSpecificityList<IBinding> Bindings;
				public IBinding BindingToRefresh;
				// The binding context of the parent, which a binding of BindingContextProperty reads.
				public object InheritedBindingContext;
				public Queue<SetValueArgs> DelayedSetters;
				public SetValueArgs PendingValueProjection;
				public Microsoft.Maui.Controls.Animations.IAnimationHoldOwner AnimationOwner;
				public object AnimationRequest;
				public int AnimationVersion;
				public SetterSpecificityList<object> Overflow;
				public Dictionary<SetterSpecificity, object> StyleRequests;
				public SetterSpecificity NotifyingSetterSpecificity;
				public SetterSpecificity? DeferredProjectedClear;
			}

			public SetterSpecificity NotifyingSetterSpecificity => _rare?.NotifyingSetterSpecificity ?? default;

			public object InheritedBindingContext
			{
				get => _rare?.InheritedBindingContext;
				set => Rare.InheritedBindingContext = value;
			}

			// Keep the unsnapped setter without changing the specificity of the displayed value.
			public void RecordStyleRequest(SetterSpecificity specificity, object projected, object request)
			{
				if (request != null && !IsSameValue(Property, projected, request))
					(Rare.StyleRequests ??= new())[specificity] = request;
				else
					RemoveStyleRequest(specificity);
			}

			public object GetStyleRequest(SetterSpecificity specificity)
				=> _rare?.StyleRequests is { } requests && requests.TryGetValue(specificity, out var request) ? request : null;

			public void RemoveStyleRequest(SetterSpecificity specificity) => _rare?.StyleRequests?.Remove(specificity);

			static readonly SetterSpecificityList<IBinding> s_noBindings;

			/// <summary>The rare state, allocated on first use. Use it to change bindings.</summary>
			public RareState Rare
			{
				[MethodImpl(MethodImplOptions.AggressiveInlining)]
				get => _rare ?? CreateRare();
			}

			[MethodImpl(MethodImplOptions.NoInlining)]
			RareState CreateRare() => _rare = new RareState();

			/// <summary>The bindings, read-only: change them through <see cref="Rare"/>.</summary>
			public ref readonly SetterSpecificityList<IBinding> Bindings
			{
				[MethodImpl(MethodImplOptions.AggressiveInlining)]
				get
				{
					var rare = _rare;
					if (rare is null)
						return ref s_noBindings;
					return ref rare.Bindings;
				}
			}

			public Queue<SetValueArgs> DelayedSetters
			{
				[MethodImpl(MethodImplOptions.AggressiveInlining)]
				get => _rare?.DelayedSetters;
				set
				{
					if (value is not null)
						Rare.DelayedSetters = value;
					else if (_rare is { } rare)
					{
						rare.DelayedSetters = null;
						rare.PendingValueProjection = null;
					}
				}
			}

			public void EnqueueValueProjection(SetValueArgs pending)
			{
				var rare = Rare;
				if (rare.PendingValueProjection is { } previous)
					previous.IsCanceled = true;
				(rare.DelayedSetters ??= new Queue<SetValueArgs>()).Enqueue(pending);
				rare.PendingValueProjection = pending;
			}

			public SetValueArgs PendingValueProjection => _rare?.PendingValueProjection;

			// The run holding SetterSpecificity.Animation on this property, if any. One owner, enforced here.
			public Microsoft.Maui.Controls.Animations.IAnimationHoldOwner AnimationOwner
			{
				[MethodImpl(MethodImplOptions.AggressiveInlining)]
				get => _rare?.AnimationOwner;
				set
				{
					if (value is not null)
						Rare.AnimationOwner = value;
					else if (_rare is { } rare)
					{
						rare.AnimationOwner = null;
						rare.AnimationRequest = null;
						if (rare.PendingValueProjection is { AnimationOwner: not null } projection)
							projection.IsCanceled = true;
					}
				}
			}

			// Belongs to the stored frame, which can outlive an ownership handoff.
			public object AnimationRequest => _rare?.AnimationRequest;

			// Incremented by every write to the animation slot (the typed path hands those to the object pipeline), so a
			// release can tell whether the value it read is still the one stored. A typed context returns a new box on every
			// object read, so box identity can't tell.
			public int AnimationVersion => _rare?.AnimationVersion ?? 0;

			public bool StillHoldsAnimationFrame(int version) =>
				AnimationOwner is not null && AnimationVersion == version && Values.GetSpecificity() == SetterSpecificity.Animation;

			public void IncrementAnimationVersion() => Rare.AnimationVersion++;

			// The number of values a typed context stores. Here rather than in TypedBindablePropertyContext so it shares
			// the 8 bytes of Attributes, IsTyped and the boxing flags.
			private protected int TypedCount;

			// Untyped contexts are ObjectBindablePropertyContext; typed ones derive from TypedBindablePropertyContext and
			// store their values unboxed instead. Neither carries the other's storage.
			public ref SetterSpecificityList<object> ObjectValues
			{
				[MethodImpl(MethodImplOptions.AggressiveInlining)]
				get => ref ((ObjectBindablePropertyContext)this).Store;
			}

			/// <summary>Object view over the stored values, regardless of how they are stored.</summary>
			public ValuesView Values => new ValuesView(this);

			private protected BindablePropertyContext(bool isTyped, bool boxesValues = false, bool keepsBoxes = false, bool cachesBoxes = false)
			{
				IsTyped = isTyped;
				_boxing = (boxesValues ? Boxing.BoxesValues : 0) | (keepsBoxes ? Boxing.KeepsBoxes : 0) | (cachesBoxes ? Boxing.CachesBoxes : 0);
			}

			// Fixed by the concrete type: ObjectValues casts this to ObjectBindablePropertyContext when false.
			// Untyped contexts use ObjectValues directly, so the legacy path pays a predictable branch instead of a
			// virtual call.
			public readonly bool IsTyped;

			// One byte rather than three bools, so it fits in 8 bytes with Attributes, IsTyped and TypedCount: that
			// keeps untyped contexts from growing for TopBox, which they don't use.
			[Flags]
			enum Boxing : byte
			{
				// A typed context whose values are value types, so object reads need a box.
				BoxesValues = 1,

				// Values are primitives or enums: nothing can change a box of one, so a caller's box can be kept as the stored
				// value. A box of another struct can be changed through an interface it implements.
				KeepsBoxes = 2,

				// Object reads keep the box they make. Not for bool, whose boxes are shared: keeping one costs a write barrier
				// and saves nothing.
				CachesBoxes = 4,
			}

			readonly Boxing _boxing;

			private protected bool BoxesValues => (_boxing & Boxing.BoxesValues) != 0;
			private protected bool KeepsBoxes => (_boxing & Boxing.KeepsBoxes) != 0;
			private protected bool CachesBoxes => (_boxing & Boxing.CachesBoxes) != 0;

			// The highest value of a typed context as an object, so object reads (GetValue(BindableProperty), bindings, the
			// handler, VS tooling) don't box it on every call. Always current for reference types, where it is the value
			// itself. For value types (except bool) it is made by the first object read; once the property is read that way,
			// an object write of a primitive or enum keeps the box it came in (as an object-storing property would), and any
			// other write clears it, so writes to properties nobody reads through the object API never store a box.
			// Here rather than in TypedBindablePropertyContext so an object read needs no cast to it, which calls a helper as
			// the class isn't sealed. Unused by untyped contexts.
			private protected object TopBox;

			/// <summary>The highest value of a typed context as an object. Only for typed contexts.</summary>
			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			public object GetBoxedValue()
			{
				var box = TopBox;
				return box is not null || !BoxesValues ? box : ((TypedBindablePropertyContext)this).BoxTop();
			}

			/// <summary>The highest value as an object, for any context.</summary>
			// TopBox first: a typed context read through objects has one, so it returns without any other check. The type
			// check then reaches the untyped store without a separate cast.
			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			public object GetValueAsObject()
			{
				var box = TopBox;
				if (box is not null)
					return box;
				if (this is ObjectBindablePropertyContext untyped)
					return untyped.Store.GetValue();
				return BoxesValues ? ((TypedBindablePropertyContext)this).BoxTop() : null;
			}

			internal readonly struct ValuesView
			{
				readonly BindablePropertyContext _context;
				public ValuesView(BindablePropertyContext context) => _context = context;

				TypedBindablePropertyContext Typed => (TypedBindablePropertyContext)_context;

				public int Count => _context.IsTyped ? Typed.Count : _context.ObjectValues.Count;
				public SetterSpecificity GetSpecificity() => _context.IsTyped ? Typed.GetSpecificity() : _context.ObjectValues.GetSpecificity();
				public SetterSpecificity GetClearedSpecificity() => _context.IsTyped ? Typed.GetClearedSpecificity() : _context.ObjectValues.GetClearedSpecificity();
				public object GetValue() => _context.IsTyped ? _context.GetBoxedValue() : _context.ObjectValues.GetValue();
				public object GetValue(SetterSpecificity specificity) => _context.IsTyped ? Typed.GetBoxedValue(specificity) : _context.ObjectValues.GetValue(specificity);
				public object GetClearedValue() => _context.IsTyped ? Typed.GetBoxedClearedValue() : _context.ObjectValues.GetClearedValue();
				public object GetClearedValue(SetterSpecificity specificity) => _context.IsTyped ? Typed.GetBoxedClearedValue(specificity) : _context.ObjectValues.GetClearedValue(specificity);
				public object GetValueBelow(SetterSpecificity upper, SetterSpecificity excluded)
					=> _context.IsTyped ? Typed.GetValueBelow(upper, excluded) : _context.ObjectValues.GetValueBelow(upper, excluded);
				public KeyValuePair<SetterSpecificity, object> GetSpecificityAndValue()
					=> _context.IsTyped ? new KeyValuePair<SetterSpecificity, object>(Typed.GetSpecificity(), Typed.GetBoxedValue()) : _context.ObjectValues.GetSpecificityAndValue();
				public KeyValuePair<SetterSpecificity, object> GetEntryAt(int index)
					=> _context.IsTyped ? Typed.GetEntryAt(index) : new(_context.ObjectValues.GetSpecificityAt(index), _context.ObjectValues.GetValueAt(index));

				public void SetValue(SetterSpecificity specificity, object value)
				{
					if (specificity == SetterSpecificity.Animation)
						_context.IncrementAnimationVersion();
					if (_context.IsTyped)
						Typed.SetBoxedValue(specificity, value);
					else
						_context.ObjectValues.SetValue(specificity, value);
				}

				// Stores the value at one specificity at another one too.
				public void CopyValue(SetterSpecificity from, SetterSpecificity to)
				{
					if (to == SetterSpecificity.Animation)
						_context.IncrementAnimationVersion();
					if (_context.IsTyped)
						Typed.CopyValue(from, to);
					else
						_context.ObjectValues.SetValue(to, _context.ObjectValues.GetValue(from));
				}

				public void Remove(SetterSpecificity specificity)
				{
					if (_context.IsTyped)
						Typed.Remove(specificity);
					else
						_context.ObjectValues.Remove(specificity);
				}
			}

		}

		[InlineArray(SmallStackedPropertyContexts)]
		struct SmallPropertyContextBuffer
		{
			BindablePropertyContext _element;
		}

		[InlineArray(MaxStackedPropertyContexts)]
		struct PropertyContextBuffer
		{
			BindablePropertyContext _element;
		}


		[Flags]
		internal enum SetValuePrivateFlags
		{
			None = 0,
			Silent = 1 << 1,
			FromStyle = 1 << 3,
			Converted = 1 << 4,
			Validated = 1 << 5,
			AnimationCommit = 1 << 6,
			Default = None
		}

		static bool PrepareNullSlotWrite(BindablePropertyContext context, SetterSpecificity specificity, object value)
		{
			var values = context.Values;
			for (int i = values.Count - 1; i >= 0; i--)
			{
				var entry = values.GetEntryAt(i);
				if (entry.Key != specificity)
					continue;
				if (entry.Value is not null)
					return false;
				if (i == values.Count - 1)
					return true;

				// Normalize the hidden value without evicting the effective value.
				values.SetValue(specificity, value);
				return false;
			}

			return false;
		}

		internal sealed class SetValueArgs
		{
			readonly int _animationVersion;
			public readonly bool OnlyIfNull;
			public readonly SetValueFlags Attributes;
			public readonly BindablePropertyContext Context;
			public readonly bool CurrentlyApplying;
			public readonly BindableProperty Property;
			public object Value { get; set; }
			public readonly SetterSpecificity Specificity;
			public readonly bool CoerceOnReplay;
			public readonly object StyleRequest;
			public Microsoft.Maui.Controls.Animations.IAnimationHoldOwner AnimationOwner;
			public bool IsCanceled;
			public bool IsValueProjection;

			public bool TryPrepareWrite() =>
				(Specificity != SetterSpecificity.Animation || Context.StillHoldsAnimationFrame(_animationVersion))
				&& (!OnlyIfNull || PrepareNullSlotWrite(Context, Specificity, Value));

			public SetValueArgs(BindableProperty property, BindablePropertyContext context, object value, bool currentlyApplying, SetValueFlags attributes, SetterSpecificity specificity, bool coerceOnReplay, object styleRequest, Microsoft.Maui.Controls.Animations.IAnimationHoldOwner animationOwner = null, bool onlyIfNull = false)
			{
				Property = property;
				Context = context;
				Value = value;
				RequestedValue = requestedValue;
				CurrentlyApplying = currentlyApplying;
				Attributes = attributes;
				Specificity = specificity;
				CoerceOnReplay = coerceOnReplay;
				StyleRequest = styleRequest;
				AnimationOwner = animationOwner;
				OnlyIfNull = onlyIfNull;
				if (specificity == SetterSpecificity.Animation)
					_animationVersion = context.AnimationVersion;
			}

			// A reentrant state change can remove the binding before its queued value is consumed.
			public bool CanApply() => _binding == null || ReferenceEquals(_binding, Context.Bindings.GetValue());
		}
	}

	namespace Internals
	{
		[Flags]
		[EditorBrowsable(EditorBrowsableState.Never)]
		public enum SetValueFlags
		{
			None = 0,
			ClearOneWayBindings = 1 << 0,
			ClearTwoWayBindings = 1 << 1,
			ClearDynamicResource = 1 << 2,
			RaiseOnEqual = 1 << 3
		}
	}
}
