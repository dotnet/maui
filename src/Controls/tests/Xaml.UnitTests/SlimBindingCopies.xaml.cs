#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.UnitTests;
using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

// The {Binding}s that aren't assigned with SetBinding, the value of a setter, the bindings of a MultiBinding and the
// ItemDisplayBinding of a Picker, are slim bindings too.
public partial class SlimBindingCopies : ContentPage
{
	public SlimBindingCopies() => InitializeComponent();

	[Collection("Xaml Inflation")]
	public class Tests : IDisposable
	{
		public Tests() => DispatcherProvider.SetCurrent(new DispatcherProviderStub());

		public void Dispose() => DispatcherProvider.SetCurrent(null);

		[Theory]
		[XamlInflatorData]
		internal void SettersMultiBindingsAndPickersApplyTheirBindings(XamlInflator inflator)
		{
			var ann = new SlimBindingCopiesPerson { First = "Ann", Last = "Lee", Friends = { new() { First = "Bob" }, new() { First = "Cy" } } };
			var page = new SlimBindingCopies(inflator) { BindingContext = ann };
			page.Styled1.BindingContext = new SlimBindingCopiesPerson { First = "Dee" };

			Assert.Equal("Ann", page.Styled0.Text);
			Assert.Equal("Dee", page.Styled1.Text);
			Assert.Equal("Ann Lee", page.Joined.Text);
			Assert.Equal(new[] { "Bob", "Cy" }, page.Friends.Items);

			Assert.Equal("local", page.Triggered.Text);
			page.Triggered.IsEnabled = false;
			Assert.Equal("Last: Lee", page.Triggered.Text);

			Assert.True(VisualStateManager.GoToState(page.Stated, "Selected"));
			Assert.Equal("Ann", page.Stated.Text);

			ann.First = "Anna";
			ann.Last = "Li";
			Assert.Equal("Anna", page.Styled0.Text);
			Assert.Equal("Dee", page.Styled1.Text);
			Assert.Equal("Anna Li", page.Joined.Text);
			Assert.Equal("Last: Li", page.Triggered.Text);
			Assert.Equal("Anna", page.Stated.Text);

			page.Triggered.IsEnabled = true;
			Assert.Equal("local", page.Triggered.Text);
			Assert.True(VisualStateManager.GoToState(page.Stated, "Normal"));
			Assert.Null(page.Stated.Text);

			if (inflator == XamlInflator.SourceGen)
			{
				var setter = Assert.Single(((Style)page.Resources["FirstStyle"]).Setters);
				Assert.IsType<OneWayBindingSlim<SlimBindingCopiesPerson, string>>(setter.Value);
				Assert.IsType<OneWayBindingSlim<SlimBindingCopiesPerson, string>>(page.Styled0.GetContext(Label.TextProperty).Bindings.GetValue());
				var multiBinding = Assert.IsType<MultiBinding>(page.Joined.GetContext(Label.TextProperty).Bindings.GetValue());
				Assert.All(multiBinding.Bindings, binding => Assert.IsType<OneWayBindingSlim<SlimBindingCopiesPerson, object?>>(Assert.IsType<BindingSlimAdapter>(binding).Binding));
				Assert.IsType<OneTimeBindingSlim<SlimBindingCopiesPerson, string>>(Assert.IsType<BindingSlimAdapter>(page.Friends.ItemDisplayBinding).Binding);
			}
		}
	}
}

public class SlimBindingCopiesJoin : IMultiValueConverter
{
	public object Convert(object[] values, Type targetType, object? parameter, CultureInfo culture) => string.Join(" ", values);

	public object[] ConvertBack(object value, Type[] targetTypes, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

public class SlimBindingCopiesPerson : INotifyPropertyChanged
{
	string _first = "";
	string _last = "";

	public string First
	{
		get => _first;
		set { _first = value; OnPropertyChanged(); }
	}

	public string Last
	{
		get => _last;
		set { _last = value; OnPropertyChanged(); }
	}

	public List<SlimBindingCopiesPerson> Friends { get; } = new();

	public event PropertyChangedEventHandler? PropertyChanged;

	void OnPropertyChanged([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
