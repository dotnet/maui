using System;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	// SetBinding calls with a static lambda are intercepted by the binding source generator. When the target property is
	// a static field, the generated binding converts values to the property type itself.
	public class InterceptedBindingConversionTests : BaseTestFixture
	{
		internal class Item : INotifyPropertyChanged
		{
			int _count = 5;
			Color _swatch = Colors.Blue;
			DayOfWeek _day = DayOfWeek.Monday;

			public int Count
			{
				get => _count;
				set { _count = value; OnPropertyChanged(); }
			}

			public Color Swatch
			{
				get => _swatch;
				set { _swatch = value; OnPropertyChanged(); }
			}

			public DayOfWeek Day
			{
				get => _day;
				set { _day = value; OnPropertyChanged(); }
			}

			public event PropertyChangedEventHandler PropertyChanged;

			void OnPropertyChanged([CallerMemberName] string name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
		}

		// BindableProperty<T>.Create is strict: object writes must already have the property type.
		internal class StrictView : View
		{
			public static readonly BindableProperty FillProperty = BindableProperty<Brush>.Create(nameof(Fill), typeof(StrictView));
			public static readonly BindableProperty SizeProperty = BindableProperty<double>.Create(nameof(Size), typeof(StrictView), defaultBindingMode: BindingMode.TwoWay);

			public Brush Fill
			{
				get => (Brush)GetValue(FillProperty);
				set => SetValue(FillProperty, value);
			}

			public double Size
			{
				get => (double)GetValue(SizeProperty);
				set => SetValue(SizeProperty, value);
			}
		}

		// The same properties, created with BindableProperty.Create: the runtime converts the values written to them.
		internal class CompatibleView : View
		{
			public static readonly BindableProperty FillProperty = BindableProperty.Create(nameof(Fill), typeof(Brush), typeof(CompatibleView), defaultBindingMode: BindingMode.TwoWay);
			public static readonly BindableProperty SizeProperty = BindableProperty.Create(nameof(Size), typeof(double), typeof(CompatibleView), defaultBindingMode: BindingMode.TwoWay);

			public Brush Fill
			{
				get => (Brush)GetValue(FillProperty);
				set => SetValue(FillProperty, value);
			}

			public double Size
			{
				get => (double)GetValue(SizeProperty);
				set => SetValue(SizeProperty, value);
			}
		}

		class PassThrough : IValueConverter
		{
			public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value;
			public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => value;
		}

		static Type BindingTargetType(BindableObject target, BindableProperty property)
			=> target.GetContext(property).Bindings.GetValue().GetType().GetGenericArguments()[1];

		static void AssertBrush(Color expected, Brush brush)
			=> Assert.Equal(expected, Assert.IsAssignableFrom<SolidColorBrush>(brush).Color);

		[Fact]
		public void OneWayBindingReturnsThePropertyType()
		{
			var item = new Item();
			var label = new Label { BindingContext = item };
			label.SetBinding(Label.TextProperty, static (Item i) => i.Count);

			Assert.Equal(typeof(string), BindingTargetType(label, Label.TextProperty));
			Assert.Equal("5", label.Text);

			item.Count = 6;
			Assert.Equal("6", label.Text);
		}

		[Fact]
		public void BindingThatReadsTheSourceValueKeepsTheSourceType()
		{
			var label = new Label { BindingContext = new Item() };
			label.SetBinding(Label.TextProperty, static (Item i) => i.Count, stringFormat: "#{0}");

			Assert.Equal(typeof(int), BindingTargetType(label, Label.TextProperty));
			Assert.Equal("#5", label.Text);
		}

		[Fact]
		public void StrictPropertiesAcceptConvertedValues()
		{
			var item = new Item();
			var oneWay = new StrictView { BindingContext = item };
			oneWay.SetBinding(StrictView.FillProperty, static (Item i) => i.Swatch);
			var converted = new StrictView { BindingContext = item };
			converted.SetBinding(StrictView.FillProperty, static (Item i) => i.Swatch, converter: new PassThrough());
			var twoWay = new StrictView { BindingContext = item };
			twoWay.SetBinding(StrictView.SizeProperty, static (Item i) => i.Count);

			AssertBrush(Colors.Blue, oneWay.Fill);
			AssertBrush(Colors.Blue, converted.Fill);
			Assert.Equal(5d, twoWay.Size);

			item.Swatch = Colors.Yellow;
			item.Count = 6;
			AssertBrush(Colors.Yellow, oneWay.Fill);
			AssertBrush(Colors.Yellow, converted.Fill);
			Assert.Equal(6d, twoWay.Size);

			// The TwoWay binding converts the value of the target back to the source type.
			Assert.Equal(typeof(double), BindingTargetType(twoWay, StrictView.SizeProperty));
			twoWay.Size = 8;
			Assert.Equal(8, item.Count);
		}

		[Theory]
		[InlineData(8d)]
		[InlineData(2.5)]
		[InlineData(3.5)]
		[InlineData(-7.5)]
		[InlineData(double.NaN)]
		[InlineData(1e20)]
		public void TwoWayBindingConvertsBackAsAtRuntime(double size)
		{
			var intercepted = new Item();
			var interceptedView = new CompatibleView { BindingContext = intercepted };
			interceptedView.SetBinding(CompatibleView.SizeProperty, static (Item i) => i.Count);
			var runtime = new Item();
			var runtimeView = new CompatibleView { BindingContext = runtime };
			runtimeView.SetBinding(CompatibleView.SizeProperty, new Binding(nameof(Item.Count)));

			Assert.Equal(typeof(double), BindingTargetType(interceptedView, CompatibleView.SizeProperty));
			Assert.Equal(runtimeView.Size, interceptedView.Size);

			interceptedView.Size = size;
			runtimeView.Size = size;
			Assert.Equal(runtime.Count, intercepted.Count);
		}

		[Fact]
		public void TwoWayBindingOfABrushConvertsBackAsAtRuntime()
		{
			var intercepted = new Item();
			var interceptedView = new CompatibleView { BindingContext = intercepted };
			interceptedView.SetBinding(CompatibleView.FillProperty, static (Item i) => i.Swatch);
			var runtime = new Item();
			var runtimeView = new CompatibleView { BindingContext = runtime };
			runtimeView.SetBinding(CompatibleView.FillProperty, new Binding(nameof(Item.Swatch)));

			Assert.Equal(typeof(Brush), BindingTargetType(interceptedView, CompatibleView.FillProperty));
			AssertBrush(Colors.Blue, interceptedView.Fill);
			AssertBrush(Colors.Blue, runtimeView.Fill);

			// A brush isn't converted back to a color.
			interceptedView.Fill = new SolidColorBrush(Colors.Red);
			runtimeView.Fill = new SolidColorBrush(Colors.Red);
			Assert.Equal(Colors.Blue, intercepted.Swatch);
			Assert.Equal(Colors.Blue, runtime.Swatch);

			// A null brush is a null color.
			interceptedView.Fill = null;
			runtimeView.Fill = null;
			Assert.Null(intercepted.Swatch);
			Assert.Null(runtime.Swatch);
		}

		[Fact]
		public void ValuesThatAreFormattedByTheRuntimeAreFormattedByTheGetter()
		{
			var item = new Item();
			var intercepted = new Label { BindingContext = item };
			intercepted.SetBinding(Label.TextProperty, static (Item i) => i.Day);
			var runtime = new Label { BindingContext = item };
			runtime.SetBinding(Label.TextProperty, new Binding(nameof(Item.Day)));

			Assert.Equal(typeof(string), BindingTargetType(intercepted, Label.TextProperty));
			Assert.Equal("Monday", intercepted.Text);
			Assert.Equal(runtime.Text, intercepted.Text);

			item.Day = DayOfWeek.Friday;
			Assert.Equal("Friday", intercepted.Text);
		}

		[Fact]
		public void TwoWayBindingThatParsesTextKeepsTheSourceType()
		{
			var item = new Item();
			var entry = new Entry { BindingContext = item };
			entry.SetBinding(Entry.TextProperty, static (Item i) => i.Count, BindingMode.TwoWay);

			// Parsing text back to the source follows the runtime's rules for text being typed.
			Assert.Equal(typeof(int), BindingTargetType(entry, Entry.TextProperty));
			Assert.Equal("5", entry.Text);
			entry.Text = "12";
			Assert.Equal(12, item.Count);
		}

		[Fact]
		public void OneWayBindingWithAnExplicitModeIsConverted()
		{
			var item = new Item();
			var entry = new Entry { BindingContext = item };
			entry.SetBinding(Entry.TextProperty, static (Item i) => i.Count, BindingMode.OneWay);

			Assert.Equal(typeof(string), BindingTargetType(entry, Entry.TextProperty));
			Assert.Equal("5", entry.Text);
		}

		[Fact]
		public void StrictPropertiesDropValuesConvertedAtRuntime()
		{
			var view = new StrictView { BindingContext = new Item() };
			view.SetBinding(StrictView.FillProperty, new Binding(nameof(Item.Swatch)));

			Assert.Null(view.Fill);
		}
	}
}
