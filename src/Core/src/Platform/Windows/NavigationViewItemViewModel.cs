using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Automation.Peers;
using WBrush = Microsoft.UI.Xaml.Media.Brush;
using WIconElement = Microsoft.UI.Xaml.Controls.IconElement;

namespace Microsoft.Maui.Platform
{
	internal static class NotifyPropertyChangedExtensions
	{
		public static bool SetProperty<T>(
			this INotifyPropertyChanged _,
			ref T
			backingStore,
			T value,
			Action<PropertyChangedEventArgs> onChanged,
			[CallerMemberName] string propertyName = "")
		{
			if (EqualityComparer<T>.Default.Equals(backingStore, value))
				return false;

			backingStore = value;
			onChanged.Invoke(new PropertyChangedEventArgs(propertyName));
			return true;
		}
	}

	internal static class NavigationViewItemViewModelExtensions
	{
		public static NavigationViewItemViewModel? GetWithData(this IEnumerable<NavigationViewItemViewModel> dest, object data)
		{
			foreach (var item in dest)
			{
				if (item.Data == data)
				{
					return item;
				}
			}

			return null;
		}

		public static bool TryGetWithData(this IEnumerable<NavigationViewItemViewModel> dest, object data, out NavigationViewItemViewModel? vm)
		{
			var result = GetWithData(dest, data);
			vm = result;
			return result != null;
		}

		public static void SyncItems<T>(
			this ObservableCollection<NavigationViewItemViewModel> dest,
			IList<T> source,
			Action<NavigationViewItemViewModel, T> updateItem)
		{
			while (dest.Count < source.Count)
			{
				dest.Add(new NavigationViewItemViewModel());
			}

			while (source.Count < dest.Count)
			{
				dest.RemoveAt(dest.Count - 1);
			}

			for (var i = 0; i < source.Count; i++)
			{
				T page = source[i];
				var navItem = dest[i];
				updateItem(navItem, page);
				navItem.Data = page;
			}
		}
	}

	[WinRT.GeneratedBindableCustomProperty]
	internal partial class NavigationViewItemViewModel : INotifyPropertyChanged
	{
		[DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(NavigationViewItemViewModel))]
		public NavigationViewItemViewModel()
		{
		}

		public event PropertyChangedEventHandler? PropertyChanged;

		volatile DispatcherQueue? _dispatcher = DispatcherQueue.GetForCurrentThread();
		object? _content;
		bool _isSelected;
		bool _isEnabled;
		WBrush? _selectedBackground;
		WBrush? _unselectedBackground;
		WBrush? _selectedForeground;
		WBrush? _selectedTitleColor;
		WBrush? _unselectedTitleColor;
		WBrush? _unselectedForeground;
		WBrush? _disabledForeground;
		WBrush? _iconColor;
		ObservableCollection<NavigationViewItemViewModel>? _menuItemsSource;
		WIconElement? _icon;
		WeakReference<object>? _data;
		string? _badgeText;
		WBrush? _badgeBackground;
		WBrush? _badgeForeground;
		string? _automationId;
		AccessibilityView _accessibilityView = AccessibilityView.Content;


		public object? Content
		{
			get { return _content; }
			set { this.SetProperty(ref _content, value, OnPropertyChanged); }
		}

		public WIconElement? Icon
		{
			get { return _icon; }
			set
			{
				if (this.SetProperty(ref _icon, value, OnPropertyChanged))
				{
					UpdateForeground();
				}
			}
		}

		public string? AutomationId
		{
			get => _automationId;
			set { this.SetProperty(ref _automationId, value, OnPropertyChanged); }
		}

		public AccessibilityView AccessibilityView
		{
			get => _accessibilityView;
			set { this.SetProperty(ref _accessibilityView, value, OnPropertyChanged); }
		}

		public WBrush? Foreground => GetForeground(SelectedForeground, UnselectedForeground);

		internal WBrush? GetForeground(WBrush? selected, WBrush? unselected) =>
			IconColor ?? (!IsEnabled && DisabledForeground is not null ? DisabledForeground : (IsSelected ? selected : unselected));

		public WBrush? Background
		{
			get => (IsSelected ? SelectedBackground : UnselectedBackground) ?? new SolidColorBrush(Microsoft.UI.Colors.Transparent); //The Background color is set to null since both SelectedBackground and UnselectedBackground return null. Adding a default transparent background ensures it is never null, preventing rendering inconsistencies.
		}

		public object? Data
		{
			get => _data?.GetTargetOrDefault();
			set => _data = value is null ? null : new(value);
		}

		// Snapshots rely on Data replacing this reference instead of retargeting it.
		internal WeakReference<object>? DataReference => _data;

		public ObservableCollection<NavigationViewItemViewModel>? MenuItemsSource
		{
			get { return _menuItemsSource; }
			set { this.SetProperty(ref _menuItemsSource, value, OnPropertyChanged); }
		}

		public WBrush? SelectedBackground
		{
			get => _selectedBackground;
			set
			{
				_selectedBackground = value;
				OnPropertyChanged(nameof(Background));
			}
		}

		public WBrush? UnselectedBackground
		{
			get => _unselectedBackground;
			set
			{
				_unselectedBackground = value;
				OnPropertyChanged(nameof(Background));
			}
		}

		public WBrush? TitleColor
		{
			get => !IsEnabled && DisabledForeground is not null ? DisabledForeground : (IsSelected ? SelectedTitleColor : UnselectedTitleColor);
		}

		public WBrush? SelectedTitleColor
		{
			get => _selectedTitleColor;
			set
			{
				_selectedTitleColor = value;
				OnPropertyChanged(nameof(TitleColor));
			}
		}

		public WBrush? UnselectedTitleColor
		{
			get => _unselectedTitleColor;
			set
			{
				_unselectedTitleColor = value;
				OnPropertyChanged(nameof(TitleColor));
			}
		}

		public WBrush? IconColor
		{
			get => _iconColor;
			set
			{
				_iconColor = value;
				OnPropertyChanged(nameof(IconColor));
				UpdateForeground();
			}
		}

		public WBrush? SelectedForeground
		{
			get => _selectedForeground;
			set
			{
				_selectedForeground = value;
				UpdateForeground();
			}
		}

		public WBrush? UnselectedForeground
		{
			get => _unselectedForeground;
			set
			{
				_unselectedForeground = value;
				UpdateForeground();
			}
		}

		public WBrush? DisabledForeground
		{
			get => _disabledForeground;
			set
			{
				if (this.SetProperty(ref _disabledForeground, value, OnPropertyChanged))
				{
					OnPropertyChanged(nameof(TitleColor));
					UpdateForeground();
				}
			}
		}

		void UpdateForeground()
		{
			OnPropertyChanged(nameof(Foreground));
			UpdateIconForeground();
		}

		internal void SetTabForegroundAndNotify(bool selected, WBrush? value)
		{
			if (selected)
				_selectedForeground = value;
			else
				_unselectedForeground = value;
			OnPropertyChanged(nameof(Foreground));
		}

		internal void UpdateIconForeground()
		{
			if (Icon is WIconElement bi)
			{
				if (Foreground is null)
				{
					bi.ClearValue(WIconElement.ForegroundProperty);
				}
				else
				{
					bi.Foreground = Foreground;
				}
			}
		}

		public bool IsSelected
		{
			get => _isSelected;
			set
			{
				_isSelected = value;
				OnPropertyChanged(nameof(IsSelected));
				OnPropertyChanged(nameof(Background));
				OnPropertyChanged(nameof(TitleColor));
				UpdateForeground();
			}
		}

		public bool IsEnabled
		{
			get => _isEnabled;
			set
			{
				if (_isEnabled != value)
				{
					_isEnabled = value;
					OnPropertyChanged(nameof(IsEnabled));
					OnPropertyChanged(nameof(TitleColor));
					UpdateForeground();
				}
			}
		}

		public string? BadgeText
		{
			get => _badgeText;
			set
			{
				if (this.SetProperty(ref _badgeText, value, OnPropertyChanged))
				{
					OnPropertyChanged(nameof(BadgeValue));
					OnPropertyChanged(nameof(BadgeVisibility));
				}
			}
		}

		public WBrush? BadgeBackground
		{
			get => _badgeBackground;
			set { this.SetProperty(ref _badgeBackground, value, OnPropertyChanged); }
		}

		public WBrush? BadgeForeground
		{
			get => _badgeForeground;
			set { this.SetProperty(ref _badgeForeground, value, OnPropertyChanged); }
		}

		public bool HasBadge => _badgeText is not null;

		public int BadgeValue => int.TryParse(_badgeText, out var v) && v >= 0 ? v : -1;

		public Microsoft.UI.Xaml.Visibility BadgeVisibility =>
			HasBadge ? Microsoft.UI.Xaml.Visibility.Visible : Microsoft.UI.Xaml.Visibility.Collapsed;
		void OnPropertyChanged(string args) =>
			OnPropertyChanged(new PropertyChangedEventArgs(args));

		internal void SetDispatcherQueue(DispatcherQueue dispatcher) => _dispatcher = dispatcher;

		void OnPropertyChanged(PropertyChangedEventArgs args)
		{
			// Bindings also subscribe through WinRT; dispatch the notification, not the write.
			if (_dispatcher is { HasThreadAccess: false } dispatcher)
			{
				dispatcher.TryEnqueue(() => OnPropertyChanged(args));
				return;
			}

			PropertyChanged?.Invoke(this, args);
		}
	}
}
