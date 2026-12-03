using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls.Core.UnitTests;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.UnitTests;
using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public class TargetTypeConversionsViewModel : INotifyPropertyChanged
{
	int _count = 5;
	Color _swatch = Colors.Blue;
	TargetTypeConversionsNullableTint _nullableTint = new(true);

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

	public List<string> Items { get; } = ["a", "b"];

	public TargetTypeConversionsTint Tint { get; } = new TargetTypeConversionsDerivedTint();

	public TargetTypeConversionsNullableTint NullableTint
	{
		get => _nullableTint;
		set { _nullableTint = value; OnPropertyChanged(); }
	}

	public event PropertyChangedEventHandler PropertyChanged;

	void OnPropertyChanged([CallerMemberName] string name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public class TargetTypeConversionsTint
{
	public static implicit operator Brush(TargetTypeConversionsTint tint) => Brush.Red;
}

public sealed class TargetTypeConversionsDerivedTint : TargetTypeConversionsTint
{
	public static implicit operator Brush(TargetTypeConversionsDerivedTint tint) => Brush.Blue;
}

public sealed class TargetTypeConversionsDerivedPaint : SolidPaint
{
	public static implicit operator Brush(TargetTypeConversionsDerivedPaint paint) => Brush.Blue;
}

public sealed class TargetTypeConversionsNullableTint(bool canConvert)
{
	readonly bool _canConvert = canConvert;

	public static implicit operator Brush(TargetTypeConversionsNullableTint tint) => tint._canConvert ? Brush.Blue : null;
}

public class TargetTypeConversionsPassThrough : IValueConverter
{
	public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) => value;
	public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) => value;
}

public class TargetTypeConversionsFirstValue : IMultiValueConverter
{
	public object Convert(object[] values, Type targetType, object parameter, System.Globalization.CultureInfo culture) => values[0];
	public object[] ConvertBack(object value, Type[] targetTypes, object parameter, System.Globalization.CultureInfo culture) => null;
}

// BindableProperty<T>.Create is strict: object writes must already have the property type.
public class TargetTypeConversionsStrictView : View
{
	public static readonly BindableProperty FillProperty = BindableProperty<Brush>.Create(nameof(Fill), typeof(TargetTypeConversionsStrictView));
	public static readonly BindableProperty SizeProperty = BindableProperty<double>.Create(nameof(Size), typeof(TargetTypeConversionsStrictView));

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

public partial class TargetTypeConversions : ContentPage
{
	public TargetTypeConversions() => InitializeComponent();

	[Collection("Xaml Inflation")]
	public class Tests : IDisposable
	{
		public Tests()
		{
			Application.SetCurrentApplication(new MockApplication());
			DispatcherProvider.SetCurrent(new DispatcherProviderStub());
			Application.Current.Resources["AppColor"] = Colors.Green;
			Application.Current.Resources["AppPadding"] = 6d;
			Application.Current.Resources["ThemePaint"] = new SolidPaint { Color = Colors.Red };
			Application.Current.Resources["DerivedPaint"] = new TargetTypeConversionsDerivedPaint { Color = Colors.Red };
			Application.Current.UserAppTheme = AppTheme.Light;
		}

		public void Dispose()
		{
			AppInfo.SetCurrent(null);
			Application.SetCurrentApplication(null);
			DispatcherProvider.SetCurrent(null);
		}

		static TargetTypeConversions Create(XamlInflator inflator)
		{
			var page = new TargetTypeConversions(inflator) { BindingContext = new TargetTypeConversionsViewModel() };
#pragma warning disable CS0618 // Type or member is obsolete
			Application.Current.MainPage = page;
#pragma warning restore CS0618
			return page;
		}

		static void AssertBrush(Color expected, Brush brush)
			=> Assert.Equal(expected, Assert.IsAssignableFrom<SolidColorBrush>(brush).Color);

		static Type BindingTargetType(BindableObject target, BindableProperty property)
		{
			var binding = target.GetContext(property).Bindings.GetValue();
			return binding.GetType().GetGenericArguments()[1];
		}

		[Theory]
		[XamlInflatorData]
		internal void ResourceValuesAreConvertedToThePropertyType(XamlInflator inflator)
		{
			var page = Create(inflator);

			AssertBrush(Colors.Red, page.styledBorder.Stroke);
			Assert.Equal(new Thickness(4), page.styledBorder.Padding);
			AssertBrush(Colors.Green, page.appResourceBorder.Stroke);
			Assert.Equal(new Thickness(6), page.appResourceBorder.Padding);
			AssertBrush(Colors.Red, page.localBorder.Stroke);
			Assert.Equal(new Thickness(4), page.localBorder.Padding);
			AssertBrush(Colors.Green, page.themedBorder.Stroke);

			Application.Current.UserAppTheme = AppTheme.Dark;
			AssertBrush(Colors.Green, page.styledBorder.Stroke);
			AssertBrush(Colors.Red, page.themedBorder.Stroke);
		}

		[Theory]
		[XamlInflatorData]
		internal void BindingsConvertToThePropertyType(XamlInflator inflator)
		{
			var page = Create(inflator);
			var vm = (TargetTypeConversionsViewModel)page.BindingContext;

			Assert.Equal("5", page.countLabel.Text);
			Assert.Equal("5", page.oneWayLabel.Text);
			Assert.Equal("#5", page.formattedLabel.Text);
			Assert.Equal("5", page.countEntry.Text);
			Assert.Equal(5d, page.slider.Value);
			AssertBrush(Colors.Blue, page.swatchBox.Background);
			Assert.Equal(vm.Items, page.items.ItemsSource);

			vm.Count = 6;
			vm.Swatch = Colors.Yellow;
			Assert.Equal("6", page.countLabel.Text);
			Assert.Equal("6", page.oneWayLabel.Text);
			Assert.Equal(6d, page.slider.Value);
			AssertBrush(Colors.Yellow, page.swatchBox.Background);

			// A null source stays null, it isn't converted to Brush.Default.
			vm.Swatch = null;
			Assert.Null(page.swatchBox.Background);

			// TwoWay bindings write back in the type of the source, rounding as Convert.ChangeType does.
			page.countEntry.Text = "7";
			Assert.Equal(7, vm.Count);
			page.slider.Value = 9;
			Assert.Equal(9, vm.Count);
			Assert.Equal("9", page.countLabel.Text);
			page.slider.Value = 2.5;
			Assert.Equal(2, vm.Count);
		}

		[Fact]
		internal void ThemeBindingReevaluatesMutablePaint()
		{
			var page = Create(XamlInflator.SourceGen);
			AssertBrush(Colors.Red, page.themePaintBox.Background);

			((SolidPaint)Application.Current.Resources["ThemePaint"]).Color = Colors.Blue;
			Application.Current.UserAppTheme = AppTheme.Dark;
			AssertBrush(Colors.Black, page.themePaintBox.Background);
			Application.Current.UserAppTheme = AppTheme.Light;
			AssertBrush(Colors.Blue, page.themePaintBox.Background);
		}

		[Theory]
		[XamlInflatorData]
		internal void ImplicitConversionsUseOperatorsOfTheRuntimeType(XamlInflator inflator)
		{
			var page = Create(inflator);
			AssertBrush(Colors.Blue, page.derivedPaintBox.Background);
			AssertBrush(Colors.Blue, page.polymorphicBox.Background);
		}

		[Theory]
		[XamlInflatorData]
		internal void NullOperatorResultDoesNotReplaceThePreviousValue(XamlInflator inflator)
		{
			var page = Create(inflator);
			var vm = (TargetTypeConversionsViewModel)page.BindingContext;
			AssertBrush(Colors.Blue, page.nullableConversionBox.Background);

			vm.NullableTint = new(false);
			AssertBrush(Colors.Blue, page.nullableConversionBox.Background);

			vm.NullableTint = null;
			Assert.Null(page.nullableConversionBox.Background);
		}

		[Fact]
		internal void OneWayBindingsAreCompiledToThePropertyType()
		{
			var page = Create(XamlInflator.SourceGen);

			Assert.Equal(typeof(string), BindingTargetType(page.countLabel, Label.TextProperty));
			Assert.Equal(typeof(string), BindingTargetType(page.oneWayLabel, Label.TextProperty));
			Assert.Equal(typeof(Brush), BindingTargetType(page.swatchBox, VisualElement.BackgroundProperty));

			// The getter applies the string format.
			Assert.Equal(typeof(string), BindingTargetType(page.formattedLabel, Label.TextProperty));

			// A derived type needs no conversion. A TwoWay binding is converted when its value is converted back to the
			// source by generated code; parsing the text of an Entry is left to the runtime.
			Assert.Equal(typeof(List<string>), BindingTargetType(page.items, ItemsView.ItemsSourceProperty));
			Assert.Equal(typeof(int), BindingTargetType(page.countEntry, Entry.TextProperty));
			Assert.Equal(typeof(double), BindingTargetType(page.slider, Slider.ValueProperty));
		}

		[Theory]
		[XamlInflatorData]
		internal void RuntimeTypedValuesAreConvertedAsAtRuntime(XamlInflator inflator)
		{
			var page = Create(inflator);
			var vm = (TargetTypeConversionsViewModel)page.BindingContext;

			Assert.Equal("#5", page.formattedLabel.Text);
			AssertBrush(Colors.Blue, page.converterBox.Background);
			AssertBrush(Colors.Green, page.dynamicBox.Background);

			vm.Count = 6;
			vm.Swatch = Colors.Yellow;
			Application.Current.Resources["AppColor"] = Colors.Purple;
			Assert.Equal("#6", page.formattedLabel.Text);
			AssertBrush(Colors.Yellow, page.converterBox.Background);
			AssertBrush(Colors.Purple, page.dynamicBox.Background);

			// A value with no conversion still reaches the runtime's conversion, as before.
			Application.Current.Resources["AppColor"] = Brush.Orange;
			Assert.Same(Brush.Orange, page.dynamicBox.Background);
		}

		[Fact]
		internal void StrictPropertiesAcceptRuntimeTypedValues()
		{
			var page = Create(XamlInflator.SourceGen);
			var vm = (TargetTypeConversionsViewModel)page.BindingContext;

			// A converter's or a MultiBinding's result, and dynamic resources set directly, by a style and by a theme binding.
			AssertBrush(Colors.Blue, page.strictConverted.Fill);
			AssertBrush(Colors.Blue, page.strictMulti.Fill);
			AssertBrush(Colors.Green, page.strictDynamic.Fill);
			AssertBrush(Colors.Green, page.strictStyled.Fill);
			AssertBrush(Colors.Green, page.strictThemeDynamic.Fill);
			Assert.Equal(5d, page.strictTwoWay.Size);

			vm.Swatch = Colors.Yellow;
			Application.Current.Resources["AppColor"] = Colors.Purple;
			AssertBrush(Colors.Yellow, page.strictConverted.Fill);
			AssertBrush(Colors.Yellow, page.strictMulti.Fill);
			AssertBrush(Colors.Purple, page.strictDynamic.Fill);
			AssertBrush(Colors.Purple, page.strictStyled.Fill);
			AssertBrush(Colors.Purple, page.strictThemeDynamic.Fill);

			Application.Current.UserAppTheme = AppTheme.Dark;
			AssertBrush(Colors.Red, page.strictThemeDynamic.Fill);

			// The TwoWay binding writes back in the type of the source.
			page.strictTwoWay.Size = 7;
			Assert.Equal(7, vm.Count);
		}

		[Fact]
		internal void StrictPropertiesDropRuntimeTypedValuesConvertedAtRuntime()
		{
			// Without the generated conversions, a strict property rejects the Colors. A dynamic resource conversion is
			// kept on the property once generated code has set it, so forget any left by other tests.
			TargetTypeConversionsStrictView.FillProperty.ResourceConversion = null;
			var page = Create(XamlInflator.Runtime);

			Assert.Null(page.strictConverted.Fill);
			Assert.Null(page.strictMulti.Fill);
			Assert.Null(page.strictDynamic.Fill);
			Assert.Null(page.strictStyled.Fill);
			Assert.Null(page.strictThemeDynamic.Fill);
		}

		[Fact]
		internal void StrictPropertiesAcceptConvertedValues()
		{
			var page = Create(XamlInflator.SourceGen);
			var vm = (TargetTypeConversionsViewModel)page.BindingContext;

			AssertBrush(Colors.Red, page.strictThemed.Fill);
			AssertBrush(Colors.Blue, page.strictBound.Fill);
			Assert.Equal(5d, page.strictBound.Size);

			Application.Current.UserAppTheme = AppTheme.Dark;
			AssertBrush(Colors.Green, page.strictThemed.Fill);

			vm.Swatch = Colors.Yellow;
			vm.Count = 8;
			AssertBrush(Colors.Yellow, page.strictBound.Fill);
			Assert.Equal(8d, page.strictBound.Size);
		}

		[Fact]
		internal void StrictPropertiesDropBindingValuesConvertedAtRuntime()
		{
			// Without the generated conversion, a strict property rejects the Color of the binding. (The int still gets
			// through, as the binding falls back to Convert.ChangeType.)
			var page = Create(XamlInflator.Runtime);

			Assert.Null(page.strictBound.Fill);
			Assert.Equal(5d, page.strictBound.Size);
		}
	}
}
