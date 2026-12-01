using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.Button)]
	public class ButtonMenuTests : ControlsHandlerTestBase
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task MenuCanBeReplacedAndCleared(bool imageButton) =>
			InvokeOnMainThreadAsync(() =>
			{
				View button = imageButton ? new ImageButton() : new Button();
				FlyoutBase.SetMenu(button, new MenuFlyout { new MenuFlyoutItem { Text = "First" } });
				IViewHandler handler = imageButton
					? CreateHandler<ImageButtonHandler>(button)
					: CreateHandler<ButtonHandler>(button);
				AssertMenu(handler, true);

				FlyoutBase.SetMenu(button, new MenuFlyout { new MenuFlyoutItem { Text = "Replacement" } });
				AssertMenu(handler, true);

				button.ClearValue(FlyoutBase.MenuProperty);
				AssertMenu(handler, false);

				FlyoutBase.SetMenu(button, new MenuFlyout());
				AssertMenu(handler, true);
				handler.DisconnectHandler();
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task MenuCanBeSetAfterConnecting(bool imageButton) =>
			InvokeOnMainThreadAsync(() =>
			{
				View button = imageButton ? new ImageButton() : new Button();
				IViewHandler handler = imageButton
					? CreateHandler<ImageButtonHandler>(button)
					: CreateHandler<ButtonHandler>(button);
				AssertMenu(handler, false);

				FlyoutBase.SetMenu(button, new MenuFlyout { new MenuFlyoutItem { Text = "Open" } });
				AssertMenu(handler, true);
				handler.DisconnectHandler();
			});

		static void AssertMenu(IViewHandler handler, bool expected)
		{
#if IOS || MACCATALYST
			var native = Assert.IsAssignableFrom<UIKit.UIButton>(handler.PlatformView);
			Assert.Equal(expected, native.Menu is not null);
			Assert.Equal(expected, native.ShowsMenuAsPrimaryAction);
#elif ANDROID
			var native = Assert.IsAssignableFrom<Android.Views.View>(handler.PlatformView);
			using var node = native.CreateAccessibilityNodeInfo();
			Assert.NotNull(node);
			Assert.Equal(expected, node.CanOpenPopup);
#elif WINDOWS
			var native = Assert.IsAssignableFrom<Microsoft.UI.Xaml.Controls.Button>(handler.PlatformView);
			Assert.Equal(expected, native.Flyout is not null);
#endif
		}
	}
}
