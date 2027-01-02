#nullable disable
using System;
using System.Diagnostics;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// Represents a control that allows a user to incrementally adjust a numeric value by tapping plus or minus buttons.
	/// </summary>
	/// <remarks>
	/// The <see cref="Stepper"/> provides buttons to increase or decrease a numeric value by a fixed <see cref="Increment"/>.
	/// The value is constrained between <see cref="Minimum"/> and <see cref="Maximum"/>.
	/// </remarks>
	[DebuggerDisplay("{GetDebuggerDisplay(), nq}")]
	[ElementHandler<StepperHandler>]
	public partial class Stepper : View, IElementConfiguration<Stepper>, IStepper
	{
		// Stores the value that was requested by the user, before clamping
		double _requestedValue = 0d;
		// Tracks if the user explicitly set Value (vs it being set by recoercion)
		bool _userSetValue = false;
		bool _isRecoercing = false;

		/// <summary>Bindable property for <see cref="Maximum"/>. This is a bindable property.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty MaximumProperty = BindableProperty<double>.CreateCompatible(nameof(Maximum), typeof(Stepper), 100.0,
			validateValue: (bindable, value) => value >= ((Stepper)bindable).Minimum,
			propertyChanged: (bindable, oldValue, newValue) =>
			{
				var stepper = (Stepper)bindable;
				stepper.RecoerceValue();
			});

		/// <summary>Bindable property for <see cref="Minimum"/>. This is a bindable property.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty MinimumProperty = BindableProperty<double>.CreateCompatible(nameof(Minimum), typeof(Stepper), 0.0,
			validateValue: (bindable, value) => value <= ((Stepper)bindable).Maximum,
			propertyChanged: (bindable, oldValue, newValue) =>
			{
				var stepper = (Stepper)bindable;
				stepper.RecoerceValue();
			});

		/// <summary>Bindable property for <see cref="Value"/>. This is a bindable property.</summary>
		[BindableProperty<double>(DefaultBindingMode = BindingMode.TwoWay)]
		public static readonly BindableProperty ValueProperty = BindableProperty<double>.CreateCompatible(nameof(Value), typeof(Stepper), 0.0, BindingMode.TwoWay,
			coerceValue: (bindable, value) =>
			{
				var stepper = (Stepper)bindable;
				var original = value;
				// Only store the requested value if the user is setting it (not during recoercion)
				if (!stepper._isRecoercing && !(stepper.IsApplyingBindingWriteback(ValueProperty) && original == stepper.Value))
				{
					stepper._requestedValue = original;
					stepper._userSetValue = true;
				}
				var coerced = Math.Round(original, stepper.digits).Clamp(stepper.Minimum, stepper.Maximum);
				return coerced == original ? value : coerced;
			},
			propertyChanged: (bindable, oldValue, newValue) =>
			{
				var stepper = (Stepper)bindable;
				stepper.ValueChanged?.Invoke(stepper, new ValueChangedEventArgs(oldValue, newValue));
			});

		private protected override object CoerceValueForClear(BindableProperty property, object value)
		{
			if (property != ValueProperty)
				return base.CoerceValueForClear(property, value);

			var original = (double)value;
			var coerced = original.Clamp(Minimum, Maximum);
			return coerced == original ? value : (object)coerced;
		}

		private protected override object CoerceValueForSet(BindableProperty property, object value, SetterSpecificity specificity)
			=> property == ValueProperty && !CanSetEffectiveValue(property, specificity)
				? ClampValue(value)
				: base.CoerceValueForSet(property, value, specificity);

		private protected override object GetValueForMaskedSet(BindableProperty property, object requestedValue, object coercedValue)
		{
			if (property != ValueProperty)
				return base.GetValueForMaskedSet(property, requestedValue, coercedValue);

			// Round now, but clamp only when this setter becomes effective.
			var original = (double)requestedValue;
			var rounded = Math.Round(original, digits);
			if (rounded == original)
				return requestedValue;

			return rounded == (double)coercedValue ? coercedValue : (object)rounded;
		}

		private protected override bool PreserveHandlerValueForMaskedBinding(BindableProperty property)
			=> property == ValueProperty;

		object ClampValue(object value)
		{
			var original = (double)value;
			var coerced = Math.Round(original, digits).Clamp(Minimum, Maximum);
			return coerced == original ? value : (object)coerced;
		}

		void RecoerceValue()
		{
			_isRecoercing = true;
			try
			{
				var specificity = GetContext(ValueProperty)?.Values.GetSpecificity() ?? SetterSpecificity.DefaultValue;
				if (specificity == SetterSpecificity.DefaultValue)
					specificity = SetterSpecificity.FromHandler;

				// If the user explicitly set Value, try to restore the requested value within the new range
				if (_userSetValue)
					SetValue(ValueProperty, _requestedValue, specificity);
				else
					SetValue(ValueProperty, Value.Clamp(Minimum, Maximum), specificity);
			}
			finally
			{
				_isRecoercing = false;
			}
		}

		int digits = 4;
		//'-log10(increment) + 4' as rounding digits gives us 4 significant decimal digits after the most significant one.
		//If your increment uses more than 4 significant digits, you're holding it wrong.
		/// <summary>Bindable property for <see cref="Increment"/>. This is a bindable property.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty IncrementProperty = BindableProperty<double>.CreateCompatible(nameof(Increment), typeof(Stepper), 1.0,
			propertyChanged: (b, o, n) => { ((Stepper)b).digits = (int)(-Math.Log10(n) + 4).Clamp(1, 15); });

		PlatformConfigurationRegistry<Stepper> _platformConfigurationRegistry;

		/// <summary>
		/// Initializes a new instance of the <see cref="Stepper"/> class with default minimum (0), maximum (100), and increment (1) values.
		/// </summary>
		public Stepper()
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="Stepper"/> class with specified minimum, maximum, value, and increment.
		/// </summary>
		/// <param name="min">The minimum value.</param>
		/// <param name="max">The maximum value.</param>
		/// <param name="val">The initial value, clamped between <paramref name="min"/> and <paramref name="max"/>.</param>
		/// <param name="increment">The amount to increment or decrement the value by with each button press.</param>
		/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="min"/> is greater than or equal to <paramref name="max"/>.</exception>
		public Stepper(double min, double max, double val, double increment) : this()
		{
			if (min >= max)
				throw new ArgumentOutOfRangeException(nameof(min));
			if (max > Minimum)
			{
				Maximum = max;
				Minimum = min;
			}
			else
			{
				Minimum = min;
				Maximum = max;
			}

			Increment = increment;
			Value = val.Clamp(min, max);
		}

		/// <summary>
		/// Gets or sets the amount by which the stepper value changes with each button press.
		/// This is a bindable property.
		/// </summary>
		/// <value>The increment value. The default is 1.</value>
		public double Increment
		{
			get => GetValue((BindableProperty<double>)IncrementProperty);
			set => SetValue((BindableProperty<double>)IncrementProperty, value);
		}

		/// <summary>
		/// Gets or sets the maximum value of the stepper.
		/// This is a bindable property.
		/// </summary>
		/// <value>The maximum value. The default is 100.</value>
		/// <remarks>Changing this value will automatically clamp the <see cref="Value"/> to be within the new range.</remarks>
		public double Maximum
		{
			get => GetValue((BindableProperty<double>)MaximumProperty);
			set => SetValue((BindableProperty<double>)MaximumProperty, value);
		}

		/// <summary>
		/// Gets or sets the minimum value of the stepper.
		/// This is a bindable property.
		/// </summary>
		/// <value>The minimum value. The default is 0.</value>
		/// <remarks>Changing this value will automatically clamp the <see cref="Value"/> to be within the new range.</remarks>
		public double Minimum
		{
			get => GetValue((BindableProperty<double>)MinimumProperty);
			set => SetValue((BindableProperty<double>)MinimumProperty, value);
		}

		/// <summary>
		/// Gets or sets the current value of the stepper.
		/// This is a bindable property.
		/// </summary>
		/// <value>The current value, clamped between <see cref="Minimum"/> and <see cref="Maximum"/>. The default is 0.</value>
		public double Value
		{
			get => GetValue((BindableProperty<double>)ValueProperty);
			set => SetValue((BindableProperty<double>)ValueProperty, value);
		}

		double IRange.Value
		{
			get => Value;
			set
			{
				var context = GetContext(ValueProperty);
				var specificity = context?.Values.GetSpecificity();
				var binding = context?.Bindings.GetValue();
				// Keep TwoWay write-back and unbound resource selections above ordinary style writes.
				var useLocalValue = (specificity is { IsHandler: false } current && current >= SetterSpecificity.ManualValueSetter)
					|| binding?.GetRealizedMode(ValueProperty) == BindingMode.TwoWay
					|| (binding == null && HasDynamicResourceRegistration(ValueProperty));
				SetValue(ValueProperty, value, useLocalValue ? SetterSpecificity.ManualValueSetter : SetterSpecificity.FromHandler);
			}
		}

		/// <summary>
		/// Occurs when the <see cref="Value"/> property changes.
		/// </summary>
		public event EventHandler<ValueChangedEventArgs> ValueChanged;

		/// <inheritdoc/>
		public IPlatformElementConfiguration<T, Stepper> On<T>() where T : IConfigPlatform => (_platformConfigurationRegistry ??= new PlatformConfigurationRegistry<Stepper>(this)).On<T>();

		double IStepper.Interval => Increment;

		private protected override string GetDebuggerDisplay()
		{
			return $"{base.GetDebuggerDisplay()}, Value = {Value}";
		}
	}
}