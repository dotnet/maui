using System;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.Button)]
	public partial class ButtonMenuTests : ControlsHandlerTestBase
	{
#if ANDROID || IOS || MACCATALYST
#nullable enable
		sealed class HandlerlessMenuItem(Action? clicked = null) : Element, IMenuFlyoutItem
		{
			public string Text => "Open";
			public Graphics.Color TextColor => Graphics.Colors.Black;
			public Font Font => Font.Default;
			public double CharacterSpacing => 0;
			public bool IsEnabled => true;
			public IImageSource? Source => null;
			public bool IsAnimationPlaying => false;
			public void UpdateIsLoading(bool isLoading) { }
			public void Clicked() => clicked?.Invoke();
		}
#nullable restore
#endif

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

#if IOS || MACCATALYST || WINDOWS
		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public Task OriginalNativeMenuIsRestored(bool imageButton, bool disconnect) =>
			InvokeOnMainThreadAsync(() =>
			{
				View button = imageButton ? new ImageButton() : new Button();
				IViewHandler handler = imageButton
					? CreateHandler<ImageButtonHandler>(button)
					: CreateHandler<ButtonHandler>(button);
#if IOS || MACCATALYST
				var native = Assert.IsAssignableFrom<UIKit.UIButton>(handler.PlatformView);
				using var original = UIKit.UIMenu.Create(children: System.Array.Empty<UIKit.UIMenuElement>());
				native.Menu = original;
				native.ShowsMenuAsPrimaryAction = false;
#else
				var native = Assert.IsAssignableFrom<Microsoft.UI.Xaml.Controls.Button>(handler.PlatformView);
				var original = new Microsoft.UI.Xaml.Controls.MenuFlyout();
				native.Flyout = original;
#endif
				FlyoutBase.SetMenu(button, new MenuFlyout { new MenuFlyoutItem { Text = "Open" } });
				AssertMenu(handler, true);
				if (disconnect)
				{
					handler.DisconnectHandler();
					Assert.Null(handler.PlatformView);
					Assert.Null(handler.VirtualView);
					Assert.Null(button.Handler);
				}
				else
				{
					button.ClearValue(FlyoutBase.MenuProperty);
				}

#if IOS || MACCATALYST
				Assert.NotNull(native.Menu);
				Assert.Equal(original.Identifier, native.Menu.Identifier);
				Assert.False(native.ShowsMenuAsPrimaryAction);
#else
				Assert.Same(original, native.Flyout);
#endif
				handler.DisconnectHandler();
			});
#endif

		static void AssertMenu(IViewHandler handler, bool expected)
		{
#if IOS || MACCATALYST
			var native = Assert.IsAssignableFrom<UIKit.UIButton>(handler.PlatformView);
			Assert.Equal(expected, native.Menu is not null);
			Assert.Equal(expected, native.ShowsMenuAsPrimaryAction);
#elif ANDROID
			var native = Assert.IsAssignableFrom<global::Android.Views.View>(handler.PlatformView);
			using var node = native.CreateAccessibilityNodeInfo();
			Assert.NotNull(node);
			Assert.Equal(expected, node.CanOpenPopup());
#elif WINDOWS
			var native = Assert.IsAssignableFrom<Microsoft.UI.Xaml.Controls.Button>(handler.PlatformView);
			Assert.Equal(expected, native.Flyout is not null);
#endif
		}
	}
}
