using Xunit;

[assembly: Microsoft.Maui.Controls.XmlnsPrefix("Microsoft.Maui.Controls.Xaml.UnitTests.Maui33819Types", "m33819")]
[assembly: Microsoft.Maui.Controls.XmlnsPrefix("Maui33819Bare", "m33819bare")]

namespace Maui33819Bare
{
	public class Maui33819BareLabel : Microsoft.Maui.Controls.Label
	{
	}
}

namespace Microsoft.Maui.Controls.Xaml.UnitTests.Maui33819Types
{
	public class Maui33819ViewModel
	{
		public string Title => "Maui33819";
	}

	public class Maui33819Label : Label
	{
	}
}

namespace Microsoft.Maui.Controls.Xaml.UnitTests
{
	public partial class Maui33819 : ContentPage
	{
		public Maui33819() => InitializeComponent();

		[Collection("Issue")]
		public class Tests
		{
			[Theory]
			[XamlInflatorData]
			internal void XmlnsPrefixWithBareClrNamespace(XamlInflator inflator)
			{
				var page = new Maui33819(inflator);
				Assert.IsType<Maui33819Types.Maui33819ViewModel>(page.BindingContext);
				Assert.IsType<Maui33819Types.Maui33819Label>(page.label);
				Assert.Equal("Maui33819", page.label.Text);
				Assert.IsType<global::Maui33819Bare.Maui33819BareLabel>(page.bareLabel);
			}
		}
	}
}
