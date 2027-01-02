using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.UnitTests;
using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

/// <summary>
/// https://github.com/dotnet/maui/issues/21834: binding source types that SourceGen can
/// prove are compiled, and the compiled bindings resolve the same values as runtime inflation.
/// </summary>
public partial class Maui21834 : ContentPage
{
	public List<Maui21834Item> Items { get; } = [new() { Name = "carousel" }];

	public Maui21834()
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
		internal void CarouselViewItemTemplateUsesItemType(XamlInflator inflator)
		{
			var page = new Maui21834(inflator) { BindingContext = null };
			var label = Assert.IsType<Label>(page.Carousel.ItemTemplate.CreateContent());
			label.BindingContext = page.Items[0];

			Assert.Equal("carousel", label.Text);
			if (inflator == XamlInflator.SourceGen)
				Assert.IsType<OneWayBindingSlim<Maui21834Item, string>>(label.GetContext(Label.TextProperty).Bindings.GetValue());
		}

		[Theory]
		[XamlInflatorData]
		internal void SelfInMultiBindingAndDataTriggerIsTheOwningElement(XamlInflator inflator)
		{
			var page = new Maui21834(inflator);

			Assert.Equal("multi", page.MultiSelf.Text);
			Assert.Equal("triggered", page.TriggerSelf.Text);
			if (inflator == XamlInflator.SourceGen)
			{
				var multiBinding = Assert.IsType<MultiBinding>(page.MultiSelf.GetContext(Label.TextProperty).Bindings.GetValue());
				Assert.IsType<TypedBinding<Label, string>>(multiBinding.Bindings[0]);
				var trigger = Assert.IsType<DataTrigger>(page.TriggerSelf.Triggers[0]);
				Assert.IsType<TypedBinding<Label, string>>(trigger.Binding);
			}
		}

		// Runtime inflation applies the declared x:DataType to these bindings rather than
		// inferring it, so only the SourceGen inflator is covered here.
		[Theory]
		[InlineData(XamlInflator.SourceGen)]
		internal void FactoryAndOnIdiomBindingContextsUseTheProvidedType(XamlInflator inflator)
		{
			var page = new Maui21834(inflator);

			Assert.Equal("factory", page.FactoryLabel.Text);
			Assert.Equal("shared", page.IdiomLabel.Text);
			Assert.IsType<OneWayBindingSlim<Maui21834Item, string>>(page.FactoryLabel.GetContext(Label.TextProperty).Bindings.GetValue());
			Assert.IsType<OneWayBindingSlim<Maui21834Item, string>>(page.IdiomLabel.GetContext(Label.TextProperty).Bindings.GetValue());
		}
	}
}

public class Maui21834Item
{
	public string Name { get; set; } = string.Empty;
}

public class Maui21834Factories
{
	public static Maui21834Item Shared { get; } = new() { Name = "shared" };
	public static Maui21834Item Create(string name) => new() { Name = name };
	public static Maui21834Item Create(int id) => new() { Name = id.ToString(CultureInfo.InvariantCulture) };
}

public class Maui21834FirstConverter : IMultiValueConverter
{
	public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture) => values[0];
	public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture) => [];
}
