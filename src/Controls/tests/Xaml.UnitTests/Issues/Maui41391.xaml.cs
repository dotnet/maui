using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public partial class Maui41391 : ContentPage
{
	public Maui41391() => InitializeComponent();

	public bool ShowDetails { get; set; } = true;

	[Collection("Issue")]
	public class Tests
	{
		[Theory]
		[XamlInflatorData]
		internal void RootXNameFieldHasXClassType(XamlInflator inflator)
		{
			var page = new Maui41391(inflator);

			// Root must be typed as Maui41391 (the x:Class), not ContentPage, so x:Class members are reachable.
			Maui41391 root = page.Root;
			Assert.Same(page, root);
			Assert.True(root.ShowDetails);
		}
	}
}
