#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Android.OS;
using Android.Views;
using AndroidX.Core.View.Accessibility;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Xunit;
using AView = Android.Views.View;

namespace Microsoft.Maui.DeviceTests
{
	public partial class ContextFlyoutTests
	{
		[Fact]
		public Task MappingToTransformedViewReusesScratchStorage() =>
			InvokeOnMainThreadAsync(() =>
			{
				var context = global::Android.App.Application.Context;
				using var root = new global::Android.Widget.FrameLayout(context);
				using var target = new AView(context) { TranslationX = 8 };
				root.AddView(target);
				root.Layout(0, 0, 100, 100);
				target.Layout(16, 20, 64, 68);

				var matrix = target.Matrix!;
				Assert.False(matrix.IsIdentity);
				const int iterations = 128;
				for (int i = 0; i < iterations; i++)
					Assert.True(ContextFlyoutManager.TryMapToLocal(root, target, 32, 28, out _, out _));

				var peersBefore = Java.Interop.JniEnvironment.Runtime.ValueManager.GetSurfacedPeers().Count;
				var bytesBefore = GC.GetAllocatedBytesForCurrentThread();
				var allMapped = true;
				for (int i = 0; i < iterations; i++)
				{
					allMapped &= ContextFlyoutManager.TryMapToLocal(root, target, 32, 28, out var x, out var y) &&
						x == 8 && y == 8;
				}
				var bytesAllocated = GC.GetAllocatedBytesForCurrentThread() - bytesBefore;
				var peerGrowth = Java.Interop.JniEnvironment.Runtime.ValueManager.GetSurfacedPeers().Count - peersBefore;
				GC.KeepAlive(matrix);

				Assert.True(allMapped);
				Assert.InRange(bytesAllocated, 0L, 1024L);
				// The registry is process-wide, so allow a few peers from unrelated runtime activity.
				Assert.True(peerGrowth <= 4, $"Surfaced {peerGrowth} additional Java peers.");
			});

		[Fact(DisplayName = "Context flyout manager is only attached when a ContextFlyout is set and doesn't change touch handling")]
		public async Task ManagerIsAttachedOnlyWithContextFlyout()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() => WithTouchTracker(() =>
			{
				var label = new Label { Text = "Target" };
				var handler = CreateHandler<LabelHandler>(label);
				var view = handler.PlatformView;
				var wasClickable = view.Clickable;
				var wasLongClickable = view.LongClickable;

				Assert.Null(ContextFlyoutManager.Get(view));

				FlyoutBase.SetContextFlyout(label, CreateFlyout(out _));
				var manager = ContextFlyoutManager.Get(view);
				Assert.NotNull(manager);
				Assert.False(manager!.UsesLongClickFallback);
				Assert.Equal(wasClickable, view.Clickable);
				Assert.Equal(wasLongClickable, view.LongClickable);

				FlyoutBase.SetContextFlyout(label, null);
				Assert.Null(ContextFlyoutManager.Get(view));
			}));
		}

		[Fact(DisplayName = "Context menu contains items, sub menus, separators and disabled state")]
		public async Task ContextMenuIsBuiltFromFlyout()
		{
			SetupBuilder();
			var label = new Label { Text = "Target" };
			FlyoutBase.SetContextFlyout(label, CreateFlyout(out _));

			await WithTouchTrackerAsync(() => AttachAndRun(label, handler =>
			{
				var manager = ContextFlyoutManager.Get((AView)handler.PlatformView!)!;
				Assert.True(manager.Show());

				var menu = manager.Menu!;
				Assert.Equal(3, menu.Size());

				var copy = menu.GetItem(0)!;
				var disabled = menu.GetItem(1)!;
				var edit = menu.GetItem(2)!;

				Assert.Equal("Copy", copy.TitleFormatted?.ToString());
				Assert.True(copy.IsEnabled);
				Assert.Equal("Disabled", disabled.TitleFormatted?.ToString());
				Assert.False(disabled.IsEnabled);

				// Items after a separator are in another group, which Android draws a divider for
				Assert.Equal(copy.GroupId, disabled.GroupId);
				Assert.NotEqual(copy.GroupId, edit.GroupId);

				Assert.Equal("Edit", edit.TitleFormatted?.ToString());
				Assert.True(edit.HasSubMenu);
				Assert.Equal("Nested", edit.SubMenu!.GetItem(0)!.TitleFormatted?.ToString());

				manager.Dismiss();
			}));
		}

		[Fact(DisplayName = "Choosing a context menu item runs its command with the bound parameter")]
		public async Task ChoosingMenuItemRunsCommand()
		{
			SetupBuilder();
			object? executedParameter = null;
			var disabledExecuted = false;
			var nestedClicked = false;

			var flyout = CreateFlyout(out var nested);
			var copy = (MenuFlyoutItem)flyout[0];
			copy.Command = new Command(p => executedParameter = p);
			copy.SetBinding(MenuItem.CommandParameterProperty, new Binding(nameof(ContextMenuViewModel.Title)));
			((MenuFlyoutItem)flyout[1]).Clicked += (_, _) => disabledExecuted = true;
			nested.Clicked += (_, _) => nestedClicked = true;

			var label = new Label { Text = "Target", BindingContext = new ContextMenuViewModel { Title = "parameter" } };
			FlyoutBase.SetContextFlyout(label, flyout);

			await WithTouchTrackerAsync(() => AttachAndRun(label, handler =>
			{
				var manager = ContextFlyoutManager.Get((AView)handler.PlatformView!)!;

				Assert.True(manager.Show());
				var menu = manager.Menu!;
				menu.PerformIdentifierAction(menu.GetItem(0)!.ItemId, 0);
				Assert.Equal("parameter", executedParameter);

				Assert.True(manager.Show());
				menu = manager.Menu!;
				menu.PerformIdentifierAction(menu.GetItem(1)!.ItemId, 0);
				Assert.False(disabledExecuted);

				Assert.True(manager.Show());
				menu = manager.Menu!;
				var subMenu = menu.GetItem(2)!.SubMenu!;
				subMenu.PerformIdentifierAction(subMenu.GetItem(0)!.ItemId, 0);
				Assert.True(nestedClicked);

				manager.Dismiss();
			}));
		}

		[Fact(DisplayName = "Context menu reflects the current state of the items every time it opens")]
		public async Task ContextMenuIsRebuiltWithCurrentState()
		{
			SetupBuilder();
			var flyout = CreateFlyout(out var nested);
			var bound = new MenuFlyoutItem();
			bound.SetBinding(MenuFlyoutItem.TextProperty, new Binding(nameof(ContextMenuViewModel.Title)));
			flyout.Add(bound);
			var viewModel = new ContextMenuViewModel { Title = "Before" };
			var label = new Label { Text = "Target", BindingContext = viewModel };
			FlyoutBase.SetContextFlyout(label, flyout);

			await WithTouchTrackerAsync(() => AttachAndRun(label, handler =>
			{
				var manager = ContextFlyoutManager.Get((AView)handler.PlatformView!)!;

				Assert.True(manager.Show());
				Assert.Equal("Before", manager.Menu!.GetItem(3)!.TitleFormatted?.ToString());

				viewModel.Title = "After";
				nested.Text = "Nested renamed";
				flyout.RemoveAt(0);

				Assert.True(manager.Show());
				var menu = manager.Menu!;
				Assert.Equal(3, menu.Size());
				Assert.Equal("After", menu.GetItem(2)!.TitleFormatted?.ToString());
				Assert.Equal("Nested renamed", menu.GetItem(1)!.SubMenu!.GetItem(0)!.TitleFormatted?.ToString());

				manager.Dismiss();
			}));
		}

		[Fact(DisplayName = "Disabled or input transparent views don't open a context menu")]
		public async Task DisabledViewHasNoContextMenu()
		{
			SetupBuilder();
			var label = new Label { Text = "Target" };
			FlyoutBase.SetContextFlyout(label, CreateFlyout(out _));

			await WithTouchTrackerAsync(() => AttachAndRun(label, handler =>
			{
				var manager = ContextFlyoutManager.Get((AView)handler.PlatformView!)!;

				label.IsEnabled = false;
				Assert.False(manager.Show());

				label.IsEnabled = true;
				label.InputTransparent = true;
				Assert.False(manager.Show());

				label.InputTransparent = false;
				Assert.True(manager.Show());
				manager.Dismiss();
			}));
		}

		[Fact(DisplayName = "Accessibility long-click action opens the context menu")]
		public async Task AccessibilityActionOpensContextMenu()
		{
			SetupBuilder();
			var label = new Label { Text = "Target" };
			FlyoutBase.SetContextFlyout(label, CreateFlyout(out _));

			await WithTouchTrackerAsync(() => AttachAndRun(label, handler =>
			{
				var view = (AView)handler.PlatformView!;
				var manager = ContextFlyoutManager.Get(view)!;

				using var node = view.CreateAccessibilityNodeInfo()!;
				Assert.Contains(node.ActionList!, a => a.Id == AccessibilityNodeInfoCompat.ActionLongClick);

				Assert.True(view.PerformAccessibilityAction(global::Android.Views.Accessibility.Action.LongClick, null));
				Assert.NotNull(manager.Menu);

				// Like a native long click that isn't a touch, the menu opens as a dialog rather than at a position
				Assert.Null(manager.MenuPosition);
				manager.Dismiss();
				Assert.Null(manager.Menu);
			}));
		}

		[Fact(DisplayName = "Long press opens the context menu, a tap doesn't, and touches aren't consumed until it opens")]
		public async Task LongPressOpensContextMenu()
		{
			SetupBuilder();
			var label = new Label { Text = "Target", WidthRequest = 200, HeightRequest = 100 };
			FlyoutBase.SetContextFlyout(label, CreateFlyout(out _));

			await WithTouchTrackerAsync(() => AttachAndRun(label, async handler =>
			{
				var view = (AView)handler.PlatformView!;
				var manager = ContextFlyoutManager.Get(view)!;
				var window = view.Context!.GetActivity()!.Window!;
				var (x, y) = GetCenterInWindow(view);

				// A tap is passed on and doesn't open the menu
				var downTime = SystemClock.UptimeMillis();
				Assert.False(Dispatch(window, downTime, MotionEventActions.Down, x, y));
				Assert.False(Dispatch(window, downTime, MotionEventActions.Up, x, y));
				await Task.Delay(ViewConfiguration.LongPressTimeout + 300);
				Assert.Null(manager.Menu);

				// Moving beyond the touch slop (scrolling) cancels the long press
				downTime = SystemClock.UptimeMillis();
				Assert.False(Dispatch(window, downTime, MotionEventActions.Down, x, y));
				Assert.False(Dispatch(window, downTime, MotionEventActions.Move, x, y + 200));
				await Task.Delay(ViewConfiguration.LongPressTimeout + 300);
				Assert.Null(manager.Menu);
				Dispatch(window, downTime, MotionEventActions.Up, x, y + 200);

				// Holding opens the menu where the view was pressed; the rest of the touch is consumed so nothing gets clicked
				var (pressX, pressY) = (x - 40, y + 10);
				downTime = SystemClock.UptimeMillis();
				Assert.False(Dispatch(window, downTime, MotionEventActions.Down, pressX, pressY));
				await Task.Delay(ViewConfiguration.LongPressTimeout + 300);
				Assert.NotNull(manager.Menu);
				AssertOpenedAt(manager, view, pressX, pressY);
				Assert.True(Dispatch(window, downTime, MotionEventActions.Up, pressX, pressY));

				manager.Dismiss();
				Assert.Null(manager.Menu);
			}));
		}

		[Fact(DisplayName = "Overlapping views open the menu of the view drawn on top, regardless of registration order")]
		public async Task TopmostOverlappingViewOpensItsMenu()
		{
			SetupBuilder();
			var bottom = new Label { Text = "Bottom" };
			var top = new Label { Text = "Top" };
			var grid = new Grid { WidthRequest = 200, HeightRequest = 100, Children = { bottom, top } };

			// The view drawn below registers last
			FlyoutBase.SetContextFlyout(top, new MenuFlyout { new MenuFlyoutItem { Text = "Top item" } });
			FlyoutBase.SetContextFlyout(bottom, new MenuFlyout { new MenuFlyoutItem { Text = "Bottom item" } });

			await WithTouchTrackerAsync(() => AttachAndRun(grid, async handler =>
			{
				var topView = (AView)top.Handler!.PlatformView!;
				var bottomManager = ContextFlyoutManager.Get((AView)bottom.Handler!.PlatformView!)!;
				var topManager = ContextFlyoutManager.Get(topView)!;
				var window = topView.Context!.GetActivity()!.Window!;
				var (x, y) = GetCenterInWindow(topView);

				var downTime = SystemClock.UptimeMillis();
				Assert.True(Dispatch(window, downTime, MotionEventActions.Down, x, y, InputSourceType.Mouse, MotionEventButtonState.Secondary));
				Dispatch(window, downTime, MotionEventActions.Up, x, y, InputSourceType.Mouse);

				Assert.NotNull(topManager.Menu);
				Assert.Null(bottomManager.Menu);
				topManager.Dismiss();
				await Task.Yield();
			}));
		}

		[Fact(DisplayName = "Tap gesture accessibility keeps working on a view with a context flyout")]
		public async Task TapGestureAccessibilityDelegateIsKept()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() => WithTouchTracker(() =>
			{
				var label = new Label { Text = "Target" };
				label.GestureRecognizers.Add(new TapGestureRecognizer());
				FlyoutBase.SetContextFlyout(label, CreateFlyout(out _));
				var handler = CreateHandler<LabelHandler>(label);
				var view = handler.PlatformView;

				Assert.IsType<ControlsAccessibilityDelegate>(AndroidX.Core.View.ViewCompat.GetAccessibilityDelegate(view));

				using var node = view.CreateAccessibilityNodeInfo()!;
				Assert.Contains(node.ActionList!, a => a.Id == AccessibilityNodeInfoCompat.ActionLongClick);
				Assert.Contains(node.ActionList!, a => a.Id == AccessibilityNodeInfoCompat.ActionClick);
			}));
		}

		[Fact(DisplayName = "A view that can't open its context menu doesn't block the context menu of its parent")]
		public async Task NonShowableChildDoesNotBlockParentMenu()
		{
			SetupBuilder();
			var child = new Label { Text = "Child", InputTransparent = true };
			var parent = new Grid { WidthRequest = 200, HeightRequest = 100, Children = { child } };
			FlyoutBase.SetContextFlyout(child, new MenuFlyout { new MenuFlyoutItem { Text = "Child item" } });
			FlyoutBase.SetContextFlyout(parent, new MenuFlyout { new MenuFlyoutItem { Text = "Parent item" } });

			await WithTouchTrackerAsync(() => AttachAndRun(parent, async handler =>
			{
				var childView = (AView)child.Handler!.PlatformView!;
				var parentManager = ContextFlyoutManager.Get((AView)handler.PlatformView!)!;
				var window = childView.Context!.GetActivity()!.Window!;
				var (x, y) = GetCenterInWindow(childView);

				var downTime = SystemClock.UptimeMillis();
				Assert.True(Dispatch(window, downTime, MotionEventActions.Down, x, y, InputSourceType.Mouse, MotionEventButtonState.Secondary));
				Dispatch(window, downTime, MotionEventActions.Up, x, y, InputSourceType.Mouse);

				Assert.NotNull(parentManager.Menu);
				parentManager.Dismiss();
				await Task.Yield();
			}));
		}

		// What a long press does natively: the innermost view under the finger that receives touches handles it.
		// Its own long-press handler comes first, then the context menu, then text selection and tooltips.
		public static TheoryData<string, bool> LongPressPriorities => new()
		{
			{ "LongPressGesture", false },
			{ "DragGesture", false },
			// A drag recognizer that can't drag does nothing on a long press, also when that changes later
			{ "DragGestureCannotDrag", true },
			{ "DragGestureTurnedOff", true },
			{ "ChildLongPressGesture", false },
			{ "ParentLongPressGesture", true },
			{ "Entry", false },
			{ "EntryInParent", false },
			{ "ReadOnlyEntry", true },
			{ "DatePicker", true },
			{ "Picker", true },
			{ "ToolTip", true },
			{ "ReorderingParent", false },
			{ "ReorderingWithMenu", false },
			{ "DropTargetAbove", true },
			{ "ElevatedLongPressGesture", false },
			{ "DisabledChildWithMenu", true },
			{ "DisabledChildLongPressGesture", true },
			// A clip wraps the view in a container, which takes its gestures; a parent's gesture still doesn't come first
			{ "ClippedLongPressGesture", false },
			{ "ClippedParentLongPressGesture", true },
			// A button takes the press itself, so it doesn't reach the gesture on its container
			{ "ClippedButtonLongPressGesture", true },
		};

		[Theory(DisplayName = "Long press follows native priority; secondary click always opens the menu")]
		[MemberData(nameof(LongPressPriorities))]
		public async Task LongPressFollowsNativePriority(string behavior, bool menuOpensOnLongPress)
		{
			SetupBuilder();
			// Text keeps its own long press (selecting text) and shows the flyout items in its toolbars instead
			var isText = behavior is "Entry" or "EntryInParent";
			Microsoft.Maui.Controls.View pressed = behavior switch
			{
				"Entry" or "EntryInParent" => new Entry { Text = "Text" },
				// A standard read-only Entry is not text-selectable on Android.
				"ReadOnlyEntry" => new Entry { Text = "Text", IsReadOnly = true },
				"Picker" => new Picker { Title = "Picker" },
				// Text-based, but it doesn't select text
				"DatePicker" => new DatePicker(),
				"ClippedButtonLongPressGesture" => new Button { Text = "Target" },
				_ => new Label { Text = "Target" },
			};
			pressed.WidthRequest = 200;
			pressed.HeightRequest = 100;
			var root = new Grid { Children = { pressed } };
			var withMenu = behavior is "ChildLongPressGesture" or "ReorderingWithMenu" or "ElevatedLongPressGesture" or "DisabledChildWithMenu" or "DisabledChildLongPressGesture" or "EntryInParent"
				? (Microsoft.Maui.Controls.View)root
				: pressed;
			var longPresses = 0;
			var longPress = new LongPressGestureRecognizer();
			longPress.LongPressed += (_, _) => longPresses++;

			switch (behavior)
			{
				case "LongPressGesture":
				case "ChildLongPressGesture":
					pressed.GestureRecognizers.Add(longPress);
					break;
				case "DisabledChildWithMenu":
					// Disabled views don't take touches, so the press goes to the parent's menu
					pressed.IsEnabled = false;
					FlyoutBase.SetContextFlyout(pressed, CreateFlyout(out _));
					break;
				case "DisabledChildLongPressGesture":
					pressed.IsEnabled = false;
					pressed.GestureRecognizers.Add(longPress);
					break;
				case "DragGesture":
				case "DragGestureTurnedOff":
					pressed.GestureRecognizers.Add(new DragGestureRecognizer());
					break;
				case "DragGestureCannotDrag":
					pressed.GestureRecognizers.Add(new DragGestureRecognizer { CanDrag = false });
					break;
				case "ToolTip":
					ToolTipProperties.SetText(pressed, "Tooltip");
					break;
				case "ParentLongPressGesture":
					root.GestureRecognizers.Add(longPress);
					break;
				case "ClippedLongPressGesture":
				case "ClippedButtonLongPressGesture":
					pressed.Clip = new RectangleGeometry(new Rect(0, 0, 200, 100));
					pressed.GestureRecognizers.Add(longPress);
					break;
				case "ClippedParentLongPressGesture":
					root.Clip = new RectangleGeometry(new Rect(0, 0, 200, 100));
					root.GestureRecognizers.Add(longPress);
					break;
				case "DropTargetAbove":
					// Drop targets only watch drags, so the press goes through to the view below
					var dropTarget = new Label { WidthRequest = 200, HeightRequest = 100 };
					dropTarget.GestureRecognizers.Add(new DropGestureRecognizer());
					root.Add(dropTarget);
					break;
				case "ElevatedLongPressGesture":
					// The elevated view gets the press first, even though the tappable one was added later
					pressed.GestureRecognizers.Add(longPress);
					var tappable = new Label { WidthRequest = 200, HeightRequest = 100 };
					tappable.GestureRecognizers.Add(new TapGestureRecognizer());
					root.Add(tappable);
					break;
			}

			FlyoutBase.SetContextFlyout(withMenu, CreateFlyout(out _));

			await WithTouchTrackerAsync(() => AttachAndRun(root, async handler =>
			{
				var view = (AView)pressed.Handler!.PlatformView!;
				var menuView = (AView)withMenu.Handler!.PlatformView!;
				var manager = ContextFlyoutManager.Get(menuView)!;
				if (behavior.StartsWith("Clipped", StringComparison.Ordinal))
				{
					var clipped = behavior == "ClippedParentLongPressGesture" ? root : pressed;
					Assert.IsType<WrapperView>(((IViewHandler)clipped.Handler!).ContainerView);
				}
				var window = view.Context!.GetActivity()!.Window!;
				var (x, y) = GetCenterInWindow(view);

				// Like a reorderable CollectionView, which reorders its items on long press
				var rootView = (AView)root.Handler!.PlatformView!;
				if (behavior is "ReorderingParent" or "ReorderingWithMenu")
					ContextFlyoutManager.SetInterceptsLongPress(rootView, (_, _, _) => true);

				if (behavior == "ElevatedLongPressGesture")
					view.Elevation = 10;

				if (behavior == "DragGestureTurnedOff")
					((DragGestureRecognizer)pressed.GestureRecognizers[0]).CanDrag = false;

				var downTime = SystemClock.UptimeMillis();
				Assert.False(Dispatch(window, downTime, MotionEventActions.Down, x, y));
				await Task.Delay(ViewConfiguration.LongPressTimeout + 300);
				Assert.Equal(menuOpensOnLongPress, manager.Menu is not null);

				if (isText)
				{
					var editText = Assert.IsAssignableFrom<global::Android.Widget.EditText>(view);
					Assert.NotNull(editText.CustomSelectionActionModeCallback);
					Assert.NotNull(editText.CustomInsertionActionModeCallback);
				}

				// Only one of them happens: the gesture doesn't fire after the menu opened, even on a parent
				if (behavior.EndsWith("LongPressGesture", StringComparison.Ordinal))
				{
					await Task.Delay(ViewConfiguration.LongPressTimeout);
					Assert.Equal(menuOpensOnLongPress ? 0 : 1, longPresses);
				}

				ContextFlyoutManager.SetInterceptsLongPress(rootView, null);
				Dispatch(window, downTime, MotionEventActions.Up, x, y);
				manager.Dismiss();

				// The accessibility long-click action acts on the view with the menu itself; text keeps its own
				var sameViewHandler = behavior is "LongPressGesture" or "DragGesture" or "Entry";
				var accessibilityHandled = menuView.PerformAccessibilityAction(global::Android.Views.Accessibility.Action.LongClick, null);
				if (behavior == "ClippedLongPressGesture")
				{
					Assert.True(accessibilityHandled);
					Assert.Equal(1, longPresses);
				}
				Assert.Equal(!sameViewHandler, manager.Menu is not null);
				manager.Dismiss();

				// A secondary click always opens a context menu; on text it's the text's own, with the flyout items
				downTime = SystemClock.UptimeMillis();
				Assert.True(Dispatch(window, downTime, MotionEventActions.Down, x, y, InputSourceType.Mouse, MotionEventButtonState.Secondary));
				Dispatch(window, downTime, MotionEventActions.Up, x, y, InputSourceType.Mouse);
				Assert.Equal(!isText, manager.Menu is not null);
				manager.Dismiss();
				view.Context!.GetActivity()!.CloseContextMenu();
			}));
		}

		[Fact(DisplayName = "With mobile context flyouts turned off, views keep their behavior from before")]
		public async Task MobileContextFlyoutsCanBeTurnedOff()
		{
			SetupBuilder();
			var label = new Label { Text = "Target" };
			var entry = new Entry { Text = "Text" };
			FlyoutBase.SetContextFlyout(label, CreateFlyout(out _));
			FlyoutBase.SetContextFlyout(entry, CreateFlyout(out _));
			var root = new VerticalStackLayout { label, entry };

			await WithMobileContextFlyoutsDisabled(() => AttachAndRun(root, handler =>
			{
				var labelView = (AView)label.Handler!.PlatformView!;
				var editText = (global::Android.Widget.EditText)entry.Handler!.PlatformView!;

				Assert.Null(ContextFlyoutManager.Get(labelView));
				Assert.Null(ContextFlyoutManager.Get(editText));
				Assert.False(labelView.LongClickable);
				Assert.Null(editText.CustomSelectionActionModeCallback);
			}));
		}

		[Fact(DisplayName = "The menus of ancestors are added after the view's own, like native context menus")]
		public async Task AncestorMenusAreMerged()
		{
			SetupBuilder();
			var label = new Label { Text = "Target", WidthRequest = 200, HeightRequest = 100 };
			var parentClicks = 0;
			var parentItem = new MenuFlyoutItem { Text = "Parent" };
			parentItem.Clicked += (_, _) => parentClicks++;
			var root = new Grid { Children = { label } };
			var sharedFlyout = CreateFlyout(out _);
			FlyoutBase.SetContextFlyout(label, sharedFlyout);
			FlyoutBase.SetContextFlyout(root, new MenuFlyout { parentItem });

			await WithTouchTrackerAsync(() => AttachAndRun(root, handler =>
			{
				var manager = ContextFlyoutManager.Get((AView)label.Handler!.PlatformView!)!;
				Assert.True(manager.Show());

				var menu = manager.Menu!;
				Assert.Equal(new[] { "Copy", "Disabled", "Edit", "Parent" }, GetTitles(menu));

				// Natively the items of the menus follow each other, without a divider in between
				Assert.Equal(menu.GetItem(2)!.GroupId, menu.GetItem(3)!.GroupId);

				Assert.True(menu.PerformIdentifierAction(menu.GetItem(3)!.ItemId, 0));
				Assert.Equal(1, parentClicks);
				manager.Dismiss();

				// A flyout shared by the view and an ancestor is added once
				FlyoutBase.SetContextFlyout(root, sharedFlyout);
				Assert.True(manager.Show());
				Assert.Equal(new[] { "Copy", "Disabled", "Edit" }, GetTitles(manager.Menu!));
				manager.Dismiss();
			}));
		}

		[Fact(DisplayName = "Native context menu flyouts avoid app item IDs, including submenu IDs")]
		public async Task NativeContextMenuFlyoutAvoidsAppItemIds()
		{
			SetupBuilder();
			var label = new Label { Text = "Target" };
			var flyoutClicks = 0;
			var copy = new MenuFlyoutItem { Text = "Copy" };
			copy.Clicked += (_, _) => flyoutClicks++;
			FlyoutBase.SetContextFlyout(label, new MenuFlyout { copy });

			await WithTouchTrackerAsync(() => AttachAndRun(label, handler =>
			{
				const int appItemId = ContextFlyoutManager.FirstMenuId;
				const int appSubItemId = appItemId + 1;
				var view = (AView)handler.PlatformView!;
				var activity = view.Context!.GetActivity()!;
				var manager = ContextFlyoutManager.Get(view)!;
				using var appClicks = new NativeMenuClickRecorder();
				IContextMenu? createdMenu = null;
				IMenuItem? appItem = null;
				IMenuItem? appSubItem = null;
				void AddAppItems(object? sender, AView.CreateContextMenuEventArgs args)
				{
					var menu = args.Menu!;
					createdMenu = menu;
					appItem = menu.Add(0, appItemId, 0, "App")!;
					appItem.SetOnMenuItemClickListener(appClicks);
					var submenu = menu.AddSubMenu(0, 1, 0, "App submenu")!;
					appSubItem = submenu.Add(0, appSubItemId, 0, "App action")!;
					appSubItem.SetOnMenuItemClickListener(appClicks);
				}

				var wasLongClickable = view.LongClickable;
				view.ContextMenuCreated += AddAppItems;
				try
				{
					Assert.True(manager.Show());
					var menu = manager.Menu;
					Assert.NotNull(menu);
					Assert.Same(createdMenu, menu);
					var nativeCopy = FindItem(menu, "Copy");

					Assert.NotEqual(appItemId, nativeCopy.ItemId);
					Assert.NotEqual(appSubItemId, nativeCopy.ItemId);
					Assert.Equal(appItem, menu.FindItem(appItemId));
					Assert.Equal(appSubItem, menu.FindItem(appSubItemId));
					Assert.Equal(nativeCopy, menu.FindItem(nativeCopy.ItemId));

					Assert.True(menu.PerformIdentifierAction(appItemId, 0));
					Assert.True(menu.PerformIdentifierAction(appSubItemId, 0));
					Assert.Equal(new[] { appItemId, appSubItemId }, appClicks.ItemIds);
					Assert.Equal(0, flyoutClicks);

					Assert.True(menu.PerformIdentifierAction(nativeCopy.ItemId, 0));
					Assert.Equal(1, flyoutClicks);
					Assert.Equal(2, appClicks.ItemIds.Count);
				}
				finally
				{
					view.ContextMenuCreated -= AddAppItems;
					view.LongClickable = wasLongClickable;
					appItem?.SetOnMenuItemClickListener(null);
					appSubItem?.SetOnMenuItemClickListener(null);
					manager.Dismiss();
					if (createdMenu is not null)
						activity.CloseContextMenu();
				}
			}));
		}

		sealed class NativeMenuClickRecorder : Java.Lang.Object, IMenuItemOnMenuItemClickListener
		{
			public List<int> ItemIds { get; } = new();

			public bool OnMenuItemClick(IMenuItem item)
			{
				ItemIds.Add(item.ItemId);
				return true;
			}
		}

		[Fact(DisplayName = "Text toolbars show the flyout items; the app's own toolbar callbacks keep working")]
		public async Task TextToolbarsShowFlyoutItems()
		{
			SetupBuilder();
			var entry = new Entry { Text = "Text", WidthRequest = 200, HeightRequest = 100 };
			var copyClicks = 0;
			var disabledClicks = 0;
			var flyout = CreateFlyout(out _);
			var copy = (MenuFlyoutItem)flyout[0];
			copy.Clicked += (_, _) => copyClicks++;

			// MenuItem.Clicked is raised for disabled items too, so this sees any activation
			((MenuFlyoutItem)flyout[1]).Clicked += (_, _) => disabledClicks++;
			var root = new Grid { Children = { entry } };
			FlyoutBase.SetContextFlyout(entry, flyout);
			FlyoutBase.SetContextFlyout(root, new MenuFlyout { new MenuFlyoutItem { Text = "Parent" } });

			await WithTouchTrackerAsync(() => AttachAndRun(root, handler =>
			{
				var editText = (global::Android.Widget.EditText)entry.Handler!.PlatformView!;

				var appCallback = new ToolbarCallbackStub();
				editText.CustomSelectionActionModeCallback = appCallback;
				ContextFlyoutTextMenus.Prepare(editText);

				var callback = editText.CustomSelectionActionModeCallback!;
				Assert.NotSame(appCallback, callback);
				Assert.NotNull(editText.CustomInsertionActionModeCallback);

				var menu = new global::AndroidX.AppCompat.Widget.PopupMenu(editText.Context!, editText).Menu;
				Assert.True(callback.OnCreateActionMode(null, menu));
				Assert.Equal(new[] { "App", "Copy", "Disabled", "Edit", "Parent" }, GetTitles(menu));
				var earlierCopy = FindItem(menu, "Copy");
				using var queuedToolbar = new global::AndroidX.AppCompat.Widget.PopupMenu(editText.Context!, editText);
				var queuedCopy = queuedToolbar.Menu.Add(earlierCopy.GroupId, earlierCopy.ItemId, 0, "Copy")!;
				Assert.NotEqual(earlierCopy, queuedCopy);

				// An app can replace its menu and claim the IDs the writer would reuse for Copy.
				menu.Clear();
				var appItem = menu.Add(earlierCopy.GroupId, earlierCopy.ItemId, 0, "Former App")!;
				var staleAppItem = queuedToolbar.Menu.Add(appItem.GroupId, appItem.ItemId, 0, "Former App")!;
				appItem.SetTitle("App");
				var copiedAppItem = queuedToolbar.Menu.Add(appItem.GroupId, appItem.ItemId, 0, "App")!;
				Assert.NotEqual(appItem, copiedAppItem);
				Assert.True(callback.OnPrepareActionMode(null, menu));
				Assert.True(callback.OnPrepareActionMode(null, menu));
				Assert.Equal(new[] { "App", "Copy", "Disabled", "Edit", "Parent" }, GetTitles(menu));
				var currentCopy = FindItem(menu, "Copy");
				Assert.NotEqual(appItem.ItemId, currentCopy.ItemId);
				Assert.NotEqual(appItem.GroupId, currentCopy.GroupId);
				Assert.True(callback.OnActionItemClicked(null, earlierCopy));
				Assert.Equal(1, copyClicks);
				Assert.True(callback.OnActionItemClicked(null, queuedCopy));
				Assert.Equal(2, copyClicks);
				Assert.Equal(0, appCallback.Clicks);

				// Disabled items do nothing, also when they were disabled after the toolbar was built
				Assert.True(callback.OnActionItemClicked(null, FindItem(menu, "Disabled")));
				Assert.Equal(0, disabledClicks);
				copy.IsEnabled = false;
				Assert.True(callback.OnActionItemClicked(null, earlierCopy));
				Assert.Equal(2, copyClicks);
				copy.IsEnabled = true;

				// Both the app item and the newly built flyout item still dispatch to their owners.
				Assert.True(callback.OnActionItemClicked(null, appItem));
				Assert.Equal(1, appCallback.Clicks);
				Assert.Equal(2, copyClicks);
				Assert.True(callback.OnActionItemClicked(null, copiedAppItem));
				Assert.Equal(2, appCallback.Clicks);
				Assert.Equal(2, copyClicks);
				Assert.True(callback.OnActionItemClicked(null, staleAppItem));
				Assert.Equal(2, appCallback.Clicks);
				Assert.Equal(2, copyClicks);
				Assert.True(callback.OnActionItemClicked(null, currentCopy));
				Assert.Equal(3, copyClicks);

				// If the IDs and title match both owners, the current app item takes precedence.
				appItem.SetTitle("Copy");
				Assert.True(callback.OnActionItemClicked(null, queuedCopy));
				Assert.Equal(3, appCallback.Clicks);
				Assert.Equal(3, copyClicks);

				callback.OnDestroyActionMode(null);
				Assert.True(appCallback.Destroyed);

				// An app that wraps the callback in its own after the flyout was added still gets the items once
				editText.CustomSelectionActionModeCallback = new DelegatingCallback(callback);
				ContextFlyoutTextMenus.Prepare(editText);
				var outer = editText.CustomSelectionActionModeCallback!;
				Assert.IsNotType<DelegatingCallback>(outer);
				menu.Clear();
				Assert.True(outer.OnCreateActionMode(null, menu));
				Assert.Equal(new[] { "App", "Copy", "Disabled", "Edit", "Parent" }, GetTitles(menu));
				callback = outer;

				var aClicks = 0;
				var bClicks = 0;
				var a = new MenuFlyoutItem { Text = "A" };
				var b = new MenuFlyoutItem { Text = "B" };
				a.Clicked += (_, _) => aClicks++;
				b.Clicked += (_, _) => bClicks++;
				var changingFlyout = new MenuFlyout { a, b };
				FlyoutBase.SetContextFlyout(entry, changingFlyout);
				Assert.True(callback.OnPrepareActionMode(null, menu));
				var obsoleteItem = FindItem(menu, "A");
				var queuedItem = queuedToolbar.Menu.Add(obsoleteItem.GroupId, obsoleteItem.ItemId, 0, "A")!;
				Assert.NotSame(obsoleteItem, queuedItem);

				changingFlyout.Remove(a);
				Assert.True(callback.OnPrepareActionMode(null, menu));
				Assert.True(callback.OnPrepareActionMode(null, menu));
				Assert.Equal(new[] { "App", "B", "Parent" }, GetTitles(menu));
				Assert.True(callback.OnActionItemClicked(null, obsoleteItem));
				Assert.Equal(3, appCallback.Clicks);
				Assert.True(callback.OnActionItemClicked(null, queuedItem));
				Assert.Equal(0, aClicks);
				Assert.Equal(0, bClicks);
				Assert.Equal(3, appCallback.Clicks);
				Assert.True(callback.OnActionItemClicked(null, FindItem(menu, "B")));
				Assert.Equal(1, bClicks);

				// Without flyouts nothing is added
				FlyoutBase.SetContextFlyout(entry, null);
				FlyoutBase.SetContextFlyout(root, null);
				menu.Clear();
				Assert.True(callback.OnCreateActionMode(null, menu));
				Assert.Equal(new[] { "App" }, GetTitles(menu));
			}));
		}

		[Fact(DisplayName = "Text toolbars show flyout items that are added after the text got its flyout")]
		public async Task TextToolbarsShowItemsAddedLater()
		{
			SetupBuilder();
			var entry = new Entry { Text = "Text", WidthRequest = 200, HeightRequest = 100 };
			var flyout = new MenuFlyout();
			FlyoutBase.SetContextFlyout(entry, flyout);

			await WithTouchTrackerAsync(() => AttachAndRun(entry, handler =>
			{
				var editText = (global::Android.Widget.EditText)handler.PlatformView!;
				var callback = editText.CustomSelectionActionModeCallback;
				Assert.NotNull(callback);
				Assert.NotNull(editText.CustomInsertionActionModeCallback);

				flyout.Add(new MenuFlyoutItem { Text = "Added" });
				var menu = new global::AndroidX.AppCompat.Widget.PopupMenu(editText.Context!, editText).Menu;
				Assert.True(callback!.OnCreateActionMode(null, menu));
				Assert.Equal(new[] { "Added" }, GetTitles(menu));

				// Replacing the flyout works the same way
				FlyoutBase.SetContextFlyout(entry, new MenuFlyout { new MenuFlyoutItem { Text = "Replaced" } });
				Assert.True(editText.CustomSelectionActionModeCallback!.OnPrepareActionMode(null, menu));
				Assert.Equal(new[] { "Replaced" }, GetTitles(menu));
			}));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task QueuedTextToolbarActionActivatesItsOriginalItem(bool changeGroup)
		{
			SetupBuilder();
			var entry = new Entry { Text = "Text" };
			var clicks = 0;
			var action = new MenuFlyoutItem { Text = "Action" };
			action.Clicked += (_, _) => clicks++;
			var flyout = new MenuFlyout { action };
			FlyoutBase.SetContextFlyout(entry, flyout);

			await WithTouchTrackerAsync(() => AttachAndRun(entry, handler =>
			{
				var editText = (global::Android.Widget.EditText)handler.PlatformView!;
				using var toolbar = new global::AndroidX.AppCompat.Widget.PopupMenu(editText.Context!, editText);
				using var queuedToolbar = new global::AndroidX.AppCompat.Widget.PopupMenu(editText.Context!, editText);
				var callback = editText.CustomSelectionActionModeCallback!;
				Assert.True(callback.OnCreateActionMode(null, toolbar.Menu));
				var original = FindItem(toolbar.Menu, "Action");
				var queued = queuedToolbar.Menu.Add(original.GroupId, original.ItemId, 0, "Action")!;
				Assert.NotSame(original, queued);

				if (changeGroup)
					flyout.Insert(0, new MenuFlyoutSeparator());

				Assert.True(callback.OnPrepareActionMode(null, toolbar.Menu));
				var current = FindItem(toolbar.Menu, "Action");
				Assert.Equal(queued.ItemId, current.ItemId);
				if (changeGroup)
					Assert.NotEqual(queued.GroupId, current.GroupId);
				else
					Assert.Equal(queued.GroupId, current.GroupId);

				Assert.True(callback.OnActionItemClicked(null, queued));
				Assert.Equal(1, clicks);
				callback.OnDestroyActionMode(null);
			}));
		}

		[Fact(DisplayName = "A secondary click on text opens its native context menu with the flyout items")]
		public async Task SecondaryClickOnTextShowsNativeTextMenu()
		{
			SetupBuilder();
			var entry = new Entry { Text = "Text", WidthRequest = 200, HeightRequest = 100 };
			var copyClicks = 0;
			var flyout = CreateFlyout(out _);
			((MenuFlyoutItem)flyout[0]).Clicked += (_, _) => copyClicks++;
			var root = new Grid { Children = { entry } };
			FlyoutBase.SetContextFlyout(entry, flyout);
			FlyoutBase.SetContextFlyout(root, new MenuFlyout { new MenuFlyoutItem { Text = "Parent" } });

			await WithTouchTrackerAsync(() => AttachAndRun(root, handler =>
			{
				var editText = (global::Android.Widget.EditText)entry.Handler!.PlatformView!;
				var window = editText.Context!.GetActivity()!.Window!;
				var decor = window.DecorView;
				var decorWasLongClickable = decor.LongClickable;

				// An app's own native context menu listener keeps working next to the flyout
				IContextMenu? created = null;
				editText.ContextMenuCreated += (_, e) => created = e.Menu;

				var (x, y) = GetCenterInWindow(editText);
				var downTime = SystemClock.UptimeMillis();
				Assert.True(Dispatch(window, downTime, MotionEventActions.Down, x, y, InputSourceType.Mouse, MotionEventButtonState.Secondary));
				Dispatch(window, downTime, MotionEventActions.Up, x, y, InputSourceType.Mouse);

				Assert.NotNull(created);
				var titles = GetTitles(created!);

				// Like the items apps add to native context menus, the flyout items come before the text's own actions
				Assert.Equal(new[] { "Copy", "Disabled", "Edit", "Parent" }, titles.Take(4));
				Assert.True(titles.Length > 4, "The text's own actions follow the flyout items");

				Assert.True(created!.PerformIdentifierAction(FindItem(created, "Copy").ItemId, 0));
				Assert.Equal(1, copyClicks);

				// The listener that added the items is only there while the menu is built
				Assert.Equal(decorWasLongClickable, decor.LongClickable);
				editText.Context!.GetActivity()!.CloseContextMenu();
			}));
		}

		static string[] GetTitles(IMenu menu)
		{
			var titles = new List<string>();
			for (int i = 0; i < menu.Size(); i++)
				titles.Add(menu.GetItem(i)!.TitleFormatted?.ToString() ?? string.Empty);

			return titles.ToArray();
		}

		static IMenuItem FindItem(IMenu menu, string title)
		{
			for (int i = 0; i < menu.Size(); i++)
			{
				if (menu.GetItem(i)!.TitleFormatted?.ToString() == title)
					return menu.GetItem(i)!;
			}

			throw new InvalidOperationException($"No menu item {title}");
		}

		sealed class DelegatingCallback : Java.Lang.Object, ActionMode.ICallback
		{
			readonly ActionMode.ICallback _inner;

			public DelegatingCallback(ActionMode.ICallback inner) => _inner = inner;

			public bool OnCreateActionMode(ActionMode? mode, IMenu? menu) => _inner.OnCreateActionMode(mode, menu);

			public bool OnPrepareActionMode(ActionMode? mode, IMenu? menu) => _inner.OnPrepareActionMode(mode, menu);

			public bool OnActionItemClicked(ActionMode? mode, IMenuItem? item) => _inner.OnActionItemClicked(mode, item);

			public void OnDestroyActionMode(ActionMode? mode) => _inner.OnDestroyActionMode(mode);
		}

		sealed class ToolbarCallbackStub : Java.Lang.Object, ActionMode.ICallback
		{
			readonly int _groupId;
			readonly int _itemId;

			public ToolbarCallbackStub(int groupId = 0, int itemId = 1)
			{
				_groupId = groupId;
				_itemId = itemId;
			}

			public int Clicks { get; private set; }

			public bool Destroyed { get; private set; }

			public bool OnCreateActionMode(ActionMode? mode, IMenu? menu)
			{
				menu?.Add(_groupId, _itemId, 0, "App");
				return true;
			}

			public bool OnPrepareActionMode(ActionMode? mode, IMenu? menu) => false;

			public bool OnActionItemClicked(ActionMode? mode, IMenuItem? item)
			{
				Clicks++;
				return true;
			}

			public void OnDestroyActionMode(ActionMode? mode) => Destroyed = true;
		}

		[Fact]
		public async Task TypingWithContextFlyoutDoesNotAllocateInKeyTracker()
		{
			SetupBuilder();
			var entry = new Entry();
			FlyoutBase.SetContextFlyout(entry, CreateFlyout(out _));

			await AttachAndRun(entry, handler => WithKeyTracking((AView)handler.PlatformView!, async window =>
			{
				var view = (AView)handler.PlatformView!;
				Assert.NotNull(ContextFlyoutManager.Get(view));
				Assert.True(view.RequestFocus());
				await AssertHelpers.AssertEventually(() => window.CurrentFocus == view, message: "The Entry is the window's focused view");

				using var key = new KeyEvent(KeyEventActions.Down, Keycode.A);
				const int iterations = 128;
				for (int i = 0; i < iterations; i++)
					Assert.False(ContextFlyoutKeyTracker.OnDispatchKeyEvent(window, key));

				var bytesBefore = GC.GetAllocatedBytesForCurrentThread();
				var handled = false;
				for (int i = 0; i < iterations; i++)
					handled |= ContextFlyoutKeyTracker.OnDispatchKeyEvent(window, key);
				var bytesAllocated = GC.GetAllocatedBytesForCurrentThread() - bytesBefore;
				GC.KeepAlive(view);

				Assert.False(handled);
				Assert.Equal(0L, bytesAllocated);
			}));
		}

		[Fact]
		public async Task CancelledKeyCallbackDoesNotOpenFlyoutForNextPress()
		{
			SetupBuilder(handlers => handlers.AddHandler<Button, DeferredKeyButtonHandler>());
			var button = new Button { Text = "Target", WidthRequest = 200, HeightRequest = 100 };
			FlyoutBase.SetContextFlyout(button, CreateFlyout(out _));

			await WithTouchTrackerAsync(() => AttachAndRun(button, handler => WithKeyTracking((AView)handler.PlatformView!, async window =>
			{
				var view = Assert.IsType<DeferredKeyButton>(handler.PlatformView);
				var manager = Assert.IsType<ContextFlyoutManager>(ContextFlyoutManager.Get(view));
				var wasFocusableInTouchMode = view.FocusableInTouchMode;
				view.FocusableInTouchMode = true;
				var now = SystemClock.UptimeMillis();
				using var firstDown = new KeyEvent(now, now, KeyEventActions.Down, Keycode.Enter, 0);
				using var firstUp = new KeyEvent(now, now, KeyEventActions.Up, Keycode.Enter, 0);
				using var secondDown = new KeyEvent(now + 1, now + 1, KeyEventActions.Down, Keycode.Enter, 0);
				using var secondUp = new KeyEvent(now + 1, now + 1, KeyEventActions.Up, Keycode.Enter, 0);
				Java.Lang.IRunnable? firstCallback = null;
				try
				{
					Assert.True(view.RequestFocus());
					await AssertHelpers.AssertEventually(() => window.CurrentFocus == view && view.HasWindowFocus,
						message: "The button has the keyboard");

					view.DeferCallbacks = true;
					Assert.False(ContextFlyoutKeyTracker.OnDispatchKeyEvent(window, firstDown));
					firstCallback = view.DeferredCallback;
					Assert.NotNull(firstCallback);
					Assert.False(ContextFlyoutKeyTracker.OnDispatchKeyEvent(window, firstUp));
					Assert.Equal(1, view.FailedRemovals);
					Assert.True(firstCallback.IsAlive());

					Assert.False(ContextFlyoutKeyTracker.OnDispatchKeyEvent(window, secondDown));
					var secondCallback = view.DeferredCallback;
					Assert.NotNull(secondCallback);
					Assert.NotSame(firstCallback, secondCallback);
					view.DeferCallbacks = false;

					firstCallback.Run();
					Assert.Null(manager.Menu);

					secondCallback.Run();
					Assert.NotNull(manager.Menu);
					Assert.True(ContextFlyoutKeyTracker.OnDispatchKeyEvent(window, secondUp));
				}
				finally
				{
					view.DeferCallbacks = true;
					ContextFlyoutKeyTracker.OnDispatchKeyEvent(window, firstUp);
					ContextFlyoutKeyTracker.OnDispatchKeyEvent(window, secondUp);
					view.ReleaseDeferredCallbacks(firstCallback);
					manager.Dismiss();
					view.FocusableInTouchMode = wasFocusableInTouchMode;
				}
			})));
		}

		sealed class DeferredKeyButtonHandler : ButtonHandler
		{
			protected override Google.Android.Material.Button.MaterialButton CreatePlatformView() =>
				new DeferredKeyButton(Context);
		}

		sealed class DeferredKeyButton(global::Android.Content.Context context) : MauiMaterialButton(context)
		{
			internal bool DeferCallbacks { get; set; }
			internal Java.Lang.IRunnable? DeferredCallback { get; private set; }
			internal int FailedRemovals { get; private set; }

			// Exercise the view queue fallback and simulate a callback that could not be removed.
			public override Handler? Handler => DeferCallbacks ? null : base.Handler;

			public override bool PostDelayed(Java.Lang.IRunnable? action, long delayMillis)
			{
				if (!DeferCallbacks)
					return base.PostDelayed(action, delayMillis);

				DeferredCallback = action;
				return true;
			}

			public override bool RemoveCallbacks(Java.Lang.IRunnable? action)
			{
				if (!DeferCallbacks || !ReferenceEquals(action, DeferredCallback))
					return base.RemoveCallbacks(action);

				FailedRemovals++;
				return false;
			}

			internal void ReleaseDeferredCallbacks(Java.Lang.IRunnable? firstCallback)
			{
				DeferCallbacks = false;
				if (!ReferenceEquals(firstCallback, DeferredCallback))
					firstCallback?.Dispose();
				DeferredCallback?.Dispose();
				DeferredCallback = null;
			}
		}

		[Theory(DisplayName = "Holding a confirm key on a focused control opens its context menu at its center; a short press clicks")]
		[InlineData("Button")]
		[InlineData("TapGesture")]
		[InlineData("ClippedTapGesture")]
		public async Task HoldingConfirmKeyOpensContextMenu(string kind)
		{
			SetupBuilder();
			var clicks = 0;
			Microsoft.Maui.Controls.View target;
			if (kind == "Button")
			{
				var button = new Button { Text = "Target", WidthRequest = 200, HeightRequest = 100 };
				button.Clicked += (_, _) => clicks++;
				target = button;
			}
			else
			{
				// Not clickable natively: the tap gesture handles the confirm key. With a clip, the gesture and the focus
				// are on the container that wraps the label, and the flyout on the label.
				var tap = new TapGestureRecognizer();
				tap.Tapped += (_, _) => clicks++;
				target = new Label { Text = "Target", WidthRequest = 200, HeightRequest = 100, GestureRecognizers = { tap } };
				if (kind == "ClippedTapGesture")
					target.Clip = new RectangleGeometry(new Rect(0, 0, 200, 100));
			}

			FlyoutBase.SetContextFlyout(target, CreateFlyout(out _));

			await WithTouchTrackerAsync(() => AttachAndRun(target, handler => WithKeyTracking((AView)handler.PlatformView!, async window =>
			{
				var view = (AView)handler.PlatformView!;
				var manager = ContextFlyoutManager.Get(view)!;
				var focusable = handler.ToPlatform();
				Assert.Equal(kind == "ClippedTapGesture", focusable != view);
				focusable.FocusableInTouchMode = true;
				Assert.True(focusable.RequestFocus());
				await AssertHelpers.AssertEventually(() => focusable.HasWindowFocus, message: "The window has the keyboard");

				// A short press clicks and doesn't open the menu
				var downTime = SendKey(window, KeyEventActions.Down);
				SendKey(window, KeyEventActions.Up, downTime);
				await Task.Delay(ViewConfiguration.LongPressTimeout + 300);
				Assert.Equal(1, clicks);
				Assert.Null(manager.Menu);

				// From Android 13, keys with modifiers (e.g. Shift+Enter) don't long click views, so they don't open the menu
				if (OperatingSystem.IsAndroidVersionAtLeast(33))
				{
					downTime = SendKey(window, KeyEventActions.Down, meta: MetaKeyStates.ShiftOn | MetaKeyStates.ShiftLeftOn);
					await Task.Delay(ViewConfiguration.LongPressTimeout + 300);
					Assert.Null(manager.Menu);
					SendKey(window, KeyEventActions.Up, downTime, MetaKeyStates.ShiftOn | MetaKeyStates.ShiftLeftOn);
				}

				var clicksBefore = clicks;

				// Holding opens the menu at the center of the view, and releases the view without clicking it
				downTime = SendKey(window, KeyEventActions.Down);
				await Task.Delay(ViewConfiguration.LongPressTimeout + 300);
				Assert.NotNull(manager.Menu);
				var (x, y) = GetCenterInWindow(focusable);
				AssertOpenedAt(manager, view, x, y);
				Assert.False(focusable.Pressed);

				// Releasing the key after the menu opened doesn't click, like a native long click
				SendKey(window, KeyEventActions.Up, downTime);
				Assert.Equal(clicksBefore, clicks);
				manager.Dismiss();

				// When the release goes to the open menu instead, later presses still click
				await AssertHelpers.AssertEventually(() => focusable.HasWindowFocus, message: "The window has the keyboard again");
				downTime = SendKey(window, KeyEventActions.Down);
				await Task.Delay(ViewConfiguration.LongPressTimeout + 300);
				Assert.NotNull(manager.Menu);
				manager.Dismiss();
				await AssertHelpers.AssertEventually(() => focusable.HasWindowFocus, message: "The window has the keyboard again");
				downTime = SendKey(window, KeyEventActions.Down);
				SendKey(window, KeyEventActions.Up, downTime);
				Assert.Equal(clicksBefore + 1, clicks);

				focusable.FocusableInTouchMode = false;
			})));
		}

		[Theory(DisplayName = "Holding Enter in a MAUI modal honors the context flyout key tracking switch")]
		[InlineData(true)]
		[InlineData(false)]
		public async Task HoldingConfirmKeyInModalHonorsKeyTrackingSwitch(bool keyTrackingEnabled)
		{
			SetupBuilder();
			var clicks = 0;
			var tap = new TapGestureRecognizer();
			tap.Tapped += (_, _) => clicks++;
			var label = new Label { Text = "Target", WidthRequest = 200, HeightRequest = 100, GestureRecognizers = { tap } };
			FlyoutBase.SetContextFlyout(label, CreateFlyout(out _));
			var page = new ContentPage();
			var modalPage = new ContentPage { Content = label };
			var window = new Microsoft.Maui.Controls.Window(page);

			await WithTouchTrackerAsync(() => CreateHandlerAndAddToWindow<WindowHandlerStub>(window, async handler =>
			{
				await page.Navigation.PushModalAsync(modalPage, animated: false);
				try
				{
					await OnLoadedAsync(modalPage);
					var modalWindow = handler.MauiContext!.GetFragmentManager().Fragments
						.OfType<global::AndroidX.Fragment.App.DialogFragment>()
						.Select(fragment => fragment.Dialog?.Window)
						.OfType<global::Android.Views.Window>()
						.Single();
					var view = (AView)label.Handler!.PlatformView!;
					var manager = ContextFlyoutManager.Get(view)!;
					Assert.NotEqual(handler.PlatformView.Window, modalWindow);
					Assert.Equal(modalWindow.DecorView, view.RootView);
					view.FocusableInTouchMode = true;
					Assert.True(view.RequestFocus());
					await AssertHelpers.AssertEventually(() => view.HasWindowFocus && view.IsFocused,
						message: "The label has focus in the modal window");

					const string switchName = "Microsoft.Maui.RuntimeFeature.IsAndroidContextFlyoutKeyTrackingEnabled";
					var wasEnabled = RuntimeFeature.IsAndroidContextFlyoutKeyTrackingEnabled;
					AppContext.SetSwitch(switchName, keyTrackingEnabled);
					try
					{
						var downTime = SendKey(modalWindow, KeyEventActions.Down);
						SendKey(modalWindow, KeyEventActions.Up, downTime);
						await Task.Delay(ViewConfiguration.LongPressTimeout + 300);
						Assert.Equal(1, clicks);
						Assert.Null(manager.Menu);

						downTime = SendKey(modalWindow, KeyEventActions.Down);
						try
						{
							if (keyTrackingEnabled)
							{
								await AssertHelpers.AssertEventually(() => manager.Menu is not null,
									timeout: ViewConfiguration.LongPressTimeout + 1000, message: "Holding Enter opens the context flyout");
							}
							else
							{
								await Task.Delay(ViewConfiguration.LongPressTimeout + 300);
								Assert.Null(manager.Menu);
							}
						}
						finally
						{
							SendKey(modalWindow, KeyEventActions.Up, downTime);
						}

						Assert.Equal(keyTrackingEnabled ? 1 : 2, clicks);
						if (!keyTrackingEnabled)
							Assert.Null(manager.Menu);
					}
					finally
					{
						AppContext.SetSwitch(switchName, wasEnabled);
						manager.Dismiss();
					}
				}
				finally
				{
					await page.Navigation.PopModalAsync(animated: false);
				}
			}));
		}

		[Fact(DisplayName = "An activity that handles a confirm key itself keeps it from context flyouts")]
		public async Task ActivityHandlingConfirmKeyKeepsItFromContextFlyout()
		{
			SetupBuilder();
			var clicks = 0;
			var button = new Button { Text = "Target", WidthRequest = 200, HeightRequest = 100 };
			button.Clicked += (_, _) => clicks++;
			FlyoutBase.SetContextFlyout(button, CreateFlyout(out _));

			await WithTouchTrackerAsync(() => AttachAndRun(button, handler => WithKeyTracking((AView)handler.PlatformView!, async window =>
			{
				var view = (AView)handler.PlatformView!;
				var manager = ContextFlyoutManager.Get(view)!;
				view.FocusableInTouchMode = true;
				Assert.True(view.RequestFocus());
				await AssertHelpers.AssertEventually(() => view.HasWindowFocus, message: "The window has the keyboard");

				// Like an app whose activity handles Enter without passing it on
				var handledKeys = 0;
				TestActivity.DispatchKeyEventOverride = e =>
				{
					if (e.KeyCode != Keycode.Enter)
						return false;

					handledKeys++;
					return true;
				};

				try
				{
					var downTime = SendKey(window, KeyEventActions.Down);
					await Task.Delay(ViewConfiguration.LongPressTimeout + 300);
					Assert.Null(manager.Menu);
					SendKey(window, KeyEventActions.Up, downTime);
					Assert.Equal(2, handledKeys);
					Assert.Equal(0, clicks);
				}
				finally
				{
					TestActivity.DispatchKeyEventOverride = null;
				}

				// Once the activity passes the keys on, holding one opens the menu
				var heldDownTime = SendKey(window, KeyEventActions.Down);
				await Task.Delay(ViewConfiguration.LongPressTimeout + 300);
				Assert.NotNull(manager.Menu);
				SendKey(window, KeyEventActions.Up, heldDownTime);
				Assert.Equal(0, clicks);
				manager.Dismiss();
				view.FocusableInTouchMode = false;
			})));
		}

		public static TheoryData<string, bool> KeyListenerTargets => new()
		{
			{ "SearchBar", false },
			{ "SearchBar", true },
			{ "ContentButton", false },
			{ "ContentButton", true },
			{ "ConsumingSubscriber", false },
			{ "ConsumingSubscriber", true },
		};

		[Theory(DisplayName = "Key listeners and key subscribers of views keep working with a context flyout on the view or an ancestor")]
		[MemberData(nameof(KeyListenerTargets))]
		public async Task KeyListenersKeepWorking(string kind, bool flyoutOnParent)
		{
			SetupBuilder(handlers => handlers.AddHandler<ContentButton, ContentButtonHandler>());
			var clicks = 0;
			var pressed = 0;
			var released = 0;
			Microsoft.Maui.Controls.View target;
			switch (kind)
			{
				case "SearchBar":
					target = new SearchBar { Text = "Hello", WidthRequest = 200 };
					break;
				case "ContentButton":
					var contentButton = new ContentButton { Content = new Label { Text = "Content" }, WidthRequest = 200, HeightRequest = 100 };
					contentButton.Clicked += (_, _) => clicks++;
					contentButton.Pressed += (_, _) => pressed++;
					contentButton.Released += (_, _) => released++;
					target = contentButton;
					break;
				default:
					var button = new Button { Text = "Target", WidthRequest = 200, HeightRequest = 100 };
					button.Clicked += (_, _) => clicks++;
					target = button;
					break;
			}

			var parent = new Grid { Children = { target } };
			FlyoutBase.SetContextFlyout(flyoutOnParent ? parent : target, CreateFlyout(out _));

			await WithTouchTrackerAsync(() => AttachAndRun(parent, _ => WithKeyTracking((AView)target.Handler!.PlatformView!, async window =>
			{
				var focusable = kind == "SearchBar" ? ((SearchBarHandler)target.Handler!).QueryEditor! : (AView)target.Handler!.PlatformView!;
				if (kind == "ConsumingSubscriber")
				{
					// Like a custom handler that keeps Enter from clicking the button
					focusable.KeyPress += (_, e) => e.Handled = e.KeyCode == Keycode.Enter;
				}

				focusable.FocusableInTouchMode = true;
				Assert.True(focusable.RequestFocus());
				await AssertHelpers.AssertEventually(() => focusable.HasWindowFocus, message: "The window has the keyboard");

				if (kind == "SearchBar")
				{
					// The search bar follows cursor moves made with the keyboard through its key listener
					var searchBar = (SearchBar)target;
					var editText = (global::Android.Widget.EditText)focusable;
					searchBar.CursorPosition = 5;
					await AssertHelpers.AssertEventually(() => editText.SelectionStart == 5);
					var downTime = SendKey(window, KeyEventActions.Down, key: Keycode.DpadLeft);
					SendKey(window, KeyEventActions.Up, downTime, key: Keycode.DpadLeft);
					Assert.Equal(4, editText.SelectionStart);
					await AssertHelpers.AssertEventually(() => searchBar.CursorPosition == 4, message: "The search bar's key listener got the key");
				}
				else
				{
					var downTime = SendKey(window, KeyEventActions.Down);
					SendKey(window, KeyEventActions.Up, downTime);
					await Task.Delay(100);

					if (kind == "ContentButton")
					{
						// The content button's own key listener presses and releases it
						Assert.Equal(1, pressed);
						Assert.Equal(1, released);
						Assert.Equal(1, clicks);
					}
					else
					{
						// The earlier subscriber keeps handling Enter, so the button doesn't click
						Assert.Equal(0, clicks);
					}
				}

				focusable.FocusableInTouchMode = false;
			})));
		}

		[Theory(DisplayName = "Holding Enter opens the ContentButton or parent flyout and cancels the button press")]
		[InlineData(false)]
		[InlineData(true)]
		public async Task HoldingEnterCancelsContentButtonPress(bool flyoutOnParent)
		{
			SetupBuilder(handlers => handlers.AddHandler<ContentButton, ContentButtonHandler>());
			var button = new ContentButton { Content = new Label { Text = "Content" }, WidthRequest = 200, HeightRequest = 100 };
			var events = new List<string>();
			button.Pressed += (_, _) => events.Add(nameof(ContentButton.Pressed));
			button.Released += (_, _) => events.Add(nameof(ContentButton.Released));
			button.Clicked += (_, _) => events.Add(nameof(ContentButton.Clicked));
			var parent = new Grid { Children = { button } };
			FlyoutBase.SetContextFlyout(flyoutOnParent ? parent : button, CreateFlyout(out _));

			await WithTouchTrackerAsync(() => AttachAndRun(parent, handler => WithKeyTracking((AView)button.Handler!.PlatformView!, async window =>
			{
				var view = (AView)button.Handler!.PlatformView!;
				var anchor = flyoutOnParent ? (AView)handler.PlatformView! : view;
				var manager = Assert.IsType<ContextFlyoutManager>(ContextFlyoutManager.Get(anchor));
				var wasFocusableInTouchMode = view.FocusableInTouchMode;
				view.FocusableInTouchMode = true;
				try
				{
					Assert.True(view.RequestFocus());
					await AssertHelpers.AssertEventually(() => view.HasWindowFocus && view.IsFocused,
						message: "The ContentButton has the keyboard");

					var downTime = SendKey(window, KeyEventActions.Down);
					try
					{
						Assert.True(button.IsPressed);
						Assert.True(view.Pressed);
						Assert.Equal(new[] { nameof(ContentButton.Pressed) }, events);
						await AssertHelpers.AssertEventually(() => manager.Menu is not null,
							timeout: ViewConfiguration.LongPressTimeout + 1000, message: "Holding Enter opens the context flyout");

						// The button must release before the real key-up, which the flyout can swallow.
						Assert.False(button.IsPressed);
						Assert.False(view.Pressed);
						Assert.Equal(new[] { nameof(ContentButton.Pressed), nameof(ContentButton.Released) }, events);
					}
					finally
					{
						SendKey(window, KeyEventActions.Up, downTime);
					}

					Assert.Equal(new[] { nameof(ContentButton.Pressed), nameof(ContentButton.Released) }, events);
					manager.Dismiss();
					await AssertHelpers.AssertEventually(() => view.HasWindowFocus && view.IsFocused,
						message: "The ContentButton has the keyboard again");

					events.Clear();
					downTime = SendKey(window, KeyEventActions.Down);
					SendKey(window, KeyEventActions.Up, downTime);
					Assert.False(button.IsPressed);
					Assert.False(view.Pressed);
					Assert.Equal(new[] { nameof(ContentButton.Pressed), nameof(ContentButton.Released), nameof(ContentButton.Clicked) }, events);
					Assert.Null(manager.Menu);
				}
				finally
				{
					manager.Dismiss();
					view.FocusableInTouchMode = wasFocusableInTouchMode;
				}
			})));
		}

		[Fact]
		public async Task DisablingKeyTrackingKeepsTouchAndAccessibilityFlyoutAvailable()
		{
			SetupBuilder();
			var button = new Button { Text = "Target", WidthRequest = 200, HeightRequest = 100 };
			FlyoutBase.SetContextFlyout(button, CreateFlyout(out _));

			const string switchName = "Microsoft.Maui.RuntimeFeature.IsAndroidContextFlyoutKeyTrackingEnabled";
			var wasEnabled = RuntimeFeature.IsAndroidContextFlyoutKeyTrackingEnabled;
			AppContext.SetSwitch(switchName, false);
			try
			{
				await WithTouchTrackerAsync(() => AttachAndRun(button, handler => WithKeyTracking((AView)handler.PlatformView!, async window =>
				{
					var view = (AView)handler.PlatformView!;
					var handledKeys = 0;
					view.KeyPress += (_, e) =>
					{
						if (e.KeyCode == Keycode.Enter)
							handledKeys++;
						e.Handled = e.KeyCode == Keycode.Enter;
					};
					view.FocusableInTouchMode = true;
					Assert.True(view.RequestFocus());
					await AssertHelpers.AssertEventually(() => view.HasWindowFocus);

					var manager = ContextFlyoutManager.Get(view)!;
					var downTime = SendKey(window, KeyEventActions.Down);
					await Task.Delay(ViewConfiguration.LongPressTimeout + 300);
					Assert.Null(manager.Menu);
					SendKey(window, KeyEventActions.Up, downTime);
					Assert.Equal(2, handledKeys);

					var (x, y) = GetCenterInWindow(view);
					downTime = SystemClock.UptimeMillis();
					Assert.False(Dispatch(window, downTime, MotionEventActions.Down, x, y));
					await AssertHelpers.AssertEventually(() => manager.Menu is not null);
					Dispatch(window, downTime, MotionEventActions.Up, x, y);
					manager.Dismiss();

					Assert.True(view.PerformAccessibilityAction(global::Android.Views.Accessibility.Action.LongClick, null));
					Assert.NotNull(manager.Menu);
					manager.Dismiss();
					view.FocusableInTouchMode = false;
				})));
			}
			finally
			{
				AppContext.SetSwitch(switchName, wasEnabled);
			}
		}

		[Fact(DisplayName = "Items have no icons, like native context menus")]
		public async Task ContextMenuItemsHaveNoIcons()
		{
			SetupBuilder();
			var label = new Label { Text = "Target" };
			FlyoutBase.SetContextFlyout(label, new MenuFlyout
			{
				new MenuFlyoutItem { Text = "With icon", IconImageSource = new FontImageSource { Glyph = "A", Color = Colors.Blue } },
				new MenuFlyoutSubItem { Text = "Sub menu with icon", IconImageSource = new FontImageSource { Glyph = "B", Color = Colors.Blue } },
			});

			await WithTouchTrackerAsync(() => AttachAndRun(label, handler =>
			{
				var manager = ContextFlyoutManager.Get((AView)handler.PlatformView!)!;
				Assert.True(manager.Show());

				var menu = manager.Menu!;
				Assert.Equal(new[] { "With icon", "Sub menu with icon" }, GetTitles(menu));
				Assert.Null(menu.GetItem(0)!.Icon);
				Assert.Null(menu.GetItem(1)!.Icon);

				manager.Dismiss();
			}));
		}

		[Fact(DisplayName = "Showing another view's context menu replaces the open one")]
		public async Task OnlyOneContextMenuIsOpen()
		{
			SetupBuilder();
			var first = new Label { Text = "First" };
			var second = new Label { Text = "Second" };
			FlyoutBase.SetContextFlyout(first, new MenuFlyout { new MenuFlyoutItem { Text = "First item" } });
			FlyoutBase.SetContextFlyout(second, new MenuFlyout { new MenuFlyoutItem { Text = "Second item" } });
			var root = new VerticalStackLayout { first, second };

			await WithTouchTrackerAsync(() => AttachAndRun(root, handler =>
			{
				var firstManager = ContextFlyoutManager.Get((AView)first.Handler!.PlatformView!)!;
				var secondManager = ContextFlyoutManager.Get((AView)second.Handler!.PlatformView!)!;

				Assert.True(firstManager.Show());
				Assert.True(secondManager.Show());

				// The window has one context menu: dismissing the replaced flyout doesn't close the open one
				Assert.Null(firstManager.Menu);
				Assert.Equal(new[] { "Second item" }, GetTitles(secondManager.Menu!));
				firstManager.Dismiss();
				Assert.NotNull(secondManager.Menu);

				secondManager.Dismiss();
				Assert.Null(secondManager.Menu);
			}));
		}

		[Fact(DisplayName = "Removing the flyout closes its open sub menu too")]
		public async Task DismissClosesOpenSubMenu()
		{
			SetupBuilder();
			var label = new Label { Text = "Target", WidthRequest = 200, HeightRequest = 100 };
			FlyoutBase.SetContextFlyout(label, CreateFlyout(out _));

			await WithTouchTrackerAsync(() => AttachAndRun(label, async handler =>
			{
				var view = (AView)handler.PlatformView!;
				var manager = ContextFlyoutManager.Get(view)!;
				var decor = view.RootView!;
				await AssertHelpers.AssertEventually(() => decor.HasWindowFocus, message: "The window has focus before the menu opens");

				// Opened at a position, so it's a popup: on phones the sub menu replaces it with a popup of its own
				var (x, y) = GetCenterInWindow(view);
				Assert.True(manager.Show(x, y));
				await AssertHelpers.AssertEventually(() => !decor.HasWindowFocus, message: "The menu takes focus");
				var menu = manager.Menu!;
				Assert.True(menu.PerformIdentifierAction(FindItem(menu, "Edit").ItemId, 0));
				await Task.Delay(300);

				FlyoutBase.SetContextFlyout(label, null);

				// Nothing is left open on top of the window
				await AssertHelpers.AssertEventually(() => decor.HasWindowFocus, message: "The sub menu was closed");
			}));
		}

		static void AssertOpenedAt(ContextFlyoutManager manager, AView view, float windowX, float windowY)
		{
			Assert.True(manager.MenuPosition.HasValue);
			var position = manager.MenuPosition!.Value;
			var location = new int[2];
			view.GetLocationInWindow(location);
			Assert.Equal(windowX - location[0], position.X, 1f);
			Assert.Equal(windowY - location[1], position.Y, 1f);
		}

		[Fact(DisplayName = "Outside a MauiAppCompatActivity a long-click listener is used on views that take taps, and removed again")]
		public async Task LongClickFallbackIsRestored()
		{
			SetupBuilder();

			await InvokeOnMainThreadAsync(() =>
			{
				var previous = ContextFlyoutManager.UseTouchTrackerOverride;
				ContextFlyoutManager.UseTouchTrackerOverride = false;

				try
				{
					var button = new Button { Text = "Target" };
					var view = CreateHandler<ButtonHandler>(button).PlatformView;
					var wasLongClickable = view.LongClickable;

					FlyoutBase.SetContextFlyout(button, CreateFlyout(out _));
					Assert.True(ContextFlyoutManager.Get(view)!.UsesLongClickFallback);
					Assert.True(view.LongClickable);

					FlyoutBase.SetContextFlyout(button, null);
					Assert.Equal(wasLongClickable, view.LongClickable);

					// A view that doesn't take taps keeps letting them through to its parents (like a tap gesture on
					// a parent), which being long-clickable would stop: it gets the menu through accessibility only
					var label = new Label { Text = "Target" };
					var labelView = CreateHandler<LabelHandler>(label).PlatformView;
					FlyoutBase.SetContextFlyout(label, CreateFlyout(out _));
					Assert.True(ContextFlyoutManager.Get(labelView)!.UsesLongClickFallback);
					Assert.False(labelView.LongClickable);
					Assert.False(labelView.Clickable);
					using var node = labelView.CreateAccessibilityNodeInfo()!;
					Assert.Contains(node.ActionList!, a => a.Id == AccessibilityNodeInfoCompat.ActionLongClick);
				}
				finally
				{
					ContextFlyoutManager.UseTouchTrackerOverride = previous;
				}
			});
		}

		[Theory(DisplayName = "A window without MAUI key dispatch can open a nonclickable Label's flyout with Enter")]
		[InlineData(false)]
		[InlineData(true)]
		public async Task EmbeddedKeyboardOpensNonclickableLabelFlyout(bool withTapGesture)
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(async () =>
			{
				var label = new Label { Text = "Target" };
				var taps = 0;
				if (withTapGesture)
				{
					var tap = new TapGestureRecognizer();
					tap.Tapped += (_, _) => taps++;
					label.GestureRecognizers.Add(tap);
				}

				var view = CreateHandler<LabelHandler>(label).PlatformView;
				using var dialog = new global::Android.App.Dialog(view.Context!.GetActivity()!);
				dialog.SetContentView(view);
				dialog.Show();
				try
				{
					view.FocusableInTouchMode = true;
					Assert.True(view.RequestFocus());
					await AssertHelpers.AssertEventually(() => view.HasWindowFocus);
					Assert.False(view.Clickable);
					Assert.False(view.LongClickable);

					FlyoutBase.SetContextFlyout(label, CreateFlyout(out _));
					var manager = ContextFlyoutManager.Get(view)!;

					var downTime = SystemClock.UptimeMillis();
					SendToView(KeyEventActions.Down, downTime);
					SendToView(KeyEventActions.Up, downTime);
					Assert.Null(manager.Menu);
					Assert.Equal(withTapGesture ? 1 : 0, taps);

					if (!withTapGesture)
					{
						const string switchName = "Microsoft.Maui.RuntimeFeature.IsAndroidContextFlyoutKeyTrackingEnabled";
						var wasEnabled = RuntimeFeature.IsAndroidContextFlyoutKeyTrackingEnabled;
						AppContext.SetSwitch(switchName, false);
						try
						{
							downTime = SystemClock.UptimeMillis();
							Assert.False(SendToView(KeyEventActions.Down, downTime));
							await Task.Delay(ViewConfiguration.LongPressTimeout + 300);
							Assert.Null(manager.Menu);
							Assert.False(SendToView(KeyEventActions.Up, downTime));
						}
						finally
						{
							AppContext.SetSwitch(switchName, wasEnabled);
						}
					}

					downTime = SystemClock.UptimeMillis();
					SendToView(KeyEventActions.Down, downTime);
					await AssertHelpers.AssertEventually(() => manager.Menu is not null);
					Assert.True(SendToView(KeyEventActions.Up, downTime));
					Assert.Equal(withTapGesture ? 1 : 0, taps);
				}
				finally
				{
					FlyoutBase.SetContextFlyout(label, null);
					dialog.Dismiss();
				}

				bool SendToView(KeyEventActions action, long downTime)
				{
					using var key = new KeyEvent(downTime, SystemClock.UptimeMillis(), action, Keycode.Enter, 0);
					return view.DispatchKeyEvent(key);
				}
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task EmbeddedKeyboardOpensAncestorFlyoutFromClickableChild(bool withChildFlyout, bool clearAfterAttach)
		{
			SetupBuilder();
			await InvokeOnMainThreadAsync(async () =>
			{
				var button = new Button { Text = "Target", WidthRequest = 200, HeightRequest = 100 };
				var clicks = 0;
				button.Clicked += (_, _) => clicks++;
				var grid = new Grid { Children = { button } };
				var root = CreateHandler<LayoutHandler>(grid).PlatformView;
				var view = (AView)button.Handler!.PlatformView!;
				using var dialog = new global::Android.App.Dialog(root.Context!.GetActivity()!);
				dialog.SetContentView(root);
				dialog.Show();
				var previous = ContextFlyoutManager.UseTouchTrackerOverride;
				try
				{
					ContextFlyoutManager.UseTouchTrackerOverride = false;
					view.FocusableInTouchMode = true;
					await AssertHelpers.AssertEventually(() => view.HasWindowFocus && view.Width > 0 && view.Height > 0,
						message: "The embedded button must be laid out in the focused dialog");
					Assert.True(view.Clickable, "The embedded button must receive native clicks");
					Assert.True(view.RequestFocus() && view.HasFocus, "The embedded button must receive keyboard focus");

					FlyoutBase.SetContextFlyout(grid, CreateFlyout(out _));
					if (withChildFlyout)
					{
						var childFlyout = clearAfterAttach ? CreateFlyout(out _) : new MenuFlyout();
						FlyoutBase.SetContextFlyout(button, childFlyout);
						Assert.True(ContextFlyoutManager.Get(view)!.UsesLongClickFallback, "The child flyout must use the native fallback");
						Assert.True(view.LongClickable, "The child flyout must install a native long-click listener");
						if (clearAfterAttach)
							childFlyout.Clear();
					}

					var manager = ContextFlyoutManager.Get(root)!;
					var downTime = SystemClock.UptimeMillis();
					SendToView(KeyEventActions.Down, downTime);
					SendToView(KeyEventActions.Up, downTime);
					Assert.Equal(1, clicks);
					Assert.Null(manager.Menu);

					downTime = SystemClock.UptimeMillis();
					SendToView(KeyEventActions.Down, downTime);
					await AssertHelpers.AssertEventually(() => manager.Menu is not null, message: "Held Enter must open the ancestor flyout");
					Assert.True(SendToView(KeyEventActions.Up, downTime), "The release that opened the flyout must be consumed");
					Assert.Equal(1, clicks);
				}
				finally
				{
					FlyoutBase.SetContextFlyout(button, null);
					FlyoutBase.SetContextFlyout(grid, null);
					ContextFlyoutManager.UseTouchTrackerOverride = previous;
					dialog.Dismiss();
				}

				bool SendToView(KeyEventActions action, long downTime)
				{
					using var key = new KeyEvent(downTime, SystemClock.UptimeMillis(), action, Keycode.Enter, 0);
					return view.DispatchKeyEvent(key);
				}
			});
		}

		[Fact(DisplayName = "Outside a MauiAppCompatActivity a long click opens the native context menu with the flyout items")]
		public async Task LongClickFallbackOpensNativeContextMenu()
		{
			SetupBuilder();
			var label = new Button { Text = "Target" };
			var copyClicks = 0;
			var flyout = CreateFlyout(out _);
			((MenuFlyoutItem)flyout[0]).Clicked += (_, _) => copyClicks++;
			FlyoutBase.SetContextFlyout(label, flyout);

			var previous = ContextFlyoutManager.UseTouchTrackerOverride;
			ContextFlyoutManager.UseTouchTrackerOverride = false;

			try
			{
				await AttachAndRun(label, async handler =>
				{
					var view = (AView)handler.PlatformView!;
					var manager = ContextFlyoutManager.Get(view)!;
					Assert.True(manager.UsesLongClickFallback);
					var decor = view.RootView!;
					var decorWasLongClickable = decor.LongClickable;

					// Android opens the menu itself when the long-click listener doesn't handle the long click
					Assert.True(view.PerformLongClick());
					await AssertHelpers.AssertEventually(() => manager.Menu is not null);

					var menu = manager.Menu!;
					Assert.Equal(new[] { "Copy", "Disabled", "Edit" }, GetTitles(menu));
					Assert.True(menu.PerformIdentifierAction(menu.GetItem(0)!.ItemId, 0));
					Assert.Equal(1, copyClicks);

					// The listener that added the items is only there while the menu is built
					Assert.Equal(decorWasLongClickable, decor.LongClickable);
					manager.Dismiss();
				});
			}
			finally
			{
				ContextFlyoutManager.UseTouchTrackerOverride = previous;
			}
		}

		[Fact(DisplayName = "Removing the flyout right after a native long click closes the menu it opened")]
		public async Task LongClickFallbackMenuClosesWhenFlyoutIsRemoved()
		{
			SetupBuilder();
			var button = new Button { Text = "Target" };
			FlyoutBase.SetContextFlyout(button, CreateFlyout(out _));

			var previous = ContextFlyoutManager.UseTouchTrackerOverride;
			ContextFlyoutManager.UseTouchTrackerOverride = false;

			try
			{
				await AttachAndRun(button, async handler =>
				{
					var view = (AView)handler.PlatformView!;
					var manager = ContextFlyoutManager.Get(view)!;
					var decor = view.RootView!;
					await AssertHelpers.AssertEventually(() => decor.HasWindowFocus, message: "The window has focus before the menu opens");

					// Android builds the menu during the long click, and the flyout only adopts it once Android is done:
					// removing the flyout in between must still close the menu, and the later adoption must not happen
					Assert.True(view.PerformLongClick());
					FlyoutBase.SetContextFlyout(button, null);

					// Lets the posted adoption and the window's focus changes run
					await Task.Delay(500);
					await AssertHelpers.AssertEventually(() => decor.HasWindowFocus, message: "The menu of the removed flyout was closed");
					Assert.Null(manager.Menu);
				});
			}
			finally
			{
				ContextFlyoutManager.UseTouchTrackerOverride = previous;
			}
		}

		[Fact(DisplayName = "A flyout that gets items while its view has focus opens with a held confirm key, and an empty one doesn't hide its parent's")]
		public async Task HoldingConfirmKeyFollowsFlyoutChanges()
		{
			SetupBuilder();
			var button = new Button { Text = "Target", WidthRequest = 200, HeightRequest = 100 };
			var parent = new Grid { Children = { button } };
			var empty = new MenuFlyout();
			FlyoutBase.SetContextFlyout(button, empty);

			await WithTouchTrackerAsync(() => AttachAndRun(parent, handler => WithKeyTracking((AView)button.Handler!.PlatformView!, async window =>
			{
				var view = (AView)button.Handler!.PlatformView!;
				var manager = ContextFlyoutManager.Get(view)!;
				view.FocusableInTouchMode = true;
				Assert.True(view.RequestFocus());
				var decor = view.RootView!;

				// Items added while the button already has focus
				await AssertHelpers.AssertEventually(() => decor.HasWindowFocus, message: "The window has the keyboard");
				empty.Add(new MenuFlyoutItem { Text = "Added" });
				var downTime = SendKey(window, KeyEventActions.Down);
				await Task.Delay(ViewConfiguration.LongPressTimeout + 300);
				Assert.Equal(new[] { "Added" }, GetTitles(manager.Menu!));
				SendKey(window, KeyEventActions.Up, downTime);
				manager.Dismiss();

				// An empty flyout on the button doesn't hide the one of its parent
				empty.Clear();
				FlyoutBase.SetContextFlyout(parent, new MenuFlyout { new MenuFlyoutItem { Text = "Parent" } });
				var parentManager = ContextFlyoutManager.Get((AView)parent.Handler!.PlatformView!)!;
				await AssertHelpers.AssertEventually(() => decor.HasWindowFocus, message: "The window has the keyboard again");
				downTime = SendKey(window, KeyEventActions.Down);
				await Task.Delay(ViewConfiguration.LongPressTimeout + 300);
				Assert.Equal(new[] { "Parent" }, GetTitles(parentManager.Menu!));
				SendKey(window, KeyEventActions.Up, downTime);
				parentManager.Dismiss();

				// The window losing the keyboard to a dialog while the key is held doesn't open a menu behind it
				await AssertHelpers.AssertEventually(() => decor.HasWindowFocus, message: "The window has the keyboard again");
				downTime = SendKey(window, KeyEventActions.Down);
				var dialog = new global::Android.App.AlertDialog.Builder(view.Context!.GetActivity()!).SetMessage("Dialog")!.Show()!;
				try
				{
					await Task.Delay(ViewConfiguration.LongPressTimeout + 300);
					Assert.Null(parentManager.Menu);
				}
				finally
				{
					dialog.Dismiss();
				}

				SendKey(window, KeyEventActions.Up, downTime);
				view.FocusableInTouchMode = false;
			})));
		}

		[Fact(DisplayName = "A text menu that reuses another flyout's menu isn't closed when that flyout is removed")]
		public async Task TextMenuIsNotOwnedByPreviousFlyout()
		{
			SetupBuilder();
			var label = new Label { Text = "Target", WidthRequest = 200, HeightRequest = 100 };
			var entry = new Entry { Text = "Text", WidthRequest = 200, HeightRequest = 100 };
			FlyoutBase.SetContextFlyout(label, CreateFlyout(out _));
			FlyoutBase.SetContextFlyout(entry, new MenuFlyout { new MenuFlyoutItem { Text = "Entry item" } });
			var root = new VerticalStackLayout { label, entry };

			await WithTouchTrackerAsync(() => AttachAndRun(root, handler =>
			{
				var labelManager = ContextFlyoutManager.Get((AView)label.Handler!.PlatformView!)!;
				var editText = (AView)entry.Handler!.PlatformView!;
				var window = editText.Context!.GetActivity()!.Window!;

				Assert.True(labelManager.Show());
				var labelMenu = (Java.Lang.Object)labelManager.Menu!;

				IContextMenu? textMenu = null;
				editText.ContextMenuCreated += (_, e) => textMenu = e.Menu;

				var (x, y) = GetCenterInWindow(editText);
				var downTime = SystemClock.UptimeMillis();
				Assert.True(Dispatch(window, downTime, MotionEventActions.Down, x, y, InputSourceType.Mouse, MotionEventButtonState.Secondary));
				Dispatch(window, downTime, MotionEventActions.Up, x, y, InputSourceType.Mouse);

				// The window reuses the open context menu for the text's
				Assert.NotNull(textMenu);
				Assert.True(labelMenu.Equals((Java.Lang.Object)textMenu!));

				// So the label no longer owns it: removing the label's flyout doesn't close the text's menu
				Assert.Null(labelManager.Menu);
				editText.Context!.GetActivity()!.CloseContextMenu();
			}));
		}

		[Fact(DisplayName = "A context menu the window reuses for text without a flyout isn't closed when the previous flyout is removed")]
		public async Task TextMenuWithoutFlyoutIsNotOwnedByPreviousFlyout()
		{
			SetupBuilder();
			var label = new Label { Text = "Target", WidthRequest = 200, HeightRequest = 100 };
			var entry = new Entry { Text = "Text", WidthRequest = 200, HeightRequest = 100 };
			FlyoutBase.SetContextFlyout(label, CreateFlyout(out _));
			var root = new VerticalStackLayout { label, entry };

			await WithTouchTrackerAsync(() => AttachAndRun(root, handler =>
			{
				var labelManager = ContextFlyoutManager.Get((AView)label.Handler!.PlatformView!)!;
				var editText = (AView)entry.Handler!.PlatformView!;

				// The window reuses its context menu while a dialog one closes (like for an accessibility service)
				Assert.True(labelManager.Show());
				var labelMenu = (Java.Lang.Object)labelManager.Menu!;

				// The text opens its own. It has no flyout, so its native context menu is built without MAUI.
				IContextMenu? textMenu = null;
				editText.ContextMenuCreated += (_, e) => textMenu = e.Menu;
				Assert.True(editText.ShowContextMenu(editText.Width / 2f, editText.Height / 2f));

				// The window reuses the label's context menu for the text's
				Assert.NotNull(textMenu);
				Assert.True(labelMenu.Equals((Java.Lang.Object)textMenu!));

				// So the label no longer owns it: removing the label's flyout doesn't close the text's menu
				Assert.Null(labelManager.Menu);
				editText.Context!.GetActivity()!.CloseContextMenu();
			}));
		}

		[Fact(DisplayName = "A reorderable CollectionView keeps long presses on its items, but not on its header")]
		public async Task ReorderingKeepsHeaderContextFlyout()
		{
			SetupBuilder();
			var header = new Label { Text = "Header", HeightRequest = 80 };
			FlyoutBase.SetContextFlyout(header, new MenuFlyout { new MenuFlyoutItem { Text = "Header item" } });
			var collectionView = new CollectionView
			{
				CanReorderItems = true,
				HeightRequest = 400,
				Header = header,
				ItemsSource = new List<string> { "One", "Two", "Three" },
				ItemTemplate = new DataTemplate(() =>
				{
					var item = new Label { HeightRequest = 60 };
					item.SetBinding(Label.TextProperty, ".");
					FlyoutBase.SetContextFlyout(item, new MenuFlyout { new MenuFlyoutItem { Text = "Item" } });
					return item;
				}),
			};

			await WithTouchTrackerAsync(() => AttachAndRun(collectionView, async handler =>
			{
				var recyclerView = (AView)handler.PlatformView!;
				await AssertHelpers.AssertEventually(() => header.Handler is not null && collectionView.LogicalChildrenInternal.OfType<Label>().Any(l => l != header && l.Handler is not null));
				var headerView = (AView)header.Handler!.PlatformView!;
				var item = collectionView.LogicalChildrenInternal.OfType<Label>().First(l => l != header && l.Handler is not null);
				var itemView = (AView)item.Handler!.PlatformView!;
				var root = recyclerView.RootView!;

				var (hx, hy) = GetCenterInWindow(headerView);
				Assert.False(ContextFlyoutManager.Get(headerView)!.DefersLongPress(root, hx, hy));

				var (ix, iy) = GetCenterInWindow(itemView);
				Assert.True(ContextFlyoutManager.Get(itemView)!.DefersLongPress(root, ix, iy));
			}));
		}

		// Like the system: the window's decor view passes the key to the window's callback (the activity), which
		// dispatches it to the focused view
		[Fact(DisplayName = "Reordering keeps long presses on items without a flyout of their own, but not on the empty view")]
		public async Task ReorderingFollowsItemsAndEmptyView()
		{
			SetupBuilder();
			var items = new System.Collections.ObjectModel.ObservableCollection<string> { "One", "Two", "Three" };
			var emptyView = new Label { Text = "Empty", HeightRequest = 80 };
			FlyoutBase.SetContextFlyout(emptyView, new MenuFlyout { new MenuFlyoutItem { Text = "Empty item" } });
			var collectionView = new CollectionView
			{
				CanReorderItems = true,
				SelectionMode = SelectionMode.None,
				HeightRequest = 400,
				ItemsSource = items,
				EmptyView = emptyView,
				ItemTemplate = new DataTemplate(() =>
				{
					var item = new Label { HeightRequest = 60 };
					item.SetBinding(Label.TextProperty, ".");
					return item;
				}),
			};

			// The flyout is on the collection and around it, and the items don't take touches themselves
			FlyoutBase.SetContextFlyout(collectionView, new MenuFlyout { new MenuFlyoutItem { Text = "Collection item" } });
			var parent = new Grid { Children = { collectionView } };
			FlyoutBase.SetContextFlyout(parent, new MenuFlyout { new MenuFlyoutItem { Text = "Parent item" } });

			await WithTouchTrackerAsync(() => AttachAndRun(parent, async handler =>
			{
				var recyclerView = (AView)collectionView.Handler!.PlatformView!;
				var root = recyclerView.RootView!;
				var collectionManager = ContextFlyoutManager.Get(recyclerView)!;
				var parentManager = ContextFlyoutManager.Get((AView)handler.PlatformView!)!;
				await AssertHelpers.AssertEventually(() => collectionView.LogicalChildrenInternal.OfType<Label>().Any(l => l != emptyView && l.Handler is not null));
				var item = collectionView.LogicalChildrenInternal.OfType<Label>().First(l => l != emptyView && l.Handler is not null);
				var itemView = (AView)item.Handler!.PlatformView!;

				var (ix, iy) = GetCenterInWindow(itemView);
				Assert.Same(recyclerView, collectionManager.FindTouchTarget(root, ix, iy));
				Assert.True(collectionManager.DefersLongPress(root, ix, iy));
				Assert.True(parentManager.DefersLongPress(root, ix, iy));

				// Without items the empty view shows, which can't be dragged
				items.Clear();
				await AssertHelpers.AssertEventually(() => emptyView.Handler?.PlatformView is AView { IsAttachedToWindow: true, Width: > 0 });
				var emptyPlatformView = (AView)emptyView.Handler!.PlatformView!;
				var (ex, ey) = GetCenterInWindow(emptyPlatformView);
				Assert.False(ContextFlyoutManager.Get(emptyPlatformView)!.DefersLongPress(root, ex, ey));
				Assert.False(parentManager.DefersLongPress(root, ex, ey));
			}));
		}

		static long SendKey(global::Android.Views.Window window, KeyEventActions action, long? downTime = null, MetaKeyStates meta = 0,
			Keycode key = Keycode.Enter)
		{
			var now = SystemClock.UptimeMillis();
			using var e = new KeyEvent(downTime ?? now, now, action, key, 0, meta);
			window.DecorView.DispatchKeyEvent(e);
			return downTime ?? now;
		}

		// Runs the action with the window of the view's activity, a MauiAppCompatActivity that dispatches the keys
		static Task WithKeyTracking(AView view, Func<global::Android.Views.Window, Task> action)
		{
			var activity = view.Context!.GetActivity()!;
			Assert.IsAssignableFrom<MauiAppCompatActivity>(activity);
			return action(activity.Window!);
		}

		static void WithTouchTracker(Action action)
		{
			var previous = ContextFlyoutManager.UseTouchTrackerOverride;
			ContextFlyoutManager.UseTouchTrackerOverride = true;

			try
			{
				action();
			}
			finally
			{
				ContextFlyoutManager.UseTouchTrackerOverride = previous;
			}
		}

		static async Task WithTouchTrackerAsync(Func<Task> action)
		{
			var previous = ContextFlyoutManager.UseTouchTrackerOverride;
			ContextFlyoutManager.UseTouchTrackerOverride = true;

			try
			{
				await action();
			}
			finally
			{
				ContextFlyoutManager.UseTouchTrackerOverride = previous;
			}
		}

		static (float X, float Y) GetCenterInWindow(AView view)
		{
			var location = new int[2];
			view.GetLocationInWindow(location);
			return (location[0] + view.Width / 2f, location[1] + view.Height / 2f);
		}

		static bool Dispatch(global::Android.Views.Window window, long downTime, MotionEventActions action, float x, float y,
			InputSourceType source = InputSourceType.Touchscreen, MotionEventButtonState buttonState = 0)
		{
			var properties = new[] { new MotionEvent.PointerProperties { Id = 0, ToolType = source == InputSourceType.Mouse ? MotionEventToolType.Mouse : MotionEventToolType.Finger } };
			var coords = new[] { new MotionEvent.PointerCoords { X = x, Y = y, Pressure = 1, Size = 1 } };
			using var e = MotionEvent.Obtain(downTime, SystemClock.UptimeMillis(), action, 1, properties, coords, 0, buttonState, 1, 1, 0, 0, source, 0)!;
			// Like the activity: the views get the event unless the tracker consumed it
			if (ContextFlyoutTouchTracker.OnDispatchTouchEvent(window, e))
				return true;

			window.SuperDispatchTouchEvent(e);
			return false;
		}
	}
}
