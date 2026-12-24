using System;
using Microsoft.Maui.Controls.Core.UnitTests;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;
using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public partial class GenericResourceFallback : ContentPage
{
	public GenericResourceFallback() => InitializeComponent();

	[Collection("Xaml Inflation")]
	public class Tests : IDisposable
	{
		public Tests()
		{
			GenericResourceRegistry.Register(() => new ResourceDictionary
			{
				{ "GenericResourceFallback.Color", Colors.Red },
				{ "GenericResourceFallback.Overridden", Colors.Red },
			}, isApplication: true);
			Application.SetCurrentApplication(new MockApplication());
			Application.Current.Resources["GenericResourceFallback.Overridden"] = Colors.Green;
		}

		public void Dispose()
		{
			GenericResourceRegistry.ResetForTests();
			Application.SetCurrentApplication(null);
		}

		[Theory]
		[XamlInflatorData]
		internal void ResourcesFallBackToGenericAfterApplicationResources(XamlInflator inflator)
		{
			var page = new GenericResourceFallback(inflator);

			Assert.Equal(Colors.Red, page.fromGeneric.TextColor);
			Assert.Equal(Colors.Green, page.fromApplication.TextColor);
			Assert.Equal(Colors.Red, page.dynamic.TextColor);
		}
	}
}
