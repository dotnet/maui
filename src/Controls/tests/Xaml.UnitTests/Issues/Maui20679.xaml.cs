using System;
using Microsoft.Maui.Controls.Core.UnitTests;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.UnitTests;
using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public partial class Maui20679
{
	public Maui20679() => InitializeComponent();

	[Collection("Issue")]
	public class Test : IDisposable
	{
		public Test()
		{
			Application.SetCurrentApplication(new MockApplication());
			DispatcherProvider.SetCurrent(new DispatcherProviderStub());
		}

		public void Dispose()
		{
			Application.SetCurrentApplication(null);
			DispatcherProvider.SetCurrent(null);
		}

		[Theory]
		[XamlInflatorData]
		internal void CascadingImplicitStyleAlsoAppliesApplicationImplicitStyle(XamlInflator inflator)
		{
			Application.Current.Resources.Add(new Style(typeof(Button))
			{
				Setters = { new Setter { Property = VisualElement.BackgroundColorProperty, Value = Colors.Blue } }
			});

			var page = new Maui20679(inflator);
			Assert.Equal(Colors.Blue, page.button.BackgroundColor);
			Assert.Equal(Colors.Red, page.button.BorderColor);

#pragma warning disable CS0618 // Type or member is obsolete
			Application.Current.MainPage = page;
#pragma warning restore CS0618 // Type or member is obsolete
			Assert.Equal(Colors.Blue, page.button.BackgroundColor);
			Assert.Equal(Colors.Red, page.button.BorderColor);
		}
	}
}
