using UITest.Appium;
using Xunit;

namespace Microsoft.Maui.TestUtils.UnitTests;

public class CatalystThemeChangeActionTests
{
	[Fact]
	public void SetAppearanceFailureIncludesOsascriptError()
	{
		Assert.SkipUnless(OperatingSystem.IsMacOS(), "The MacCatalyst theme change uses osascript.");

		var exception = Assert.Throws<InvalidOperationException>(() => AppiumCatalystThemeChangeAction.SetAppearance("sepia"));

		Assert.Contains("osascript exit code", exception.Message, StringComparison.Ordinal);
		Assert.Contains("Expected \"dark\" or \"light\" but got \"sepia\"", exception.Message, StringComparison.Ordinal);
	}
}
