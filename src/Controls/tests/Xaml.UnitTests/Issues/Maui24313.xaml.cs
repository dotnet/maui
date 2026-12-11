using System;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.UnitTests;
using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public class Maui24313PageViewModel
{
	public string Title { get; set; } = "Page title";
}

public class Maui24313BehaviorViewModel
{
	public string BehaviorValue { get; set; } = "Behavior value";
}

public class Maui24313Behavior : Behavior<View>
{
	public static readonly BindableProperty ValueProperty =
		BindableProperty.Create(nameof(Value), typeof(string), typeof(Maui24313Behavior));

	public string Value
	{
		get => (string)GetValue(ValueProperty);
		set => SetValue(ValueProperty, value);
	}
}

public partial class Maui24313 : ContentPage
{
	public Maui24313()
	{
		InitializeComponent();
	}

	[Collection("Issue")]
	public class Tests : IDisposable
	{
		public Tests() => DispatcherProvider.SetCurrent(new DispatcherProviderStub());

		public void Dispose() => DispatcherProvider.SetCurrent(null);

		[Theory]
		[XamlInflatorData]
		internal void BehaviorBindingDoesNotInheritPageDataType(XamlInflator inflator)
		{
			var page = new Maui24313(inflator);
			page.ownContextBehavior.BindingContext = new Maui24313BehaviorViewModel();

			Assert.Equal("Behavior value", page.ownContextBehavior.Value);
		}

		[Theory]
		[XamlInflatorData]
		internal void RelativeSourceAncestorBindingInBehaviorResolvesFromAttachedElement(XamlInflator inflator)
		{
			var page = new Maui24313(inflator);
			page.BindingContext = new Maui24313PageViewModel();

			Assert.Equal("Page title", page.label.Text);
			Assert.Equal("Page title", page.ancestorBehavior.Value);
		}
	}
}
