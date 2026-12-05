using System;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls.Core.UnitTests;
using Microsoft.Maui.Graphics;
using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public partial class MarkupPropertyElements : ContentPage
{
	public MarkupPropertyElements() => InitializeComponent();

	[Collection("Xaml Inflation")]
	public class Tests : IDisposable
	{
		readonly MockAppInfo _appInfo;
		readonly MockApplication _app;

		public Tests()
		{
			AppInfo.SetCurrent(_appInfo = new MockAppInfo());
			Application.Current = _app = new MockApplication();
		}

		public void Dispose()
		{
			Application.Current = null;
			AppInfo.SetCurrent(null);
		}

		[Theory]
		[XamlInflatorData]
		internal void AppThemeBindingPropertyElementsAreApplied(XamlInflator inflator)
		{
			_appInfo.RequestedTheme = AppTheme.Light;
			_app.NotifyThemeChanged();
			var page = new MarkupPropertyElements(inflator);
			Assert.Equal(Colors.Red, Assert.IsType<SolidColorBrush>(page.themed.Background).Color);

			_appInfo.RequestedTheme = AppTheme.Dark;
			_app.NotifyThemeChanged();
			page = new MarkupPropertyElements(inflator);
			Assert.Equal(Colors.Blue, Assert.IsType<SolidColorBrush>(page.themed.Background).Color);
		}

		[Theory]
		[XamlInflatorData]
		internal void MarkupExtensionPropertyElementsAreApplied(XamlInflator inflator)
		{
			var page = new MarkupPropertyElements(inflator);

			Assert.Equal(Colors.Purple, page.staticMember.TextColor);
			Assert.Equal(Colors.Green, page.staticResource.TextColor);
			Assert.Same(page.themed, page.reference.BindingContext);
			Assert.Equal(new[] { "first", "second" }, Assert.IsType<string[]>(page.array.ItemsSource));
		}
	}
}
