#nullable disable
using System;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Xaml;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// A condition that is satisfied when a binding evaluates to a specified value.
	/// </summary>
	public sealed class BindingCondition : Condition
	{
		readonly BindableProperty _boundProperty;
		readonly BindableProperty _stateProperty;
		BindableProperty _valueProperty;

		BindingBase _binding;
		object _triggerValue;

		/// <summary>
		/// Initializes a new instance of the <see cref="BindingCondition"/> class.
		/// </summary>
		public BindingCondition()
		{
			_boundProperty = BindableProperty.CreateAttached("Bound", typeof(object), typeof(BindingCondition), null, propertyChanged: OnBoundPropertyChanged);
			_stateProperty = BindableProperty<bool>.CreateCompatible("State", typeof(BindingCondition), false, propertyChanged: OnStatePropertyChanged);
		}

		/// <summary>
		/// Gets or sets the binding whose value is evaluated for this condition.
		/// </summary>
		public BindingBase Binding
		{
			get { return _binding; }
			set
			{
				if (_binding == value)
					return;
				if (IsSealed)
					throw new InvalidOperationException("Cannot change Binding once the Condition has been applied.");
				_binding = value;
			}
		}

		/// <summary>
		/// Gets or sets the value that satisfies this condition when matched by the binding.
		/// </summary>
		public object Value
		{
			get { return _triggerValue; }
			set
			{
				if (_triggerValue == value)
					return;
				if (IsSealed)
					throw new InvalidOperationException("Cannot change Value once the Condition has been applied.");
				_triggerValue = value;

				// A binding as Value is evaluated against each target, so it needs a per-target property (#12305).
				_valueProperty = value is BindingBase
					? _valueProperty ?? BindableProperty.CreateAttached(nameof(Value), typeof(object), typeof(BindingCondition), null, propertyChanged: OnValuePropertyChanged)
					: null;
			}
		}

		internal override bool GetState(BindableObject bindable)
		{
			return bindable.GetValue((BindableProperty<bool>)_stateProperty);
		}

		internal override void SetUp(BindableObject bindable)
		{
			if (Binding != null)
				bindable.SetBinding(_boundProperty, Binding.Clone());
			if (_valueProperty != null)
				bindable.SetBinding(_valueProperty, ((BindingBase)Value).Clone());

			// Applying the binding doesn't raise a property change when the bound value equals the
			// default value of _boundProperty (null), so evaluate the initial state explicitly (#6847).
			bindable.SetValue((BindableProperty<bool>)_stateProperty, EqualsToValue(bindable, bindable.GetValue(_boundProperty)));
		}

		internal override void TearDown(BindableObject bindable)
		{
			bindable.ClearValue(_stateProperty);
			bindable.RemoveBinding(_boundProperty);
			if (_valueProperty != null)
			{
				bindable.RemoveBinding(_valueProperty);
				bindable.ClearValue(_valueProperty, SetterSpecificity.FromBinding);
			}
			bindable.ClearValue(_boundProperty, SetterSpecificity.FromBinding);
		}

		static IValueConverterProvider s_valueConverter = DependencyService.Get<IValueConverterProvider>();

		bool EqualsToValue(BindableObject bindable, object other)
		{
			var value = _valueProperty != null ? bindable.GetValue(_valueProperty) : Value;
			if ((other == value) || (other != null && other.Equals(value)))
				return true;

			object converted = null;
			if (s_valueConverter != null)
				converted = s_valueConverter.Convert(value, other != null ? other.GetType() : typeof(object), null, null);
			else
				return false;

			return (other == converted) || (other != null && other.Equals(converted));
		}

		void OnBoundPropertyChanged(BindableObject bindable, object oldValue, object newValue)
		{
			// Not set up yet (the initial state is evaluated in SetUp), or already torn down.
			if (!bindable.IsSet(_stateProperty))
				return;

			// Always forward the state, even if it matches the current value: when this runs reentrantly
			// while _stateProperty is being set (e.g. from an EnterAction), earlier state writes may
			// already be queued, and skipping this one would let a stale queued value win.
			// SetValue is a no-op (no ConditionChanged) when the value doesn't actually change.
			bindable.SetValue((BindableProperty<bool>)_stateProperty, EqualsToValue(bindable, newValue));
		}

		void OnValuePropertyChanged(BindableObject bindable, object oldValue, object newValue)
		{
			// Not set up yet (the initial state is evaluated in SetUp), or already torn down.
			if (!bindable.IsSet(_stateProperty))
				return;
			bindable.SetValue((BindableProperty<bool>)_stateProperty, EqualsToValue(bindable, bindable.GetValue(_boundProperty)));
		}

		void OnStatePropertyChanged(BindableObject bindable, bool oldValue, bool newValue)
		{
			if (oldValue == newValue)
				return;

			ConditionChanged?.Invoke(bindable, oldValue, newValue);
		}
	}
}