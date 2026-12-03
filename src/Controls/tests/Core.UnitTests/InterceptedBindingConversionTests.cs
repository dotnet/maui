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

			// The TwoWay binding keeps the source type, and writes back in it.
			Assert.Equal(typeof(int), BindingTargetType(twoWay, StrictView.SizeProperty));
			twoWay.Size = 8;
			Assert.Equal(8, item.Count);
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
