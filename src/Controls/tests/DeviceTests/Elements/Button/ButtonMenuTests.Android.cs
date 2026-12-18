using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Android.Graphics.Drawables;
using AndroidX.Core.View;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests
{
	public partial class ButtonMenuTests
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task NativeActivationUsesReplacementMenu(bool imageButton)
		{
			View button = imageButton ? new ImageButton() : new Button();
			var commandCount = 0;
			var clickCount = 0;
			var firstCount = 0;
			var replacementCount = 0;
			button.SetValue(Button.CommandProperty, new Command(() => commandCount++));
			if (button is Button textButton)
				textButton.Clicked += (_, _) => clickCount++;
			else if (button is ImageButton image)
				image.Clicked += (_, _) => clickCount++;
			FlyoutBase.SetMenu(button, new MenuFlyout
			{
				new MenuFlyoutItem { Text = "First", Command = new Command(() => firstCount++) }
			});

			await AttachAndRun(button, async handler =>
			{
				var native = Assert.IsAssignableFrom<global::Android.Views.View>(handler.PlatformView);
				native.PerformClick();
				var first = await WaitForPopup(handler);
				Assert.Equal("First", first.Menu.GetItem(0).TitleFormatted.ToString());

				FlyoutBase.SetMenu(button, new MenuFlyout
				{
					new MenuFlyoutItem { Text = "Replacement", Command = new Command(() => replacementCount++) }
				});
				Assert.False(first.IsShowing);
				native.PerformClick();
				var replacement = await WaitForPopup(handler);
				Assert.Equal(1, replacement.Menu.Size());
				var item = replacement.Menu.GetItem(0);
				Assert.Equal("Replacement", item.TitleFormatted.ToString());
				Assert.True(replacement.Menu.PerformIdentifierAction(item.ItemId, 0));
				Assert.Equal(1, replacementCount);
				Assert.Equal(0, firstCount);
				Assert.Equal(0, commandCount);
				Assert.Equal(0, clickCount);

				button.ClearValue(FlyoutBase.MenuProperty);
				native.PerformClick();
				Assert.Equal(1, commandCount);
				Assert.Equal(1, clickCount);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task NativeSubmenuDispatchesOnlyEnabledChild(bool imageButton)
		{
			View button = imageButton ? new ImageButton() : new Button();
			var enabledSelections = 0;
			var disabledSelections = 0;
			var more = new MenuFlyoutSubItem { Text = "More" };
			more.Add(new MenuFlyoutItem { Text = "Open", Command = new Command(() => enabledSelections++) });
			more.Add(new MenuFlyoutItem
			{
				Text = "Unavailable",
				IsEnabled = false,
				Command = new Command(() => disabledSelections++)
			});
			var disabled = new MenuFlyoutSubItem { Text = "Disabled", IsEnabled = false };
			disabled.Add(new MenuFlyoutItem { Text = "Hidden", Command = new Command(() => disabledSelections++) });
			FlyoutBase.SetMenu(button, new MenuFlyout { more, disabled });

			await AttachAndRun(button, async handler =>
			{
				var native = Assert.IsAssignableFrom<global::Android.Views.View>(handler.PlatformView);
				native.PerformClick();
				var popup = await WaitForPopup(handler);
				var disabledItem = popup.Menu.GetItem(1);
				Assert.False(disabledItem.IsEnabled);
				Assert.False(popup.Menu.PerformIdentifierAction(disabledItem.ItemId, 0));

				var moreItem = popup.Menu.GetItem(0);
				var submenu = Assert.IsAssignableFrom<global::Android.Views.ISubMenu>(moreItem.SubMenu);
				Assert.Equal(2, submenu.Size());
				await ClickFirstPopupRow(popup);
				Assert.Same(popup, GetPopup(GetMenuController(handler)));
				var unavailable = submenu.GetItem(1);
				Assert.False(unavailable.IsEnabled);
				Assert.False(submenu.PerformIdentifierAction(unavailable.ItemId, 0));

				var open = submenu.GetItem(0);
				Assert.Equal("Open", open.TitleFormatted.ToString());
				Assert.True(submenu.PerformIdentifierAction(open.ItemId, 0));
				Assert.Equal(1, enabledSelections);
				Assert.Equal(0, disabledSelections);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task OpenSubmenuDoesNotDispatchStaleChildWhileSubmenuIsDisabled(bool imageButton)
		{
			View button = imageButton ? new ImageButton() : new Button();
			var clicks = 0;
			var item = new HandlerlessMenuItem(() => clicks++);
			var submenu = new MenuFlyoutSubItem { Text = "More" };
			submenu.Add(item);
			var menu = new MenuFlyout { submenu };
			FlyoutBase.SetMenu(button, menu);

			await AttachAndRun(button, async handler =>
			{
				var native = Assert.IsAssignableFrom<global::Android.Views.View>(handler.PlatformView);
				var open = await OpenSubmenu();

				submenu.IsEnabled = false;
				Assert.True(item.IsEnabled);
				Assert.True(open.GetItem(0).IsEnabled);
				Assert.Same(menu, FlyoutBase.GetMenu(button));
				Assert.False(open.PerformIdentifierAction(open.GetItem(0).ItemId, 0));
				Assert.Equal(0, clicks);

				submenu.IsEnabled = true;
				open = await OpenSubmenu();
				Assert.True(open.PerformIdentifierAction(open.GetItem(0).ItemId, 0));
				Assert.Equal(1, clicks);

				async Task<global::Android.Views.ISubMenu> OpenSubmenu()
				{
					native.PerformClick();
					var popup = await WaitForPopup(handler);
					var parent = popup.Menu.GetItem(0);
					await ClickFirstPopupRow(popup);
					Assert.Same(popup, GetPopup(GetMenuController(handler)));
					return Assert.IsAssignableFrom<global::Android.Views.ISubMenu>(parent.SubMenu);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task FailedIconDoesNotPreventNativeMenuSelection(bool imageButton)
		{
			View button = imageButton ? new ImageButton() : new Button();
			var selected = false;
			FlyoutBase.SetMenu(button, new MenuFlyout
			{
				new MenuFlyoutItem
				{
					Text = "Unavailable icon",
					IconImageSource = ImageSource.FromStream(() => throw new IOException("Missing optional icon"))
				},
				new MenuFlyoutItem { Text = "Open", Command = new Command(() => selected = true) }
			});

			await AttachAndRun(button, async handler =>
			{
				var native = Assert.IsAssignableFrom<global::Android.Views.View>(handler.PlatformView);
				native.PerformClick();
				var popup = await WaitForPopup(handler);
				Assert.Equal(2, popup.Menu.Size());
				Assert.Null(popup.Menu.GetItem(0).Icon);
				Assert.True(popup.Menu.PerformIdentifierAction(popup.Menu.GetItem(1).ItemId, 0));
				Assert.True(selected);
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ItemRemovedWhileIconLoadsDoesNotDispatch(bool imageButton)
		{
			var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var removedCommands = 0;
			var removedClicks = 0;
			var remainingCommands = 0;
			View button = imageButton ? new ImageButton() : new Button();
			var removed = new MenuFlyoutItem
			{
				Text = "Pending",
				IconImageSource = ImageSource.FromStream(async token =>
				{
					started.TrySetResult();
					await release.Task.WaitAsync(token);
					return Stream.Null;
				}),
				Command = new Command(() => removedCommands++)
			};
			removed.Clicked += (_, _) => removedClicks++;
			var menu = new MenuFlyout
			{
				removed,
				new MenuFlyoutItem { Text = "Remaining", Command = new Command(() => remainingCommands++) }
			};
			FlyoutBase.SetMenu(button, menu);

			await AttachAndRun(button, async handler =>
			{
				var native = Assert.IsAssignableFrom<global::Android.Views.View>(handler.PlatformView);
				try
				{
					native.PerformClick();
					await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
					Assert.True(menu.Remove(removed));
					Assert.True(removed.IsEnabled);
					release.SetResult();

					var popup = await WaitForPopup(handler);
					var stale = popup.Menu.GetItem(0);
					Assert.Equal("Pending", stale.TitleFormatted.ToString());
					Assert.True(stale.IsEnabled);
					Assert.False(popup.Menu.PerformIdentifierAction(stale.ItemId, 0));
					Assert.Equal(0, removedCommands);
					Assert.Equal(0, removedClicks);

					native.PerformClick();
					var reopened = await WaitForPopup(handler);
					Assert.Equal(1, reopened.Menu.Size());
					Assert.True(reopened.Menu.PerformIdentifierAction(reopened.Menu.GetItem(0).ItemId, 0));
					Assert.Equal(1, remainingCommands);
				}
				finally
				{
					release.TrySetResult();
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task DisablingButtonWhileIconLoadsPreventsPopup(bool imageButton)
		{
			var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var selected = false;
			View button = imageButton ? new ImageButton() : new Button();
			var menu = new MenuFlyout
			{
				new MenuFlyoutItem
				{
					Text = "Pending",
					IconImageSource = ImageSource.FromStream(async token =>
					{
						started.TrySetResult();
						await release.Task.WaitAsync(token);
						return Stream.Null;
					}),
					Command = new Command(() => selected = true)
				}
			};
			FlyoutBase.SetMenu(button, menu);

			await AttachAndRun(button, async handler =>
			{
				var native = Assert.IsAssignableFrom<global::Android.Views.View>(handler.PlatformView);
				var controller = GetMenuController(handler);
				try
				{
					native.PerformClick();
					await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
					Assert.NotNull(GetPopup(controller));

					button.IsEnabled = false;
					release.SetResult();
					await AssertEventually(() => GetPopup(controller) is not { } popup || popup.IsShowing);
					Assert.Null(GetPopup(controller));
					Assert.Same(menu, FlyoutBase.GetMenu(button));

					button.IsEnabled = true;
					native.PerformClick();
					var reopened = await WaitForPopup(handler);
					Assert.True(reopened.Menu.PerformIdentifierAction(reopened.Menu.GetItem(0).ItemId, 0));
					Assert.True(selected);
				}
				finally
				{
					release.TrySetResult();
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task OpenPopupDoesNotDispatchWhileOwnerIsDisabled(bool imageButton)
		{
			var commands = 0;
			var clicks = 0;
			View button = imageButton ? new ImageButton() : new Button();
			var item = new MenuFlyoutItem { Text = "Open", Command = new Command(() => commands++) };
			item.Clicked += (_, _) => clicks++;
			var menu = new MenuFlyout { item };
			FlyoutBase.SetMenu(button, menu);

			await AttachAndRun(button, async handler =>
			{
				var native = Assert.IsAssignableFrom<global::Android.Views.View>(handler.PlatformView);
				native.PerformClick();
				var popup = await WaitForPopup(handler);
				var nativeItem = popup.Menu.GetItem(0);

				button.IsEnabled = false;
				Assert.Same(menu, FlyoutBase.GetMenu(button));
				Assert.True(item.IsEnabled);
				Assert.True(nativeItem.IsEnabled);
				Assert.True(popup.IsShowing);
				Assert.False(popup.Menu.PerformIdentifierAction(nativeItem.ItemId, 0));
				Assert.Equal(0, commands);
				Assert.Equal(0, clicks);

				button.IsEnabled = true;
				native.PerformClick();
				var reopened = await WaitForPopup(handler);
				Assert.NotSame(popup, reopened);
				Assert.True(reopened.Menu.PerformIdentifierAction(reopened.Menu.GetItem(0).ItemId, 0));
				Assert.Equal(1, commands);
				Assert.Equal(1, clicks);
			});
		}

		[Theory]
		[InlineData(false, "clear")]
		[InlineData(true, "clear")]
		[InlineData(false, "replace")]
		[InlineData(true, "replace")]
		[InlineData(false, "disconnect")]
		[InlineData(true, "disconnect")]
		public async Task MenuTeardownCancelsPendingIcon(bool imageButton, string teardown)
		{
			var started = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
			var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			View button = imageButton ? new ImageButton() : new Button();
			FlyoutBase.SetMenu(button, new MenuFlyout
			{
				new MenuFlyoutItem
				{
					Text = "Pending",
					IconImageSource = ImageSource.FromStream(async token =>
					{
						started.SetResult(token);
						try
						{
							await release.Task.WaitAsync(token);
							return Stream.Null;
						}
						finally
						{
							finished.SetResult();
						}
					})
				}
			});

			await AttachAndRun(button, async handler =>
			{
				var native = Assert.IsAssignableFrom<global::Android.Views.View>(handler.PlatformView);
				var controller = GetMenuController(handler);
				try
				{
					native.PerformClick();
					var token = await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
					Assert.False(token.IsCancellationRequested);
					if (teardown == "disconnect")
						handler.DisconnectHandler();
					else
						FlyoutBase.SetMenu(button, teardown == "replace" ? new MenuFlyout() : null);

					Assert.True(token.IsCancellationRequested);
					await finished.Task.WaitAsync(TimeSpan.FromSeconds(5));
					await AssertEventually(() => GetPopup(controller) is null);
				}
				finally
				{
					release.TrySetResult();
				}
			});
		}

		[Theory]
		[InlineData(false, "clear")]
		[InlineData(true, "clear")]
		[InlineData(false, "replace")]
		[InlineData(true, "replace")]
		[InlineData(false, "disconnect")]
		[InlineData(true, "disconnect")]
		public async Task MenuTeardownStopsWaitingForIconThatIgnoresCancellation(bool imageButton, string teardown)
		{
			var service = new PendingMenuIconService();
			EnsureHandlerCreated(builder => builder.ConfigureImageSources(services =>
				services.AddService<IFontImageSource>(_ => service)));

			View button = imageButton ? new ImageButton() : new Button();
			FlyoutBase.SetMenu(button, new MenuFlyout
			{
				new MenuFlyoutItem { Text = "Pending", IconImageSource = new FontImageSource { Glyph = "X" } }
			});

			await AttachAndRun(button, async handler =>
			{
				var controller = GetMenuController(handler);
				var showAsync = controller.GetType().GetMethod("ShowAsync", BindingFlags.Instance | BindingFlags.NonPublic);
				var presentation = Assert.IsAssignableFrom<Task>(showAsync.Invoke(controller, null));
				var timeout = TimeSpan.FromSeconds(5);
				var disposed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				using var drawable = new ColorDrawable();
				using var icon = new ImageSourceServiceResult(drawable, () => disposed.SetResult());

				try
				{
					var token = await service.Started.Task.WaitAsync(timeout);
					Assert.False(token.IsCancellationRequested);
					if (teardown == "disconnect")
						handler.DisconnectHandler();
					else
						FlyoutBase.SetMenu(button, teardown == "replace" ? new MenuFlyout() : null);
					Assert.True(token.IsCancellationRequested);
					await presentation.WaitAsync(timeout);
					Assert.False(service.Result.Task.IsCompleted);

					service.Result.SetResult(icon);
					await disposed.Task.WaitAsync(timeout);
					Assert.Null(GetPopup(controller));
				}
				finally
				{
					service.Result.TrySetResult(null);
					await presentation.WaitAsync(timeout);
				}
			});
		}

		sealed class PendingMenuIconService : ImageSourceService, IImageSourceService<IFontImageSource>
		{
			public TaskCompletionSource<CancellationToken> Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
			public TaskCompletionSource<IImageSourceServiceResult<Drawable>> Result { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

			public override Task<IImageSourceServiceResult<Drawable>> GetDrawableAsync(
				IImageSource imageSource, global::Android.Content.Context context, CancellationToken cancellationToken = default)
			{
				Started.SetResult(cancellationToken);
				return Result.Task;
			}
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public Task MenuTeardownRestoresNativeAccessibilityDelegate(bool imageButton, bool disconnect) =>
			InvokeOnMainThreadAsync(() =>
			{
				View button = imageButton ? new ImageButton() : new Button();
				var handler = CreateHandler(button);
				var native = Assert.IsAssignableFrom<global::Android.Views.View>(handler.PlatformView);
				using var original = new AccessibilityDelegateCompat();
				ViewCompat.SetAccessibilityDelegate(native, original);

				FlyoutBase.SetMenu(button, new MenuFlyout());
				var wrapper = Assert.IsType<MauiAccessibilityDelegateCompat>(ViewCompat.GetAccessibilityDelegate(native));
				Assert.Same(original, wrapper.WrappedDelegate);
				if (disconnect)
					handler.DisconnectHandler();
				else
					button.ClearValue(FlyoutBase.MenuProperty);

				Assert.Same(original, ViewCompat.GetAccessibilityDelegate(native));
				Assert.Null(wrapper.Handler);
				handler.DisconnectHandler();
			});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task MenuButtonWithSharedAccessibilityDelegateCanOpenPopup(bool imageButton) =>
			InvokeOnMainThreadAsync(() =>
			{
				View button = imageButton ? new ImageButton() : new Button();
				var handler = CreateHandler(button);
				var native = Assert.IsAssignableFrom<global::Android.Views.View>(handler.PlatformView);

				FlyoutBase.SetMenu(button, new MenuFlyout());
				Assert.IsType<SemanticAccessibilityDelegate>(ViewCompat.GetAccessibilityDelegate(native));
				using (var info = native.CreateAccessibilityNodeInfo())
					Assert.True(info.CanOpenPopup());

				button.ClearValue(FlyoutBase.MenuProperty);
				using (var info = native.CreateAccessibilityNodeInfo())
					Assert.False(info.CanOpenPopup());
				handler.DisconnectHandler();
			});

		static object GetMenuController(IElementHandler handler)
		{
			var controller = handler.GetType().GetField("_menu", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(handler);
			Assert.NotNull(controller);
			return controller;
		}

		// REVERT PROBE ONLY: adapts the #42025 test helpers to the pre-fix PopupMenu field type.
		static readonly System.Runtime.CompilerServices.ConditionalWeakTable<AndroidX.AppCompat.Widget.PopupMenu, ProbePopup> s_probePopups = new();

#pragma warning disable XAOBS001
		sealed class ProbePopup
		{
			readonly AndroidX.AppCompat.Widget.PopupMenu _popup;
			public ProbePopup(AndroidX.AppCompat.Widget.PopupMenu popup) => _popup = popup;
			AndroidX.AppCompat.View.Menu.MenuPopupHelper Helper
			{
				get
				{
					using var popupField = _popup.Class.GetDeclaredField("mPopup");
					popupField.Accessible = true;
					return global::Android.Runtime.Extensions.JavaCast<AndroidX.AppCompat.View.Menu.MenuPopupHelper>(popupField.Get(_popup));
				}
			}
			public global::Android.Views.IMenu Menu => _popup.Menu;
			public bool IsShowing => Helper.IsShowing;
			public global::Android.Widget.ListView ListView => IsShowing ? Helper.ListView : null;
		}
#pragma warning restore XAOBS001

		static ProbePopup GetPopup(object controller) =>
			controller.GetType().GetField("_popup", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(controller) is AndroidX.AppCompat.Widget.PopupMenu popup
				? s_probePopups.GetValue(popup, p => new ProbePopup(p))
				: null;

		static async Task ClickFirstPopupRow(ProbePopup popup)
		{
			// The ListView supplies the preferred presenter and submenu flags to AppCompat.
			var list = Assert.IsAssignableFrom<global::Android.Widget.ListView>(popup.ListView);
			global::Android.Views.View row = null;
			await AssertEventually(() => (row = list.GetChildAt(0)) is not null);
			Assert.True(list.PerformItemClick(row, 0, list.GetItemIdAtPosition(0)));
		}

		static async Task<ProbePopup> WaitForPopup(IElementHandler handler)
		{
			var controller = GetMenuController(handler);
			ProbePopup popup = null;
			await AssertEventually(() =>
			{
				popup = GetPopup(controller);
				return popup is not null && popup.IsShowing;
			});
			return popup;
		}
	}
}
