using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class TabbedDefaultPageTests : BaseTestFixture
	{
		[Fact]
		public void ItemsWithoutTemplateCreateContentPages()
		{
			var tabs = new TabbedPage { ItemsSource = new[] { "One", "Two" } };
			Assert.Collection(tabs.Children,
				first => Assert.Equal("One", Assert.IsType<ContentPage>(first).Title),
				second => Assert.Equal("Two", Assert.IsType<ContentPage>(second).Title));
		}
	}
}
