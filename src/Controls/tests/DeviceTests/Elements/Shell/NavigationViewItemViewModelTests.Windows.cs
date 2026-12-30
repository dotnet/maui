using System.Threading.Tasks;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.Shell)]
	public class NavigationViewItemViewModelTests : ControlsHandlerTestBase
	{
		[Fact]
		public Task ContentBindingReadsGetterAndReceivesUpdates() => InvokeOnMainThreadAsync(() =>
		{
			var model = new NavigationViewItemViewModel { Content = "First item" };
			var text = new TextBlock();
			text.SetBinding(TextBlock.TextProperty, new Binding
			{
				Source = model,
				Path = new PropertyPath("Content"),
				Mode = BindingMode.OneWay
			});

			Assert.Equal("First item", text.Text);
			model.Content = "Updated item";
			Assert.Equal("Updated item", text.Text);
		});
	}
}
