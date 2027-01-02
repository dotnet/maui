using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

using Microsoft.Maui.Handlers;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{

	public class SliderUnitTests : BaseTestFixture
	{
		[Theory]
		[InlineData(false, false, false)]
		[InlineData(true, false, false)]
		[InlineData(true, true, false)]
		[InlineData(true, false, true)]
		public void ContinuousSliderMapsRangeAndValueOnceOnAttach(bool sortKeys, bool wrapMapper, bool reimplementBulkUpdate)
		{
			var slider = new Slider(2, 12, 5);
			string[] keys = [nameof(ISlider.Minimum), nameof(ISlider.Maximum), nameof(ISlider.Value)];
			var calls = new List<string>();
			PropertyMapper<ISlider, ISliderHandler> mapper = (reimplementBulkUpdate, sortKeys) switch
			{
				(true, _) => new InterfaceSliderMapper(),
				(_, true) => new AlphabeticalSliderMapper(),
				_ => new PropertyMapper<ISlider, ISliderHandler>(SliderHandler.Mapper),
			};
			foreach (var key in keys)
				mapper.AppendToMapping(key, (_, _) => calls.Add(key));

			var handler = new PlatformlessSliderHandler(wrapMapper ? new EnumeratingSliderMapper(mapper) : mapper);
			handler.SetVirtualView(slider);

			Assert.Equal(keys.Order(), calls.Order());

			foreach (double? stepSize in new double?[] { 3, null })
			{
				calls.Clear();
				slider.StepSize = stepSize;
				Assert.Equal(5d, slider.Value);
				Assert.Equal(keys, calls);
			}

			slider.StepSize = 3;
			calls.Clear();
			handler.SetVirtualView(new Slider(2, 12, 5));
			Assert.Equal(keys.Order(), calls.Order());
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ContinuousSliderMapsRangeAndValueOnceInCustomBulkUpdates(bool useHandler)
		{
			var slider = new Slider(2, 12, 5);
			string[] keys = [nameof(ISlider.Minimum), nameof(ISlider.Maximum), nameof(ISlider.Value)];
			var calls = new List<string>();
			var mapper = new AlphabeticalSliderMapper();
			foreach (var key in keys)
				mapper.AppendToMapping(key, (_, _) => calls.Add(key));

			var wrapper = new EnumeratingSliderMapper(mapper, useHandler);
			var handler = new PlatformlessSliderHandler(wrapper);
			handler.SetVirtualView(slider);
			Assert.Equal(keys.Order(), calls.Order());

			calls.Clear();
			wrapper.UpdateProperties(handler, slider);
			Assert.Equal(keys.Order(), calls.Order());
		}

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(true, false, false)]
		[InlineData(false, true, false)]
		[InlineData(true, false, true)]
		public void ClearingStepSizeFromItsAttachMappingRefreshesRangeAndValue(bool wrapMapper, bool reimplementBulkUpdate, bool useHandler)
		{
			var slider = new Slider(2, 12, 5) { StepSize = 3 };
			string[] keys = [nameof(ISlider.Minimum), nameof(ISlider.Maximum), nameof(ISlider.Value)];
			var calls = new List<string>();
			var mapper = reimplementBulkUpdate ? new InterfaceSliderMapper() : new AlphabeticalSliderMapper();
			foreach (var key in keys)
				mapper.AppendToMapping(key, (_, _) => calls.Add(key));

			mapper.AppendToMapping(nameof(ISteppedSlider.StepSize), (_, _) =>
			{
				if (slider.StepSize is null)
					return;

				calls.Clear();
				slider.StepSize = null;
				Assert.Equal(keys, calls);
			});

			new PlatformlessSliderHandler(wrapMapper ? new EnumeratingSliderMapper(mapper, useHandler) : mapper).SetVirtualView(slider);

			Assert.Null(slider.StepSize);
		}

		class AlphabeticalSliderMapper() : PropertyMapper<ISlider, ISliderHandler>(SliderHandler.Mapper)
		{
			public override IEnumerable<string> GetKeys() => base.GetKeys().Order(StringComparer.Ordinal);
		}

		sealed class InterfaceSliderMapper : AlphabeticalSliderMapper, IPropertyMapper
		{
			void IPropertyMapper.UpdateProperties(IElementHandler handler, IElement view)
			{
				foreach (string key in GetKeys().Distinct())
					UpdateProperty(handler, view, key);
			}
		}

		sealed class EnumeratingSliderMapper(IPropertyMapper mapper, bool useHandler = false) : IPropertyMapper
		{
			public Action<IElementHandler, IElement> GetProperty(string key) => mapper.GetProperty(key);

			public IEnumerable<string> GetKeys() => mapper.GetKeys();

			public void UpdateProperties(IElementHandler handler, IElement view)
			{
				foreach (string key in GetKeys().Distinct())
				{
					if (useHandler)
						handler.UpdateValue(key);
					else
						UpdateProperty(handler, view, key);
				}
			}

			public void UpdateProperty(IElementHandler handler, IElement view, string property) =>
				mapper.UpdateProperty(handler, view, property);
		}

		sealed class PlatformlessSliderHandler(IPropertyMapper mapper) : SliderHandler(mapper)
		{
			protected override object CreatePlatformView() => new object();
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		public void QueuedValueProjectionOnlyPublishesTheLatestGrid(bool changeDuringReplay, bool queueValueRequest)
		{
			var slider = new Slider(0, 10, queueValueRequest ? 0 : 3) { StepSize = 3 };
			var reportedValues = new List<double>();
			slider.ValueChanged += (_, e) =>
			{
				reportedValues.Add(e.NewValue);
				if (reportedValues.Count == 1)
				{
					if (queueValueRequest)
						slider.Value = 6;
					slider.StepSize = 4;
					if (!changeDuringReplay)
						slider.Maximum = 7;
				}
			};
			slider.PropertyChanging += (_, e) =>
			{
				if (changeDuringReplay && e.PropertyName == nameof(Slider.Value) && slider.StepSize == 4)
					slider.Maximum = 7;
			};

			slider.Value = queueValueRequest ? 3 : 6;

			Assert.Equal(7d, slider.Value);
			if (queueValueRequest)
			{
				Assert.DoesNotContain(8d, reportedValues);
				Assert.Equal(7d, reportedValues[^1]);
			}
			else
			{
				Assert.Equal(new[] { 6d, 7d }, reportedValues);
			}
		}

		[Theory]
		[InlineData(0, 10, 3, 9.49, 9)]
		[InlineData(0, 10, 3, 9.5, 10)]
		[InlineData(-2, 1, 0.5, -1.75, -1.5)]
		[InlineData(2, 5, 10, 3.5, 5)]
		[InlineData(1_000_000_000, 1_000_000_010, 0.25, 1_000_000_000.2, 1_000_000_000.25)]
		[InlineData(-double.MaxValue, double.MaxValue, double.MaxValue, 0.25, 0)]
		public void StepSizeSnapsToNearestSelectableValue(double min, double max, double width, double value, double expected)
		{
			var slider = new Slider(min, max, value) { StepSize = width };

			Assert.Equal(expected, slider.Value);
			slider.Value = slider.Value;
			Assert.Equal(expected, slider.Value);
		}

		[Theory]
		[InlineData(0d)]
		[InlineData(-1d)]
		[InlineData(double.NaN)]
		[InlineData(double.PositiveInfinity)]
		[InlineData(double.NegativeInfinity)]
		public void StepSizeRejectsInvalidValues(double invalid)
		{
			var slider = new Slider { StepSize = 0.25 };

			slider.StepSize = invalid;
			Assert.Equal(0.25, slider.StepSize);
		}

		[Fact]
		public void ChangingStepSizeAndBoundsRestoresRequestedValue()
		{
			var slider = new Slider(0, 10, 4);
			var values = new List<double>();
			slider.ValueChanged += (_, e) => values.Add(e.NewValue);

			slider.StepSize = 3;
			((ISteppedSlider)slider).SetStepValue(3);
			slider.Minimum = 2;
			slider.ClearValue(Slider.StepSizeProperty);

			Assert.Equal(new[] { 3d, 5d, 4d }, values);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void LocalSteppedValueRemainsCoercedWhenStyleSetsValue(bool nativeInput)
		{
			var slider = new Slider(0, 10, 4) { StepSize = 3 };
			if (nativeInput)
				((ISteppedSlider)slider).SetStepValue(9);

			double expected = nativeInput ? 9d : 3d;
			var values = new List<double>();
			slider.ValueChanged += (_, e) => values.Add(e.NewValue);

			slider.Style = new Style(typeof(Slider))
			{
				Setters = { new Setter { Property = Slider.ValueProperty, Value = 6d } }
			};

			Assert.Equal(expected, slider.Value);
			Assert.Empty(values);

			slider.Style = null;
			Assert.Equal(expected, slider.Value);
			Assert.Empty(values);

			slider.StepSize = null;
			Assert.Equal(nativeInput ? 9d : 4d, slider.Value);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ClearingLocalValueSnapsRevealedStyleValueBeforeNotifying(bool applyStyleWhileStepped)
		{
			var slider = new Slider(0, 10, 8);
			var style = new Style(typeof(Slider))
			{
				Setters = { new Setter { Property = Slider.ValueProperty, Value = 4d } }
			};
			if (!applyStyleWhileStepped)
			{
				slider.Style = style;
				slider.Value = 8;
			}
			slider.StepSize = 3;
			if (applyStyleWhileStepped)
				slider.Style = style;
			Assert.Equal(9d, slider.Value);

			var changes = new List<(double Old, double New, double Effective)>();
			slider.ValueChanged += (_, e) => changes.Add((e.OldValue, e.NewValue, slider.Value));

			slider.ClearValue(Slider.ValueProperty);
			Assert.Equal(3d, slider.Value);
			Assert.Equal((9d, 3d, 3d), Assert.Single(changes));

			slider.StepSize = null;
			Assert.Equal(4d, slider.Value);

			slider.Value = 8;
			slider.ClearValue(Slider.ValueProperty);
			Assert.Equal(4d, slider.Value);
		}

		[Theory]
		[InlineData(false, false, 9, 8)]
		[InlineData(true, false, 3, 4)]
		[InlineData(false, true, 9, 8)]
		public void DeferredStyleValueRestoresTheEffectiveRequestAfterAReentrantWrite(bool clearLocal, bool removeStyle, double stepped, double restored)
		{
			var slider = new Slider(0, 10, 8);
			bool appliedStyle = false;
			slider.PropertyChanging += (_, e) =>
			{
				if (e.PropertyName != nameof(Slider.Value) || appliedStyle)
					return;

				appliedStyle = true;
				slider.Style = CreateStyle(5);
				slider.Style = CreateStyle(4);
				if (removeStyle)
					slider.Style = null;
				if (clearLocal)
					slider.ClearValue(Slider.ValueProperty);
			};

			slider.StepSize = 3;

			Assert.True(appliedStyle);
			Assert.Equal(stepped, slider.Value);

			slider.StepSize = null;
			Assert.Equal(restored, slider.Value);
			slider.ClearValue(Slider.ValueProperty);
			Assert.Equal(removeStyle ? 0d : 4d, slider.Value);

			static Style CreateStyle(double value) => new(typeof(Slider))
			{
				Setters = { new Setter { Property = Slider.ValueProperty, Value = value } }
			};
		}

		[Fact]
		public void ClearingLocalValueRestoresInitiallyEffectiveSteppedStyleRequest()
		{
			var slider = new Slider { StepSize = 3, Maximum = 10 };
			slider.Style = new Style(typeof(Slider))
			{
				Setters = { new Setter { Property = Slider.ValueProperty, Value = 4d } }
			};
			Assert.Equal(3d, slider.Value);
			Assert.False(slider.IsExcludedFromAnimation(Slider.ValueProperty));

			slider.Value = 8;
			Assert.Equal(9d, slider.Value);
			slider.ClearValue(Slider.ValueProperty);
			Assert.Equal(3d, slider.Value);

			slider.StepSize = null;
			Assert.Equal(4d, slider.Value);
		}

		[Fact]
		public void StepAndRangeChangesPreserveValueDynamicResource()
		{
			var slider = new Slider { Maximum = 10, Resources = { ["selection"] = 4d } };
			slider.SetDynamicResource(Slider.ValueProperty, "selection");
			Assert.Equal(4d, slider.Value);

			slider.StepSize = 3;
			Assert.Equal(3d, slider.Value);
			slider.Resources["selection"] = 8d;
			Assert.Equal(9d, slider.Value);

			slider.Minimum = 1;
			Assert.Equal(7d, slider.Value);

			slider.StepSize = null;
			Assert.Equal(8d, slider.Value);
			slider.Resources["selection"] = 5d;
			Assert.Equal(5d, slider.Value);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void EffectiveWriteKeepsProjectedValueVisibleDuringPropertyChanging(bool useDynamicResource)
		{
			var slider = new Slider(0, 10, 4) { StepSize = 3, Resources = { ["selection"] = 6d } };
			Assert.Equal(3d, slider.Value);

			var changing = new List<double>();
			var changed = new List<(double Old, double New, double Effective)>();
			slider.PropertyChanging += (_, e) =>
			{
				if (e.PropertyName == nameof(Slider.Value))
					changing.Add(slider.Value);
			};
			slider.ValueChanged += (_, e) => changed.Add((e.OldValue, e.NewValue, slider.Value));

			if (useDynamicResource)
				slider.SetDynamicResource(Slider.ValueProperty, "selection");
			else
				slider.Value = 6;

			Assert.Equal(3d, Assert.Single(changing));
			Assert.Equal((3d, 6d, 6d), Assert.Single(changed));
		}

		[Fact]
		public void ExplicitDynamicResourceReplacesLocalSteppedValue()
		{
			var slider = new Slider(0, 10, 4) { Resources = { ["selection"] = 8d } };
			slider.Style = new Style(typeof(Slider))
			{
				Setters = { new Setter { Property = Slider.ValueProperty, Value = 2d } }
			};
			slider.StepSize = 3;
			Assert.Equal(3d, slider.Value);

			slider.SetDynamicResource(Slider.ValueProperty, "selection");
			Assert.Equal(9d, slider.Value);
			slider.StepSize = null;
			Assert.Equal(8d, slider.Value);
			slider.StepSize = 3;

			slider.Resources["selection"] = 5d;
			Assert.Equal(6d, slider.Value);
			slider.StepSize = null;
			Assert.Equal(5d, slider.Value);

			slider.RemoveDynamicResource(Slider.ValueProperty);
			slider.ClearValue(Slider.ValueProperty, SetterSpecificity.DynamicResourceSetter);
			Assert.Equal(2d, slider.Value);
		}

		[Fact]
		public void DisablingSteppingKeepsRestoredLocalValueWhenStyleChanges()
		{
			var slider = new Slider(0, 10, 4) { StepSize = 3, Value = 8 };
			Assert.Equal(9d, slider.Value);
			var style = new Style(typeof(Slider))
			{
				Setters = { new Setter { Property = Slider.ValueProperty, Value = 6d } }
			};
			slider.Style = style;
			slider.StepSize = null;
			Assert.Equal(8d, slider.Value);

			var changes = new List<double>();
			slider.ValueChanged += (_, e) => changes.Add(e.NewValue);
			slider.Style = null;
			Assert.Equal(8d, slider.Value);
			slider.Style = style;
			Assert.Equal(8d, slider.Value);
			Assert.Empty(changes);

			slider.StepSize = 2;
			Assert.Equal(8d, slider.Value);
		}

		[Fact]
		public void InitialStepSizePropertyChangedUsesActiveStepSemantics()
		{
			var slider = new Slider(0, 10, 8);
			slider.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(Slider.StepSize) && slider.StepSize == 3)
					slider.Style = new Style(typeof(Slider))
					{
						Setters = { new Setter { Property = Slider.ValueProperty, Value = 4d } }
					};
			};

			slider.StepSize = 3;
			Assert.Equal(9d, slider.Value);

			slider.StepSize = null;
			Assert.Equal(8d, slider.Value);
		}

		[Theory]
		[InlineData(2d, 4d)]
		[InlineData(5d, 5d)]
		[InlineData(null, 4d)]
		public void ClearingLocalValueUsesStepSizeChangedDuringPropertyChanging(double? newStepSize, double expected)
		{
			var slider = new Slider { Maximum = 10 };
			slider.Style = new Style(typeof(Slider))
			{
				Setters = { new Setter { Property = Slider.ValueProperty, Value = 4d } }
			};
			slider.Value = 8;
			slider.StepSize = 3;
			Assert.Equal(9d, slider.Value);

			var valuesWhileChanging = new List<double>();
			slider.PropertyChanging += (_, e) =>
			{
				if (e.PropertyName != nameof(Slider.Value))
					return;

				valuesWhileChanging.Add(slider.Value);
				if (slider.StepSize == 3)
					slider.StepSize = newStepSize;
			};
			var changes = new List<(double Old, double New, double Effective)>();
			slider.ValueChanged += (_, e) => changes.Add((e.OldValue, e.NewValue, slider.Value));

			slider.ClearValue(Slider.ValueProperty);

			Assert.Equal(newStepSize, slider.StepSize);
			Assert.Equal(expected, slider.Value);
			Assert.Equal(9d, Assert.Single(valuesWhileChanging));
			Assert.Equal((9d, expected, expected), Assert.Single(changes));
		}

		[Fact]
		public void RecoercionRetainsValueRequestedFromValueChanged()
		{
			var slider = new Slider(0, 10, 4);
			slider.ValueChanged += (_, e) =>
			{
				if (e.NewValue == 3)
					slider.Value = 6;
			};

			slider.StepSize = 3;
			Assert.Equal(6d, slider.Value);

			slider.StepSize = null;
			Assert.Equal(6d, slider.Value);
		}

		[Fact]
		public void SettingStepSizeThroughBindablePropertyAcceptsANullReset()
		{
			var slider = new Slider(0, 10, 4);

			slider.SetValue(Slider.StepSizeProperty, 3d);
			Assert.Equal(3d, slider.Value);

			slider.SetValue(Slider.StepSizeProperty, null);
			Assert.Null(slider.StepSize);
			Assert.Equal(4d, slider.Value);
		}

		[Theory]
		[InlineData(8d)]
		[InlineData(9d)]
		public void ReentrantBindingWriteDoesNotReplaceIncomingLocalSliderRequest(double requested)
		{
			var source = new Slider(0, 10, 4);
			var slider = new Slider { Maximum = 10, StepSize = 3 };
			slider.SetBinding(Slider.ValueProperty, new Binding(nameof(Slider.Value), mode: BindingMode.OneWay, source: source));
			Assert.Equal(3d, slider.Value);

			slider.PropertyChanging += OnValueChanging;
			void OnValueChanging(object sender, PropertyChangingEventArgs e)
			{
				if (e.PropertyName != nameof(Slider.Value))
					return;

				slider.PropertyChanging -= OnValueChanging;
				source.Value = 5;
			}

			slider.Value = requested;
			Assert.Equal(9d, slider.Value);
			slider.StepSize = null;
			Assert.Equal(requested, slider.Value);

			slider.ClearValue(Slider.ValueProperty);
			Assert.Equal(5d, slider.Value);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ReentrantStyleClearDoesNotReplaceIncomingLocalSliderRequest(bool reprojectStyleValue)
		{
			var slider = new Slider { StepSize = 3, Maximum = 10 };
			slider.Style = new Style(typeof(Slider))
			{
				Setters = { new Setter { Property = Slider.ValueProperty, Value = 4d } }
			};
			if (reprojectStyleValue)
			{
				slider.StepSize = 2;
				slider.StepSize = 3;
			}
			Assert.Equal(3d, slider.Value);

			double? valueAfterStyleClear = null;
			double? valueSeenByNextSubscriber = null;
			slider.PropertyChanging += OnValueChanging;
			void OnValueChanging(object sender, PropertyChangingEventArgs e)
			{
				if (e.PropertyName != nameof(Slider.Value))
					return;

				slider.PropertyChanging -= OnValueChanging;
				slider.Style = null;
				valueAfterStyleClear = slider.Value;
			}

			void ObserveValueChanging(object sender, PropertyChangingEventArgs e)
			{
				if (e.PropertyName == nameof(Slider.Value))
					valueSeenByNextSubscriber = (double)slider.GetValue(Slider.ValueProperty);
			}
			slider.PropertyChanging += ObserveValueChanging;

			var changes = new List<(double Old, double New)>();
			slider.ValueChanged += (_, e) => changes.Add((e.OldValue, e.NewValue));
			slider.Value = 8;
			slider.PropertyChanging -= ObserveValueChanging;
			Assert.Null(slider.Style);
			Assert.Equal(3d, valueAfterStyleClear);
			Assert.Equal(3d, valueSeenByNextSubscriber);
			Assert.Equal(9d, slider.Value);

			slider.StepSize = null;
			Assert.Equal(8d, slider.Value);
			Assert.Equal(new[] { (3d, 9d), (9d, 8d) }, changes);

			slider.ClearValue(Slider.ValueProperty);
			Assert.Equal(0d, slider.Value);
		}

		[Theory]
		[InlineData("Manual")]
		[InlineData("Binding")]
		[InlineData("DynamicResource")]
		[InlineData("Trigger")]
		public void LocalVisualStateRestoresRawSliderRequest(string sourceKind)
		{
			var slider = new Slider { Maximum = 10, StepSize = 3 };
			var source = new Slider(0, 10, 4);
			if (sourceKind == "Binding")
				slider.SetBinding(Slider.ValueProperty, new Binding(nameof(Slider.Value), mode: BindingMode.OneWay, source: source));
			else if (sourceKind == "DynamicResource")
			{
				slider.Resources["selection"] = 4d;
				slider.SetDynamicResource(Slider.ValueProperty, "selection");
			}
			else if (sourceKind == "Trigger")
			{
				slider.Triggers.Add(new DataTrigger(typeof(Slider))
				{
					Binding = new Binding(nameof(Slider.Value), mode: BindingMode.OneWay, source: source),
					Value = 4d,
					Setters = { new Setter { Property = Slider.ValueProperty, Value = 4d } }
				});
			}
			else
				slider.Value = 4;
			VisualStateManager.SetVisualStateGroups(slider, new VisualStateGroupList
			{
				new VisualStateGroup
				{
					States =
					{
						new VisualState { Name = "Override", Setters = { new Setter { Property = Slider.ValueProperty, Value = 8d } } },
						new VisualState { Name = "Reset" }
					}
				}
			});

			Assert.Equal(3d, slider.Value);
			Assert.True(VisualStateManager.GoToState(slider, "Override"));
			Assert.Equal(9d, slider.Value);
			Assert.True(VisualStateManager.GoToState(slider, "Reset"));
			Assert.Equal(3d, slider.Value);

			slider.StepSize = null;
			Assert.Equal(4d, slider.Value);
			if (sourceKind == "Binding")
			{
				source.Value = 5;
				Assert.Equal(5d, slider.Value);
			}
			else if (sourceKind == "DynamicResource")
			{
				slider.Resources["selection"] = 5d;
				Assert.Equal(5d, slider.Value);
			}
			else if (sourceKind == "Trigger")
			{
				source.Value = 5;
				Assert.Equal(0d, slider.Value);
			}
		}

		[Fact]
		public void DirectionalStepUsesOffGridEndpointAndReplacesRequestedValue()
		{
			var slider = new Slider(0, 10, 8) { StepSize = 3 };

			Assert.True(SliderSteps.TryMove(slider, 1));
			Assert.Equal(10, slider.Value);
			Assert.True(SliderSteps.TryMove(slider, -1));
			Assert.Equal(9, slider.Value);
			slider.StepSize = null;
			Assert.Equal(9, slider.Value);
		}

		[Fact]
		public void DirectionalStepSkipsStopsThatRoundToTheSameValue()
		{
			var slider = new Slider(1, 2, 1) { StepSize = double.Epsilon };

			Assert.True(SliderSteps.TryMove(slider, 1));
			Assert.Equal(Math.BitIncrement(1), slider.Value);
			Assert.True(SliderSteps.TryMove(slider, -1));
			Assert.Equal(1, slider.Value);
		}

		[Fact]
		public void DenseGridReusesExactArithmeticInputs()
		{
			const double min = 1_000_000_000;
			var first = new Slider(min, min + 10, min) { StepSize = 0.000001 };
			var second = new Slider(min + 128, min + 138, min + 128) { StepSize = 0.000001 };
			Assert.True(SliderSteps.TryCreate(first, out var firstGrid));
			Assert.True(SliderSteps.TryCreate(second, out var secondGrid));
			first.Maximum = second.Maximum;
			first.Minimum = second.Minimum;
			Assert.True(SliderSteps.TryCreate(first, out var changedFirstGrid));
			const double request = min + 1.2345678;
			Assert.Equal(min + 1.234568, firstGrid.Snap(request));
			Assert.Equal(min + 129.234568, secondGrid.Snap(request + 128));
			Measure(secondGrid);
			Measure(changedFirstGrid);

			Assert.True(Measure(secondGrid) < Measure(changedFirstGrid));

			long Measure(SliderSteps alternate)
			{
				long before = GC.GetAllocatedBytesForCurrentThread();
				for (int i = 0; i < 100; i++)
				{
					firstGrid.Snap(request);
					alternate.Snap(request + 128);
				}
				return GC.GetAllocatedBytesForCurrentThread() - before;
			}
		}

		[Fact]
		public void EqualContinuousClrWritesDoNotAllocateAfterClearingStepSize()
		{
			var slider = new Slider(0, 10, 4) { StepSize = 3 };
			slider.StepSize = null;
			Assert.Equal(4d, slider.Value);
			for (int i = 0; i < 128; i++)
				slider.Value = slider.Value;

			long before = GC.GetAllocatedBytesForCurrentThread();
			for (int i = 0; i < 1024; i++)
				slider.Value = slider.Value;

			Assert.Equal(0L, GC.GetAllocatedBytesForCurrentThread() - before);
		}

		[Fact]
		public void RepeatedOffGridWritesDoNotBoxRetainedRequestKey()
		{
			var slider = new Slider(0, 10, 4) { StepSize = 3 };
			Assert.Equal(3d, slider.Value);
			for (int i = 0; i < 128; i++)
				slider.Value = 4;

			const int iterations = 1024;
			long before = GC.GetAllocatedBytesForCurrentThread();
			for (int i = 0; i < iterations; i++)
				slider.Value = 4;
			long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

			// Allow boxes for the requested and coerced values, but not the dictionary key.
			int boxedDoubleSize = 2 * IntPtr.Size + sizeof(double);
			Assert.InRange(allocated, 0L, 2L * boxedDoubleSize * iterations);
			slider.StepSize = null;
			Assert.Equal(4d, slider.Value);
		}

		[Fact]
		public void ReentrantClrWriteOfProjectedValueReplacesPendingRawRequest()
		{
			var slider = new Slider(0, 10, 6) { StepSize = 3 };
			slider.PropertyChanging += (_, e) =>
			{
				if (e.PropertyName == nameof(Slider.Value) && slider.Value == 6)
					slider.Value = 3;
			};

			slider.Value = 4;
			Assert.Equal(3d, slider.Value);
			slider.SetValue(Slider.ValueProperty, 8d, SetterSpecificity.VisualStateSetter);
			Assert.Equal(9d, slider.Value);
			slider.ClearValue(Slider.ValueProperty, SetterSpecificity.VisualStateSetter);
			slider.StepSize = null;

			Assert.Equal(3d, slider.Value);
		}

		[Fact]
		public void DenseGridInputDoesNotSnapTwice()
		{
			const double min = 1_000_000_000;
			var slider = new Slider(min, min + 10, min) { StepSize = 0.000001 };
			Assert.True(SliderSteps.TryCreate(slider, out var steps));

			Measure(repeatSnap: false);
			Measure(repeatSnap: true);
			long inputBytes = Measure(repeatSnap: false);
			long repeatedSnapBytes = Measure(repeatSnap: true);

			Assert.Equal(min + 7.654321, slider.Value);
			Assert.True(inputBytes > 0 && inputBytes < repeatedSnapBytes * 3 / 4,
				$"Input allocated {inputBytes} bytes compared with {repeatedSnapBytes} bytes for two snaps.");

			long Measure(bool repeatSnap)
			{
				long minimumBytes = long.MaxValue;
				for (int attempt = 0; attempt < 3; attempt++)
				{
					long before = GC.GetAllocatedBytesForCurrentThread();
					for (int i = 0; i < 100; i++)
					{
						double stop = steps.AtPosition(i % 2 == 0 ? 0.12345678 : 0.76543212);
						if (repeatSnap)
							((ISteppedSlider)slider).SetStepValue(stop);
						else
							steps.ApplyInput(null, stop);
					}
					minimumBytes = Math.Min(minimumBytes, GC.GetAllocatedBytesForCurrentThread() - before);
				}
				return minimumBytes;
			}
		}

		[Fact]
		public void DenseGridDirectionalInputPassesTheGridThatSelectedTheStop()
		{
			const double min = 1_000_000_000;
			var slider = new DirectionalInputProbe(min, min + 10, min + 5) { StepSize = 0.000001 };

			Assert.True(SliderSteps.TryMove(slider, 1));
			Assert.Equal(min + 5.000001, slider.SelectedStop);
			Assert.True(slider.InputGrid.MatchesExactGrid(slider));
		}

		sealed class DirectionalInputProbe(double min, double max, double value) : Slider(min, max, value), ISteppedSlider
		{
			public double SelectedStop { get; private set; }
			public SliderSteps InputGrid { get; private set; }

			void ISteppedSlider.SetStepValue(double value, SliderSteps steps)
			{
				SelectedStop = value;
				InputGrid = steps;
			}
		}

		[Fact]
		public void DenseGridBindingEchoDoesNotSnapAgain()
		{
			const double min = 1_000_000_000;
			const double max = min + 10;
			var source = new EchoingSliderSource { Value = min };
			var slider = new Slider(min, max, min) { StepSize = 0.000001 };
			slider.SetBinding(Slider.ValueProperty, new Binding(nameof(source.Value), source: source));
			Assert.True(SliderSteps.TryCreate(slider, out var steps));
			double first = steps.AtPosition(0.12345678);
			double second = steps.AtPosition(0.76543212);

			Measure(max, min);
			Measure(first, second);
			long endPointBytes = Measure(max, min);
			long interiorBytes = Measure(first, second);

			Assert.Equal(second, slider.Value);
			Assert.Equal(second, source.Value);
			Assert.True(interiorBytes <= endPointBytes + 1024,
				$"Interior input allocated {interiorBytes} bytes compared with {endPointBytes} bytes for endpoints.");

			long Measure(double firstStop, double secondStop)
			{
				long minimumBytes = long.MaxValue;
				for (int attempt = 0; attempt < 3; attempt++)
				{
					int reads = source.Reads;
					long before = GC.GetAllocatedBytesForCurrentThread();
					for (int i = 0; i < 100; i++)
						steps.ApplyInput(null, i % 2 == 0 ? firstStop : secondStop);
					minimumBytes = Math.Min(minimumBytes, GC.GetAllocatedBytesForCurrentThread() - before);
					Assert.Equal(100, source.Reads - reads);
				}
				return minimumBytes;
			}
		}

		[Fact]
		public void UnequalNativeBindingEchoSnapsAndRetainsTheNormalizedRequest()
		{
			const double min = 1_000_000_000;
			double unit = Math.BitIncrement(min) - min;
			double stop = min + 4 * unit;
			double normalized = min + 5 * unit;
			var source = new EchoingSliderSource { Value = min, Normalize = value => value == stop ? normalized : value };
			var slider = new Slider(min, min + 10 * unit, min) { StepSize = 4 * unit };
			slider.SetBinding(Slider.ValueProperty, new Binding(nameof(source.Value), source: source));
			Assert.True(SliderSteps.TryCreate(slider, out var steps));

			steps.ApplyInput(null, steps.Snap(stop));

			Assert.Equal(normalized, source.Value);
			Assert.Equal(stop, slider.Value);

			slider.StepSize = null;
			Assert.Equal(normalized, slider.Value);
		}

		sealed class EchoingSliderSource : INotifyPropertyChanged
		{
			static readonly PropertyChangedEventArgs s_valueChanged = new(nameof(Value));
			double _value;

			public int Reads { get; private set; }
			public Func<double, double> Normalize { get; init; }
			public event PropertyChangedEventHandler PropertyChanged;

			public double Value
			{
				get
				{
					Reads++;
					return _value;
				}
				set
				{
					_value = Normalize?.Invoke(value) ?? value;
					PropertyChanged?.Invoke(this, s_valueChanged);
				}
			}
		}

		[Theory]
		[InlineData(8, 1, 10, 4, 9)]
		[InlineData(10, 0, 16, 4, 12)]
		[InlineData(4, 0, 10, 8, 8)]
		public void NativeInputResnapsWhenTheGridChanges(int stop, int newMin, int newMax, int newWidth, int expected)
		{
			const double min = 1_000_000_000;
			double unit = Math.BitIncrement(min) - min;
			var slider = new Slider(min, min + 10 * unit, min) { StepSize = 4 * unit };
			Assert.True(SliderSteps.TryCreate(slider, out var steps));
			double selection = steps.Snap(min + stop * unit);

			slider.Minimum = min + newMin * unit;
			slider.Maximum = min + newMax * unit;
			slider.StepSize = newWidth * unit;
			steps.ApplyInput(null, selection);

			Assert.Equal(min + expected * unit, slider.Value);
		}

		[Fact]
		public void NativeInputCoercesAfterReentrantGridChange()
		{
			const double min = 1_000_000_000;
			double unit = Math.BitIncrement(min) - min;
			var slider = new Slider(min, min + 10 * unit, min) { StepSize = 4 * unit };
			Assert.True(SliderSteps.TryCreate(slider, out var steps));
			slider.ValueChanged += (_, e) =>
			{
				if (e.NewValue == min + 4 * unit)
					slider.StepSize = 8 * unit;
			};

			steps.ApplyInput(null, steps.Snap(min + 4 * unit));

			Assert.Equal(min + 8 * unit, slider.Value);
		}

		[Fact]
		public void NativeInputBindingEchoCoercesAfterReentrantGridChange()
		{
			const double min = 1_000_000_000;
			double unit = Math.BitIncrement(min) - min;
			var source = new EchoingSliderSource { Value = min };
			var slider = new Slider(min, min + 10 * unit, min) { StepSize = 4 * unit };
			slider.SetBinding(Slider.ValueProperty, new Binding(nameof(source.Value), source: source));
			Assert.True(SliderSteps.TryCreate(slider, out var steps));
			slider.PropertyChanging += (_, e) =>
			{
				if (e.PropertyName == nameof(Slider.Value) && slider.StepSize == 4 * unit)
					slider.StepSize = 8 * unit;
			};
			var changes = new List<double>();
			slider.ValueChanged += (_, e) => changes.Add(e.NewValue);

			steps.ApplyInput(null, steps.Snap(min + 4 * unit));

			Assert.Equal(new[] { min + 4 * unit, min + 8 * unit }, changes);
			Assert.Equal(min + 8 * unit, source.Value);
			Assert.Equal(min + 8 * unit, slider.Value);
		}

		[Fact]
		public void DenseGridUsesNewBoundsAndStepAfterChanges()
		{
			const double min = 1_000_000_000;
			double unit = Math.BitIncrement(min) - min;
			var slider = new Slider(min, min + 10, min + 3 * unit) { StepSize = 4 * unit };
			Assert.Equal(min + 4 * unit, slider.Value);

			slider.StepSize = 8 * unit;
			Assert.Equal(min, slider.Value);

			slider.Value = min + 7 * unit;
			slider.Minimum = min + 2 * unit;
			Assert.Equal(min + 10 * unit, slider.Value);

			slider.Maximum = min + 9 * unit;
			Assert.Equal(min + 9 * unit, slider.Value);
		}

		[Fact]
		public void StepChangesAndUserInputPreserveTwoWayValueBinding()
		{
			var source = new Slider(0, 10, 4);
			var target = new Slider(0, 10, 0) { StepSize = 3 };
			target.SetBinding(Slider.ValueProperty, new Binding(nameof(Slider.Value), source: source));

			Assert.Equal(3, target.Value);
			SliderSteps.TryMove(target, 1);
			Assert.Equal(6, source.Value);
			target.StepSize = 4;
			Assert.Equal(8, target.Value);
			Assert.Equal(8, source.Value);
			target.StepSize = null;
			Assert.Equal(6, target.Value);
			Assert.Equal(6, source.Value);
			target.StepSize = 4;
			source.Value = 3;
			Assert.Equal(4, target.Value);
		}

		[Fact]
		public void ContinuousSliderKeepsClampedBindingEchoAsRequest()
		{
			var source = new Slider(0, 100, 3);
			var target = new Slider(0, 10, 3);
			target.SetBinding(Slider.ValueProperty, new Binding(nameof(Slider.Value), source: source));
			var changes = new List<double>();
			target.ValueChanged += (_, e) => changes.Add(e.NewValue);

			target.Value = 20;
			Assert.Equal(10d, source.Value);
			Assert.Equal(10d, target.Value);

			target.Maximum = 30;
			Assert.Equal(10d, source.Value);
			Assert.Equal(10d, target.Value);
			Assert.Equal(10d, Assert.Single(changes));
		}

		[Fact]
		public void ContinuousSliderRestoresTwoWayBoundValueWhenRangeExpands()
		{
			var source = new Slider(0, 100, 20);
			var target = new Slider(0, 100, 20);
			target.SetBinding(Slider.ValueProperty, new Binding(nameof(Slider.Value), source: source));
			var changes = new List<double>();
			target.ValueChanged += (_, e) => changes.Add(e.NewValue);

			target.Maximum = 10;
			Assert.Equal(10d, target.Value);
			Assert.Equal(10d, source.Value);

			target.Maximum = 100;
			Assert.Equal(20d, target.Value);
			Assert.Equal(20d, source.Value);
			Assert.Equal(new[] { 10d, 20d }, changes);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ContinuousSliderRestoresRequestWhenTwoWaySourceNormalizesValue(bool previouslyStepped)
		{
			var source = new NormalizingSliderSource { Value = 18 };
			var target = new Slider(0, 100, source.Value);
			target.SetBinding(Slider.ValueProperty, new Binding(nameof(source.Value), source: source));
			if (previouslyStepped)
			{
				target.StepSize = 3;
				target.StepSize = null;
			}
			var changes = new List<double>();
			target.ValueChanged += (_, e) => changes.Add(e.NewValue);

			target.Maximum = 10;
			Assert.Equal(9d, source.Value);
			Assert.Equal(9d, target.Value);

			target.Maximum = 100;
			Assert.Equal(18d, source.Value);
			Assert.Equal(18d, target.Value);
			Assert.Equal(18d, changes[^1]);
		}

		sealed class NormalizingSliderSource : INotifyPropertyChanged
		{
			double _value;

			public event PropertyChangedEventHandler PropertyChanged;

			public double Value
			{
				get => _value;
				set
				{
					double normalized = Math.Floor(value / 3) * 3;
					if (_value == normalized)
						return;

					_value = normalized;
					PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
				}
			}
		}

		[Fact]
		public void ContinuousRangeRecoercionRestoresOriginalRequestAfterReentrantWrite()
		{
			var slider = new Slider(0, 100, 20);
			var changes = new List<double>();
			slider.ValueChanged += (_, e) =>
			{
				changes.Add(e.NewValue);
				if (e.NewValue == 10)
					slider.Value = 7;
			};

			slider.Maximum = 10;
			Assert.Equal(7d, slider.Value);

			slider.Maximum = 100;
			Assert.Equal(20d, slider.Value);
			Assert.Equal(new[] { 10d, 7d, 20d }, changes);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ContinuousRangeRecoercionKeepsRequestAfterNestedBoundsChange(bool setAgain)
		{
			var slider = new Slider(0, 100, 20);
			var changes = new List<double>();
			slider.ValueChanged += (_, e) =>
			{
				changes.Add(e.NewValue);
				if (e.NewValue == 10)
				{
					slider.Minimum = 1;
					slider.Value = 7;
					if (setAgain)
						slider.Value = 8;
				}
			};

			slider.Maximum = 10;
			double expected = setAgain ? 8d : 7d;
			Assert.Equal(expected, slider.Value);
			slider.Maximum = 100;

			Assert.Equal(expected, slider.Value);
			Assert.Equal(setAgain ? new[] { 10d, 7d, 8d } : new[] { 10d, 7d }, changes);
		}

		[Fact]
		public void ContinuousRangeRecoercionKeepsNewRequestWhenCallbackEnablesStepping()
		{
			var slider = new Slider(0, 100, 20);
			slider.ValueChanged += (_, e) =>
			{
				if (e.NewValue == 10 && slider.StepSize is null)
				{
					slider.StepSize = 3;
					slider.Value = 7;
				}
			};

			slider.Maximum = 10;
			Assert.Equal(6d, slider.Value);

			slider.StepSize = null;
			Assert.Equal(7d, slider.Value);
		}

		[Fact]
		public void ThrowingStepRecoercionDoesNotBlockLaterValueWrites()
		{
			var slider = new Slider(0, 10, 4);
			EventHandler<ValueChangedEventArgs> subscriber = (_, _) => throw new InvalidOperationException();
			slider.ValueChanged += subscriber;

			Assert.Throws<InvalidOperationException>(() => slider.StepSize = 3);
			Assert.Equal(3d, slider.Value);

			slider.ValueChanged -= subscriber;
			slider.Value = 6;
			Assert.Equal(6d, slider.Value);
			slider.StepSize = 4;
			Assert.Equal(8d, slider.Value);
		}

		[Fact]
		public void DeferredStepChangeRetainsTheRequestAcrossATwoWayBindingEcho()
		{
			var source = new Slider(0, 10, 3);
			var target = new Slider(0, 10, 3) { StepSize = 3 };
			target.SetBinding(Slider.ValueProperty, new Binding(nameof(Slider.Value), source: source));
			target.ValueChanged += (_, e) =>
			{
				if (e.NewValue == 6d && target.StepSize == 3)
					target.StepSize = 4;
			};

			target.Value = 6;
			Assert.Equal(8d, target.Value);
			Assert.Equal(8d, source.Value);

			target.StepSize = null;
			Assert.Equal(6d, target.Value);
			Assert.Equal(6d, source.Value);
		}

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
