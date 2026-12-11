#nullable disable
using System;
using System.ComponentModel;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Xaml;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// A condition that is satisfied when a property has a specified value.
	/// </summary>
	public sealed class PropertyCondition : Condition
	{
		readonly BindableProperty _stateProperty;

		BindableProperty _property;
		object _triggerValue;

		/// <summary>
		/// Initializes a new instance of the <see cref="PropertyCondition"/> class.
		/// </summary>
		public PropertyCondition()
		{
			_stateProperty = BindableProperty<bool>.CreateCompatible("State", typeof(PropertyCondition), false, propertyChanged: OnStatePropertyChanged);
		}

		/// <summary>
		/// Gets or sets the bindable property whose value is evaluated for this condition.
		/// </summary>
		public BindableProperty Property
		{
			get { return _property; }
			set
			{
				if (_property == value)
					return;
				if (IsSealed)
					throw new InvalidOperationException("Cannot change Property once the Trigger has been applied.");
				_property = value;

				if (_property != null)
					Value = ConvertValue(Value);
			}
		}

		/// <summary>
		/// Gets or sets the value that satisfies this condition when matched by the property.
		/// </summary>
		public object Value
		{
			get { return _triggerValue; }
			set
			{
				if (_triggerValue == value)
					return;
				if (IsSealed)
					throw new InvalidOperationException("Cannot change Value once the Trigger has been applied.");

				if (_property != null)
					value = ConvertValue(value);
				_triggerValue = value;
			}
		}

		internal override bool GetState(BindableObject bindable)
		{
			return bindable.GetValue((BindableProperty<bool>)_stateProperty);
		}

		static IValueConverterProvider s_valueConverter = DependencyService.Get<IValueConverterProvider>();

		// Values that already have the property's type, such as those converted at build time by the XAML source generator,
		// are kept. Others, typically strings, are converted with the converter of the property type: a [TypeConverter] on
		// the CLR property is only applied at build time, finding it here would need the declaring type's members.
		object ConvertValue(object value)
		{
			if (value is null || s_valueConverter is null || _property.ReturnType.IsInstanceOfType(value))
				return value;
			return s_valueConverter.Convert(value, _property.ReturnType, null, null);
		}

		internal override void SetUp(BindableObject bindable)
		{
			object newvalue = bindable.GetValue(Property);
			bool newState = (newvalue == Value) || (newvalue != null && newvalue.Equals(Value));
			bindable.SetValue((BindableProperty<bool>)_stateProperty, newState);
			bindable.PropertyChanged += OnAttachedObjectPropertyChanged;
		}

		internal override void TearDown(BindableObject bindable)
		{
			bindable.ClearValue(_stateProperty);
			bindable.PropertyChanged -= OnAttachedObjectPropertyChanged;
		}

		void OnAttachedObjectPropertyChanged(object sender, PropertyChangedEventArgs e)
		{
			var bindable = (BindableObject)sender;
			var oldState = bindable.GetValue((BindableProperty<bool>)_stateProperty);

			if (Property == null)
				return;
			if (e.PropertyName != Property.PropertyName)
				return;
			object newvalue = bindable.GetValue(Property);
			bool newstate = (newvalue == Value) || (newvalue != null && newvalue.Equals(Value));
			if (oldState != newstate)
				bindable.SetValue((BindableProperty<bool>)_stateProperty, newstate);
		}

		void OnStatePropertyChanged(BindableObject bindable, bool oldValue, bool newValue)
		{
			if (oldValue == newValue)
				return;

			ConditionChanged?.Invoke(bindable, oldValue, newValue);
		}
	}
}