using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Maui.Graphics;
using WSwipeControl = Microsoft.UI.Xaml.Controls.SwipeControl;
using WSwipeItem = Microsoft.UI.Xaml.Controls.SwipeItem;
using WSwipeItems = Microsoft.UI.Xaml.Controls.SwipeItems;

namespace Microsoft.Maui.Handlers
{
	public partial class SwipeViewHandler : ViewHandler<ISwipeView, WSwipeControl>
	{
		internal const string UseLegacyRightSwipeRevealOrderSwitch = "Microsoft.Maui.Platform.Windows.UseLegacyRightSwipeRevealOrder";

		// Guard flag to prevent re-entrancy when CreateSwipeItems calls item.ToHandler(),
		// which triggers MapVisibility, which calls UpdateValue back into MapLeftItems/MapRightItems.
		bool _isRebuildingSwipeItems;
		protected override WSwipeControl CreatePlatformView() => new();

		public override void SetVirtualView(IView view)
		{
			base.SetVirtualView(view);
			_ = VirtualView ?? throw new InvalidOperationException($"{nameof(VirtualView)} should have been set by base class.");
			_ = PlatformView ?? throw new InvalidOperationException($"{nameof(PlatformView)} should have been set by base class.");
		}

		public static void MapContent(ISwipeViewHandler handler, ISwipeView view)
		{
			_ = handler.PlatformView ?? throw new InvalidOperationException($"{nameof(PlatformView)} should have been set by base class.");
			_ = handler.MauiContext ?? throw new InvalidOperationException($"{nameof(MauiContext)} should have been set by base class.");
			_ = handler.VirtualView ?? throw new InvalidOperationException($"{nameof(VirtualView)} should have been set by base class.");


			if (handler.VirtualView.PresentedContent is IView presentedView)
				handler.PlatformView.Content = presentedView.ToPlatform(handler.MauiContext);
			else if (RuntimeFeature.DisconnectRemovedViewsEnabled)
				handler.PlatformView.Content = null;
		}

		public static void MapSwipeTransitionMode(ISwipeViewHandler handler, ISwipeView swipeView)
		{
		}

		public static void MapRequestOpen(ISwipeViewHandler handler, ISwipeView swipeView, object? args)
		{
			if (args is not SwipeViewOpenRequest)
			{
				return;
			}

			// Note: On Windows, the SwipeView control leverages the underlying SwipeControl from WinUI.
			// Unlike other platforms, SwipeControl does not provide a method to programmatically open or reveal its content.
			// As a result, programmatic triggering of the swipe functionality is not supported.
			// https://learn.microsoft.com/en-us/windows/winui/api/microsoft.ui.xaml.controls.swipecontrol.close?view=winui-2.8
		}

		public static void MapRequestClose(ISwipeViewHandler handler, ISwipeView swipeView, object? args)
		{
			handler.PlatformView.Close();
		}

		protected override void ConnectHandler(WSwipeControl platformView)
		{
			base.ConnectHandler(platformView);
			platformView.Loaded += OnLoaded;
		}

		protected override void DisconnectHandler(WSwipeControl platformView)
		{
			base.DisconnectHandler(platformView);
			platformView.Loaded -= OnLoaded;
		}

		void OnLoaded(object sender, UI.Xaml.RoutedEventArgs e)
		{
			if (!PlatformView.IsLoaded)
				return;

			// Setting the Left/Right Items before the view has loaded causes the Swipe Control
			// to crash on the first layout pass. So we wait until the control has been loaded
			// before propagating our Left/Right Items
			UpdateValue(nameof(ISwipeView.LeftItems));
			UpdateValue(nameof(ISwipeView.RightItems));
			PlatformView.Loaded -= OnLoaded;
		}

		public static void MapLeftItems(ISwipeViewHandler handler, ISwipeView view)
		{
			if (!handler.PlatformView.IsLoaded)
				return;

			if (handler is SwipeViewHandler { _isRebuildingSwipeItems: true })
			{
				return;
			}

			UpdateSwipeItems(SwipeDirection.Left, handler, view, (items) => handler.PlatformView.LeftItems = items, view.LeftItems, handler.PlatformView.LeftItems);
		}

		public static void MapTopItems(ISwipeViewHandler handler, ISwipeView view)
		{
			if (handler is SwipeViewHandler { _isRebuildingSwipeItems: true })
			{
				return;
			}

			UpdateSwipeItems(SwipeDirection.Up, handler, view, (items) => handler.PlatformView.TopItems = items, view.TopItems, handler.PlatformView.TopItems);
		}

		public static void MapRightItems(ISwipeViewHandler handler, ISwipeView view)
		{
			if (!handler.PlatformView.IsLoaded)
				return;

			if (handler is SwipeViewHandler { _isRebuildingSwipeItems: true })
			{
				return;
			}

			UpdateSwipeItems(SwipeDirection.Right, handler, view, (items) => handler.PlatformView.RightItems = items, view.RightItems, handler.PlatformView.RightItems);
		}

		public static void MapBottomItems(ISwipeViewHandler handler, ISwipeView view)
		{
			if (handler is SwipeViewHandler { _isRebuildingSwipeItems: true })
			{ 
				return;
			}

			UpdateSwipeItems(SwipeDirection.Down, handler, view, (items) => handler.PlatformView.BottomItems = items, view.BottomItems, handler.PlatformView.BottomItems);
		}

		static void UpdateSwipeItems(
			SwipeDirection swipeDirection,
			ISwipeViewHandler handler,
			ISwipeView view,
			Action<WSwipeItems> setSwipeItems,
			ISwipeItems swipeItems,
			WSwipeItems wSwipeItems)
		{
			var items = CreateSwipeItems(swipeDirection, handler);

			try
			{
				if (wSwipeItems != null || items.Count > 0)
					setSwipeItems(items);
			}
			catch
			{
				//https://github.com/microsoft/microsoft-ui-xaml/issues/6571			
			}

			UpdateSwipeMode(swipeItems, view, handler.PlatformView);
			UpdateSwipeBehaviorOnInvoked(swipeItems, view, handler.PlatformView);
		}

		static void UpdateSwipeMode(ISwipeItems swipeItems, ISwipeView swipeView, WSwipeControl swipeControl)
		{
			var windowsSwipeItems = GetWindowsSwipeItems(swipeItems, swipeView, swipeControl);

			if (windowsSwipeItems != null)
				windowsSwipeItems.Mode = swipeItems.Mode.ToPlatform();
		}

		static void UpdateSwipeBehaviorOnInvoked(ISwipeItems swipeItems, ISwipeView swipeView, WSwipeControl swipeControl)
		{
			var windowsSwipeItems = GetWindowsSwipeItems(swipeItems, swipeView, swipeControl);

			if (windowsSwipeItems != null)
				foreach (var windowSwipeItem in windowsSwipeItems.ToList())
					windowSwipeItem.BehaviorOnInvoked = swipeItems.SwipeBehaviorOnInvoked.ToPlatform();
		}

		static bool IsValidSwipeItems(ISwipeItems? swipeItems)
		{
			return swipeItems?.Count > 0;
		}

		static WSwipeItems CreateSwipeItems(SwipeDirection swipeDirection, ISwipeViewHandler handler)
		{
			var swipeItems = new WSwipeItems();
			var swipeView = handler.VirtualView;

			ISwipeItems? items = null;

			switch (swipeDirection)
			{
				case SwipeDirection.Left:
					items = swipeView.LeftItems;
					break;
				case SwipeDirection.Right:
					items = swipeView.RightItems;
					break;
				case SwipeDirection.Up:
					items = swipeView.TopItems;
					break;
				case SwipeDirection.Down:
					items = swipeView.BottomItems;
					break;
			}

			if (items == null)
				return swipeItems;

			swipeItems.Mode = items.Mode.ToPlatform();

			// Set the re-entrancy guard before calling ToHandler() on each item.
			// ToHandler() triggers initial property mapping, which calls MapVisibility,
			// which calls UpdateValue back into MapLeftItems/MapRightItems — causing N
			// redundant rebuilds. The guard prevents those nested calls from re-entering.
			if (handler is SwipeViewHandler concreteHandler)
			{
				concreteHandler._isRebuildingSwipeItems = true;
			}

			try
			{
				// WinUI lays out horizontal actions in collection order. Android and iOS
				// place the first right-side action at the outer edge.
				IEnumerable<ISwipeItem> orderedItems = swipeDirection == SwipeDirection.Right && items.Mode == SwipeMode.Reveal &&
					!(AppContext.TryGetSwitch(UseLegacyRightSwipeRevealOrderSwitch, out var useLegacyOrder) && useLegacyOrder)
					? items.Reverse()
					: items;
				foreach (var item in orderedItems)
				{
					if (item is ISwipeItemMenuItem menuItem)
					{
						// Always create the handler regardless of visibility so that subsequent
						// visibility changes can propagate via the handler's UpdateValue mechanism.
						var itemElementHandler = item.ToHandler(handler.MauiContext!);

						if (CanAddSwipeItems(swipeItems) &&
							menuItem.Visibility != Visibility.Collapsed &&
							itemElementHandler.PlatformView is WSwipeItem swipeItem)
						{
							swipeItem.BehaviorOnInvoked = items.SwipeBehaviorOnInvoked.ToPlatform();
							swipeItems.Add(swipeItem);
						}
					}
				}
			}
			finally
			{
				if (handler is SwipeViewHandler concreteHandler2)
				{ 
					concreteHandler2._isRebuildingSwipeItems = false;
				}
			}

			return swipeItems;
		}

		static bool CanAddSwipeItems(WSwipeItems swipeItems)
		{
			// On Windows, the SwipeItems can only contain one single SwipeItem using the Execute mode.
			if (swipeItems.Mode == UI.Xaml.Controls.SwipeMode.Execute && swipeItems.Count > 0)
				return false;

			return true;
		}

		static WSwipeItems? GetWindowsSwipeItems(ISwipeItems swipeItems, ISwipeView swipeView, WSwipeControl swipeControl)
		{
			if (swipeItems == swipeView.LeftItems)
				return swipeControl.LeftItems;

			if (swipeItems == swipeView.RightItems)
				return swipeControl.RightItems;

			if (swipeItems == swipeView.TopItems)
				return swipeControl.TopItems;

			if (swipeItems == swipeView.BottomItems)
				return swipeControl.BottomItems;

			return null;
		}
	}
}
