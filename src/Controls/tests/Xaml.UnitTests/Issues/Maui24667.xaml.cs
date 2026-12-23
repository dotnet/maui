using Microsoft.Maui.Controls.Core.UnitTests;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Xaml.Internals;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.UnitTests;
using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public partial class Maui24667 : ContentPage
{
	public Maui24667()
	{
		InitializeComponent();
	}

	[Collection("Issue")]
	public class Tests
	{
		public Tests()
		{
			Application.SetCurrentApplication(new MockApplication());
			DispatcherProvider.SetCurrent(new DispatcherProviderStub());
		}

		[Theory]
		[XamlInflatorData]
		internal void LaterSiblingTakesPrecedenceOverGenericBaseStyle(XamlInflator inflator)
		{
			var fallback = new Style(typeof(Button));
			fallback.Setters.Add(new Setter { Property = Button.PaddingProperty, Value = new Thickness(99) });
			GenericResourceRegistry.Register(() => new ResourceDictionary { { "ButtonBaseStyle", fallback } }, isApplication: true);
			try
			{
				var page = new Maui24667(inflator);
				Application.Current.MainPage = page;
				Assert.Equal(new Thickness(10, 7), page.button.Padding);
				Assert.Equal(new Thickness(10, 7), page.label.Padding);
			}
			finally
			{
				GenericResourceRegistry.ResetForTests();
			}
		}

		[Fact]
		public void GeneratedResolverDefersADictionaryBaseStyleBeforeCheckingGeneric()
		{
			const string key = "Maui24667.GeneratedBaseStyle";
			GenericResourceRegistry.Register(() => new ResourceDictionary { { key, new Style(typeof(Button)) } }, isApplication: true);
			try
			{
				var dictionary = new ResourceDictionary();
				var style = new Style(typeof(Button));
				var result = StaticResourceResolver.Resolve(key, [style, dictionary], typeof(Style),
					static () => typeof(Style).GetProperty(nameof(Style.BasedOn)), dictionary, 1, 1);
				Assert.Null(result);
				Assert.Equal(key, style.BaseResourceKey);
			}
			finally
			{
				GenericResourceRegistry.ResetForTests();
			}
		}
	}
}
