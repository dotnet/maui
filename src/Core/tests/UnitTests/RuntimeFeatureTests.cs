using System;
using Xunit;

namespace Microsoft.Maui.UnitTests
{
	[Category(TestCategory.Core)]
	public class RuntimeFeatureTests
	{
		[Fact]
		public void WindowsAutomaticStackClippingIsDisabledWhenSwitchIsUnset()
		{
			// The Windows device tests set this process-wide switch; this test host does not.
			Assert.False(AppContext.TryGetSwitch(RuntimeFeature.WindowsAutomaticStackClippingSwitch, out _));
			Assert.False(RuntimeFeature.IsWindowsAutomaticStackClippingEnabled);
		}
	}
}
