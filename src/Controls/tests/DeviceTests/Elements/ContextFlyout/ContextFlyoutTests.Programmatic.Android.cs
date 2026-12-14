using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Android.Content;
using AndroidX.AppCompat.Widget;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;
using AView = Android.Views.View;

namespace Microsoft.Maui.DeviceTests
{
	public partial class ContextFlyoutTests
	{
		[Fact]
		public async Task ShowContextFlyoutRequiresLoadedTarget()
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(() =>
			{
				var label = CreateContextFlyoutTarget();
				CreateHandler<LabelHandler>(label);
				Assert.Throws<InvalidOperationException>(() => FlyoutBase.ShowContextFlyout(label));
			});
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task ProgrammaticPopupDoesNotChangeNativeGestures(bool longClickable)
		{
			SetupBuilder(handlers => handlers.AddHandler<Label, ContextMenuLabelHandler>());
			var label = CreateContextFlyoutTarget();
			await CreateHandlerAndAddToWindow<ContextMenuLabelHandler>(label, handler =>
			{
				var target = Assert.IsType<ContextMenuTextView>(handler.PlatformView);
				target.LongClickable = longClickable;
				try
				{
					FlyoutBase.SetContextFlyout(label, new MenuFlyout { new MenuFlyoutItem { Text = "Replacement action" } });
					FlyoutBase.ShowContextFlyout(label);
					Assert.Equal(longClickable, target.LongClickable);
					Assert.Equal(0, target.PresentationRequests);

					FlyoutBase.SetContextFlyout(label, null);
					Assert.Equal(longClickable, target.LongClickable);
					Assert.Equal(0, target.PresentationRequests);
				}
				finally
				{
					MauiContextMenu.Remove(target);
				}
			});
		}

		static Label CreateContextFlyoutTarget()
		{
			var label = new Label { Text = "Context menu", WidthRequest = 150, HeightRequest = 50 };
			FlyoutBase.SetContextFlyout(label, new MenuFlyout { new MenuFlyoutItem { Text = "Action" } });
			return label;
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ProgrammaticPopupClosesWhenContextFlyoutChanges(bool replace)
		{
			SetupBuilder();
			var label = CreateContextFlyoutTarget();
			await CreateHandlerAndAddToWindow<LabelHandler>(label, async handler =>
			{
				var target = handler.PlatformView;
				try
				{
					FlyoutBase.ShowContextFlyout(label);
					using var popupHelper = GetPopupHelper(GetProgrammaticPopup(target));
					await AssertEventually(() => IsPopupHelperShowing(popupHelper));

					FlyoutBase.SetContextFlyout(label, replace ? new MenuFlyout { new MenuFlyoutItem { Text = "Replacement" } } : null);

					Assert.False(GetProgrammaticPopupRegistry().TryGetValue(target, out _));
					await AssertEventually(() => !IsPopupHelperShowing(popupHelper));
				}
				finally
				{
					MauiContextMenu.Remove(target);
				}
			});
		}

		[Fact]
		public async Task ProgrammaticPopupClosesWhenHandlerDisconnects()
		{
			SetupBuilder();
			var label = CreateContextFlyoutTarget();
			await CreateHandlerAndAddToWindow<LabelHandler>(label, async handler =>
			{
				var target = handler.PlatformView;
				try
				{
					FlyoutBase.ShowContextFlyout(label);
					using var popupHelper = GetPopupHelper(GetProgrammaticPopup(target));
					await AssertEventually(() => IsPopupHelperShowing(popupHelper));
					Assert.True(target.IsAttachedToWindow);

					((IElementHandler)handler).DisconnectHandler();

					Assert.True(target.IsAttachedToWindow);
					Assert.False(GetProgrammaticPopupRegistry().TryGetValue(target, out _));
					await AssertEventually(() => !IsPopupHelperShowing(popupHelper));
				}
				finally
				{
					MauiContextMenu.Remove(target);
				}
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		public async Task ProgrammaticPopupShowsAndRejectsRemovedItems(bool clear, bool nested)
		{
			SetupBuilder();
			var clicks = 0;
			var commandCalls = 0;
			var item = new MenuFlyoutItem
			{
				Text = "Action",
				Command = new Command(() => commandCalls++)
			};
			item.Clicked += (_, _) => clicks++;
			var submenu = new MenuFlyoutSubItem { Text = "Submenu" };
			submenu.Add(item);
			var flyout = new MenuFlyout();
			flyout.Add(nested ? submenu : item);
			var label = CreateContextFlyoutTarget();
			FlyoutBase.SetContextFlyout(label, flyout);
			await CreateHandlerAndAddToWindow<LabelHandler>(label, async handler =>
			{
				try
				{
					FlyoutBase.ShowContextFlyout(label);
					var popup = GetProgrammaticPopup(handler.PlatformView);
					await AssertEventually(() => IsPopupShowing(popup),
						message: "The native Android popup must actually be showing.");
					var menu = nested ? popup.Menu.GetItem(0).SubMenu : popup.Menu;
					Assert.NotNull(menu);
					var nativeItem = menu.GetItem(0);
					Assert.NotNull(nativeItem);
					Assert.True(menu.PerformIdentifierAction(nativeItem.ItemId, 0));
					Assert.Equal(1, clicks);
					Assert.Equal(1, commandCalls);

					MauiContextMenu.Remove(handler.PlatformView);
					FlyoutBase.ShowContextFlyout(label);
					popup = GetProgrammaticPopup(handler.PlatformView);
					await AssertEventually(() => IsPopupShowing(popup));
					menu = nested ? popup.Menu.GetItem(0).SubMenu : popup.Menu;
					nativeItem = menu.GetItem(0);
					if (clear)
						flyout.Clear();
					else if (nested)
						flyout.Remove(submenu);
					else
						flyout.Remove(item);

					menu.PerformIdentifierAction(nativeItem.ItemId, 0);
					Assert.Equal(1, clicks);
					Assert.Equal(1, commandCalls);
				}
				finally
				{
					MauiContextMenu.Remove(handler.PlatformView);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ProgrammaticPopupRejectsItemsDisabledAfterOpening(bool disableSubmenu)
		{
			SetupBuilder();
			var clicks = 0;
			var commandCalls = 0;
			var item = new MenuFlyoutItem { Text = "Action", Command = new Command(() => commandCalls++) };
			item.Clicked += (_, _) => clicks++;
			var submenu = new MenuFlyoutSubItem { Text = "Submenu" };
			submenu.Add(item);
			var label = CreateContextFlyoutTarget();
			FlyoutBase.SetContextFlyout(label, new MenuFlyout { submenu });
			await CreateHandlerAndAddToWindow<LabelHandler>(label, async handler =>
			{
				try
				{
					FlyoutBase.ShowContextFlyout(label);
					var popup = GetProgrammaticPopup(handler.PlatformView);
					await AssertEventually(() => IsPopupShowing(popup));
					var menu = popup.Menu.GetItem(0).SubMenu;
					Assert.NotNull(menu);
					var nativeItem = menu.GetItem(0);
					if (disableSubmenu)
						submenu.IsEnabled = false;
					else
						item.IsEnabled = false;

					Assert.True(nativeItem.IsEnabled);
					menu.PerformIdentifierAction(nativeItem.ItemId, 0);
					Assert.Equal(0, clicks);
					Assert.Equal(0, commandCalls);
				}
				finally
				{
					MauiContextMenu.Remove(handler.PlatformView);
				}
			});
		}

		[Fact]
		public async Task ProgrammaticPopupReopensAfterNativeDismissal()
		{
			SetupBuilder();
			var label = CreateContextFlyoutTarget();
			await CreateHandlerAndAddToWindow<LabelHandler>(label, async handler =>
			{
				try
				{
					FlyoutBase.ShowContextFlyout(label);
					var popup = GetProgrammaticPopup(handler.PlatformView);
					await AssertEventually(() => IsPopupShowing(popup));

					popup.Dismiss();
					var registry = GetProgrammaticPopupRegistry();
					await AssertEventually(() => !registry.TryGetValue(handler.PlatformView, out _),
						message: "Native dismissal must remove the presenter without calling Remove.");

					FlyoutBase.ShowContextFlyout(label);
					var reopenedPopup = GetProgrammaticPopup(handler.PlatformView);
					Assert.NotSame(popup, reopenedPopup);
					await AssertEventually(() => IsPopupShowing(reopenedPopup),
						message: "The native Android popup must be visible after reopening.");
				}
				finally
				{
					MauiContextMenu.Remove(handler.PlatformView);
				}
			});
		}

		[Fact]
		public async Task ProgrammaticPopupClosesWhenCompatibilityRendererDisconnects()
		{
			SetupBuilder(handlers => handlers.AddHandler<ContextFlyoutRendererTarget, ContextFlyoutTargetRenderer>());
			var view = new ContextFlyoutRendererTarget { WidthRequest = 150, HeightRequest = 50 };
			FlyoutBase.SetContextFlyout(view, new MenuFlyout { new MenuFlyoutItem { Text = "Action" } });
			await CreateHandlerAndAddToWindow<ContextFlyoutTargetRenderer>(view, async renderer =>
			{
				var target = Assert.IsAssignableFrom<AView>(((IElementHandler)renderer).PlatformView);
				try
				{
					FlyoutBase.ShowContextFlyout(view);
					using var popupHelper = GetPopupHelper(GetProgrammaticPopup(target));
					await AssertEventually(() => IsPopupHelperShowing(popupHelper));

					((IElementHandler)renderer).DisconnectHandler();

					Assert.True(target.IsAttachedToWindow);
					Assert.False(GetProgrammaticPopupRegistry().TryGetValue(target, out _));
					await AssertEventually(() => !IsPopupHelperShowing(popupHelper));
				}
				finally
				{
					MauiContextMenu.Remove(target);
				}
			});
		}

		[Fact]
#pragma warning disable CS0618 // Frame remains supported through its compatibility renderer.
		public async Task ProgrammaticPopupClosesWhenFrameRendererDisconnects()
		{
			SetupBuilder(handlers => handlers.AddHandler<Frame, ContextFlyoutFrameRenderer>());
			var frame = new Frame { WidthRequest = 150, HeightRequest = 50 };
			FlyoutBase.SetContextFlyout(frame, new MenuFlyout { new MenuFlyoutItem { Text = "Action" } });
			await CreateHandlerAndAddToWindow<ContextFlyoutFrameRenderer>(frame, async renderer =>
			{
				AView target = renderer;
				try
				{
					FlyoutBase.ShowContextFlyout(frame);
					using var popupHelper = GetPopupHelper(GetProgrammaticPopup(target));
					await AssertEventually(() => IsPopupHelperShowing(popupHelper));

					(bool Attached, bool PopupRegistered)? stateAtDisposal = null;
					renderer.OnDisposing = () => stateAtDisposal =
						(target.IsAttachedToWindow, GetProgrammaticPopupRegistry().TryGetValue(target, out _));
					((IElementHandler)renderer).DisconnectHandler();

					Assert.NotNull(stateAtDisposal);
					Assert.True(stateAtDisposal.Value.Attached);
					Assert.False(stateAtDisposal.Value.PopupRegistered);
					Assert.False(GetProgrammaticPopupRegistry().TryGetValue(target, out _));
					await AssertEventually(() => !IsPopupHelperShowing(popupHelper));
				}
				finally
				{
					MauiContextMenu.Remove(target);
				}
			});
		}

		sealed class ContextFlyoutFrameRenderer : Microsoft.Maui.Controls.Handlers.Compatibility.FrameRenderer
		{
			public ContextFlyoutFrameRenderer(Context context) : base(context)
			{
			}

			internal Action OnDisposing { get; set; }

			protected override void Dispose(bool disposing)
			{
				var onDisposing = OnDisposing;
				OnDisposing = null;
				if (disposing)
					onDisposing?.Invoke();
				base.Dispose(disposing);
			}
		}
#pragma warning restore CS0618

		class ContextFlyoutRendererTarget : View
		{
		}

		class ContextFlyoutTargetRenderer : Microsoft.Maui.Controls.Handlers.Compatibility.VisualElementRenderer<ContextFlyoutRendererTarget>
		{
			public ContextFlyoutTargetRenderer(Context context) : base(context)
			{
			}
		}

		static ConditionalWeakTable<AView, MauiContextMenu> GetProgrammaticPopupRegistry()
		{
			var registryField = typeof(MauiContextMenu).GetField("s_menus", BindingFlags.Static | BindingFlags.NonPublic);
			Assert.NotNull(registryField);
			return Assert.IsType<ConditionalWeakTable<AView, MauiContextMenu>>(registryField.GetValue(null));
		}

		static PopupMenu GetProgrammaticPopup(AView target)
		{
			var registry = GetProgrammaticPopupRegistry();
			Assert.True(registry.TryGetValue(target, out var presenter));
			var popupField = typeof(MauiContextMenu).GetField("_popup", BindingFlags.Instance | BindingFlags.NonPublic);
			Assert.NotNull(popupField);
			return Assert.IsType<PopupMenu>(popupField.GetValue(presenter));
		}

		static bool IsPopupShowing(PopupMenu popup)
		{
			using var helper = GetPopupHelper(popup);
			return IsPopupHelperShowing(helper);
		}

		static Java.Lang.Object GetPopupHelper(PopupMenu popup)
		{
			// PopupMenu has no public visibility API; observe AppCompat's actual popup helper.
			using var field = popup.Class.GetDeclaredField("mPopup");
			field.Accessible = true;
			var helper = field.Get(popup);
			Assert.NotNull(helper);
			return helper;
		}

		static bool IsPopupHelperShowing(Java.Lang.Object helper)
		{
			using var method = helper.Class.GetMethod("isShowing");
			using var result = method.Invoke(helper);
			return Assert.IsType<Java.Lang.Boolean>(result).BooleanValue();
		}

		class ContextMenuLabelHandler : LabelHandler
		{
			protected override AppCompatTextView CreatePlatformView() => new ContextMenuTextView(Context);
		}

		class ContextMenuTextView : MauiTextView
		{
			public ContextMenuTextView(Context context) : base(context)
			{
			}

			internal int PresentationRequests { get; private set; }

			public override bool ShowContextMenu()
			{
				PresentationRequests++;
				throw new InvalidOperationException("Programmatic opening must not invoke native context-menu gestures.");
			}

			public override bool ShowContextMenu(float x, float y)
			{
				PresentationRequests++;
				throw new InvalidOperationException("Programmatic opening must not invoke native context-menu gestures.");
			}
		}
	}
}
