#nullable disable
using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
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
	public abstract class BindableObject : INotifyPropertyChanged, IDynamicResourceHandler
	{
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
		}

		internal ushort _triggerCount = 0;
		internal Dictionary<TriggerBase, SetterSpecificity> _triggerSpecificity;
		readonly Dictionary<int, BindablePropertyContext> _properties = new(4);
		bool _applying;
		BindableProperty _applyingBindingWritebackProperty;
		WeakReference _inheritedContext;

		/// <summary>Bindable property for <see cref="BindingContext"/>.</summary>
		public static readonly BindableProperty BindingContextProperty =
			BindableProperty.Create(nameof(BindingContext), typeof(object), typeof(BindableObject), default(object),
									BindingMode.OneWay, null, BindingContextPropertyChanged, null, null, BindingContextPropertyBindingChanging);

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
		public event PropertyChangedEventHandler PropertyChanged;

		/// <summary>
		/// Occurs when a property value is changing.
		/// </summary>
		public event PropertyChangingEventHandler PropertyChanging;

		/// <summary>
		/// Occurs when the value of the <see cref="BindingContext"/> property changes.
		/// </summary>
		public event EventHandler BindingContextChanged;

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

			BindablePropertyContext bpcontext = GetContext(property);
			if (bpcontext == null)
				return;

			var original = bpcontext.Values.GetSpecificityAndValue();
			if (original.Key == SetterSpecificity.FromHandler)
			{
				bpcontext.Values.Remove(SetterSpecificity.FromHandler);
			}

			var fallback = bpcontext.Values.GetClearedValue(specificity);
			var newValue = CoerceValueForClear(property, fallback);
			var changed = !IsSameValue(property, original.Value, newValue);
			var notify = changed || (bpcontext.Values.GetSpecificity() == specificity &&
				ShouldNotifyTabBarVisibilitySourceChange(property, specificity, bpcontext.Values.GetClearedSpecificity()));
			if (notify)
			{
				property.PropertyChanging?.Invoke(this, original.Value, newValue);
				NotifyPropertyChanging(property);
			}

			bpcontext.Values.Remove(specificity);

			if (!ReferenceEquals(newValue, fallback) && ReferenceEquals(bpcontext.Values.GetValue(), fallback))
			{
				var fallbackSpecificity = bpcontext.Values.GetSpecificity();
				// Keep the raw default available for later clears and range changes.
				bpcontext.Values.SetValue(fallbackSpecificity.IsDefault ? SetterSpecificity.FromHandler : fallbackSpecificity, newValue);
			}

			//there's some side effect implemented in CoerceValue (see IsEnabled) that we need to trigger here
			if (property.CoerceValue != null)
				property.CoerceValue(this, fallback);

			OnBindablePropertySet(property, original.Value, newValue, changed, notify);
		}

		bool ShouldNotifyTabBarVisibilitySourceChange(BindableProperty property, SetterSpecificity from, SetterSpecificity to)
		{
			if (from == to)
				return false;

			// Tab bar visibility can change when an explicit value starts or stops taking precedence.
			if (this is Page)
				return property == Shell.TabBarIsVisibleProperty &&
					ShellItem.HasTabBarVisibilityOverride(from) != ShellItem.HasTabBarVisibilityOverride(to);

			return this is ShellContent { Parent: ShellSection, IsPropagatingFromParent: false } &&
				(from == SetterSpecificity.DefaultValue || to == SetterSpecificity.DefaultValue) &&
				property == Shell.TabBarIsVisibleProperty;
		}

		// Computes the effective fallback before notifications, without the side effects of the property's coercer.
		private protected virtual object CoerceValueForClear(BindableProperty property, object value) => value;

		// BindingContext and VisualStateGroups are compared by reference: VisualStateGroupList has value
		// equality, but each style application owns its own clone and must be notified when swapped (#16569)
		static bool IsSameValue(BindableProperty property, object value, object original)
			=> ReferenceEquals(property, BindingContextProperty) || ReferenceEquals(property, VisualStateManager.VisualStateGroupsProperty)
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

			var context = property.DefaultValueCreator != null ? GetOrCreateContext(property) : GetContext(property);

			return context == null ? property.DefaultValue : context.Values.GetValue();
		}

		// Used by Visual Studio Live Property Explorer via reflection; do not remove without coordinating with VS.
		internal LocalValueEnumerator GetLocalValueEnumerator() => new LocalValueEnumerator(this);

		internal sealed class LocalValueEnumerator : IEnumerator<LocalValueEntry>
		{
			Dictionary<int, BindablePropertyContext>.ValueCollection.Enumerator _propertiesEnumerator;
			internal LocalValueEnumerator(BindableObject bindableObject) => _propertiesEnumerator = bindableObject._properties.Values.GetEnumerator();

			object IEnumerator.Current => Current;
			public LocalValueEntry Current { get; private set; }

			public bool MoveNext()
			{
				if (_propertiesEnumerator.MoveNext())
				{
					var context = _propertiesEnumerator.Current;
					Current = new LocalValueEntry(context.Property, context.Values.GetValue(), context.Attributes);
					return true;
				}
				return false;
			}

			public void Dispose() => _propertiesEnumerator.Dispose();

			void IEnumerator.Reset()
			{
				((IEnumerator)_propertiesEnumerator).Reset();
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

		internal (bool IsSet, T Value)[] GetValues<T>(BindableProperty[] propArray)
		{
			var properties = _properties;
			var resultArray = new (bool IsSet, T Value)[propArray.Length];

			for (int i = 0; i < propArray.Length; i++)
			{
				ref var result = ref resultArray[i];
				if (properties.TryGetValue(propArray[i].InternalId, out var context))
				{
					var pair = context.Values.GetSpecificityAndValue();
					result.IsSet = pair.Key != SetterSpecificity.DefaultValue;
					result.Value = (T)pair.Value;
				}
			}

			return resultArray;
		}

		/// <summary>
		/// Determines whether or not a bindable property exists and has a value set.
		/// </summary>
		/// <param name="targetProperty">The bindable property to check if a value is currently set.</param>
		/// <returns><see langword="true"/> if the target property exists and has been set. Otherwise <see langword="false"/>.</returns>
		/// <exception cref="ArgumentNullException">Thrown when <paramref name="targetProperty"/> is <see langword="null"/>.</exception>
		public bool IsSet(BindableProperty targetProperty)
		{
			var bpcontext = GetContext(targetProperty ?? throw new ArgumentNullException(nameof(targetProperty)));
			if (bpcontext == null)
				return false;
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
			var bpcontext = GetContext(targetProperty ?? throw new ArgumentNullException(nameof(targetProperty)));
			return bpcontext is not null && bpcontext.Values.GetSpecificity() != SetterSpecificity.DefaultValue;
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

			var specificity = SetterSpecificity.FromBinding;
			if (context != null && context.Bindings.Count > 0)
				specificity = context.Bindings.GetSpecificity();

			RemoveBinding(property, specificity);
		}

		internal void RemoveBinding(BindableProperty property, SetterSpecificity specificity)
		{
			BindablePropertyContext context = GetContext(property ?? throw new ArgumentNullException(nameof(property)));

			if (context != null && context.Bindings.Count > 0)
				RemoveBinding(property, context, specificity);
		}

		/// <summary>
		/// Assigns a binding to a bindable property.
		/// </summary>
		/// <param name="targetProperty">The bindable property on which to apply <paramref name="binding"/>.</param>
		/// <param name="binding">The binding to set for <paramref name="targetProperty"/>.</param>
		public void SetBinding(BindableProperty targetProperty, BindingBase binding)
			=> SetBinding(targetProperty, binding, binding != null && targetProperty != null && binding.GetRealizedMode(targetProperty) == BindingMode.TwoWay ? SetterSpecificity.FromHandler : SetterSpecificity.FromBinding);

		internal void SetBinding(BindableProperty targetProperty, BindingBase binding, SetterSpecificity specificity)
		{
			if (targetProperty == null)
				throw new ArgumentNullException(nameof(targetProperty));

			if (targetProperty.IsReadOnly && binding.Mode == BindingMode.OneWay)
			{
				MauiLogger<BindableObject>.Log(LogLevel.Warning, $"Cannot set the a OneWay Binding \"{targetProperty.PropertyName}\" because it is readonly.");
				return;
			}

			var context = GetOrCreateContext(targetProperty);

			//if the value is manually set (has highest specificity than FromBinding), we reassign the specificity so it'll get replaced when the binding is applied.
			//Style bindings have a lower specificity than FromBinding and must not demote higher values (e.g. VSM setters), or those values could never be unapplied (#16569)
			var currentSpecificity = context.Values.GetSpecificity();
			if (currentSpecificity > SetterSpecificity.FromBinding && specificity >= SetterSpecificity.FromBinding)
			{
				var currentValue = context.Values.GetValue();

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
				context.Values.SetValue(SetterSpecificity.FromBinding, currentValue);
			}

			BindingBase oldBinding = null;
			SetterSpecificity oldSpecificity = default;
			if (context.Bindings.Count > 0)
			{
				var b_p = context.Bindings.GetSpecificityAndValue();
				oldSpecificity = b_p.Key;
				oldBinding = b_p.Value;
			}

			if (oldBinding != null && specificity < oldSpecificity)
			{
				context.Bindings.SetValue(specificity, binding);
				return;
			}

			oldBinding?.Unapply();

			context.Bindings.SetValue(specificity, binding ?? throw new ArgumentNullException(nameof(binding)));

			targetProperty.BindingChanging?.Invoke(this, oldBinding, binding);

			ApplyBindingToTarget(binding, BindingContext, targetProperty, false, specificity);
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

			var binding = bpContext?.Bindings.GetValue();
			if (ReferenceEquals(bindable._inheritedContext?.Target, value) &&
				(binding is null || ReferenceEquals(binding.Context, value)))
				return;

			if (binding != null)
			{
				binding.Context = value;
				bindable._inheritedContext = null;
				// OnBindingContextChanged fires from within BindingContextProperty propertyChanged callback
				bindable.ApplyBinding(bpContext, fromBindingContextChanged: true);
			}
			else
			{
				bindable._inheritedContext = new WeakReference(value);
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
			BindingContextChanged?.Invoke(this, EventArgs.Empty);
		}

		/// <summary>
		/// Raises the <see cref="PropertyChanged"/> event.
		/// </summary>
		/// <param name="propertyName">The name of the property that has changed.</param>
		protected virtual void OnPropertyChanged([CallerMemberName] string propertyName = null)
			=> PropertyChanged?.Invoke(this, ChangedEventArgsFor(propertyName));

		/// <summary>
		/// Raises the <see cref="PropertyChanging"/> event.
		/// </summary>
		/// <param name="propertyName">The name of the property that is changing.</param>
		protected virtual void OnPropertyChanging([CallerMemberName] string propertyName = null)
			=> PropertyChanging?.Invoke(this, ChangingEventArgsFor(propertyName));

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
			foreach (var context in _properties.Values)
				context.Bindings.GetValue()?.Unapply();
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

		internal void SetValue(BindableProperty property, object value, SetterSpecificity specificity)
		{
			if (property == null)
				throw new ArgumentNullException(nameof(property));

			if (property.IsReadOnly)
			{
				MauiLogger<BindableObject>.Log(LogLevel.Warning, $"Cannot set the BindableProperty \"{property.PropertyName}\" because it is readonly.");
				return;
			}

			SetValueCore(property, value, SetValueFlags.ClearOneWayBindings | SetValueFlags.ClearDynamicResource, SetValuePrivateFlags.Default, specificity);
		}

		internal void SetValue(BindablePropertyKey propertyKey, object value, SetterSpecificity specificity)
		{
			if (propertyKey == null)
				throw new ArgumentNullException(nameof(propertyKey));

			SetValueCore(propertyKey.BindableProperty, value, SetValueFlags.ClearOneWayBindings | SetValueFlags.ClearDynamicResource, SetValuePrivateFlags.Default, specificity);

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

		internal void SetValueCore(BindableProperty property, object value, SetValueFlags attributes, SetValuePrivateFlags privateAttributes, SetterSpecificity specificity)
			=> SetValueCore(property, value, attributes, privateAttributes, specificity, fromBinding: false);

		internal virtual void SetValueFromBinding(BindableProperty property, object value, SetterSpecificity specificity, BindingWriteBack writeBack = default, bool sourceChanged = false, BindingBase queuedBinding = null)
			=> SetValueCore(property, value, SetValueFlags.ClearDynamicResource,
				SetValuePrivateFlags.Converted | (sourceChanged ? SetValuePrivateFlags.BindingSourceChanged : SetValuePrivateFlags.None),
				specificity, fromBinding: true, writeBack, queuedBinding);

		private protected virtual object CoerceValueForSet(BindableProperty property, object value, SetterSpecificity specificity)
			=> property.CoerceValue(this, value);

		private protected virtual object GetValueForMaskedSet(BindableProperty property, object requestedValue, object coercedValue)
			=> coercedValue;

		private protected virtual bool PreserveHandlerValueForMaskedBinding(BindableProperty property) => false;

		private protected virtual bool HasPendingBindingUpdate(BindableProperty property, SetterSpecificity specificity) => false;

		private protected bool CanSetEffectiveValue(BindableProperty property, SetterSpecificity specificity)
		{
			if (specificity.IsHandler)
				return true;

			var context = GetContext(property);
			if (context == null)
				return true;

			var current = context.Values.GetSpecificity();
			if (current.IsHandler)
				current = context.Values.GetClearedSpecificity();

			return specificity >= current || ReplacesManualValueWithDynamicResource(context, specificity, current);
		}

		static bool ReplacesManualValueWithDynamicResource(BindablePropertyContext context, SetterSpecificity incoming, SetterSpecificity current)
			=> incoming == SetterSpecificity.DynamicResourceSetter &&
				(context.Attributes & BindableContextAttributes.IsDynamicResource) != 0 &&
				current == SetterSpecificity.ManualValueSetter;

		void SetValueCore(BindableProperty property, object value, SetValueFlags attributes, SetValuePrivateFlags privateAttributes, SetterSpecificity specificity, bool fromBinding, BindingWriteBack writeBack = default, BindingBase queuedBinding = null)
		{
			if (property == null)
				throw new ArgumentNullException(nameof(property));

			bool converted = (privateAttributes & SetValuePrivateFlags.Converted) != 0;

			if (!converted && !property.TryConvert(ref value))
			{
				MauiLogger<BindableObject>.Log(LogLevel.Warning, $"Cannot convert {value} to type '{property.ReturnType}'");
				return;
			}

			if (property.ValidateValue != null && !property.ValidateValue(this, value))
			{
				MauiLogger<BindableObject>.Log(LogLevel.Warning, $"Value is an invalid value for {property.PropertyName}");
				return;
			}

			var requestedValue = value;
			if (property.CoerceValue != null)
			{
				object coerced;
				if ((privateAttributes & SetValuePrivateFlags.BindingSourceChanged) != 0 && IsApplyingBindingWriteback(property))
				{
					_applyingBindingWritebackProperty = null;
					try
					{
						coerced = CoerceValueForSet(property, value, specificity);
					}
					finally
					{
						_applyingBindingWritebackProperty = property;
					}
				}
				else
				{
					coerced = CoerceValueForSet(property, value, specificity);
				}

				if (writeBack.Binding != null && IsSameValue(property, coerced, value))
					writeBack = default;
				value = coerced;
			}

			BindablePropertyContext context = GetOrCreateContext(property);

			bool currentlyApplying = _applying;

			if ((context.Attributes & BindableContextAttributes.IsBeingSet) != 0)
			{
				Queue<SetValueArgs> delayQueue = context.DelayedSetters;
				if (delayQueue == null)
					context.DelayedSetters = delayQueue = new Queue<SetValueArgs>();

				delayQueue.Enqueue(new SetValueArgs(property, context, value, requestedValue, currentlyApplying, attributes, specificity, fromBinding, writeBack, queuedBinding));
			}
			else
			{
				var silent = (privateAttributes & SetValuePrivateFlags.Silent) != 0;
				context.Attributes |= BindableContextAttributes.IsBeingSet;
				try
				{
					SetValueActual(property, context, value, requestedValue, currentlyApplying, attributes, specificity, silent, fromBinding, writeBack);

					Queue<SetValueArgs> delayQueue = context.DelayedSetters;
					if (delayQueue != null)
					{
						while (delayQueue.Count > 0)
						{
							SetValueArgs s = delayQueue.Dequeue();
							if (s != null && s.CanApply())
								SetValueActual(s.Property, s.Context, s.Value, s.RequestedValue, s.CurrentlyApplying, s.Attributes, s.Specificity, silent, s.FromBinding, s.WriteBack);
						}
					}
				}
				finally
				{
					// Discard queued writes after a failure rather than applying them on a later write.
					context.DelayedSetters = null;
					context.Attributes &= ~BindableContextAttributes.IsBeingSet;
				}
			}
		}

		void SetValueActual(BindableProperty property, BindablePropertyContext context, object value, object requestedValue, bool currentlyApplying, SetValueFlags attributes, SetterSpecificity specificity, bool silent, bool fromBinding, BindingWriteBack writeBack)
		{
			var specificityAndValue = context.Values.GetSpecificityAndValue();
			var original = specificityAndValue.Value;
			var originalSpecificity = specificityAndValue.Key;

			// A masked write must not expose the stale binding value beneath a range control's native value.
			if (specificity != SetterSpecificity.FromHandler
				&& originalSpecificity == SetterSpecificity.FromHandler)
			{
				originalSpecificity = context.Values.GetClearedSpecificity();
				if (specificity >= originalSpecificity || !originalSpecificity.IsBinding || !PreserveHandlerValueForMaskedBinding(property))
					context.Values.Remove(SetterSpecificity.FromHandler);
			}

			if (ReplacesManualValueWithDynamicResource(context, specificity, originalSpecificity))
			{
				context.Values.Remove(SetterSpecificity.ManualValueSetter);
				originalSpecificity = context.Values.GetSpecificity();
			}

			//We keep setter of lower specificity so we can unapply
			if (specificity < originalSpecificity)
			{
				if (!ReferenceEquals(requestedValue, value))
					value = GetValueForMaskedSet(property, requestedValue, value);

				context.Values.SetValue(specificity, value);
				return;
			}

			bool clearDynamicResources = (attributes & SetValueFlags.ClearDynamicResource) != 0;
			// bool clearOneWayBindings = (attributes & SetValueFlags.ClearOneWayBindings) != 0 && specificity != SetterSpecificity.FromHandler;
			// bool clearTwoWayBindings = (attributes & SetValueFlags.ClearTwoWayBindings) != 0 && specificity != SetterSpecificity.FromHandler;

			bool sameValue = IsSameValue(context.Property, value, original);
			bool notify = !silent && (!sameValue || (attributes & SetValueFlags.RaiseOnEqual) != 0 ||
				ShouldNotifyTabBarVisibilitySourceChange(property, specificityAndValue.Key, specificity));
			if (notify)
			{
				property.PropertyChanging?.Invoke(this, original, value);

				NotifyPropertyChanging(property);
			}

			context.Values.SetValue(specificity, value);

			context.Attributes &= ~BindableContextAttributes.IsDefaultValueCreated;

			if ((context.Attributes & BindableContextAttributes.IsDynamicResource) != 0
				&& clearDynamicResources
				&& (specificity == SetterSpecificity.ManualValueSetter
					|| (!currentlyApplying && (specificity == SetterSpecificity.FromHandler || specificity.IsBinding))))
				RemoveDynamicResource(property);

			BindingBase binding = context.Bindings.GetValue();

			if (notify)
			{
				// A coerced value can only be written back through its original binding and before a newer update.
				if (binding != null && !currentlyApplying &&
					(!fromBinding || (ReferenceEquals(binding, writeBack.Binding) &&
						!HasQueuedBindingUpdate(context.DelayedSetters, specificity) && !HasPendingBindingUpdate(property, specificity))))
				{
					var previousApplying = _applying;
					var previousApplyingBindingWritebackProperty = _applyingBindingWritebackProperty;
					_applying = true;
					_applyingBindingWritebackProperty = property;
					try
					{
						if (fromBinding)
							writeBack.Apply();
						else
							binding.Apply(true);
					}
					finally
					{
						_applyingBindingWritebackProperty = previousApplyingBindingWritebackProperty;
						_applying = previousApplying;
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

		static bool HasQueuedBindingUpdate(Queue<SetValueArgs> delayedSetters, SetterSpecificity specificity)
		{
			if (delayedSetters != null)
			{
				foreach (var setter in delayedSetters)
					if (setter.FromBinding && setter.Specificity == specificity && setter.CanApply())
						return true;
			}

			return false;
		}

		private protected virtual void OnBindablePropertySet(BindableProperty property, object original, object value, bool didChange, bool willFirePropertyChanged)
		{
			if (willFirePropertyChanged)
			{
				NotifyPropertyChanged(property);
				property.PropertyChanged?.Invoke(this, original, value);
			}
		}

		private protected virtual void ApplyBindings(bool fromBindingContextChanged)
		{
			var prop = _properties.Values.ToArray();
			var wasApplyingBindingContext = IsApplyingBindingContext;
			IsApplyingBindingContext = fromBindingContextChanged;

			try
			{
				for (int i = 0, propLength = prop.Length; i < propLength; i++)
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

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		void ApplyBinding(BindablePropertyContext context, bool fromBindingContextChanged)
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
			// An inherited update to BindingContext must use its input, not its previous result.
			var sourceContext = fromBindingContextChanged && ReferenceEquals(context.Property, BindingContextProperty)
				? binding.Context
				: BindingContext;
			ApplyBindingToTarget(binding, sourceContext, context.Property, fromBindingContextChanged, specificity);
		}

		void ApplyBindingToTarget(BindingBase binding, object sourceContext, BindableProperty property, bool fromBindingContextChanged, SetterSpecificity specificity)
		{
			if (!IsApplyingBindingWriteback(property))
			{
				binding.Apply(sourceContext, this, property, fromBindingContextChanged, specificity);
				return;
			}

			// A fresh binding application can read a replacement source, not an echo from the old setter.
			_applyingBindingWritebackProperty = null;
			try
			{
				binding.Apply(sourceContext, this, property, fromBindingContextChanged, specificity);
			}
			finally
			{
				_applyingBindingWritebackProperty = property;
			}
		}

		static void BindingContextPropertyBindingChanging(BindableObject bindable, BindingBase oldBindingBase, BindingBase newBindingBase)
		{
			// Applies to every BindingBase (Binding, TypedBinding, MultiBinding), not only Binding (#10792)
			object context = bindable._inheritedContext?.Target;

			if (context == null && oldBindingBase != null)
				context = oldBindingBase.Context;
			if (context != null && newBindingBase != null)
				newBindingBase.Context = context;
		}

		static void BindingContextPropertyChanged(BindableObject bindable, object oldvalue, object newvalue)
		{
			bindable._inheritedContext = null;
			bindable.ApplyBindings(fromBindingContextChanged: true);
			bindable.OnBindingContextChanged();
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		BindablePropertyContext CreateContext(BindableProperty property)
		{
			var defaultValueCreator = property.DefaultValueCreator;
			var context = new BindablePropertyContext { Property = property };
			context.Values.SetValue(SetterSpecificity.DefaultValue, defaultValueCreator != null ? defaultValueCreator(this) : property.DefaultValue);

			if (defaultValueCreator != null)
				context.Attributes = BindableContextAttributes.IsDefaultValueCreated;

			return context;
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		internal BindablePropertyContext GetContext(BindableProperty property) => _properties.TryGetValue(property.InternalId, out var result) ? result : null;

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		BindablePropertyContext GetOrCreateContext(BindableProperty property)
		{
			if (_properties.TryGetValue(property.InternalId, out var context))
				return context;

			// Do not use CollectionsMarshal.GetValueRefOrAddDefault: CreateContext invokes
			// DefaultValueCreator, which is arbitrary user code and may mutate other
			// BindableProperties, resizing _properties and invalidating the returned ref.
			// See dotnet/maui#36744.
			context = CreateContext(property);
			if (TracksDynamicResources && HasDynamicResourceSetterRegistration(property))
				context.Attributes |= BindableContextAttributes.IsDynamicResource;
			_properties[property.InternalId] = context;
			return context;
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

				property.BindingChanging?.Invoke(this, binding, currentbinding);

				if (currentbinding != null)
					ApplyBindingToTarget(currentbinding, BindingContext, property, false, context.Bindings.GetClearedSpecificity());
			}

			context.Bindings.Remove(specificity);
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

		[Flags]
		internal enum BindableContextAttributes
		{
			IsBeingSet = 1 << 1,
			//GO AWAY
			IsDynamicResource = 1 << 2,
			IsSetFromStyle = 1 << 3,
			IsDefaultValueCreated = 1 << 5,
		}

		internal sealed class BindablePropertyContext
		{
			public BindableContextAttributes Attributes;

			public SetterSpecificityList<BindingBase> Bindings;

			public Queue<SetValueArgs> DelayedSetters;
			public BindableProperty Property;
			public SetterSpecificityList<object> Values;
		}


		[Flags]
		internal enum SetValuePrivateFlags
		{
			None = 0,
			Silent = 1 << 1,
			FromStyle = 1 << 3,
			Converted = 1 << 4,
			BindingSourceChanged = 1 << 5,
			Default = None
		}

		internal readonly struct BindingWriteBack(BindingBase binding, object source, object owner, BindingExpression expression = null, object sourceValue = null)
		{
			public readonly BindingBase Binding = binding;

			public void Apply()
			{
				if (expression != null)
					expression.ApplyCoercedValue(source, owner);
				else if (Binding is TypedBindingBase typed)
					typed.ApplyCoercedValue(source, owner, sourceValue);
			}
		}

		internal sealed class SetValueArgs
		{
			public readonly SetValueFlags Attributes;
			public readonly BindablePropertyContext Context;
			public readonly bool CurrentlyApplying;
			public readonly BindableProperty Property;
			public readonly object Value;
			public readonly object RequestedValue;
			public readonly SetterSpecificity Specificity;
			public readonly bool FromBinding;
			public readonly BindingWriteBack WriteBack;
			readonly BindingBase _binding;

			public SetValueArgs(BindableProperty property, BindablePropertyContext context, object value, object requestedValue, bool currentlyApplying, SetValueFlags attributes, SetterSpecificity specificity, bool fromBinding, BindingWriteBack writeBack, BindingBase binding)
			{
				Property = property;
				Context = context;
				Value = value;
				RequestedValue = requestedValue;
				CurrentlyApplying = currentlyApplying;
				Attributes = attributes;
				Specificity = specificity;
				FromBinding = fromBinding;
				WriteBack = writeBack;
				_binding = binding;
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
