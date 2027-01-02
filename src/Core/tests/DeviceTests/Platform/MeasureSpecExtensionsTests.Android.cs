using Microsoft.Maui.Platform;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.Layout)]
	public class MeasureSpecExtensionsTests
	{
		[Theory]
		[InlineData(0)]
		[InlineData(-1)]
		[InlineData(int.MinValue)]
		[InlineData(int.MaxValue)]
		[InlineData(0x40000000 | 123)]
		[InlineData(unchecked((int)0x80000000) | 456)]
		[InlineData(unchecked((int)0xC0000000) | 789)]
		public void GetModeMatchesAndroid(int measureSpec)
		{
			Assert.Equal(global::Android.Views.View.MeasureSpec.GetMode(measureSpec), measureSpec.GetMode());
		}
	}
}
