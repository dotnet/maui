using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Xunit;

namespace Microsoft.Maui.DeviceTests;

[Category(TestCategory.Entry)]
public class ViewHandlerFocusInitializationTests : ControlsHandlerTestBase
{
	[Fact]
	public async Task NativeFocusChangesStillUpdateConnectedViews()
	{
		EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
		{
			handlers.AddHandler<VerticalStackLayout, LayoutHandler>();
			handlers.AddHandler<Entry, EntryHandler>();
		}));
		var first = new Entry();
		var second = new Entry();
		var layout = new VerticalStackLayout { Children = { first, second } };
		await CreateHandlerAndAddToWindow<LayoutHandler>(layout, async _ =>
		{
			var firstControl = Assert.IsAssignableFrom<Control>(first.Handler.PlatformView);
			var secondControl = Assert.IsAssignableFrom<Control>(second.Handler.PlatformView);
			Assert.True(firstControl.Focus(FocusState.Programmatic));
			await AssertHelpers.AssertEventually(() => first.IsFocused && !second.IsFocused);
			Assert.True(secondControl.Focus(FocusState.Programmatic));
			await AssertHelpers.AssertEventually(() => second.IsFocused && !first.IsFocused);
		});
	}
}
