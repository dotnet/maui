#nullable disable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using WAutomationProperties = Microsoft.UI.Xaml.Automation.AutomationProperties;
using WInfoBadge = Microsoft.UI.Xaml.Controls.InfoBadge;
using WVisibility = Microsoft.UI.Xaml.Visibility;

namespace Microsoft.Maui.Controls.Platform
{
	[Microsoft.UI.Xaml.Data.Bindable]
	public partial class ShellNavigationViewItem : NavigationViewItem
	{
		// WinUI XAML needs public accessors for the attached property on the stock tab template.
		/// <summary>Identifies the navigation item in the framework's Windows tab template.</summary>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public static readonly DependencyProperty IsMauiTabItemProperty = DependencyProperty.RegisterAttached(
			"IsMauiTabItem", typeof(bool), typeof(ShellNavigationViewItem), new PropertyMetadata(false, OnIsMauiTabItemChanged));

		/// <summary>Returns whether the navigation item uses the framework's Windows tab template behavior.</summary>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public static bool GetIsMauiTabItem(NavigationViewItem item) => (bool)item.GetValue(IsMauiTabItemProperty);

		/// <summary>Sets whether the navigation item uses the framework's Windows tab template behavior.</summary>
		[EditorBrowsable(EditorBrowsableState.Never)]
		public static void SetIsMauiTabItem(NavigationViewItem item, bool value) => item.SetValue(IsMauiTabItemProperty, value);

		static readonly System.Runtime.CompilerServices.ConditionalWeakTable<NavigationViewItem, ItemBinding> s_tabBindings = new();

		static void OnIsMauiTabItemChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
		{
			if (sender is not NavigationViewItem item)
				return;

			if (args.NewValue is true)
				s_tabBindings.GetValue(item, static target => new ItemBinding(target, isDefaultTabItem: true)).Attach();
			else if (s_tabBindings.TryGetValue(item, out var binding))
			{
				s_tabBindings.Remove(item);
				binding.Detach();
			}
		}

		public ShellNavigationViewItem()
		{
			new ItemBinding(this, isDefaultTabItem: false).Attach();
		}

		protected override AutomationPeer OnCreateAutomationPeer()
		{
			return Content is ShellFlyoutItemView
				? new ShellNavigationViewItemAutomationPeer(this)
				: base.OnCreateAutomationPeer();
		}

		sealed class ItemBinding
		{
			readonly NavigationViewItem _item;
			readonly bool _isDefaultTabItem;
			NavigationViewItemViewModel _viewModel;
			ShellFlyoutItemView _flyoutItemView;
			ShellFlyoutSelectionSource _flyoutSelectionSource;
			TemplateValueSource _templateBackground, _templateContent, _templateAccessibilityView, _templateIsEnabled;
			TemplateValueSource _templateMenuItemsSource, _templateAutomationId, _templateIcon;
			TemplateValueSource _templateBadgeBackground, _templateBadgeForeground;
			TemplateValueSource _templateBadgeValue, _templateBadgeVisibility;
			WInfoBadge _stockBadge;
			WInfoBadge _templateBadge;
			long _flyoutSelectionToken;
			long _badgeToken;
			bool _trackingItem;
			bool _updatingItem;
			bool _refreshItemPending;
			bool _refreshAfterUnload;
			bool _hasLoaded;
			bool IsDefaultTabItem => _isDefaultTabItem;
			bool IsDefaultFlyoutItem => !_isDefaultTabItem && _item.Tag is "MauiFlyoutNavigationItem";
			bool UsesFrameworkTemplate => IsDefaultTabItem || IsDefaultFlyoutItem;

			internal ItemBinding(NavigationViewItem item, bool isDefaultTabItem)
			{
				_item = item;
				_isDefaultTabItem = isDefaultTabItem;
			}

			internal void Attach()
			{
				_item.Loaded += OnLoaded;
				_item.Unloaded += OnUnloaded;
				_item.DataContextChanged += OnDataContextChanged;
				if (IsDefaultTabItem)
				{
					CaptureStockBadge();
					_badgeToken = _item.RegisterPropertyChangedCallback(InfoBadgeProperty, OnInfoBadgeChanged);
				}
				else
					_item.RegisterPropertyChangedCallback(IsSelectedProperty, OnIsSelectedChanged);
				if (_item.IsLoaded)
					StartTracking();
			}

			internal void Detach()
			{
				_item.Loaded -= OnLoaded;
				_item.Unloaded -= OnUnloaded;
				_item.DataContextChanged -= OnDataContextChanged;
				_item.UnregisterPropertyChangedCallback(InfoBadgeProperty, _badgeToken);
				StopTracking();
				ApplyNavigationItem(null, null);
				ClearBadge();
			}

			void OnLoaded(object sender, RoutedEventArgs e) => StartTracking();

			void StartTracking()
			{
				if (_trackingItem)
					return;

				_hasLoaded = true;
				_flyoutItemView = IsDefaultFlyoutItem ? _item.Content as ShellFlyoutItemView : null;
				_trackingItem = UsesFrameworkTemplate;
				if (_flyoutItemView != null)
				{
					var property = ShellFlyoutItemView.IsSelectedProperty;
					if (_flyoutSelectionSource is null &&
						_flyoutItemView.GetBindingExpression(property) is null &&
						_flyoutItemView.ReadLocalValue(property) == DependencyProperty.UnsetValue)
					{
						_flyoutSelectionSource = new() { Value = _item.IsSelected };
						_flyoutItemView.SetBinding(property, new Microsoft.UI.Xaml.Data.Binding
						{
							Source = _flyoutSelectionSource,
							Path = new PropertyPath(nameof(ShellFlyoutSelectionSource.Value)),
							Mode = Microsoft.UI.Xaml.Data.BindingMode.TwoWay,
						});
					}

					_flyoutSelectionToken = _flyoutItemView.RegisterPropertyChangedCallback(
						property, OnFlyoutIsSelectedChanged);
					UpdateFlyoutSelection(_flyoutItemView);
				}

				if (UsesFrameworkTemplate)
				{
					bool refresh = _refreshAfterUnload;
					_refreshAfterUnload = false;
					var viewModel = _item.DataContext as NavigationViewItemViewModel;
					SetViewModel(viewModel, refresh);
					if (viewModel is null && !refresh && IsDefaultTabItem)
						UpdateBadge();
				}
			}

			void OnUnloaded(object sender, RoutedEventArgs e)
			{
				// WinUI can raise Unloaded from the old parent after Loaded in the new one when an item is reparented.
				if (!_item.IsLoaded)
					StopTracking();
			}

			void StopTracking()
			{
				_trackingItem = false;
				if (_flyoutItemView != null)
				{
					_flyoutItemView.UnregisterPropertyChangedCallback(
						ShellFlyoutItemView.IsSelectedProperty, _flyoutSelectionToken);
					_flyoutItemView = null;
				}

				if (_viewModel != null)
				{
					_refreshAfterUnload = true;
					_viewModel.PropertyChanged -= OnViewModelPropertyChanged;
					_viewModel = null;
				}
			}

			void OnDataContextChanged(FrameworkElement sender, DataContextChangedEventArgs args)
			{
				if (_trackingItem && UsesFrameworkTemplate)
					SetViewModel(args.NewValue as NavigationViewItemViewModel);
			}

			void OnInfoBadgeChanged(DependencyObject sender, DependencyProperty property)
			{
				if (!_hasLoaded)
					CaptureStockBadge();

				ClearBadge();
				if (_trackingItem && IsDefaultTabItem && !ReferenceEquals(_templateBadge, _item.InfoBadge))
					UpdateBadge();
			}

			void CaptureStockBadge()
			{
				// The XAML template can assign its badge after enabling the tab behavior.
				_stockBadge ??= _item.InfoBadge;
			}

			void ClearBadge()
			{
				// Clearing a binding can reenter this callback. Detach the old sources first.
				var previousBadge = _templateBadge;
				var value = _templateBadgeValue;
				var visibility = _templateBadgeVisibility;
				var background = _templateBadgeBackground;
				var foreground = _templateBadgeForeground;
				_templateBadge = null;
				_templateBadgeValue = null;
				_templateBadgeVisibility = null;
				_templateBadgeBackground = null;
				_templateBadgeForeground = null;
				if (previousBadge != null)
				{
					TemplateValueSource.Clear(ref value, previousBadge, WInfoBadge.ValueProperty);
					TemplateValueSource.Clear(ref visibility, previousBadge, VisibilityProperty);
					TemplateValueSource.Clear(ref background, previousBadge, BackgroundProperty);
					TemplateValueSource.Clear(ref foreground, previousBadge, ForegroundProperty);
				}
			}

			void SetViewModel(NavigationViewItemViewModel viewModel, bool refresh = false)
			{
				if (_viewModel == viewModel)
				{
					if (refresh)
						UpdateNavigationItem();
					return;
				}

				if (_viewModel != null)
					_viewModel.PropertyChanged -= OnViewModelPropertyChanged;

				_viewModel = viewModel;

				if (_viewModel != null)
				{
					_viewModel.SetDispatcherQueue(_item.DispatcherQueue);
					_viewModel.PropertyChanged += OnViewModelPropertyChanged;
				}

				UpdateNavigationItem();
			}

			void OnViewModelPropertyChanged(object sender, PropertyChangedEventArgs args)
			{
				var dispatcher = _item.DispatcherQueue;
				if (dispatcher.HasThreadAccess)
				{
					if (_trackingItem && ReferenceEquals(_viewModel, sender))
						UpdateNavigationItem(args.PropertyName);
				}
				else
				{
					EnqueueViewModelUpdate(dispatcher, sender, args.PropertyName);
				}
			}

			void EnqueueViewModelUpdate(UI.Dispatching.DispatcherQueue dispatcher, object sender, string propertyName)
			{
				dispatcher.TryEnqueue(() =>
				{
					if (_trackingItem && ReferenceEquals(_viewModel, sender) && ReferenceEquals(_item.DataContext, sender))
						UpdateNavigationItem(propertyName);
				});
			}

			void UpdateNavigationItem(string propertyName = null)
			{
				if (_updatingItem)
				{
					_refreshItemPending = true;
					return;
				}

				try
				{
					_updatingItem = true;
					// Native property callbacks can change the model while a refresh is in progress.
					do
					{
						_refreshItemPending = false;
						ApplyNavigationItem(_viewModel, propertyName);
						propertyName = null;
					}
					while (_refreshItemPending && _trackingItem);
				}
				finally
				{
					_updatingItem = false;
				}
			}

			void ApplyNavigationItem(NavigationViewItemViewModel viewModel, string propertyName)
			{
				bool updateAll = string.IsNullOrEmpty(propertyName);
				if (updateAll || propertyName == nameof(NavigationViewItemViewModel.MenuItemsSource))
				{
					if (viewModel != null)
						TemplateValueSource.Update(ref _templateMenuItemsSource, _item, MenuItemsSourceProperty, viewModel.MenuItemsSource);
					else
						TemplateValueSource.Clear(ref _templateMenuItemsSource, _item, MenuItemsSourceProperty);
				}

				if (!IsDefaultTabItem)
					return;

				if (viewModel == null)
				{
					TemplateValueSource.Clear(ref _templateContent, _item, ContentProperty);
					TemplateValueSource.Clear(ref _templateIcon, _item, IconProperty);
					TemplateValueSource.Clear(ref _templateBackground, _item, BackgroundProperty);
					TemplateValueSource.Clear(ref _templateIsEnabled, _item, IsEnabledProperty);
					TemplateValueSource.Clear(ref _templateAutomationId, _item, WAutomationProperties.AutomationIdProperty);
					TemplateValueSource.Clear(ref _templateAccessibilityView, _item, WAutomationProperties.AccessibilityViewProperty);
				}
				else
				{
					if (updateAll || propertyName == nameof(NavigationViewItemViewModel.AutomationId))
						TemplateValueSource.Update(ref _templateAutomationId, _item, WAutomationProperties.AutomationIdProperty, viewModel.AutomationId);
					if (updateAll || propertyName == nameof(NavigationViewItemViewModel.AccessibilityView))
						TemplateValueSource.Update(ref _templateAccessibilityView, _item, WAutomationProperties.AccessibilityViewProperty, viewModel.AccessibilityView);
					if (updateAll || propertyName == nameof(NavigationViewItemViewModel.Content))
						TemplateValueSource.Update(ref _templateContent, _item, ContentProperty, viewModel.Content);
					if (updateAll || propertyName == nameof(NavigationViewItemViewModel.Icon))
						TemplateValueSource.Update(ref _templateIcon, _item, IconProperty, viewModel.Icon);
					if (updateAll || propertyName == nameof(NavigationViewItemViewModel.Background))
						TemplateValueSource.Update(ref _templateBackground, _item, BackgroundProperty, viewModel.Background);
					if (updateAll || propertyName == nameof(NavigationViewItemViewModel.IsEnabled))
						TemplateValueSource.Update(ref _templateIsEnabled, _item, IsEnabledProperty, viewModel.IsEnabled);
				}

				if (!_refreshItemPending && _trackingItem)
					UpdateBadge(propertyName);
			}

			void UpdateBadge(string propertyName = null)
			{
				if (_item.InfoBadge is not WInfoBadge badge || !ReferenceEquals(_stockBadge, badge))
					return;

				bool updateAll = string.IsNullOrEmpty(propertyName) || _templateBadge != badge;
				_templateBadge = badge;
				if (updateAll || propertyName == nameof(NavigationViewItemViewModel.BadgeValue))
					TemplateValueSource.Update(ref _templateBadgeValue, badge, WInfoBadge.ValueProperty, _viewModel?.BadgeValue ?? -1);
				if (ReferenceEquals(_templateBadge, badge) && (updateAll || propertyName == nameof(NavigationViewItemViewModel.BadgeVisibility)))
					TemplateValueSource.Update(ref _templateBadgeVisibility, badge, VisibilityProperty, _viewModel?.BadgeVisibility ?? WVisibility.Collapsed);

				if (ReferenceEquals(_templateBadge, badge) && (updateAll || propertyName == nameof(NavigationViewItemViewModel.BadgeBackground)))
				{
					if (_viewModel?.BadgeBackground is { } background)
						TemplateValueSource.Update(ref _templateBadgeBackground, badge, BackgroundProperty, background);
					else
						TemplateValueSource.Clear(ref _templateBadgeBackground, badge, BackgroundProperty);
				}

				if (ReferenceEquals(_templateBadge, badge) && (updateAll || propertyName == nameof(NavigationViewItemViewModel.BadgeForeground)))
				{
					if (_viewModel?.BadgeForeground is { } foreground)
						TemplateValueSource.Update(ref _templateBadgeForeground, badge, ForegroundProperty, foreground);
					else
						TemplateValueSource.Clear(ref _templateBadgeForeground, badge, ForegroundProperty);
				}
			}

			void OnIsSelectedChanged(DependencyObject sender, DependencyProperty property)
			{
				if (!_updatingItem && IsDefaultFlyoutItem && _flyoutItemView != null && ReferenceEquals(_item.Content, _flyoutItemView))
					UpdateFlyoutSelection(_flyoutItemView);
			}

			bool OwnsFlyoutSelection(ShellFlyoutItemView flyoutItemView) =>
				_flyoutSelectionSource != null &&
				ReferenceEquals(flyoutItemView.GetBindingExpression(ShellFlyoutItemView.IsSelectedProperty)?.ParentBinding.Source,
					_flyoutSelectionSource);

			void UpdateFlyoutSelection(ShellFlyoutItemView flyoutItemView)
			{
				if (OwnsFlyoutSelection(flyoutItemView))
					_flyoutSelectionSource.Value = _item.IsSelected;
			}

			void OnFlyoutIsSelectedChanged(DependencyObject sender, DependencyProperty property)
			{
				if (IsDefaultFlyoutItem && sender is ShellFlyoutItemView flyoutItemView && ReferenceEquals(_item.Content, flyoutItemView) &&
					OwnsFlyoutSelection(flyoutItemView) && _item.IsSelected != flyoutItemView.IsSelected)
				{
					_item.IsSelected = flyoutItemView.IsSelected;
				}
			}
		}
	}

	[WinRT.GeneratedBindableCustomProperty]
	internal sealed partial class ShellFlyoutSelectionSource : INotifyPropertyChanged
	{
		static readonly PropertyChangedEventArgs s_valueChanged = new(nameof(Value));
		bool _value;

		public bool Value
		{
			get => _value;
			set
			{
				if (_value == value)
					return;

				_value = value;
				PropertyChanged?.Invoke(this, s_valueChanged);
			}
		}

		public event PropertyChangedEventHandler PropertyChanged;
	}

	public partial class ShellNavigationViewItemAutomationPeer : NavigationViewItemAutomationPeer
	{
		readonly ShellNavigationViewItem _owner;

		public ShellNavigationViewItemAutomationPeer(ShellNavigationViewItem owner) : base(owner)
		{
			_owner = owner;
		}

		protected override AutomationPeer GetLabeledByCore()
		{
			if (_owner.Content is ShellFlyoutItemView sf && sf.Content is FrameworkElement fe)
				return FrameworkElementAutomationPeer.FromElement(fe);

			return null;
		}

		protected override IList<AutomationPeer> GetChildrenCore()
		{
			return null;
		}
	}
}
