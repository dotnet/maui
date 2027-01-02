#nullable disable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls
{
	internal enum ToolbarNavigationIconKind
	{
		None,
		TitleIcon,
		DrawerToggle,
		BackButton,
	}

#if WINDOWS || ANDROID || TIZEN
	[ElementHandler<ToolbarHandler>]
#endif
	public partial class Toolbar : Maui.IToolbar, Maui.IToolbarDrawerToggleVisible, INotifyPropertyChanged
	{
		VisualElement _titleView;
		string _title;
		Color _iconColor;
		Color _barTextColor;
		Brush _barBackground;
		BarBackgroundSubscription _barBackgroundSubscription;
		EventHandler _barBackgroundChanged;
		ImageSource _titleIcon;
		string _backButtonTitle;
		string _backButtonAccessibilityLabel;
		double? _barHeight;
		IEnumerable<ToolbarItem> _toolbarItems;
#if ANDROID || WINDOWS
		readonly HashSet<ToolbarItem> _trackedToolbarItems = new(ReferenceEqualityComparer.Instance);
#endif
		bool _dynamicOverflowEnabled;
		bool _isVisible;
		bool _backButtonVisible;
		bool _backButtonEnabled = true;
		bool _drawerToggleVisible;
		int _navigationIconUpdateGeneration;
		Maui.IElement _parent;
		IElementHandler _handler;

		public Toolbar(Maui.IElement parent)
		{
			_parent = parent;
		}

		public IEnumerable<ToolbarItem> ToolbarItems { get => _toolbarItems; set => SetProperty(ref _toolbarItems, value); }
		public double? BarHeight { get => _barHeight; set => SetProperty(ref _barHeight, value); }
		public string BackButtonTitle { get => _backButtonTitle; set => SetProperty(ref _backButtonTitle, value); }
		public string BackButtonAccessibilityLabel { get => _backButtonAccessibilityLabel; set => SetProperty(ref _backButtonAccessibilityLabel, value); }
		public ImageSource TitleIcon { get => _titleIcon; set => SetProperty(ref _titleIcon, value); }
		public Brush BarBackground
		{
			get => _barBackground;
			set
			{
				if (ReferenceEquals(_barBackground, value))
					return;

				_barBackgroundSubscription?.Proxy.Unsubscribe();
				_barBackground = value;

				// Platform implementations already listen for gradient invalidation.
				if (value is SolidColorBrush && value is not ImmutableBrush)
				{
					_barBackgroundChanged ??= (_, _) => NotifyPropertyChanged(nameof(BarBackground));
					(_barBackgroundSubscription ??= new BarBackgroundSubscription()).Proxy.Subscribe(value, _barBackgroundChanged);
				}

				NotifyPropertyChanged(nameof(BarBackground));
			}
		}
		public virtual Color BarTextColor { get => _barTextColor; set => SetProperty(ref _barTextColor, value); }
		public virtual Color IconColor { get => _iconColor; set => SetProperty(ref _iconColor, value); }
		public virtual string Title { get => _title; set => SetProperty(ref _title, value); }
		public virtual VisualElement TitleView { get => _titleView; set => SetProperty(ref _titleView, value); }
		public bool DynamicOverflowEnabled { get => _dynamicOverflowEnabled; set => SetProperty(ref _dynamicOverflowEnabled, value); }
		public virtual bool BackButtonVisible { get => _backButtonVisible; set => SetProperty(ref _backButtonVisible, value); }
		public bool BackButtonEnabled { get => _backButtonEnabled; set => SetProperty(ref _backButtonEnabled, value); }
		public virtual bool DrawerToggleVisible { get => _drawerToggleVisible; set => SetProperty(ref _drawerToggleVisible, value); }
		public bool IsVisible { get => _isVisible; set => SetProperty(ref _isVisible, value); }
		internal ToolbarNavigationIconKind NavigationIconKind =>
			BackButtonVisible ? ToolbarNavigationIconKind.BackButton :
			DrawerToggleVisible ? ToolbarNavigationIconKind.DrawerToggle :
			TitleIcon is not null ? ToolbarNavigationIconKind.TitleIcon :
			ToolbarNavigationIconKind.None;

		internal int BeginNavigationIconUpdate() =>
			Interlocked.Increment(ref _navigationIconUpdateGeneration);

		internal bool IsCurrentTitleIconUpdate(int generation, ImageSource source) =>
			generation == Volatile.Read(ref _navigationIconUpdateGeneration) &&
			ReferenceEquals(source, TitleIcon) &&
			NavigationIconKind == ToolbarNavigationIconKind.TitleIcon;

		internal void ForwardNavigationIconStateTo(Toolbar destination)
		{
			if (BackButtonVisible)
			{
				destination.BackButtonVisible = true;
				destination.DrawerToggleVisible = DrawerToggleVisible;
			}
			else if (DrawerToggleVisible)
			{
				destination.DrawerToggleVisible = true;
				destination.BackButtonVisible = false;
			}
			else
			{
				destination.BackButtonVisible = false;
				destination.DrawerToggleVisible = false;
			}
		}

		public IElementHandler Handler
		{
			get => _handler;
			set
			{
				if (_handler == value)
					return;

				var oldHandler = _handler;
				OnHandlerChanging(_handler, value);
				_handler = value;

				// Covers toolbar handlers that do not derive from ElementHandler, which calls this from SetVirtualView.
				if (_handler is not null)
					RemapForControls();

				if (oldHandler?.VirtualView == this)
					oldHandler?.DisconnectHandler();
			}
		}

		partial void OnHandlerChanging(IElementHandler oldHandler, IElementHandler newHandler);
		public event PropertyChangedEventHandler PropertyChanged;

#if ANDROID || WINDOWS
		List<ToolbarItem> GetVisibleToolbarItems(PropertyChangedEventHandler itemChanged)
		{
			StopTrackingToolbarItems(itemChanged);
			var visibleItems = new List<ToolbarItem>();
			if (ToolbarItems is not null)
			{
				foreach (var item in ToolbarItems)
				{
					if (_trackedToolbarItems.Add(item))
						item.PropertyChanged += itemChanged;

					if (item.IsVisible)
						visibleItems.Add(item);
				}
			}

			return visibleItems;
		}

		void StopTrackingToolbarItems(PropertyChangedEventHandler itemChanged)
		{
			foreach (var item in _trackedToolbarItems)
				item.PropertyChanged -= itemChanged;

			_trackedToolbarItems.Clear();
		}

		void RefreshToolbarItems(ToolbarItem item)
		{
			var handler = Handler;
			if (handler is null)
				return;

			item.Dispatcher.DispatchIfRequired(() =>
			{
				if (ReferenceEquals(Handler, handler) && _trackedToolbarItems.Contains(item))
					handler.UpdateValue(nameof(ToolbarItems));
			});
		}
#endif

		public Maui.IElement Parent => _parent;

		private protected void SetProperty<T>(ref T backingStore, T value,
			[CallerMemberName] string propertyName = "")
		{
			if (EqualityComparer<T>.Default.Equals(backingStore, value))
				return;

			backingStore = value;
			NotifyPropertyChanged(propertyName);
		}

		// Used by derived toolbars that assign a backing field directly (to keep a specific update ordering)
		// but still need the handler and PropertyChanged subscribers to observe the change afterwards.
		private protected void NotifyPropertyChanged(string propertyName)
		{
			Handler?.UpdateValue(propertyName);
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
		}

		// The brush roots the proxy, not this subscription, so cleanup follows the toolbar's lifetime.
		sealed class BarBackgroundSubscription
		{
			public WeakBrushChangedProxy Proxy { get; } = new();

			~BarBackgroundSubscription() => Proxy?.Unsubscribe();
		}
	}
}
