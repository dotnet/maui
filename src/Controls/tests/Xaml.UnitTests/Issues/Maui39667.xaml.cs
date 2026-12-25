using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls.Core.UnitTests;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.UnitTests;
using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public partial class Maui39667 : ContentView
{
	public Maui39667()
	{
		InitializeComponent();
	}

	[Collection("Xaml Inflation")]
	public class Tests : BaseTestFixture
	{
		protected internal override void Setup()
		{
			base.Setup();
			Application.SetCurrentApplication(new MockApplication());
			DispatcherProvider.SetCurrent(new DispatcherProviderStub());
		}

		protected internal override void TearDown()
		{
			AppInfo.SetCurrent(null);
			Controls.Internals.ResourceLoader.ExceptionHandler2 = null;
			base.TearDown();
		}

		[Theory]
		[XamlInflatorData]
		internal void MissingStaticResourceThrowsXamlParseException(XamlInflator inflator)
		{
			var ex = Assert.Throws<XamlParseException>(() => new Maui39667(inflator));
			Assert.Contains("StaticResource not found for key", ex.Message, System.StringComparison.Ordinal);
		}

		[Theory]
		[XamlInflatorData]
		internal void MissingStaticResourceReportedToExceptionHandlerDoesNotThrowNullReferenceException(XamlInflator inflator)
		{
			var messages = new System.Collections.Generic.List<string>();
			Controls.Internals.ResourceLoader.ExceptionHandler2 = ex =>
			{
				var (exception, _) = ex;
				messages.Add(Assert.IsType<XamlParseException>(exception).Message);
			};

			var page = new Maui39667(inflator);

			Assert.Single(messages, m => m.Contains("StaticResource not found for key GlyphFontSize", System.StringComparison.Ordinal));
			Assert.Equal(new Label().FontSize, page.label.FontSize);
		}
	}
}
