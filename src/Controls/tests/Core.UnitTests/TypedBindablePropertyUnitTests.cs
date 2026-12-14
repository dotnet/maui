using System;
using System.Collections.Generic;
using System.ComponentModel;
using Microsoft.Maui.Controls.Internals;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class TypedBindablePropertyUnitTests : BaseTestFixture
	{
		class Target : View
		{
			public static readonly List<(double, double)> Changes = new();

			public static readonly BindableProperty<double> ValueProperty = BindableProperty<double>.Create(nameof(Value), typeof(Target), 1.0,
				propertyChanged: (b, o, n) => Changes.Add((o, n)));

			public static readonly BindableProperty<string> TextProperty = BindableProperty<string>.Create(nameof(Text), typeof(Target), "default");

			public static readonly BindableProperty<double> ClampedProperty = BindableProperty<double>.Create(nameof(Clamped), typeof(Target),
				coerceValue: (b, v) => v > 10 ? 10 : v, validateValue: (b, v) => v >= 0);

			public double Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
			public string Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }
			public double Clamped { get => GetValue(ClampedProperty); set => SetValue(ClampedProperty, value); }
		}

		class Source : INotifyPropertyChanged
		{
			double _number;
			public double Number
			{
				get => _number;
				set { _number = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Number))); }
			}

			public Source Child { get; set; }

			public event PropertyChangedEventHandler PropertyChanged;
		}

		static TypedBinding<Source, double> NumberBinding(BindingMode mode = BindingMode.OneWay) =>
			new(s => (s.Number, true), (s, v) => s.Number = v, new[] { new Tuple<Func<Source, object>, string>(s => s, nameof(Source.Number)) }) { Mode = mode };

		public TypedBindablePropertyUnitTests() => Target.Changes.Clear();

		[Fact]
		public void DefaultValueIsReturnedByBothApis()
		{
			var target = new Target();
			Assert.Equal(1.0, target.Value);
			Assert.Equal(1.0, target.GetValue((BindableProperty)Target.ValueProperty));
			Assert.Equal("default", target.Text);
		}

		[Fact]
		public void TypedAndObjectApisShareStorage()
		{
			var target = new Target { Value = 2.5 };
			Assert.Equal(2.5, (double)target.GetValue((BindableProperty)Target.ValueProperty));

			target.SetValue((BindableProperty)Target.ValueProperty, 3.5);
			Assert.Equal(3.5, target.Value);
		}

		[Fact]
		public void CompatibleReadOnlyKeyCoercesAndPreservesReadOnlyAccess()
		{
			var key = BindableProperty<double>.CreateReadOnlyCompatible("Size", typeof(Target), -1,
				coerceValue: (_, value) => double.IsNaN(value) ? 0 : value);
			var property = (BindableProperty<double>)key.BindableProperty;
			var target = new Target();
			var changes = new List<double>();
			target.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == property.PropertyName)
					changes.Add(target.GetValue(property));
			};

			target.SetValueTyped(key, double.NaN);
			Assert.Equal(0, target.GetValue(property));
			target.SetValue(key, 12);
			Assert.Equal(12, target.GetValue(property));
			target.SetValue(property, 20);
			target.SetValue((BindableProperty)property, 30d);
			Assert.Equal(12, target.GetValue(property));
			Assert.Equal(new[] { 0d, 12d }, changes);
			Assert.Throws<ArgumentException>(() => target.SetValueTyped(key, true));
		}

		[Fact]
		public void FrameUpdatesTypedComponentsAndLegacyObservers()
		{
			var target = new Target();
			var names = new List<string>();
			target.PropertyChanged += (_, e) => names.Add(e.PropertyName);
			target.Frame = new Microsoft.Maui.Graphics.Rect(10, 20, 100, 200);

			Assert.Equal(new[] { nameof(View.X), nameof(View.Y), nameof(View.Width), nameof(View.Height) }, names);
			Assert.Equal(10d, target.GetValue(VisualElement.XProperty));
			Assert.Equal(20d, target.GetValue(VisualElement.YProperty));
			Assert.Equal(100d, target.GetValue(VisualElement.WidthProperty));
			Assert.Equal(200d, target.GetValue(VisualElement.HeightProperty));
			target.Frame = new Microsoft.Maui.Graphics.Rect(10, 20, double.NaN, double.NaN);
			Assert.Equal(0, target.Width);
			Assert.Equal(0, target.Height);
		}

		[Theory]
		[InlineData(nameof(VisualElement.X), 10d)]
		[InlineData(nameof(VisualElement.Y), 20d)]
		[InlineData(nameof(VisualElement.Width), 100d)]
		[InlineData(nameof(VisualElement.Height), 200d)]
		public void ReadOnlyBoundsKeepDefaultOneWayToSourceBindings(string name, double expected)
		{
			var property = name switch
			{
				nameof(VisualElement.X) => VisualElement.XProperty,
				nameof(VisualElement.Y) => VisualElement.YProperty,
				nameof(VisualElement.Width) => VisualElement.WidthProperty,
				_ => VisualElement.HeightProperty,
			};
			Assert.Equal(BindingMode.OneWayToSource, property.DefaultBindingMode);
			foreach (bool compiled in new[] { false, true })
			{
				var source = new Source { Number = 999 };
				var target = new Target { BindingContext = source };
				target.SetBinding(property, compiled ? NumberBinding(BindingMode.Default) : new Binding(nameof(Source.Number)));
				target.Frame = new Microsoft.Maui.Graphics.Rect(10, 20, 100, 200);
				Assert.Equal(expected, source.Number);
				source.Number = 500;
				Assert.Equal(expected, target.GetValue(property));
			}
		}

		[Fact]
		public void LayoutStructEqualityMatchesLegacyIncludingNonFiniteValues()
		{
			Compare(new[] { new Thickness(0), new Thickness(-0.0), new Thickness(double.NaN), new Thickness(double.NaN), new Thickness(2, 3), new Thickness(2, 3) });
			Compare(new[] { GridLength.Star, GridLength.Auto, new GridLength(40), new GridLength(40), new GridLength(double.PositiveInfinity), new GridLength(double.PositiveInfinity) });

			static void Compare<T>(T[] values)
			{
				var legacyProperty = BindableProperty.Create("Value", typeof(T), typeof(Target), values[0]);
				var typedProperty = BindableProperty<T>.Create("Value", typeof(Target), values[0]);
				var legacy = new Target();
				var typed = new Target();
				int legacyChanges = 0;
				int typedChanges = 0;
				legacy.PropertyChanged += (_, _) => legacyChanges++;
				typed.PropertyChanged += (_, _) => typedChanges++;
				foreach (var value in values)
				{
					legacy.SetValue(legacyProperty, value);
					typed.SetValue(typedProperty, value);
					Assert.Equal(legacyChanges, typedChanges);
				}
			}
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void ClearingUnsetGridLengthDoesNotNotify(bool column)
		{
			BindableObject definition = column ? new ColumnDefinition() : new RowDefinition();
			var property = column ? ColumnDefinition.WidthProperty : RowDefinition.HeightProperty;
			var source = new GridLengthSource { Value = new GridLength(double.PositiveInfinity) };
			definition.SetBinding(property, new Binding(nameof(GridLengthSource.Value), BindingMode.OneWay, source: source));
			Assert.Equal(double.PositiveInfinity, ((GridLength)definition.GetValue(property)).Value);

			int changing = 0, changed = 0, sizeChanged = 0;
			definition.PropertyChanging += (_, e) => { if (e.PropertyName == property.PropertyName) changing++; };
			definition.PropertyChanged += (_, e) => { if (e.PropertyName == property.PropertyName) changed++; };
			((IDefinition)definition).SizeChanged += (_, _) => sizeChanged++;

			definition.ClearValue(property);
			definition.ClearValue(property);

			Assert.Equal((0, 0, 0), (changing, changed, sizeChanged));
			Assert.Equal(double.PositiveInfinity, ((GridLength)definition.GetValue(property)).Value);
		}

		[Theory]
		[InlineData(true, false)]
		[InlineData(false, false)]
		[InlineData(true, true)]
		[InlineData(false, true)]
		public void ClearingLocalGridLengthRestoresBindingValue(bool column, bool refreshWhileHidden)
		{
			BindableObject definition = column ? new ColumnDefinition() : new RowDefinition();
			var property = column ? ColumnDefinition.WidthProperty : RowDefinition.HeightProperty;
			var source = new GridLengthSource { Value = new GridLength(10) };
			definition.SetBinding(property, new Binding(nameof(GridLengthSource.Value), BindingMode.OneWay, source: source));
			Assert.Equal(new GridLength(10), definition.GetValue(property));
			definition.SetValue(property, new GridLength(20));
			Assert.Equal(new GridLength(20), definition.GetValue(property));
			if (refreshWhileHidden)
			{
				source.Value = new GridLength(10);
				source.NotifyValueChanged();
				Assert.Equal(new GridLength(20), definition.GetValue(property));
			}

			int changing = 0, changed = 0, sizeChanged = 0;
			definition.PropertyChanging += (_, e) => { if (e.PropertyName == property.PropertyName) changing++; };
			definition.PropertyChanged += (_, e) => { if (e.PropertyName == property.PropertyName) changed++; };
			((IDefinition)definition).SizeChanged += (_, _) => sizeChanged++;

			definition.ClearValue(property);
			Assert.Equal(new GridLength(10), definition.GetValue(property));
			Assert.Equal((1, 1, 1), (changing, changed, sizeChanged));

			// An equal value, even in a new box, changes nothing.
			source.Value = new GridLength(10);
			source.NotifyValueChanged();
			Assert.Equal(new GridLength(10), definition.GetValue(property));
			Assert.Equal((1, 1, 1), (changing, changed, sizeChanged));

			// A different value notifies, proving the binding actually refreshed.
			source.Value = new GridLength(30);
			source.NotifyValueChanged();
			Assert.Equal(new GridLength(30), definition.GetValue(property));
			Assert.Equal((2, 2, 2), (changing, changed, sizeChanged));
		}

		[Fact]
		public void ClearingStackedGridLengthOverridesRestoresEachValue()
		{
			var definition = new RowDefinition();
			var property = RowDefinition.HeightProperty;
			definition.SetBinding(property, new Binding(nameof(GridLengthSource.Value), BindingMode.OneWay, source: new GridLengthSource { Value = new GridLength(10) }));
			definition.SetValue(property, new GridLength(20));
			definition.SetValueCore(property, new GridLength(30), SetValueFlags.None, BindableObject.SetValuePrivateFlags.Default, SetterSpecificity.VisualStateSetter);
			Assert.Equal(new GridLength(30), definition.GetValue(property));

			definition.ClearValue(property, SetterSpecificity.VisualStateSetter);
			Assert.Equal(new GridLength(20), definition.GetValue(property));

			definition.ClearValue(property);
			Assert.Equal(new GridLength(10), definition.GetValue(property));
		}

		class GridLengthSource : INotifyPropertyChanged
		{
			public object Value { get; set; }
			public event PropertyChangedEventHandler PropertyChanged;
			public void NotifyValueChanged() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
		}

		[Fact]
		public void TypedPropertyChangedReceivesOldAndNewValuesFromBothApis()
		{
			var target = new Target();
			var names = new List<string>();
			target.PropertyChanged += (s, e) => names.Add(e.PropertyName);

			target.Value = 2;
			target.SetValue((BindableProperty)Target.ValueProperty, 3.0);
			target.Value = 3;

			Assert.Equal(new[] { (1.0, 2.0), (2.0, 3.0) }, Target.Changes);
			Assert.Equal(new[] { "Value", "Value" }, names);
		}

		[Fact]
		public void CoerceAndValidateApply()
		{
			var target = new Target { Clamped = 20 };
			Assert.Equal(10, target.Clamped);

			target.Clamped = -1;
			Assert.Equal(10, target.Clamped);
		}

		[Fact]
		public void ObjectApiDoesNotConvert()
		{
			var target = new Target();
			target.SetValue((BindableProperty)Target.ValueProperty, "5");
			target.SetValue((BindableProperty)Target.ValueProperty, 5);
			Assert.Equal(1.0, target.Value);
		}

		[Fact]
		public void ObjectApiAcceptsAssignableReferenceWithoutConversion()
		{
			var property = BindableProperty<IReadOnlyList<string>>.Create("Items", typeof(Target));
			var target = new Target();
			var items = new[] { "item" };

			target.SetValue((BindableProperty)property, items);

			Assert.Same(items, target.GetValue(property));
			Assert.Same(items, target.GetValue((BindableProperty)property));
		}

		[Fact]
		public void BindingConvertsSourceValue()
		{
			var target = new Target { BindingContext = new Source { Number = 4 } };
			target.SetBinding(Target.TextProperty, new Binding(nameof(Source.Number)));
			Assert.Equal("4", target.Text);
		}

		[Fact]
		public void TwoWayBindingWritesBack()
		{
			var source = new Source { Number = 4 };
			var target = new Target { BindingContext = source };
			target.SetBinding(Target.ValueProperty, new Binding(nameof(Source.Number), BindingMode.TwoWay));
			Assert.Equal(4, target.Value);

			target.Value = 7;
			Assert.Equal(7, source.Number);
		}

		[Fact]
		public void LocalValueWinsOverStyleAndClearFallsBackToIt()
		{
			var target = new Target();
			target.SetValue(Target.ValueProperty, 9);
			var style = new Style(typeof(Target)) { Setters = { new Setter { Property = Target.ValueProperty, Value = 5.0 } } };
			target.Style = style;
			Assert.Equal(9, target.Value);

			target.ClearValue(Target.ValueProperty);
			Assert.Equal(5.0, target.Value);
		}

		[Fact]
		public void ReentrantSetIsDeferredUntilTheOuterSetCompletes()
		{
			var target = new Target();
			target.PropertyChanged += (s, e) =>
			{
				if (target.Value == 2)
					target.Value = 3;
			};

			target.Value = 2;
			Assert.Equal(3, target.Value);
			Assert.Equal(new[] { (1.0, 2.0), (2.0, 3.0) }, Target.Changes);
		}

		[Fact]
		public void ThrowingCallbackDoesNotLeaveThePropertyStuck()
		{
			var target = new Target();
			bool shouldThrow = true;
			target.PropertyChanged += (s, e) =>
			{
				if (shouldThrow)
				{
					shouldThrow = false;
					throw new System.InvalidOperationException();
				}
			};

			Assert.Throws<System.InvalidOperationException>(() => target.Value = 2);
			target.Value = 4;
			Assert.Equal(4, target.Value);
		}
		[Fact]
		public void CompiledBindingPushesSourceChangesToTypedTarget()
		{
			var source = new Source { Number = 4 };
			var target = new Target { BindingContext = source };
			target.SetBinding(Target.ValueProperty, NumberBinding());
			Assert.Equal(4, target.Value);

			source.Number = 6;
			Assert.Equal(6, target.Value);
			Assert.Equal(new[] { (1.0, 4.0), (4.0, 6.0) }, Target.Changes);
		}

		[Fact]
		public void CompiledTwoWayBindingWritesTypedTargetBack()
		{
			var source = new Source { Number = 4 };
			var target = new Target { BindingContext = source };
			target.SetBinding(Target.ValueProperty, NumberBinding(BindingMode.TwoWay));

			target.Value = 8;
			Assert.Equal(8, source.Number);
		}

		[Fact]
		public void CompiledBindingCoercesTypedTarget()
		{
			var target = new Target { BindingContext = new Source { Number = 40 } };
			target.SetBinding(Target.ClampedProperty, NumberBinding());
			Assert.Equal(10, target.Clamped);
		}

		[Fact]
		public void CompiledBindingWithFailingGetterUsesDefaultValue()
		{
			var target = new Target { BindingContext = new Source() };
			target.Value = 3;
			target.SetBinding(Target.ValueProperty, new TypedBinding<Source, double>(s => s.Child is { } child ? (child.Number, true) : (0, false), null, null));
			Assert.Equal(1.0, target.Value);
		}

		[Fact]
		public void LocalValueOverridesCompiledBindingValue()
		{
			var source = new Source { Number = 4 };
			var target = new Target { BindingContext = source };
			target.SetBinding(Target.ValueProperty, NumberBinding());
			target.Value = 2;
			Assert.Equal(2, target.Value);
		}

		[Fact]
		public void CompiledBindingWithConverterStillConverts()
		{
			var target = new Target { BindingContext = new Source { Number = 4 } };
			target.SetBinding(Target.ValueProperty, new TypedBinding<Source, double>(s => (s.Number, true), null, null) { Converter = new DoublingConverter() });
			Assert.Equal(8, target.Value);
		}

		[Theory]
		[InlineData(BindingMode.TwoWay)]
		[InlineData(BindingMode.OneWayToSource)]
		public void CompiledBindingWithConverterConvertsBackFromMatchingTypedTarget(BindingMode mode)
		{
			var source = new Source { Number = 4 };
			var target = new Target { BindingContext = source };
			var binding = NumberBinding(mode);
			binding.Converter = new DoublingConverter();
			target.SetBinding(Target.ValueProperty, binding);

			target.Value = 10;

			Assert.Equal(5, source.Number);
		}

		[Fact]
		public void CompiledBindingWithFallbackUsesFallbackOnMatchingTypedTarget()
		{
			var target = new Target { BindingContext = new Source() };
			target.SetBinding(Target.TextProperty, new TypedBinding<Source, string>(static _ => (null, false), null, null)
			{
				FallbackValue = "fallback"
			});
			Assert.Equal("fallback", target.Text);
		}

		[Fact]
		public void CompiledBindingWithTargetNullValueReplacesNullOnMatchingTypedTarget()
		{
			var target = new Target { BindingContext = new Source() };
			target.SetBinding(Target.TextProperty, new TypedBinding<Source, string>(static _ => (null, true), null, null)
			{
				TargetNullValue = "replacement"
			});
			Assert.Equal("replacement", target.Text);
		}

		[Fact]
		public void CompiledBindingWithStringFormatFormatsMatchingTypedTarget()
		{
			var target = new Target { BindingContext = new Source() };
			target.SetBinding(Target.TextProperty, new TypedBinding<Source, string>(static _ => ("value", true), null, null)
			{
				StringFormat = "formatted: {0}"
			});
			Assert.Equal("formatted: value", target.Text);
		}

		[Fact]
		public void BuiltInPropertyStillConvertsObjectValues()
		{
			var label = new Label();
			label.SetValue(VisualElement.OpacityProperty, 0);
			Assert.Equal(0d, label.Opacity);
			label.SetValue(VisualElement.WidthRequestProperty, 10);
			Assert.Equal(10d, label.GetValue(VisualElement.WidthRequestProperty));
		}

		[Fact]
		public void BuiltInPropertyCoercesThroughBothApis()
		{
			var label = new Label { Opacity = 3 };
			Assert.Equal(1d, label.Opacity);
			label.SetValue(VisualElement.OpacityProperty, -2d);
			Assert.Equal(0d, label.GetValue(VisualElement.OpacityProperty));
		}

		[Fact]
		public void BuiltInPropertyNotifiesAndKeepsObjectView()
		{
			var label = new Label();
			var changed = new List<string>();
			label.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
			label.IsVisible = false;
			Assert.Equal(false, label.GetValue(VisualElement.IsVisibleProperty));
			label.SetValue(VisualElement.IsVisibleProperty, true);
			Assert.True(label.IsVisible);
			Assert.Equal(new[] { nameof(VisualElement.IsVisible), nameof(VisualElement.IsVisible) }, changed);
		}

		[Fact]
		public void BuiltInPropertyWorksWithStylesAndClearValue()
		{
			var label = new Label { Style = new Style(typeof(Label)) { Setters = { new Setter { Property = VisualElement.OpacityProperty, Value = 0.25 } } } };
			Assert.Equal(0.25, label.Opacity);
			label.Opacity = 0.5;
			Assert.Equal(0.5, label.Opacity);
			label.ClearValue(VisualElement.OpacityProperty);
			Assert.Equal(0.25, label.Opacity);
		}

		class NotifyingButton : Button
		{
			public void Notify(string propertyName) => OnPropertyChanged(propertyName);
		}

		class RecordingHandler : HandlerStub
		{
			public List<string> Log { get; set; }

			public override void UpdateValue(string property)
			{
				Log?.Add("handler:" + property);
				// The stub's mapper rejects a null key; custom handlers may accept a broadcast.
				if (property is not null)
					base.UpdateValue(property);
			}
		}

		static (Button, List<string>) ButtonWithRecordingHandler()
		{
			var log = new List<string>();
			var button = new Button { Handler = new RecordingHandler() };
			((RecordingHandler)button.Handler).Log = log;
			button.PropertyChanged += (s, e) =>
			{
				if (e.PropertyName is nameof(View.Opacity) or nameof(View.IsVisible))
					log.Add("changed:" + e.PropertyName);
			};
			return (button, log);
		}

		[Fact]
		public void TypedSetUpdatesHandlerOnceAfterPropertyChanged()
		{
			var (button, log) = ButtonWithRecordingHandler();

			button.Opacity = 0.5;

			Assert.Equal(new[] { "changed:Opacity", "handler:Opacity" }, log);
		}

		[Fact]
		public void NestedTypedSetsUpdateEachHandlerPropertyOnce()
		{
			var (button, log) = ButtonWithRecordingHandler();
			button.PropertyChanged += (s, e) =>
			{
				if (e.PropertyName == nameof(View.Opacity))
					button.IsVisible = false;
			};

			button.Opacity = 0.5;

			Assert.Equal(new[] { "changed:Opacity", "changed:IsVisible", "handler:Visibility", "handler:IsVisible", "handler:Opacity" }, log);
		}

		[Fact]
		public void DeeplyNestedSetsUpdateEachHandlerPropertyOnce()
		{
			var log = new List<string>();
			var button = new Button { Handler = new RecordingHandler() };
			((RecordingHandler)button.Handler).Log = log;
			button.PropertyChanged += (s, e) =>
			{
				switch (e.PropertyName)
				{
					case nameof(View.Opacity):
						log.Add("changed:Opacity");
						if (button.Opacity == 0.5)
							button.Rotation = 20;
						break;
					case nameof(View.Rotation):
						log.Add("changed:Rotation");
						button.Scale = 2;
						break;
					case nameof(View.Scale):
						log.Add("changed:Scale");
						button.RotationX = 30;
						break;
					case nameof(View.RotationX):
						log.Add("changed:RotationX");
						button.Opacity = 0.25;
						break;
				}
			};

			button.Opacity = 0.5;

			Assert.Equal(new[]
			{
				"changed:Opacity", "changed:Rotation", "changed:Scale", "changed:RotationX",
				"handler:RotationX", "handler:Scale", "handler:Rotation", "handler:Opacity",
				"changed:Opacity", "handler:Opacity",
			}, log);
			Assert.Equal(0.25, button.Opacity);
		}

		[Fact]
		public void NestedSetDoesNotKeepTrackingStateAfterItCompletes()
		{
			var (button, _) = ButtonWithRecordingHandler();
			var nestedDepth = 0;
			button.PropertyChanged += (s, e) =>
			{
				if (e.PropertyName == nameof(View.Opacity))
					button.IsVisible = !button.IsVisible;
				else if (e.PropertyName == nameof(View.IsVisible))
					nestedDepth = BindableObject.OuterPropertySetNotificationCount;
			};

			button.Opacity = 0.5;

			Assert.Equal(1, nestedDepth);
			AssertOuterPropertySetNotificationsCleared();
		}

		[Fact]
		public void ThrowingNestedSetDoesNotKeepTrackingState()
		{
			var (button, log) = ButtonWithRecordingHandler();
			var shouldThrow = true;
			button.PropertyChanged += (s, e) =>
			{
				if (e.PropertyName == nameof(View.Opacity))
					button.IsVisible = false;
				else if (e.PropertyName == nameof(View.IsVisible) && shouldThrow)
				{
					Assert.Equal(1, BindableObject.OuterPropertySetNotificationCount);
					throw new InvalidOperationException();
				}
			};

			Assert.Throws<InvalidOperationException>(() => button.Opacity = 0.5);
			AssertOuterPropertySetNotificationsCleared();

			// Nothing is being set any more, so the next set updates its handler property.
			shouldThrow = false;
			log.Clear();
			button.IsVisible = true;
			Assert.Contains("handler:IsVisible", log);
		}

		static void AssertOuterPropertySetNotificationsCleared()
		{
			Assert.Equal(0, BindableObject.OuterPropertySetNotificationCount);

			var storage = typeof(BindableObject).GetField("t_outerPropertySetNotifications", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
			Assert.NotNull(storage);
			var frames = Assert.IsAssignableFrom<Array>(storage.GetValue(null));
			var owner = frames.GetType().GetElementType().GetProperty("Owner");
			foreach (var frame in frames)
				Assert.Null(owner.GetValue(frame));
		}

		[Fact]
		public void OuterSetOnAnotherElementDoesNotDelayHandlerUpdate()
		{
			var (outer, _) = ButtonWithRecordingHandler();
			var innerLog = new List<string>();
			var innerHandler = new RecordingHandler();
			var inner = new NotifyingButton { Handler = innerHandler };
			innerHandler.Log = innerLog;
			inner.PropertyChanged += (s, e) =>
			{
				innerLog.Add("changed:" + e.PropertyName);
				// Raise Opacity while Scale is active so the lookup reaches outer's Opacity frame.
				if (e.PropertyName == nameof(View.Scale))
					inner.Notify(nameof(View.Opacity));
			};
			outer.PropertyChanged += (s, e) =>
			{
				if (e.PropertyName == nameof(View.Opacity))
					outer.IsVisible = false;
				else if (e.PropertyName == nameof(View.IsVisible))
					inner.Scale = 2;
			};

			outer.Opacity = 0.5;

			Assert.Equal(new[] { "changed:Scale", "changed:Opacity", "handler:Opacity", "handler:Scale" }, innerLog);
		}

		[Fact]
		public void NestedSetsDoNotAllocateTrackingState()
		{
			var button = new Button();
			var toggle = false;
			button.PropertyChanged += (s, e) =>
			{
				if (e.PropertyName == nameof(View.Opacity))
				{
					button.IsVisible = toggle;
					button.Rotation = toggle ? 1 : 2;
				}
			};

			// Opacity, IsVisible and Rotation are typed doubles/bools: with the names tracked inline or on a reused
			// per-thread stack, a nested set allocates nothing.
			var allocated = long.MaxValue;
			for (var attempt = 0; attempt < 6; attempt++)
			{
				var before = GC.GetAllocatedBytesForCurrentThread();
				for (var i = 0; i < 100; i++)
				{
					toggle = !toggle;
					button.Opacity = toggle ? 0.25 : 0.75;
				}

				if (attempt > 0)
					allocated = Math.Min(allocated, GC.GetAllocatedBytesForCurrentThread() - before);
			}

			Assert.Equal(0, allocated);
		}

		[Fact]
		public void TypedCallbackRunsAfterPropertyChangedEvent()
		{
			var target = new Target();
			var log = new List<string>();
			target.PropertyChanged += (s, e) =>
			{
				if (e.PropertyName == nameof(Target.Value))
					log.Add("event:" + Target.Changes.Count);
			};

			target.Value = 3;

			Assert.Equal(new[] { "event:0" }, log);
			Assert.Equal(new[] { (1.0, 3.0) }, Target.Changes);
		}

		[Fact]
		public void BuiltInPropertyFollowsDynamicResourceUntilSetLocally()
		{
			var view = new ContentView();
			view.Resources["opacity"] = 0.3;
			view.SetDynamicResource(VisualElement.OpacityProperty, "opacity");
			Assert.Equal(0.3, view.Opacity);

			view.Resources["opacity"] = 0.4;
			Assert.Equal(0.4, view.Opacity);

			view.Opacity = 0.9;
			view.Resources["opacity"] = 0.2;
			Assert.Equal(0.9, view.Opacity);
			Assert.Equal(0.9, (double)view.GetValue(VisualElement.OpacityProperty));
		}

		[Fact]
		public async System.Threading.Tasks.Task BuiltInPropertiesAnimateAndKeepFinalValue()
		{
			var view = AnimationReadyHandler.Prepare(new View());

			await view.FadeToAsync(0.1);
			await view.TranslateToAsync(100, 50);

			Assert.Equal(0.1, view.Opacity, 3);
			Assert.Equal(100, view.TranslationX);
			Assert.Equal(50, (double)view.GetValue(VisualElement.TranslationYProperty));

			view.Opacity = 0.7;
			Assert.Equal(0.7, view.Opacity);
		}

		[Fact]
		public void BuiltInPropertyFollowsVisualStateSetters()
		{
			var view = new ContentView();
			var group = new VisualStateGroup { Name = "Common" };
			var normal = new VisualState { Name = "Normal" };
			var faded = new VisualState { Name = "Faded" };
			faded.Setters.Add(new Setter { Property = VisualElement.OpacityProperty, Value = 0.25 });
			group.States.Add(normal);
			group.States.Add(faded);
			VisualStateManager.SetVisualStateGroups(view, new VisualStateGroupList { group });

			VisualStateManager.GoToState(view, "Faded");
			Assert.Equal(0.25, view.Opacity);

			VisualStateManager.GoToState(view, "Normal");
			Assert.Equal(1.0, view.Opacity);
		}

		[Fact]
		public void ClearingATypedValueDoesNotBox()
		{
			var target = new Target();
			void SetAndClear()
			{
				target.SetValue(Target.ClampedProperty, 5.0);
				target.ClearValue(Target.ClampedProperty);
			}

			SetAndClear();
			long before = GC.GetAllocatedBytesForCurrentThread();
			for (int i = 0; i < 100; i++)
				SetAndClear();

			Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
			Assert.Equal(0.0, target.GetValue(Target.ClampedProperty));
		}

		[Fact]
		public void RepeatedLegacySliderValueReadsDoNotAllocate()
		{
			var slider = new Slider { Value = 0.25 };
			BindableProperty property = Slider.ValueProperty;
			object value = slider.GetValue(property);
			long before = GC.GetAllocatedBytesForCurrentThread();
			for (int i = 0; i < 100; i++)
				value = slider.GetValue(property);
			long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

			Assert.Equal(0, allocated);
			Assert.Equal(0.25, Assert.IsType<double>(value));
		}

		[Fact]
		public void RepeatedLegacyMaxLinesSetsAndReadsDoNotAllocate()
		{
			var label = new Label { MaxLines = 2 };
			BindableProperty property = Label.MaxLinesProperty;
			object two = 2;
			label.SetValue(property, two);
			object value = label.GetValue(property);

			long before = GC.GetAllocatedBytesForCurrentThread();
			for (int i = 0; i < 100; i++)
			{
				label.SetValue(property, two);
				value = label.GetValue(property);
			}
			long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

			Assert.Equal(0, allocated);
			Assert.Equal(2, Assert.IsType<int>(value));
		}

		[Fact]
		public void LegacyWriteReplacesTheCachedRepresentationOfAnEqualValue()
		{
			var target = new Target { Value = 0d };
			BindableProperty property = Target.ValueProperty;
			Assert.Equal(0L, BitConverter.DoubleToInt64Bits((double)target.GetValue(property)));

			target.SetValue(property, BitConverter.Int64BitsToDouble(long.MinValue));

			Assert.Equal(long.MinValue, BitConverter.DoubleToInt64Bits((double)target.GetValue(property)));
			Assert.Equal(long.MinValue, BitConverter.DoubleToInt64Bits(target.Value));
		}

		[Fact]
		public void LegacyWriteDoesNotRetainACallerOwnedMutableBox()
		{
			var target = new Target();
			var typedProperty = BindableProperty<MutableValue>.Create("Mutable", typeof(Target));
			BindableProperty property = typedProperty;
			object input = new MutableValue { Value = 1 };
			target.SetValue(property, input);
			_ = target.GetValue(property);
			target.SetValue(property, input);

			((IMutableValue)input).SetValue(2);

			Assert.Equal(2, ((MutableValue)input).Value);
			Assert.Equal(1, ((MutableValue)target.GetValue(property)).Value);
			Assert.Equal(1, target.GetValue(typedProperty).Value);
		}

		interface IMutableValue
		{
			void SetValue(int value);
		}

		struct MutableValue : IMutableValue
		{
			public int Value;

			public void SetValue(int value) => Value = value;
		}

		[Fact]
		public void ObjectReadsFollowEveryTypedWrite()
		{
			var target = new Target();
			BindableProperty property = Target.ValueProperty;
			Assert.Equal(1.0, target.GetValue(property));

			target.Value = 2;
			Assert.Equal(2.0, target.GetValue(property));
			Assert.Equal(2.0, target.GetValue(property));

			target.Value = 3;
			Assert.Equal(3.0, target.GetValue(property));

			target.Style = new Style(typeof(Target)) { Setters = { new Setter { Property = property, Value = 4.0 } } };
			Assert.Equal(3.0, target.GetValue(property));

			target.ClearValue(property);
			Assert.Equal(4.0, target.GetValue(property));

			target.Style = null;
			Assert.Equal(1.0, target.GetValue(property));

			target.Text = "a";
			Assert.Equal("a", target.GetValue((BindableProperty)Target.TextProperty));
			target.ClearValue(Target.TextProperty);
			Assert.Equal("default", target.GetValue((BindableProperty)Target.TextProperty));
		}

		[Fact]
		public void RepeatedObjectReadsOfATypedValueDoNotBox()
		{
			var target = new Target { Value = 5 };
			BindableProperty property = Target.ValueProperty;
			object first = target.GetValue(property);

			long before = GC.GetAllocatedBytesForCurrentThread();
			for (int i = 0; i < 100; i++)
				Assert.Same(first, target.GetValue(property));

			Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
		}

		[Fact]
		public void ObjectReadsReturnTheBoxOfTheLastObjectWrite()
		{
			var target = new Target();
			BindableProperty property = Target.ClampedProperty;
			object[] boxes = { 2.0, 3.0 };
			void WriteAndRead(int i)
			{
				target.SetValue(property, boxes[i & 1]);
				Assert.Same(boxes[i & 1], target.GetValue(property));
			}

			// Boxes are kept once the property is read through the object API.
			target.SetValue(property, 1.0);
			target.GetValue(property);
			WriteAndRead(0);
			long before = GC.GetAllocatedBytesForCurrentThread();
			for (int i = 0; i < 100; i++)
				WriteAndRead(i);

			Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
			Assert.Equal(3.0, target.Clamped);
		}

		[Fact]
		public void ObjectWritesBelowTheTwoHighestValuesDoNotBoxAgain()
		{
			var target = new Target();
			BindableProperty property = Target.ClampedProperty;
			target.Clamped = 2;
			target.SetValue(property, 1.0, SetterSpecificity.Trigger);
			object[] boxes = { 3.0, 4.0 };

			target.SetValue(property, boxes[0], SetterSpecificity.FromBinding);
			long before = GC.GetAllocatedBytesForCurrentThread();
			for (int i = 0; i < 100; i++)
				target.SetValue(property, boxes[i & 1], SetterSpecificity.FromBinding);

			Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
			Assert.Equal(1.0, target.Clamped);
			target.ClearValue(property, SetterSpecificity.Trigger);
			Assert.Equal(2.0, target.Clamped);
			target.ClearValue(property);
			Assert.Equal(4.0, target.Clamped);
		}

		interface ICounter
		{
			void Increment();
		}

		struct Counter : ICounter
		{
			public int Value;
			public void Increment() => Value++;
		}

		class CounterTarget : BindableObject
		{
			public static readonly BindableProperty<Counter> CounterProperty = BindableProperty<Counter>.Create("Counter", typeof(CounterTarget));
		}

		[Fact]
		public void ObjectReadsDoNotFollowChangesToTheWrittenBoxOfAStruct()
		{
			var target = new CounterTarget();
			BindableProperty property = CounterTarget.CounterProperty;
			object box = new Counter { Value = 1 };

			target.SetValue(property, box);
			((ICounter)box).Increment();

			Assert.Equal(1, target.GetValue(CounterTarget.CounterProperty).Value);
			Assert.Equal(1, ((Counter)target.GetValue(property)).Value);

			// Writing the changed box back is a real change, not a write of the stored instance.
			target.SetValue(property, box);
			Assert.Equal(2, target.GetValue(CounterTarget.CounterProperty).Value);
			Assert.Equal(2, ((Counter)target.GetValue(property)).Value);
		}

		[Fact]
		public void ObjectAndTypedReadsAgreeAfterNestedWrites()
		{
			var target = new Target();
			BindableProperty property = Target.ValueProperty;
			bool once = true;
			target.PropertyChanging += (_, e) =>
			{
				if (e.PropertyName == nameof(Target.Value) && once)
				{
					once = false;
					target.SetValue(property, 7.0);
				}
			};
			target.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(Target.Value) && target.Value == 7.0)
					target.Value = 8;
			};

			target.SetValue(property, 5.0);
			Assert.Equal(target.Value, (double)target.GetValue(property));

			target.SetValue(property, 9.0);
			Assert.Equal(target.Value, (double)target.GetValue(property));
		}

		[Fact]
		public void WritingBackTheStoredInstanceChangesNothing()
		{
			var target = new Target { Value = 5 };
			BindableProperty property = Target.ValueProperty;
			var notified = new List<string>();
			target.PropertyChanging += (_, e) => notified.Add("changing " + e.PropertyName);
			target.PropertyChanged += (_, e) => notified.Add("changed " + e.PropertyName);

			target.SetValue(property, target.GetValue(property));
			Assert.Empty(notified);
			Assert.Equal(5.0, target.Value);

			target.SetValue(property, 6.0);
			Assert.Equal(new[] { "changing Value", "changed Value" }, notified);
			Assert.Equal(6.0, target.GetValue(property));
		}

		[Fact]
		public void ObjectViewKeepsItsValueWhenALowerSpecificityValueChanges()
		{
			var target = new Target();
			target.Value = 9;

			target.Style = new Style(typeof(Target)) { Setters = { new Setter { Property = Target.ValueProperty, Value = 5.0 } } };
			Assert.Equal(9.0, target.GetValue((BindableProperty)Target.ValueProperty));

			target.Style = null;
			Assert.Equal(9.0, target.GetValue((BindableProperty)Target.ValueProperty));

			target.ClearValue(Target.ValueProperty);
			Assert.Equal(1.0, target.GetValue((BindableProperty)Target.ValueProperty));
		}

		[Fact]
		public void HandlerIsUpdatedAfterAThrowingTypedNotification()
		{
			var (button, log) = ButtonWithRecordingHandler();
			bool shouldThrow = true;
			button.PropertyChanged += (s, e) =>
			{
				if (e.PropertyName == nameof(VisualElement.Opacity) && shouldThrow)
				{
					shouldThrow = false;
					throw new System.InvalidOperationException();
				}
			};

			Assert.Throws<System.InvalidOperationException>(() => button.Opacity = 0.5);
			log.Clear();
			button.Opacity = 0.25;
			Assert.Equal(0.25, button.Opacity);
			Assert.Equal(new[] { "changed:Opacity", "handler:Opacity" }, log);
		}

		class RaisingButton : Button
		{
			public void Raise(string propertyName) => OnPropertyChanged(propertyName);
		}

		[Fact]
		public void ManualPropertyChangedForOuterTypedSetDefersHandlerUpdate()
		{
			var log = new List<string>();
			var button = new RaisingButton { Handler = new RecordingHandler() };
			((RecordingHandler)button.Handler).Log = log;
			bool nest = true;
			button.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(VisualElement.Opacity))
				{
					log.Add("changed:Opacity");
					if (nest)
					{
						nest = false;
						button.Scale = 2;
						log.Add("returned:Scale");
					}
				}
				else if (e.PropertyName == nameof(VisualElement.Scale))
				{
					button.Raise(nameof(VisualElement.Opacity));
				}
			};

			button.Opacity = 0.5;

			Assert.Equal(new[] { "changed:Opacity", "changed:Opacity", "handler:Scale", "returned:Scale", "handler:Opacity" }, log);
		}

		[Fact]
		public void ManualPropertyChangedUpdatesHandlerAfterAThrowingTypedNotification()
		{
			var log = new List<string>();
			var button = new RaisingButton { Handler = new RecordingHandler() };
			((RecordingHandler)button.Handler).Log = log;
			bool shouldThrow = true;
			button.PropertyChanged += (s, e) =>
			{
				if (e.PropertyName == nameof(VisualElement.Opacity) && shouldThrow)
				{
					shouldThrow = false;
					throw new System.InvalidOperationException();
				}
			};

			Assert.Throws<System.InvalidOperationException>(() => button.Opacity = 0.5);
			log.Clear();
			button.Raise(nameof(VisualElement.Opacity));
			Assert.Equal(new[] { "handler:Opacity" }, log);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void CompiledBindingRunsAFailingGetterOnce(bool throws)
		{
			int calls = 0;
			var target = new Target { BindingContext = new Source() };
			target.Value = 3;
			target.SetBinding(Target.ValueProperty, new TypedBinding<Source, double>(s =>
			{
				calls++;
				return throws ? (Array.Empty<double>()[0], true) : (0, false);
			}, null, null));

			Assert.Equal(1, calls);
			Assert.Equal(1.0, target.Value);
		}

		class ObjectTarget : View
		{
			public static readonly BindableProperty<object> ItemProperty = BindableProperty<object>.Create(nameof(Item), typeof(ObjectTarget));

			public object Item { get => GetValue(ItemProperty); set => SetValue(ItemProperty, value); }
		}

		class ObjectSource
		{
			public int Writes;
			object _item = Binding.DoNothing;
			public object Item { get => _item; set { Writes++; _item = value; } }
		}

		[Fact]
		public void CompiledBindingGetterReturningDoNothingLeavesTypedTargetUnchanged()
		{
			var target = new ObjectTarget { Item = "local" };
			target.BindingContext = new ObjectSource();
			target.SetBinding(ObjectTarget.ItemProperty, new TypedBinding<ObjectSource, object>(s => (s.Item, true), null, null));

			Assert.Equal("local", target.Item);
		}

		[Fact]
		public void CompiledTwoWayBindingDoesNotWriteDoNothingToTheSource()
		{
			var source = new ObjectSource { Item = "source" };
			var target = new ObjectTarget { BindingContext = source };
			target.SetBinding(ObjectTarget.ItemProperty, new TypedBinding<ObjectSource, object>(s => (s.Item, true), (s, v) => s.Item = v, null) { Mode = BindingMode.TwoWay });
			source.Writes = 0;

			target.Item = Binding.DoNothing;

			Assert.Equal(0, source.Writes);
			Assert.Equal("source", source.Item);
		}

		class CoercingTarget : View
		{
			public static string Replacement;

			public static readonly BindableProperty<string> TextProperty = BindableProperty<string>.Create("Text", typeof(CoercingTarget),
				coerceValue: (b, v) => Replacement ?? v);
		}

		[Fact]
		public void ObjectWriteKeepsAnEqualButDistinctCoercedInstance()
		{
			var target = new CoercingTarget();
			string written = new string('a', 3);
			CoercingTarget.Replacement = new string('a', 3);
			try
			{
				target.SetValue((BindableProperty)CoercingTarget.TextProperty, written);
				Assert.Same(CoercingTarget.Replacement, target.GetValue((BindableProperty)CoercingTarget.TextProperty));
				Assert.Same(CoercingTarget.Replacement, target.GetValue(CoercingTarget.TextProperty));
			}
			finally
			{
				CoercingTarget.Replacement = null;
			}
		}

		[Fact]
		public void ManualPropertyChangedUpdatesHandlerAfterAThrowingObjectNotification()
		{
			var log = new List<string>();
			var button = new RaisingButton { Handler = new RecordingHandler() };
			((RecordingHandler)button.Handler).Log = log;
			bool shouldThrow = true;
			button.PropertyChanged += (s, e) =>
			{
				if (e.PropertyName == nameof(Button.Text) && shouldThrow)
				{
					shouldThrow = false;
					throw new System.InvalidOperationException();
				}
			};

			Assert.Throws<System.InvalidOperationException>(() => button.Text = "a");
			log.Clear();
			button.Raise(nameof(Button.Text));
			Assert.Equal(new[] { "handler:Text" }, log);
		}

		[Fact]
		public void ManualPropertyChangedUpdatesHandlerAfterACaughtNestedNotificationException()
		{
			var log = new List<string>();
			var button = new RaisingButton { Handler = new RecordingHandler() };
			((RecordingHandler)button.Handler).Log = log;
			bool nest = true;
			button.PropertyChanged += (s, e) =>
			{
				if (e.PropertyName == nameof(Button.Text))
					throw new System.InvalidOperationException();
				if (e.PropertyName == nameof(VisualElement.WidthRequest) && nest)
				{
					nest = false;
					Assert.Throws<System.InvalidOperationException>(() => button.Text = "a");
				}
			};

			button.WidthRequest = 10;
			log.Clear();
			button.Raise(nameof(VisualElement.WidthRequest));

			Assert.Equal(new[] { "handler:WidthRequest" }, log);
		}

		[Fact]
		public void NullPropertyNameBroadcastReachesTheHandler()
		{
			var log = new List<string>();
			var button = new RaisingButton { Handler = new RecordingHandler() };
			((RecordingHandler)button.Handler).Log = log;

			button.Raise(null);

			Assert.Equal(new[] { "handler:" }, log);
		}

		[Fact]
		public void NullPropertyNameBroadcastDuringANestedSetDoesNotThrow()
		{
			var log = new List<string>();
			var button = new RaisingButton { Handler = new RecordingHandler() };
			((RecordingHandler)button.Handler).Log = log;
			button.PropertyChanged += (s, e) =>
			{
				if (e.PropertyName == nameof(VisualElement.WidthRequest))
				{
					button.HeightRequest = 20;
					button.Raise(null);
				}
			};

			button.WidthRequest = 10;

			Assert.Contains("handler:", log);
			Assert.Equal(20, button.HeightRequest);
		}

		[Fact]
		public void DynamicResourceRegisteredDuringPropertyChangingIsClearedByTheManualSet()
		{
			var label = new Label();
			label.Resources["width"] = 20.0;
			bool register = true;
			label.PropertyChanging += (s, e) =>
			{
				if (e.PropertyName == nameof(VisualElement.WidthRequest) && register)
				{
					register = false;
					label.SetDynamicResource(VisualElement.WidthRequestProperty, "width");
				}
			};

			label.WidthRequest = 10;
			Assert.Equal(10, label.WidthRequest);

			label.Resources["width"] = 30.0;
			Assert.Equal(10, label.WidthRequest);
		}

		class ConfigurableDefaultTarget : View
		{
			public static double Default = 14;

			public static readonly BindableProperty<double> SizeProperty = BindableProperty<double>.Create("Size", typeof(ConfigurableDefaultTarget),
				defaultValueCreator: _ => Default);
		}

		class SizeSource : INotifyPropertyChanged
		{
			SizeSource _child;
			public double Size { get; set; }
			public SizeSource Child
			{
				get => _child;
				set { _child = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Child))); }
			}

			public event PropertyChangedEventHandler PropertyChanged;
		}

		[Fact]
		public void CompiledBindingFallsBackToTheDefaultSnapshottedOnFirstApply()
		{
			var source = new SizeSource { Child = new SizeSource { Size = 20 } };
			var target = new ConfigurableDefaultTarget { BindingContext = source };
			ConfigurableDefaultTarget.Default = 14;
			try
			{
				target.SetBinding(ConfigurableDefaultTarget.SizeProperty, new TypedBinding<SizeSource, double>(
					s => s.Child is null ? (0, false) : (s.Child.Size, true), null,
					new[] { new Tuple<Func<SizeSource, object>, string>(s => s, nameof(SizeSource.Child)) }));
				Assert.Equal(20, target.GetValue(ConfigurableDefaultTarget.SizeProperty));

				ConfigurableDefaultTarget.Default = 18;
				source.Child = null;

				Assert.Equal(14, target.GetValue(ConfigurableDefaultTarget.SizeProperty));
			}
			finally
			{
				ConfigurableDefaultTarget.Default = 14;
			}
		}

		class TypedNamePage : ContentPage
		{
			public static readonly BindableProperty<string> NameProperty = BindableProperty<string>.Create(nameof(Name), typeof(TypedNamePage));

			public string Name { get => GetValue(NameProperty); set => SetValue(NameProperty, value); }
		}

		class TypedNameContent : ContentView
		{
			public TypedNameContent()
			{
				Content = new Entry();
				Content.SetBinding(Entry.TextProperty, new Binding("Name", BindingMode.TwoWay, source: RelativeBindingSource.TemplatedParent));
			}
		}

		class NameViewModel : INotifyPropertyChanged
		{
			string _name;
			public string Name
			{
				get => _name;
				set { _name = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name))); }
			}

			public event PropertyChangedEventHandler PropertyChanged;
		}

		[Fact]
		public void TemplatedParentChainingWorksWithATypedPropertyField()
		{
			var viewModel = new NameViewModel { Name = "Jason" };
			var page = new TypedNamePage { BindingContext = viewModel };
			page.ControlTemplate = new ControlTemplate(typeof(TypedNameContent));
			page.SetBinding(TypedNamePage.NameProperty, "Name");

			var entry = ((ContentView)((IElementController)page).LogicalChildren[0]).Content as Entry;
			((IElementController)entry).SetValueFromRenderer(Entry.TextProperty, "Bar");
			viewModel.Name = "Raz";

			Assert.Equal("Raz", page.Name);
			Assert.Equal("Raz", entry.Text);
		}

		class DoublingConverter : IValueConverter
		{
			public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) => (double)value * 2;
			public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) => (double)value / 2;
		}
	}
}
