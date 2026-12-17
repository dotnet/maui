using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using Xunit;

namespace Microsoft.Maui.Controls.Windows.UnitTests;

public class InitializationTests
{
	[Fact]
	public void ControlsCanBeCreatedWithoutANativeXamlApplication()
	{
		var application = new Application();
		var entry = new Entry { Text = "Managed model" };
		Assert.NotNull(application.Resources);
		Assert.Equal("Managed model", entry.Text);
	}

	[Fact]
	public void ViewMapperCanBeAccessedWithoutANativeXamlApplication()
	{
		Assert.NotNull(ViewHandler.ViewMapper);
	}
}
