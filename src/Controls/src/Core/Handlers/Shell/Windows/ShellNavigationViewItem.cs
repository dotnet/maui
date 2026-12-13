#nullable disable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using WAutomationProperties = Microsoft.UI.Xaml.Automation.AutomationProperties;
using WVisibility = Microsoft.UI.Xaml.Visibility;

namespace Microsoft.Maui.Controls.Platform
{
	[Microsoft.UI.Xaml.Data.Bindable]
	public partial class ShellNavigationViewItem : NavigationViewItem
	{
		NavigationViewItemViewModel _viewModel;
		ShellFlyoutItemView _flyoutItemView;
		TemplateValueSource _templateBackground, _templateContent, _templateAccessibilityView, _templateIsEnabled;
		TemplateValueSource _templateMenuItemsSource, _templateAutomationId, _templateIcon;
		TemplateValueSource _templateBadgeBackground, _templateBadgeForeground;
		TemplateValueSource _templateBadgeValue, _templateBadgeVisibility;
		InfoBadge _templateBadge;
		long _flyoutSelectionToken;
		bool _trackingItem;
		bool _updatingItem;
		bool _refreshAfterUnload;
		bool IsDefaultTabItem => Tag is "MauiTabNavigationItem";
		bool UsesFrameworkTemplate => IsDefaultTabItem || Tag is "MauiFlyoutNavigationItem";

		public ShellNavigationViewItem()
		{
			// URI-loaded resource dictionaries do not connect XAML event handlers.
			Loaded += OnLoaded;
			Unloaded += OnUnloaded;
			DataContextChanged += OnDataContextChanged;
			RegisterPropertyChangedCallback(IsSelectedProperty, OnIsSelectedChanged);
			RegisterPropertyChangedCallback(InfoBadgeProperty, OnInfoBadgeChanged);
		}

		void OnLoaded(object sender, RoutedEventArgs e)
		{
			if (_trackingItem)
				return;

			_flyoutItemView = Content as ShellFlyoutItemView;
			_trackingItem = UsesFrameworkTemplate || _flyoutItemView != null;
			if (_flyoutItemView != null)
			{
				_flyoutSelectionToken = _flyoutItemView.RegisterPropertyChangedCallback(
					ShellFlyoutItemView.IsSelectedProperty, OnFlyoutIsSelectedChanged);
				_flyoutItemView.IsSelected = IsSelected;
			}

			if (UsesFrameworkTemplate)
			{
				bool refresh = _refreshAfterUnload;
				_refreshAfterUnload = false;
				var viewModel = DataContext as NavigationViewItemViewModel;
				SetViewModel(viewModel, refresh);
				if (viewModel is null && !refresh && IsDefaultTabItem)
					UpdateBadge();
			}
		}

		void OnUnloaded(object sender, RoutedEventArgs e)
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
				TemplateValueSource.Clear(ref value, previousBadge, InfoBadge.ValueProperty);
				TemplateValueSource.Clear(ref visibility, previousBadge, VisibilityProperty);
				TemplateValueSource.Clear(ref background, previousBadge, BackgroundProperty);
				TemplateValueSource.Clear(ref foreground, previousBadge, ForegroundProperty);
			}

			if (_trackingItem && IsDefaultTabItem && !ReferenceEquals(_templateBadge, InfoBadge))
				UpdateBadge();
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
				_viewModel.PropertyChanged += OnViewModelPropertyChanged;

			UpdateNavigationItem();
		}

		void OnViewModelPropertyChanged(object sender, PropertyChangedEventArgs args)
		{
			var dispatcher = DispatcherQueue;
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
				if (_trackingItem && ReferenceEquals(_viewModel, sender) && ReferenceEquals(DataContext, sender))
					UpdateNavigationItem(propertyName);
			});
		}

		void UpdateNavigationItem(string propertyName = null)
		{
			if (_updatingItem)
				return;

			try
			{
				_updatingItem = true;
				bool updateAll = string.IsNullOrEmpty(propertyName);
				if (updateAll || propertyName == nameof(NavigationViewItemViewModel.MenuItemsSource))
				{
					if (_viewModel != null)
						TemplateValueSource.Update(ref _templateMenuItemsSource, this, MenuItemsSourceProperty, _viewModel.MenuItemsSource);
					else
						TemplateValueSource.Clear(ref _templateMenuItemsSource, this, MenuItemsSourceProperty);
				}

				if (!IsDefaultTabItem)
					return;

				if (_viewModel == null)
				{
					TemplateValueSource.Clear(ref _templateContent, this, ContentProperty);
					TemplateValueSource.Clear(ref _templateIcon, this, IconProperty);
					TemplateValueSource.Clear(ref _templateBackground, this, BackgroundProperty);
					TemplateValueSource.Clear(ref _templateIsEnabled, this, IsEnabledProperty);
					if (GetBindingExpression(IsSelectedProperty) is null)
						ClearValue(IsSelectedProperty);
					TemplateValueSource.Clear(ref _templateAutomationId, this, WAutomationProperties.AutomationIdProperty);
					TemplateValueSource.Clear(ref _templateAccessibilityView, this, WAutomationProperties.AccessibilityViewProperty);
				}
				else
				{
					if (updateAll || propertyName == nameof(NavigationViewItemViewModel.AutomationId))
						TemplateValueSource.Update(ref _templateAutomationId, this, WAutomationProperties.AutomationIdProperty, _viewModel.AutomationId);
					if (updateAll || propertyName == nameof(NavigationViewItemViewModel.AccessibilityView))
						TemplateValueSource.Update(ref _templateAccessibilityView, this, WAutomationProperties.AccessibilityViewProperty, _viewModel.AccessibilityView);
					if (updateAll || propertyName == nameof(NavigationViewItemViewModel.Content))
						TemplateValueSource.Update(ref _templateContent, this, ContentProperty, _viewModel.Content);
					if (updateAll || propertyName == nameof(NavigationViewItemViewModel.Icon))
						TemplateValueSource.Update(ref _templateIcon, this, IconProperty, _viewModel.Icon);
					if (updateAll || propertyName == nameof(NavigationViewItemViewModel.Background))
						TemplateValueSource.Update(ref _templateBackground, this, BackgroundProperty, _viewModel.Background);
					if (updateAll || propertyName == nameof(NavigationViewItemViewModel.IsEnabled))
						TemplateValueSource.Update(ref _templateIsEnabled, this, IsEnabledProperty, _viewModel.IsEnabled);
					if ((updateAll || propertyName == nameof(NavigationViewItemViewModel.IsSelected)) &&
						GetBindingExpression(IsSelectedProperty) is null)
						IsSelected = _viewModel.IsSelected;
				}

				UpdateBadge(propertyName);
			}
			finally
			{
				_updatingItem = false;
			}
		}

		void UpdateBadge(string propertyName = null)
		{
			if (InfoBadge is not InfoBadge badge)
				return;

			bool updateAll = string.IsNullOrEmpty(propertyName) || _templateBadge != badge;
			_templateBadge = badge;
			if (updateAll || propertyName == nameof(NavigationViewItemViewModel.BadgeValue))
				TemplateValueSource.Update(ref _templateBadgeValue, badge, InfoBadge.ValueProperty, _viewModel?.BadgeValue ?? -1);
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
			if (_updatingItem)
				return;

			if (Content is ShellFlyoutItemView flyoutItemView)
			{
				if (_trackingItem)
					flyoutItemView.IsSelected = IsSelected;
			}
			else if (IsDefaultTabItem && DataContext is NavigationViewItemViewModel viewModel &&
				viewModel.IsSelected != IsSelected && GetBindingExpression(IsSelectedProperty) is null)
				viewModel.IsSelected = IsSelected;
		}

		void OnFlyoutIsSelectedChanged(DependencyObject sender, DependencyProperty property)
		{
			if (_flyoutItemView != null && IsSelected != _flyoutItemView.IsSelected)
				IsSelected = _flyoutItemView.IsSelected;
		}

		protected override AutomationPeer OnCreateAutomationPeer()
		{
			return Content is ShellFlyoutItemView
				? new ShellNavigationViewItemAutomationPeer(this)
				: base.OnCreateAutomationPeer();
		}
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
