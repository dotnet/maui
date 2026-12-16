using System.Threading.Tasks;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform;
using Xunit;

namespace Microsoft.Maui.DeviceTests;

public partial class RefreshViewHandlerTests
{
	[Fact]
	public Task BackgroundPaintsContainerAndPreservesSpinnerBackground() => InvokeOnMainThreadAsync(() =>
	{
		var view = new RefreshViewStub { Background = new SolidPaint(Colors.Red) };
		var handler = CreateHandler(view);
		var platformView = handler.PlatformView;
		var spinnerBackground = platformView.RefreshControl.BackgroundColor;

		Assert.Equal(Colors.Red.ToPlatform(), platformView.BackgroundColor);
		Assert.True(spinnerBackground is null || spinnerBackground.CGColor.Alpha == 0);

		view.Background = new SolidPaint(Colors.Blue);
		handler.UpdateValue(nameof(IView.Background));

		Assert.Equal(Colors.Blue.ToPlatform(), platformView.BackgroundColor);
		Assert.Equal(spinnerBackground, platformView.RefreshControl.BackgroundColor);
	});
}
