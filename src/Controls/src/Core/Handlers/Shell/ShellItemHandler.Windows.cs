using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WApp = Microsoft.UI.Xaml.Application;
using WBrush = Microsoft.UI.Xaml.Media.Brush;

namespace Microsoft.Maui.Controls.Handlers
{
	public partial class ShellItemHandler : ElementHandler<ShellItem, FrameworkElement>, IAppearanceObserver
	{
		public static PropertyMapper<ShellItem, ShellItemHandler> Mapper =
				new PropertyMapper<ShellItem, ShellItemHandler>(ElementMapper)
				{
					[nameof(ShellItem.Title)] = MapTitle,
					[nameof(ShellItem.CurrentItem)] = MapCurrentItem,
					[nameof(Element.AutomationId)] = MapAutomationId,
					[Shell.TabBarIsVisibleProperty.PropertyName] = MapTabBarIsVisible
				};

		public static CommandMapper<ShellItem, ShellItemHandler> CommandMapper =
				new CommandMapper<ShellItem, ShellItemHandler>(ElementCommandMapper);

		ShellSectionHandler? _shellSectionHandler;
		ObservableCollection<NavigationViewItemViewModel> _mainLevelTabs;
		ShellItem? _shellItem;
		Shell? _observedShell;
		SearchHandler? _currentSearchHandler;
		IShellAppearanceElement? _shellAppearanceElement;
		readonly HashSet<ShellSection> _trackedShellSections = new();
		ItemsRepeater? _overflowMenuItemsHost;
		ItemsSourceView? _overflowItemsSourceView;
		long _overflowItemsSourceCallbackToken;
		readonly HashSet<ShellSection> _badgeTrackedSections = new();

		public ShellItemHandler() : base(Mapper, CommandMapper)
		{
			_mainLevelTabs = new ObservableCollection<NavigationViewItemViewModel>();
		}

		protected override FrameworkElement CreatePlatformElement()
		{
			return new MauiNavigationView();
		}

		internal static void MapAutomationId(ShellItemHandler handler, ShellItem shellItem)
		{
			if (handler.PlatformView is NavigationView navigationView)
				navigationView.SetAutomationPropertiesAutomationId(
					shellItem is TabBar && ((IShellItemController)shellItem).ShowTabs
						? shellItem.AutomationId
						: null);
		}

		void OnNavigationViewLoaded(object sender, RoutedEventArgs e)
		{
			PlatformView?.Loaded -= OnNavigationViewLoaded;

			UpdateSearchHandler();
			MapMenuItems();
		}

		protected override void ConnectHandler(FrameworkElement platformView)
		{
			var mauiNavView = platformView as MauiNavigationView;

			if (mauiNavView is not null)
			{
				mauiNavView.SetAutomationProperties(VirtualView, MauiContext);
				mauiNavView.PaneDisplayMode = NavigationViewPaneDisplayMode.Top;
				mauiNavView.IsBackButtonVisible = NavigationViewBackButtonVisible.Collapsed;
				mauiNavView.IsSettingsVisible = false;
				mauiNavView.IsPaneToggleButtonVisible = false;
				mauiNavView.MenuItemTemplate = GetTabItemTemplate();
				mauiNavView.MenuItemsSource = _mainLevelTabs;

				platformView.SetApplicationResource("NavigationViewMinimalHeaderMargin", null);
				platformView.SetApplicationResource("NavigationViewHeaderMargin", null);
				platformView.SetApplicationResource("NavigationViewContentMargin", null);
				platformView.SetApplicationResource("NavigationViewMinimalContentMargin", null);
			}

			if (platformView.IsLoaded)
				OnNavigationViewLoaded(platformView, new RoutedEventArgs());
			else
				platformView.Loaded += OnNavigationViewLoaded;

			base.ConnectHandler(platformView);

			if (mauiNavView is not null)
			{
				mauiNavView.SelectionChanged += OnNavigationTabChanged;
				mauiNavView.OnApplyTemplateFinished += OnNavigationViewApplyTemplateFinished;
				TrackOverflowMenuItems(mauiNavView.TopNavMenuItemsOverflowHost);
			}

			if (VirtualView.Parent is Shell shell)
			{
				_observedShell = shell;
				shell.Navigated += OnShellNavigated;
			}
		}

		// WinUI pools item containers per DataTemplate, so sharing one template lets a new NavigationView receive
		// containers another one has used. NavigationView doesn't reset their child selection or nested item
		// repeater, and selecting a sub tab can then throw. A template of its own keeps each view's containers separate.
		static UI.Xaml.DataTemplate GetTabItemTemplate()
		{
			const string templateKey = "TabBarNavigationViewMenuItem";
			var resources = WApp.Current.Resources;
			var template = (UI.Xaml.DataTemplate)resources[templateKey];

			foreach (var dictionary in resources.MergedDictionaries)
			{
				if (!dictionary.ContainsKey("MicrosoftMauiControlsIncluded"))
					continue;

				// An app can override the template through its resources; keep using that one.
				if (!ReferenceEquals(dictionary[templateKey], template))
					break;

				var ownResources = new UI.Xaml.ResourceDictionary
				{
					Source = new Uri("ms-appx:///Microsoft.Maui.Controls/Platform/Windows/TabbedPage/TabbedPageStyle.xbf")
				};
				return (UI.Xaml.DataTemplate)ownResources[templateKey];
			}

			return template;
		}

		protected override void DisconnectHandler(FrameworkElement platformView)
		{
			base.DisconnectHandler(platformView);

			if (platformView is MauiNavigationView mnv)
			{
				mnv.SelectionChanged -= OnNavigationTabChanged;
				mnv.OnApplyTemplateFinished -= OnNavigationViewApplyTemplateFinished;
				if (mnv.AutoSuggestBox is { } autoSuggestBox)
				{
					autoSuggestBox.TextChanged -= OnSearchBoxTextChanged;
					autoSuggestBox.QuerySubmitted -= OnSearchBoxQuerySubmitted;
					autoSuggestBox.SuggestionChosen -= OnSearchBoxSuggestionChosen;
					autoSuggestBox.GotFocus -= OnSearchBoxGotFocus;
					autoSuggestBox.LostFocus -= OnSearchBoxLostFocus;
					autoSuggestBox.Loaded -= AutoSuggestBoxOnLoaded;
				}
			}

			platformView.Loaded -= OnNavigationViewLoaded;
			TrackOverflowMenuItems(null);

			_currentShellSection?.PropertyChanged -= OnCurrentShellSectionPropertyChanged;

			if (_currentSearchHandler != null)
			{
				_currentSearchHandler.PropertyChanged -= OnCurrentSearchHandlerPropertyChanged;
				_currentSearchHandler.ShowSoftInputRequested -= OnShowSoftInputRequested;
				_currentSearchHandler.HideSoftInputRequested -= OnHideSoftInputRequested;
				_currentSearchHandler.SetIsFocused(false);
				_currentSearchHandler = null;
			}

			UntrackAllBadgeSections();

			if (_observedShell is { } shell)
			{
				((IShellController)shell).RemoveAppearanceObserver(this);
				shell.Navigated -= OnShellNavigated;
				_observedShell = null;
			}

			if (_shellItem is IShellItemController shellItemController)
			{
				shellItemController.ItemsCollectionChanged -= OnItemsChanged;
			}

			foreach (var item in _trackedShellSections)
			{
				item.PropertyChanged -= OnShellItemPropertyChanged;
			}

			_trackedShellSections.Clear();

			// ShellView disconnects declared sections, but the retained handler can still be bound to a removed one.
			var sectionHandler = (IElementHandler?)_shellSectionHandler;
			if (sectionHandler?.VirtualView is ShellSection { Parent: null })
			{
				_shellSectionHandler = null;
				sectionHandler.DisconnectHandler();
			}
		}

		public override void SetVirtualView(Maui.IElement view)
		{
			if (view.Parent is IShellController controller)
			{
				if (_shellItem != null)
				{
					controller.RemoveAppearanceObserver(this);
					((IShellItemController)_shellItem).ItemsCollectionChanged -= OnItemsChanged;
					UntrackAllBadgeSections();
				}

				_shellItem = (ShellItem)view;

				base.SetVirtualView(view);

				if (_shellItem != null)
				{
					controller.AddAppearanceObserver(this, _shellItem);
					((IShellItemController)_shellItem).ItemsCollectionChanged += OnItemsChanged;
				}
			}
			else
			{
				base.SetVirtualView(view);
			}
		}

		void OnShellNavigated(object? sender, ShellNavigatedEventArgs e)
		{
			if (_observedShell is not null && sender == _observedShell)
				UpdateSearchHandler();
		}

		private void OnItemsChanged(object? sender, NotifyCollectionChangedEventArgs e)
		{
			MapMenuItems();
		}

		private void OnNavigationTabChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
		{
			// A reentrant navigation can change the selection before WinUI delivers an earlier event.
			if (args.SelectedItem == null || !ReferenceEquals(args.SelectedItem, sender.SelectedItem))
				return;

			if (((IElementHandler)this).VirtualView is not ShellItem item ||
				item.Parent is not Shell shell || shell.CurrentItem != item)
				return;

			var selectedItem = (NavigationViewItemViewModel)args.SelectedItem;

			if (selectedItem.Data is ShellSection shellSection && shellSection.Parent == item)
			{
				NavigationViewItemViewModel? currentItem = null;
				foreach (var model in _mainLevelTabs)
				{
					if (item.CurrentItem is not null && model.Data == item.CurrentItem)
					{
						currentItem = model;
						break;
					}
				}
				if (PlatformView is NavigationView navView && navView?.SelectedItem is not null && navView.SelectedItem != currentItem)
				{
					((IShellItemController)shell.CurrentItem!).ProposeSection(shellSection);
				}

				shell.CurrentItem = shellSection;
			}
			else if (selectedItem.Data is ShellContent shellContent && shellContent.Parent?.Parent == item)
			{
				// We need to invoke ProposeSection for TabBar items navigation for ShellContent
				var currentItem = shell.CurrentItem?.CurrentItem;
				if (currentItem?.Title != shellContent.Title && currentItem != shellContent.Parent)
				{
					(shell.CurrentItem as IShellItemController)?.ProposeSection(shellContent);
					shell.CurrentItem = shellContent;
				}
				else if (shellContent.Parent is ShellSection existingSection && existingSection.CurrentItem != shellContent && existingSection.IsVisibleSection)
				{
					// Fire OnNavigatingFrom before CurrentItem changes, so it captures the correct outgoing page.
					shell.NavigationManager.ProposeNavigationOutsideGotoAsync(
						ShellNavigationSource.ShellContentChanged,
						shell.CurrentItem,
						existingSection,
						shellContent,
						existingSection.Stack,
						canCancel: false,
						isAnimated: true);

					// Set ShellSection.CurrentItem directly (using SetValueFromRenderer) to avoid
					// re-triggering the mistimed-navigation bug via CreateFromShellContent.
					existingSection.SetValueFromRenderer(ShellSection.CurrentItemProperty, shellContent);
				}
				else
				{
					shell.CurrentItem = shellContent;
				}
			}
		}

		void OnNavigationViewApplyTemplateFinished(object? sender, EventArgs e)
		{
			if (sender is MauiNavigationView mauiNavView)
				TrackOverflowMenuItems(mauiNavView.TopNavMenuItemsOverflowHost);
		}

		void TrackOverflowMenuItems(ItemsRepeater? overflowMenuItemsHost)
		{
			if (_overflowMenuItemsHost == overflowMenuItemsHost)
				return;

			if (_overflowMenuItemsHost is not null)
			{
				_overflowMenuItemsHost.ElementPrepared -= OnOverflowMenuItemPrepared;
				_overflowMenuItemsHost.ElementClearing -= OnOverflowMenuItemClearing;
				_overflowMenuItemsHost.UnregisterPropertyChangedCallback(ItemsRepeater.ItemsSourceProperty, _overflowItemsSourceCallbackToken);
			}

			_overflowMenuItemsHost = overflowMenuItemsHost;

			if (_overflowMenuItemsHost is not null)
			{
				_overflowMenuItemsHost.ElementPrepared += OnOverflowMenuItemPrepared;
				_overflowMenuItemsHost.ElementClearing += OnOverflowMenuItemClearing;
				_overflowItemsSourceCallbackToken = _overflowMenuItemsHost.RegisterPropertyChangedCallback(
					ItemsRepeater.ItemsSourceProperty, OnOverflowItemsSourceChanged);
			}

			TrackOverflowItemsSource(_overflowMenuItemsHost?.ItemsSourceView);
		}

		void OnOverflowItemsSourceChanged(DependencyObject sender, DependencyProperty property)
		{
			if (sender is ItemsRepeater host && host == _overflowMenuItemsHost)
				TrackOverflowItemsSource(host.ItemsSourceView);
		}

		void TrackOverflowItemsSource(ItemsSourceView? sourceView)
		{
			if (_overflowItemsSourceView == sourceView)
				return;

			if (_overflowItemsSourceView is not null)
				_overflowItemsSourceView.CollectionChanged -= OnOverflowItemsCollectionChanged;

			_overflowItemsSourceView = sourceView;
			if (sourceView is not null)
			{
				sourceView.CollectionChanged += OnOverflowItemsCollectionChanged;
				RestoreOverflowButtonVisibility();
			}
		}

		void OnOverflowItemsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs args) =>
			RestoreOverflowButtonVisibility();

		void RestoreOverflowButtonVisibility()
		{
			// Older WinUI versions hide More when overflow empties, but don't restore it when items return.
			// Remove once the WinUI dependency includes https://github.com/microsoft/microsoft-ui-xaml/pull/12243.
			if (_overflowItemsSourceView is { Count: > 0 } &&
				PlatformView is NavigationView { PaneDisplayMode: NavigationViewPaneDisplayMode.Top } navigationView &&
				navigationView.TemplateSettings is { OverflowButtonVisibility: UI.Xaml.Visibility.Collapsed } settings)
			{
				settings.SetValue(NavigationViewTemplateSettings.OverflowButtonVisibilityProperty, UI.Xaml.Visibility.Visible);
			}
		}

		static void OnOverflowMenuItemPrepared(ItemsRepeater sender, ItemsRepeaterElementPreparedEventArgs args)
		{
			if (args.Element is NavigationViewItem item)
				UpdateOverflowMenuItemSelectsOnInvoked(item);
		}

		static void OnOverflowMenuItemClearing(ItemsRepeater sender, ItemsRepeaterElementClearingEventArgs args)
		{
			// Containers are reused between the overflow menu and the tab bar
			if (args.Element is NavigationViewItem item)
				item.ClearValue(NavigationViewItem.SelectsOnInvokedProperty);
		}

		// MapMenuItems can add or remove the sub tabs of a tab that already sits in the overflow menu
		void UpdateOverflowMenuItems()
		{
			if (_overflowMenuItemsHost?.ItemsSourceView is not { } overflowMenuItems)
				return;

			for (int i = 0; i < overflowMenuItems.Count; i++)
			{
				if (_overflowMenuItemsHost.TryGetElement(i) is NavigationViewItem item)
					UpdateOverflowMenuItemSelectsOnInvoked(item);
			}
		}

		// WinUI can't select a data bound item that has children while it sits in the overflow menu of the
		// top tab bar. It doesn't find the item's container there, and expanding the item right after the
		// click fails with E_BOUNDS (https://github.com/dotnet/maui/issues/37985). So in the overflow menu
		// a tab with sub tabs only expands, and the navigation happens when one of its sub tabs is picked.
		static void UpdateOverflowMenuItemSelectsOnInvoked(NavigationViewItem item)
		{
			if (item.DataContext is NavigationViewItemViewModel { MenuItemsSource: not null })
				item.SelectsOnInvoked = false;
			else
				item.ClearValue(NavigationViewItem.SelectsOnInvokedProperty);
		}

		internal void MapMenuItems()
		{
			// Unsubscribe from previously tracked sections to prevent duplicate PropertyChanged subscriptions
			// when MapMenuItems is called multiple times (e.g. after ShellContent.Title changes).
			foreach (var tracked in _trackedShellSections)
			{
				tracked.PropertyChanged -= OnShellItemPropertyChanged;
			}

			_trackedShellSections.Clear();

			IShellItemController shellItemController = VirtualView;
			var items = new List<BaseShellItem>();

			foreach (var item in shellItemController.GetItems())
			{
				item.PropertyChanged += OnShellItemPropertyChanged;
				_trackedShellSections.Add(item);
				if (GetTabItem(item) is BaseShellItem tabItem)
					items.Add(tabItem);
			}

			object? selectedItem = null;

			ClearSelectionOfRemovedTabs(items.Count);

			_mainLevelTabs.SyncItems(items, (navItem, baseShellItem) =>
			{
				SetValues(baseShellItem, navItem);

				if (baseShellItem is not ShellSection shellSection)
				{
					navItem.MenuItemsSource = null;
					if (baseShellItem.Parent == VirtualView.CurrentItem)
						selectedItem = navItem;

					return;
				}

				var shellSectionItems = ((IShellSectionController)shellSection).GetItems();

				if (shellSection == VirtualView.CurrentItem)
					selectedItem = navItem;

				if (shellSectionItems.Count <= 1)
				{
					if (navItem.MenuItemsSource != null)
						navItem.MenuItemsSource = null;
				}
				else
				{
					navItem.MenuItemsSource ??= new ObservableCollection<NavigationViewItemViewModel>();
					navItem
						.MenuItemsSource
						.SyncItems(shellSectionItems, (shellContentNavItem, shellContent) =>
						{
							SetValues(shellContent, shellContentNavItem);

							if (shellSection == VirtualView.CurrentItem &&
								shellContent == VirtualView.CurrentItem.CurrentItem)
							{
								selectedItem = shellContentNavItem;
							}
						});
				}

				void SetValues(BaseShellItem bsi, NavigationViewItemViewModel vm)
				{
					var valueSource = GetTabValueSource(bsi);

					vm.AutomationId = VirtualView is TabBar &&
						((IShellItemController)VirtualView).ShowTabs
						? bsi is ShellSection shellSection
							? shellSection.AutomationId ?? shellSection.CurrentItem?.AutomationId
							: bsi.AutomationId
						: null;
					vm.AccessibilityView = (bool?)bsi.GetValue(AutomationProperties.IsInAccessibleTreeProperty) == false ? AccessibilityView.Raw : AccessibilityView.Content;
					vm.Content = valueSource.Title;

					vm.IsEnabled = valueSource.IsEnabled;

					var iconSource = bsi.Icon?.ToIconSource(MauiContext!);

					if (iconSource != null)
					{
						if (vm.Foreground != null)
						{
							iconSource.Foreground = vm.Foreground;
						}
						else if (PlatformView.Resources.TryGetValue("NavigationViewItemForeground", out object nviForeground) &&
							nviForeground is WBrush brush)
						{
							iconSource.Foreground = brush;
						}
					}

					vm.Icon = iconSource?.CreateIconElement();
					vm.BadgeText = valueSource.BadgeText;
					vm.BadgeBackground = valueSource.BadgeColor?.ToPlatform();
					vm.BadgeForeground = valueSource.BadgeTextColor?.ToPlatform();
				}
			});

			UpdateOverflowMenuItems();

			if (PlatformView is NavigationView navView)
			{
				if (navView.SelectedItem != selectedItem)
					navView.SelectedItem = selectedItem;
			}

			if (_shellAppearanceElement is not null)
			{
				UpdateAppearance(_shellAppearanceElement);
			}

			UpdateValue(Shell.TabBarIsVisibleProperty.PropertyName);
			TrackBadgeSections();
		}

		// WinUI can fail with E_BOUNDS when a tab is removed while it, or one of its sub tabs, is still selected.
		// SyncItems removes tabs from the end, and MapMenuItems selects the right tab again afterwards.
		void ClearSelectionOfRemovedTabs(int newCount)
		{
			if (PlatformView is not NavigationView { SelectedItem: NavigationViewItemViewModel selected } navView)
				return;

			for (int i = newCount; i < _mainLevelTabs.Count; i++)
			{
				var tab = _mainLevelTabs[i];
				if (tab == selected || tab.MenuItemsSource?.Contains(selected) == true)
				{
					navView.SelectedItem = null;
					return;
				}
			}
		}

		// An implicit section only wraps a ShellContent, which the tab then represents
		static BaseShellItem? GetTabItem(ShellSection shellSection)
		{
			// Not "?:", it would convert the ShellContent back to its ShellSection with the implicit operator
			if (Routing.IsImplicit(shellSection))
				return shellSection.CurrentItem;

			return shellSection;
		}

		// An implicit section gets the title, badge and IsEnabled of its ShellContent, but apps can also set them on the section itself
		static BaseShellItem GetTabValueSource(BaseShellItem tabItem)
		{
			if (tabItem.Parent is ShellSection shellSection && Routing.IsImplicit(shellSection))
				return shellSection;

			return tabItem;
		}

		void TrackBadgeSections()
		{
			UntrackAllBadgeSections();

			if (_shellItem is not IShellItemController shellItemController)
				return;

			foreach (var section in shellItemController.GetItems())
			{
				if (_badgeTrackedSections.Add(section))
				{
					section.PropertyChanged += OnShellSectionBadgePropertyChanged;
				}
			}
		}

		void UntrackAllBadgeSections()
		{
			foreach (var section in _badgeTrackedSections)
			{
				section.PropertyChanged -= OnShellSectionBadgePropertyChanged;
			}
			_badgeTrackedSections.Clear();
		}

		void OnShellSectionBadgePropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
		{
			if (e.PropertyName != BaseShellItem.BadgeTextProperty.PropertyName &&
				e.PropertyName != BaseShellItem.BadgeColorProperty.PropertyName &&
				e.PropertyName != BaseShellItem.BadgeTextColorProperty.PropertyName)
				return;

			if (sender is not ShellSection shellSection || GetTabItem(shellSection) is not BaseShellItem bsi)
				return;

			// Find the matching ViewModel and update it directly
			foreach (var navItem in _mainLevelTabs)
			{
				if (navItem.Data == bsi)
				{
					navItem.BadgeText = shellSection.BadgeText;
					navItem.BadgeBackground = shellSection.BadgeColor?.ToPlatform();
					navItem.BadgeForeground = shellSection.BadgeTextColor?.ToPlatform();
					return;
				}

				if (navItem.MenuItemsSource is not null)
				{
					foreach (var subItem in navItem.MenuItemsSource)
					{
						if (subItem.Data == bsi)
						{
							subItem.BadgeText = bsi.BadgeText;
							subItem.BadgeBackground = bsi.BadgeColor?.ToPlatform();
							subItem.BadgeForeground = bsi.BadgeTextColor?.ToPlatform();
							return;
						}
					}
				}
			}
		}

		void UpdateSearchHandler()
		{
			if (VirtualView.Parent is not Shell shell)
				return;

			if (PlatformView is not NavigationView mauiNavView)
				return;

			var newSearchHandler = shell.GetEffectiveValue<SearchHandler?>(Shell.SearchHandlerProperty, null);
			if (newSearchHandler != _currentSearchHandler)
			{
				if (_currentSearchHandler is not null)
				{
					_currentSearchHandler.PropertyChanged -= OnCurrentSearchHandlerPropertyChanged;
					_currentSearchHandler.ShowSoftInputRequested -= OnShowSoftInputRequested;
					_currentSearchHandler.HideSoftInputRequested -= OnHideSoftInputRequested;
					_currentSearchHandler.SetIsFocused(false);
				}

				_currentSearchHandler = newSearchHandler;

				var autoSuggestBox = mauiNavView.AutoSuggestBox;
				if (_currentSearchHandler is not null)
				{
					if (autoSuggestBox == null)
					{
						autoSuggestBox = new Microsoft.UI.Xaml.Controls.AutoSuggestBox() { Width = 300 };
						autoSuggestBox.TextChanged += OnSearchBoxTextChanged;
						autoSuggestBox.QuerySubmitted += OnSearchBoxQuerySubmitted;
						autoSuggestBox.SuggestionChosen += OnSearchBoxSuggestionChosen;
						autoSuggestBox.GotFocus += OnSearchBoxGotFocus;
						autoSuggestBox.LostFocus += OnSearchBoxLostFocus;
						autoSuggestBox.Loaded += AutoSuggestBoxOnLoaded;
						mauiNavView.AutoSuggestBox = autoSuggestBox;
					}

					autoSuggestBox.PlaceholderText = _currentSearchHandler.Placeholder;
					autoSuggestBox.IsEnabled = _currentSearchHandler.IsSearchEnabled;
					_currentSearchHandler.ShowSoftInputRequested += OnShowSoftInputRequested;
					_currentSearchHandler.HideSoftInputRequested += OnHideSoftInputRequested;
					UpdateShowsResults();
					autoSuggestBox.ItemTemplate = _currentSearchHandler.ItemTemplate is null ? null : (UI.Xaml.DataTemplate)WApp.Current.Resources["SearchHandlerItemTemplate"];
					autoSuggestBox.UpdateTextOnSelect = false;
					autoSuggestBox.UpdateSearchHandlerText(_currentSearchHandler);
					autoSuggestBox.UpdateSearchHandlerPlaceholder(_currentSearchHandler);
					autoSuggestBox.UpdateSearchHandlerIsEnabled(_currentSearchHandler);
					autoSuggestBox.UpdateSearchHandlerCharacterSpacing(_currentSearchHandler);
					autoSuggestBox.UpdateSearchHandlerFont(_currentSearchHandler, this.GetRequiredService<IFontManager>());
					autoSuggestBox.UpdateSearchHandlerTextColor(_currentSearchHandler);
					autoSuggestBox.UpdateSearchHandlerPlaceholderColor(_currentSearchHandler);
					autoSuggestBox.UpdateSearchHandlerCancelButtonColor(_currentSearchHandler);
					autoSuggestBox.UpdateSearchHandlerBackground(_currentSearchHandler);
					autoSuggestBox.UpdateSearchHandlerVerticalTextAlignment(_currentSearchHandler);
					autoSuggestBox.UpdateSearchHandlerHorizontalTextAlignment(_currentSearchHandler);
					_currentSearchHandler.PropertyChanged += OnCurrentSearchHandlerPropertyChanged;
					autoSuggestBox.Visibility = _currentSearchHandler.SearchBoxVisibility == SearchBoxVisibility.Hidden ? Microsoft.UI.Xaml.Visibility.Collapsed : Microsoft.UI.Xaml.Visibility.Visible;
					if (_currentSearchHandler.SearchBoxVisibility != SearchBoxVisibility.Hidden)
					{
						if (_currentSearchHandler.SearchBoxVisibility == SearchBoxVisibility.Expanded)
						{
							// TODO: Expand search
						}
						else
						{
							// TODO: Collapse search
						}
					}

					UpdateQueryIcon();

					// The native textbox can retain focus while the search handler changes.
					_currentSearchHandler.SetIsFocused(
						autoSuggestBox.FocusState != FocusState.Unfocused ||
						autoSuggestBox.GetFirstDescendant<TextBox>() is { FocusState: not FocusState.Unfocused });
				}
				else
				{
					// there is no current search handler, so hide the autoSuggestBox
					autoSuggestBox?.Visibility = UI.Xaml.Visibility.Collapsed;
				}
			}
		}

		void AutoSuggestBoxOnLoaded(object sender, RoutedEventArgs e)
		{
			if (VirtualView is null || _currentSearchHandler is null || PlatformView is not NavigationView mauiNavView)
			{
				return;
			}

			mauiNavView.AutoSuggestBox.UpdateSearchHandlerCancelButtonColor(_currentSearchHandler);
		}

		void OnSearchBoxGotFocus(object sender, RoutedEventArgs e)
		{
			_currentSearchHandler?.SetIsFocused(true);
		}

		void OnSearchBoxLostFocus(object sender, RoutedEventArgs e)
		{
			_currentSearchHandler?.SetIsFocused(false);
		}

		void OnShowSoftInputRequested(object? sender, EventArgs e)
		{
			if (PlatformView is not NavigationView mauiNavView || mauiNavView.AutoSuggestBox is not { } autoSuggestBox)
				return;

			autoSuggestBox.Focus(FocusState.Programmatic);
		}

		void OnHideSoftInputRequested(object? sender, EventArgs e)
		{
			if (PlatformView is not NavigationView mauiNavView || mauiNavView.AutoSuggestBox is not { } autoSuggestBox)
				return;

			if (!autoSuggestBox.IsEnabled)
				return;

			var isTabStop = autoSuggestBox.IsTabStop;
			autoSuggestBox.IsTabStop = false;
			autoSuggestBox.IsEnabled = false;
			autoSuggestBox.IsEnabled = true;
			autoSuggestBox.IsTabStop = isTabStop;
		}

		void OnSearchBoxTextChanged(Microsoft.UI.Xaml.Controls.AutoSuggestBox sender, Microsoft.UI.Xaml.Controls.AutoSuggestBoxTextChangedEventArgs args)
		{
			if (_currentSearchHandler == null)
				return;

			if (args.Reason != Microsoft.UI.Xaml.Controls.AutoSuggestionBoxTextChangeReason.ProgrammaticChange)
			{
				_currentSearchHandler.Query = sender.Text;
			}
		}

		void OnSearchBoxSuggestionChosen(Microsoft.UI.Xaml.Controls.AutoSuggestBox sender, Microsoft.UI.Xaml.Controls.AutoSuggestBoxSuggestionChosenEventArgs args)
		{
			if (_currentSearchHandler == null)
				return;

			object selectedItem = args.SelectedItem;

			if (selectedItem is ItemTemplateContext itemTemplateContext)
				selectedItem = itemTemplateContext.Item;

			// Currently the search handler on each platform clears out the text when an answer is chosen
			// Ideally we'd have a "TextMemberPath" property that could bind to a property in the item source
			// to indicate what to display
			if (String.IsNullOrEmpty(sender.TextMemberPath))
				sender.Text = String.Empty;

			((ISearchHandlerController)_currentSearchHandler).ItemSelected(selectedItem);

		}

		void OnSearchBoxQuerySubmitted(Microsoft.UI.Xaml.Controls.AutoSuggestBox sender, Microsoft.UI.Xaml.Controls.AutoSuggestBoxQuerySubmittedEventArgs args)
		{
			if (_currentSearchHandler == null)
				return;

			((ISearchHandlerController)_currentSearchHandler).QueryConfirmed();
		}

		object? CreateSearchHandlerItemsSource()
		{
			if (_currentSearchHandler == null)
				return null;

			var itemsSource = _currentSearchHandler.ItemsSource;
			var itemTemplate = _currentSearchHandler.ItemTemplate;

			if (itemTemplate is not null && itemsSource is not null)
			{
				return TemplatedItemSourceFactory.Create(itemsSource, itemTemplate, _currentSearchHandler,
				null, null, null, MauiContext);
			}
			else
			{
				return itemsSource;
			}
		}

		void UpdateShowsResults()
		{
			if (_currentSearchHandler is null)
				return;

			if (PlatformView is not NavigationView mauiNavView || mauiNavView.AutoSuggestBox is null)
				return;

			mauiNavView.AutoSuggestBox.ItemsSource =
				_currentSearchHandler.ShowsResults
					? CreateSearchHandlerItemsSource()
					: null;
		}

		void OnShellItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			if (_mainLevelTabs == null || sender is not ShellSection shellSection)
			{
				return;
			}

			if (e.PropertyName == nameof(ShellSection.CurrentItem) && Routing.IsImplicit(shellSection))
			{
				// This event can still arrive while the handler disconnects, and then its own VirtualView and PlatformView throw
				var handler = (IElementHandler)this;
				if (handler.VirtualView is not null && handler.PlatformView is not null && _trackedShellSections.Contains(shellSection))
					MapMenuItems();
				return;
			}

			if (GetTabItem(shellSection) is not BaseShellItem tabItem)
			{
				return;
			}

			for (int i = 0; i < _mainLevelTabs.Count; i++)
			{
				if (_mainLevelTabs[i].Data != tabItem)
				{
					continue;
				}

				switch (e.PropertyName)
				{
					case nameof(BaseShellItem.IsEnabled):
						_mainLevelTabs[i].IsEnabled = shellSection.IsEnabled;
						break;
					case nameof(BaseShellItem.Title):
						_mainLevelTabs[i].Content = shellSection.Title;
						break;
					case var propertyName when propertyName == AutomationProperties.IsInAccessibleTreeProperty.PropertyName:
						_mainLevelTabs[i].AccessibilityView =
							(bool?)tabItem.GetValue(AutomationProperties.IsInAccessibleTreeProperty) == false
								? AccessibilityView.Raw
								: AccessibilityView.Content;
						break;
				}
				return;
			}
		}

		void OnCurrentSearchHandlerPropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			if (_currentSearchHandler is null)
				return;

			if (PlatformView is not NavigationView mauiNavView)
				return;

			var autoSuggestBox = mauiNavView.AutoSuggestBox;
			switch (e.PropertyName)
			{
				case nameof(SearchHandler.Query):
				case nameof(SearchHandler.TextTransform):
					autoSuggestBox.UpdateSearchHandlerText(_currentSearchHandler);
					break;
				case nameof(SearchHandler.Placeholder):
					autoSuggestBox.UpdateSearchHandlerPlaceholder(_currentSearchHandler);
					break;
				case nameof(SearchHandler.IsSearchEnabled):
					autoSuggestBox.UpdateSearchHandlerIsEnabled(_currentSearchHandler);
					break;
				case nameof(SearchHandler.ItemsSource):
					UpdateShowsResults();
					break;
				case nameof(SearchHandler.TextColor):
					autoSuggestBox.UpdateSearchHandlerTextColor(_currentSearchHandler);
					break;
				case nameof(SearchHandler.PlaceholderColor):
					autoSuggestBox.UpdateSearchHandlerPlaceholderColor(_currentSearchHandler);
					break;
				case nameof(SearchHandler.CancelButtonColor):
					autoSuggestBox.UpdateSearchHandlerCancelButtonColor(_currentSearchHandler);
					break;
				case nameof(SearchHandler.BackgroundColor):
					autoSuggestBox.UpdateSearchHandlerBackground(_currentSearchHandler);
					break;
				case nameof(SearchHandler.CharacterSpacing):
					autoSuggestBox.UpdateSearchHandlerCharacterSpacing(_currentSearchHandler);
					break;
				case nameof(SearchHandler.HorizontalTextAlignment):
					autoSuggestBox.UpdateSearchHandlerHorizontalTextAlignment(_currentSearchHandler);
					break;
				case nameof(SearchHandler.VerticalTextAlignment):
					autoSuggestBox.UpdateSearchHandlerVerticalTextAlignment(_currentSearchHandler);
					break;
				case nameof(SearchHandler.FontFamily):
				case nameof(SearchHandler.FontSize):
				case nameof(SearchHandler.FontAttributes):
					autoSuggestBox.UpdateSearchHandlerFont(_currentSearchHandler, this.GetRequiredService<IFontManager>());
					break;
				case nameof(SearchHandler.ShowsResults):
					UpdateShowsResults();
					break;
				case nameof(SearchHandler.QueryIcon):
					UpdateQueryIcon();
					break;
					// TODO: ClearIcon and ClearPlaceholderIcon are not supported on Windows
					// (AutoSuggestBox has no built-in clear/placeholder icon API).
					// Tracked in: https://github.com/dotnet/maui/issues/28619
			}
		}

		void UpdateQueryIcon()
		{
			if (PlatformView is not NavigationView mauiNavView)
				return;

			if (_currentSearchHandler != null)
			{
				if (_currentSearchHandler.QueryIcon is FileImageSource fis)
					mauiNavView.AutoSuggestBox.QueryIcon = new BitmapIcon() { UriSource = new Uri("ms-appx:///" + fis.File) };
				else
					mauiNavView.AutoSuggestBox.QueryIcon = new SymbolIcon(Symbol.Find);
			}
		}

		ShellSection? _currentShellSection;

		internal void UpdateTitle()
		{
			MapMenuItems();
		}

		void UpdateCurrentItem()
		{
			if (_currentShellSection == VirtualView.CurrentItem)
				return;

			_currentShellSection?.PropertyChanged -= OnCurrentShellSectionPropertyChanged;

			_currentShellSection = VirtualView.CurrentItem;

			if (VirtualView.CurrentItem != null)
			{
				_shellSectionHandler ??= (ShellSectionHandler)VirtualView.CurrentItem.ToHandler(MauiContext!);

				if (PlatformView is NavigationView navView &&
					_shellSectionHandler.PlatformView != (FrameworkElement)navView.Content)
				{
					navView.Content = _shellSectionHandler.PlatformView;
				}

				if (_shellSectionHandler.VirtualView != VirtualView.CurrentItem)
					_shellSectionHandler.SetVirtualView(VirtualView.CurrentItem);
			}

			UpdateSearchHandler();

			MapMenuItems();

			_currentShellSection?.PropertyChanged += OnCurrentShellSectionPropertyChanged;
		}

		void OnCurrentShellSectionPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
		{
			if (_mainLevelTabs == null)
				return;

			var currentItem = VirtualView.CurrentItem.CurrentItem;
			NavigationViewItemViewModel? navigationViewItemViewModel = null;

			foreach (var item in _mainLevelTabs)
			{
				if (item.Data == currentItem)
				{
					navigationViewItemViewModel = item;
					break;
				}

				if (item.MenuItemsSource != null)
				{
					foreach (var subItem in item.MenuItemsSource)
					{
						if (subItem.Data == currentItem)
						{
							navigationViewItemViewModel = subItem;
							break;
						}

					}
				}

				if (navigationViewItemViewModel != null)
					break;
			}

			if (navigationViewItemViewModel != null &&
				PlatformView is NavigationView navView &&
				navView.SelectedItem != navigationViewItemViewModel)
			{
				navView.SelectedItem = navigationViewItemViewModel;
			}
		}

		void UpdateTabBarVisibility(IShellItemController item)
		{
			if (PlatformView is not MauiNavigationView mauiNavView)
			{
				return;
			}

			var paneDisplayMode = GetNavigationViewPaneDisplayMode(item);

			if (mauiNavView.PaneDisplayMode != paneDisplayMode)
			{
				mauiNavView.PaneDisplayMode = paneDisplayMode;
			}

			mauiNavView.PinPaneDisplayModeTo = paneDisplayMode;
		}

		public static void MapTabBarIsVisible(ShellItemHandler handler, ShellItem item)
		{
			handler.UpdateTabBarVisibility(item);
			handler.UpdateValue(nameof(Element.AutomationId));
		}

		NavigationViewPaneDisplayMode GetNavigationViewPaneDisplayMode(IShellItemController shellItemController)
		{
			return shellItemController.ShowTabs || _currentSearchHandler is not null ?
				NavigationViewPaneDisplayMode.Top :
				NavigationViewPaneDisplayMode.LeftMinimal;
		}

		public static void MapTitle(ShellItemHandler handler, ShellItem item)
		{
			handler.UpdateTitle();
		}

		public static void MapCurrentItem(ShellItemHandler handler, ShellItem item)
		{
			handler.UpdateCurrentItem();
		}

		void IAppearanceObserver.OnAppearanceChanged(ShellAppearance appearance)
		{
			if (appearance is IShellAppearanceElement a)
			{
				_shellAppearanceElement = a;
				// This means the template hasn't been applied yet
				if (PlatformView is MauiNavigationView mauiNavView && mauiNavView.TopNavArea is null)
				{
					mauiNavView.OnApplyTemplateFinished += OnApplyTemplateFinished;
				}

				UpdateAppearance(_shellAppearanceElement);
			}
		}

		protected virtual void UpdateAppearance(IShellAppearanceElement appearance)
		{
			if (_shellAppearanceElement is null)
				return;

			if (PlatformView is not MauiNavigationView mauiNavView)
				return;

			var backgroundColor = _shellAppearanceElement.EffectiveTabBarBackgroundColor?.AsPaint();
			var foregroundColor = _shellAppearanceElement.EffectiveTabBarForegroundColor?.AsPaint();
			var unselectedColor = _shellAppearanceElement.EffectiveTabBarUnselectedColor?.AsPaint();
			var titleColor = _shellAppearanceElement.EffectiveTabBarTitleColor?.AsPaint();
			var disabledColor = _shellAppearanceElement.EffectiveTabBarDisabledColor?.AsPaint();

			mauiNavView.UpdateTopNavAreaBackground(backgroundColor);
			mauiNavView.UpdateTopNavigationViewItemUnselectedColor(unselectedColor);
			mauiNavView.UpdateTopNavigationViewItemTextSelectedColor(titleColor ?? foregroundColor, disabledColor);
			mauiNavView.UpdateTopNavigationViewItemTextColor(unselectedColor, disabledColor);
			mauiNavView.UpdateTopNavigationViewItemSelectedColor(foregroundColor ?? titleColor);
			mauiNavView.UpdateTopNavigationViewItemDisabledColor(disabledColor);
		}

		void OnApplyTemplateFinished(object? sender, EventArgs e)
		{
			if (PlatformView is MauiNavigationView mauiNavView)
				mauiNavView.OnApplyTemplateFinished -= OnApplyTemplateFinished;

			if (_shellAppearanceElement is not null)
				UpdateAppearance(_shellAppearanceElement);
		}
	}
}
