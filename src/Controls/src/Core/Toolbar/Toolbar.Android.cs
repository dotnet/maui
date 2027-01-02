using System;
using System.Collections.Generic;
using System.ComponentModel;
using Android.Content;
using Android.Runtime;
using Android.Views;
using Google.Android.Material.AppBar;
using Microsoft.Maui.Controls.Diagnostics;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Handlers;
using AToolbar = AndroidX.AppCompat.Widget.Toolbar;
using LP = Android.Views.ViewGroup.LayoutParams;

namespace Microsoft.Maui.Controls
{
	public partial class Toolbar
	{
		IViewHandler? _platformTitleViewHandler;
		Container? _platformTitleView;
		List<IMenuItem> _currentMenuItems = new List<IMenuItem>();
		List<ToolbarItem> _currentToolbarItems = new List<ToolbarItem>();
		readonly NativeElementRegistrationSet _nativeMenuRegistrations = new NativeElementRegistrationSet();

		Brush? _currentBarBackground;
		private int? _defaultStartInset;

		NavigationRootManager? NavigationRootManager =>
			Handler?.MauiContext?.GetNavigationRootManager();

		MaterialToolbar PlatformView => Handler?.PlatformView as MaterialToolbar ?? throw new InvalidOperationException("Native View not set");

		partial void OnHandlerChanging(IElementHandler oldHandler, IElementHandler newHandler)
		{
			if (newHandler is null ||
				!ReferenceEquals(oldHandler?.PlatformView, newHandler.PlatformView))
			{
				StopTrackingToolbarItems(OnTrackedToolbarItemPropertyChanged);
				_nativeMenuRegistrations.Clear();
			}

			if (newHandler == null)
			{
				_platformTitleView?.Child = null;

				if (_currentBarBackground is GradientBrush currentGradientBrush)
				{
					if (ReferenceEquals(currentGradientBrush.Parent, this))
					{
						currentGradientBrush.Parent = null;
					}

					currentGradientBrush.InvalidateGradientBrushRequested -= OnBarBackgroundChanged;
				}
				_currentBarBackground = null;

				Controls.Platform.ToolbarExtensions.DisposeMenuItems(
					oldHandler?.PlatformView as AToolbar,
					_currentToolbarItems,
					OnToolbarItemPropertyChanged);
			}
			else if (newHandler.MauiContext?.Context != oldHandler?.MauiContext?.Context)
			{
				// Platform Title View is from a previous activity context so we just want to null it out
				_platformTitleView = null;
			}
		}

		void OnToolbarItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName != nameof(ToolbarItem.IsVisible) && sender is ToolbarItem ti)
				PlatformView.OnToolbarItemPropertyChanged(
					e,
					ti,
					_currentToolbarItems,
					MauiContext!,
					BarTextColor,
					OnToolbarItemPropertyChanged,
					_currentMenuItems,
					_currentToolbarItems,
					updateMenuItemIcon: UpdateMenuItemIcon,
					nativeElementRegistrations: _nativeMenuRegistrations,
					nativeToolbarOwner: Parent);
		}

		void OnTrackedToolbarItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			if (sender is ToolbarItem item &&
				(e.PropertyName == nameof(ToolbarItem.IsVisible) ||
					(e.PropertyName == nameof(ToolbarItem.Group) && item is { IsVisible: true, Order: ToolbarItemOrder.Secondary })))
			{
				RefreshToolbarItems(item);
			}
		}

		void UpdateMenuItemIcon(Context context, IMenuItem menuItem, ToolbarItem toolBarItem)
		{
			_ = MauiContext ?? throw new ArgumentNullException(nameof(MauiContext));
			MauiContext.UpdateMenuItemIcon(menuItem, toolBarItem, null);
		}

		void UpdateMenu()
		{
			_ = MauiContext ?? throw new ArgumentNullException(nameof(MauiContext));

			if (_currentMenuItems == null)
				return;

			PlatformView.UpdateMenuItems(
				GetVisibleToolbarItems(OnTrackedToolbarItemPropertyChanged),
				MauiContext,
				BarTextColor,
				OnToolbarItemPropertyChanged,
				_currentMenuItems,
				_currentToolbarItems,
				updateMenuItemIcon: UpdateMenuItemIcon,
				nativeElementRegistrations: _nativeMenuRegistrations,
				nativeToolbarOwner: Parent);
		}

		internal void RefreshNativeElementRegistrationsForSearch(bool searchExpanded)
		{
			if (searchExpanded)
			{
				_nativeMenuRegistrations.UnregisterDiscriminator(
					NativeElementDiscriminators.TitleView);
				_nativeMenuRegistrations.UnregisterDiscriminator(
					NativeElementDiscriminators.RealizedView);
				return;
			}

			if (Parent is null || Handler?.PlatformView is not AToolbar toolbar)
				return;

			_nativeMenuRegistrations.AdvanceLifecycle();
			Controls.Platform.ToolbarExtensions.RegisterToolbarChrome(
				toolbar,
				Parent,
				_nativeMenuRegistrations);
		}

		void UpdateTitleView()
		{
			_ = MauiContext ?? throw new ArgumentNullException(nameof(MauiContext));
			_ = MauiContext.Context ?? throw new ArgumentNullException(nameof(MauiContext.Context));

			VisualElement titleView = TitleView;

			if (titleView == null)
			{
				_platformTitleView?.RemoveFromParent();
				return;
			}

			titleView.ToPlatformForHandler(MauiContext);
			_platformTitleViewHandler = titleView.Handler;

			if (_platformTitleView == null || _platformTitleView.Context != MauiContext.Context)
			{
				var context = MauiContext.Context!;
				_platformTitleView = new Container(context);
				var layoutParams = new MaterialToolbar.LayoutParams(LP.MatchParent, LP.MatchParent);
				_platformTitleView.LayoutParameters = layoutParams;
			}

			if (_platformTitleView.Parent != PlatformView)
			{
				_platformTitleView.RemoveFromParent();
				PlatformView.AddView(_platformTitleView);

				// Removes the default left margin
				if (_platformTitleView.Parent is AToolbar parent)
				{
					if (titleView is Layout layout && (layout.IsSet(View.MarginProperty) || layout.IsSet(View.HorizontalOptionsProperty)))
					{
						_defaultStartInset ??= parent.ContentInsetStart;
						parent.SetContentInsetsAbsolute(0, 0);
					}
					else if (_defaultStartInset.HasValue)
					{
						parent.SetContentInsetsAbsolute(_defaultStartInset.Value, 0);
					}
				}
			}

			_platformTitleView.Child = (IPlatformViewHandler?)_platformTitleViewHandler;
		}

		void UpdateBarBackground()
		{
			if (_currentBarBackground is GradientBrush oldBarBackground)
			{
				oldBarBackground.Parent = null;
				oldBarBackground.InvalidateGradientBrushRequested -= OnBarBackgroundChanged;
			}

			_currentBarBackground = BarBackground;

			if (_currentBarBackground is GradientBrush newBarBackground && Parent is Element parent)
			{
				newBarBackground.Parent = parent;
				newBarBackground.InvalidateGradientBrushRequested += OnBarBackgroundChanged;
			}

			RefreshBarBackground();
		}

		void OnBarBackgroundChanged(object? sender, EventArgs e)
		{
			RefreshBarBackground();
		}

		void RefreshBarBackground()
		{
			if (Handler?.PlatformView is MaterialToolbar materialToolbar)
			{
				materialToolbar.UpdateBarBackground(this);

				if (this is NavigationPageToolbar { Parent: Window })
				{
					AndroidSystemChrome.UpdateBottomChrome(materialToolbar, _currentBarBackground);
				}
			}
		}

		public static void MapBarTextColor(ToolbarHandler arg1, Toolbar arg2) =>
			MapBarTextColor((IToolbarHandler)arg1, arg2);

		public static void MapBarBackground(ToolbarHandler arg1, Toolbar arg2) =>
			MapBarBackground((IToolbarHandler)arg1, arg2);

		public static void MapBackButtonTitle(ToolbarHandler arg1, Toolbar arg2) =>
			MapBackButtonTitle((IToolbarHandler)arg1, arg2);

		public static void MapBackButtonAccessibilityLabel(ToolbarHandler arg1, Toolbar arg2) =>
			MapBackButtonAccessibilityLabel((IToolbarHandler)arg1, arg2);

		public static void MapToolbarItems(ToolbarHandler arg1, Toolbar arg2) =>
			MapToolbarItems((IToolbarHandler)arg1, arg2);

		public static void MapTitle(ToolbarHandler arg1, Toolbar arg2) =>
			MapTitle((IToolbarHandler)arg1, arg2);

		public static void MapIconColor(ToolbarHandler arg1, Toolbar arg2) =>
			MapIconColor((IToolbarHandler)arg1, arg2);

		public static void MapTitleView(ToolbarHandler arg1, Toolbar arg2) =>
			MapTitleView((IToolbarHandler)arg1, arg2);

		public static void MapTitleIcon(ToolbarHandler arg1, Toolbar arg2) =>
			MapTitleIcon((IToolbarHandler)arg1, arg2);

		public static void MapBackButtonVisible(ToolbarHandler arg1, Toolbar arg2) =>
			MapBackButtonVisible((IToolbarHandler)arg1, arg2);

		public static void MapIsVisible(ToolbarHandler arg1, Toolbar arg2) =>
			MapIsVisible((IToolbarHandler)arg1, arg2);

		public static void MapDrawerToggleVisible(ToolbarHandler arg1, Toolbar arg2) =>
			MapDrawerToggleVisible((IToolbarHandler)arg1, arg2);



		public static void MapBarTextColor(IToolbarHandler arg1, Toolbar arg2)
		{
			arg1.PlatformView.UpdateBarTextColor(arg2);
			arg2.UpdateMenu();
		}

		public static void MapBarBackground(IToolbarHandler arg1, Toolbar arg2)
		{
			arg2.UpdateBarBackground();
		}

		public static void MapBackButtonTitle(IToolbarHandler arg1, Toolbar arg2)
		{
			arg1.PlatformView.UpdateBackButton(arg2);
		}

		public static void MapBackButtonAccessibilityLabel(IToolbarHandler arg1, Toolbar arg2)
		{
			arg1.PlatformView.UpdateBackButton(arg2);
		}

		public static void MapToolbarItems(IToolbarHandler arg1, Toolbar arg2)
		{
			arg2.UpdateMenu();
		}

		public static void MapTitle(IToolbarHandler arg1, Toolbar arg2)
		{
			arg1.PlatformView.UpdateTitle(arg2);
			arg2.UpdateMenu();
		}

		public static void MapIconColor(IToolbarHandler arg1, Toolbar arg2)
		{
			arg1.PlatformView.UpdateIconColor(arg2);
		}

		public static void MapTitleView(IToolbarHandler arg1, Toolbar arg2)
		{
			arg2.UpdateTitleView();
			arg2.UpdateMenu();
		}

		public static void MapTitleIcon(IToolbarHandler arg1, Toolbar arg2)
		{
			arg1.PlatformView.UpdateTitleIcon(arg2);
		}

		public static void MapBackButtonVisible(IToolbarHandler arg1, Toolbar arg2)
		{
			arg1.PlatformView.UpdateBackButton(arg2);
		}

		public static void MapIsVisible(IToolbarHandler arg1, Toolbar arg2)
		{
			arg1.PlatformView.UpdateIsVisible(arg2);
		}

		public static void MapDrawerToggleVisible(IToolbarHandler arg1, Toolbar arg2)
		{
			arg1.PlatformView.UpdateBackButton(arg2);
		}





		internal class Container : ViewGroup, IVisualTreeElementProvidable
		{
			IPlatformViewHandler? _child;

			public Container(Context context) : base(context)
			{
			}

			IVisualTreeElement? IVisualTreeElementProvidable.GetElement() => _child?.VirtualView as IVisualTreeElement;

			public IPlatformViewHandler? Child
			{
				set
				{
					RemoveAllViews();

					_child = value;

					if (_child != null)
					{
						var platformView = _child.ToPlatform();
						platformView.RemoveFromParent();
						if (platformView != null)
							AddView(platformView);
					}
				}
			}

			protected override void OnLayout(bool changed, int l, int t, int r, int b)
			{
				_child?.LayoutVirtualView(l, t, r, b);
			}

			protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec)
			{
				if (_child?.PlatformView == null)
				{
					SetMeasuredDimension(0, 0);
					return;
				}

				var size = _child.MeasureVirtualView(widthMeasureSpec, heightMeasureSpec);
				SetMeasuredDimension((int)size.Width, (int)size.Height);
			}
		}
	}
}
