#nullable disable
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Threading.Tasks;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific;
using Microsoft.Maui.Platform;
using UIKit;
using PageUIStatusBarAnimation = Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific.UIStatusBarAnimation;
using TabbedPageConfiguration = Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific.TabbedPage;
using TranslucencyMode = Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific.TranslucencyMode;

namespace Microsoft.Maui.Controls
{
	public partial class TabbedPage : IPageViewControllerAppearanceObserver
	{
		// Instance state for tracking tab bar defaults (used by appearance mappers)
		bool _barBackgroundColorWasSet;
		bool _barTextColorWasSet;
		UIColor _defaultBarTextColor;
		bool _defaultBarTextColorSet;
		UIColor _defaultBarColor;
		bool _defaultBarColorSet;
		UIColor _defaultViewBackgroundColor;
		bool? _defaultBarTranslucent;
		UITabBarAppearance _tabBarAppearance;
		Brush _currentBarBackground;
		WeakBrushChangedProxy _barBackgroundProxy;
		EventHandler _barBackgroundChanged;
		(UIViewController Tab, UIViewController Top) _selectingMoreTab;
		Dictionary<Page, TabNavigationContainer> _tabNavigationContainers;

		// Tracks pages from the previous MapItemsSource call so we can
		// disconnect handlers for pages that were removed.
		HashSet<Page> _previousPages;

		// Per-page generation counter to detect stale async icon loads in SetTabBarItem
		Dictionary<Page, int> _tabBarItemGeneration;

		static UIView OnCreatePlatformView(ViewHandler<ITabbedView, UIView> arg)
		{
			if (arg.VirtualView is TabbedPage tabbedPage && arg is TabbedViewHandler handler)
			{
				return tabbedPage.CreatePlatformView(handler);
			}

			throw new InvalidOperationException("TabbedViewHandler.PlatformViewFactory requires a TabbedPage and TabbedViewHandler.");
		}

		partial void OnHandlerChangingPartial(HandlerChangingEventArgs args)
		{
			if (args.OldHandler is null)
			{
				return;
			}

			_barBackgroundProxy?.Unsubscribe();

			// Handler is being removed or replaced — clean up old resources
			if (_tabNavigationContainers is not null)
			{
				foreach (var container in _tabNavigationContainers.Values)
					container.Detach();
				_tabNavigationContainers = null;
			}

			// Unsubscribe manager events to prevent leaks
			if (args.OldHandler is TabbedViewHandler oldHandler)
			{
				var manager = oldHandler.Manager;

				if (manager is not null)
				{
					manager.ViewDidAppear -= OnManagerViewDidAppear;
					manager.ViewDidDisappear -= OnManagerViewDidDisappear;
					manager.TabsReordered -= OnManagerTabsReordered;
					manager.GetCurrentPageViewControllerFunc = null;
					manager.Dispose();
				}
			}

			// Dispose UITabBarAppearance
			_tabBarAppearance?.Dispose();
			_tabBarAppearance = null;

			// Reset native defaults so they're recaptured from the new tab bar on reconnect
			_defaultBarColorSet = false;
			_defaultBarTextColorSet = false;
			_defaultBarTranslucent = null;
			_barBackgroundColorWasSet = false;
			_barTextColorWasSet = false;
			_defaultBarColor = null;
			_defaultViewBackgroundColor = null;
			_defaultBarTextColor = null;

			// Clean up gradient brush subscription
			if (_currentBarBackground is GradientBrush gradientBrush)
			{
				gradientBrush.Parent = null;
			}
			_currentBarBackground = null;
			_barBackgroundChanged = null;

			// Clear previous pages tracking
			_previousPages = null;
			_tabBarItemGeneration = null;
		}

		UIView CreatePlatformView(TabbedViewHandler handler)
		{
			var manager = new TabBarControllerManager(handler);
			handler.SetManager(manager);

			// Subscribe to lifecycle events from the manager
			manager.ViewDidAppear += OnManagerViewDidAppear;
			manager.ViewDidDisappear += OnManagerViewDidDisappear;

			// Subscribe to tab reorder events
			manager.TabsReordered += OnManagerTabsReordered;

			// Provide current page VC callback for status bar / home indicator delegation
			manager.GetCurrentPageViewControllerFunc = () => GetViewController(CurrentPage);

			return manager.View;
		}

		void OnManagerViewDidAppear(object sender, EventArgs e)
		{
			SendAppearing();
		}

		void OnManagerViewDidDisappear(object sender, EventArgs e)
		{
			SendDisappearing();
		}

		void OnManagerTabsReordered(UIViewController[] viewControllers)
		{
			UpdateChildrenOrderIndex(viewControllers);
		}

		static TabBarControllerManager GetManager(ITabbedViewHandler handler)
		{
			if (handler is TabbedViewHandler tvh)
			{
				return tvh.Manager;
			}

			return null;
		}

		static UITabBar GetTabBar(ITabbedViewHandler handler)
		{
			return GetManager(handler)?.TabBar;
		}

		internal static void MapTabBarDisplayMode(ITabbedViewHandler handler, TabbedPage view)
		{
			if (!ReferenceEquals(((IElementHandler)handler).VirtualView, view) ||
				((IElementHandler)handler).PlatformView is not UIView ||
				GetManager(handler) is not { } manager ||
				manager.TabBarController.Handle == IntPtr.Zero)
				return;

			manager.TabBarController.UpdateTabBarDisplayMode(view.TabBarDisplayMode, manager.DisplayMode);
			manager.UpdateTabBarVisibility();
		}

		internal UIViewController GetViewController(Page page)
			=> page is not null && _tabNavigationContainers?.TryGetValue(page, out var container) == true
				? container
				: (page?.Handler as IPlatformViewHandler)?.ViewController;

		internal UIViewController GetOrCreateTabViewController(Page page)
		{
			if (page?.Handler is not IPlatformViewHandler nvh)
			{
				return null;
			}

			var controller = nvh.ViewController;
			if (_tabNavigationContainers?.TryGetValue(page, out var container) == true)
			{
				if (container.ContainedNavigationController == controller)
					return container;

				ReleaseTabViewController(page);
			}

			// Wrap before UIKit can move a child out of the NavigationPage's stack.
			if (page is NavigationPage && controller is UINavigationController navigationController &&
				UIDevice.CurrentDevice.UserInterfaceIdiom == UIUserInterfaceIdiom.Phone &&
				Children.Count > 5 && Children.IndexOf(page) >= 4 &&
				RuntimeFeature.WrapiOSMoreNavigationPageControllers)
			{
				container = new TabNavigationContainer(page, navigationController);
				_tabNavigationContainers ??= new();
				_tabNavigationContainers[page] = container;
				return container;
			}

			return controller;
		}

		internal void SyncTabBarItem(Page page)
		{
			if (_tabNavigationContainers?.TryGetValue(page, out var container) == true &&
				page.Handler is IPlatformViewHandler { ViewController: not null } handler)
			{
				container.TabBarItem = handler.ViewController.TabBarItem;
			}
		}

		internal void ReleaseTabViewController(Page page)
		{
			if (_tabNavigationContainers?.Remove(page, out var container) == true)
				container.Detach();
		}

		internal void ReleaseRemovedTabViewControllers()
		{
			if (_tabNavigationContainers is null)
				return;

			foreach (var page in _tabNavigationContainers.Keys)
			{
				if (!Children.Contains(page))
					ReleaseTabViewController(page);
			}
		}

		internal static void MapFlowDirection(ITabbedViewHandler handler, TabbedPage view)
		{
			var manager = GetManager(handler);

			if (manager is null)
			{
				return;
			}

			// Apply FlowDirection to the controller's View (enables child MatchParent resolution)
			manager.View.UpdateFlowDirection(view);

			// Prevent tab item reversal — the handler's extracted view propagates
			// SemanticContentAttribute to the TabBar unlike the renderer
			manager.TabBar.SemanticContentAttribute = UISemanticContentAttribute.Unspecified;

			foreach (var child in view.InternalChildren)
			{
				if (child is Page page && page.Handler?.PlatformView is UIView childView)
				{
					childView.UpdateFlowDirection(page);
				}
			}
		}

		internal static void MapBarBackground(ITabbedViewHandler handler, TabbedPage view)
		{
			var tabBar = GetTabBar(handler);

			if (tabBar is null)
			{
				return;
			}

			view._barBackgroundProxy?.Unsubscribe();
			if (view._currentBarBackground is GradientBrush oldGradientBrush)
			{
				oldGradientBrush.Parent = null;
			}

			view._currentBarBackground = view.BarBackground;

			if (view._currentBarBackground is GradientBrush newGradientBrush)
			{
				newGradientBrush.Parent = view;
			}
			if (view._currentBarBackground is Brush brush && brush is not ImmutableBrush)
			{
				view._barBackgroundChanged ??= view.OnBarBackgroundChanged;
				(view._barBackgroundProxy ??= new WeakBrushChangedProxy())
					.Subscribe(brush, view._barBackgroundChanged);
			}

			view.UpdateBarBackground(tabBar);
		}

		void OnBarBackgroundChanged(object sender, EventArgs e)
		{
			var tabBar = GetTabBar(Handler as ITabbedViewHandler);
			if (tabBar is not null)
				UpdateBarBackground(tabBar);
		}

		void UpdateBarBackground(UITabBar tabBar)
		{
			if (OperatingSystem.IsIOSVersionAtLeast(15) || OperatingSystem.IsMacCatalystVersionAtLeast(15) || OperatingSystem.IsTvOSVersionAtLeast(15))
				UpdateiOS15TabBarAppearance(tabBar);
			else
				tabBar.UpdateBackground(_currentBarBackground);
		}

		internal static void MapBarBackgroundColor(ITabbedViewHandler handler, TabbedPage view)
		{
			var tabBar = GetTabBar(handler);

			if (tabBar is null)
			{
				return;
			}

			var barBackgroundColor = view.BarBackgroundColor;
			var isDefaultColor = barBackgroundColor is null;

			if (isDefaultColor && !view._barBackgroundColorWasSet)
			{
				return;
			}

			if (!view._defaultBarColorSet)
			{
				view._defaultBarColor = tabBar.BarTintColor;
				view._defaultBarColorSet = true;
			}

			if (!isDefaultColor)
			{
				view._barBackgroundColorWasSet = true;
			}

			if (OperatingSystem.IsIOSVersionAtLeast(15) || OperatingSystem.IsMacCatalystVersionAtLeast(15) || OperatingSystem.IsTvOSVersionAtLeast(15))
			{
				view.UpdateiOS15TabBarAppearance(tabBar);
			}
			else
			{
				tabBar.BarTintColor = isDefaultColor ? view._defaultBarColor : barBackgroundColor.ToPlatform();
			}
		}

		internal static void MapBarTextColor(ITabbedViewHandler handler, TabbedPage view)
		{
			var tabBar = GetTabBar(handler);
			if (tabBar is null || tabBar.Items is null)
			{
				return;
			}

			var barTextColor = view.BarTextColor;
			var isDefaultColor = barTextColor is null;

			if (isDefaultColor && !view._barTextColorWasSet)
			{
				return;
			}

			if (!view._defaultBarTextColorSet)
			{
				view._defaultBarTextColor = tabBar.TintColor;
				view._defaultBarTextColorSet = true;
			}

			if (!isDefaultColor)
			{
				view._barTextColorWasSet = true;
			}

			UIColor tabBarTextColor;

			if (isDefaultColor)
			{
				tabBarTextColor = view._defaultBarTextColor;
			}
			else
			{
				tabBarTextColor = barTextColor.ToPlatform();
			}

			foreach (UITabBarItem item in tabBar.Items)
			{
				item.SetTitleTextAttributes(new UIStringAttributes() { ForegroundColor = tabBarTextColor }, UIControlState.Normal);
				item.SetTitleTextAttributes(new UIStringAttributes() { ForegroundColor = tabBarTextColor }, UIControlState.Selected);
				item.SetTitleTextAttributes(new UIStringAttributes() { ForegroundColor = tabBarTextColor }, UIControlState.Disabled);
			}

			// Set TintColor for selected icon
			if (OperatingSystem.IsIOSVersionAtLeast(15) || OperatingSystem.IsMacCatalystVersionAtLeast(15) || OperatingSystem.IsTvOSVersionAtLeast(15))
			{
				view.UpdateiOS15TabBarAppearance(tabBar);
			}
			else
			{
				tabBar.TintColor = isDefaultColor ? view._defaultBarTextColor : barTextColor.ToPlatform();
			}
		}

		internal static void MapUnselectedTabColor(ITabbedViewHandler handler, TabbedPage view)
		{
			var tabBar = GetTabBar(handler);
			if (tabBar is null || tabBar.Items is null)
			{
				return;
			}

			if (OperatingSystem.IsIOSVersionAtLeast(15) || OperatingSystem.IsMacCatalystVersionAtLeast(15) || OperatingSystem.IsTvOSVersionAtLeast(15))
			{
				view.UpdateiOS15TabBarAppearance(tabBar);
			}
			else
			{
				if (view.IsSet(UnselectedTabColorProperty) && view.UnselectedTabColor is not null)
				{
					tabBar.UnselectedItemTintColor = view.UnselectedTabColor.ToPlatform();
				}
				else
				{
					tabBar.UnselectedItemTintColor = UITabBar.Appearance.TintColor;
				}
			}
		}

		internal static void MapSelectedTabColor(ITabbedViewHandler handler, TabbedPage view)
		{
			var tabBar = GetTabBar(handler);

			if (tabBar is null || tabBar.Items is null)
			{
				return;
			}

			if (view.IsSet(SelectedTabColorProperty) && view.SelectedTabColor is not null)
			{
				tabBar.TintColor = view.SelectedTabColor.ToPlatform();
			}
			else
			{
				tabBar.TintColor = UITabBar.Appearance.TintColor;
			}

			if (OperatingSystem.IsIOSVersionAtLeast(15) || OperatingSystem.IsMacCatalystVersionAtLeast(15) || OperatingSystem.IsTvOSVersionAtLeast(15))
			{
				view.UpdateiOS15TabBarAppearance(tabBar);
			}
		}

		internal static void MapItemsSource(ITabbedViewHandler handler, TabbedPage view)
		{
			var manager = GetManager(handler);

			if (manager is null)
			{
				view._pendingPagesChangedArgs = null;
				return;
			}

			var mauiContext = handler.MauiContext;
			if (mauiContext is null)
			{
				view._pendingPagesChangedArgs = null;
				return;
			}

			// Consume the pending args (if any)
			var args = view._pendingPagesChangedArgs;
			view._pendingPagesChangedArgs = null;

			// Try incremental update for simple Add/Remove
			if (args is not null && view._previousPages is not null)
			{
				switch (args.Action)
				{
					case NotifyCollectionChangedAction.Add when args.NewItems is not null:
						HandleIncrementalAdd(handler, view, manager, mauiContext, args);
						return;

					case NotifyCollectionChangedAction.Remove when args.OldItems is not null:
						HandleIncrementalRemove(handler, view, manager, args);
						return;
				}
			}

			// No pending args + pages already set up = Title/Icon change only.
			// Refresh tab bar items without full rebuild (matches renderer's UpdateTabBarItem approach).
			if (args is null && view._previousPages is not null)
			{
				HandleTabBarItemRefresh(view, manager);
				return;
			}

			// Full rebuild for Reset, Replace, Move, or initial load
			HandleFullRebuild(handler, view, manager, mauiContext);
		}

		static void HandleIncrementalAdd(ITabbedViewHandler handler, TabbedPage view,
			TabBarControllerManager manager, IMauiContext mauiContext, NotifyCollectionChangedEventArgs args)
		{
			// Setup only the new pages
			foreach (var item in args.NewItems)
			{
				if (item is not Page page)
				{
					continue;
				}

				var pageHandler = (IPlatformViewHandler)page.ToHandler(mauiContext);
				view.SetTabBarItem(pageHandler, manager);
				view._previousPages?.Add(page);
			}

			// Rebuild the VC array from current children
			var list = new List<UIViewController>();
			foreach (var child in view.InternalChildren)
			{
				if (child is Page p)
				{
					var vc = view.GetOrCreateTabViewController(p);

					if (vc is not null)
					{
						list.Add(vc);
					}
				}
			}

			var controllersArray = list.ToArray();
			manager.ViewControllers = controllersArray;
			manager.UpdateTabBarVisibility();

			// Refresh Tags so UpdateChildrenOrderIndex maps to correct pages
			RefreshTabBarItemTags(view);

			// Restore SelectedViewController from CurrentPage (UIKit can reset selection on VC reassignment)
			UIViewController controller = null;
			if (view.CurrentPage is Page currentPage)
			{
				controller = view.GetViewController(currentPage);
			}
			if (controller is not null && controller != manager.SelectedViewController
				&& Array.IndexOf(controllersArray, controller) >= 0)
			{
				manager.SelectedViewController = controller;
			}

			// Re-apply appearance for new items
			MapBarBackgroundColor(handler, view);
			MapBarTextColor(handler, view);
			MapSelectedTabColor(handler, view);
			MapUnselectedTabColor(handler, view);
		}

		static void HandleIncrementalRemove(ITabbedViewHandler handler, TabbedPage view,
			TabBarControllerManager manager, NotifyCollectionChangedEventArgs args)
		{
			// Teardown only the removed pages
			foreach (var item in args.OldItems)
			{
				if (item is not Page page)
				{
					continue;
				}

				view._previousPages?.Remove(page);
				view._tabBarItemGeneration?.Remove(page);
				view.ReleaseTabViewController(page);
				page.Handler?.DisconnectHandler();
			}

			// Rebuild the VC array from current children
			var list = new List<UIViewController>();
			foreach (var child in view.InternalChildren)
			{
				if (child is Page p)
				{
					var vc = view.GetOrCreateTabViewController(p);

					if (vc is not null)
					{
						list.Add(vc);
					}
				}
			}

			var controllersArray = list.ToArray();
			manager.ViewControllers = controllersArray;
			manager.UpdateTabBarVisibility();

			// Refresh Tags so UpdateChildrenOrderIndex maps to correct pages
			RefreshTabBarItemTags(view);

			// Ensure selected VC is still valid
			UIViewController controller = null;
			if (view.CurrentPage is Page currentPage)
			{
				controller = view.GetViewController(currentPage);
			}
			if (controller is not null && controller != manager.SelectedViewController
				&& Array.IndexOf(controllersArray, controller) >= 0)
			{
				manager.SelectedViewController = controller;
			}

			MapBarBackgroundColor(handler, view);
			MapBarTextColor(handler, view);
			MapSelectedTabColor(handler, view);
			MapUnselectedTabColor(handler, view);
		}

		static void HandleFullRebuild(ITabbedViewHandler handler, TabbedPage view,
			TabBarControllerManager manager, IMauiContext mauiContext)
		{
			var currentPages = new HashSet<Page>();
			var list = new List<UIViewController>();
			var pages = view.InternalChildren;
			for (var i = 0; i < pages.Count; i++)
			{
				var child = pages[i];

				if (child is not Page page)
				{
					continue;
				}

				currentPages.Add(page);
				var pageHandler = (IPlatformViewHandler)page.ToHandler(mauiContext);
				view.SetTabBarItem(pageHandler, manager);

				var vc = view.GetOrCreateTabViewController(page);

				if (vc is not null)
				{
					list.Add(vc);
				}
			}

			// Disconnect handlers for pages that were removed since last rebuild
			if (view._previousPages is not null)
			{
				foreach (var oldPage in view._previousPages)
				{
					if (!currentPages.Contains(oldPage))
					{
						view._tabBarItemGeneration?.Remove(oldPage);
						view.ReleaseTabViewController(oldPage);
						oldPage.Handler?.DisconnectHandler();
					}
				}
			}

			view._previousPages = currentPages;

			var controllersArray = list.ToArray();
			manager.ViewControllers = controllersArray;

			manager.UpdateTabBarVisibility();

			UIViewController controller = null;

			if (view.CurrentPage is Page currentPage)
			{
				controller = view.GetViewController(currentPage);
			}
			if (controller is not null && controller != manager.SelectedViewController
				&& Array.IndexOf(controllersArray, controller) >= 0)
			{
				manager.SelectedViewController = controller;
			}

			MapBarBackgroundColor(handler, view);
			MapBarTextColor(handler, view);
			MapSelectedTabColor(handler, view);
			MapUnselectedTabColor(handler, view);
		}

		static void HandleTabBarItemRefresh(TabbedPage view, TabBarControllerManager manager)
		{
			// If a specific page changed, update only that page's tab bar item
			var changedPage = view._pendingPropertyChangedPage;
			if (changedPage is not null && changedPage.Handler is IPlatformViewHandler changedHandler)
			{
				if (view._pendingPropertyChangedPropertyName == BadgeTextProperty.PropertyName ||
					view._pendingPropertyChangedPropertyName == BadgeColorProperty.PropertyName ||
					view._pendingPropertyChangedPropertyName == BadgeTextColorProperty.PropertyName)
				{
					UpdateTabBarItemBadge(
						changedHandler.ViewController?.TabBarItem,
						changedPage,
						view._pendingPropertyChangedPropertyName);
					return;
				}

				view.SetTabBarItem(changedHandler, manager);
				return;
			}

			// Fallback: update all tab bar items (e.g. trait collection change)
			foreach (var child in view.InternalChildren)
			{
				if (child is Page page && page.Handler is IPlatformViewHandler pageHandler)
				{
					view.SetTabBarItem(pageHandler, manager);
				}
			}
		}

		internal static void MapItemTemplate(ITabbedViewHandler handler, TabbedPage view)
		{
			// ItemTemplate changes trigger a full rebuild via MapItemsSource
			MapItemsSource(handler, view);
		}

		internal static void MapSelectedItem(ITabbedViewHandler handler, TabbedPage view)
		{
			// SelectedItem is synced via CurrentPage
			MapCurrentPage(handler, view);
		}

		internal static void MapCurrentPage(ITabbedViewHandler handler, TabbedPage view)
		{
			var manager = GetManager(handler);
			if (manager is null)
			{
				return;
			}

			// Determine sync direction using the handler's flag.
			// When a native tab tap fires OnTabSelected, NativeSelectionInProgress is true
			// and we sync native→virtual. When CurrentPage is set programmatically,
			// the flag is false and we sync virtual→native.
			bool isNativeSelection = handler is TabbedViewHandler tvh && tvh.NativeSelectionInProgress;

			if (isNativeSelection)
			{
				// Native → virtual: user tapped a tab, update CurrentPage to match
				var nativeIndex = (int)manager.SelectedIndex;
				var count = view.InternalChildren.Count;

				if (nativeIndex >= 0 && nativeIndex < count)
				{
					var nativeCurrentPage = view.GetPageByIndex(nativeIndex);

					if (nativeCurrentPage is not null && nativeCurrentPage != view.CurrentPage)
					{
						view.CurrentPage = nativeCurrentPage;
					}
				}
			}
			else
			{
				// Virtual → native: CurrentPage set programmatically, update SelectedViewController
				var current = view.CurrentPage;
				if (current is null)
				{
					return;
				}

				// Don't set SelectedViewController if CurrentPage is no longer in Children
				if (view.Children.IndexOf(current) < 0)
				{
					return;
				}

				var controller = view.GetViewController(current);
				if (controller is null)
				{
					return;
				}

				// Verify the controller is in ViewControllers before setting
				var viewControllers = manager.ViewControllers;
				if (viewControllers is null || Array.IndexOf(viewControllers, controller) < 0)
				{
					return;
				}

				// Update status bar / home indicator for the new current page
				var tabBarController = manager.TabBarController;
				tabBarController?.SetNeedsUpdateOfHomeIndicatorAutoHidden();
				tabBarController?.SetNeedsStatusBarAppearanceUpdate();

				if (!view.IsNativeTabSelected(tabBarController, controller))
				{
					manager.SelectedViewController = controller;
				}
			}
		}

		internal static void MapPrefersHomeIndicatorAutoHiddenProperty(ITabbedViewHandler handler, TabbedPage view)
		{
			var manager = GetManager(handler);
			if (manager is null)
			{
				return;
			}

			manager.TabBarController?.SetNeedsUpdateOfHomeIndicatorAutoHidden();
		}

		internal static void MapPrefersPrefersStatusBarHiddenProperty(ITabbedViewHandler handler, TabbedPage view)
		{
			var manager = GetManager(handler);
			if (manager is null)
			{
				return;
			}

			// Propagate status bar hidden preference to all child pages (matching renderer)
			var viewControllers = manager.ViewControllers;

			if (viewControllers is not null)
			{
				for (var i = 0; i < viewControllers.Length; i++)
				{
					view.GetPageByIndex(i).OnThisPlatform().SetPrefersStatusBarHidden(
						view.OnThisPlatform().PrefersStatusBarHidden());
				}
			}

			// Propagate preferred status bar update animation to current page
			PageUIStatusBarAnimation animation = view.OnThisPlatform().PreferredStatusBarUpdateAnimation();
			view.CurrentPage?.OnThisPlatform().SetPreferredStatusBarUpdateAnimation(animation);

			manager.TabBarController?.SetNeedsStatusBarAppearanceUpdate();
		}

		internal static void MapPreferredStatusBarUpdateAnimation(ITabbedViewHandler handler, TabbedPage view)
		{
			var manager = GetManager(handler);
			if (manager is null)
				return;

			PageUIStatusBarAnimation animation = view.OnThisPlatform().PreferredStatusBarUpdateAnimation();
			view.CurrentPage?.OnThisPlatform().SetPreferredStatusBarUpdateAnimation(animation);
			manager.TabBarController?.SetNeedsStatusBarAppearanceUpdate();
		}

		internal static void MapTranslucencyMode(ITabbedViewHandler handler, TabbedPage view)
		{
			var tabBar = GetTabBar(handler);

			if (tabBar is null)
			{
				return;
			}

			view._defaultBarTranslucent = view._defaultBarTranslucent ?? tabBar.Translucent;
			switch (TabbedPageConfiguration.GetTranslucencyMode(view))
			{
				case TranslucencyMode.Translucent:
					tabBar.Translucent = true;
					return;
				case TranslucencyMode.Opaque:
					tabBar.Translucent = false;
					return;
				default:
					tabBar.Translucent = view._defaultBarTranslucent.GetValueOrDefault();
					return;
			}
		}

		// Tab bar item creation — ported from TabbedRenderer.SetTabBarItem
		async void SetTabBarItem(IPlatformViewHandler renderer, TabBarControllerManager manager)
		{
			var page = renderer.VirtualView as Page;

			if (page is null)
			{
				return;
			}

			// Increment generation to invalidate any in-flight icon loads for this page
			_tabBarItemGeneration ??= new Dictionary<Page, int>();
			_tabBarItemGeneration.TryGetValue(page, out var previousGen);
			var currentGen = previousGen + 1;
			_tabBarItemGeneration[page] = currentGen;

			var icons = await GetIcon(page);

			// Post-await guard: page or TabbedPage handler may have been removed during icon load
			if (page.Handler is null || renderer.ViewController is null || Children.IndexOf(page) < 0
				|| Handler is not TabbedViewHandler tvh || tvh.Manager is not TabBarControllerManager currentManager
				|| currentManager != manager)
			{
				icons?.Item1?.Dispose();
				icons?.Item2?.Dispose();
				return;
			}

			// Stale icon guard: a newer SetTabBarItem call superseded this one
			if (_tabBarItemGeneration.TryGetValue(page, out var latestGen) && latestGen != currentGen)
			{
				icons?.Item1?.Dispose();
				icons?.Item2?.Dispose();
				return;
			}

			var resizedImage = TabbedViewExtensions.AutoResizeTabBarImage(currentManager.TraitCollection, icons?.Item1);
			var resizedSelectedImage = TabbedViewExtensions.AutoResizeTabBarImage(currentManager.TraitCollection, icons?.Item2);

			renderer.ViewController.TabBarItem = new UITabBarItem(page.Title, resizedImage, resizedSelectedImage)
			{
				Tag = Children.IndexOf(page),
				AccessibilityIdentifier = page.AutomationId
			};
			UpdateTabBarItemBadge(renderer.ViewController.TabBarItem, page);
			SyncTabBarItem(page);

			resizedImage?.Dispose();
			resizedSelectedImage?.Dispose();
			icons?.Item1?.Dispose();
			icons?.Item2?.Dispose();
		}

		static void UpdateTabBarItemBadge(UITabBarItem tabBarItem, Page page, string propertyName = null)
		{
			if (tabBarItem is null)
			{
				return;
			}

			tabBarItem.BadgeValue = GetBadgeText(page);

			if (page.IsSet(BadgeColorProperty) || propertyName == BadgeColorProperty.PropertyName)
			{
				tabBarItem.BadgeColor = GetBadgeColor(page)?.ToPlatform();
			}

			if (page.IsSet(BadgeTextColorProperty) || propertyName == BadgeTextColorProperty.PropertyName)
			{
				var badgeTextColor = GetBadgeTextColor(page);
				var attributes = badgeTextColor is null
					? null
					: new UIStringAttributes { ForegroundColor = badgeTextColor.ToPlatform() };
				tabBarItem.SetBadgeTextAttributes(attributes, UIControlState.Normal);
				tabBarItem.SetBadgeTextAttributes(attributes, UIControlState.Selected);
				tabBarItem.SetBadgeTextAttributes(attributes, UIControlState.Disabled);
				tabBarItem.SetBadgeTextAttributes(attributes, UIControlState.Focused);
			}
		}

		Task<Tuple<UIImage, UIImage>> GetIcon(Page page)
		{
			var source = new TaskCompletionSource<Tuple<UIImage, UIImage>>();

			var mauiContext = Handler?.MauiContext;
			if (mauiContext is null || page.IconImageSource is null)
			{
				source.SetResult(null);
				return source.Task;
			}

			try
			{
				page.IconImageSource.LoadImage(mauiContext, result =>
				{
					if (result?.Value is null)
					{
						source.TrySetResult(null);
					}
					else
					{
						source.TrySetResult(Tuple.Create(result.Value, (UIImage)null));
					}
				});
			}
			catch
			{
				source.TrySetResult(null);
			}

			return source.Task;
		}

		[System.Runtime.Versioning.SupportedOSPlatform("ios15.0")]
		[System.Runtime.Versioning.SupportedOSPlatform("maccatalyst15.0")]
		[System.Runtime.Versioning.SupportedOSPlatform("tvos15.0")]
		void UpdateiOS15TabBarAppearance(UITabBar tabBar)
		{
			if (_tabBarAppearance is null)
				_defaultViewBackgroundColor = tabBar.BackgroundColor;

			var useBrush = !Brush.IsNullOrEmpty(BarBackground) &&
				BarBackground is SolidColorBrush or LinearGradientBrush or RadialGradientBrush;
			tabBar.UpdateiOS15TabBarAppearance(
				ref _tabBarAppearance,
				_defaultBarColor,
				_defaultBarTextColor,
				IsSet(SelectedTabColorProperty) ? SelectedTabColor : null,
				IsSet(UnselectedTabColorProperty) ? UnselectedTabColor : null,
				useBrush ? BarBackground : IsSet(BarBackgroundColorProperty) ? BarBackgroundColor?.AsPaint() : null,
				IsSet(BarTextColorProperty) ? BarTextColor : null,
				IsSet(BarTextColorProperty) ? BarTextColor : null,
				useBackgroundColorForSolidPaint: useBrush,
				defaultViewBackgroundColor: _defaultViewBackgroundColor);
		}

		void UpdateChildrenOrderIndex(UIViewController[] viewControllers)
		{
			for (var i = 0; i < viewControllers.Length; i++)
			{
				var tabBarItem = viewControllers[i]?.TabBarItem;

				if (tabBarItem is null)
				{
					continue;
				}

				var originalIndex = (int)tabBarItem.Tag;

				if (originalIndex < 0 || originalIndex >= InternalChildren.Count)
				{
					continue;
				}

				var page = InternalChildren[originalIndex] as Page;

				if (page is not null)
				{
					SetIndex(page, i);
				}
			}
		}

		static void RefreshTabBarItemTags(TabbedPage view)
		{
			foreach (var child in view.InternalChildren)
			{
				if (child is Page page && page.Handler is IPlatformViewHandler pvh
					&& pvh.ViewController?.TabBarItem is UITabBarItem tabBarItem)
				{
					tabBarItem.Tag = view.Children.IndexOf(page);
				}
			}
		}

		internal bool IsNativeTabSelected(UITabBarController tabBar, UIViewController controller)
		{
			var selected = tabBar.SelectedViewController;
			if (selected == controller)
				return true;

			return IsMoreTabShowing(controller, selected, tabBar.MoreNavigationController, _selectingMoreTab);
		}

		internal static bool IsMoreTabShowing(UIViewController controller, UIViewController selected,
			UINavigationController more, (UIViewController Tab, UIViewController Top) selection)
		{
			if (more is null || selected != more)
				return false;

			var top = more.TopViewController;
			// UIKit can display a navigation child in More instead of its tab controller.
			return top == controller || (selection.Tab == controller && selection.Top == top);
		}

		void IPageViewControllerAppearanceObserver.OnPageViewControllerAppeared(IElement page, UIViewController controller)
		{
			if (page is Page tab && GetViewController(tab) == controller)
				SyncMoreSelection(tab, controller);
		}

		internal static void OnNavigationChildAppeared(Page child, UIViewController controller)
		{
			if (child?.RealParent is NavigationPage navigationPage && navigationPage.RealParent is TabbedPage tabbedPage)
				tabbedPage.SyncMoreSelection(navigationPage, controller);
		}

		void SyncMoreSelection(Page tab, UIViewController appeared)
		{
			if (CurrentPage == tab || !Children.Contains(tab) ||
				Handler is not IPlatformViewHandler { ViewController: UITabBarController tabBar } ||
				GetViewController(tab) is not UIViewController tabController)
				return;

			var more = tabBar.MoreNavigationController;
			var selected = tabBar.SelectedViewController;
			var top = more.TopViewController;
			// UIKit can select the tab's controller while displaying a descendant from its ordinary
			// container in More.
			if ((selected != more && selected != tabController) ||
				(top != appeared && !(top == tabController &&
					(tabController is TabNavigationContainer && IsDescendantOf(appeared, tabController) ||
						tabController is UINavigationController stack && stack.TopViewController == appeared))))
				return;

			var previousSelection = _selectingMoreTab;
			_selectingMoreTab = (tabController, top);
			try
			{
				CurrentPage = tab;
			}
			finally
			{
				_selectingMoreTab = previousSelection;
			}
		}

		static bool IsDescendantOf(UIViewController controller, UIViewController ancestor)
		{
			for (var parent = controller?.ParentViewController; parent is not null; parent = parent.ParentViewController)
			{
				if (parent == ancestor)
					return true;
			}

			return false;
		}

		sealed class TabNavigationContainer : UIViewController
		{
			readonly WeakReference<Page> _page;
			readonly WeakReference<UINavigationController> _navigationController;

			internal TabNavigationContainer(Page page, UINavigationController navigationController)
			{
				_page = new WeakReference<Page>(page);
				_navigationController = new(navigationController);
				TabBarItem = navigationController.TabBarItem;
				AddChildViewController(navigationController);
				View.AddSubview(navigationController.View);
				navigationController.DidMoveToParentViewController(this);
			}

			internal UINavigationController ContainedNavigationController
				=> _navigationController.TryGetTarget(out var controller) ? controller : null;

			public override void ViewDidLayoutSubviews()
			{
				base.ViewDidLayoutSubviews();
				if (ContainedNavigationController?.View is UIView childView)
					childView.Frame = View.Bounds;
			}

			public override void ViewDidAppear(bool animated)
			{
				base.ViewDidAppear(animated);

				if (_page.TryGetTarget(out var page) &&
					page.Parent is IPageViewControllerAppearanceObserver observer)
				{
					observer.OnPageViewControllerAppeared(page, this);
				}
			}

			public override UIViewController ChildViewControllerForStatusBarHidden()
				=> ContainedNavigationController;

#if !MACCATALYST
			public override UIViewController ChildViewControllerForStatusBarStyle()
				=> ContainedNavigationController;
#endif

			public override UIViewController ChildViewControllerForHomeIndicatorAutoHidden
				=> ContainedNavigationController;

			public override UIInterfaceOrientationMask GetSupportedInterfaceOrientations()
				=> ContainedNavigationController?.GetSupportedInterfaceOrientations()
					?? base.GetSupportedInterfaceOrientations();

			public override UIInterfaceOrientation PreferredInterfaceOrientationForPresentation()
				=> ContainedNavigationController?.PreferredInterfaceOrientationForPresentation()
					?? base.PreferredInterfaceOrientationForPresentation();

#pragma warning disable CA1422 // Forward the deprecated UIKit rotation query just like the contained controller.
			public override bool ShouldAutorotate()
				=> ContainedNavigationController?.ShouldAutorotate() ?? base.ShouldAutorotate();
#pragma warning restore CA1422

			internal void Detach()
			{
				var controller = ContainedNavigationController;
				if (controller?.ParentViewController != this)
					return;

				controller.WillMoveToParentViewController(null);
				controller.View.RemoveFromSuperview();
				controller.RemoveFromParentViewController();
			}
		}
	}
}
