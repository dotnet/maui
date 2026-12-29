using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

using Microsoft.Maui.Controls.Internals;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{

	public class SliderUnitTests : BaseTestFixture
	{
		[Fact]
		public void TestConstructor()
		{
			var slider = new Slider(20, 200, 50);

			Assert.Equal(20, slider.Minimum);
			Assert.Equal(200, slider.Maximum);
			Assert.Equal(50, slider.Value);
		}

		// Confirms ValueProperty's coerceValue reuses the original boxed value instead of reboxing
		// when the value is already in range, and still reboxes to the clamped value when it's not.
		[Fact]
		public void ValueCoerceValueReusesBoxWhenAlreadyInRange()
		{
			var slider = new Slider(); // Minimum = 0, Maximum = 1
			object boxedValue = 0.5d;

			var result = Slider.ValueProperty.CoerceValue(slider, boxedValue);

			Assert.Same(boxedValue, result);
			Assert.Equal(0.5d, (double)result);
		}

		[Fact]
		public void ValueCoerceValueReboxesWhenOutOfRange()
		{
			var slider = new Slider(); // Minimum = 0, Maximum = 1
			object boxedValue = 2d;

			var result = Slider.ValueProperty.CoerceValue(slider, boxedValue);

			Assert.NotSame(boxedValue, result);
			Assert.Equal(1d, (double)result);
		}

		// Tests for setting Min, Max, Value in all 6 possible orders
		// Order: Min, Max, Value
		[Theory]
		[InlineData(10, 100, 50)]
		[InlineData(0, 1, 0.5)]
		[InlineData(-100, 100, 0)]
		[InlineData(50, 150, 100)]
		public void SetProperties_MinMaxValue_Order(double min, double max, double value)
		{
			var slider = new Slider();
			slider.Minimum = min;
			slider.Maximum = max;
			slider.Value = value;

			Assert.Equal(min, slider.Minimum);
			Assert.Equal(max, slider.Maximum);
			Assert.Equal(value, slider.Value);
		}

		// Order: Min, Value, Max
		[Theory]
		[InlineData(10, 100, 50)]
		[InlineData(0, 1, 0.5)]
		[InlineData(-100, 100, 0)]
		[InlineData(50, 150, 100)]
		public void SetProperties_MinValueMax_Order(double min, double max, double value)
		{
			var slider = new Slider();
			slider.Minimum = min;
			slider.Value = value;
			slider.Maximum = max;

			Assert.Equal(min, slider.Minimum);
			Assert.Equal(max, slider.Maximum);
			Assert.Equal(value, slider.Value);
		}

		// Order: Max, Min, Value
		[Theory]
		[InlineData(10, 100, 50)]
		[InlineData(0, 1, 0.5)]
		[InlineData(-100, 100, 0)]
		[InlineData(50, 150, 100)]
		public void SetProperties_MaxMinValue_Order(double min, double max, double value)
		{
			var slider = new Slider();
			slider.Maximum = max;
			slider.Minimum = min;
			slider.Value = value;

			Assert.Equal(min, slider.Minimum);
			Assert.Equal(max, slider.Maximum);
			Assert.Equal(value, slider.Value);
		}

		// Order: Max, Value, Min
		[Theory]
		[InlineData(10, 100, 50)]
		[InlineData(0, 1, 0.5)]
		[InlineData(-100, 100, 0)]
		[InlineData(50, 150, 100)]
		public void SetProperties_MaxValueMin_Order(double min, double max, double value)
		{
			var slider = new Slider();
			slider.Maximum = max;
			slider.Value = value;
			slider.Minimum = min;

			Assert.Equal(min, slider.Minimum);
			Assert.Equal(max, slider.Maximum);
			Assert.Equal(value, slider.Value);
		}

		// Order: Value, Min, Max
		[Theory]
		[InlineData(10, 100, 50)]
		[InlineData(0, 1, 0.5)]
		[InlineData(-100, 100, 0)]
		[InlineData(50, 150, 100)]
		public void SetProperties_ValueMinMax_Order(double min, double max, double value)
		{
			var slider = new Slider();
			slider.Value = value;
			slider.Minimum = min;
			slider.Maximum = max;

			Assert.Equal(min, slider.Minimum);
			Assert.Equal(max, slider.Maximum);
			Assert.Equal(value, slider.Value);
		}

		// Order: Value, Max, Min
		[Theory]
		[InlineData(10, 100, 50)]
		[InlineData(0, 1, 0.5)]
		[InlineData(-100, 100, 0)]
		[InlineData(50, 150, 100)]
		public void SetProperties_ValueMaxMin_Order(double min, double max, double value)
		{
			var slider = new Slider();
			slider.Value = value;
			slider.Maximum = max;
			slider.Minimum = min;

			Assert.Equal(min, slider.Minimum);
			Assert.Equal(max, slider.Maximum);
			Assert.Equal(value, slider.Value);
		}

		// Tests that _requestedValue is preserved across multiple recoercions
		[Fact]
		public void RequestedValuePreservedAcrossMultipleRangeChanges()
		{
			var slider = new Slider();
			slider.Value = 50;
			slider.Minimum = -10;
			slider.Maximum = -1; // Value clamped to -1

			Assert.Equal(-1, slider.Value);

			slider.Maximum = -2; // Value should still be clamped, not corrupted

			Assert.Equal(-2, slider.Value);

			slider.Maximum = 100; // Now the original requested value (50) should be restored

			Assert.Equal(50, slider.Value);
		}

		[Fact]
		public void RequestedValuePreservedWhenMinimumChangesMultipleTimes()
		{
			var slider = new Slider();
			slider.Value = 5;
			slider.Maximum = 100;
			slider.Minimum = 10; // Value clamped to 10

			Assert.Equal(10, slider.Value);

			slider.Minimum = 20; // Value clamped to 20

			Assert.Equal(20, slider.Value);

			slider.Minimum = 0; // Original requested value (5) should be restored

			Assert.Equal(5, slider.Value);
		}

		[Fact]
		public void TwoWayBoundValueIsRestoredWhenMaximumIncreases()
		{
			var source = new Stepper
			{
				Maximum = 500,
				Value = 150
			};
			var slider = new Slider();
			slider.SetBinding(Slider.ValueProperty, new Binding(nameof(Stepper.Value), source: source));

			Assert.Equal(1, source.Value);
			Assert.Equal(1, slider.Value);

			slider.Maximum = 500;

			Assert.Equal(150, source.Value);
			Assert.Equal(150, slider.Value);
		}

		[Fact]
		public void MaximumIncreasePreservesReplacementBindingContextValue()
		{
			var source = new ValueBindingSource(150, 1);
			var replacement = new ValueBindingSource(1, 1);
			var slider = new Slider { BindingContext = source };
			source.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(ValueBindingSource.Value) && source.Value == 1)
					slider.BindingContext = replacement;
			};

			slider.SetBinding(Slider.ValueProperty, new Binding(nameof(ValueBindingSource.Value)));

			Assert.Equal(1, source.Value);
			Assert.Same(replacement, slider.BindingContext);
			Assert.Equal(1, slider.Value);

			slider.Maximum = 500;

			Assert.Equal(1, replacement.Value);
			Assert.Equal(1, slider.Value);
		}

		[Theory]
		[InlineData(false, 150)]
		[InlineData(true, 1)]
		public void MaximumIncreaseDistinguishesAncestorBindingEchoFromReplacement(bool replaceSource, double expected)
		{
			var source = new ValueBindingSource(0, 0);
			var replacement = new ValueBindingSource(1, 1);
			var slider = new Slider { BindingContext = new object() };
			var ancestor = new StackLayout { BindingContext = source, Children = { slider } };
			slider.SetBinding(Slider.ValueProperty, new Binding(nameof(ValueBindingSource.Value), source:
				new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(ValueBindingSource))));
			source.PropertyChanged += (_, args) =>
			{
				if (replaceSource && args.PropertyName == nameof(ValueBindingSource.Value) && source.Value == 1)
					ancestor.BindingContext = replacement;
			};

			source.Value = 150;

			Assert.Equal(1, source.Value);
			Assert.Same(replaceSource ? replacement : source, ancestor.BindingContext);
			Assert.Equal(1, slider.Value);

			slider.Maximum = 500;

			Assert.Equal(expected, (replaceSource ? replacement : source).Value);
			Assert.Equal(expected, slider.Value);
		}

		[Theory]
		[InlineData(false, 150)]
		[InlineData(true, 1)]
		public void MaximumIncreaseDistinguishesNestedBindingEchoFromReplacement(bool replaceSource, double expected)
		{
			var source = new ValueBindingSource(150, 1);
			var replacement = new ValueBindingSource(1, 1);
			var viewModel = new ValueBindingSource(0, 0) { SelectedItem = source };
			var slider = new Slider { BindingContext = viewModel };
			source.PropertyChanged += (_, args) =>
			{
				if (replaceSource && args.PropertyName == nameof(ValueBindingSource.Value) && source.Value == 1)
					viewModel.SelectedItem = replacement;
			};

			slider.SetBinding(Slider.ValueProperty, new Binding("SelectedItem.Value"));

			Assert.Equal(1, source.Value);
			Assert.Same(replaceSource ? replacement : source, viewModel.SelectedItem);
			Assert.Equal(1, slider.Value);

			slider.Maximum = 500;

			Assert.Equal(expected, viewModel.SelectedItem.Value);
			Assert.Equal(expected, slider.Value);
		}

		[Fact]
		public void OneWayBindingRefreshRecordsBoundaryAsRequestedValue()
		{
			var source = new ValueBindingSource(150, 1);
			var slider = new Slider
			{
				BindingContext = source
			};
			slider.SetBinding(Slider.ValueProperty, new Binding(nameof(ValueBindingSource.Value), mode: BindingMode.OneWay));

			Assert.Equal(1, slider.Value);

			source.SetValueWithoutNotification(1);
			slider.RefreshBindingFromContext(Slider.ValueProperty);
			slider.Maximum = 500;

			Assert.Equal(1, slider.Value);
		}

		[Fact]
		public void ValueChangeDuringAnotherPropertyWritebackRecordsBoundaryAsRequestedValue()
		{
			var source = new ValueBindingSource(150, 1);
			var slider = new Slider
			{
				BindingContext = source
			};
			slider.SetBinding(Slider.ValueProperty, new Binding(nameof(ValueBindingSource.Value), mode: BindingMode.OneWay));
			slider.SetBinding(Slider.IsEnabledProperty, new Binding(nameof(ValueBindingSource.IsEnabled), mode: BindingMode.TwoWay));

			slider.IsEnabled = false;
			slider.Maximum = 500;

			Assert.Equal(1, source.Value);
			Assert.Equal(1, slider.Value);
		}

		[Fact]
		public void ValueClampedWhenOnlyRangeChanges()
		{
			var slider = new Slider(); // Value defaults to 0
			slider.Minimum = 10; // Value should clamp to 10
			slider.Maximum = 100;

			Assert.Equal(10, slider.Value);

			slider.Minimum = 5; // Value stays at 10 because 10 is within [5, 100]

			Assert.Equal(10, slider.Value);

			slider.Minimum = 15; // Value clamps to 15

			Assert.Equal(15, slider.Value);
		}

		[Fact]
		public void TestInvalidConstructor()
		{
			Assert.Throws<ArgumentOutOfRangeException>(() => new Slider(10, 5, 10));
		}

		[Fact]
		public void TestConstructorClamping()
		{
			Slider slider = new Slider(50, 100, 0);

			Assert.Equal(50, slider.Value);
		}

		[Fact]
		public void TestMinValueClamp()
		{
			Slider slider = new Slider(0, 100, 0);

			slider.Minimum = 10;

			Assert.Equal(10, slider.Value);
			Assert.Equal(10, slider.Minimum);
		}

		[Fact]
		public void TestMaxValueClamp()
		{
			Slider slider = new Slider(0, 100, 100);

			slider.Maximum = 10;

			Assert.Equal(10, slider.Value);
			Assert.Equal(10, slider.Maximum);
		}

		[Fact]
		public void TestInvalidMaxValue()
		{
			var slider = new Slider();
			slider.Maximum = slider.Minimum - 1;
		}

		[Fact]
		public void TestInvalidMinValue()
		{
			var slider = new Slider();
			slider.Minimum = slider.Maximum + 1;
		}

		[Fact]
		public void TestValueChanged()
		{
			var slider = new Slider();
			var changed = false;

			slider.ValueChanged += (sender, arg) => changed = true;

			slider.Value += 1;

			Assert.True(changed);
		}

		[Theory]
		[InlineData(0.0, 1.0)]
		[InlineData(1.0, 0.5)]
		public void SliderValueChangedEventArgs(double initialValue, double finalValue)
		{
			var slider = new Slider
			{
				Minimum = 0.0,
				Maximum = 1.0,
				Value = initialValue
			};

			Slider sliderFromSender = null;
			double oldValue = 0.0;
			double newValue = 0.0;

			slider.ValueChanged += (s, e) =>
			{
				sliderFromSender = (Slider)s;
				oldValue = e.OldValue;
				newValue = e.NewValue;
			};

			slider.Value = finalValue;

			Assert.Equal(slider, sliderFromSender);
			Assert.Equal(initialValue, oldValue);
			Assert.Equal(finalValue, newValue);
		}

		[Fact]
		public void TestDragStarted()
		{
			var slider = new Slider();
			var started = false;

			slider.DragStarted += (sender, arg) => started = true;
			((ISliderController)slider).SendDragStarted();

			Assert.True(started);
		}

		[Fact]
		public void TestDragCompleted()
		{
			var slider = new Slider();
			var completed = false;

			slider.DragCompleted += (sender, arg) => completed = true;
			((ISliderController)slider).SendDragCompleted();

			Assert.True(completed);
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
			var viewModel = new NonNotifyingValueSource { Position = 0.4 };
			var slider = new Slider { BindingContext = viewModel };
			slider.SetBinding(Slider.ValueProperty, nameof(NonNotifyingValueSource.Position), BindingMode.TwoWay);
			((ISlider)slider).Value = 0.6;
			Assert.Equal(0.6, slider.Value);
			Assert.Equal(0.6, viewModel.Position);

			slider.Style = new Style(typeof(Slider))
			{
				Setters = { new Setter { Property = Slider.ValueProperty, Value = 0.2d } }
			};

			Assert.Equal(0.6, viewModel.Position);
			Assert.Equal(0.6, slider.Value);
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
			var slider = new Slider();
			slider.SetBinding(Slider.MaximumProperty, nameof(OneWayViewModel.Duration));
			slider.SetBinding(Slider.ValueProperty, nameof(OneWayViewModel.Position), BindingMode.OneWay);

			slider.BindingContext = viewModel;

			Assert.Equal(40, slider.Value);

			viewModel.Position = 60;

			Assert.Equal(60, slider.Value);
		}

		[Fact]
		public void OneWayValueFollowsSourceAfterMaximumChanges()
		{
			var viewModel = new OneWayViewModel { Position = 40 };
			var slider = new Slider { BindingContext = viewModel };
			slider.SetBinding(Slider.ValueProperty, nameof(OneWayViewModel.Position), BindingMode.OneWay);
			slider.SetBinding(Slider.MaximumProperty, nameof(OneWayViewModel.Duration));

			viewModel.Duration = 200;
			viewModel.Position = 60;

			Assert.Equal(60, slider.Value);
		}

		[Fact]
		public void OneWayValueFollowsSourceAfterMinimumChanges()
		{
			var viewModel = new OneWayViewModel { Position = 40 };
			var slider = new Slider { BindingContext = viewModel };
			slider.Maximum = 100;
			slider.SetBinding(Slider.ValueProperty, nameof(OneWayViewModel.Position), BindingMode.OneWay);
			slider.Minimum = 10;

			viewModel.Position = 60;

			Assert.Equal(60, slider.Value);
		}

		[Fact]
		public void OneWayValueFollowsSourceAfterUserInput()
		{
			var viewModel = new OneWayViewModel { Position = 40 };
			var slider = new Slider { BindingContext = viewModel };
			slider.Maximum = 100;
			slider.SetBinding(Slider.ValueProperty, nameof(OneWayViewModel.Position), BindingMode.OneWay);

			((ISlider)slider).Value = 55;

			Assert.Equal(55, slider.Value);

			viewModel.Position = 60;

			Assert.Equal(60, slider.Value);
		}

		[Fact]
		public void LowerPriorityStyleDoesNotRestoreUnclampedOneWayValue()
		{
			var viewModel = new OneWayViewModel { Position = 80 };
			var slider = new Slider { BindingContext = viewModel, Maximum = 100 };
			slider.SetBinding(Slider.ValueProperty, nameof(OneWayViewModel.Position), BindingMode.OneWay);
			((ISlider)slider).Value = 60;
			slider.Maximum = 50;
			Assert.Equal(50, slider.Value);
			int valueChanges = 0;
			slider.ValueChanged += (_, _) => valueChanges++;

			slider.Style = new Style(typeof(Slider))
			{
				Setters = { new Setter { Property = Slider.ValueProperty, Value = 20d } }
			};

			Assert.Equal(50, slider.Value);
			Assert.Equal(0, valueChanges);
			viewModel.Position = 30;
			Assert.Equal(30, slider.Value);
			Assert.Equal(1, valueChanges);
		}

		[Fact]
		public void ValueSetByHandRemainsAboveOneWayBinding()
		{
			var viewModel = new OneWayViewModel { Position = 40 };
			var slider = new Slider { BindingContext = viewModel };
			slider.Maximum = 100;
			slider.SetBinding(Slider.ValueProperty, nameof(OneWayViewModel.Position), BindingMode.OneWay);

			slider.Value = 55;
			viewModel.Position = 60;

			Assert.Equal(55, slider.Value);
		}

		[Fact]
		public void RemovingStyledValueKeepsValueAtOrAboveMinimum()
		{
			var slider = new Slider { Maximum = 100 };
			var style = new Style(typeof(Slider));
			style.Setters.Add(new Setter { Property = Slider.ValueProperty, Value = 10d });
			slider.Style = style;
			Assert.Equal(10, slider.Value);

			slider.Minimum = 20;
			Assert.Equal(20, slider.Value);
			slider.ValueChanged += (_, args) => Assert.InRange(args.NewValue, slider.Minimum, slider.Maximum);
			slider.Style = null;

			Assert.Equal(20, slider.Value);
		}

		[Fact]
		public void OneWaySourceDoesNotRestoreStaleLocalValueAfterUserInputAndClamp()
		{
			var viewModel = new OneWayViewModel { Position = 40 };
			var slider = new Slider { BindingContext = viewModel, Maximum = 100 };
			slider.SetBinding(Slider.ValueProperty, nameof(OneWayViewModel.Position), BindingMode.OneWay);
			slider.Value = 80;
			((ISlider)slider).Value = 60;
			Assert.Equal(60, slider.Value);

			slider.Maximum = 50;
			Assert.Equal(50, slider.Value);
			viewModel.Position = 30;

			Assert.Equal(50, slider.Value);
		}

		[Fact]
		public void ClearValueDoesNotReplaceDefaultWithTemporaryMinimum()
		{
			var slider = new Slider { Maximum = 100, Minimum = 20, Value = 40 };
			slider.ClearValue(Slider.ValueProperty);
			Assert.Equal(20, slider.Value);

			slider.Minimum = 0;
			slider.Value = 30;
			slider.ClearValue(Slider.ValueProperty);

			Assert.Equal(0, slider.Value);
		}

		[Fact]
		public void RangeChangePreservesTriggerValueWhenOneWaySourceUpdates()
		{
			var viewModel = new OneWayViewModel { Position = 10 };
			var slider = new Slider { Maximum = 100, BindingContext = viewModel };
			slider.SetBinding(Slider.ValueProperty, nameof(OneWayViewModel.Position), BindingMode.OneWay);
			slider.Triggers.Add(new Trigger(typeof(Slider))
			{
				Property = VisualElement.IsEnabledProperty,
				Value = false,
				Setters = { new Setter { Property = Slider.ValueProperty, Value = 30d } }
			});
			slider.IsEnabled = false;
			viewModel.Position = 40;
			Assert.Equal(30, slider.Value);

			slider.Maximum = 200;
			Assert.Equal(30, slider.Value);

			slider.IsEnabled = true;
			Assert.Equal(40, slider.Value);
		}

		[Fact]
		public void TriggerRemovalRestoresMaskedOneWayValueAgainstCurrentRange()
		{
			var viewModel = new OneWayViewModel { Position = 10 };
			var slider = new Slider { Maximum = 50, BindingContext = viewModel };
			slider.SetBinding(Slider.ValueProperty, nameof(OneWayViewModel.Position), BindingMode.OneWay);
			slider.Triggers.Add(new Trigger(typeof(Slider))
			{
				Property = VisualElement.IsEnabledProperty,
				Value = false,
				Setters = { new Setter { Property = Slider.ValueProperty, Value = 30d } }
			});
			slider.IsEnabled = false;
			viewModel.Position = 80;
			slider.Maximum = 100;
			Assert.Equal(30, slider.Value);

			slider.IsEnabled = true;

			Assert.Equal(80, slider.Value);
		}

		[Fact]
		public void NativeValueDoesNotOverrideActiveTrigger()
		{
			var slider = new Slider { Maximum = 100 };
			slider.Triggers.Add(new Trigger(typeof(Slider))
			{
				Property = VisualElement.OpacityProperty,
				Value = 0.5d,
				Setters = { new Setter { Property = Slider.ValueProperty, Value = 30d } }
			});
			slider.Opacity = 0.5;
			Assert.Equal(30, slider.Value);
			int valueChanges = 0;
			slider.ValueChanged += (_, _) => valueChanges++;

			((ISlider)slider).Value = 50;
			Assert.Equal(30, slider.Value);
			Assert.Equal(0, valueChanges);

			slider.Opacity = 1;
			Assert.Equal(50, slider.Value);
			Assert.Equal(1, valueChanges);
		}

		[Fact]
		public void StyledResourceRefreshDoesNotReplaceNativeValue()
		{
			var slider = new Slider { Maximum = 100 };
			slider.Resources["InitialLevel"] = 20d;
			slider.Style = new Style(typeof(Slider))
			{
				Setters = { new Setter { Property = Slider.ValueProperty, Value = new DynamicResource("InitialLevel") } }
			};
			Assert.Equal(20, slider.Value);

			((ISlider)slider).Value = 60;
			Assert.Equal(60, slider.Value);

			slider.Resources["InitialLevel"] = 30d;

			Assert.Equal(60, slider.Value);
			slider.ClearValue(Slider.ValueProperty);
			Assert.Equal(30, slider.Value);
		}

		[Fact]
		public void StyleAppliedAfterRangeChangeKeepsValueInsideRange()
		{
			var slider = new Slider();
			slider.Maximum = 10;

			var style = new Style(typeof(Slider));
			style.Setters.Add(new Setter { Property = Slider.ValueProperty, Value = 500d });
			style.Setters.Add(new Setter { Property = Slider.MaximumProperty, Value = 1000d });
			slider.Style = style;

			Assert.True(slider.Value <= slider.Maximum);
		}
	}
}
