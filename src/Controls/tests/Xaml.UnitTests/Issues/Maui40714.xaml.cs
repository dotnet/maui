using Microsoft.Maui.Controls.Internals;
using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public class Maui40714ViewModel
{
	public string Name { get; } = "Jane";
}

public static class Maui40714Texts
{
	public static string Greeting => "Hello";
}

public partial class Maui40714 : ContentPage
{
	public Maui40714() => InitializeComponent();

	[Collection("Xaml Inflation")]
	public class Tests : BaseTestFixture
	{
		[Theory]
		[XamlInflatorData]
		internal void ExplicitSourceIsNotBoundAgainstXDataType(XamlInflator inflator)
		{
			var page = new Maui40714(inflator) { BindingContext = new Maui40714ViewModel() };

			Assert.Equal("MyApp", page.staticResourceSource.Text);
			Assert.Equal("Hello", page.staticSource.Text);
			Assert.Equal("name: Jane", page.literalSourceInMultiBinding.Text);
			Assert.Equal("5", page.staticResourceSourceWithPath.Text);
			Assert.Equal("5", page.staticResourceSourceWithOwnDataType.Text);
			Assert.Equal("Jane", page.noSource.Text);
		}

		[Theory]
		[XamlInflatorData]
		internal void InheritedXDataTypeIsNotUsedAsExplicitSourceType(XamlInflator inflator)
		{
			var page = new Maui40714(inflator);

			Assert.IsType<Binding>(GetBinding(page.staticResourceSource));
			Assert.IsType<Binding>(GetBinding(page.staticSource));
			Assert.IsType<Binding>(GetBinding(page.staticResourceSourceWithPath));

			if (inflator is XamlInflator.Runtime)
				Assert.IsType<Binding>(GetBinding(page.staticResourceSourceWithOwnDataType));
			else
				Assert.IsType<TypedBinding<string, int>>(GetBinding(page.staticResourceSourceWithOwnDataType));

			static BindingBase GetBinding(Label label) => label.GetContext(Label.TextProperty).Bindings.GetValue();
		}
	}
}
