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
		NavigationBadgeBindingSource? _badgeSource;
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
			if (args.PropertyName == nameof(NavigationViewItemViewModel.BadgeBackground))
				System.Console.WriteLine($"BADGE_CLEAR notification: loaded={_item.IsLoaded}; ui={_dispatcher.HasThreadAccess}; sameModel={ReferenceEquals(sender, _model)}; background={_model?.BadgeBackground is not null}");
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
			if (!_updating && _item.GetBindingExpression(NavigationViewItem.IsSelectedProperty) is null &&
				GetViewModel(_item) is NavigationViewItemViewModel model && model.IsSelected != _item.IsSelected)
				model.IsSelected = _item.IsSelected;
		}

		void UpdateItem(string? property = null)
		{
			var model = GetViewModel(_item) as NavigationViewItemViewModel;
			var all = string.IsNullOrEmpty(property);
			if (all || property == nameof(NavigationViewItemViewModel.MenuItemsSource))
				TemplatePropertyValues.Set(_item, NavigationViewItem.MenuItemsSourceProperty, model?.MenuItemsSource);

			// Shell supplies its own content and selection; only its child items were bound.
			if (_item is ShellNavigationViewItem)
				return;

			if (all || property == nameof(NavigationViewItemViewModel.AutomationId))
				TemplatePropertyValues.Set(_item, WAutomationProperties.AutomationIdProperty, model?.AutomationId ?? string.Empty);
			if (all || property == nameof(NavigationViewItemViewModel.AccessibilityView))
				TemplatePropertyValues.Set(_item, WAutomationProperties.AccessibilityViewProperty, model?.AccessibilityView ?? UI.Xaml.Automation.Peers.AccessibilityView.Content);
			if (all || property == nameof(NavigationViewItemViewModel.Content))
				TemplatePropertyValues.Set(_item, ContentControl.ContentProperty, model?.Content);
			if (all || property == nameof(NavigationViewItemViewModel.Background))
				TemplatePropertyValues.Set(_item, Control.BackgroundProperty, model?.Background);
			if (all || property == nameof(NavigationViewItemViewModel.IsEnabled))
				TemplatePropertyValues.Set(_item, Control.IsEnabledProperty, model?.IsEnabled ?? true);
			if (all || property == nameof(NavigationViewItemViewModel.Icon))
				TemplatePropertyValues.Set(_item, NavigationViewItem.IconProperty, model?.Icon);

			if ((all || property == nameof(NavigationViewItemViewModel.IsSelected)) &&
				_item.GetBindingExpression(NavigationViewItem.IsSelectedProperty) is null)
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
			if (all || property == nameof(NavigationViewItemViewModel.BadgeValue) ||
				property == nameof(NavigationViewItemViewModel.BadgeVisibility))
			{
				if (model is not null)
				{
					var source = _badgeSource ??= new NavigationBadgeBindingSource();
					source.Update(model.BadgeValue, model.BadgeVisibility);
					if (all)
					{
						// Keep the native bindings stable as the count and visibility change.
						TemplatePropertyValues.Bind(badge, InfoBadge.ValueProperty, source, nameof(NavigationBadgeBindingSource.Value));
						TemplatePropertyValues.Bind(badge, UIElement.VisibilityProperty, source, nameof(NavigationBadgeBindingSource.Visibility));
					}
				}
				else if (all)
				{
					TemplatePropertyValues.Clear(badge, InfoBadge.ValueProperty);
					TemplatePropertyValues.Clear(badge, UIElement.VisibilityProperty);
					TemplatePropertyValues.Set(badge, UIElement.VisibilityProperty, WVisibility.Collapsed);
				}
			}
			if (all || property == nameof(NavigationViewItemViewModel.BadgeBackground))
			{
				if (model?.BadgeBackground is { } background)
					TemplatePropertyValues.Set(badge, Control.BackgroundProperty, background);
				else
					TemplatePropertyValues.Clear(badge, Control.BackgroundProperty);
			}
			if (all || property == nameof(NavigationViewItemViewModel.BadgeForeground))
			{
				if (model?.BadgeForeground is { } foreground)
					TemplatePropertyValues.Set(badge, Control.ForegroundProperty, foreground);
				else
					TemplatePropertyValues.Clear(badge, Control.ForegroundProperty);
			}
		}
	}
}

[WinRT.GeneratedBindableCustomProperty([nameof(Value), nameof(Visibility)], [])]
internal sealed partial class NavigationBadgeBindingSource : INotifyPropertyChanged
{
	static readonly PropertyChangedEventArgs s_valueChanged = new(nameof(Value));
	static readonly PropertyChangedEventArgs s_visibilityChanged = new(nameof(Visibility));

	public event PropertyChangedEventHandler? PropertyChanged;

	public int Value { get; private set; } = -1;
	public WVisibility Visibility { get; private set; } = WVisibility.Collapsed;

	internal void Update(int value, WVisibility visibility)
	{
		if (Value != value)
		{
			Value = value;
			PropertyChanged?.Invoke(this, s_valueChanged);
		}

		if (Visibility != visibility)
		{
			Visibility = visibility;
			PropertyChanged?.Invoke(this, s_visibilityChanged);
		}
	}
}
