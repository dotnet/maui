#nullable disable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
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
	public sealed class BindableProperty<[DynamicallyAccessedMembers(ReturnTypeMembers)] T> : BindableProperty
	{
		BindableProperty(string propertyName, [DynamicallyAccessedMembers(DeclaringTypeMembers)] Type declaringType, T defaultValue, BindingMode defaultBindingMode,
			ValidateValueDelegate<T> validateValue, BindingPropertyChangedDelegate<T> propertyChanged, BindingPropertyChangingDelegate<T> propertyChanging,
			CoerceValueDelegate<T> coerceValue, CreateDefaultValueDelegate<BindableObject, T> defaultValueCreator, bool isReadOnly, bool isStrict)
			: base(propertyName, typeof(T), declaringType, BindableObject.BindablePropertyContext<T>.Box(defaultValue), defaultBindingMode,
				// The object pipeline (bindings, styles, legacy SetValue) still needs the untyped delegates; they adapt to the typed ones.
				validateValue is null ? null : (bindable, value) => validateValue(bindable, (T)value),
				propertyChanged is null ? null : (bindable, oldValue, newValue) => propertyChanged(bindable, (T)oldValue, (T)newValue),
				propertyChanging is null ? null : (bindable, oldValue, newValue) => propertyChanging(bindable, (T)oldValue, (T)newValue),
				// Hand back the caller's box when coercion returns the very same value, so object writes don't allocate.
				// Equal is not enough: a coercer may substitute an equal but distinct instance (or -0.0 for 0.0).
				coerceValue is null ? null : (bindable, value) =>
				{
					T typed = (T)value;
					T coerced = coerceValue(bindable, typed);
					return IsIdentical(coerced, typed) ? value : BindableObject.BindablePropertyContext<T>.Box(coerced);
				},
				bindingChanging: null,
				isReadOnly,
				defaultValueCreator is null ? null : bindable => defaultValueCreator(bindable))
		{
			IsStrict = isStrict;
			TypedDefaultValue = defaultValue;
			TypedValidateValue = validateValue;
			TypedPropertyChanged = propertyChanged;
			TypedPropertyChanging = propertyChanging;
			TypedCoerceValue = coerceValue;
			TypedDefaultValueCreator = defaultValueCreator;
			IsPlainTypedSet = !isReadOnly && validateValue is null && coerceValue is null;
		}

		static bool IsIdentical(T x, T y)
		{
			if (!typeof(T).IsValueType)
				return ReferenceEquals(x, y);

			// Bitwise for plain structs; a struct holding references is reboxed.
			if (RuntimeHelpers.IsReferenceOrContainsReferences<T>())
				return false;

			return MemoryMarshal.CreateReadOnlySpan(ref Unsafe.As<T, byte>(ref x), Unsafe.SizeOf<T>())
				.SequenceEqual(MemoryMarshal.CreateReadOnlySpan(ref Unsafe.As<T, byte>(ref y), Unsafe.SizeOf<T>()));
		}

		// SetValue<T> can skip validation, coercion and the read-only check.
		internal readonly bool IsPlainTypedSet;

		internal T TypedDefaultValue { get; }
		internal ValidateValueDelegate<T> TypedValidateValue { get; }
		internal BindingPropertyChangedDelegate<T> TypedPropertyChanged { get; }
		internal BindingPropertyChangingDelegate<T> TypedPropertyChanging { get; }
		internal CoerceValueDelegate<T> TypedCoerceValue { get; }
		internal CreateDefaultValueDelegate<BindableObject, T> TypedDefaultValueCreator { get; }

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
			BindingPropertyChangingDelegate<T> propertyChanging = null, CoerceValueDelegate<T> coerceValue = null, CreateDefaultValueDelegate<BindableObject, T> defaultValueCreator = null)
			=> new BindableProperty<T>(propertyName, declaringType, defaultValue, defaultBindingMode, validateValue, propertyChanged, propertyChanging, coerceValue, defaultValueCreator, isReadOnly: false, isStrict: false);

		internal static BindablePropertyKey CreateReadOnlyCompatible(string propertyName, [DynamicallyAccessedMembers(DeclaringTypeMembers)] Type declaringType, T defaultValue,
			CoerceValueDelegate<T> coerceValue = null)
			=> new BindablePropertyKey(new BindableProperty<T>(propertyName, declaringType, defaultValue, BindingMode.OneWayToSource, null, null, null, coerceValue, null, isReadOnly: true, isStrict: false));

		private protected override bool IsInstanceOfReturnType(object value) => value is T;

		// Object writes (XamlC, styles, bindings, legacy SetValue) already converted, validated and coerced the value:
		// unbox it once and run the typed algorithm, keeping the caller's box as the cached object view.
		internal override void SetCoercedValue(BindableObject bindable, BindableObject.BindablePropertyContext context, object value, Internals.SetValueFlags attributes, BindableObject.SetValuePrivateFlags privateAttributes, SetterSpecificity specificity)
		{
			T typed;
			if (value is T t)
				typed = t;
			else if (value is null && !typeof(T).IsValueType)
				typed = default;
			else
			{
				bindable.SetValueCoreAfterCoerce(this, context, value, attributes, privateAttributes, specificity);
				return;
			}

			if ((privateAttributes & BindableObject.SetValuePrivateFlags.Silent) != 0 || (attributes & Internals.SetValueFlags.RaiseOnEqual) != 0)
			{
				bindable.SetValueCoreAfterCoerce(this, context, value, attributes, privateAttributes, specificity);
				return;
			}

			bindable.SetValueTypedAfterCoerce(this, Unsafe.As<BindableObject.BindablePropertyContext<T>>(context), typed, value, attributes, specificity);
		}

		internal override BindableObject.BindablePropertyContext CreateContext(BindableObject bindable)
		{
			var context = new BindableObject.BindablePropertyContext<T> { Property = this };
			var creator = TypedDefaultValueCreator;
			context.TypedValues.SetValue(SetterSpecificity.DefaultValue, creator != null ? creator(bindable) : TypedDefaultValue);

			if (creator != null)
				context.Attributes = BindableObject.BindableContextAttributes.IsDefaultValueCreated;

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
		public T GetValue<[DynamicallyAccessedMembers(BindableProperty.ReturnTypeMembers)] T>(BindableProperty<T> property)
		{
			if (property is null)
				throw new ArgumentNullException(nameof(property));

			var context = property.TypedDefaultValueCreator != null ? GetOrCreateContext(property) : GetContext(property);
			if (context is null)
				return property.TypedDefaultValue;

			Debug.Assert(context is BindablePropertyContext<T>);
			return Unsafe.As<BindablePropertyContext<T>>(context).TypedValues.GetValue();
		}

		/// <summary>Sets the value of <paramref name="property"/> without boxing or converting it.</summary>
		/// <typeparam name="T">The type of the property.</typeparam>
		/// <param name="property">The bindable property on which to assign a value.</param>
		/// <param name="value">The value to set.</param>
		/// <exception cref="ArgumentNullException">Thrown when <paramref name="property"/> is <see langword="null"/>.</exception>
		public void SetValue<[DynamicallyAccessedMembers(BindableProperty.ReturnTypeMembers)] T>(BindableProperty<T> property, T value)
		{
			if (property is null)
				throw new ArgumentNullException(nameof(property));

			// The common case: a plain property, set manually, nothing above the manual value (trigger, animation,
			// handler), no binding argument and no set in progress. Everything else goes to SetValueTypedSlow.
			if (property.IsPlainTypedSet && (typeof(T).IsValueType || value is not BindingBase))
			{
				var context = Unsafe.As<BindablePropertyContext<T>>(GetOrCreateContext(property));
				var originalSpecificity = context.TypedValues.GetSpecificity();
				if ((context.Attributes & (BindableContextAttributes.IsBeingSet | BindableContextAttributes.IsDynamicResource)) == 0
					&& context.AnimationOwner is null
					&& originalSpecificity <= SetterSpecificity.ManualValueSetter)
				{
					SetValueTypedGuarded(property, context, value, null, SetValueFlags.ClearOneWayBindings | SetValueFlags.ClearDynamicResource, SetterSpecificity.ManualValueSetter, originalSpecificity);
					return;
				}
			}

			SetValueTypedSlow(property, value);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		void SetValueTypedSlow<[DynamicallyAccessedMembers(BindableProperty.ReturnTypeMembers)] T>(BindableProperty<T> property, T value)
		{
			if (!typeof(T).IsValueType && value is BindingBase binding && !typeof(T).IsAssignableFrom(typeof(BindingBase)))
			{
				SetBinding(property, binding);
				return;
			}

			if (property.IsReadOnly)
			{
				MauiLogger<BindableObject>.Log(LogLevel.Warning, $"Cannot set the BindableProperty \"{property.PropertyName}\" because it is readonly.");
				return;
			}

			SetValueTyped(property, value, SetValueFlags.ClearOneWayBindings | SetValueFlags.ClearDynamicResource, SetterSpecificity.ManualValueSetter);
		}

		internal void SetValueTyped<[DynamicallyAccessedMembers(BindableProperty.ReturnTypeMembers)] T>(BindablePropertyKey propertyKey, T value)
		{
			if (propertyKey == null)
				throw new ArgumentNullException(nameof(propertyKey));
			if (propertyKey.BindableProperty is not BindableProperty<T> property)
				throw new ArgumentException("The key must reference a bindable property of the supplied value type.", nameof(propertyKey));

			SetValueTyped(property, value, SetValueFlags.ClearOneWayBindings | SetValueFlags.ClearDynamicResource, SetterSpecificity.ManualValueSetter);
		}

		// Typed counterpart of SetValueCore, used by SetValue<T> and by TypedBinding when the target is a BindableProperty<T>.
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		internal void SetValueTyped<[DynamicallyAccessedMembers(BindableProperty.ReturnTypeMembers)] T>(BindableProperty<T> property, T value, SetValueFlags flags, SetterSpecificity specificity)
		{
			if (property.TypedValidateValue != null && !property.TypedValidateValue(this, value))
			{
				MauiLogger<BindableObject>.Log(LogLevel.Warning, $"Value is an invalid value for {property.PropertyName}");
				return;
			}

			if (property.TypedCoerceValue != null)
				value = property.TypedCoerceValue(this, value);

			SetValueTypedAfterCoerce(property, Unsafe.As<BindablePropertyContext<T>>(GetOrCreateContext(property)), value, null, flags, specificity);
		}

		// box: the object the value came in as, if any. It is reused as the object view instead of boxing again.
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		internal void SetValueTypedAfterCoerce<[DynamicallyAccessedMembers(BindableProperty.ReturnTypeMembers)] T>(BindableProperty<T> property, BindablePropertyContext<T> context, T value, object box, SetValueFlags flags, SetterSpecificity specificity)
		{
			var originalSpecificity = context.TypedValues.GetSpecificity();

			// Re-entrancy, dynamic resources, animations and handler writes are rare and intricate: hand those to the
			// object pipeline. Inlined so a constant specificity (SetValue<T>) folds its checks away.
			if ((context.Attributes & (BindableContextAttributes.IsBeingSet | BindableContextAttributes.IsDynamicResource)) != 0
				|| context.AnimationOwner is not null
				|| specificity == SetterSpecificity.Animation
				|| specificity == SetterSpecificity.FromHandler
				|| specificity == SetterSpecificity.DynamicResourceSetter
				|| originalSpecificity == SetterSpecificity.Animation)
			{
				SetValueCoreAfterCoerce(property, context, box ?? BindablePropertyContext<T>.Box(value), flags, SetValuePrivateFlags.Default, specificity);
				return;
			}

			SetValueTypedGuarded(property, context, value, box, flags, specificity, originalSpecificity);
		}

		// Unlike SetValueCoreAfterCoerce, a throwing notification must not leave the property stuck in IsBeingSet
		// (every later set would be queued forever) or the object stuck applying a binding. Typed properties are new
		// API, so they start exception-safe.
		void SetValueTypedGuarded<[DynamicallyAccessedMembers(BindableProperty.ReturnTypeMembers)] T>(BindableProperty<T> property, BindablePropertyContext<T> context, T value, object box, SetValueFlags flags, SetterSpecificity specificity, SetterSpecificity originalSpecificity)
		{
			bool currentlyApplying = _applying;
			context.Attributes |= BindableContextAttributes.IsBeingSet;
			try
			{
				SetValueActual(property, context, value, box, currentlyApplying, flags, specificity, originalSpecificity);

				Queue<SetValueArgs> delayQueue = context.DelayedSetters;
				if (delayQueue != null)
				{
					while (delayQueue.Count > 0)
					{
						SetValueArgs s = delayQueue.Dequeue();
						if (s != null)
							SetValueActual(s.Property, s.Context, s.Value, s.CurrentlyApplying, s.Attributes, s.Specificity);
					}
				}
			}
			finally
			{
				_applying = currentlyApplying;
				context.DelayedSetters = null;
				context.Attributes &= ~BindableContextAttributes.IsBeingSet;
			}
		}

		// Typed mirror of SetValueActual for a write with no dynamic resource, no animation and not from the handler.
		void SetValueActual<[DynamicallyAccessedMembers(BindableProperty.ReturnTypeMembers)] T>(BindableProperty<T> property, BindablePropertyContext<T> context, T value, object box, bool currentlyApplying, SetValueFlags flags, SetterSpecificity specificity, SetterSpecificity originalSpecificity)
		{
			T original = context.TypedValues.GetValue();
			// Like object.Equals, honor reference identity before comparing values.
			// Capture it before removing a handler value can clear the original box.
			bool sameBox = typeof(T).IsValueType && context.IsSameBox(box);

			if (originalSpecificity == SetterSpecificity.FromHandler)
			{
				context.RemoveTypedValue(SetterSpecificity.FromHandler);
				originalSpecificity = context.TypedValues.GetSpecificity();
			}

			if (specificity < originalSpecificity)
			{
				context.SetHiddenTypedValue(specificity, value, box);
				return;
			}

			bool sameValue = sameBox || IsSameValue(property, value, original);
			if (!sameValue)
			{
				property.TypedPropertyChanging?.Invoke(this, original, value);
				NotifyPropertyChanging(property);
			}

			context.SetEffectiveTypedValue(specificity, value, box);
			context.Attributes &= ~BindableContextAttributes.IsDefaultValueCreated;

			// A PropertyChanging handler may have registered a dynamic resource: clear it as the object path does.
			if ((context.Attributes & BindableContextAttributes.IsDynamicResource) != 0
				&& (flags & SetValueFlags.ClearDynamicResource) != 0
				&& (specificity == SetterSpecificity.ManualValueSetter || (!currentlyApplying && specificity.IsBinding)))
				RemoveDynamicResource(property);

			if (!sameValue)
			{
				BindingBase binding = context.Bindings.GetValue();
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

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		static bool IsSameValue<T>(BindableProperty property, T value, T original)
		{
			// These layout structs expose value equality through operators but don't implement IEquatable<T>.
			// EqualityComparer<T>.Default would box them; the closed generic type checks fold away for other T.
			if (typeof(T) == typeof(Thickness))
				return Unsafe.As<T, Thickness>(ref value) == Unsafe.As<T, Thickness>(ref original);
			if (typeof(T) == typeof(GridLength))
				return Unsafe.As<T, GridLength>(ref value) == Unsafe.As<T, GridLength>(ref original);

			return typeof(T).IsValueType
				? EqualityComparer<T>.Default.Equals(value, original)
				: IsSameValue(property, (object)value, (object)original);
		}

		/// <summary>
		/// Unboxed storage for a <see cref="BindableProperty{T}"/>. The object view boxes on demand and caches the
		/// box of the effective value, so repeated legacy reads don't allocate.
		/// </summary>
		internal sealed class BindablePropertyContext<T> : BindablePropertyContext
		{
			public SetterSpecificityList<T> TypedValues;

			public BindablePropertyContext() : base(isTyped: true) { }

			// Keep the effective box inline; allocate storage for hidden boxes only when needed.
			object _boxedValue;
			Dictionary<SetterSpecificity, object> _hiddenBoxes;

			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			internal bool IsSameBox(object box) => box is not null && ReferenceEquals(box, _boxedValue);

			public void SetTypedValue(SetterSpecificity specificity, T value, object box)
			{
				if (typeof(T).IsValueType && TypedValues.Count != 0 && specificity < TypedValues.GetSpecificity())
					SetHiddenTypedValue(specificity, value, box);
				else
					SetEffectiveTypedValue(specificity, value, box);
			}

			public void SetHiddenTypedValue(SetterSpecificity specificity, T value, object box)
			{
				TypedValues.SetValue(specificity, value);
				if (typeof(T).IsValueType)
					SetHiddenBox(specificity, box);
			}

			// For a write already known to be at or above the effective specificity: skips the comparison.
			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			public void SetEffectiveTypedValue(SetterSpecificity specificity, T value, object box)
			{
				if (typeof(T).IsValueType)
				{
					if (_boxedValue is not null && TypedValues.Count != 0)
					{
						var previousSpecificity = TypedValues.GetSpecificity();
						if (specificity > previousSpecificity)
							SetHiddenBox(previousSpecificity, _boxedValue);
					}
					_boxedValue = box;
				}
				TypedValues.SetValue(specificity, value);
			}

			void SetHiddenBox(SetterSpecificity specificity, object box)
			{
				if (box is null)
					_hiddenBoxes?.Remove(specificity);
				else
					(_hiddenBoxes ??= new())[specificity] = box;
			}

			public void RemoveTypedValue(SetterSpecificity specificity)
			{
				bool effective = TypedValues.GetSpecificity() == specificity;
				TypedValues.Remove(specificity);
				if (!typeof(T).IsValueType)
					return;

				if (effective)
				{
					_boxedValue = null;
					if (TypedValues.Count != 0)
						_hiddenBoxes?.Remove(TypedValues.GetSpecificity(), out _boxedValue);
				}
				else
				{
					_hiddenBoxes?.Remove(specificity);
				}
			}

			static T Unbox(object value) => value is null ? default : (T)value;

			[MethodImpl(MethodImplOptions.AggressiveInlining)]
			internal static object Box(T value)
				=> typeof(T) == typeof(bool) ? BooleanBoxes.Box(Unsafe.As<T, bool>(ref value)) : value;

			private protected override int TypedValueCount => TypedValues.Count;
			private protected override SetterSpecificity TypedGetSpecificity() => TypedValues.GetSpecificity();
			private protected override SetterSpecificity TypedGetClearedSpecificity() => TypedValues.GetClearedSpecificity();

			private protected override object TypedGetValue()
			{
				if (!typeof(T).IsValueType)
					return TypedValues.GetValue();

				return _boxedValue ??= Box(TypedValues.GetValue());
			}

			private protected override object TypedGetValue(SetterSpecificity specificity)
			{
				if (TypedValues.Count != 0 && specificity == TypedValues.GetSpecificity())
					return TypedGetValue();
				if (_hiddenBoxes is not null && _hiddenBoxes.TryGetValue(specificity, out var box))
					return box;
				return TypedValues.GetValue(specificity);
			}

			private protected override object TypedGetClearedValue()
			{
				if (TypedValues.Count >= 2 && _hiddenBoxes is not null
					&& _hiddenBoxes.TryGetValue(TypedValues.GetClearedSpecificity(), out var box))
					return box;
				return TypedValues.GetClearedValue();
			}

			// Removing a lower or absent specificity leaves the effective entry (and its box) unchanged.
			private protected override object TypedGetClearedValue(SetterSpecificity specificity)
				=> TypedValues.Count == 0 || specificity == TypedValues.GetSpecificity()
					? TypedGetClearedValue()
					: TypedGetValue();

			private protected override KeyValuePair<SetterSpecificity, object> TypedGetSpecificityAndValue()
			{
				var specificity = TypedValues.GetSpecificity();
				return new KeyValuePair<SetterSpecificity, object>(specificity, TypedGetValue());
			}

			private protected override void TypedSetValue(SetterSpecificity specificity, object value) => SetTypedValue(specificity, Unbox(value), value);

			private protected override void TypedRemove(SetterSpecificity specificity) => RemoveTypedValue(specificity);
		}
	}
}
