#nullable enable
using System;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.UnitTests;
using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

// A {Binding} with a Converter is a slim binding that converts as the runtime converts for a Binding: with the parameter and
// the current UI culture, a result that the runtime converts to the property's type, and Binding.DoNothing leaving the
// target or the source unchanged.
public partial class SlimBindingConverter : ContentPage
{
	public SlimBindingConverter() => InitializeComponent();

	[Collection("Xaml Inflation")]
	public class Tests : IDisposable
	{
		readonly CultureInfo _culture = CultureInfo.CurrentCulture;
		readonly CultureInfo _uiCulture = CultureInfo.CurrentUICulture;

		public Tests()
		{
			DispatcherProvider.SetCurrent(new DispatcherProviderStub());
			CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
			CultureInfo.CurrentUICulture = new CultureInfo("de-DE");
		}

		public void Dispose()
		{
			CultureInfo.CurrentCulture = _culture;
			CultureInfo.CurrentUICulture = _uiCulture;
			DispatcherProvider.SetCurrent(null);
		}

		[Theory]
		[XamlInflatorData]
		internal void ConvertsAsTheRuntime(XamlInflator inflator)
		{
			var viewModel = new SlimBindingConverterViewModel();
			var page = new SlimBindingConverter(inflator) { BindingContext = viewModel };

			Assert.Equal("3 items de-DE", page.CountLabel.Text);
			Assert.Equal("3  de-DE", page.CountEntry.Text);
			Assert.Equal(1.5, page.RotatedLabel.Rotation);
			Assert.Equal(1.5, page.ScaledLabel.Scale);

			viewModel.Count = 5;
			Assert.Equal("5 items de-DE", page.CountLabel.Text);
			Assert.Equal(2.5, page.RotatedLabel.Rotation);

			// Binding.DoNothing leaves the target unchanged.
			viewModel.Count = -1;
			Assert.Equal("5 items de-DE", page.CountLabel.Text);
			Assert.Equal(2.5, page.RotatedLabel.Rotation);

			page.CountEntry.Text = "7";
			Assert.Equal(7, viewModel.Count);
			// Binding.DoNothing leaves the source unchanged.
			page.CountEntry.Text = "none";
			Assert.Equal(7, viewModel.Count);

			if (inflator == XamlInflator.SourceGen)
			{
				Assert.IsType<ConverterBindingSlim<SlimBindingConverterViewModel, int, string?>>(page.CountLabel.GetContext(Label.TextProperty).Bindings.GetValue());
				Assert.IsType<ConverterBindingSlim<SlimBindingConverterViewModel, int, string?>>(page.CountEntry.GetContext(Entry.TextProperty).Bindings.GetValue());
				Assert.IsType<ConverterBindingSlim<SlimBindingConverterViewModel, int, double>>(page.RotatedLabel.GetContext(VisualElement.RotationProperty).Bindings.GetValue());
			}
		}
	}
}

public class SlimBindingCountConverter : IValueConverter
{
	public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
		=> value is int count && count < 0 ? Binding.DoNothing : $"{value} {parameter} {culture.Name}";

	public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
		=> value is string text && int.TryParse(text, out var count) ? count : Binding.DoNothing;
}

// Returns a string, which the runtime converts to the double of the property.
public class SlimBindingHalfConverter : IValueConverter
{
	public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
		=> value is int count && count < 0 ? Binding.DoNothing : $"{(int)value! / 2.0}";

	public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

public class SlimBindingConverterViewModel : INotifyPropertyChanged
{
	int _count = 3;

	public int Count
	{
		get => _count;
		set { _count = value; OnPropertyChanged(); }
	}

	public event PropertyChangedEventHandler? PropertyChanged;

	void OnPropertyChanged([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
