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

// A {Binding} with a StringFormat formats its value in the getter of a slim binding as the runtime formats it for a Binding:
// with the culture that is current when the value is read, and null as an empty string.
public partial class SlimBindingStringFormat : ContentPage
{
	public SlimBindingStringFormat() => InitializeComponent();

	[Collection("Xaml Inflation")]
	public class Tests : IDisposable
	{
		readonly CultureInfo _culture = CultureInfo.CurrentCulture;

		public Tests()
		{
			DispatcherProvider.SetCurrent(new DispatcherProviderStub());
			CultureInfo.CurrentCulture = new CultureInfo("de-DE");
		}

		public void Dispose()
		{
			CultureInfo.CurrentCulture = _culture;
			DispatcherProvider.SetCurrent(null);
		}

		[Theory]
		[XamlInflatorData]
		internal void FormatsWithTheCurrentCulture(XamlInflator inflator)
		{
			var viewModel = new SlimBindingStringFormatViewModel();
			var page = new SlimBindingStringFormat(inflator) { BindingContext = viewModel };

			Assert.Equal("  1.234,50 m", page.LevelLabel.Text);
			Assert.Equal("[]", page.NameLabel.Text);
			Assert.Equal("Montag, 1. Januar 2024", page.DayLabel.Text);

			CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
			viewModel.Level = 2;
			viewModel.Name = "a";

			Assert.Equal("      2.00 m", page.LevelLabel.Text);
			Assert.Equal("[a]", page.NameLabel.Text);
			if (inflator == XamlInflator.SourceGen)
			{
				Assert.IsType<OneWayBindingSlim<SlimBindingStringFormatViewModel, string>>(page.LevelLabel.GetContext(Label.TextProperty).Bindings.GetValue());
				Assert.IsType<OneWayBindingSlim<SlimBindingStringFormatViewModel, string>>(page.NameLabel.GetContext(Label.TextProperty).Bindings.GetValue());
				Assert.IsType<OneWayBindingSlim<SlimBindingStringFormatViewModel, string>>(page.DayLabel.GetContext(Label.TextProperty).Bindings.GetValue());
			}
		}
	}
}

public class SlimBindingStringFormatViewModel : INotifyPropertyChanged
{
	double _level = 1234.5;
	string? _name;

	public double Level
	{
		get => _level;
		set { _level = value; OnPropertyChanged(); }
	}

	public string? Name
	{
		get => _name;
		set { _name = value; OnPropertyChanged(); }
	}

	public DateTime Day { get; } = new(2024, 1, 1);

	public event PropertyChangedEventHandler? PropertyChanged;

	void OnPropertyChanged([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
