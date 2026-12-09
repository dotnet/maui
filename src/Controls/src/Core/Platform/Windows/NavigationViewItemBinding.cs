#nullable enable
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Platform;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WAutomationProperties = Microsoft.UI.Xaml.Automation.AutomationProperties;
using WVisibility = Microsoft.UI.Xaml.Visibility;

namespace Microsoft.Maui.Controls.Platform;

internal sealed partial class NavigationViewItemBinding : DependencyObject
{
	public static readonly DependencyProperty ViewModelProperty =
		DependencyProperty.RegisterAttached("ViewModel", typeof(object), typeof(NavigationViewItemBinding),
			new PropertyMetadata(null, OnViewModelChanged));

	static readonly ConditionalWeakTable<NavigationViewItem, Observer> s_observers = new();

	public static object? GetViewModel(DependencyObject target) => target.GetValue(ViewModelProperty);

	public static void SetViewModel(DependencyObject target, object? value) => target.SetValue(ViewModelProperty, value);

	static void OnViewModelChanged(DependencyObject target, DependencyPropertyChangedEventArgs args) =>
		s_observers.GetValue((NavigationViewItem)target, static item => new Observer(item)).UpdateViewModel();

	sealed class Observer
	{
		readonly NavigationViewItem _item;
		readonly DispatcherQueue _dispatcher;
		NavigationViewItemViewModel? _model;
		bool _updating;

		public Observer(NavigationViewItem item)
		{
			_item = item;
			_dispatcher = item.DispatcherQueue;
			item.Loaded += OnLoaded;
			item.Unloaded += OnUnloaded;
			if (item is not ShellNavigationViewItem)
			{
				item.RegisterPropertyChangedCallback(NavigationViewItem.IsSelectedProperty, OnIsSelectedChanged);
				item.RegisterPropertyChangedCallback(NavigationViewItem.InfoBadgeProperty, OnInfoBadgeChanged);
			}
		}

		public void UpdateViewModel()
		{
			Unsubscribe();
			if (_item.IsLoaded)
				Subscribe();
			UpdateItem();
		}

		void Subscribe()
		{
			if (_model is null && GetViewModel(_item) is NavigationViewItemViewModel model)
			{
				_model = model;
				model.PropertyChanged += OnPropertyChanged;
			}
		}

		void Unsubscribe()
		{
			if (_model is not null)
			{
				_model.PropertyChanged -= OnPropertyChanged;
				_model = null;
			}
		}

		void OnLoaded(object sender, RoutedEventArgs args)
		{
			Subscribe();
			UpdateItem();
		}

		void OnUnloaded(object sender, RoutedEventArgs args)
		{
			// WinUI can raise Unloaded from the old parent after Loaded in the new one when an item is reparented.
			if (!_item.IsLoaded)
				Unsubscribe();
		}

		void OnPropertyChanged(object? sender, PropertyChangedEventArgs args)
		{
			if (_dispatcher.HasThreadAccess)
				UpdateCurrentItem();
			else
				_dispatcher.TryEnqueue(UpdateCurrentItem);

			void UpdateCurrentItem()
			{
				if (_item.IsLoaded && ReferenceEquals(sender, _model))
					UpdateItem(args.PropertyName);
			}
		}

		void OnInfoBadgeChanged(DependencyObject sender, DependencyProperty property) =>
			UpdateBadge(GetViewModel(_item) as NavigationViewItemViewModel, null);

		void OnIsSelectedChanged(DependencyObject sender, DependencyProperty property)
		{
			if (!_updating && GetViewModel(_item) is NavigationViewItemViewModel model && model.IsSelected != _item.IsSelected)
				model.IsSelected = _item.IsSelected;
		}

		void UpdateItem(string? property = null)
		{
			var model = GetViewModel(_item) as NavigationViewItemViewModel;
			var all = string.IsNullOrEmpty(property);
			if (all || property == nameof(NavigationViewItemViewModel.MenuItemsSource))
				_item.MenuItemsSource = model?.MenuItemsSource;

			// Shell supplies its own content and selection; only its child items were bound.
			if (_item is ShellNavigationViewItem)
				return;

			if (all || property == nameof(NavigationViewItemViewModel.AutomationId))
				WAutomationProperties.SetAutomationId(_item, model?.AutomationId ?? string.Empty);
			if (all || property == nameof(NavigationViewItemViewModel.AccessibilityView))
				WAutomationProperties.SetAccessibilityView(_item, model?.AccessibilityView ?? UI.Xaml.Automation.Peers.AccessibilityView.Content);
			if (all || property == nameof(NavigationViewItemViewModel.Content))
				_item.Content = model?.Content;
			if (all || property == nameof(NavigationViewItemViewModel.Background))
				_item.Background = model?.Background;
			if (all || property == nameof(NavigationViewItemViewModel.IsEnabled))
				_item.IsEnabled = model?.IsEnabled ?? true;
			if (all || property == nameof(NavigationViewItemViewModel.Icon))
				_item.Icon = model?.Icon;

			if (all || property == nameof(NavigationViewItemViewModel.IsSelected))
			{
				_updating = true;
				try
				{
					_item.IsSelected = model?.IsSelected ?? false;
				}
				finally
				{
					_updating = false;
				}
			}

			UpdateBadge(model, property);
		}

		void UpdateBadge(NavigationViewItemViewModel? model, string? property)
		{
			if (_item.InfoBadge is not InfoBadge badge)
				return;

			var all = string.IsNullOrEmpty(property);
			if (all || property == nameof(NavigationViewItemViewModel.BadgeValue))
				badge.Value = model?.BadgeValue ?? -1;
			if (all || property == nameof(NavigationViewItemViewModel.BadgeVisibility))
				badge.Visibility = model?.BadgeVisibility ?? WVisibility.Collapsed;
			if (all || property == nameof(NavigationViewItemViewModel.BadgeBackground))
			{
				if (model?.BadgeBackground is { } background)
					badge.Background = background;
				else
					badge.ClearValue(Control.BackgroundProperty);
			}
			if (all || property == nameof(NavigationViewItemViewModel.BadgeForeground))
			{
				if (model?.BadgeForeground is { } foreground)
					badge.Foreground = foreground;
				else
					badge.ClearValue(Control.ForegroundProperty);
			}
		}
	}
}
