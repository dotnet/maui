using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using WApp = Microsoft.UI.Xaml.Application;
using WBrush = Microsoft.UI.Xaml.Media.Brush;
using WContentPresenter = Microsoft.UI.Xaml.Controls.ContentPresenter;
using WFrame = Microsoft.UI.Xaml.Controls.Frame;
using WPage = Microsoft.UI.Xaml.Controls.Page;
using WSolidColorBrush = Microsoft.UI.Xaml.Media.SolidColorBrush;

namespace Microsoft.Maui.Controls
{
	public partial class TabbedPage : ICoveredTabAppearanceMapping
	{
		const string SelectionIndicatorForegroundKey = "NavigationViewSelectionIndicatorForeground";
		static readonly ConditionalWeakTable<MauiNavigationView, TabbedPage> s_tabOwners = new();
		static readonly ConditionalWeakTable<MauiNavigationView, TabbedPage> s_coveredTabItemsOwners = new();

		MauiNavigationView? _navigationView;
		NavigationRootManager? _navigationRootManager;
		WFrame? _navigationFrame;
		bool _connectedToHandler;
		bool _hasDisappeared;
		bool _waitingForNavigationTemplate;
		bool _mappingInitialBarBackground;
		bool _replayingAdaptiveBackground;
		bool _skipReplayedBarBackgroundColor;
		string? _replayedTabColor;
		string? _capturingTabAppearanceProperty;
		Action<string>? _stageCoveredTabAppearance;
		List<string>? _pendingTabAppearanceMappings;
		HashSet<string>? _pendingTabAppearanceRefreshes;
		(StackPanel Area, object? Value)? _pendingSelectionIndicator;
		(StackPanel Area, string Property, Dictionary<string, object?> Resources)? _pendingTabText;
		(StackPanel Area, string Property, TabBarDisplayModeExtensions.BackgroundSnapshot Background)? _pendingTabBackground;
		WBrush? _mappedAdaptiveTopBackground;
		TabBarDisplayModeExtensions.PaneSnapshot? _paneBeforeOptIn;
		TabBarDisplayModeExtensions.SidebarAppearanceSnapshot? _sidebarAppearanceBeforeOptIn;
		(StackPanel Area, TabBarDisplayModeExtensions.BackgroundSnapshot Background, Brush? Paint, Color? Color)? _topBackgroundBeforeOptIn;
		(StackPanel Area, TabBarDisplayModeExtensions.ForegroundSnapshot Foreground)? _topForegroundBeforeOptIn;
		ConditionalWeakTable<NavigationViewItemViewModel, IconForegroundSnapshot>? _iconForegroundsBeforeOptIn;
		Page? _displayedPage;
		ObservableCollection<NavigationViewItemViewModel>? _tabItems;
		WFrame NavigationFrame => _navigationFrame ?? throw new ArgumentNullException(nameof(NavigationFrame));
		IMauiContext MauiContext => this.Handler?.MauiContext ?? throw new InvalidOperationException("MauiContext cannot be null here");

		FrameworkElement CreatePlatformView()
		{
			_navigationFrame = new WFrame();
			if (this.FindParentOfType<FlyoutPage>() != null)
			{
				_navigationView = new MauiNavigationView()
				{
					Content = _navigationFrame,
					PaneDisplayMode = NavigationViewPaneDisplayMode.Top,
					IsBackButtonVisible = NavigationViewBackButtonVisible.Collapsed,
					IsSettingsVisible = false,
					IsPaneToggleButtonVisible = false
				};

				// Unset styles set by parent NavigationView
				_navigationView.SetApplicationResource("NavigationViewMinimalHeaderMargin", null);
				_navigationView.SetApplicationResource("NavigationViewHeaderMargin", null);
				_navigationView.SetApplicationResource("NavigationViewContentMargin", null);
				_navigationView.SetApplicationResource("NavigationViewMinimalContentMargin", null);

				s_tabOwners.Add(_navigationView, this);
				return _navigationView;
			}

			_navigationRootManager = MauiContext.GetNavigationRootManager();
			return _navigationFrame;
		}

		private void OnPagePropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName == Page.IconImageSourceProperty.PropertyName)
			{
				if (sender is Page page)
				{
					//Find the corresponding ViewModel for the triggering Page
					if (Handler?.MauiContext is not null && _navigationView?.MenuItemsSource is IList<NavigationViewItemViewModel> menuItems)
					{
						foreach (var item in menuItems)
						{
							if (item.Data == page)
							{
								item.Icon = page.IconImageSource?.ToIconSource(Handler.MauiContext)?.CreateIconElement();
								item.IconColor = (page.IconImageSource as FontImageSource)?.Color?.AsPaint()?.ToPlatform();
								break;
							}
						}
					}
				}
			}
		}

		static FrameworkElement? OnCreatePlatformView(ViewHandler<ITabbedView, FrameworkElement> arg)
		{
			if (arg.VirtualView is TabbedPage tabbedPage)
				return tabbedPage.CreatePlatformView();

			return null;
		}

		private protected override void OnHandlerChangedCore()
		{
			base.OnHandlerChangedCore();

			if (Handler != null)
				OnHandlerConnected();
		}

		partial void OnHandlerChangingPartial(HandlerChangingEventArgs args)
		{
			OnHandlerDisconnected((ElementHandler?)(args?.OldHandler));
		}

		void OnHandlerConnected()
		{
			if (_connectedToHandler)
				return;

			_connectedToHandler = true;

			if (this.HasAppeared)
				OnTabbedPageAppearing(this, EventArgs.Empty);
			if (!_connectedToHandler)
				return;

			Appearing += OnTabbedPageAppearing;
			Disappearing += OnTabbedPageDisappearing;
			NavigationFrame.Navigated += OnNavigated;
			foreach (var child in Children)
			{
				child.PropertyChanged += OnPagePropertyChanged;
			}

			// If CreatePlatformView didn't set the NavigationView then that means we are using the
			// WindowRootView for our tabs
			if (_navigationView == null)
			{
				SetupNavigationLocals();
			}
			else
			{
				SetupNavigationView();
			}

			if (_navigationView == null && _navigationRootManager?.RootView is WindowRootView wrv)
			{
				wrv.ContentChanged += OnContentChanged;

				void OnContentChanged(object? sender, EventArgs e)
				{
					SetupNavigationLocals();

					if (_navigationView != null)
						wrv.ContentChanged -= OnContentChanged;
				}
			}

			void SetupNavigationLocals()
			{
				_navigationRootManager = MauiContext?.GetNavigationRootManager();
				_navigationView = (_navigationRootManager?.RootView as WindowRootView)?.NavigationViewControl;
				SetupNavigationView();
			}
		}

		void OnHandlerDisconnected(ElementHandler? elementHandler)
		{
			if (!_connectedToHandler)
				return;

			_connectedToHandler = false;
			if (_navigationView != null)
			{
				_navigationView.OnApplyTemplateFinished -= OnApplyTemplateFinished;
				_navigationView.SizeChanged -= OnNavigationViewSizeChanged;
			}

			if (_navigationFrame is not null)
			{
				_navigationFrame.Navigated -= OnNavigated;
			}

			Appearing -= OnTabbedPageAppearing;
			Disappearing -= OnTabbedPageDisappearing;
			foreach (var child in Children)
			{
				child.PropertyChanged -= OnPagePropertyChanged;
			}
			if (_navigationView != null)
				_navigationView.SelectionChanged -= OnSelectedMenuItemChanged;

			OnTabbedPageDisappearing(this, EventArgs.Empty);
			if (_navigationView is { } navigationView &&
				s_coveredTabItemsOwners.TryGetValue(navigationView, out var coveredOwner) && ReferenceEquals(coveredOwner, this))
				s_coveredTabItemsOwners.Remove(navigationView);
			_hasDisappeared = false;
			_waitingForNavigationTemplate = false;

			_navigationView = null;
			_navigationRootManager = null;
			_navigationFrame = null;
			_displayedPage = null;
			_tabItems = null;
			_paneBeforeOptIn = null;
			_sidebarAppearanceBeforeOptIn = null;
			_topBackgroundBeforeOptIn = null;
			_topForegroundBeforeOptIn = null;
			_iconForegroundsBeforeOptIn = null;
			_pendingTabAppearanceMappings = null;
			_pendingTabAppearanceRefreshes = null;
			_pendingSelectionIndicator = null;
			_pendingTabText = null;
			_pendingTabBackground = null;
			_mappedAdaptiveTopBackground = null;
		}

		void OnTabbedPageAppearing(object? sender, EventArgs e)
		{
			_hasDisappeared = false;
			if (_navigationView is { } navigationView && Handler is { } handler)
			{
				if (TabBarDisplayMode == TabBarDisplayMode.Default)
				{
					s_tabOwners.TryGetValue(navigationView, out var originalOwner);
					SetLegacyTabPaneMode(navigationView);
					if (!StillAppearing())
						return;
					if (_paneBeforeOptIn is not null)
					{
						// Restore the old pane before a new app mapping can customize it.
						s_tabOwners.AddOrUpdate(navigationView, this);
						ApplyTabBarDisplayMode(navigationView, handler);
						if (!ReferenceEquals(Handler, handler) || GetActiveTabNavigationView() != navigationView)
							return;
					}
					if (_pendingTabAppearanceMappings is not null)
					{
						// Claim the shared view before replay, but let app ItemsSource mappings
						// run last, as they did when the covered updates were applied immediately.
						s_tabOwners.AddOrUpdate(navigationView, this);
						ReplayPendingTabAppearance(handler, navigationView);
						if (!ReferenceEquals(Handler, handler) || GetActiveTabNavigationView() != navigationView)
							return;
					}

					bool StillAppearing()
					{
						if (!ReferenceEquals(Handler, handler) || !ReferenceEquals(_navigationView, navigationView) || _hasDisappeared)
							return false;

						s_tabOwners.TryGetValue(navigationView, out var owner);
						return ReferenceEquals(owner, originalOwner) || ReferenceEquals(owner, this);
					}
				}
				else
				{
					_pendingTabAppearanceMappings = null;
					_pendingTabAppearanceRefreshes = null;
					_pendingSelectionIndicator = null;
					_pendingTabText = null;
					_pendingTabBackground = null;
				}

				// Re-sync this page's children before restoring selection on the shared view.
				UpdateMappedItemsSource(navigationView);
				if (!ReferenceEquals(Handler, handler) || GetActiveTabNavigationView() != navigationView)
					return;

				handler.UpdateValue(nameof(TabBarDisplayMode));
				if (!ReferenceEquals(Handler, handler) || GetActiveTabNavigationView() != navigationView)
					return;

				// Restore the correct selection when this TabbedPage re-appears (e.g. after
				// navigating back from another TabbedPage pushed onto the NavigationPage stack).
				if (navigationView.MenuItemsSource is IList<NavigationViewItemViewModel> items)
				{
					foreach (var item in items)
					{
						if (item.Data == CurrentPage)
						{
							navigationView.SelectedItem = item;
							break;
						}
					}
				}
			}
		}

		void UpdateMappedItemsSource(MauiNavigationView navigationView)
		{
			if (_hasDisappeared || Handler is not { } handler)
				return;

			// The view is shared, and app mappers can replace its items with any source.
			// Track which page mapped the view rather than inferring ownership from those items.
			s_tabOwners.AddOrUpdate(navigationView, this);
			s_coveredTabItemsOwners.Remove(navigationView);
			handler.UpdateValue(nameof(TabbedPage.ItemsSource));
		}

		bool OwnsNavigationView(MauiNavigationView navigationView) =>
			s_tabOwners.TryGetValue(navigationView, out var owner) && ReferenceEquals(owner, this);

		void OnTabbedPageDisappearing(object? sender, EventArgs e)
		{
			_hasDisappeared = true;
			if (_navigationView is { } navigationView && OwnsNavigationView(navigationView))
			{
				var paneBeforeOptIn = _paneBeforeOptIn;
				if (TabBarDisplayMode == TabBarDisplayMode.Default &&
					navigationView.MenuItemsSource is ObservableCollection<NavigationViewItemViewModel> items)
				{
					_tabItems = items;
					s_coveredTabItemsOwners.AddOrUpdate(navigationView, this);
				}
				else
					s_coveredTabItemsOwners.Remove(navigationView);
				s_tabOwners.Remove(navigationView);
				// Clear stale selection so the NavigationView does not ghost-show this
				// TabbedPage's selected tab when another TabbedPage takes over the view.
				navigationView.SelectedItem = null;
				// Native property callbacks can synchronously hand the shared view to a page.
				if (HasTabOwner())
					return;
				RestoreSidebarAppearance();
				if (HasTabOwner())
					return;
				RestoreTopBackground(navigationView);
				if (HasTabOwner())
					return;
				RestoreTopForeground(navigationView, () => !HasTabOwner());
				if (HasTabOwner())
					return;
				navigationView.PinPaneDisplayModeTo = null;
				navigationView.PaneDisplayMode = NavigationViewPaneDisplayMode.LeftMinimal;
				if (!HasTabOwner() && paneBeforeOptIn is { } pane)
				{
					pane.RestoreToggle();
					if (!HasTabOwner())
						pane.RestoreOpen(closeForNavigation: true);
				}

				bool HasTabOwner() => s_tabOwners.TryGetValue(navigationView, out _);
			}
		}

		void OnApplyTemplateFinished(object? sender, EventArgs e)
		{
			if (!ReferenceEquals(sender, _navigationView))
				return;

			if (_waitingForNavigationTemplate)
			{
				_waitingForNavigationTemplate = false;
				UpdateValuesWaitingForNavigationView();
			}
			else if (TabBarDisplayMode != TabBarDisplayMode.Default && GetActiveTabNavigationView() is not null)
				Handler?.UpdateValue(nameof(TabBarDisplayMode));
		}

		void OnNavigationViewSizeChanged(object sender, SizeChangedEventArgs e)
		{
			if (GetActiveTabNavigationView() is not null)
			{
				if (TabBarDisplayMode == TabBarDisplayMode.Automatic &&
					TabBarDisplayModeExtensions.GetTabPaneDisplayMode(TabBarDisplayMode, e.PreviousSize.Width) !=
					TabBarDisplayModeExtensions.GetTabPaneDisplayMode(TabBarDisplayMode, e.NewSize.Width))
					Handler?.UpdateValue(nameof(TabBarDisplayMode));
				this.InvalidateMeasure();
				this.Arrange(new Rect(0, 0, e.NewSize.Width, e.NewSize.Height));
			}
		}

		void SetupNavigationView()
		{
			if (_navigationView is not { } navigationView || Handler is not { } handler)
				return;

			if (TabBarDisplayMode == TabBarDisplayMode.Default)
				SetLegacyTabPaneMode(navigationView);
			else if (!_hasDisappeared)
				ApplyTabBarDisplayMode(navigationView, handler);
			if (!ReferenceEquals(Handler, handler) || !ReferenceEquals(_navigationView, navigationView))
				return;
			navigationView.SizeChanged -= OnNavigationViewSizeChanged;
			navigationView.SizeChanged += OnNavigationViewSizeChanged;

			navigationView.MenuItemTemplate = (UI.Xaml.DataTemplate)WApp.Current.Resources["TabBarNavigationViewMenuItem"];

			navigationView.OnApplyTemplateFinished -= OnApplyTemplateFinished;
			navigationView.OnApplyTemplateFinished += OnApplyTemplateFinished;
			_waitingForNavigationTemplate = navigationView.TopNavArea is null;
			if (!_waitingForNavigationTemplate)
				UpdateValuesWaitingForNavigationView();
		}

		void UpdateValuesWaitingForNavigationView()
		{
			if (_navigationView is not { } navigationView || Handler is not { } handler)
				return;

			if (_hasDisappeared)
			{
				// A late template callback must not claim the visible page's navigation view.
				navigationView.SelectionChanged += OnSelectedMenuItemChanged;
				return;
			}

			if (TabBarDisplayMode == TabBarDisplayMode.Default)
			{
				UpdateInitialBarBackground(handler, nameof(BarBackground));
				UpdateMappedItemsSource(navigationView);
				UpdateMappedTabColor(nameof(BarTextColor));
				UpdateMappedTabColor(nameof(SelectedTabColor));
				UpdateMappedTabColor(nameof(UnselectedTabColor));
			}
			else
				UpdateMappedItemsSource(navigationView);
			if (ReferenceEquals(Handler, handler) && GetActiveTabNavigationView() == navigationView)
				handler.UpdateValue(nameof(TabBarDisplayMode));

			if (!ReferenceEquals(Handler, handler) || !ReferenceEquals(_navigationView, navigationView))
				return;

			navigationView.SelectionChanged += OnSelectedMenuItemChanged;

			if (navigationView.SelectedItem is NavigationViewItemViewModel vm && vm.Data != CurrentPage)
			{
				Handler?.UpdateValue(nameof(TabbedPage.CurrentPage));
			}
			else
				NavigateToPage(CurrentPage);
		}

		void UpdateInitialBarBackground(IElementHandler handler, string property)
		{
			_mappingInitialBarBackground = true;
			try
			{
				handler.UpdateValue(property);
			}
			finally
			{
				_mappingInitialBarBackground = false;
			}
		}

		void UpdateMappedTabAppearance()
		{
			if (Handler is not { } handler || GetActiveTabNavigationView() is not { } navigationView)
				return;

			var mode = TabBarDisplayMode;
			bool wasReplaying = _replayingAdaptiveBackground;
			_replayingAdaptiveBackground = true;
			try
			{
				handler.UpdateValue(nameof(BarBackground));
				if (StillReplaying())
				{
					// The framework's two background mappings do the same work. Run the
					// color mapping's customizations without repainting over the brush mapping.
					_skipReplayedBarBackgroundColor = true;
					try
					{
						handler.UpdateValue(nameof(BarBackgroundColor));
					}
					finally
					{
						_skipReplayedBarBackgroundColor = false;
					}
				}
			}
			finally
			{
				_replayingAdaptiveBackground = wasReplaying;
			}
			if (!StillReplaying())
				return;

			CaptureIconForegrounds(navigationView);
			var iconForegrounds = _iconForegroundsBeforeOptIn;
			// A replay must not turn changes since the last mapping into values to undo.
			_topForegroundBeforeOptIn?.Foreground.PreserveLiveValues();
			// Replay text (including tab-color fallbacks) once so later mappings don't overwrite app text customizations.
			var textInputs = GetTabTextInputs();
			UpdateMappedTabColor(nameof(BarTextColor), replayAdaptiveAppearance: true);
			if (!StillReplayingColors())
				return;
			bool completedReplay = textInputs == GetTabTextInputs();
			var selectedInput = SelectedTabColor;
			UpdateMappedTabColor(nameof(SelectedTabColor), replayAdaptiveAppearance: true);
			if (!StillReplayingColors())
				return;
			completedReplay &= Equals(selectedInput, SelectedTabColor);
			var unselectedInput = UnselectedTabColor;
			UpdateMappedTabColor(nameof(UnselectedTabColor), replayAdaptiveAppearance: true);
			if (StillReplayingColors() && completedReplay && Equals(unselectedInput, UnselectedTabColor))
			{
				// A completed adaptive replay also owns the app's adaptive overrides.
				RecordReplayedTabForeground(navigationView);
			}

			bool StillReplaying() => ReferenceEquals(Handler, handler) &&
				GetActiveTabNavigationView() == navigationView && TabBarDisplayMode == mode;
			bool StillReplayingColors() => StillReplaying() && ReferenceEquals(_iconForegroundsBeforeOptIn, iconForegrounds);
		}

		void CaptureIconForegrounds(MauiNavigationView navigationView)
		{
			var previous = _iconForegroundsBeforeOptIn;
			if (navigationView.MenuItemsSource is not IList<NavigationViewItemViewModel> items)
			{
				_iconForegroundsBeforeOptIn = null;
				return;
			}

			var captured = new ConditionalWeakTable<NavigationViewItemViewModel, IconForegroundSnapshot>();
			for (int i = 0; i < items.Count; i++)
			{
				var item = items[i];
				IconForegroundSnapshot? prior = null;
				previous?.TryGetValue(item, out prior);
				captured.AddOrUpdate(item, new(item, prior));
			}
			_iconForegroundsBeforeOptIn = captured;
		}

		void RecordReplayedTabForeground(MauiNavigationView navigationView)
		{
			if (TabBarDisplayMode == TabBarDisplayMode.Default || GetActiveTabNavigationView() != navigationView)
				return;

			_topForegroundBeforeOptIn?.Foreground.RecordAppliedValues();

			if (_iconForegroundsBeforeOptIn is { } snapshots &&
				navigationView.MenuItemsSource is IList<NavigationViewItemViewModel> items)
			{
				for (int i = 0; i < items.Count; i++)
				{
					var item = items[i];
					if (snapshots.TryGetValue(item, out var snapshot))
						snapshot.RecordAppliedValues(item);
				}
			}
		}

		enum TopTabForeground { UnselectedText, SelectedText, Selected, Unselected }

		(Color? Selected, Color? Unselected) GetTabTextInputs() =>
			(BarTextColor ?? SelectedTabColor, BarTextColor ?? UnselectedTabColor);

		Color? GetTopTabForeground(TopTabForeground part) => part switch
		{
			TopTabForeground.UnselectedText => BarTextColor ?? UnselectedTabColor,
			TopTabForeground.SelectedText => BarTextColor ?? SelectedTabColor,
			TopTabForeground.Selected => SelectedTabColor,
			_ => UnselectedTabColor
		};

		bool UpdateAdaptiveTopTabForeground(MauiNavigationView navigationView, Color? color, TopTabForeground part, bool replaying)
		{
			// A newer mapper may have already handled this slot, without leaving adaptive mode.
			if (!StillCurrentColor())
				return true;

			var mode = TabBarDisplayMode;
			var handler = Handler;
			var snapshots = _iconForegroundsBeforeOptIn;
			var area = navigationView.TopNavArea;
			var foreground = _topForegroundBeforeOptIn?.Foreground;
			var brush = color?.AsPaint().ToPlatform();
			if (area is not null && part != TopTabForeground.Unselected)
			{
				if (replaying && (foreground is null || !ReferenceEquals(_topForegroundBeforeOptIn?.Area, area)))
					_topForegroundBeforeOptIn = (area, foreground = new(area, top: true));

				var (start, end) = part switch
				{
					TopTabForeground.UnselectedText => (0, TabBarDisplayModeExtensions.TopSelectedTextStart),
					TopTabForeground.SelectedText => (TabBarDisplayModeExtensions.TopSelectedTextStart, TabBarDisplayModeExtensions.TopIndicatorIndex),
					_ => (TabBarDisplayModeExtensions.TopIndicatorIndex, TabBarDisplayModeExtensions.TopIndicatorIndex + 1)
				};
				for (int i = start; i < end; i++)
				{
					if (replaying && brush is not null)
						foreground!.SetReplayedResource(i, brush);
					else if (brush is not null || !ReferenceEquals(_topForegroundBeforeOptIn?.Area, area) ||
						foreground?.ReleaseReplayedResource(i) != true)
					{
						if (brush is not null && ReferenceEquals(_topForegroundBeforeOptIn?.Area, area))
							foreground?.MarkLiveResourceMapping(i);
						TabBarDisplayModeExtensions.SetTopForegroundResource(area, i, brush);
					}
					if (!StillUpdating())
						return false;
					if (!StillCurrentColor())
						return true;
				}
				area.RefreshThemeResources();
				if (!StillUpdating())
					return false;
				if (!StillCurrentColor())
					return true;
			}

			if (navigationView.MenuItemsSource is IList<NavigationViewItemViewModel> items)
			{
				for (int i = 0; i < items.Count; i++)
				{
					var item = items[i];
					IconForegroundSnapshot? snapshot = null;
					snapshots?.TryGetValue(item, out snapshot);
					bool iconMapping = part is TopTabForeground.Selected or TopTabForeground.Unselected;
					if (iconMapping)
						snapshot?.CaptureNativeIcon(item);
					var value = snapshot is null ? brush : snapshot.GetValueToApply(item, part, brush, replaying);
					if (iconMapping)
						snapshot?.RecordNativeIconMapping(item, part, value);
					switch (part)
					{
						case TopTabForeground.UnselectedText:
							item.UnselectedTitleColor = value;
							break;
						case TopTabForeground.SelectedText:
							item.SelectedTitleColor = value;
							break;
						case TopTabForeground.Selected:
						case TopTabForeground.Unselected:
							item.SetTabForegroundAndNotify(part == TopTabForeground.Selected, value);
							break;
					}
					if (!StillUpdating() || !ReferenceEquals(navigationView.MenuItemsSource, items))
						return false;
					if (!StillCurrentColor())
						return true;
					if (iconMapping)
					{
						// A Foreground notification can leave adaptive mode before the native write.
						item.UpdateIconForeground();
						if (!StillUpdating() || !ReferenceEquals(navigationView.MenuItemsSource, items))
							return false;
						if (!StillCurrentColor())
							return true;
						snapshot?.CompleteNativeIconMapping(item, item.IsSelected ? SelectedTabColor : UnselectedTabColor);
						if (!StillUpdating() || !ReferenceEquals(navigationView.MenuItemsSource, items))
							return false;
						if (!StillCurrentColor())
							return true;
					}
				}
			}
			return true;

			bool StillUpdating() => ReferenceEquals(Handler, handler) &&
				GetActiveTabNavigationView() == navigationView && TabBarDisplayMode == mode &&
				ReferenceEquals(_iconForegroundsBeforeOptIn, snapshots) && ReferenceEquals(navigationView.TopNavArea, area) &&
				ReferenceEquals(_topForegroundBeforeOptIn?.Foreground, foreground);
			bool StillCurrentColor() => Equals(color, GetTopTabForeground(part));
		}

		sealed class IconForegroundSnapshot
		{
			readonly WeakReference<object>? _data;
			WBrush? _selected;
			WBrush? _unselected;
			WBrush? _selectedTitle;
			WBrush? _unselectedTitle;
			TabBarDisplayModeExtensions.AppliedValue _appliedSelected;
			TabBarDisplayModeExtensions.AppliedValue _appliedUnselected;
			TabBarDisplayModeExtensions.AppliedValue _appliedSelectedTitle;
			TabBarDisplayModeExtensions.AppliedValue _appliedUnselectedTitle;
			bool _hasAppliedValues;
			int _replayedMask;
			int _liveMask;
			Microsoft.UI.Xaml.Controls.IconElement? _nativeIcon;
			TabBarDisplayModeExtensions.LocalValueSnapshot? _nativeIconForeground;
			TabBarDisplayModeExtensions.AppliedValue _appliedNativeIconForeground;
			bool _hasAppliedNativeIconForeground;

			static DependencyProperty IconForegroundProperty => Microsoft.UI.Xaml.Controls.IconElement.ForegroundProperty;

			internal IconForegroundSnapshot(NavigationViewItemViewModel item, IconForegroundSnapshot? prior)
			{
				_data = item.DataReference;
				if (prior is not { _hasAppliedValues: true } || !prior.IsFor(_data))
					prior = null;
				_selected = prior is not null &&
					prior._appliedSelected.Matches(item.SelectedForeground) ? prior._selected : item.SelectedForeground;
				_unselected = prior is not null &&
					prior._appliedUnselected.Matches(item.UnselectedForeground) ? prior._unselected : item.UnselectedForeground;
				_selectedTitle = prior is not null &&
					prior._appliedSelectedTitle.Matches(item.SelectedTitleColor) ? prior._selectedTitle : item.SelectedTitleColor;
				_unselectedTitle = prior is not null &&
					prior._appliedUnselectedTitle.Matches(item.UnselectedTitleColor) ? prior._unselectedTitle : item.UnselectedTitleColor;
				_replayedMask = prior?._replayedMask ?? 0;
				_liveMask = prior?._liveMask ?? 0;
				if (prior is not null && ReferenceEquals(prior._nativeIcon, item.Icon))
				{
					_nativeIcon = prior._nativeIcon;
					_nativeIconForeground = prior._nativeIconForeground;
					_appliedNativeIconForeground = prior._appliedNativeIconForeground;
					_hasAppliedNativeIconForeground = prior._hasAppliedNativeIconForeground;
				}
				_appliedSelected = new(item.SelectedForeground);
				_appliedUnselected = new(item.UnselectedForeground);
				_appliedSelectedTitle = new(item.SelectedTitleColor);
				_appliedUnselectedTitle = new(item.UnselectedTitleColor);
			}

			internal void RecordAppliedValues(NavigationViewItemViewModel item)
			{
				_appliedSelected = new(item.SelectedForeground);
				_appliedUnselected = new(item.UnselectedForeground);
				_appliedSelectedTitle = new(item.SelectedTitleColor);
				_appliedUnselectedTitle = new(item.UnselectedTitleColor);
				_hasAppliedValues = true;
			}

			internal WBrush? GetValueToApply(NavigationViewItemViewModel item, TopTabForeground part, WBrush? value, bool replaying)
			{
				int bit = 1 << (int)part;
				if (!IsFor(item.DataReference))
					return value;
				if (!replaying)
					_liveMask = value is null ? _liveMask & ~bit : _liveMask | bit;
				if (!replaying && (_replayedMask & bit) == 0)
					return value;

				// Once replayed, a slot keeps its native fallback across live updates and repeated clears.
				_replayedMask |= bit;
				_hasAppliedValues = true;

				return part switch
				{
					TopTabForeground.UnselectedText =>
						GetValue(item.UnselectedTitleColor, ref _unselectedTitle, ref _appliedUnselectedTitle, value, replaying),
					TopTabForeground.SelectedText =>
						GetValue(item.SelectedTitleColor, ref _selectedTitle, ref _appliedSelectedTitle, value, replaying),
					TopTabForeground.Selected =>
						GetValue(item.SelectedForeground, ref _selected, ref _appliedSelected, value, replaying),
					_ => GetValue(item.UnselectedForeground, ref _unselected, ref _appliedUnselected, value, replaying)
				};

				static WBrush? GetValue(WBrush? current, ref WBrush? native, ref TabBarDisplayModeExtensions.AppliedValue applied, WBrush? value, bool replaying)
				{
					if (value is null)
						return applied.Matches(current) ? native : current;

					if (!replaying && !applied.Matches(current))
						native = current;
					applied = new(value);
					return value;
				}
			}

			internal void CaptureNativeIcon(NavigationViewItemViewModel item)
			{
				if (!IsFor(item.DataReference) || item.Icon is not { } icon)
					return;
				var local = icon.ReadLocalValue(IconForegroundProperty);
				if (ReferenceEquals(_nativeIcon, icon) && _hasAppliedNativeIconForeground &&
					_appliedNativeIconForeground.Matches(local) && icon.GetBindingExpression(IconForegroundProperty) is null)
					return;

				var snapshot = new TabBarDisplayModeExtensions.LocalValueSnapshot(icon, IconForegroundProperty);
				_nativeIcon = icon;
				_nativeIconForeground = snapshot.WasBound ||
					!ReferenceEquals(local, (object?)item.Foreground ?? DependencyProperty.UnsetValue) ? snapshot : null;
				_hasAppliedNativeIconForeground = false;
			}

			internal void RecordNativeIconMapping(NavigationViewItemViewModel item, TopTabForeground part, WBrush? value)
			{
				if (_nativeIconForeground is null || !ReferenceEquals(_nativeIcon, item.Icon) || !IsFor(item.DataReference))
					return;
				// The WinUI setter can reenter restoration before the mapper returns.
				var foreground = item.GetForeground(
					part == TopTabForeground.Selected ? value : item.SelectedForeground,
					part == TopTabForeground.Unselected ? value : item.UnselectedForeground);
				_appliedNativeIconForeground = new((object?)foreground ?? DependencyProperty.UnsetValue);
				_hasAppliedNativeIconForeground = true;
			}

			internal void CompleteNativeIconMapping(NavigationViewItemViewModel item, Color? managedColor)
			{
				if (_nativeIconForeground is not { } native || _nativeIcon is not { } icon ||
					!ReferenceEquals(icon, item.Icon) || !IsFor(item.DataReference))
					return;
				_hasAppliedNativeIconForeground = managedColor is not null;
				if (_hasAppliedNativeIconForeground)
					_appliedNativeIconForeground = new(icon.ReadLocalValue(IconForegroundProperty));
				else
					native.Restore(icon, IconForegroundProperty);
			}

			internal void Restore(NavigationViewItemViewModel item, Func<bool> stillRestoring)
			{
				if (!_hasAppliedValues || !IsFor(item.DataReference))
					return;
				CaptureNativeIcon(item);
				if (!IsLive(TopTabForeground.Selected) && _appliedSelected.Matches(item.SelectedForeground))
					item.SelectedForeground = _selected;
				if (!stillRestoring())
					return;
				if (!IsLive(TopTabForeground.Unselected) && _appliedUnselected.Matches(item.UnselectedForeground))
					item.UnselectedForeground = _unselected;
				if (!stillRestoring())
					return;
				if (!IsLive(TopTabForeground.SelectedText) && _appliedSelectedTitle.Matches(item.SelectedTitleColor))
					item.SelectedTitleColor = _selectedTitle;
				if (!stillRestoring())
					return;
				if (!IsLive(TopTabForeground.UnselectedText) && _appliedUnselectedTitle.Matches(item.UnselectedTitleColor))
					item.UnselectedTitleColor = _unselectedTitle;
				if (stillRestoring() && !IsLive(item.IsSelected ? TopTabForeground.Selected : TopTabForeground.Unselected))
					CompleteNativeIconMapping(item, managedColor: null);
			}

			bool IsLive(TopTabForeground part) => (_liveMask & (1 << (int)part)) != 0;

			bool IsFor(WeakReference<object>? data) => _data is null ? data is null :
				_data.TryGetTarget(out var target) && ReferenceEquals(target, data?.GetTargetOrDefault());
		}

		void UpdateMappedTabColor(string property, bool replayAdaptiveAppearance = false)
		{
			var previous = _replayedTabColor;
			_replayedTabColor = replayAdaptiveAppearance ? property : null;
			try
			{
				Handler?.UpdateValue(property);
			}
			finally
			{
				_replayedTabColor = previous;
			}
		}

		bool ConsumeTabColorReplay(string property)
		{
			if (_replayedTabColor != property)
				return false;

			_replayedTabColor = null;
			return true;
		}

		private protected override void UpdateHandlerValue(string property, bool valueChanged)
		{
			if (valueChanged && _hasDisappeared && Handler is { } handler &&
				((ICoveredTabAppearanceMapping)this).ShouldCaptureTabAppearanceMapping(handler, property))
				((ICoveredTabAppearanceMapping)this).CaptureTabAppearanceMapping(property, handler.UpdateValue);
			else
				base.UpdateHandlerValue(property, valueChanged);
		}

		bool ICoveredTabAppearanceMapping.ShouldCaptureTabAppearanceMapping(IElementHandler handler, string property) =>
			_hasDisappeared && _capturingTabAppearanceProperty != property &&
			(property is nameof(BarBackground) or nameof(BarBackgroundColor) or nameof(BarTextColor) or nameof(SelectedTabColor) or nameof(UnselectedTabColor)) &&
			TabBarDisplayMode == TabBarDisplayMode.Default && GetTabAppearanceNavigationView() is null &&
			_navigationView?.TopNavArea is not null && ReferenceEquals(Handler, handler);

		void ICoveredTabAppearanceMapping.CaptureTabAppearanceMapping(string property, Action<string> updateValue)
		{
			// Bindable-property dispatch and direct handler refreshes share this capture.
			var previousProperty = _capturingTabAppearanceProperty;
			_capturingTabAppearanceProperty = property;
			try
			{
				CaptureCoveredTabAppearanceMapping(property, updateValue);
			}
			finally
			{
				_capturingTabAppearanceProperty = previousProperty;
			}
		}

		void ICoveredTabAppearanceMapping.DeferTabAppearanceRefresh(string property)
		{
			if (!DeferTabAppearanceMapping(property))
				return;

			(_pendingTabAppearanceRefreshes ??= new()).Add(property);
			// The full refresh reapplies the app's customizations, so drop older staged results.
			if (_pendingTabText?.Property == property)
				_pendingTabText = null;
			if (_pendingTabBackground?.Property == property)
				_pendingTabBackground = null;
			if (property == nameof(SelectedTabColor))
				_pendingSelectionIndicator = null;
		}

		void CaptureCoveredTabAppearanceMapping(string property, Action<string> updateValue)
		{
			_pendingTabAppearanceRefreshes?.Remove(property);
			bool backgroundMapping = property is nameof(BarBackground) or nameof(BarBackgroundColor);
			bool textMapping = property is nameof(BarTextColor) or nameof(SelectedTabColor) or nameof(UnselectedTabColor);
			bool observeIndicator = property == nameof(SelectedTabColor) ||
				((backgroundMapping || textMapping) &&
					_pendingTabAppearanceMappings?.Contains(nameof(SelectedTabColor)) == true);
			if (_navigationView?.TopNavArea is { } area && Handler is { } handler)
			{
				// Observe app writes during the covered page's mapping, not writes by the active page before pop.
				var textBefore = TabBarDisplayModeExtensions.CaptureTopTextResources(area);
				var textBaseline = textBefore;
				var before = observeIndicator ? ReadLocalSelectionIndicator(area) : null;
				var indicatorColorBefore = (before as WSolidColorBrush)?.Color;
				var indicatorOpacityBefore = (before as WBrush)?.Opacity;
				bool stagedIndicator = false;
				var indicatorBaseline = before;
				var baselineColor = indicatorColorBefore;
				var baselineOpacity = indicatorOpacityBefore;
				var backgroundBefore = area.ReadLocalValue(StackPanel.BackgroundProperty);
				var bindingBefore = area.GetBindingExpression(StackPanel.BackgroundProperty)?.ParentBinding;
				var originalBrush = area.Background;
				var originalValue = new TabBarDisplayModeExtensions.AppliedValue(originalBrush);
				bool hadBackgroundBinding = bindingBefore is not null;
				TabBarDisplayModeExtensions.BackgroundSnapshot? backgroundProbe = null;
				TabbedPage? probeOwner = null;
				WBrush? probeOwnerBrush = null;
				bool restoreBackground = false;
				var baselineBrush = originalValue;
				var previousMapping = _stageCoveredTabAppearance;
				_stageCoveredTabAppearance = StageFrameworkAppearance;
				try
				{
					updateValue(property);
					if (!_hasDisappeared || TabBarDisplayMode != TabBarDisplayMode.Default ||
						!ReferenceEquals(Handler, handler) || !ReferenceEquals(_navigationView?.TopNavArea, area) ||
						_pendingTabAppearanceMappings?.Contains(property) != true)
						return;

					var changes = TabBarDisplayModeExtensions.GetChangedTopTextResources(area, textBaseline,
						ReferenceEquals(textBefore, textBaseline) ? null : textBefore);
					var backgroundAfter = area.ReadLocalValue(StackPanel.BackgroundProperty);
					var bindingAfter = area.GetBindingExpression(StackPanel.BackgroundProperty)?.ParentBinding;
					var currentBrush = area.Background;
					bool backgroundChanged = !ReferenceEquals(backgroundBefore, backgroundAfter) || !ReferenceEquals(bindingBefore, bindingAfter) ||
						!baselineBrush.Matches(currentBrush);
					if (backgroundProbe is not null)
					{
						restoreBackground = hadBackgroundBinding || probeOwnerBrush is not null ||
							(ReferenceEquals(backgroundBefore, backgroundAfter) && ReferenceEquals(bindingBefore, bindingAfter));
						if (!backgroundChanged && restoreBackground && !originalValue.Matches(originalBrush))
						{
							backgroundProbe.Restore(force: true);
							restoreBackground = false;
							backgroundChanged = true;
						}
					}
					if (_hasDisappeared && TabBarDisplayMode == TabBarDisplayMode.Default &&
						ReferenceEquals(Handler, handler) && ReferenceEquals(_navigationView?.TopNavArea, area))
					{
						if (_pendingTabAppearanceMappings?.Contains(property) == true)
						{
							if (textMapping)
								_pendingTabText = changes is not null ? (area, property, changes) : null;
							else if (changes is not null)
							{
								// Background mappings do not reset text, so retain any earlier text overrides.
								if (_pendingTabText is { } previousText && ReferenceEquals(previousText.Area, area))
								{
									foreach (var (key, value) in changes)
										previousText.Resources[key] = value;
									changes = previousText.Resources;
								}
								_pendingTabText = (area, property, changes);
							}
						}

						if (observeIndicator && _pendingTabAppearanceMappings?.Contains(nameof(SelectedTabColor)) == true)
						{
							var after = ReadLocalSelectionIndicator(area);
							if (!ReferenceEquals(indicatorBaseline, after) || baselineColor != (after as WSolidColorBrush)?.Color ||
								baselineOpacity != (after as WBrush)?.Opacity)
								_pendingSelectionIndicator = (area, after);
							else if (property == nameof(SelectedTabColor))
								_pendingSelectionIndicator = stagedIndicator &&
									(indicatorColorBefore != (before as WSolidColorBrush)?.Color || indicatorOpacityBefore != (before as WBrush)?.Opacity)
									? (area, before) : null;
							if (stagedIndicator && !ReferenceEquals(before, after) &&
								(ReferenceEquals(after, indicatorBaseline) || !ReferenceEquals(before, DependencyProperty.UnsetValue)))
								WriteLocalSelectionIndicator(area, before);
						}

						if ((backgroundMapping || backgroundChanged) && _pendingTabAppearanceMappings?.Contains(property) == true)
							_pendingTabBackground = backgroundChanged
								? (area, property, new(area, StackPanel.BackgroundProperty)) : null;
					}
				}
				finally
				{
					_stageCoveredTabAppearance = previousMapping;
					if (restoreBackground && probeOwner is not null && _navigationView is { } probeView &&
						ReferenceEquals(probeView.TopNavArea, area) &&
						s_tabOwners.TryGetValue(probeView, out var currentOwner) && ReferenceEquals(currentOwner, probeOwner) &&
						ReferenceEquals(probeOwnerBrush, probeOwner._mappedAdaptiveTopBackground))
						backgroundProbe!.Restore(force: true);
				}
				return;

				void StageFrameworkAppearance(string mapping)
				{
					if (mapping != property || _navigationView is not { } navigationView ||
						!ReferenceEquals(navigationView.TopNavArea, area))
						return;

					if (textMapping)
					{
						if (mapping == nameof(SelectedTabColor))
						{
							stagedIndicator = true;
							var brush = SelectedTabColor?.AsPaint().ToPlatform();
							indicatorBaseline = (object?)brush ?? DependencyProperty.UnsetValue;
							baselineColor = (brush as WSolidColorBrush)?.Color;
							baselineOpacity = brush?.Opacity;
							WriteLocalSelectionIndicator(area, indicatorBaseline);
						}
						navigationView.UpdateTopNavigationViewItemTextColor((BarTextColor ?? UnselectedTabColor)?.AsPaint(), null, resourcesOnly: true);
						navigationView.UpdateTopNavigationViewItemTextSelectedColor((BarTextColor ?? SelectedTabColor)?.AsPaint(), null, resourcesOnly: true);
						textBaseline = TabBarDisplayModeExtensions.CaptureTopTextResources(area);
						return;
					}

					if (backgroundProbe is not null || !s_tabOwners.TryGetValue(navigationView, out var owner) ||
						owner.TabBarDisplayMode == TabBarDisplayMode.Default)
						return;
					Paint? paint = BarBackground ?? BarBackgroundColor?.AsPaint();
					WBrush? mappedBrush;
					if (paint is null)
					{
						if (!WApp.Current.Resources.TryGetValue("NavigationViewTopPaneBackground", out var fallback) ||
							(mappedBrush = fallback as WBrush) is null)
							return;
					}
					else
						mappedBrush = paint.IsNullOrEmpty() ? null : paint.ToPlatform();

					// Stage the covered page's brush at the framework step, before appended mappings run.
					backgroundProbe = new(area, StackPanel.BackgroundProperty);
					probeOwner = owner;
					probeOwnerBrush = owner._mappedAdaptiveTopBackground;
					restoreBackground = true;
					backgroundBefore = (object?)mappedBrush ?? DependencyProperty.UnsetValue;
					bindingBefore = null;
					baselineBrush = new(mappedBrush);
					backgroundProbe.SetOverride(mappedBrush);
					if (mappedBrush is null)
						baselineBrush = new(area.Background);
				}
			}

			updateValue(property);
		}

		static object? ReadLocalSelectionIndicator(StackPanel area)
		{
			foreach (var entry in area.Resources)
			{
				if (Equals(entry.Key, SelectionIndicatorForegroundKey))
					return entry.Value;
			}
			return DependencyProperty.UnsetValue;
		}

		static void WriteLocalSelectionIndicator(StackPanel area, object? value)
		{
			if (ReferenceEquals(value, DependencyProperty.UnsetValue))
				area.Resources.Remove(SelectionIndicatorForegroundKey);
			else
				area.Resources[SelectionIndicatorForegroundKey] = value;
		}

		bool DeferTabAppearanceMapping(string property)
		{
			if (!_hasDisappeared || GetTabAppearanceNavigationView() is not null)
				return false;

			var pending = _pendingTabAppearanceMappings ??= new(5);
			// Only the latest value of each property can be replayed. Keep those updates in order.
			pending.Remove(property);
			pending.Add(property);
			return true;
		}

		void ReplayPendingTabAppearance(IElementHandler handler, MauiNavigationView navigationView)
		{
			while (_pendingTabAppearanceMappings is { } pending &&
				ReferenceEquals(Handler, handler) && GetActiveTabNavigationView() == navigationView)
			{
				// Adaptive appearances remap all their colors through TabBarDisplayMode.
				if (pending.Count == 0 || TabBarDisplayMode != TabBarDisplayMode.Default)
				{
					_pendingTabAppearanceMappings = null;
					_pendingTabAppearanceRefreshes = null;
					_pendingSelectionIndicator = null;
					_pendingTabText = null;
					_pendingTabBackground = null;
					return;
				}

				var property = pending[0];
				pending.RemoveAt(0);
				if (_pendingTabAppearanceRefreshes?.Remove(property) == true)
				{
					// Direct refreshes through derived handlers rerun the whole UpdateValue override.
					handler.UpdateValue(property);
					continue;
				}
				var text = _pendingTabText is { } customText && customText.Property == property ? customText : default;
				if (text.Area is not null)
					_pendingTabText = null;
				var background = _pendingTabBackground is { } customBackground && customBackground.Property == property
					? customBackground : default;
				if (background.Area is not null)
					_pendingTabBackground = null;
				var paint = background.Area is not null ? BarBackground : null;
				var color = background.Area is not null ? BarBackgroundColor : null;
				// The app's mapper already ran for the original property change.
				switch (property)
				{
					case nameof(BarBackground):
					case nameof(BarBackgroundColor):
						UpdateBarBackground(property);
						break;
					case nameof(BarTextColor):
						UpdateBarTextColor();
						break;
					case nameof(SelectedTabColor):
						var indicator = _pendingSelectionIndicator;
						_pendingSelectionIndicator = null;
						UpdateSelectedTabColor();
						// Keep the app's original native override without calling its mapper again.
						if (indicator is { } custom && ReferenceEquals(custom.Area, navigationView.TopNavArea) &&
							ReferenceEquals(Handler, handler) && GetActiveTabNavigationView() == navigationView &&
							TabBarDisplayMode == TabBarDisplayMode.Default)
						{
							WriteLocalSelectionIndicator(custom.Area, custom.Value);
							custom.Area.RefreshThemeResources();
						}
						break;
					case nameof(UnselectedTabColor):
						UpdateUnselectedTabColor();
						break;
				}
				if (background.Area is not null && ReferenceEquals(background.Area, navigationView.TopNavArea) &&
					ReferenceEquals(Handler, handler) && GetActiveTabNavigationView() == navigationView &&
					TabBarDisplayMode == TabBarDisplayMode.Default &&
					ReferenceEquals(paint, BarBackground) && Equals(color, BarBackgroundColor))
					background.Background.Restore();
				if (text.Area is not null && ReferenceEquals(text.Area, navigationView.TopNavArea) &&
					ReferenceEquals(Handler, handler) && GetActiveTabNavigationView() == navigationView &&
					TabBarDisplayMode == TabBarDisplayMode.Default)
					TabBarDisplayModeExtensions.RestoreTopTextResources(text.Area, text.Resources);
			}
		}

		void OnSelectedMenuItemChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
		{
			// Multiple TabbedPages in a NavigationPage share the same root NavigationView,
			// so every connected TabbedPage sees every selection change. Only react when
			// the selected page is one of this TabbedPage's own children; otherwise a
			// hidden TabbedPage would steal and reparent the visible page's content,
			// crashing layout on Windows (https://github.com/dotnet/maui/issues/26214).
			if (args.SelectedItem is NavigationViewItemViewModel itemViewModel &&
				itemViewModel.Data is Page page &&
				Children.Contains(page))
			{
				NavigateToPage(page);
			}
		}

		void NavigateToPage(Page page)
		{
			if (_displayedPage == page)
				return;

			// Detach content from old page to prevent "Element is already the child of another element" error
			if (NavigationFrame.Content is WPage oldPage && oldPage.Content is WContentPresenter oldPresenter)
				oldPresenter.Content = null;

			CurrentPage = page;
			FrameNavigationOptions navOptions = new FrameNavigationOptions();
			navOptions.IsNavigationStackEnabled = false;
			NavigationFrame.NavigateToType(typeof(WPage), null, navOptions);
		}


		void UpdateCurrentPageContent()
		{
			if (NavigationFrame.Content is WPage page)
				UpdateCurrentPageContent(page);
		}

		void UpdateCurrentPageContent(WPage page)
		{
			if (MauiContext == null || _displayedPage == CurrentPage)
				return;

			WContentPresenter? presenter;
			IView _currentPage = CurrentPage;

			if (page.Content == null)
			{
				presenter = new WContentPresenter()
				{
					HorizontalAlignment = UI.Xaml.HorizontalAlignment.Stretch,
					VerticalAlignment = UI.Xaml.VerticalAlignment.Stretch
				};

				page.Content = presenter;
			}
			else
			{
				presenter = page.Content as WContentPresenter;
			}

			// At this point if the Content isn't a ContentPresenter the user has replaced
			// the conent so we just let them take control
			if (presenter == null || _currentPage == null)
				return;

			presenter.Content = _currentPage.ToPlatform(MauiContext);
			_displayedPage = CurrentPage;
		}

		void OnNavigated(object sender, UI.Xaml.Navigation.NavigationEventArgs e)
		{
			if (e.Content is WPage page)
				UpdateCurrentPageContent(page);
		}

		internal static void MapBarBackground(ITabbedViewHandler handler, TabbedPage view) =>
			view.UpdateBarBackground(nameof(BarBackground));

		void UpdateBarBackground(string property)
		{
			if (_skipReplayedBarBackgroundColor && property == nameof(BarBackgroundColor))
			{
				AdaptiveTabDiagnostics.Write("TP.UpdateBarBackground skipped replayed color");
				_skipReplayedBarBackgroundColor = false;
				return;
			}

			bool replaying = property == nameof(BarBackground) && _replayingAdaptiveBackground;
			if (replaying)
				_replayingAdaptiveBackground = false;

			if (DeferTabAppearanceMapping(property))
			{
				AdaptiveTabDiagnostics.Write($"TP.UpdateBarBackground deferred {property}");
				_stageCoveredTabAppearance?.Invoke(property);
				return;
			}

			var navigationView = _mappingInitialBarBackground ? _navigationView : GetTabAppearanceNavigationView();
			if (navigationView is null)
				return;

			var brush = BarBackground;
			var color = brush is null ? BarBackgroundColor : null;
			var background = brush ?? color?.AsPaint();
			var topSnapshot = _topBackgroundBeforeOptIn is { } prior &&
				ReferenceEquals(prior.Area, navigationView.TopNavArea) ? prior.Background : null;
			bool restoreBackground = !replaying && background is null && topSnapshot?.HasOverride == true &&
				TabBarDisplayMode != TabBarDisplayMode.Default && GetActiveTabNavigationView() == navigationView;
			AdaptiveTabDiagnostics.Write($"TP.UpdateBarBackground {property} replaying={replaying} background={(background is null ? "null" : "set")} " +
				$"priorSnapshot={_topBackgroundBeforeOptIn is not null} topSnapshot={topSnapshot is not null} hasOverride={topSnapshot?.HasOverride} " +
				$"mode={TabBarDisplayMode} active={GetActiveTabNavigationView() == navigationView} restore={restoreBackground} " +
				(navigationView.TopNavArea is { } diagTop ? AdaptiveTabDiagnostics.Describe(diagTop, StackPanel.BackgroundProperty) : "noTop"));
			if (!replaying)
				_topBackgroundBeforeOptIn = null;

			if (!replaying || background is not null)
			{
				if ((replaying || restoreBackground) && topSnapshot is not null && navigationView.TopNavArea is { } top)
				{
					ControlExtensions.BackgroundImageRequests.Begin(top);
					if (restoreBackground)
						topSnapshot.Restore();
					else
					{
						Paint? paint = background;
						topSnapshot.SetOverride(paint.IsNullOrEmpty() ? null : paint?.ToPlatform());
					}
				}
				else
					navigationView.UpdateTopNavAreaBackground(background);
				// A synchronous native callback can map a newer background on the same view.
				if (!ReferenceEquals(BarBackground, brush) || (brush is null && !Equals(BarBackgroundColor, color)))
					return;
				if (TabBarDisplayMode != TabBarDisplayMode.Default && GetActiveTabNavigationView() == navigationView)
					_mappedAdaptiveTopBackground = navigationView.TopNavArea?.Background;
			}
			if (TabBarDisplayMode != TabBarDisplayMode.Default && GetActiveTabNavigationView() == navigationView)
				navigationView.UpdateTabSidebarBackground(background, _sidebarAppearanceBeforeOptIn);
		}

		internal static void MapTabBarDisplayMode(ITabbedViewHandler handler, TabbedPage view)
		{
			if (view.GetActiveTabNavigationView() is { } navigationView)
			{
				view.ApplyTabBarDisplayMode(navigationView, handler);
				if (view.GetActiveTabNavigationView() == navigationView &&
					ReferenceEquals(view.Handler, handler) && view.TabBarDisplayMode != TabBarDisplayMode.Default)
					view.UpdateMappedTabAppearance();
			}
		}

		void ApplyTabBarDisplayMode(MauiNavigationView navigationView, IElementHandler handler)
		{
			var mode = TabBarDisplayMode;
			if (mode == TabBarDisplayMode.Default)
			{
				// Legacy ItemsSource mappings may customize the shared pane after setup.
				if (_paneBeforeOptIn is not { } pane)
					return;

				RestoreSidebarAppearance();
				if (!StillRestoring())
					return;
				RestoreTopBackground(navigationView);
				if (!StillRestoring())
					return;
				RestoreTopForeground(navigationView, StillRestoring);
				if (!StillRestoring())
					return;
				navigationView.PinPaneDisplayModeTo = null;
				pane.RestoreMode();
				if (!StillRestoring())
					return;
				pane.RestoreToggle();
				if (!StillRestoring())
					return;
				pane.RestoreOpen();
				if (StillRestoring())
					_paneBeforeOptIn = null;
				return;

				bool StillRestoring() => StillApplying() && _paneBeforeOptIn == pane;
			}

			bool alreadyOwnsView = OwnsNavigationView(navigationView);
			_paneBeforeOptIn ??= new(navigationView, restoreLocalMode: alreadyOwnsView);
			if (!alreadyOwnsView)
				s_tabOwners.AddOrUpdate(navigationView, this);
			if (navigationView.TopNavArea is { } top && !ReferenceEquals(_topBackgroundBeforeOptIn?.Area, top))
				_topBackgroundBeforeOptIn = (top, new(top, StackPanel.BackgroundProperty), BarBackground, BarBackgroundColor);
			if (navigationView.TopNavArea is { } topArea && !ReferenceEquals(_topForegroundBeforeOptIn?.Area, topArea))
				_topForegroundBeforeOptIn = (topArea, new(topArea, top: true));
			var displayMode = TabBarDisplayModeExtensions.GetTabPaneDisplayMode(mode, navigationView.ActualWidth);
			if (displayMode == NavigationViewPaneDisplayMode.Left)
			{
				if (navigationView.PaneContentGrid is { } paneGrid && _sidebarAppearanceBeforeOptIn?.IsFor(paneGrid) != true)
					_sidebarAppearanceBeforeOptIn = new(paneGrid);
			}
			else
				RestoreSidebarAppearance();

			if (!StillApplying())
				return;

			// Set the pin first so the shared root cannot restore its previous mode.
			navigationView.PinPaneDisplayModeTo = displayMode;
			if (!StillApplying() || navigationView.PinPaneDisplayModeTo != displayMode)
				return;

			_paneBeforeOptIn?.HideToggle();
			if (StillApplying() && navigationView.PinPaneDisplayModeTo == displayMode &&
				navigationView.IsPaneOpen != (displayMode == NavigationViewPaneDisplayMode.Left))
				navigationView.IsPaneOpen = displayMode == NavigationViewPaneDisplayMode.Left;

			bool StillApplying() => ReferenceEquals(Handler, handler) &&
				GetActiveTabNavigationView() == navigationView && TabBarDisplayMode == mode;
		}

		void RestoreSidebarAppearance()
		{
			var appearance = _sidebarAppearanceBeforeOptIn;
			if (appearance?.Restore() == true && ReferenceEquals(_sidebarAppearanceBeforeOptIn, appearance))
				_sidebarAppearanceBeforeOptIn = null;
		}

		void RestoreTopBackground(MauiNavigationView navigationView)
		{
			var snapshot = _topBackgroundBeforeOptIn;
			_topBackgroundBeforeOptIn = null;
			_mappedAdaptiveTopBackground = null;
			if (snapshot is { } prior && prior.Background.HasOverride && ReferenceEquals(prior.Area, navigationView.TopNavArea) &&
				ReferenceEquals(prior.Paint, BarBackground) && prior.Color == BarBackgroundColor)
				prior.Background.Restore();
		}

		static void SetLegacyTabPaneMode(MauiNavigationView navigationView)
		{
			if (navigationView.PaneDisplayMode != NavigationViewPaneDisplayMode.Top)
				navigationView.PaneDisplayMode = NavigationViewPaneDisplayMode.Top;
		}

		void RestoreTopForeground(MauiNavigationView navigationView, Func<bool> stillRestoring)
		{
			var iconForegrounds = _iconForegroundsBeforeOptIn;
			var snapshot = _topForegroundBeforeOptIn;
			_topForegroundBeforeOptIn = null;
			if (snapshot is { } prior && ReferenceEquals(prior.Area, navigationView.TopNavArea))
				prior.Foreground.Restore();

			if (!StillRestoring())
				return;
			if (iconForegrounds is not null && navigationView.MenuItemsSource is IList<NavigationViewItemViewModel> items)
			{
				bool OwnsItems() => StillRestoring() && ReferenceEquals(navigationView.MenuItemsSource, items);
				for (int i = 0; i < items.Count; i++)
				{
					var item = items[i];
					if (iconForegrounds.TryGetValue(item, out var iconForeground))
						iconForeground.Restore(item, OwnsItems);
					if (!OwnsItems())
						return;
				}
			}
			_iconForegroundsBeforeOptIn = null;

			bool StillRestoring() => stillRestoring() && ReferenceEquals(_iconForegroundsBeforeOptIn, iconForegrounds);
		}

		MauiNavigationView? GetActiveTabNavigationView() =>
			!_hasDisappeared && _navigationView is { } navigationView && OwnsNavigationView(navigationView) ? navigationView : null;

		MauiNavigationView? GetTabAppearanceNavigationView()
		{
			// Keep legacy writes synchronous so app mappings still run after the
			// framework write, including when another Default TabbedPage covers this one.
			if (_hasDisappeared && TabBarDisplayMode == TabBarDisplayMode.Default &&
				_pendingTabAppearanceMappings is null && _navigationView is { } navigationView &&
				(!s_tabOwners.TryGetValue(navigationView, out var owner) || owner.TabBarDisplayMode == TabBarDisplayMode.Default))
				return navigationView;

			return GetActiveTabNavigationView();
		}

		internal static void MapBarBackgroundColor(ITabbedViewHandler handler, TabbedPage view)
		{
			view.UpdateBarBackground(nameof(BarBackgroundColor));
		}

		void UpdateBarTextColor(bool updateSelected = true, bool updateUnselected = true, bool updateIndicator = false, bool replaying = false)
		{
			var unselected = (BarTextColor ?? UnselectedTabColor);
			var selected = (BarTextColor ?? SelectedTabColor);

			if (GetTabAppearanceNavigationView() is not { } navigationView)
				return;

			bool adaptive = TabBarDisplayMode != TabBarDisplayMode.Default;
			// Replaying an unset color is not a request to clear native styling.
			if (adaptive)
			{
				if (updateUnselected && (!replaying || unselected is not null) &&
					!UpdateAdaptiveTopTabForeground(navigationView, unselected, TopTabForeground.UnselectedText, replaying))
					return;
				if (updateSelected && (!replaying || selected is not null) &&
					!UpdateAdaptiveTopTabForeground(navigationView, selected, TopTabForeground.SelectedText, replaying))
					return;
				updateUnselected &= Equals(unselected, GetTopTabForeground(TopTabForeground.UnselectedText));
				updateSelected &= Equals(selected, GetTopTabForeground(TopTabForeground.SelectedText));
			}
			else
			{
				navigationView.UpdateTopNavigationViewItemTextColor(unselected?.AsPaint());
				navigationView.UpdateTopNavigationViewItemTextSelectedColor(selected?.AsPaint());
			}
			if (adaptive && (updateSelected || updateUnselected || updateIndicator))
				navigationView.UpdateTabSidebarForeground(selected?.AsPaint(), unselected?.AsPaint(), SelectedTabColor?.AsPaint(),
					updateSelected: updateSelected, updateUnselected: updateUnselected, updateIndicator: updateIndicator,
					appearance: _sidebarAppearanceBeforeOptIn);
		}

		internal static void MapBarTextColor(ITabbedViewHandler handler, TabbedPage view)
		{
			bool replaying = view.ConsumeTabColorReplay(nameof(BarTextColor));
			if (view.DeferTabAppearanceMapping(nameof(BarTextColor)))
				view._stageCoveredTabAppearance?.Invoke(nameof(BarTextColor));
			else
				view.UpdateBarTextColor(replaying: replaying);
		}

		internal static void MapUnselectedTabColor(ITabbedViewHandler handler, TabbedPage view)
		{
			bool replaying = view.ConsumeTabColorReplay(nameof(UnselectedTabColor));
			if (view.DeferTabAppearanceMapping(nameof(UnselectedTabColor)))
			{
				view._stageCoveredTabAppearance?.Invoke(nameof(UnselectedTabColor));
				return;
			}

			view.UpdateUnselectedTabColor(replaying);
		}

		void UpdateUnselectedTabColor(bool replaying = false)
		{
			if ((!replaying || UnselectedTabColor is not null) && GetTabAppearanceNavigationView() is { } navigationView)
			{
				if (TabBarDisplayMode != TabBarDisplayMode.Default)
				{
					if (!UpdateAdaptiveTopTabForeground(navigationView, UnselectedTabColor, TopTabForeground.Unselected, replaying))
						return;
				}
				else
					navigationView.UpdateTopNavigationViewItemUnselectedColor(UnselectedTabColor?.AsPaint());
			}
			if (!replaying)
				UpdateBarTextColor(updateSelected: false, updateUnselected: BarTextColor is null);
		}

		internal static void MapSelectedTabColor(ITabbedViewHandler handler, TabbedPage view)
		{
			bool replaying = view.ConsumeTabColorReplay(nameof(SelectedTabColor));
			if (view.DeferTabAppearanceMapping(nameof(SelectedTabColor)))
			{
				view._stageCoveredTabAppearance?.Invoke(nameof(SelectedTabColor));
				return;
			}

			view.UpdateSelectedTabColor(replaying);
		}

		void UpdateSelectedTabColor(bool replaying = false)
		{
			// A display-mode replay of an unset color is not a request to clear native styling.
			if ((!replaying || SelectedTabColor is not null) && GetTabAppearanceNavigationView() is { } navigationView)
			{
				if (TabBarDisplayMode != TabBarDisplayMode.Default)
				{
					if (!UpdateAdaptiveTopTabForeground(navigationView, SelectedTabColor, TopTabForeground.Selected, replaying))
						return;
				}
				else
					navigationView.UpdateTopNavigationViewItemSelectedColor(SelectedTabColor?.AsPaint());
			}
			UpdateBarTextColor(updateSelected: !replaying && BarTextColor is null, updateUnselected: false, updateIndicator: true, replaying: replaying);
		}

		internal static void MapItemsSource(ITabbedViewHandler handler, TabbedPage view)
		{
			var navigationView = view.GetActiveTabNavigationView();
			ObservableCollection<NavigationViewItemViewModel> items;
			if (navigationView is not null)
			{
				// Preserve collection observers across pages. Ownership is tracked separately
				// so a covered or popped page cannot change the active page's tabs.
				items = navigationView.MenuItemsSource as ObservableCollection<NavigationViewItemViewModel>
					?? view._tabItems ?? new ObservableCollection<NavigationViewItemViewModel>();
				view._tabItems = items;
				if (!ReferenceEquals(navigationView.MenuItemsSource, items))
					navigationView.MenuItemsSource = items;
			}
			else if (view._hasDisappeared && view.TabBarDisplayMode == TabBarDisplayMode.Default &&
				view._navigationView is { } coveredView && !s_tabOwners.TryGetValue(coveredView, out _) &&
				s_coveredTabItemsOwners.TryGetValue(coveredView, out var owner) && ReferenceEquals(owner, view) &&
				view._tabItems is { } coveredItems && ReferenceEquals(coveredView.MenuItemsSource, coveredItems))
			{
				// A ContentPage can leave this collection attached to the hidden pane.
				items = coveredItems;
			}
			else
				return;

			items.SyncItems(view.Children,
				(vm, page) =>
				{
					vm.Icon = page.IconImageSource?.ToIconSource(handler.MauiContext!)?.CreateIconElement();
					vm.IconColor = (page.IconImageSource as FontImageSource)?.Color?.AsPaint()?.ToPlatform();
					vm.Content = page.Title;
					vm.Data = page;
					vm.BadgeText = GetBadgeText(page);
					vm.BadgeBackground = GetBadgeColor(page)?.ToPlatform();
					vm.BadgeForeground = GetBadgeTextColor(page)?.ToPlatform();
					vm.SelectedTitleColor = view.BarTextColor?.AsPaint()?.ToPlatform();
					vm.UnselectedTitleColor = view.BarTextColor?.AsPaint()?.ToPlatform();
					vm.SelectedForeground = view.SelectedTabColor?.AsPaint()?.ToPlatform();
					vm.UnselectedForeground = view.UnselectedTabColor?.AsPaint()?.ToPlatform();
					vm.IsSelected = navigationView is not null && page == view.CurrentPage;
					vm.IsEnabled = page.IsEnabled;
				});

			if (navigationView is not null && view.GetActiveTabNavigationView() == navigationView)
				handler.UpdateValue(nameof(TabbedPage.CurrentPage));
		}

		internal static void MapItemTemplate(ITabbedViewHandler handler, TabbedPage view)
		{
			view.UpdateCurrentPageContent();
		}

		internal static void MapSelectedItem(ITabbedViewHandler handler, TabbedPage view)
		{
			view.UpdateCurrentPageContent();
		}

		internal static void MapCurrentPage(ITabbedViewHandler handler, TabbedPage view)
		{
			if (view._navigationView?.MenuItemsSource is IList<NavigationViewItemViewModel> items)
			{
				foreach (var item in items)
				{
					if (item.Data == view.CurrentPage)
					{
						view._navigationView.SelectedItem = item;
					}
				}
			}
		}
	}
}
