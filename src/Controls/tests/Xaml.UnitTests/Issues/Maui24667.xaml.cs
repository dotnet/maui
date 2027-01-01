using System;
using Microsoft.Maui.Controls.Core.UnitTests;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Xaml.Internals;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.UnitTests;
using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public partial class Maui24667 : ContentPage
{
	public Maui24667()
	{
		InitializeComponent();
	}

	[Collection("Xaml Inflation")]
	public class Tests : IDisposable
	{
		public Tests()
		{
			Application.SetCurrentApplication(new MockApplication());
			DispatcherProvider.SetCurrent(new DispatcherProviderStub());
		}

		public void Dispose()
		{
			GenericResourceRegistry.ResetForTests();
			Application.SetCurrentApplication(null);
		}

		[Theory]
		[XamlInflatorData]
		internal void ImplicitStyleBasedOnKeyedStyle(XamlInflator inflator)
		{
			var page = new Maui24667(inflator);
			Application.Current.MainPage = page;
			Assert.Equal(new Thickness(10, 7), page.button.Padding);
			Assert.Equal(new Thickness(10, 7), page.label.Padding);
		}

		[Theory]
		[XamlInflatorData]
		internal void SiblingBaseStyleWinsOverGenericFallback(XamlInflator inflator)
		{
			RegisterGenericBaseStyle();

			var page = new Maui24667(inflator);
			Application.Current.MainPage = page;
			Assert.Equal(new Thickness(10, 7), page.button.Padding);
		}

		[Fact]
		public void GeneratedResolverDefersBaseStyleBeforeGenericFallback()
		{
			RegisterGenericBaseStyle();
			var derived = new Style(typeof(Button));
			var root = new ResourceDictionary();

			var value = StaticResourceResolver.Resolve("ButtonBaseStyle", [derived, root], typeof(Style),
				static () => typeof(Style).GetProperty(nameof(Style.BasedOn)), root, 1, 1);

			Assert.Null(value);
			Assert.Equal("ButtonBaseStyle", derived.BaseResourceKey);
		}

		static void RegisterGenericBaseStyle()
		{
			var genericStyle = new Style(typeof(Button));
			genericStyle.Setters.Add(new Setter { Property = Button.PaddingProperty, Value = new Thickness(99) });
			GenericResourceRegistry.Register(() => new ResourceDictionary { { "ButtonBaseStyle", genericStyle } }, isApplication: true);
		}
	}
}
