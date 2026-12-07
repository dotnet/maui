#nullable enable
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Platform;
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
		NavigationViewItemViewModel? _model;
		bool _updating;

		public Observer(NavigationViewItem item)
		{
			_item = item;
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

		void OnPropertyChanged(object? sender, PropertyChangedEventArgs args) => UpdateItem();

		void OnInfoBadgeChanged(DependencyObject sender, DependencyProperty property) => UpdateItem();

		void OnIsSelectedChanged(DependencyObject sender, DependencyProperty property)
		{
			if (!_updating && GetViewModel(_item) is NavigationViewItemViewModel model && model.IsSelected != _item.IsSelected)
				model.IsSelected = _item.IsSelected;
		}

		void UpdateItem()
		{
			var model = GetViewModel(_item) as NavigationViewItemViewModel;
			_item.MenuItemsSource = model?.MenuItemsSource;
			// Shell supplies its own content and selection; only its child items were bound.
			if (_item is ShellNavigationViewItem)
				return;

			_updating = true;
			try
			{
				WAutomationProperties.SetAutomationId(_item, model?.AutomationId ?? string.Empty);
				WAutomationProperties.SetAccessibilityView(_item, model?.AccessibilityView ?? UI.Xaml.Automation.Peers.AccessibilityView.Content);
				_item.Content = model?.Content;
				_item.Background = model?.Background;
				_item.IsEnabled = model?.IsEnabled ?? true;
				_item.IsSelected = model?.IsSelected ?? false;
				_item.Icon = model?.Icon;
				if (_item.InfoBadge is InfoBadge badge)
				{
					badge.Value = model?.BadgeValue ?? -1;
					badge.Visibility = model?.BadgeVisibility ?? WVisibility.Collapsed;
					if (model?.BadgeBackground is { } background)
						badge.Background = background;
					else
						badge.ClearValue(Control.BackgroundProperty);
					if (model?.BadgeForeground is { } foreground)
						badge.Foreground = foreground;
					else
						badge.ClearValue(Control.ForegroundProperty);
				}
			}
			finally
			{
				_updating = false;
			}
		}
	}
}
