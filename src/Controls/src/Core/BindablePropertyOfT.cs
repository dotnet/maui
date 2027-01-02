#nullable disable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Controls.Internals;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// A <see cref="BindableProperty"/> whose values are stored unboxed and can be read and written through
	/// <see cref="BindableObject.GetValue{T}(BindableProperty{T})"/> and
	/// <see cref="BindableObject.SetValue{T}(BindableProperty{T}, T)"/> without conversion.
	/// </summary>
	/// <typeparam name="T">The type of the property.</typeparam>
	/// <remarks>
	/// It is a <see cref="BindableProperty"/>, so every object-based API (bindings, styles, setters, XAML,
	/// <see cref="BindableObject.GetValue(BindableProperty)"/>) keeps working against the same storage.
	/// </remarks>
	[DebuggerDisplay("{PropertyName}")]
	public sealed class BindableProperty<T> : BindableProperty
	{
		BindableProperty(string propertyName, [DynamicallyAccessedMembers(DeclaringTypeMembers)] Type declaringType, T defaultValue, BindingMode defaultBindingMode,
			ValidateValueDelegate<T> validateValue, BindingPropertyChangedDelegate<T> propertyChanged, BindingPropertyChangingDelegate<T> propertyChanging,
			CoerceValueDelegate<T> coerceValue, CreateDefaultValueDelegate<BindableObject, T> defaultValueCreator, bool isReadOnly, bool isStrict)
			: base(propertyName, typeof(T), declaringType, BindableObject.BindablePropertyContext<T>.Box(defaultValue), defaultBindingMode,
				null, null, null, null, isReadOnly, null, isStrict)
		{
			// The object pipeline (bindings, styles, legacy SetValue) still needs the untyped delegates.
			UseTypedCallbacks(validateValue is not null, propertyChanged is not null, propertyChanging is not null, coerceValue is not null, defaultValueCreator is not null);

			TypedDefaultValue = defaultValue;
			TypedValidateValue = validateValue;
			TypedPropertyChanged = propertyChanged;
			TypedPropertyChanging = propertyChanging;
			TypedCoerceValue = coerceValue;
			TypedDefaultValueCreator = defaultValueCreator;
			IsPlainTypedSet = !isReadOnly && validateValue is null && coerceValue is null;
		}

		// Coercion may return an equal but distinct instance: only the same instance (or an equal value) lets the object
		// path hand back the caller's box.
		static bool IsIdentical(T x, T y)
		{
			if (!typeof(T).IsValueType)
				return ReferenceEquals(x, y);

			// Value types count only when they define value equality; anything else is reboxed.
			return (typeof(T).IsEnum || x is IEquatable<T>) && EqualityComparer<T>.Default.Equals(x, y);
		}

		private protected override bool ValidateTypedValue(BindableObject bindable, object value) => TypedValidateValue(bindable, (T)value);

		private protected override void OnTypedPropertyChanged(BindableObject bindable, object oldValue, object newValue) => TypedPropertyChanged(bindable, (T)oldValue, (T)newValue);

		private protected override void OnTypedPropertyChanging(BindableObject bindable, object oldValue, object newValue) => TypedPropertyChanging(bindable, (T)oldValue, (T)newValue);

		// Hand back the caller's box when coercion returns the very same value, so object writes don't allocate.
		// Equal is not enough: a coercer may substitute an equal but distinct instance (or -0.0 for 0.0).
		private protected override object CoerceTypedValue(BindableObject bindable, object value)
		{
			T typed = (T)value;
			T coerced = TypedCoerceValue(bindable, typed);
			return IsIdentical(coerced, typed) ? value : BindableObject.BindablePropertyContext<T>.Box(coerced);
		}

		private protected override object CreateTypedDefaultValue(BindableObject bindable) => TypedDefaultValueCreator(bindable);

		// SetValue<T> can skip validation, coercion and the read-only check.
		internal readonly bool IsPlainTypedSet;

		// A binding can write values with BindableObject.SetValueFromBinding, which neither validates nor coerces them.
		internal bool HasUncheckedValues => TypedValidateValue is null && TypedCoerceValue is null && TypedCoerceValueForSet is null && !RecoerceAfterPropertyChanging;

		internal T TypedDefaultValue { get; }
		internal ValidateValueDelegate<T> TypedValidateValue { get; }
		internal BindingPropertyChangedDelegate<T> TypedPropertyChanged { get; }
		internal BindingPropertyChangingDelegate<T> TypedPropertyChanging { get; }
		internal CoerceValueDelegate<T> TypedCoerceValue { get; }
		internal Func<BindableObject, T, SetterSpecificity, T> TypedCoerceValueForSet { get; private set; }
		internal bool CoercesTypedValues => TypedCoerceValue is not null || TypedCoerceValueForSet is not null;
		internal CreateDefaultValueDelegate<BindableObject, T> TypedDefaultValueCreator { get; }

		internal BindableProperty<T> WithCoercionForSet(Func<BindableObject, T, SetterSpecificity, T> coerce,
			Func<BindableObject, bool> keepHandlerValueOnShadowedWrite)
		{
			TypedCoerceValueForSet = coerce;
			KeepHandlerValueOnShadowedWrite = keepHandlerValueOnShadowedWrite;
			CoerceValueForSet = (bindable, value, specificity) =>
			{
				T typed = (T)value;
				T coerced = coerce(bindable, typed, specificity);
				return IsIdentical(coerced, typed) ? value : BindableObject.BindablePropertyContext<T>.Box(coerced);
			};
			return this;
		}

		/// <summary>
		/// The value of the property on an object that stores none, read from the object's own state. For properties
		/// that object maintains itself, such as the frame components of a <see cref="VisualElement"/>: it raises
		/// the change notifications without storing a value, so most objects never need a context for them. A context,
		/// once something creates one (a binding, an animation), starts from this value and takes over.
		/// </summary>
		internal Func<BindableObject, T> InstanceDefault { get; private set; }

		// isSet: whether IsSet reports the held value as set (it was stored before the object held it itself).
		internal BindableProperty<T> WithInstanceDefault(Func<BindableObject, T> instanceDefault, Func<BindableObject, bool> isSet = null)
		{
			InstanceDefault = instanceDefault;
			_instanceDefaultIsSet = isSet;
			RegisterInstanceDefault();
			return this;
		}

		Func<BindableObject, bool> _instanceDefaultIsSet;

		internal override bool IsInstanceDefaultSet(BindableObject bindable) => _instanceDefaultIsSet?.Invoke(bindable) ?? false;

		private protected override object GetInstanceDefault(BindableObject bindable) => BindableObject.BindablePropertyContext<T>.Box(InstanceDefault(bindable));

		/// <summary>Creates a new instance of the <see cref="BindableProperty{T}"/> class.</summary>
		/// <param name="propertyName">The name of the bindable property.</param>
		/// <param name="declaringType">The type of the declaring object.</param>
		/// <param name="defaultValue">The default value for the property.</param>
		/// <param name="defaultBindingMode">The <see cref="BindingMode"/> to use on <see cref="BindableObject.SetBinding(BindableProperty, BindingBase)"/> if no mode is given.</param>
		/// <param name="validateValue">A delegate to be run when a value is set.</param>
		/// <param name="propertyChanged">A delegate to be run when the value has changed.</param>
		/// <param name="propertyChanging">A delegate to be run when the value will change.</param>
		/// <param name="coerceValue">A delegate used to coerce the range of a value.</param>
		/// <param name="defaultValueCreator">A delegate that creates the default value for each object.</param>
		/// <returns>A newly created <see cref="BindableProperty{T}"/>.</returns>
		public static BindableProperty<T> Create(string propertyName, [DynamicallyAccessedMembers(DeclaringTypeMembers)] Type declaringType, T defaultValue = default, BindingMode defaultBindingMode = BindingMode.OneWay,
			ValidateValueDelegate<T> validateValue = null, BindingPropertyChangedDelegate<T> propertyChanged = null, BindingPropertyChangingDelegate<T> propertyChanging = null,
			CoerceValueDelegate<T> coerceValue = null, CreateDefaultValueDelegate<BindableObject, T> defaultValueCreator = null)
			=> new BindableProperty<T>(propertyName, declaringType, defaultValue, defaultBindingMode, validateValue, propertyChanged, propertyChanging, coerceValue, defaultValueCreator, isReadOnly: false, isStrict: true);

		// For existing MAUI properties whose public field stays typed as BindableProperty: values stored unboxed and
		// reachable through the typed APIs, while object writes keep converting exactly as before (binary and behavioral compatibility).
		internal static BindableProperty<T> CreateCompatible(string propertyName, [DynamicallyAccessedMembers(DeclaringTypeMembers)] Type declaringType, T defaultValue = default,
			BindingMode defaultBindingMode = BindingMode.OneWay, ValidateValueDelegate<T> validateValue = null, BindingPropertyChangedDelegate<T> propertyChanged = null,
			BindingPropertyChangingDelegate<T> propertyChanging = null, CoerceValueDelegate<T> coerceValue = null, CreateDefaultValueDelegate<BindableObject, T> defaultValueCreator = null,
			bool compareByReference = false)
			=> new BindableProperty<T>(propertyName, declaringType, defaultValue, defaultBindingMode, validateValue, propertyChanged, propertyChanging, coerceValue, defaultValueCreator, isReadOnly: false, isStrict: false)
			{
				CompareByReference = compareByReference,
			};

		internal static BindablePropertyKey CreateReadOnlyCompatible(string propertyName, [DynamicallyAccessedMembers(DeclaringTypeMembers)] Type declaringType, T defaultValue,
			BindingMode defaultBindingMode = BindingMode.OneWayToSource, ValidateValueDelegate<T> validateValue = null, BindingPropertyChangedDelegate<T> propertyChanged = null,
			BindingPropertyChangingDelegate<T> propertyChanging = null, CoerceValueDelegate<T> coerceValue = null, CreateDefaultValueDelegate<BindableObject, T> defaultValueCreator = null)
			=> new BindablePropertyKey(new BindableProperty<T>(propertyName, declaringType, defaultValue, defaultBindingMode, validateValue, propertyChanged, propertyChanging, coerceValue, defaultValueCreator, isReadOnly: true, isStrict: false));

		private protected override bool IsInstanceOfReturnType(object value) => value is T;

		// Object writes (XAML, styles, bindings, legacy SetValue) already converted, validated and coerced the value, and
		// BindableObject.SetTypedValue handed the rare cases needing the object pipeline to it: unbox the value once and
		// run the typed algorithm.
		internal override void SetCoercedValue(BindableObject bindable, BindableObject.BindablePropertyContext context, object value, Internals.SetValueFlags attributes, BindableObject.SetValuePrivateFlags privateAttributes, SetterSpecificity specificity)
		{
			T typed;
			if (value is T t)
				typed = t;
			else if (value is null && !typeof(T).IsValueType)
				typed = default;
			else
			{
				bindable.SetValueTypedFallback(this, context, value, attributes, privateAttributes, specificity);
				return;
			}

			// Keep the caller's box for object reads only while something reads this property through the object API.
			var typedContext = (BindableObject.BindablePropertyContext<T>)context;
			bindable.SetValueTypedGuarded(this, typedContext, typed, attributes, specificity, typedContext.GetSpecificity(), typedContext.HasTopBox ? value : null);
		}

		internal override void ClearTypedValue(BindableObject bindable, BindableObject.BindablePropertyContext context, SetterSpecificity specificity)
			=> bindable.ClearValueTyped(this, (BindableObject.BindablePropertyContext<T>)context, specificity);

		internal override BindableObject.BindablePropertyContext CreateContext(BindableObject bindable, bool deferDefaultValue = false)
		{
			var context = new BindableObject.BindablePropertyContext<T> { Property = this };
			var creator = TypedDefaultValueCreator;
			if (InstanceDefault is { } instanceDefault)
			{
				context.SetValue(SetterSpecificity.DefaultValue, instanceDefault(bindable));
				if (IsInstanceDefaultSet(bindable))
					context.Attributes = BindableObject.BindableContextAttributes.IsDefaultValueCreated;
			}
			else
			{
				context.SetValue(SetterSpecificity.DefaultValue, creator != null && !deferDefaultValue ? creator(bindable) : TypedDefaultValue);

				if (creator != null)
					context.Attributes = deferDefaultValue
						? BindableObject.BindableContextAttributes.IsDefaultValueCreated | BindableObject.BindableContextAttributes.IsDefaultValueDeferred
						: BindableObject.BindableContextAttributes.IsDefaultValueCreated;
			}

			return context;
		}
	}

	public partial class BindableObject
	{
		/// <summary>Returns the value of <paramref name="property"/> without boxing or casting.</summary>
		/// <typeparam name="T">The type of the property.</typeparam>
		/// <param name="property">The bindable property for which to get the value.</param>
		/// <returns>The value that is contained in the <see cref="BindableProperty{T}"/>.</returns>
		/// <exception cref="ArgumentNullException">Thrown when <paramref name="property"/> is <see langword="null"/>.</exception>
		public T GetValue<T>(BindableProperty<T> property)
		{
			if (property is null)
				throw new ArgumentNullException(nameof(property));

			if (!_properties.TryGetValue(property.InternalId, out var context))
				return GetValueWithoutContext(property);
			if ((context.Attributes & BindableContextAttributes.IsDefaultValueDeferred) != 0)
				EnsureDefaultValueForRead(context);

			return ((BindablePropertyContext<T>)context).GetValue();
		}

		// Out of line so the common case, a stored value, stays small enough to inline.
		[MethodImpl(MethodImplOptions.NoInlining)]
		T GetValueWithoutContext<T>(BindableProperty<T> property)
		{
			if (property.TypedDefaultValueCreator is null)
				return property.InstanceDefault is null ? property.TypedDefaultValue : property.InstanceDefault(this);

			return ((BindablePropertyContext<T>)CreateContext(property)).GetValue();
		}

		/// <summary>Sets the value of <paramref name="property"/> without boxing or converting it.</summary>
		/// <typeparam name="T">The type of the property.</typeparam>
		/// <param name="property">The bindable property on which to assign a value.</param>
		/// <param name="value">The value to set.</param>
		/// <exception cref="ArgumentNullException">Thrown when <paramref name="property"/> is <see langword="null"/>.</exception>
		public void SetValue<T>(BindableProperty<T> property, T value)
		{
			if (property is null)
				throw new ArgumentNullException(nameof(property));

			// The common case: a plain property, set manually, nothing above the manual value (trigger, animation,
			// handler), no binding argument and no set in progress. Everything else goes to SetValueTypedSlow.
			if (property.IsPlainTypedSet && !property.RecoerceAfterPropertyChanging && (typeof(T).IsValueType || value is not BindingBase))
			{
				var context = (BindablePropertyContext<T>)(_properties.TryGetValue(property.InternalId, out var existing) ? existing : CreateContextForWrite(property));
				var originalSpecificity = context.GetSpecificity();
				if ((context.Attributes & (BindableContextAttributes.IsBeingSet | BindableContextAttributes.IsDynamicResource)) == 0
					&& context.AnimationOwner is null
					&& originalSpecificity <= SetterSpecificity.ManualValueSetter)
				{
					SetValueTypedGuarded(property, context, value, SetValueFlags.ClearOneWayBindings | SetValueFlags.ClearDynamicResource, SetterSpecificity.ManualValueSetter, originalSpecificity);
					return;
				}
			}

			SetValueTypedSlow(property, value);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		void SetValueTypedSlow<T>(BindableProperty<T> property, T value)
		{
			if (!typeof(T).IsValueType && value is BindingBase binding && !typeof(T).IsAssignableFrom(typeof(BindingBase)))
			{
				SetBinding(property, binding);
				return;
			}

			if (property.IsReadOnly)
			{
				LogReadOnlyProperty(property);
				return;
			}

			SetValueTyped(property, value, SetValueFlags.ClearOneWayBindings | SetValueFlags.ClearDynamicResource, SetterSpecificity.ManualValueSetter);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static void LogReadOnlyProperty(BindableProperty property)
			=> MauiLogger<BindableObject>.Log(LogLevel.Warning, $"Cannot set the BindableProperty \"{property.PropertyName}\" because it is readonly.");

		[MethodImpl(MethodImplOptions.NoInlining)]
		void RejectTypedValue(BindableProperty property)
		{
			MauiLogger<BindableObject>.Log(LogLevel.Warning, $"Value is an invalid value for {property.PropertyName}");
			if (GetContext(property) is { } context)
				context.Attributes &= ~BindableContextAttributes.CheckCoercibleBindingWrite;
		}

		// Typed counterparts of the object BeginCoercibleBindingWrite and EndCoercibleBindingWrite, which don't box the values.
		internal bool BeginCoercibleBindingWrite<T>(BindablePropertyContext<T> context, out T original)
		{
			original = default;
			if (!BeginCoercibleBindingWrite(context))
				return false;

			original = context.GetValue();
			return true;
		}

		internal void EndCoercibleBindingWrite<T>(BindablePropertyContext<T> context, IBinding binding, SetterSpecificity specificity, T original, T requested)
		{
			if (!CanWriteBackCoercedValue(context, binding, specificity))
				return;

			var value = context.GetValue();
			if (IsSameValue(context.Property, value, original) && !IsSameValue(context.Property, value, requested))
				ApplyBindingFromTarget(binding);
		}

		internal void SetValueTyped<T>(BindablePropertyKey propertyKey, T value)
		{
			if (propertyKey == null)
				throw new ArgumentNullException(nameof(propertyKey));
			if (propertyKey.BindableProperty is not BindableProperty<T> property)
				throw new ArgumentException("The key must reference a bindable property of the supplied value type.", nameof(propertyKey));

			SetValueTyped(property, value, SetValueFlags.ClearOneWayBindings | SetValueFlags.ClearDynamicResource, SetterSpecificity.ManualValueSetter);
		}

		// Typed counterpart of SetValueCore, used by SetValue<T> and by TypedBinding when the target is a BindableProperty<T>.
		// Keep one body per T rather than inlining validation/coercion into every caller.
		[MethodImpl(MethodImplOptions.NoInlining)]
		internal void SetValueTyped<T>(BindableProperty<T> property, T value, SetValueFlags flags, SetterSpecificity specificity, bool isValueProjection = false, IBinding refreshOnQueue = null)
		{
			if (property.TypedValidateValue != null && !property.TypedValidateValue(this, value))
			{
				RejectTypedValue(property);
				CancelQueuedBindingRefresh(property, refreshOnQueue);
				return;
			}

			if (property.TypedCoerceValueForSet is { } coerceForSet)
			{
				if (GetShadowedProjectionContext(property, specificity) is { } pendingContext)
				{
					SetValueCoreAfterCoerce(property, pendingContext, BindablePropertyContext<T>.Box(value), flags, SetValuePrivateFlags.Default, specificity, coerceOnReplay: true, refreshOnQueue: refreshOnQueue);
					return;
				}
				var coerced = coerceForSet(this, value, specificity);
				if (RetainsStyleRequest(property, specificity) &&
					(!IsSameValue(property, coerced, value) || HasPendingOrStoredStyleRequest(property, specificity)))
				{
					var styleContext = GetOrCreateContextForWrite(property);
					ReplaceDeferredDefaultValue(styleContext, specificity);
					SetValueCoreAfterCoerce(property, styleContext, BindablePropertyContext<T>.Box(coerced), flags, SetValuePrivateFlags.Default, specificity,
						styleRequest: BindablePropertyContext<T>.Box(value), isValueProjection: isValueProjection, refreshOnQueue: refreshOnQueue);
					return;
				}
				value = coerced;
			}
			else if (property.TypedCoerceValue != null)
				value = property.TypedCoerceValue(this, value);

			var context = (BindablePropertyContext<T>)(_properties.TryGetValue(property.InternalId, out var existing) ? existing : CreateContextForWrite(property));
			ReplaceDeferredDefaultValue(context, specificity);

			// The same check as for object writes (BindableObject.SetTypedValue), inline: compiled bindings write through here.
			var originalSpecificity = context.GetSpecificity();
			if (RequiresObjectPipeline(context, specificity, originalSpecificity))
				SetValueTypedFallback(property, context, BindablePropertyContext<T>.Box(value), flags, SetValuePrivateFlags.Default, specificity, isValueProjection, refreshOnQueue);
			else
				SetValueTypedGuarded(property, context, value, flags, specificity, originalSpecificity);
		}

		bool HasPendingOrStoredStyleRequest(BindableProperty property, SetterSpecificity specificity)
			=> GetContext(property) is { } context &&
				((context.Attributes & BindableContextAttributes.IsBeingSet) != 0 || context.GetStyleRequest(specificity) is not null);

		// Re-entrancy, dynamic resources, animations and handler writes are rare and intricate: typed writes hand those to
		// the object pipeline.
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		static bool RequiresObjectPipeline(BindablePropertyContext context, SetterSpecificity specificity, SetterSpecificity originalSpecificity)
			=> (context.Attributes & (BindableContextAttributes.IsBeingSet | BindableContextAttributes.IsDynamicResource)) != 0
				|| context.Property.RecoerceAfterPropertyChanging
				|| context.AnimationOwner is not null
				|| specificity == SetterSpecificity.Animation
				|| specificity == SetterSpecificity.FromHandler
				|| specificity == SetterSpecificity.DynamicResourceSetter
				|| originalSpecificity == SetterSpecificity.Animation;

		// Writes a value that a slim binding read from its source to a property that HasUncheckedValues. Unlike
		// SetValueTyped, it doesn't box for the handler specificity of a TwoWay binding, unless the property is in a state
		// that only the object pipeline implements.
		internal void SetValueFromBinding<T>(BindableProperty<T> property, BindablePropertyContext<T> context, T value, SetterSpecificity specificity)
		{
			const BindableContextAttributes objectPipelineStates = BindableContextAttributes.IsBeingSet
				| BindableContextAttributes.IsDynamicResource | BindableContextAttributes.IsValueProjection;
			var originalSpecificity = context.GetSpecificity();
			if ((context.Attributes & objectPipelineStates) == 0 && context.AnimationOwner is null && originalSpecificity != SetterSpecificity.Animation)
				SetValueTypedGuarded(property, context, value, SetValueFlags.ClearDynamicResource, specificity, originalSpecificity);
			else
				SetValueTyped(property, value, SetValueFlags.ClearDynamicResource, specificity);
		}

		// Share the object fallback across typed instantiations without changing inlining on the legacy path.
		[MethodImpl(MethodImplOptions.NoInlining)]
		internal void SetValueTypedFallback(BindableProperty property, BindablePropertyContext context, object value, SetValueFlags attributes, SetValuePrivateFlags privateAttributes, SetterSpecificity specificity, bool isValueProjection = false, IBinding refreshOnQueue = null)
			=> SetValueCoreAfterCoerce(property, context, value, attributes, privateAttributes, specificity, isValueProjection: isValueProjection, refreshOnQueue: refreshOnQueue);

		// Typed mirror of ClearValueCore: same order of removal, comparison, callbacks and notifications, without boxing.
		internal void ClearValueTyped<T>(BindableProperty<T> property, BindablePropertyContext<T> context, SetterSpecificity specificity)
		{
			T original = context.GetValue();
			bool keepHandlerValue = property.KeepHandlerValueOnShadowedWrite?.Invoke(this) == true;
			bool removeHandlerValue = context.GetSpecificity() == SetterSpecificity.FromHandler
				&& (!keepHandlerValue || specificity >= context.GetClearedSpecificity());
			if (keepHandlerValue && (removeHandlerValue || context.Count == 0 || specificity == context.GetSpecificity()))
			{
				ClearProjectedValue(property, context, specificity, original, removeHandlerValue);
				return;
			}

			if (removeHandlerValue)
				context.Remove(SetterSpecificity.FromHandler);

			// Removing a lower or absent specificity leaves the effective value unchanged.
			T newValue = context.Count == 0 || specificity == context.GetSpecificity()
				? context.GetClearedValue()
				: context.GetValue();

			bool changed = !IsSameValue(property, newValue, original);
			if (changed)
			{
				property.TypedPropertyChanging?.Invoke(this, original, newValue);
				NotifyPropertyChanging(property);
			}

			context.Remove(specificity);

			if (!keepHandlerValue)
			{
				// Some coercers (e.g. IsEnabled) perform side effects even when their result is unused.
				if (property.TypedCoerceValueForSet is { } coerceForSet)
					coerceForSet(this, newValue, specificity);
				else
					property.TypedCoerceValue?.Invoke(this, newValue);
			}

			if (changed)
			{
				context.Attributes &= ~BindableContextAttributes.CheckCoercibleBindingWrite;
				OnBindablePropertySet(property, original, newValue);
			}
			else if (_tracksPropertySets)
				OnBindablePropertySetCompleted(property, false);
		}

		void ClearProjectedValue<T>(BindableProperty<T> property, BindablePropertyContext<T> context, SetterSpecificity specificity, T original, bool removeHandlerValue)
		{
			// A higher-priority setter is already notifying. Don't coerce the fallback or
			// expose it to observers: keep the old effective slot until notification ends.
			if (context.NotifyingSetterSpecificity > specificity)
			{
				var effective = context.GetSpecificity();
				context.Rare.DeferredProjectedClear = effective;
				if (specificity != effective)
					context.Remove(specificity);
				else
					context.RemoveStyleRequest(specificity);
				return;
			}

			var revealed = context.GetValueAfterProjectedClear(specificity, removeHandlerValue);
			T projected = property.TypedCoerceValue(this, context.GetStyleRequest(revealed.Key) is T request ? request : revealed.Value);
			bool notifiedChanging = !IsSameValue(property, projected, original);
			if (notifiedChanging)
			{
				// Leave the current value visible until the notification returns. Grid changes made by subscribers
				// are folded into this clear, rather than writing a separate handler value over the revealed setter.
				bool wasNotifying = (context.Attributes & BindableContextAttributes.IsNotifyingProjectedClear) != 0;
				context.Attributes |= BindableContextAttributes.IsNotifyingProjectedClear;
				try
				{
					property.TypedPropertyChanging?.Invoke(this, original, projected);
					NotifyPropertyChanging(property);
				}
				finally
				{
					if (!wasNotifying)
						context.Attributes &= ~BindableContextAttributes.IsNotifyingProjectedClear;
				}
			}

			if (removeHandlerValue)
				context.Remove(SetterSpecificity.FromHandler);
			context.Remove(specificity);
			if (notifiedChanging)
			{
				revealed = new(context.GetSpecificity(), context.GetValue());
				projected = property.TypedCoerceValue(this, context.GetStyleRequest(revealed.Key) is T requestAfterChanging ? requestAfterChanging : revealed.Value);
			}

			if (!IsSameValue(property, projected, revealed.Value))
			{
				context.SetValue(SetterSpecificity.FromHandler, projected);
				context.Attributes |= BindableContextAttributes.IsValueProjection;
			}

			if (!IsSameValue(property, original, projected))
			{
				context.Attributes &= ~BindableContextAttributes.CheckCoercibleBindingWrite;
				OnBindablePropertySet(property, original, projected);
			}
			else if (_tracksPropertySets)
				OnBindablePropertySetCompleted(property, false);
		}

		// A throwing notification must not leave the property stuck in IsBeingSet
		// (every later set would be queued forever) or the object stuck applying a binding. Typed properties are new
		// API, so they start exception-safe.
		// box: the object the value of an object write came in, kept for object reads if it becomes the highest value.
		internal void SetValueTypedGuarded<T>(BindableProperty<T> property, BindablePropertyContext<T> context, T value, SetValueFlags flags, SetterSpecificity specificity, SetterSpecificity originalSpecificity, object box = null)
		{
			bool currentlyApplying = _applying;
			(BindableContextAttributes Attributes, IBinding Binding) settled;
			context.Attributes |= BindableContextAttributes.IsBeingSet;
			try
			{
				SetValueActual(property, context, value, currentlyApplying, flags, specificity, originalSpecificity, box);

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

		[MethodImpl(MethodImplOptions.NoInlining)]
		void ApplyDelayedSetters(Queue<SetValueArgs> delayQueue, bool silent = false)
		{
			while (delayQueue.Count > 0)
			{
				SetValueArgs s = delayQueue.Dequeue();
				if (s != null && !s.IsCanceled && s.PendingWrite.IsCurrent)
				{
					if (s.AnimationOwner is { } owner)
					{
						TryApplyAnimationProjection(s, owner);
						continue;
					}

					// A grid change queued before the first frame was stored can now project onto that frame.
					if (s.IsValueProjection && s.Context.AnimationOwner is { } currentOwner &&
						TryApplyAnimationProjection(s, currentOwner))
						continue;

					if (!s.TryPrepareWrite())
						continue;

					object value = s.CoerceOnReplay ? s.Property.CoerceValueForSet(this, s.Value, s.Specificity) : s.Value;
					if (!s.PendingWrite.IsCurrent)
						continue;
					SetValueActual(s.Property, s.Context, value, s.CurrentlyApplying, s.Attributes, s.Specificity, silent,
						deferredProjection: s.CoerceOnReplay ? s : null, styleRequest: s.StyleRequest, isValueProjection: s.IsValueProjection, onlyIfNull: s.OnlyIfNull,
						suppressBindingWriteBack: s.SuppressBindingWriteBack);
				}
			}
		}

		// Typed mirror of SetValueActual for a write with no dynamic resource, no animation and no handler projection.
		void SetValueActual<T>(BindableProperty<T> property, BindablePropertyContext<T> context, T value, bool currentlyApplying, SetValueFlags flags, SetterSpecificity specificity, SetterSpecificity originalSpecificity, object box)
		{
			T original = context.GetValue();

			if (ShouldCreateDeferredDefaultValue(context, originalSpecificity) && IsSameValue(property, value, original))
			{
				CreateDeferredDefaultValue(context);
				original = context.GetValue();
			}

			bool removeProjection = false;
			if (specificity != SetterSpecificity.FromHandler && originalSpecificity == SetterSpecificity.FromHandler)
			{
				if (property.KeepHandlerValueOnShadowedWrite?.Invoke(this) != true)
				{
					context.Remove(SetterSpecificity.FromHandler);
					originalSpecificity = context.GetSpecificity();
				}
				else if (specificity >= context.GetClearedSpecificity())
				{
					removeProjection = true;
					originalSpecificity = context.GetClearedSpecificity();
				}
			}

			if (specificity < originalSpecificity)
			{
				context.SetValue(specificity, value);
				return;
			}

			bool sameValue = IsSameValue(property, value, original);
			if (!sameValue)
			{
				using var notification = TrackProjectedSetterNotification(context, specificity);
				property.TypedPropertyChanging?.Invoke(this, original, value);
				NotifyPropertyChanging(property);
			}

			if (removeProjection)
				context.Remove(SetterSpecificity.FromHandler);
			// Only a TwoWay binding writes the handler specificity here (see SetValueFromBinding). As SetBinding does, it
			// replaces a manual value, which it has written back to its source and would otherwise keep beneath its own.
			else if (specificity == SetterSpecificity.FromHandler && originalSpecificity == SetterSpecificity.ManualValueSetter)
				context.Remove(SetterSpecificity.ManualValueSetter);
			context.SetValue(specificity, value);
			if (!sameValue)
				context.Attributes &= ~BindableContextAttributes.CheckCoercibleBindingWrite;
			// Now the highest value: object reads return the caller's box, as an object-storing property would. Not for
			// bool, whose boxes are shared, nor for other structs (see KeepsBoxes).
			if ((typeof(T).IsPrimitive || typeof(T).IsEnum) && typeof(T) != typeof(bool) && box is not null)
				context.AdoptTopBox(box);
			context.Attributes &= ~BindableContextAttributes.IsDefaultValueCreated;

			// A PropertyChanging handler may have registered a dynamic resource: clear it as the object path does.
			if ((context.Attributes & BindableContextAttributes.IsDynamicResource) != 0
				&& (flags & SetValueFlags.ClearDynamicResource) != 0
				&& (specificity == SetterSpecificity.ManualValueSetter || (!currentlyApplying && specificity.IsBinding)))
				RemoveDynamicResource(property);

			if (!sameValue)
			{
				IBinding binding = context.Bindings.GetValue();
				if (binding != null && !currentlyApplying)
				{
					_applying = true;
					binding.Apply(true);
					_applying = false;
				}

				OnBindablePropertySet(property, original, value);
			}
			else if (_tracksPropertySets)
			{
				OnBindablePropertySetCompleted(property, false);
			}
		}

		// The notifications of a change to a property the object holds itself instead of storing it (see
		// BindableProperty<T>.InstanceDefault), in the order a typed set raises them. The object makes the new value
		// readable between the two calls.
		internal void OnUnstoredPropertyChanging<T>(BindableProperty<T> property, T original, T value)
		{
			var outer = EnterPropertySetNotification(property.PropertyName);
			try
			{
				property.TypedPropertyChanging?.Invoke(this, original, value);
				NotifyPropertyChanging(property);
			}
			finally
			{
				ExitPropertySetNotification(outer);
			}
		}

		internal void OnUnstoredPropertyChanged<T>(BindableProperty<T> property, T original, T value)
			=> OnUnstoredPropertyChanged(property, original, value, _applying);

		internal void OnUnstoredPropertyChanged<T>(BindableProperty<T> property, T original, T value, bool currentlyApplying)
		{
			if (!currentlyApplying && GetContext(property) is { } context)
			{
				IBinding binding = context.Bindings.GetValue();
				if (binding is not null)
				{
					bool wasApplying = _applying;
					_applying = true;
					try
					{
						binding.Apply(true);
					}
					finally
					{
						_applying = wasApplying;
					}
				}
			}

			OnBindablePropertySet(property, original, value);
		}

		internal bool IsApplyingBinding => _applying;

		// A context created mid-notification inherits the unstored write's guard until the set completes.
		internal void FinishUnstoredPropertySet(BindablePropertyContext context, bool published)
		{
			bool currentlyApplying = _applying;
			(BindableContextAttributes Attributes, IBinding Binding) settled;
			try
			{
				if (published && context.DelayedSetters is { } delayQueue)
					ApplyDelayedSetters(delayQueue);
			}
			finally
			{
				_applying = currentlyApplying;
				context.DelayedSetters = null;
				settled = EndPropertySet(context);
			}
			if (settled != default && published)
				OnPropertySetSettled(context, settled);
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		static bool IsSameValue<T>(BindableProperty property, T value, T original)
		{
			return typeof(T).IsValueType
				? EqualityComparer<T>.Default.Equals(value, original)
				: IsSameValue(property, (object)value, (object)original);
		}

		/// <summary>
		/// Unboxed storage for a <see cref="BindableProperty{T}"/>: the two highest-specificity values are stored as
		/// <typeparamref name="T"/>, which is all the typed get/set paths touch. Entries below them (a local value, a style and
		/// the default, plus a visual state) are kept boxed by the base class, which keeps the per-T code small.
		/// </summary>
		internal sealed class BindablePropertyContext<T> : TypedBindablePropertyContext
		{
			T _top;
			T _second;

			public BindablePropertyContext() : base(boxesValues: typeof(T).IsValueType, keepsBoxes: typeof(T).IsPrimitive || typeof(T).IsEnum, cachesBoxes: typeof(T) != typeof(bool)) { }

			// Every write to the highest value goes through here, keeping TopBox in step.
			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			void SetTop(T value)
			{
				_top = value;
				TopBox = typeof(T).IsValueType ? null : value;
			}

			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			internal static object Box(T value)
				=> (typeof(T) == typeof(bool) || typeof(T) == typeof(bool?)) && value is bool b ? BooleanBoxes.Box(b)
					: (typeof(T) == typeof(int) || typeof(T) == typeof(int?)) && value is int i ? Int32Boxes.Box(i)
					: value;

			// _top is default(T) while Count is 0 (Remove clears it), so reads need no count check.
			public T GetValue() => _top;

			/// <summary>Returns what the value would be if the current value was removed.</summary>
			public T GetClearedValue() => Count >= 2 ? _second : default;

			public KeyValuePair<SetterSpecificity, T> GetValueAfterProjectedClear(SetterSpecificity specificity, bool removeHandlerValue)
				=> removeHandlerValue && specificity == GetClearedSpecificity()
					? Count >= 3 ? new(Rare.Overflow.GetSpecificity(), Unbox(Rare.Overflow.GetValue())) : default
					: new(GetClearedSpecificity(), GetClearedValue());

			public void SetValue(SetterSpecificity specificity, T value)
			{
				int count = Count;
				if (count == 0)
				{
					SetTop(value);
					TopSpecificity = specificity;
					Count = 1;
				}
				else if (TopSpecificity == specificity)
				{
					SetTop(value);
				}
				else if (count == 1)
				{
					if (specificity > TopSpecificity)
					{
						_second = _top;
						SecondSpecificity = TopSpecificity;
						SetTop(value);
						TopSpecificity = specificity;
					}
					else
					{
						_second = value;
						SecondSpecificity = specificity;
					}
					Count = 2;
				}
				else if (SecondSpecificity == specificity)
				{
					_second = value;
				}
				else if (specificity > SecondSpecificity)
				{
					SetOverflow(SecondSpecificity, BoxForOverflow(SecondSpecificity, _second));
					if (specificity > TopSpecificity)
					{
						_second = _top;
						SecondSpecificity = TopSpecificity;
						SetTop(value);
						TopSpecificity = specificity;
					}
					else
					{
						_second = value;
						SecondSpecificity = specificity;
					}
				}
				else
				{
					SetOverflow(specificity, BoxForOverflow(specificity, value));
				}
			}

			public override void Remove(SetterSpecificity specificity)
			{
				RemoveStyleRequest(specificity);
				if (Count >= 1 && TopSpecificity == specificity)
				{
					if (Count == 1)
					{
						SetTop(default);
						TopSpecificity = default;
						Count = 0;
						return;
					}

					SetTop(_second);
					TopSpecificity = SecondSpecificity;
					RefillSecond();
				}
				else if (Count >= 2 && SecondSpecificity == specificity)
				{
					RefillSecond();
				}
				else if (Count >= 3)
				{
					RemoveOverflow(specificity);
				}
			}

			// The default value, the most common entry below the two highest, is already boxed by the property: a binding that
			// writes the handler specificity above a binding value pushes it down on every attach.
			object BoxForOverflow(SetterSpecificity specificity, T value)
				=> typeof(T).IsValueType && specificity == SetterSpecificity.DefaultValue && Property is BindableProperty<T> property
					&& EqualityComparer<T>.Default.Equals(value, property.TypedDefaultValue)
					? property.DefaultValue
					: Box(value);

			// The two highest values are copied unboxed, unless the copy would land below them, where the object pipeline
			// stores values.
			public override void CopyValue(SetterSpecificity from, SetterSpecificity to)
			{
				int count = Count;
				bool fromTop = count >= 1 && TopSpecificity == from;
				if ((fromTop || (count >= 2 && SecondSpecificity == from)) && (count < 2 || to >= SecondSpecificity))
					SetValue(to, fromTop ? _top : _second);
				else
					CopyBoxedValue(from, to);
			}

			void RefillSecond()
			{
				if (Count >= 3)
				{
					_second = Unbox(PopOverflow(out SecondSpecificity));
				}
				else
				{
					_second = default;
					SecondSpecificity = default;
					Count--;
				}
			}

			static T Unbox(object value) => value is null ? default : (T)value;

			private protected override object GetBoxedSlot(int slot) => Box(slot == 0 ? _top : slot == 1 ? _second : default);

			private protected override void SetBoxedValueCore(SetterSpecificity specificity, object value) => SetValue(specificity, Unbox(value));
		}
	}
}
