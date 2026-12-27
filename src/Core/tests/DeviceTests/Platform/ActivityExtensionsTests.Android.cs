using System.Threading.Tasks;
using Microsoft.Maui.Platform;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.Window)]
	public class ActivityExtensionsTests : TestBase
	{
		[Fact]
		public Task WindowFrameMatchesCurrentWindowMetrics() =>
			InvokeOnMainThreadAsync(() =>
			{
				var activity = MauiProgram.DefaultContext.GetActivity();
				Assert.NotNull(activity);
				using var bounds = PlatformInterop.GetCurrentWindowMetrics(activity);

				var frame = activity.GetWindowFrame();

				Assert.Equal(activity.FromPixels(bounds), frame);
				Assert.True(frame.Width > 0 && frame.Height > 0);
			});
	}
}
