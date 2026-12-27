using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Xaml.Diagnostics;
using Microsoft.Maui.Graphics;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	// Intercepted SetBinding calls whose getter returns a value of another type than the target property create a
	// TypedBinding of the type of the property, which converts the value as the runtime would.
	public class TargetTypedBindingTests : BaseTestFixture
	{
		internal sealed class Item : INotifyPropertyChanged
		{
			static readonly PropertyChangedEventArgs s_countChanged = new(nameof(Count));
			int _count = 5;
			double _size = 2.5;
			Color _tint = Colors.Red;
			ThrowingToken _token = new(false);

			public long LargeCount => 9007199254740993L;
			public string Caption => "ready";
			public decimal Price { get; set; } = 5m;
			public HiddenToken Hidden { get; } = new();
			public IPlatformToken PlatformValue { get; } = new PlatformToken { Default = "caption" };
			public WrappedToken WrappedValue { get; } = new();
			public TokenBase BaseValue => WrappedValue;
			public ThrowingToken Token
			{
				get => _token;
				set { _token = value; OnPropertyChanged(); }
			}

			public int Count
			{
				get => _count;
				set { _count = value; PropertyChanged?.Invoke(this, s_countChanged); }
			}

			public double Size
			{
				get => _size;
				set { _size = value; OnPropertyChanged(); }
			}

			public Color Tint
			{
				get => _tint;
				set { _tint = value; OnPropertyChanged(); }
			}

			public event PropertyChangedEventHandler PropertyChanged;

			void OnPropertyChanged([CallerMemberName] string name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
		}

		internal sealed class HiddenToken
		{
			public new string ToString() => "hidden";
		}

		internal sealed class ThrowingToken(bool throws)
		{
			public override string ToString() => throws ? throw new InvalidOperationException("Cannot format token") : "initial";
		}

		internal interface IPlatformToken { }

		internal sealed class PlatformToken : OnPlatform<string>, IPlatformToken { }

		internal class TokenBase { }

		internal sealed class WrappedToken : TokenBase, IWrappedValue
		{
			object IWrappedValue.Value => "base caption";
			Type IWrappedValue.ValueType => typeof(string);
		}

		internal sealed class Target : BindableObject
		{
			public static readonly BindableProperty LevelProperty = BindableProperty.Create(nameof(Level), typeof(double), typeof(Target), -1d);
			public static readonly BindableProperty ValueProperty = BindableProperty.Create(nameof(Value), typeof(double), typeof(Target), -1d, BindingMode.TwoWay);
			public static readonly BindableProperty ReassignedProperty = BindableProperty.Create("Reassigned", typeof(double), typeof(Target), -1d);
			public static readonly BindableProperty ObjectProperty = BindableProperty.Create("Object", typeof(object), typeof(Target));
			public static readonly BindableProperty WrappedDefaultProperty = BindableProperty.Create(
				"WrappedDefault", typeof(object), typeof(Target), new OnPlatform<string> { Default = "loading" });
			public static readonly BindableProperty CreatedDefaultProperty = BindableProperty.Create(
				"CreatedDefault", typeof(object), typeof(Target), defaultValueCreator: static _ => new OnPlatform<string> { Default = "loading" });
			public static readonly BindableProperty StrictBrushProperty = BindableProperty<Brush>.Create("StrictBrush", typeof(Target));
			public static readonly BindableProperty ReassignedBrushProperty = BindableProperty<Brush>.CreateCompatible("ReassignedBrush", typeof(Target));

			static Target()
			{
				ReassignedProperty = BindableProperty.Create("Reassigned", typeof(long), typeof(Target), -1L);
				ReassignedBrushProperty = BindableProperty<Brush>.Create("ReassignedBrush", typeof(Target));
			}

			public double Level => (double)GetValue(LevelProperty);
			public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
		}

		static IBinding AppliedBinding(BindableObject target, BindableProperty property)
			=> target.GetContext(property).Bindings.GetValue();

		// The bindings that the interceptors created before: of the type of the getter, converted by the runtime.
		static TypedBinding<Item, int> CountBinding()
			=> new(static i => (i.Count, true), static (i, v) => i.Count = v, 1, static (Item source, ref TypedBindingListeners listeners) => listeners.Listen(source, nameof(Item.Count)));

		static TypedBinding<Item, double> SizeBinding()
			=> new(static i => (i.Size, true), static (i, v) => i.Size = v, 1, static (Item source, ref TypedBindingListeners listeners) => listeners.Listen(source, nameof(Item.Size)));

		[Fact]
		public void NumberIsConvertedToTheTypeOfTheProperty()
		{
			var item = new Item();
			var label = new Label { BindingContext = item };
			var target = new Target { BindingContext = item };

			label.SetBinding(VisualElement.RotationProperty, static (Item i) => i.Count);
			target.SetBinding(Target.LevelProperty, static (Item i) => i.Count);

			// A slim binding takes a lambda that converts the value of the getter; a property that stores its values boxed
			// needs a TypedBinding.
			Assert.IsType<OneWayBindingSlim<Item, double>>(AppliedBinding(label, VisualElement.RotationProperty));
			Assert.IsType<TypedBinding<Item, double>>(AppliedBinding(target, Target.LevelProperty));
			Assert.Equal(5d, label.Rotation);
			Assert.Equal(5d, target.Level);

			item.Count = 6;
			Assert.Equal(6d, label.Rotation);
			Assert.Equal(6d, target.Level);
		}

		[Fact]
		public void InterceptedRotationUpdatesDoNotAllocate()
		{
			var item = new Item();
			var label = new Label { BindingContext = item };
			label.SetBinding(VisualElement.RotationProperty, static (Item i) => i.Count);
			item.Count = 6;
			Assert.Equal(6d, label.Rotation);

			var before = GC.GetAllocatedBytesForCurrentThread();
			for (var value = 7; value <= 106; value++)
				item.Count = value;
			var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

			Assert.Equal(106d, label.Rotation);
			Assert.Equal(0, allocated);
			GC.KeepAlive(label);
		}

		[Fact]
		public void ReassignedPropertyUsesItsActualTypeWithoutRounding()
		{
			var item = new Item();
			var target = new Target { BindingContext = item };
			target.SetBinding(Target.ReassignedProperty, static (Item i) => i.LargeCount, BindingMode.OneWay);

			Assert.IsType<TypedBinding<Item, long>>(AppliedBinding(target, Target.ReassignedProperty));
			Assert.Equal(item.LargeCount, Assert.IsType<long>(target.GetValue(Target.ReassignedProperty)));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void WrappedDefaultsAreConvertedBeforeTheBindingContextIsSet(bool useCreator)
		{
			var target = new Target();
			var property = useCreator ? Target.CreatedDefaultProperty : Target.WrappedDefaultProperty;
			object notifiedValue = null;
			target.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == property.PropertyName)
					notifiedValue = target.GetValue(property);
			};
			if (useCreator)
				target.SetBinding(Target.CreatedDefaultProperty, static (Item i) => i.Caption, BindingMode.OneWay);
			else
				target.SetBinding(Target.WrappedDefaultProperty, static (Item i) => i.Caption, BindingMode.OneWay);

			Assert.Equal("loading", target.GetValue(property));
			Assert.Equal("loading", notifiedValue);

			target.BindingContext = new Item();
			Assert.Equal("ready", target.GetValue(property));
		}

		[Fact]
		public void InterfaceTypedWrapperIsUnwrappedByTheRuntime()
		{
			var target = new Target { BindingContext = new Item() };
			target.SetBinding(Target.ObjectProperty, static (Item i) => i.PlatformValue, BindingMode.OneWay);

			Assert.Equal("caption", target.GetValue(Target.ObjectProperty));
		}

		[Fact]
		public void SealedWrapperIsUnwrappedByTheRuntime()
		{
			var target = new Target { BindingContext = new Item() };
			target.SetBinding(Target.ObjectProperty, static (Item i) => i.WrappedValue, BindingMode.OneWay);

			Assert.Equal("base caption", target.GetValue(Target.ObjectProperty));
		}

		[Fact]
		public void BaseTypedWrapperIsUnwrappedByTheRuntime()
		{
			var target = new Target { BindingContext = new Item() };
			target.SetBinding(Target.ObjectProperty, static (Item i) => i.BaseValue, BindingMode.OneWay);

			Assert.Equal("base caption", target.GetValue(Target.ObjectProperty));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void StrictBrushPropertyTakesAConvertedColor(bool reassigned)
		{
			var target = new Target { BindingContext = new Item() };
			if (reassigned)
				target.SetBinding(Target.ReassignedBrushProperty, static (Item i) => i.Tint, BindingMode.OneWay);
			else
				target.SetBinding(Target.StrictBrushProperty, static (Item i) => i.Tint, BindingMode.OneWay);

			var property = reassigned ? Target.ReassignedBrushProperty : Target.StrictBrushProperty;
			// The binding converts the color with the operator, so the property never sees a Color.
			Assert.IsType<OneWayBindingSlim<Item, Brush>>(AppliedBinding(target, property));
			Assert.Equal(Colors.Red, Assert.IsAssignableFrom<SolidColorBrush>(target.GetValue(property)).Color);
		}

		[Fact]
		public void CustomFormattingUsesObjectVirtualDispatch()
		{
			var item = new Item();
			var label = new Label { BindingContext = item };
			label.SetBinding(Label.TextProperty, static (Item i) => i.Hidden);

			Assert.Equal(((object)item.Hidden).ToString(), label.Text);
		}

		[Fact]
		public void ThrowingCustomFormattingLeavesThePreviousValue()
		{
			var item = new Item();
			var label = new Label { BindingContext = item };
			label.SetBinding(Label.TextProperty, static (Item i) => i.Token);
			Assert.Equal("initial", label.Text);

			item.Token = new ThrowingToken(true);

			Assert.Equal("initial", label.Text);
		}

		[Fact]
		public void DefaultTwoWayTextBindingUsesRuntimeDecimalWriteBack()
		{
			var item = new Item();
			var entry = new Entry { BindingContext = item };
			entry.SetBinding(Entry.TextProperty, static (Item i) => i.Price);

			Assert.IsType<TypedBinding<Item, decimal>>(AppliedBinding(entry, Entry.TextProperty));
			entry.Text = 12.5m.ToString(CultureInfo.CurrentCulture);
			Assert.Equal(12.5m, item.Price);
		}

		[Theory]
		[InlineData("abc")]
		[InlineData("99999999999")]
		public void RejectedWriteBackReportsConversionFailure(string text)
		{
			var item = new Item();
			var entry = new Entry { BindingContext = item };
			entry.SetBinding(Entry.TextProperty, static (Item i) => i.Count);
			var applied = AppliedBinding(entry, Entry.TextProperty);
			var failures = new List<BindingBaseErrorEventArgs>();
			EventHandler<BindingBaseErrorEventArgs> onFailure = (_, e) =>
			{
				if (ReferenceEquals(e.Binding, applied))
					failures.Add(e);
			};
			var diagnostics = RuntimeFeature.EnableMauiDiagnostics;
			AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics", true);
			BindingDiagnostics.BindingFailed += onFailure;
			try
			{
				entry.Text = text;

				var failure = Assert.Single(failures);
				Assert.Equal(BindingExpression.CannotConvertTypeErrorMessage, failure.Message);
				Assert.Equal(new object[] { text, typeof(int) }, failure.MessageArgs);
				Assert.Equal(5, item.Count);
			}
			finally
			{
				BindingDiagnostics.BindingFailed -= onFailure;
				AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics", diagnostics);
			}
		}

		[Fact]
		public void NumberIsFormattedForAStringProperty()
		{
			var item = new Item();
			var label = new Label { BindingContext = item };
			label.SetBinding(Label.TextProperty, static (Item i) => i.Count);

			Assert.IsType<TypedBinding<Item, string>>(AppliedBinding(label, Label.TextProperty));
			Assert.Equal("5", label.Text);

			item.Count = 6;
			Assert.Equal("6", label.Text);
		}

		[Fact]
		public void ColorIsConvertedToABrushAndNullStaysNull()
		{
			var item = new Item();
			var border = new Border { BindingContext = item };
			border.SetBinding(Border.StrokeProperty, static (Item i) => i.Tint);

			Assert.IsType<OneWayBindingSlim<Item, Brush>>(AppliedBinding(border, Border.StrokeProperty));
			Assert.Equal(Colors.Red, Assert.IsAssignableFrom<SolidColorBrush>(border.Stroke).Color);

			item.Tint = Colors.Blue;
			Assert.Equal(Colors.Blue, Assert.IsAssignableFrom<SolidColorBrush>(border.Stroke).Color);

			item.Tint = null;
			Assert.Null(border.Stroke);
		}

		[Theory]
		[InlineData(7.6)]
		[InlineData(7.5)]
		[InlineData(8.5)]
		[InlineData(-0.5)]
		[InlineData(double.NaN)]
		[InlineData(1e20)]
		public void NumberOfTheTargetIsConvertedBackAsBefore(double targetValue)
		{
			var item = new Item();
			var target = new Target { BindingContext = item };
			target.SetBinding(Target.ValueProperty, static (Item i) => i.Count);
			var expectedItem = new Item();
			var expectedTarget = new Target { BindingContext = expectedItem };
			expectedTarget.SetBinding(Target.ValueProperty, CountBinding());

			Assert.IsType<TypedBinding<Item, int>>(AppliedBinding(target, Target.ValueProperty));
			target.Value = targetValue;
			expectedTarget.Value = targetValue;
			Assert.Equal(expectedItem.Count, item.Count);
			Assert.Equal(expectedTarget.Value, target.Value);
		}

		[Theory]
		[InlineData("8")]
		[InlineData(" 12 ")]
		[InlineData("abc")]
		[InlineData("")]
		[InlineData(null)]
		[InlineData("99999999999")]
		[InlineData("1.5")]
		public void TextIsParsedBackToAnIntegerAsBefore(string text)
		{
			var item = new Item();
			var entry = new Entry { BindingContext = item };
			entry.SetBinding(Entry.TextProperty, static (Item i) => i.Count);
			var expectedItem = new Item();
			var expectedEntry = new Entry { BindingContext = expectedItem };
			expectedEntry.SetBinding(Entry.TextProperty, CountBinding());

			Assert.IsType<TypedBinding<Item, int>>(AppliedBinding(entry, Entry.TextProperty));
			entry.Text = text;
			expectedEntry.Text = text;
			Assert.Equal(expectedItem.Count, item.Count);
			Assert.Equal(expectedEntry.Text, entry.Text);
		}

		[Theory]
		[InlineData("3.25")]
		[InlineData("1.")]
		[InlineData("-0")]
		[InlineData("-0.0")]
		[InlineData("-0.5")]
		[InlineData("abc")]
		[InlineData("")]
		public void TextIsParsedBackToADoubleAsBefore(string text)
		{
			var item = new Item();
			var entry = new Entry { BindingContext = item };
			entry.SetBinding(Entry.TextProperty, static (Item i) => i.Size);
			var expectedItem = new Item();
			var expectedEntry = new Entry { BindingContext = expectedItem };
			expectedEntry.SetBinding(Entry.TextProperty, SizeBinding());

			Assert.IsType<TypedBinding<Item, double>>(AppliedBinding(entry, Entry.TextProperty));
			entry.Text = text;
			expectedEntry.Text = text;
			Assert.Equal(expectedItem.Size, item.Size);
			Assert.Equal(expectedEntry.Text, entry.Text);
		}

		[Fact]
		public void CallsThatNeedTheRuntimeKeepTheBindingOfTheTypeOfTheGetter()
		{
			var label = new Label { BindingContext = new Item() };
			// The runtime catches the FormatException of this format, and shows the unformatted value.
			label.SetBinding(Label.TextProperty, static (Item i) => i.Count, stringFormat: "#{0:Q}");

			Assert.IsType<TypedBinding<Item, int>>(AppliedBinding(label, Label.TextProperty));
			Assert.Equal("5", label.Text);
		}
	}
}
