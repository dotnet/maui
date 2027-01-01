using System;
using System.ComponentModel;

using Microsoft.Maui.Controls.Internals;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{

	public class StepperUnitTests : BaseTestFixture
	{
		[Fact]
		public void TestConstructor()
		{
			var stepper = new Stepper(120, 200, 150, 2);

			Assert.Equal(120, stepper.Minimum);
			Assert.Equal(200, stepper.Maximum);
			Assert.Equal(150, stepper.Value);
			Assert.Equal(2, stepper.Increment);
		}

		// Confirms ValueProperty's coerceValue reuses the original boxed value instead of reboxing
		// when the value is already rounded/in range, and still reboxes when it isn't.
		[Fact]
		public void ValueCoerceValueReusesBoxWhenAlreadyRoundedAndInRange()
		{
			var stepper = new Stepper(); // Minimum = 0, Maximum = 100
			object boxedValue = 50d;

			var result = Stepper.ValueProperty.CoerceValue(stepper, boxedValue);

			Assert.Same(boxedValue, result);
			Assert.Equal(50d, (double)result);
		}

		[Fact]
		public void ValueCoerceValueReboxesWhenRounded()
		{
			var stepper = new Stepper(); // Minimum = 0, Maximum = 100, rounds to 4 digits
			object boxedValue = 1.23456d;

			var result = Stepper.ValueProperty.CoerceValue(stepper, boxedValue);

			Assert.NotSame(boxedValue, result);
			Assert.Equal(1.2346d, (double)result);
		}

		[Fact]
		public void ValueCoerceValueReboxesWhenOutOfRange()
		{
			var stepper = new Stepper(); // Minimum = 0, Maximum = 100
			object boxedValue = 200d;

			var result = Stepper.ValueProperty.CoerceValue(stepper, boxedValue);

			Assert.NotSame(boxedValue, result);
			Assert.Equal(100d, (double)result);
		}

		[Fact]
		public void TestInvalidConstructor()
		{
			Assert.Throws<ArgumentOutOfRangeException>(() => new Stepper(100, 0, 50, 1));
		}

		[Fact]
		public void TestInvalidMaxValue()
		{
			Stepper stepper = new Stepper();
			stepper.Maximum = stepper.Minimum - 1;
			Assert.NotEqual(stepper.Minimum, stepper.Maximum);
		}

		[Fact]
		public void TestInvalidMinValue()
		{
			Stepper stepper = new Stepper();
			stepper.Minimum = stepper.Maximum + 1;
			Assert.NotEqual(stepper.Minimum, stepper.Maximum);
		}

		[Fact]
		public void TestValidMaxValue()
		{
			Stepper stepper = new Stepper();
			stepper.Maximum = 2000;
			Assert.Equal(2000, stepper.Maximum);
		}

		[Fact]
		public void TestValidMinValue()
		{
			Stepper stepper = new Stepper();

			stepper.Maximum = 2000;
			stepper.Minimum = 200;

			Assert.Equal(200, stepper.Minimum);
		}

		[Fact]
		public void TestConstructorClampValue()
		{
			Stepper stepper = new Stepper(0, 100, 2000, 1);

			Assert.Equal(100, stepper.Value);

			stepper = new Stepper(0, 100, -200, 1);

			Assert.Equal(0, stepper.Value);
		}

		[Fact]
		public void TestMinClampValue()
		{
			Stepper stepper = new Stepper();

			bool minThrown = false;
			bool valThrown = false;

			stepper.PropertyChanged += (sender, e) =>
			{
				switch (e.PropertyName)
				{
					case "Minimum":
						minThrown = true;
						break;
					case "Value":
						valThrown = true;
						break;
				}
			};

			stepper.Minimum = 10;

			Assert.Equal(10, stepper.Minimum);
			Assert.Equal(10, stepper.Value);
			Assert.True(minThrown);
			Assert.True(valThrown);
		}

		[Fact]
		public void TestMaxClampValue()
		{
			Stepper stepper = new Stepper();

			stepper.Value = 50;

			bool maxThrown = false;
			bool valThrown = false;

			stepper.PropertyChanged += (sender, e) =>
			{
				switch (e.PropertyName)
				{
					case "Maximum":
						maxThrown = true;
						break;
					case "Value":
						valThrown = true;
						break;
				}
			};

			stepper.Maximum = 25;

			Assert.Equal(25, stepper.Maximum);
			Assert.Equal(25, stepper.Value);
			Assert.True(maxThrown);
			Assert.True(valThrown);
		}

		[Fact]
		public void TestValueChangedEvent()
		{
			var stepper = new Stepper();

			bool fired = false;
			stepper.ValueChanged += (sender, arg) => fired = true;

			stepper.Value = 50;

			Assert.True(fired);
		}

		[Theory]
		[InlineData(100.0, 0.5)]
		[InlineData(10.0, 25.0)]
		[InlineData(0, 39.5)]
		public void StepperValueChangedEventArgs(double initialValue, double finalValue)
		{
			var stepper = new Stepper
			{
				Maximum = 100,
				Minimum = 0,
				Increment = 0.5,
				Value = initialValue
			};

			Stepper stepperFromSender = null;
			var oldValue = 0.0;
			var newValue = 0.0;

			stepper.ValueChanged += (s, e) =>
			{
				stepperFromSender = (Stepper)s;
				oldValue = e.OldValue;
				newValue = e.NewValue;
			};

			stepper.Value = finalValue;

			Assert.Equal(stepper, stepperFromSender);
			Assert.Equal(initialValue, oldValue);
			Assert.Equal(finalValue, newValue);
		}

		[Theory]
		[InlineData(10)]
		public void TestReturnToZero(int steps)
		{
			var stepper = new Stepper(0, 10, 0, 0.5);

			for (int i = steps; i < steps; i++)
				stepper.Value += stepper.Increment;

			for (int i = steps; i < steps; i--)
				stepper.Value += stepper.Increment;

			Assert.Equal(0.0, stepper.Value);
		}

		[Theory]
		[InlineData(100, .5, 0, 100)]
		[InlineData(100, .3, 0, 100)]
		[InlineData(100, .03, 0, 100)]
		[InlineData(100, .003, 0, 100)]
		[InlineData(100, .0003, 0, 100)]
		[InlineData(100, .0000003, 0, 100)]
		[InlineData(100, .0000000003, 0, 100)]
		[InlineData(100, .0000000000003, 0, 100)]
		[InlineData(100, .5, -10000, 10000)]
		[InlineData(100, .3, -10000, 10000)]
		[InlineData(100, .03, -10000, 10000)]
		[InlineData(100, .003, -10000, 10000)]
		[InlineData(100, .0003, -10000, 10000)]
		[InlineData(100, .0000003, -10000, 10000)]
		[InlineData(100, .0000000003, -10000, 10000)]
		[InlineData(100, .0000000000003, -10000, 10000)]
		[InlineData(100, .00003456, -10000, 10000)] //we support 4 significant digits for the increment. no less, no more
													//https://github.com/xamarin/Microsoft.Maui.Controls/issues/5168
		public void SmallIncrements(int steps, double increment, double min, double max)
		{
			var stepper = new Stepper(min, max, 0, increment);
			int digits = Math.Max(1, Math.Min(15, (int)(-Math.Log10((double)increment) + 4))); //logic copied from the Stepper code

			Assert.Equal(0.0, stepper.Value);

			for (var i = 0; i < steps; i++)
				stepper.Value += stepper.Increment;

			Assert.Equal(Math.Round(stepper.Increment * steps, digits), stepper.Value);

			for (var i = 0; i < steps; i++)
				stepper.Value -= stepper.Increment;

			Assert.Equal(0.0, stepper.Value);
		}

		[Fact]
		//https://github.com/xamarin/Microsoft.Maui.Controls/issues/10032
		public void InitialValue()
		{
			var increment = .1;
			var stepper = new Stepper(0, 10, 4.99, increment);

			Assert.Equal(4.99, stepper.Value);

			stepper.Value += stepper.Increment;
			Assert.Equal(5.09, stepper.Value);
			stepper.Value += stepper.Increment;
			Assert.Equal(5.19, stepper.Value);
			stepper.Value += stepper.Increment;
			Assert.Equal(5.29, stepper.Value);
			stepper.Value += stepper.Increment;
			Assert.Equal(5.39, stepper.Value);
		}

		// Tests for setting Min, Max, Value in all 6 possible orders
		// Order: Min, Max, Value
		[Theory]
		[InlineData(10, 100, 50)]
		[InlineData(0, 50, 25)]
		[InlineData(-100, 100, 0)]
		[InlineData(50, 150, 100)]
		public void SetProperties_MinMaxValue_Order(double min, double max, double value)
		{
			var stepper = new Stepper();
			stepper.Minimum = min;
			stepper.Maximum = max;
			stepper.Value = value;

			Assert.Equal(min, stepper.Minimum);
			Assert.Equal(max, stepper.Maximum);
			Assert.Equal(value, stepper.Value);
		}

		// Order: Min, Value, Max
		[Theory]
		[InlineData(10, 200, 50)]
		[InlineData(0, 50, 25)]
		[InlineData(-100, 100, 0)]
		[InlineData(50, 150, 100)]
		public void SetProperties_MinValueMax_Order(double min, double max, double value)
		{
			var stepper = new Stepper();
			stepper.Minimum = min;
			stepper.Value = value;
			stepper.Maximum = max;

			Assert.Equal(min, stepper.Minimum);
			Assert.Equal(max, stepper.Maximum);
			Assert.Equal(value, stepper.Value);
		}

		// Order: Max, Min, Value
		[Theory]
		[InlineData(10, 200, 50)]
		[InlineData(0, 50, 25)]
		[InlineData(-100, 100, 0)]
		[InlineData(50, 150, 100)]
		public void SetProperties_MaxMinValue_Order(double min, double max, double value)
		{
			var stepper = new Stepper();
			stepper.Maximum = max;
			stepper.Minimum = min;
			stepper.Value = value;

			Assert.Equal(min, stepper.Minimum);
			Assert.Equal(max, stepper.Maximum);
			Assert.Equal(value, stepper.Value);
		}

		// Order: Max, Value, Min
		[Theory]
		[InlineData(10, 200, 50)]
		[InlineData(0, 50, 25)]
		[InlineData(-100, 100, 0)]
		[InlineData(50, 150, 100)]
		public void SetProperties_MaxValueMin_Order(double min, double max, double value)
		{
			var stepper = new Stepper();
			stepper.Maximum = max;
			stepper.Value = value;
			stepper.Minimum = min;

			Assert.Equal(min, stepper.Minimum);
			Assert.Equal(max, stepper.Maximum);
			Assert.Equal(value, stepper.Value);
		}

		// Order: Value, Min, Max
		[Theory]
		[InlineData(10, 200, 50)]
		[InlineData(0, 50, 25)]
		[InlineData(-100, 100, 0)]
		[InlineData(50, 150, 100)]
		public void SetProperties_ValueMinMax_Order(double min, double max, double value)
		{
			var stepper = new Stepper();
			stepper.Value = value;
			stepper.Minimum = min;
			stepper.Maximum = max;

			Assert.Equal(min, stepper.Minimum);
			Assert.Equal(max, stepper.Maximum);
			Assert.Equal(value, stepper.Value);
		}

		// Order: Value, Max, Min
		[Theory]
		[InlineData(10, 200, 50)]
		[InlineData(0, 50, 25)]
		[InlineData(-100, 100, 0)]
		[InlineData(50, 150, 100)]
		public void SetProperties_ValueMaxMin_Order(double min, double max, double value)
		{
			var stepper = new Stepper();
			stepper.Value = value;
			stepper.Maximum = max;
			stepper.Minimum = min;

			Assert.Equal(min, stepper.Minimum);
			Assert.Equal(max, stepper.Maximum);
			Assert.Equal(value, stepper.Value);
		}

		// Tests that _requestedValue is preserved across multiple recoercions
		[Fact]
		public void RequestedValuePreservedAcrossMultipleRangeChanges()
		{
			var stepper = new Stepper();
			stepper.Value = 50;
			stepper.Minimum = -10;
			stepper.Maximum = -1; // Value clamped to -1

			Assert.Equal(-1, stepper.Value);

			stepper.Maximum = -2; // Value should still be clamped, not corrupted

			Assert.Equal(-2, stepper.Value);

			stepper.Maximum = 100; // Now the original requested value (50) should be restored

			Assert.Equal(50, stepper.Value);
		}

		[Fact]
		public void RequestedValuePreservedWhenMinimumChangesMultipleTimes()
		{
			var stepper = new Stepper();
			stepper.Value = 5;
			stepper.Maximum = 100;
			stepper.Minimum = 10; // Value clamped to 10

			Assert.Equal(10, stepper.Value);

			stepper.Minimum = 20; // Value clamped to 20

			Assert.Equal(20, stepper.Value);

			stepper.Minimum = 0; // Original requested value (5) should be restored

			Assert.Equal(5, stepper.Value);
		}

		[Fact]
		public void TwoWayBoundValueIsRestoredWhenMaximumIncreases()
		{
			var source = new Slider
			{
				Maximum = 500,
				Value = 150
			};
			var stepper = new Stepper();
			stepper.SetBinding(Stepper.ValueProperty, new Binding(nameof(Slider.Value), source: source));

			Assert.Equal(100, source.Value);
			Assert.Equal(100, stepper.Value);

			stepper.Maximum = 500;

			Assert.Equal(150, source.Value);
			Assert.Equal(150, stepper.Value);
		}

		[Fact]
		public void MaximumIncreasePreservesReplacementBindingContextValue()
		{
			var source = new ValueBindingSource(150, 100);
			var replacement = new ValueBindingSource(100, 100);
			var stepper = new Stepper { BindingContext = source };
			source.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(ValueBindingSource.Value) && source.Value == 100)
					stepper.BindingContext = replacement;
			};

			stepper.SetBinding(Stepper.ValueProperty, new Binding(nameof(ValueBindingSource.Value)));

			Assert.Equal(100, source.Value);
			Assert.Same(replacement, stepper.BindingContext);
			Assert.Equal(100, stepper.Value);

			stepper.Maximum = 500;

			Assert.Equal(100, replacement.Value);
			Assert.Equal(100, stepper.Value);
		}

		[Theory]
		[InlineData(false, false, 150)]
		[InlineData(false, true, 100)]
		[InlineData(true, false, 150)]
		[InlineData(true, true, 100)]
		public void MaximumIncreaseDistinguishesNestedBindingEchoFromReplacement(bool compiled, bool replaceSource, double expected)
		{
			var source = new ValueBindingSource(150, 100);
			var replacement = new ValueBindingSource(100, 100);
			var viewModel = new ValueBindingSource(0, 0) { SelectedItem = source };
			var stepper = new Stepper { BindingContext = viewModel };
			source.PropertyChanged += (_, args) =>
			{
				if (replaceSource && args.PropertyName == nameof(ValueBindingSource.Value) && source.Value == 100)
					viewModel.SelectedItem = replacement;
			};

			BindingBase binding = compiled
				? new TypedBinding<ValueBindingSource, double>(
					static vm => (vm.SelectedItem.Value, true),
					static (vm, value) => vm.SelectedItem.Value = value,
					new[]
					{
						Tuple.Create<Func<ValueBindingSource, object>, string>(static vm => vm, nameof(ValueBindingSource.SelectedItem)),
						Tuple.Create<Func<ValueBindingSource, object>, string>(static vm => vm.SelectedItem, nameof(ValueBindingSource.Value))
					})
				: new Binding("SelectedItem.Value");
			stepper.SetBinding(Stepper.ValueProperty, binding);

			Assert.Equal(100, source.Value);
			Assert.Same(replaceSource ? replacement : source, viewModel.SelectedItem);
			Assert.Equal(100, stepper.Value);

			stepper.Maximum = 500;

			Assert.Equal(expected, viewModel.SelectedItem.Value);
			Assert.Equal(expected, stepper.Value);
		}

		[Fact]
		public void OneWayBindingRefreshRecordsBoundaryAsRequestedValue()
		{
			var source = new ValueBindingSource(150, 100);
			var stepper = new Stepper
			{
				BindingContext = source
			};
			stepper.SetBinding(Stepper.ValueProperty, new Binding(nameof(ValueBindingSource.Value), mode: BindingMode.OneWay));

			Assert.Equal(100, stepper.Value);

			source.SetValueWithoutNotification(100);
			stepper.RefreshBindingFromContext(Stepper.ValueProperty);
			stepper.Maximum = 500;

			Assert.Equal(100, stepper.Value);
		}

		[Fact]
		public void ValueChangeDuringAnotherPropertyWritebackRecordsBoundaryAsRequestedValue()
		{
			var source = new ValueBindingSource(150, 100);
			var stepper = new Stepper
			{
				BindingContext = source
			};
			stepper.SetBinding(Stepper.ValueProperty, new Binding(nameof(ValueBindingSource.Value), mode: BindingMode.OneWay));
			stepper.SetBinding(Stepper.IsEnabledProperty, new Binding(nameof(ValueBindingSource.IsEnabled), mode: BindingMode.TwoWay));

			stepper.IsEnabled = false;
			stepper.Maximum = 500;

			Assert.Equal(100, source.Value);
			Assert.Equal(100, stepper.Value);
		}

		[Fact]
		public void ValueClampedWhenOnlyRangeChanges()
		{
			var stepper = new Stepper(); // Value defaults to 0
			stepper.Minimum = 10; // Value should clamp to 10

			Assert.Equal(10, stepper.Value);

			stepper.Minimum = 5; // Value stays at 10 because 10 is within [5, 100]

			Assert.Equal(10, stepper.Value);

			stepper.Minimum = 15; // Value clamps to 15

			Assert.Equal(15, stepper.Value);
		}

		[Fact]
		// https://github.com/dotnet/maui/issues/28330
		public void StepperAllowsMinimumEqualToMaximum()
		{
			// This tests the edge case where Minimum == Maximum
			// The stepper should accept this configuration and value should be clamped
			var stepper = new Stepper
			{
				Minimum = 1,
				Maximum = 1,
				Value = 1
			};

			Assert.Equal(1, stepper.Minimum);
			Assert.Equal(1, stepper.Maximum);
			Assert.Equal(1, stepper.Value);

			// Attempting to increment beyond max should not change value
			stepper.Value += stepper.Increment;
			Assert.Equal(1, stepper.Value);

			// Attempting to decrement below min should not change value
			stepper.Value -= stepper.Increment;
			Assert.Equal(1, stepper.Value);
		}

		sealed class ValueBindingSource : BindableObject
		{
			readonly double _valueWhenDisabled;
			bool _isEnabled = true;
			double _value;
			ValueBindingSource _selectedItem;

			public ValueBindingSource(double value, double valueWhenDisabled)
			{
				_value = value;
				_valueWhenDisabled = valueWhenDisabled;
			}

			public ValueBindingSource SelectedItem
			{
				get => _selectedItem;
				set
				{
					_selectedItem = value;
					OnPropertyChanged();
				}
			}

			public bool IsEnabled
			{
				get => _isEnabled;
				set
				{
					if (_isEnabled == value)
						return;

					_isEnabled = value;
					Value = _valueWhenDisabled;
					OnPropertyChanged();
				}
			}

			public double Value
			{
				get => _value;
				set
				{
					if (_value == value)
						return;

					_value = value;
					OnPropertyChanged();
				}
			}

			public void SetValueWithoutNotification(double value)
			{
				_value = value;
			}
		}

		[Fact]
		public void StyleDoesNotOverwriteTwoWaySourceAfterNativeInput()
		{
			var viewModel = new NonNotifyingValueSource { Position = 40 };
			var stepper = new Stepper { BindingContext = viewModel };
			stepper.SetBinding(Stepper.ValueProperty, nameof(NonNotifyingValueSource.Position), BindingMode.TwoWay);
			((IStepper)stepper).Value = 60;
			Assert.Equal(60, stepper.Value);
			Assert.Equal(60, viewModel.Position);

			stepper.Style = new Style(typeof(Stepper))
			{
				Setters = { new Setter { Property = Stepper.ValueProperty, Value = 20d } }
			};

			Assert.Equal(60, viewModel.Position);
			Assert.Equal(60, stepper.Value);
		}

		sealed class NonNotifyingValueSource
		{
			public double Position { get; set; }
		}

		sealed class OneWayViewModel : INotifyPropertyChanged
		{
			double _position;
			double _duration = 100;

			public event PropertyChangedEventHandler PropertyChanged;

			public double Position
			{
				get => _position;
				set
				{
					_position = value;
					PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Position)));
				}
			}

			public double Duration
			{
				get => _duration;
				set
				{
					_duration = value;
					PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Duration)));
				}
			}
		}

		[Fact]
		public void OneWayValueFollowsSourceAfterMaximumIsBound()
		{
			var viewModel = new OneWayViewModel { Position = 40 };
			var stepper = new Stepper();
			stepper.SetBinding(Stepper.MaximumProperty, nameof(OneWayViewModel.Duration));
			stepper.SetBinding(Stepper.ValueProperty, nameof(OneWayViewModel.Position), BindingMode.OneWay);

			stepper.BindingContext = viewModel;

			Assert.Equal(40, stepper.Value);

			viewModel.Position = 60;

			Assert.Equal(60, stepper.Value);
		}

		[Fact]
		public void OneWayValueFollowsSourceAfterMaximumChanges()
		{
			var viewModel = new OneWayViewModel { Position = 40 };
			var stepper = new Stepper { BindingContext = viewModel };
			stepper.SetBinding(Stepper.ValueProperty, nameof(OneWayViewModel.Position), BindingMode.OneWay);
			stepper.SetBinding(Stepper.MaximumProperty, nameof(OneWayViewModel.Duration));

			viewModel.Duration = 200;
			viewModel.Position = 60;

			Assert.Equal(60, stepper.Value);
		}

		[Fact]
		public void OneWayValueFollowsSourceAfterMinimumChanges()
		{
			var viewModel = new OneWayViewModel { Position = 40 };
			var stepper = new Stepper { BindingContext = viewModel };
			stepper.SetBinding(Stepper.ValueProperty, nameof(OneWayViewModel.Position), BindingMode.OneWay);
			stepper.Minimum = 10;

			viewModel.Position = 60;

			Assert.Equal(60, stepper.Value);
		}

		[Fact]
		public void OneWayValueFollowsSourceAfterUserInput()
		{
			var viewModel = new OneWayViewModel { Position = 40 };
			var stepper = new Stepper { BindingContext = viewModel };
			stepper.SetBinding(Stepper.ValueProperty, nameof(OneWayViewModel.Position), BindingMode.OneWay);

			((IStepper)stepper).Value = 55;

			Assert.Equal(55, stepper.Value);

			viewModel.Position = 60;

			Assert.Equal(60, stepper.Value);
		}

		[Fact]
		public void LowerPriorityStyleDoesNotRestoreUnclampedOneWayValue()
		{
			var viewModel = new OneWayViewModel { Position = 80 };
			var stepper = new Stepper { BindingContext = viewModel, Maximum = 100 };
			stepper.SetBinding(Stepper.ValueProperty, nameof(OneWayViewModel.Position), BindingMode.OneWay);
			((IStepper)stepper).Value = 60;
			stepper.Maximum = 50;
			Assert.Equal(50, stepper.Value);
			int valueChanges = 0;
			stepper.ValueChanged += (_, _) => valueChanges++;

			stepper.Style = new Style(typeof(Stepper))
			{
				Setters = { new Setter { Property = Stepper.ValueProperty, Value = 20d } }
			};

			Assert.Equal(50, stepper.Value);
			Assert.Equal(0, valueChanges);
			viewModel.Position = 30;
			Assert.Equal(30, stepper.Value);
			Assert.Equal(1, valueChanges);
		}

		[Fact]
		public void ValueSetByHandRemainsAboveOneWayBinding()
		{
			var viewModel = new OneWayViewModel { Position = 40 };
			var stepper = new Stepper { BindingContext = viewModel };
			stepper.SetBinding(Stepper.ValueProperty, nameof(OneWayViewModel.Position), BindingMode.OneWay);

			stepper.Value = 55;
			viewModel.Position = 60;

			Assert.Equal(55, stepper.Value);
		}

		[Fact]
		public void RemovingStyledValueKeepsValueAtOrAboveMinimum()
		{
			var stepper = new Stepper();
			var style = new Style(typeof(Stepper));
			style.Setters.Add(new Setter { Property = Stepper.ValueProperty, Value = 10d });
			stepper.Style = style;
			Assert.Equal(10, stepper.Value);

			stepper.Minimum = 20;
			Assert.Equal(20, stepper.Value);
			stepper.ValueChanged += (_, args) => Assert.InRange(args.NewValue, stepper.Minimum, stepper.Maximum);
			stepper.Style = null;

			Assert.Equal(20, stepper.Value);
		}

		[Fact]
		public void OneWaySourceDoesNotRestoreStaleLocalValueAfterUserInputAndClamp()
		{
			var viewModel = new OneWayViewModel { Position = 40 };
			var stepper = new Stepper { BindingContext = viewModel };
			stepper.SetBinding(Stepper.ValueProperty, nameof(OneWayViewModel.Position), BindingMode.OneWay);
			stepper.Value = 80;
			((IStepper)stepper).Value = 60;
			Assert.Equal(60, stepper.Value);

			stepper.Maximum = 50;
			Assert.Equal(50, stepper.Value);
			viewModel.Position = 30;

			Assert.Equal(50, stepper.Value);
		}

		[Fact]
		public void ClearValueDoesNotReplaceDefaultWithTemporaryMinimum()
		{
			var stepper = new Stepper { Minimum = 20, Value = 40 };
			stepper.ClearValue(Stepper.ValueProperty);
			Assert.Equal(20, stepper.Value);

			stepper.Minimum = 0;
			stepper.Value = 30;
			stepper.ClearValue(Stepper.ValueProperty);

			Assert.Equal(0, stepper.Value);
		}

		[Fact]
		public void RangeChangePreservesTriggerValueWhenOneWaySourceUpdates()
		{
			var viewModel = new OneWayViewModel { Position = 10 };
			var stepper = new Stepper { BindingContext = viewModel };
			stepper.SetBinding(Stepper.ValueProperty, nameof(OneWayViewModel.Position), BindingMode.OneWay);
			stepper.Triggers.Add(new Trigger(typeof(Stepper))
			{
				Property = VisualElement.IsEnabledProperty,
				Value = false,
				Setters = { new Setter { Property = Stepper.ValueProperty, Value = 30d } }
			});
			stepper.IsEnabled = false;
			viewModel.Position = 40;
			Assert.Equal(30, stepper.Value);

			stepper.Maximum = 200;
			Assert.Equal(30, stepper.Value);

			stepper.IsEnabled = true;
			Assert.Equal(40, stepper.Value);
		}

		[Fact]
		public void TriggerRemovalRestoresMaskedOneWayValueAgainstCurrentRange()
		{
			var viewModel = new OneWayViewModel { Position = 10 };
			var stepper = new Stepper { Maximum = 50, BindingContext = viewModel };
			stepper.SetBinding(Stepper.ValueProperty, nameof(OneWayViewModel.Position), BindingMode.OneWay);
			stepper.Triggers.Add(new Trigger(typeof(Stepper))
			{
				Property = VisualElement.IsEnabledProperty,
				Value = false,
				Setters = { new Setter { Property = Stepper.ValueProperty, Value = 30d } }
			});
			stepper.IsEnabled = false;
			viewModel.Position = 80.123456;
			stepper.Maximum = 100;
			Assert.Equal(30, stepper.Value);

			stepper.IsEnabled = true;

			Assert.Equal(80.1235, stepper.Value);
		}

		[Fact]
		public void NativeValueDoesNotOverrideActiveTrigger()
		{
			var stepper = new Stepper();
			stepper.Triggers.Add(new Trigger(typeof(Stepper))
			{
				Property = VisualElement.OpacityProperty,
				Value = 0.5d,
				Setters = { new Setter { Property = Stepper.ValueProperty, Value = 30d } }
			});
			stepper.Opacity = 0.5;
			Assert.Equal(30, stepper.Value);
			int valueChanges = 0;
			stepper.ValueChanged += (_, _) => valueChanges++;

			((IStepper)stepper).Value = 31;
			Assert.Equal(30, stepper.Value);
			Assert.Equal(0, valueChanges);

			stepper.Opacity = 1;
			Assert.Equal(31, stepper.Value);
			Assert.Equal(1, valueChanges);
		}

		[Fact]
		public void StyledResourceRefreshDoesNotReplaceNativeValue()
		{
			var stepper = new Stepper();
			stepper.Resources["InitialLevel"] = 20d;
			stepper.Style = new Style(typeof(Stepper))
			{
				Setters = { new Setter { Property = Stepper.ValueProperty, Value = new DynamicResource("InitialLevel") } }
			};
			Assert.Equal(20, stepper.Value);

			((IStepper)stepper).Value = 60;
			Assert.Equal(60, stepper.Value);

			stepper.Resources["InitialLevel"] = 30d;

			Assert.Equal(60, stepper.Value);
			stepper.ClearValue(Stepper.ValueProperty);
			Assert.Equal(30, stepper.Value);
		}

		[Fact]
		public void StyleAppliedAfterRangeChangeKeepsValueInsideRange()
		{
			var stepper = new Stepper();
			stepper.Maximum = 10;

			var style = new Style(typeof(Stepper));
			style.Setters.Add(new Setter { Property = Stepper.ValueProperty, Value = 500d });
			style.Setters.Add(new Setter { Property = Stepper.MaximumProperty, Value = 1000d });
			stepper.Style = style;

			Assert.True(stepper.Value <= stepper.Maximum);
		}
	}
}
