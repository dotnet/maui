#nullable enable // https://github.com/dotnet/maui/issues/27162
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;
using System.Windows.Input;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.Controls.Diagnostics;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Graphics.Platform;
using UIKit;
using static Microsoft.Maui.Controls.Compatibility.Platform.iOS.AccessibilityExtensions;
using static Microsoft.Maui.Controls.Compatibility.Platform.iOS.ToolbarItemExtensions;

namespace Microsoft.Maui.Controls.Platform.Compatibility
{
	public class ShellPageRendererTracker : IShellPageRendererTracker, IFlyoutBehaviorObserver
	{
		#region IShellPageRendererTracker

		public bool IsRootPage { get; set; }

#nullable disable
		public UIViewController ViewController
		{
			get
			{
				if (_rendererRef is null)
				{
					return null;
				}

				_rendererRef.TryGetTarget(out var target);
				return target;
			}
			set
			{
				if (value is null)
				{
					_rendererRef = null;
					return;
				}

				_rendererRef = new WeakReference<UIViewController>(value);
				OnRendererSet();
			}
		}

		public Page Page
		{
			get { return _page; }
			set
			{
				if (_page == value)
				{
					return;
				}

				var oldPage = _page;
				_page = value;

				OnPageSet(oldPage, _page);
			}
		}
#nullable restore

		#endregion IShellPageRendererTracker

		IShellContext? _context;
		bool _disposed;
		FlyoutBehavior _flyoutBehavior;
		WeakReference<UIViewController>? _rendererRef;
		IShellSearchResultsRenderer? _resultsRenderer;
		UISearchController? _searchController;
		SearchHandler? _searchHandler;
		Page? _page;
		NSCache _nSCache;
		IShellSearchHandlerAppearanceTracker? _searchHandlerAppearanceTracker;
		IFontManager _fontManager;

		// Installed by the SearchHandler constructor so apps without Shell search can trim the search UI.
		internal static Func<UISearchBar, SearchHandler, IFontManager, IShellSearchHandlerAppearanceTracker>? SearchHandlerAppearanceTrackerFactory { get; set; }

		bool _isVisiblePage;
		NSObject? _keyboardWillHideObserver;
		bool _pendingKeyboardNavigation;
		readonly List<ToolbarItem> _trackedToolbarItems = [];
		bool _toolbarUpdatePending;
		readonly NativeElementRegistrationSet _nativeLeftToolbarRegistrations = new NativeElementRegistrationSet();
		readonly NativeElementRegistrationSet _nativeRightToolbarRegistrations = new NativeElementRegistrationSet();
		readonly NativeElementRegistrationSet _nativeSearchRegistrations = new NativeElementRegistrationSet();
		int _leftToolbarRegistrationGeneration;

		BackButtonBehavior? BackButtonBehavior { get; set; }
		UINavigationItem? NavigationItem { get; set; }
		IMauiContext? MauiContext => Page?.FindMauiContext() ?? _context?.Shell.FindMauiContext();

#nullable disable
		public ShellPageRendererTracker(IShellContext context)
#nullable restore
		{
			_context = context;
			_nSCache = new NSCache();
			_context.Shell.PropertyChanged += HandleShellPropertyChanged;

			_fontManager = context.Shell.RequireFontManager();

			_keyboardWillHideObserver = ObserveKeyboardWillHide(new WeakReference<ShellPageRendererTracker>(this));
		}

		public void OnFlyoutBehaviorChanged(FlyoutBehavior behavior)
		{
			_flyoutBehavior = behavior;
			UpdateToolbarItemsInternal();
		}

#nullable disable
		protected virtual void HandleShellPropertyChanged(object sender, PropertyChangedEventArgs e)
		{
#nullable restore
			if (e.Is(VisualElement.FlowDirectionProperty))
				UpdateFlowDirection();
			else if (e.Is(Shell.FlyoutIconProperty) || e.Is(Shell.ForegroundColorProperty))
			{
				UpdateLeftToolbarItems();
				UpdateRightBarButtonItemTintColors();
			}
		}

#nullable disable
		protected virtual void OnBackButtonBehaviorPropertyChanged(object sender, PropertyChangedEventArgs e)
		{
#nullable restore
			if (e.PropertyName == BackButtonBehavior.CommandParameterProperty.PropertyName)
				return;
			else if (e.PropertyName == BackButtonBehavior.IsEnabledProperty.PropertyName)
			{
				if (NavigationItem?.LeftBarButtonItem is not null && BackButtonBehavior is not null)
					NavigationItem.LeftBarButtonItem.Enabled = BackButtonBehavior.IsEnabled;

				return;
			}

			UpdateLeftToolbarItems();
		}

#nullable disable
		protected virtual void OnPagePropertyChanged(object sender, PropertyChangedEventArgs e)
		{
#nullable restore
			if (e.PropertyName == Shell.BackButtonBehaviorProperty.PropertyName)
			{
				SetBackButtonBehavior(Shell.GetEffectiveBackButtonBehavior(Page));
			}
			else if (e.PropertyName == Shell.SearchHandlerProperty.PropertyName)
			{
				SearchHandler = Shell.GetSearchHandler(Page);
			}
			else if (e.IsOneOf(Shell.TitleViewProperty, VisualElement.HeightProperty, VisualElement.WidthProperty))
			{
				UpdateTitleView();
			}
			else if (e.PropertyName == Page.TitleProperty.PropertyName)
			{
				UpdateTitle();
			}
			else if (e.PropertyName == Shell.TabBarIsVisibleProperty.PropertyName)
			{
				UpdateTabBarVisible();
			}
			else if (e.PropertyName == Shell.ForegroundColorProperty.PropertyName)
			{
				UpdateLeftToolbarItems();
				UpdateRightBarButtonItemTintColors();
			}
		}

		protected virtual void UpdateTabBarVisible()
		{
			if (ViewController is null || Page is null)
			{
				return;
			}

			var tabBarVisible = (Page.FindParentOfType<ShellItem>() as IShellItemController)?.ShowTabs ?? Shell.GetTabBarIsVisible(Page);
			// In iOS 18, the tab bar visibility is effectively managed by the TabBarHidden property in ShellItemRenderer.
			if (!(OperatingSystem.IsMacCatalystVersionAtLeast(18) || OperatingSystem.IsIOSVersionAtLeast(18)))
			{
				ViewController.HidesBottomBarWhenPushed = !tabBarVisible;
			}
		}

		void OnToolbarPropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			if (!ToolbarReady())
			{
				return;
			}

			if (e.PropertyName == Shell.TitleViewProperty.PropertyName)
			{
				UpdateTitleView();
			}
			else if (e.PropertyName == Page.TitleProperty.PropertyName)
			{
				UpdateTitle();
			}
		}

		protected virtual void UpdateTitle()
		{

			if (NavigationItem is null)
			{
				return;
			}

			if (ToolbarReady() && _context?.Shell?.Toolbar is not null)
			{
				NavigationItem.Title = _context.Shell.Toolbar.Title;
				return;
			}

			// Update back-stack pages so iOS back button/history menu reflects title changes
			NavigationItem.Title = Page?.Title;
		}


		bool ToolbarReady()
		{
			if (_context?.Shell?.Toolbar is ShellToolbar st)
			{
				return st.CurrentPage == Page;
			}

			return _isVisiblePage;
		}

		void UpdateShellToMyPage()
		{
			if (Page == null)
			{
				return;
			}

			SetBackButtonBehavior(Shell.GetEffectiveBackButtonBehavior(Page));
			SearchHandler = Shell.GetSearchHandler(Page);
			UpdateTitleView();
			UpdateTitle();
			UpdateTabBarVisible();
			UpdateToolbarItemsInternal();
		}

#nullable disable
		protected virtual void OnPageSet(Page oldPage, Page newPage)
#nullable restore
		{
			_leftToolbarRegistrationGeneration++;
			_nativeLeftToolbarRegistrations.Clear();
			_nativeRightToolbarRegistrations.Clear();
			_nativeSearchRegistrations.Clear();

			if (oldPage is not null)
			{
				CleanToolbarItems();

				// The _tracker.Page assignment now occurs before the navigation animation,
				// so oldPage.Disappearing is unsubscribed below before it fires — leaving
				// _isVisiblePage stuck as true. Calling SetDisappeared() here resets it so
				// SetAppeared() runs its full body for the incoming page. Skipped during
				// Dispose (newPage is null) since _context is already cleared and cleanup
				// is handled there. No-op in normal flows.
				if (newPage is not null)
					SetDisappeared();

				oldPage.Appearing -= PageAppearing;
				oldPage.Disappearing -= PageDisappearing;
				oldPage.PropertyChanged -= OnPagePropertyChanged;
				oldPage.Loaded -= OnPageLoaded;
				oldPage.ParentChanged -= OnPageParentChanged;
				((INotifyCollectionChanged)oldPage.ToolbarItems).CollectionChanged -= OnToolbarItemsChanged;
			}

			if (newPage is not null)
			{
				newPage.Appearing += PageAppearing;
				newPage.Disappearing += PageDisappearing;
				newPage.PropertyChanged += OnPagePropertyChanged;
				newPage.ParentChanged += OnPageParentChanged;

				if (!newPage.IsLoaded)
					newPage.Loaded += OnPageLoaded;

				((INotifyCollectionChanged)newPage.ToolbarItems).CollectionChanged += OnToolbarItemsChanged;
				CheckAppeared();

				if (oldPage == null)
				{
					(_context?.Shell as IShellController)?.AddFlyoutBehaviorObserver(this);
				}
			}
			else if (newPage == null && _context?.Shell is IShellController shellController)
			{
				shellController.RemoveFlyoutBehaviorObserver(this);
			}
		}

		protected virtual void OnRendererSet()
		{
			if (ViewController is null)
			{
				return;
			}

			NavigationItem = ViewController.NavigationItem;

			if (!(OperatingSystem.IsIOSVersionAtLeast(11) || OperatingSystem.IsTvOSVersionAtLeast(11)))
			{
				ViewController.AutomaticallyAdjustsScrollViewInsets = false;
			}
		}

		internal void UpdateTitleViewInternal()
		{
			UpdateTitleView();
		}

		protected virtual void UpdateTitleView()
		{
			if (!ToolbarReady() || NavigationItem is null)
			{
				return;
			}

			if ((OperatingSystem.IsIOSVersionAtLeast(26) || OperatingSystem.IsMacCatalystVersionAtLeast(26)) && ViewController?.NavigationController is null)
			{
				// If we are on iOS 26+ and the ViewController is not in a NavigationController yet,
				// we cannot set the TitleView yet as it would not layout correctly.
				return;
			}

			var titleView = _context?.Shell?.Toolbar?.TitleView as View;

			if (NavigationItem.TitleView is TitleViewContainer tvc &&
				tvc.View == titleView)
			{
				// The MauiContext/handler/other may have changed on the `View`
				// This tells the title view container to make sure
				// the currently added platformview is still valid and doesn't need
				// to be recreated
				tvc.UpdatePlatformView();
				return;
			}

			if (titleView is null)
			{
				var view = NavigationItem.TitleView;
				NavigationItem.TitleView = null;

				if (view is UIContainerView uIContainerView)
					uIContainerView.Disconnect();
				else
					view?.Dispose();
			}
			else
			{
				if (titleView.Parent != null)
				{
					var view = CreateTitleViewContainer(titleView);
					NavigationItem.TitleView = view;
				}
				else
				{
					titleView.ParentSet += OnTitleViewParentSet;
				}
			}
		}

		/// <summary>
		/// Creates a TitleViewContainer with the appropriate configuration for the current iOS version.
		/// For iOS 26+, uses autoresizing masks and sets frame from navigation bar to prevent layout issues.
		/// </summary>
		TitleViewContainer CreateTitleViewContainer(View titleView)
		{
			// iOS 26+ requires autoresizing masks and explicit frame sizing to prevent TitleView from covering content
			if (OperatingSystem.IsIOSVersionAtLeast(26) || OperatingSystem.IsMacCatalystVersionAtLeast(26))
			{
				var navigationBarFrame = ViewController?.NavigationController?.NavigationBar.Frame;
				if (navigationBarFrame.HasValue)
				{
					return new TitleViewContainer(titleView, navigationBarFrame.Value);
				}
				// Fallback: If navigation bar frame isn't available, use standard constructor
				// The view will still use autoresizing masks (configured in constructor)
			}

			return new TitleViewContainer(titleView);
		}

		/// <summary>
		/// Re-applies the navigation bar frame to the current TitleView container.
		/// On iOS 26+ the TitleView container uses autoresizing masks with an explicitly set frame
		/// (see <see cref="CreateTitleViewContainer"/>), so the frame is not automatically recomputed
		/// when the navigation bar resizes during rotation or window size changes. This explicitly
		/// resizes the container to match the navigation bar's new dimensions.
		/// </summary>
		internal void UpdateTitleViewFrameForOrientation()
		{
			if (NavigationItem?.TitleView is not TitleViewContainer titleViewContainer)
			{
				return;
			}

			var navigationBarFrame = ViewController?.NavigationController?.NavigationBar.Frame;
			if (navigationBarFrame.HasValue)
			{
				titleViewContainer.Frame = new CGRect(0, 0, navigationBarFrame.Value.Width, navigationBarFrame.Value.Height);
				titleViewContainer.Height = navigationBarFrame.Value.Height;
				titleViewContainer.LayoutIfNeeded();
			}
		}

		void OnTitleViewParentSet(object? sender, EventArgs e)
		{
			if (sender is Element element)
			{
				element.ParentSet -= OnTitleViewParentSet;
			}

			UpdateTitleView();
		}

		internal void UpdateToolbarItemsInternal(bool updateWhenLoaded = true)
		{
			if (Page is null)
			{
				return;
			}

			if (updateWhenLoaded && Page.IsLoaded || !updateWhenLoaded)
			{
				UpdateToolbarItems();
			}
		}

		protected virtual void UpdateToolbarItems()
		{
			if (NavigationItem is null || Page is null)
			{
				return;
			}

			CleanToolbarItems();
			_nativeRightToolbarRegistrations.Clear();
			if (NavigationItem.RightBarButtonItems != null)
			{
				for (var i = 0; i < NavigationItem.RightBarButtonItems.Length; i++)
					NavigationItem.RightBarButtonItems[i].Dispose();
			}

			var shellToolbarItems = _context?.Shell?.ToolbarItems;
			List<UIBarButtonItem>? primaries = null;
			List<(ToolbarItem Item, UIMenuElement Action)>? secondaries = null;

			if (Page.ToolbarItems.Count > 0) // Display toolbar items defined on the current page
			{
				foreach (var item in System.Linq.Enumerable.OrderBy(Page.ToolbarItems, x => x.Priority))
				{
					TrackToolbarItem(item);
					if (!item.IsVisible)
						continue;

					if (item.Order == ToolbarItemOrder.Secondary)
					{
						var secondaryItem = item.ToSecondarySubToolbarItem().PlatformAction;
						(secondaries ??= []).Add((item, secondaryItem));
						_nativeRightToolbarRegistrations.Register(
							item,
							secondaryItem,
							NativeElementRoles.ToolbarOverflow,
							NativeElementDiscriminators.LogicalModel);
					}
					else
					{
						var primaryItem = item.ToUIBarButtonItem();
						(primaries ??= []).Add(primaryItem);
						_nativeRightToolbarRegistrations.Register(
							item,
							primaryItem,
							NativeElementRoles.ToolbarItem,
							NativeElementDiscriminators.LogicalModel);
					}
				}
			}
			else if (shellToolbarItems != null && shellToolbarItems.Count > 0) // If the page has no toolbar items use the ones defined for the shell
			{
				foreach (var item in System.Linq.Enumerable.OrderBy(shellToolbarItems, x => x.Priority))
				{
					TrackToolbarItem(item);
					if (!item.IsVisible)
						continue;

					if (item.Order == ToolbarItemOrder.Secondary)
					{
						var secondaryItem = item.ToSecondarySubToolbarItem().PlatformAction;
						(secondaries ??= []).Add((item, secondaryItem));
						_nativeRightToolbarRegistrations.Register(
							item,
							secondaryItem,
							NativeElementRoles.ToolbarOverflow,
							NativeElementDiscriminators.LogicalModel);
					}
					else
					{
						var primaryItem = item.ToUIBarButtonItem();
						(primaries ??= []).Add(primaryItem);
						_nativeRightToolbarRegistrations.Register(
							item,
							primaryItem,
							NativeElementRoles.ToolbarItem,
							NativeElementDiscriminators.LogicalModel);
					}
				}
			}

			if (primaries is not null && primaries.Count > 0)
			{
				primaries.Reverse();
			}

			// UIBarButtonItem(UIImage, UIMenu) is only available on iOS/MacCatalyst 14.0+.
			if (secondaries is not null && secondaries.Count > 0 &&
				(OperatingSystem.IsIOSVersionAtLeast(14) || OperatingSystem.IsMacCatalystVersionAtLeast(14)))
			{
				UIImage? secondaryIcon = null;
				if (ViewController?.ParentViewController is ShellSectionRenderer ssr)
				{
					secondaryIcon = ssr.GetSecondaryToolbarMenuButtonImage();
				}
				else
				{
					// Shouldn't happen, but just in case let's add a fallback to the default icon
					secondaryIcon = UIImage.GetSystemImage("ellipsis.circle");
				}

				var menu = CreateSecondaryMenu(secondaries);
				var menuControl = UIButton.FromType(UIButtonType.System);
				menuControl.SetImage(secondaryIcon, UIControlState.Normal);
				menuControl.Menu = menu;
				menuControl.ShowsMenuAsPrimaryAction = true;
				menuControl.AccessibilityIdentifier = "SecondaryToolbarMenuButton";
				menuControl.Frame = new CGRect(0, 0, 44, 44);
				var menuButton = new UIBarButtonItem(menuControl)
				{
					AccessibilityIdentifier = "SecondaryToolbarMenuButton"
				};

				// Since we are adding secondary items under a primary button,
				// make sure that primaries is initialized
				primaries ??= [];

				primaries.Insert(0, menuButton);
				_nativeRightToolbarRegistrations.Register(
					Page,
					menu,
					NativeElementRoles.ToolbarOverflow,
					NativeElementDiscriminators.LogicalModel);
				_nativeRightToolbarRegistrations.Register(
					Page,
					menuControl,
					NativeElementRoles.ToolbarOverflow,
					NativeElementDiscriminators.RealizedView);
			}

			NavigationItem.SetRightBarButtonItems(primaries is null ? Array.Empty<UIBarButtonItem>() : primaries.ToArray(), false);

			UpdateRightBarButtonItemTintColors();
			UpdateLeftToolbarItems();
		}

		void TrackToolbarItem(ToolbarItem item)
		{
			item.PropertyChanged += OnToolbarItemPropertyChanged;
			_trackedToolbarItems.Add(item);
		}

		void CleanToolbarItems()
		{
			foreach (var item in _trackedToolbarItems)
				item.PropertyChanged -= OnToolbarItemPropertyChanged;

			_trackedToolbarItems.Clear();
		}

		[UnconditionalSuppressMessage("Memory", "MEM0003", Justification = "ToolbarItem PropertyChanged subscriptions are removed before replacement and in Dispose.")]
		void OnToolbarItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName != ToolbarItem.IsVisibleProperty.PropertyName &&
				(sender is not ToolbarItem { IsVisible: true, Order: ToolbarItemOrder.Secondary } ||
					(e.PropertyName != MenuItem.IsEnabledProperty.PropertyName &&
					 e.PropertyName != MenuItem.TextProperty.PropertyName &&
					 e.PropertyName != MenuItem.IconImageSourceProperty.PropertyName &&
					 e.PropertyName != ToolbarItem.GroupProperty.PropertyName)))
			{
				return;
			}

			if (_toolbarUpdatePending)
				return;

			_toolbarUpdatePending = true;
			ApplicationModel.MainThread.BeginInvokeOnMainThread(() =>
			{
				_toolbarUpdatePending = false;
				if (!_disposed)
					UpdateToolbarItemsInternal();
			});
		}

		/// iOS 26+: LiquidGlass no longer inherits the foreground color from the navigation bar's TintColor.
		/// Explicitly set TintColor on each right bar button item to ensure the Shell.ForegroundColor is applied.
		void UpdateRightBarButtonItemTintColors()
		{
			if (!(OperatingSystem.IsIOSVersionAtLeast(26) || OperatingSystem.IsMacCatalystVersionAtLeast(26)))
			{
				return;
			}

			if (NavigationItem?.RightBarButtonItems is not { Length: > 0 } rightItems)
			{
				return;
			}

			var foregroundColor = _context?.Shell?.CurrentPage?.GetValue(Shell.ForegroundColorProperty) ??
								_context?.Shell?.GetValue(Shell.ForegroundColorProperty);

			var platformColor = foregroundColor is Graphics.Color shellForegroundColor
				? shellForegroundColor.ToPlatform()
				: null;

			foreach (var item in rightItems)
			{
				item.TintColor = platformColor;

				// A bar button item with a null tint draws in the label color, but a UIView with a null tint
				// inherits the navigation bar's tint. Give custom views (such as the secondary items' overflow
				// button) the label color in that case so they match the items next to them.
				if (item.CustomView is UIView customView)
					customView.TintColor = platformColor ?? UIColor.Label;
			}
		}

		void UpdateLeftToolbarItems()
		{
			var shell = _context?.Shell;
			var mauiContext = MauiContext;
			var trackedPage = Page;

			if (shell is null || NavigationItem is null || mauiContext is null || trackedPage is null)
			{
				return;
			}

			var registrationGeneration = ++_leftToolbarRegistrationGeneration;
			var trackedNavigationItem = NavigationItem;
			var trackedViewController = ViewController;
			var isRootPage = IsRootPage;
			var behavior = BackButtonBehavior;

			var image = behavior.GetPropertyIfSet<ImageSource?>(BackButtonBehavior.IconOverrideProperty, null);
			var enabled = behavior.GetPropertyIfSet(BackButtonBehavior.IsEnabledProperty, true);
			var text = behavior.GetPropertyIfSet<string?>(BackButtonBehavior.TextOverrideProperty, null);
			var command = behavior.GetPropertyIfSet<object?>(BackButtonBehavior.CommandProperty, null);
			var backButtonVisible = behavior.GetPropertyIfSet<bool>(BackButtonBehavior.IsVisibleProperty, true);

			if (String.IsNullOrWhiteSpace(text) && image == null)
			{
				//Add the FlyoutIcon only if the FlyoutBehavior is Flyout
				if (_flyoutBehavior == FlyoutBehavior.Flyout)
				{
					image = shell.FlyoutIcon;
				}
			}

			if (!IsRootPage)
			{
				NavigationItem.HidesBackButton = !backButtonVisible;
				image = backButtonVisible ? image : null;
			}

			image.LoadImage(mauiContext, result =>
			{
				if (_disposed ||
					trackedViewController is null ||
					registrationGeneration != _leftToolbarRegistrationGeneration ||
					!ReferenceEquals(Page, trackedPage) ||
					!ReferenceEquals(NavigationItem, trackedNavigationItem) ||
					!ReferenceEquals(ViewController, trackedViewController))
				{
					result?.Dispose();
					return;
				}

				_nativeLeftToolbarRegistrations.Clear();

				UIImage? icon = null;

				var foregroundColor = _context?.Shell.CurrentPage?.GetValue(Shell.ForegroundColorProperty) as Color ??
					_context?.Shell.GetValue(Shell.ForegroundColorProperty) as Color;

				if (image is not null)
				{
					icon = result?.Value;

					if (foregroundColor is null)
					{
						icon = icon?.ImageWithRenderingMode(UIImageRenderingMode.AlwaysOriginal);
					}

					var originalImageSize = icon?.Size ?? CGSize.Empty;

					// The largest height you can use for navigation bar icons in iOS.
					// Per Apple's Human Interface Guidelines, the navigation bar height is 44 points,
					// so using the full height ensures maximum visual clarity and maintains consistency
					// with iOS design standards. This allows icons to utilize the entire available
					// vertical space within the navigation bar container.
					var defaultIconHeight = 44f;
					var buffer = 0.1;
					// We only check height because the navigation bar constrains vertical space (44pt height),
					// but allows horizontal flexibility. Width can vary based on icon design and content,
					// while height must fit within the fixed navigation bar bounds to avoid clipping.

					// if the image is bigger than the default available size, resize it

					if (icon is not null && originalImageSize.Height - defaultIconHeight > buffer)
					{
						if (image is not FontImageSource fontImageSource || !fontImageSource.IsSet(FontImageSource.SizeProperty))
						{
							icon = icon.ResizeImageSource(originalImageSize.Width, defaultIconHeight, originalImageSize);
						}
					}
				}
				else if (String.IsNullOrWhiteSpace(text) && IsRootPage && _flyoutBehavior == FlyoutBehavior.Flyout)
				{
					icon = DrawHamburger();
				}

				if (icon != null)
				{
					NavigationItem.LeftBarButtonItem =
						new UIBarButtonItem(icon, UIBarButtonItemStyle.Plain, (s, e) => LeftBarButtonItemHandler(ViewController, IsRootPage)) { Enabled = enabled };

					// For iOS 26+, explicitly set the tint color on the bar button item
					// because the navigation bar's tint color is not automatically inherited
					if (OperatingSystem.IsIOSVersionAtLeast(26) || OperatingSystem.IsMacCatalystVersionAtLeast(26))
					{
						if (foregroundColor is not null)
						{
							NavigationItem.LeftBarButtonItem.TintColor = foregroundColor.ToPlatform();
						}
					}
				}
				else
				{
					NavigationItem.LeftBarButtonItem = null;
					UpdateBackButtonTitle();
				}

				if (NavigationItem.LeftBarButtonItem != null)
				{
					var customAccessibilityLabel = behavior.GetPropertyIfSet<string?>(BackButtonBehavior.AccessibilityLabelProperty, null);
					bool hasCustomLabel = !string.IsNullOrEmpty(customAccessibilityLabel);

					if (String.IsNullOrWhiteSpace(image?.AutomationId))
					{
						if (IsRootPage)
						{
							NavigationItem.LeftBarButtonItem.AccessibilityIdentifier = "OK";
							NavigationItem.LeftBarButtonItem.AccessibilityLabel = hasCustomLabel ? customAccessibilityLabel : "Menu";
						}
						else
						{
							NavigationItem.LeftBarButtonItem.AccessibilityIdentifier = "Back";
							if (hasCustomLabel)
							{
								NavigationItem.LeftBarButtonItem.AccessibilityLabel = customAccessibilityLabel;
							}
							else
							{
								NavigationItem.LeftBarButtonItem.AccessibilityLabel = null;
							}
						}
					}
					else
					{
						NavigationItem.LeftBarButtonItem.AccessibilityIdentifier = image.AutomationId;
						if (hasCustomLabel)
						{
							NavigationItem.LeftBarButtonItem.AccessibilityLabel = customAccessibilityLabel;
						}
					}

					if (image != null)
					{
#pragma warning disable CS0618 // Type or member is obsolete
						NavigationItem.LeftBarButtonItem.SetAccessibilityHint(image);
						if (!hasCustomLabel)
						{
							NavigationItem.LeftBarButtonItem.SetAccessibilityLabel(image);
						}
#pragma warning restore CS0618 // Type or member is obsolete
					}

					var isBackButton = !isRootPage || command is not null;
					_nativeLeftToolbarRegistrations.Register(
						isBackButton ? trackedPage : shell,
						NavigationItem.LeftBarButtonItem,
						isBackButton ? NativeElementRoles.BackButton : NativeElementRoles.ShellFlyoutToggle,
						NativeElementDiscriminators.LogicalModel);
				}
			});

			UpdateBackButtonTitle();
		}


		void UpdateBackButtonTitle()
		{
			if (ViewController is null)
			{
				return;
			}

			var behavior = BackButtonBehavior;
			var text = behavior.GetPropertyIfSet<string?>(BackButtonBehavior.TextOverrideProperty, null);
			var accessibilityLabel = behavior.GetPropertyIfSet<string?>(BackButtonBehavior.AccessibilityLabelProperty, null);

			var navController = ViewController?.NavigationController;

			if (navController != null)
			{
				var viewControllers = ViewController?.NavigationController?.ViewControllers;

				if (viewControllers is not null)
				{
					var count = viewControllers.Length;

					if (count > 1 && viewControllers[count - 1] == ViewController)
					{
						var previousNavItem = viewControllers[count - 2].NavigationItem;
						if (previousNavItem != null)
						{
							if (text is not null || !string.IsNullOrEmpty(accessibilityLabel))
							{
								var barButtonItem = (previousNavItem.BackBarButtonItem ??= new UIBarButtonItem());
								if (text is not null)
								{
									barButtonItem.Title = text;
								}
								else if (barButtonItem.Title is null)
								{
									// Preserve default back button title when only accessibility label is set
									barButtonItem.Title = previousNavItem.Title;
								}
								if (!string.IsNullOrEmpty(accessibilityLabel))
								{
									barButtonItem.AccessibilityLabel = accessibilityLabel;
								}
								else
								{
									barButtonItem.AccessibilityLabel = null;
								}
							}
							else if (previousNavItem.BackBarButtonItem != null)
							{
								previousNavItem.BackBarButtonItem.AccessibilityLabel = null;
								previousNavItem.BackBarButtonItem = null;
							}
						}
					}
				}
			}
		}

		void LeftBarButtonItemHandler(UIViewController controller, bool isRootPage)
		{
			var behavior = BackButtonBehavior;

			var command = behavior.GetPropertyIfSet<ICommand?>(BackButtonBehavior.CommandProperty, null);
			var commandParameter = behavior.GetPropertyIfSet<object?>(BackButtonBehavior.CommandParameterProperty, null);

			if (command is not null)
			{
				command.Execute(commandParameter);
			}
			else if (!isRootPage)
			{
				if (controller?.ParentViewController is ShellSectionRenderer ssr)
					ssr.SendPop();
				else if (controller?.ParentViewController is UINavigationController navigationController)
					navigationController.PopViewController(true);
			}
			else if (_flyoutBehavior == FlyoutBehavior.Flyout)
			{
				_context?.Shell?.SetValueFromRenderer(Shell.FlyoutIsPresentedProperty, BooleanBoxes.TrueBox);
			}
		}


		UIImage DrawHamburger()
		{
			const string hamburgerKey = "Hamburger";
			UIImage img = (UIImage)_nSCache.ObjectForKey((NSString)hamburgerKey);

			if (img is not null)
			{
				return img;
			}

			var rect = new CGRect(0, 0, 23f, 23f);

			var renderer = new UIGraphicsImageRenderer(rect.Size, new UIGraphicsImageRendererFormat()
			{
				Opaque = false,
				Scale = 0,
			});

			img = renderer.CreateImage((context) =>
			{
				context.CGContext.SaveState();
				UIColor.Blue.SetStroke();

				float size = 3f;
				float start = 4f;
				context.CGContext.SetLineWidth(size);

				for (int i = 0; i < 3; i++)
				{
					context.CGContext.MoveTo(1f, start + i * (size * 2));
					context.CGContext.AddLineToPoint(22f, start + i * (size * 2));
					context.CGContext.StrokePath();
				}

				context.CGContext.RestoreState();
			});

#pragma warning disable CS0618 // Type or member is obsolete
			_nSCache.SetObjectforKey(img, (NSString)hamburgerKey);
#pragma warning restore CS0618 // Type or member is obsolete
			return img;
		}

		void OnToolbarItemsChanged(object? sender, NotifyCollectionChangedEventArgs e)
		{
			UpdateToolbarItemsInternal();
		}

		void SetBackButtonBehavior(BackButtonBehavior value)
		{
			if (BackButtonBehavior == value)
				return;

			BackButtonBehavior?.PropertyChanged -= OnBackButtonBehaviorPropertyChanged;

			BackButtonBehavior = value;

			BackButtonBehavior?.PropertyChanged += OnBackButtonBehaviorPropertyChanged;

			UpdateToolbarItemsInternal();
		}

		void OnBackButtonCommandCanExecuteChanged(object sender, EventArgs e)
		{
			if (NavigationItem?.LeftBarButtonItem == null)
				return;

			bool isEnabled = BackButtonBehavior.GetPropertyIfSet<bool>(BackButtonBehavior.IsEnabledProperty, true);

			if (isEnabled && sender is ICommand command)
				isEnabled = command.CanExecute(BackButtonBehavior?.CommandParameter);

			NavigationItem.LeftBarButtonItem.Enabled = isEnabled;
		}

		public class TitleViewContainer : UIContainerView
		{
#nullable disable
			public TitleViewContainer(View view) : base(view)
#nullable restore
			{
				MatchHeight = true;
				ShouldGroupAccessibilityChildren = true;

				// iOS 26+ and MacCatalyst 26+ require autoresizing masks instead of constraints
				// to prevent TitleView from expanding beyond navigation bar bounds and covering content.
				// This is a workaround for layout behavior changes in iOS 26.
				if (OperatingSystem.IsIOSVersionAtLeast(26) || OperatingSystem.IsMacCatalystVersionAtLeast(26))
				{
					TranslatesAutoresizingMaskIntoConstraints = true;
					AutoresizingMask = UIViewAutoresizing.FlexibleHeight | UIViewAutoresizing.FlexibleWidth;
				}
				else if (OperatingSystem.IsIOSVersionAtLeast(11) || OperatingSystem.IsTvOSVersionAtLeast(11))
				{
					TranslatesAutoresizingMaskIntoConstraints = false;
				}
				else
				{
					// Pre-iOS 11 also uses autoresizing masks
					TranslatesAutoresizingMaskIntoConstraints = true;
					AutoresizingMask = UIViewAutoresizing.FlexibleHeight | UIViewAutoresizing.FlexibleWidth;
				}
			}

			/// <summary>
			/// Creates a TitleViewContainer with an explicitly set frame from the navigation bar.
			/// Used on iOS 26+ to ensure proper sizing when using autoresizing masks.
			/// </summary>
			/// <param name="view">The MAUI view to display in the title</param>
			/// <param name="navigationBarFrame">The navigation bar frame to use for sizing</param>
			internal TitleViewContainer(View view, CGRect navigationBarFrame) : this(view)
			{
				// Set frame to match navigation bar dimensions, starting at origin (0,0)
				// The X and Y are set to 0 because this view will be positioned by the navigation bar
				Frame = new CGRect(0, 0, navigationBarFrame.Width, navigationBarFrame.Height);
				Height = navigationBarFrame.Height;  // Set Height for MatchHeight logic
			}

			public override CGRect Frame
			{
				get => base.Frame;
				set
				{
					if (!(OperatingSystem.IsIOSVersionAtLeast(11) || OperatingSystem.IsTvOSVersionAtLeast(11)) && Superview != null)
					{
						value.Y = Superview.Bounds.Y;
						value.Height = Superview.Bounds.Height;
					}

					base.Frame = value;
				}
			}

			public override void LayoutSubviews()
			{
				UpdateFrame(Superview);
				base.LayoutSubviews();
			}

			public override void WillMoveToSuperview(UIView? newSuper)
			{
				UpdateFrame(newSuper);
				base.WillMoveToSuperview(newSuper);
			}

			void UpdateFrame(UIView? newSuper)
			{
				if (newSuper is not null && newSuper.Bounds != CGRect.Empty)
				{
					Height = newSuper.Bounds.Height;
				}
			}

			public override CGSize IntrinsicContentSize => UILayoutFittingExpandedSize;

			public override CGSize SizeThatFits(CGSize size)
			{
				return size;
			}
		}

		#region SearchHandler

		SearchHandler? SearchHandler
		{
			get { return _searchHandler; }
			set
			{
				if (_searchHandler == value)
				{
					return;
				}

				if (_searchHandler != null)
				{
					if (_resultsRenderer != null)
					{
						_resultsRenderer.ItemSelected -= OnSearchItemSelected;
						_resultsRenderer.Dispose();
						_resultsRenderer = null;
					}
					_searchHandler.PropertyChanged -= OnSearchHandlerPropertyChanged;
					DettachSearchController();
				}

				_searchHandler = value;

				if (_searchHandler != null)
				{
					_searchHandler.PropertyChanged += OnSearchHandlerPropertyChanged;
					AttachSearchController();
				}
			}
		}

#nullable disable
		protected virtual void OnSearchHandlerPropertyChanged(object sender, PropertyChangedEventArgs e)
#nullable restore
		{
			if (_searchHandler is null || _searchController is null)
			{
				return;
			}

			if (e.PropertyName == SearchHandler.ClearPlaceholderEnabledProperty.PropertyName)
				_searchController.SearchBar.ShowsBookmarkButton = _searchHandler.ClearPlaceholderEnabled;
			else if (e.PropertyName == SearchHandler.SearchBoxVisibilityProperty.PropertyName)
				UpdateSearchVisibility(_searchController);
			else if (e.PropertyName == SearchHandler.IsSearchEnabledProperty.PropertyName)
				UpdateSearchIsEnabled(_searchController);
			else if (e.PropertyName == SearchHandler.ShowsResultsProperty.PropertyName)
				RecreateSearchController();
			else if (e.Is(SearchHandler.AutomationIdProperty))
			{
				UpdateAutomationId();
			}
			else if (e.PropertyName == SearchHandler.QueryIconProperty.PropertyName)
			{
				UpdateSearchBarIcon(_searchController.SearchBar, _searchHandler.QueryIcon, UISearchBarIcon.Search);
			}
			else if (e.PropertyName == SearchHandler.ClearIconProperty.PropertyName)
			{
				UpdateSearchBarIcon(_searchController.SearchBar, _searchHandler.ClearIcon, UISearchBarIcon.Clear);
			}
			else if (e.PropertyName == SearchHandler.ClearPlaceholderIconProperty.PropertyName)
			{
				UpdateSearchBarIcon(_searchController.SearchBar, _searchHandler.ClearPlaceholderIcon, UISearchBarIcon.Bookmark);
			}
		}

		void RecreateSearchController()
		{
			if (_searchHandler is null || NavigationItem is null)
				return;

			var query = _searchController?.SearchBar.Text;
			var oldSearchController = _searchController;

			DettachSearchController();
			DisposeResultsRenderer();
			oldSearchController?.Dispose();

			AttachSearchController();

			if (_searchController is not null && query is not null)
				_searchController.SearchBar.Text = query;
		}

		void DisposeResultsRenderer()
		{
			if (_resultsRenderer is null)
				return;

			_resultsRenderer.ItemSelected -= OnSearchItemSelected;
			_resultsRenderer.Dispose();
			_resultsRenderer = null;
		}

		void UpdateAutomationId()
		{
			if (_searchHandler?.AutomationId != null && _searchController?.SearchBar != null)
			{
				_searchController.SearchBar.AccessibilityIdentifier = _searchHandler.AutomationId;
			}
		}

		[SupportedOSPlatform("ios11.0")]
		protected virtual void RemoveSearchController(UINavigationItem navigationItem)
		{
			navigationItem.SearchController = null;

			// And now that we have removed the search controller we must perform the sacred dance
			// handed down from code-dancer to code-dancer. Yes this dance is to ensure the SafeAreaInsets
			// update since they do not update reliably without doing this.

			// We prefer a verticle down jiggle since it is least likely to produce a visual artifact

			if (ViewController?.View != null)
			{
				var oldFrame = ViewController.View.Frame;
				ViewController.View.Frame = new CGRect(oldFrame.X, oldFrame.Y, oldFrame.Width, oldFrame.Height + 1);
				ViewController.View.Frame = oldFrame;
			}
		}

		protected virtual void UpdateSearchIsEnabled(UISearchController searchController)
		{
			if (SearchHandler is null)
			{
				return;
			}

			searchController.SearchBar.UserInteractionEnabled = SearchHandler.IsSearchEnabled;
		}

		protected virtual void UpdateSearchVisibility(UISearchController searchController)
		{
			if (SearchHandler is null || NavigationItem is null)
			{
				return;
			}

			var visibility = SearchHandler.SearchBoxVisibility;
			if (visibility == SearchBoxVisibility.Hidden)
			{
				if (searchController != null)
				{
					if (OperatingSystem.IsIOSVersionAtLeast(11))
						RemoveSearchController(NavigationItem);
					else
						NavigationItem.TitleView = null;
				}
			}
			else if (visibility == SearchBoxVisibility.Collapsible || visibility == SearchBoxVisibility.Expanded)
			{
				if (OperatingSystem.IsIOSVersionAtLeast(11))
				{
					NavigationItem.SearchController = searchController;
					NavigationItem.HidesSearchBarWhenScrolling = visibility == SearchBoxVisibility.Collapsible;
				}
				else
				{
					NavigationItem.TitleView = searchController.SearchBar;
				}
			}
		}

		void UpdateFlowDirection()
		{
			var shell = _context?.Shell;
			if (shell is null || _searchController is null)
			{
				return;
			}
			_searchHandlerAppearanceTracker?.UpdateFlowDirection(shell);
			if (_searchController != null)
			{
				_searchController.View?.UpdateFlowDirection(shell);
				_searchController.SearchBar.UpdateFlowDirection(shell);
			}
		}

		void AttachSearchController()
		{
			if (SearchHandler is null || ViewController is null || NavigationItem is null || _context is null)
				return;

			if (SearchHandler.ShowsResults)
			{
				_resultsRenderer = _context.CreateShellSearchResultsRenderer();
				_resultsRenderer.ItemSelected += OnSearchItemSelected;
				_resultsRenderer.SearchHandler = _searchHandler;
				ViewController.DefinesPresentationContext = true;
			}

			_searchController = new UISearchController(_resultsRenderer?.ViewController);

			var visibility = SearchHandler.SearchBoxVisibility;
			if (visibility != SearchBoxVisibility.Hidden)
			{
				if (OperatingSystem.IsIOSVersionAtLeast(11))
					NavigationItem.SearchController = _searchController;
				else
					NavigationItem.TitleView = _searchController.SearchBar;
			}

			var searchBar = _searchController.SearchBar;
			_nativeSearchRegistrations.RegisterExclusive(
				SearchHandler,
				searchBar,
				NativeElementRoles.SearchHandler,
				NativeElementDiscriminators.RealizedView);

			_searchController.SetSearchResultsUpdater(sc =>
			{
				SearchHandler.SetValue(SearchHandler.QueryProperty, sc.SearchBar.Text);
			});

			searchBar.BookmarkButtonClicked += BookmarkButtonClicked;
			searchBar.OnEditingStopped += OnSearchBarEditingStopped;

			searchBar.Placeholder = SearchHandler.Placeholder;
			searchBar.Text = SearchHandler.Query;
			UpdateSearchIsEnabled(_searchController);
			searchBar.SearchButtonClicked += SearchButtonClicked;
			if (OperatingSystem.IsIOSVersionAtLeast(11))
				NavigationItem.HidesSearchBarWhenScrolling = visibility == SearchBoxVisibility.Collapsible;

			var icon = SearchHandler.QueryIcon;
			if (icon != null)
			{
				SetSearchBarIcon(searchBar, icon, UISearchBarIcon.Search);
			}

			icon = SearchHandler.ClearIcon;
			if (icon != null)
			{
				SetSearchBarIcon(searchBar, icon, UISearchBarIcon.Clear);
			}

			icon = SearchHandler.ClearPlaceholderIcon;
			if (icon != null)
			{
				SetSearchBarIcon(searchBar, icon, UISearchBarIcon.Bookmark);
			}

			searchBar.ShowsBookmarkButton = SearchHandler.ClearPlaceholderEnabled;

			_searchHandlerAppearanceTracker = SearchHandlerAppearanceTrackerFactory?.Invoke(searchBar, SearchHandler, _fontManager);

			UpdateFlowDirection();
			UpdateAutomationId();
		}

		void OnSearchBarEditingStopped(object? sender, EventArgs e)
		{
			_searchController?.Active = false;
		}

		void BookmarkButtonClicked(object? sender, EventArgs e)
		{
			(SearchHandler as ISearchHandlerController)?.ClearPlaceholderClicked();
		}

		void DettachSearchController()
		{
			_nativeSearchRegistrations.Clear();

			_searchHandlerAppearanceTracker?.Dispose();
			_searchHandlerAppearanceTracker = null;
			if (_searchController?.SearchBar is UISearchBar searchBar)
			{
				searchBar.BookmarkButtonClicked -= BookmarkButtonClicked;
				searchBar.OnEditingStopped -= OnSearchBarEditingStopped;
			}

			if (NavigationItem is not null)
			{
				if (OperatingSystem.IsIOSVersionAtLeast(11))
				{
					RemoveSearchController(NavigationItem);
				}
				else
				{
					NavigationItem.TitleView = null;
				}
			}

			_searchController?.SetSearchResultsUpdater(_ => { });
			_searchController = null;
		}

		void OnSearchItemSelected(object? sender, object e)
		{
			if (_searchController is null)
				return;

			var searchController = _searchController;
			var handlerController = SearchHandler as ISearchHandlerController;

			// Dismiss the search controller first, then navigate after it is fully gone.
			// UIKit rejects PushViewController calls while a modal presentation is occurring
			// (including an active UISearchController). Using DidDismissSearchController ensures
			// the push is not attempted until the dismissal animation is complete.
			if (searchController.Active)
			{
				var previousDelegate = searchController.Delegate;
				searchController.Delegate = new SearchItemSelectedDelegate(() =>
				{
					handlerController?.ItemSelected(e);
				}, previousDelegate);
				searchController.Active = false;
			}
			else
			{
				// Already dismissed — fire ItemSelected directly.
				handlerController?.ItemSelected(e);
			}
		}

		// One-shot UISearchControllerDelegate that fires ItemSelected after dismissal completes,
		// then restores whatever delegate (if any) was previously installed on the search
		// controller, so this temporary hookup doesn't permanently clobber other delegate behavior.
		sealed class SearchItemSelectedDelegate : UISearchControllerDelegate
		{
			[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The callback is retained only until the one-shot delegate handles search dismissal.")]
			readonly Action _onDismissed;
			[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The previous delegate is retained only until it is restored after search dismissal.")]
			readonly IUISearchControllerDelegate? _previousDelegate;
			bool _fired;

			internal SearchItemSelectedDelegate(Action onDismissed, IUISearchControllerDelegate? previousDelegate)
			{
				_onDismissed = onDismissed;
				_previousDelegate = previousDelegate;
			}

			public override void DidDismissSearchController(UISearchController searchController)
			{
				if (_fired)
				{
					return;
				}
				_fired = true;

				if (searchController.Delegate == this)
				{
					searchController.Delegate = _previousDelegate!;
				}

				_onDismissed();
			}
		}

		void SearchButtonClicked(object? sender, EventArgs e)
		{
			(SearchHandler as ISearchHandlerController)?.QueryConfirmed();
		}

		void SetSearchBarIcon(UISearchBar searchBar, ImageSource source, UISearchBarIcon icon)
		{
			var mauiContext = source.FindMauiContext(true);

			if (mauiContext is null)
			{
				return;
			}

			source.LoadImage(mauiContext, image =>
			{
				if (_disposed)
				{
					return;
				}

				var result = image?.Value;
				if (result != null)
				{
					var newResult = result.ImageWithRenderingMode(UIImageRenderingMode.AlwaysTemplate);
					searchBar.SetImageForSearchBarIcon(newResult, icon, UIControlState.Normal);
					searchBar.SetImageForSearchBarIcon(newResult, icon, UIControlState.Highlighted);
					searchBar.SetImageForSearchBarIcon(newResult, icon, UIControlState.Selected);

					// iOS caches the clear button image once it has been shown. After the button
					// has appeared (user typed text), SetImageForSearchBarIcon alone won't refresh
					// it. Directly update the button subview so dynamic changes are reflected.
					if (icon is UISearchBarIcon.Clear)
					{
						UpdateClearButtonImage(searchBar, newResult);
					}
				}
			});
		}

		// Directly updates the clear button (X) inside UISearchBar's UITextField subview.
		// This is required because iOS does not re-apply SetImageForSearchBarIcon to a
		// clear button that is already visible on screen.
		//
		// NOTE: "searchField" and "clearButton" are private UIKit KVC keys. Apple does not
		// expose these as public API. They have been stable across iOS versions and are a
		// well-established pattern in Xamarin/MAUI, but could break in a future OS release.
		static void UpdateClearButtonImage(UISearchBar searchBar, UIImage? image)
		{
			if (searchBar.ValueForKey(new NSString("searchField")) is UITextField textField &&
				textField.ValueForKey(new NSString("clearButton")) is UIButton clearButton)
			{
				clearButton.SetImage(image, UIControlState.Normal);
				clearButton.SetImage(image, UIControlState.Highlighted);
			}
		}

		void UpdateSearchBarIcon(UISearchBar searchBar, ImageSource? source, UISearchBarIcon icon)
		{
			if (source is not null)
			{
				SetSearchBarIcon(searchBar, source, icon);
			}
			else
			{
				// Reset to default system icon by clearing the custom image
				searchBar.SetImageForSearchBarIcon(null, icon, UIControlState.Normal);
				searchBar.SetImageForSearchBarIcon(null, icon, UIControlState.Highlighted);
				searchBar.SetImageForSearchBarIcon(null, icon, UIControlState.Selected);

				if (icon is UISearchBarIcon.Clear)
				{
					// UIKit caches the clear button image once it is on-screen, so
					// SetImageForSearchBarIcon(null, ...) alone will not update the visible
					// button. Restore the system default SF Symbol so the button shows the
					// standard 'X' instead of becoming imageless.
					UpdateClearButtonImage(searchBar, UIImage.GetSystemImage("multiply.circle.fill"));
				}
			}
		}

		// A page can outlive this Shell and move to another one, for example a singleton page shared across
		// windows. Stop observing it then, so that the page doesn't keep this Shell and its window alive.
		void OnPageParentChanged(object? sender, EventArgs e)
		{
			if (sender is not Page page || page != _page || !HasMovedToAnotherShell(page, _context?.Shell))
				return;

			page.Appearing -= PageAppearing;
			page.Disappearing -= PageDisappearing;
			page.PropertyChanged -= OnPagePropertyChanged;
			page.Loaded -= OnPageLoaded;
			page.ParentChanged -= OnPageParentChanged;
			((INotifyCollectionChanged)page.ToolbarItems).CollectionChanged -= OnToolbarItemsChanged;
			BackButtonBehavior?.PropertyChanged -= OnBackButtonBehaviorPropertyChanged;
			CleanToolbarItems();
		}

		internal static bool HasMovedToAnotherShell(Page page, Shell? shell) =>
			page.Parent is not null && page.FindParentOfType<Shell>() != shell;

		void OnPageLoaded(object? sender, EventArgs e)
		{
			if (sender is Page page)
			{
				page.Loaded -= OnPageLoaded;
			}

			// This means the user removed this page during the loaded event
			if (_page is null)
			{
				SetDisappeared();
				return;
			}

			// Set flag when page is loaded during navigation - this is when the keyboard issue can occur
			_pendingKeyboardNavigation = true;

			UpdateToolbarItemsInternal();

			//UIKIt will try to override our colors when the SearchController is inside the NavigationBar
			//Best way was to force them to be set again when page is loaded / ViewDidLoad
			_searchHandlerAppearanceTracker?.UpdateSearchBarColors();

			CheckAppeared();
		}

		void PageAppearing(object? sender, EventArgs e) =>
			SetAppeared();

		void PageDisappearing(object? sender, EventArgs e) =>
			SetDisappeared();

		void CheckAppeared()
		{
			if (_context?.Shell?.CurrentPage == Page)
			{
				SetAppeared();
			}
		}

		void SetAppeared()
		{
			if (_isVisiblePage)
			{
				return;
			}

			_isVisiblePage = true;
			UpdateShellToMyPage();

			if (_context?.Shell?.Toolbar is not null)
			{
				_context.Shell.Toolbar.PropertyChanged += OnToolbarPropertyChanged;
			}
		}

		void SetDisappeared()
		{
			if (!_isVisiblePage)
			{
				return;
			}

			_isVisiblePage = false;

			// This will only be null if the user removes a shell page
			// while that shell page is loading.
			// When that happens this control will dispose and these
			// events will be cleaned up there
			if (_context?.Shell?.Toolbar is not null)
				_context.Shell.Toolbar.PropertyChanged -= OnToolbarPropertyChanged;
		}

		// The notification center outlives this tracker, so its observer must not keep the tracker, and through it
		// the Shell and its window, alive when the tracker isn't disposed (for example when the window is destroyed).
		static NSObject ObserveKeyboardWillHide(WeakReference<ShellPageRendererTracker> weakTracker) =>
			UIKeyboard.Notifications.ObserveWillHide((sender, e) =>
			{
				if (weakTracker.TryGetTarget(out var tracker))
					tracker.OnKeyboardWillHide(sender, e);
			});

		void OnKeyboardWillHide(object? sender, UIKeyboardEventArgs e)
		{
			// Keyboard dismissal during page load can cause iOS to misposition the view behind the navigation bar.
			// Detect and correct this by repositioning the view below the navigation bar when needed.

			if (_disposed || ViewController?.View is null || ViewController.NavigationController is null)
				return;

			// Only apply fix during the problematic timing window (page load with navigation)
			if (!_pendingKeyboardNavigation)
				return;

			var navController = ViewController.NavigationController;

			// The keyboard observer is global — every live tracker receives every UIKeyboard hide
			// event. If a modal view controller is currently presented over this nav controller,
			// the keyboard belongs to that modal (e.g. a transparent Shell page with an Entry
			// presented via Shell.GoToAsync). Return WITHOUT consuming _pendingKeyboardNavigation:
			// this modal is transient, and the flag must remain armed for a genuine keyboard hide
			// on this tracker after the modal is dismissed. The correction gate below
			// (currentFrame.Y == 0 and related checks) is what prevents false positives.
			if (navController.PresentedViewController is not null)
				return;

			var navBar = navController.NavigationBar;

			if (navBar.Hidden || navBar.Frame.Height <= 0)
			{
				// No nav bar means the misposition scenario cannot occur; consume the flag so a
				// later unrelated keyboard hide does not re-trigger this correction.
				_pendingKeyboardNavigation = false;
				return;
			}

			// Don't interfere with SearchHandler's keyboard management when it's active.
			// Consume the flag here too — leaving it armed risks running the fix on a later,
			// unrelated keyboard dismissal.
			if (_searchController?.Active == true)
			{
				_pendingKeyboardNavigation = false;
				return;
			}

			var currentFrame = ViewController.View.Frame;

			// Skip frame adjustment for transparent Shell nav bar where Y=0 is intentional (content extends behind bar).
			if (navBar.Translucent && currentFrame.Y == 0)
				return;

			var navBarBottom = navBar.Frame.Bottom;

			if (currentFrame.Y == 0 && navBarBottom > 0 &&
				navController.ViewControllers?.Length > 1 &&
				ViewController == navController.TopViewController)
			{
				// Adjust height to fit available space after Y position change
				var yOffset = navBarBottom - currentFrame.Y;
				var correctFrame = new CGRect(
					currentFrame.X,
					navBarBottom,
					currentFrame.Width,
					currentFrame.Height - yOffset
				);

				ViewController.View.Frame = correctFrame;
			}

			// Clear flag after handling keyboard dismissal once
			_pendingKeyboardNavigation = false;
		}

		#endregion SearchHandler

		#region IDisposable Support

		public void Dispose()
		{
			Dispose(true);
		}

		protected virtual void Dispose(bool disposing)
		{
			if (_disposed)
			{
				return;
			}

			if (disposing)
			{
				CleanToolbarItems();
				_leftToolbarRegistrationGeneration++;
				_nativeLeftToolbarRegistrations.Clear();
				_nativeRightToolbarRegistrations.Clear();
				_nativeSearchRegistrations.Clear();
				_searchHandlerAppearanceTracker?.Dispose();

				if (Page is not null)
				{
					Page.Loaded -= OnPageLoaded;
					Page.Appearing -= PageAppearing;
					Page.Disappearing -= PageDisappearing;
					Page.PropertyChanged -= OnPagePropertyChanged;
					Page.ParentChanged -= OnPageParentChanged;
					((INotifyCollectionChanged)Page.ToolbarItems).CollectionChanged -= OnToolbarItemsChanged;
				}

				var shell = _context?.Shell;

				if (shell is not null)
				{
					((IShellController)shell).RemoveFlyoutBehaviorObserver(this);

					BackButtonBehavior?.PropertyChanged -= OnBackButtonBehaviorPropertyChanged;

					shell.PropertyChanged -= HandleShellPropertyChanged;

					shell.Toolbar?.PropertyChanged -= OnToolbarPropertyChanged;
				}

				if (NavigationItem?.TitleView is TitleViewContainer tvc)
				{
					// Explicitly null out the native TitleView to break the UIKit reference chain
					// that prevents the page from being garbage collected when x:Name is used
					// together with Shell.TitleView. The NameScope attached to the TitleView
					// children holds a reference back to the page (via the registered x:Name),
					// so clearing this native reference is necessary to allow GC.
					NavigationItem.TitleView = null;
					tvc.Disconnect();
				}

				_keyboardWillHideObserver?.Dispose();
				_keyboardWillHideObserver = null;
			}

			_context = null;
			SearchHandler = null;
			Page = null;
			BackButtonBehavior = null;
			_rendererRef = null;
			NavigationItem = null;
			_searchHandlerAppearanceTracker = null;
			_disposed = true;
		}
		#endregion IDisposable Support
	}
}