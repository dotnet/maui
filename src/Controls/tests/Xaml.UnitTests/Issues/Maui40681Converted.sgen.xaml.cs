using Microsoft.Maui.Controls.Core.UnitTests;
using Xunit;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

public partial class Maui40681Converted : ContentPage
{
	public Maui40681Converted() => InitializeComponent();

	[Collection("Xaml Inflation")]
	public class Tests : BaseTestFixture
	{
		[Fact]
		public void StringConvertedCollectionIsAssigned()
		{
			var page = new Maui40681Converted();

			Assert.Equal("converted item", Assert.IsType<Maui40681ListItems>(page.itemsPicker.ItemsSource)[0]);
		}
	}
}
