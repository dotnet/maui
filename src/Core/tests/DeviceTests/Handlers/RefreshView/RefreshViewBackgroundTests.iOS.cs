using System;
using System.Threading.Tasks;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using UIKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests;

[CollectionDefinition(nameof(RefreshViewBackgroundTests), DisableParallelization = true)]
public class RefreshViewBackgroundTestCollection
{
}

[Category(TestCategory.RefreshView)]
[Collection(nameof(RefreshViewBackgroundTests))]
public class RefreshViewBackgroundTests : CoreHandlerTestBase<RefreshViewHandler, RefreshViewStub>
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public Task BackgroundPaintsOnlyTheSelectedNativeView(bool paintContainer) => InvokeOnMainThreadAsync(() =>
	{
		var switchName = MauiRefreshView.PaintBackgroundOnContainerSwitch;
		AppContext.TryGetSwitch(switchName, out var previousValue);
		AppContext.SetSwitch(switchName, paintContainer);

		try
		{
			var view = new RefreshViewStub();
			var handler = CreateHandler<RefreshViewHandlerWithNativeBackground>(view);
			var platformView = handler.PlatformView;
			UIView paintedView = paintContainer ? platformView : platformView.RefreshControl;
			UIView untouchedView = paintContainer ? platformView.RefreshControl : platformView;
			var untouchedBackground = untouchedView.BackgroundColor;

			view.Background = new SolidPaint(Colors.Red);
			handler.UpdateValue(nameof(IView.Background));
			Assert.Equal(Colors.Red.ToPlatform(), paintedView.BackgroundColor);
			Assert.Equal(untouchedBackground, untouchedView.BackgroundColor);

			view.Background = new SolidPaint(Colors.Blue);
			handler.UpdateValue(nameof(IView.Background));
			Assert.Equal(Colors.Blue.ToPlatform(), paintedView.BackgroundColor);
			Assert.Equal(untouchedBackground, untouchedView.BackgroundColor);

			if (paintContainer)
			{
				view.Background = null;
				handler.UpdateValue(nameof(IView.Background));
				Assert.Equal(Colors.Green.ToPlatform(), platformView.BackgroundColor);
				Assert.Equal(untouchedBackground, untouchedView.BackgroundColor);
			}
		}
		finally
		{
			AppContext.SetSwitch(switchName, previousValue);
		}
	});

	class RefreshViewHandlerWithNativeBackground : RefreshViewHandler
	{
		protected override MauiRefreshView CreatePlatformView()
		{
			var platformView = base.CreatePlatformView();
			platformView.BackgroundColor = Colors.Green.ToPlatform();
			return platformView;
		}
	}
}
