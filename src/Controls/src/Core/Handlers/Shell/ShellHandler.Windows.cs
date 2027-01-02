#nullable disable
using System;
using System.Runtime.InteropServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls.Platform;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using WBorder = Microsoft.UI.Xaml.Controls.Border;
using WScrollMode = Microsoft.UI.Xaml.Controls.ScrollMode;

namespace Microsoft.Maui.Controls.Handlers
{
	public partial class ShellHandler : ViewHandler<Shell, ShellView>
	{
		// SAFETY: HWND is an opaque handle; this API returns a window property without exposing or dereferencing managed memory.
		[DllImport("user32.dll", SetLastError = true)]
		static unsafe extern int GetWindowLong(IntPtr hWnd, int nIndex);

		// SAFETY: HWND is an opaque handle; this API receives a scalar window style, not a pointer or managed buffer.
		[DllImport("user32.dll", SetLastError = true)]
		static unsafe extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

		const int GWL_EXSTYLE = -20;
		const int WS_EX_LAYOUTRTL = 0x00400000;
		ScrollViewer _scrollViewer;
		double? _topAreaHeight = null;
		double? _headerHeight = null;
		double? _headerOffset = null;
		Shell _toolbarShell;
		EventHandler<ShellNavigatedEventArgs> _shellNavigatedHandler;

		protected override ShellView CreatePlatformView()
		{
			var shellView = new ShellView();
			shellView.SetElement(VirtualView);
			return shellView;
		}

		protected override void ConnectHandler(ShellView platformView)
		{
			base.ConnectHandler(platformView);

			if (platformView is MauiNavigationView mauiNavigationView)
				mauiNavigationView.OnApplyTemplateFinished += OnApplyTemplateFinished;

			platformView.Loaded += OnLoaded;
			platformView.PaneOpened += OnPaneOpened;
			platformView.PaneOpening += OnPaneOpening;
			platformView.PaneClosing += OnPaneClosing;
			platformView.ItemInvoked += OnMenuItemInvoked;
		}

		private void OnLoaded(object sender, UI.Xaml.RoutedEventArgs e)
		{
			UpdateValue(nameof(Shell.FlyoutIcon));
			UpdateValue(nameof(Shell.FlyoutBackground));
			UpdateValue(nameof(Shell.FlyoutBackgroundImage));
			UpdateValue(nameof(Shell.FlyoutVerticalScrollMode));
		}

		protected override void DisconnectHandler(ShellView platformView)
		{
			if (_toolbarShell != null)
			{
				_toolbarShell.Navigated -= _shellNavigatedHandler;
				_toolbarShell = null;
			}

			base.DisconnectHandler(platformView);

			if (platformView is MauiNavigationView mauiNavigationView)
				mauiNavigationView.OnApplyTemplateFinished -= OnApplyTemplateFinished;

			platformView.Loaded -= OnLoaded;
			platformView.PaneOpened -= OnPaneOpened;
			platformView.PaneOpening -= OnPaneOpening;
			platformView.PaneClosing -= OnPaneClosing;
			platformView.ItemInvoked -= OnMenuItemInvoked;

			platformView.Disconnect();
		}

		void OnMenuItemInvoked(Microsoft.UI.Xaml.Controls.NavigationView sender, Microsoft.UI.Xaml.Controls.NavigationViewItemInvokedEventArgs args)
		{
			var item = args.InvokedItemContainer?.DataContext;

			if (item is NavigationViewItemViewModel nvm && nvm.Data is Element e)
				(VirtualView as IShellController)?.OnFlyoutItemSelected(e);
			else if (item is Element e2)
				(VirtualView as IShellController)?.OnFlyoutItemSelected(e2);
		}

		void OnApplyTemplateFinished(object sender, System.EventArgs e)
		{
			if (PlatformView == null)
				return;

			_scrollViewer = PlatformView.MenuItemsScrollViewer;

			UpdateValue(nameof(Shell.FlyoutHeaderBehavior));
		}

		void OnPaneOpened(UI.Xaml.Controls.NavigationView sender, object args)
		{
			PlatformView.UpdateFlyoutBackdrop();
		}

		void OnPaneClosing(UI.Xaml.Controls.NavigationView sender, UI.Xaml.Controls.NavigationViewPaneClosingEventArgs args)
		{
			args.Cancel = true;
			VirtualView.FlyoutIsPresented = false;
		}

		void OnPaneOpening(UI.Xaml.Controls.NavigationView sender, object args)
		{
			UpdateValue(nameof(Shell.FlyoutBackground));
			UpdateValue(nameof(Shell.FlyoutVerticalScrollMode));
			UpdateValue(nameof(Shell.FlyoutBackgroundImage));
			PlatformView.UpdateFlyoutBackdrop();
			PlatformView.UpdateFlyoutPosition();
			VirtualView.FlyoutIsPresented = true;
		}

		public override void SetVirtualView(IView view)
		{
			if (_toolbarShell != null)
				_toolbarShell.Navigated -= _shellNavigatedHandler;

			base.SetVirtualView(view);

			_toolbarShell = (Shell)view;
			_toolbarShell.Navigated += _shellNavigatedHandler ??= OnShellNavigated;

			if (PlatformView.Element != view)
				PlatformView.SetElement((Shell)view);
		}

		void OnShellNavigated(object sender, ShellNavigatedEventArgs args)
		{
			if (_toolbarShell is not Shell rootShell ||
				!ReferenceEquals(sender, rootShell) ||
				!ReferenceEquals(((IElementHandler)this).VirtualView, rootShell) ||
				rootShell.RealParent is not { } parent ||
				rootShell.Window == null ||
				MauiContext is not { } context)
				return;

			for (; !Application.IsApplicationOrWindowOrNull(parent); parent = parent.RealParent)
			{
				if (parent is not Shell parentShell)
					continue;

				if (parentShell.CurrentPage != rootShell)
					return;

				// A modal Shell has its own navigation root.
				if (parentShell.GetCurrentShellPage() != rootShell)
					break;

				rootShell = parentShell;
			}

			var visibleShell = rootShell;
			while (visibleShell.GetCurrentShellPage() is Shell nestedShell && visibleShell.CurrentPage == nestedShell)
				visibleShell = nestedShell;

			var toolbar = ((IToolbarElement)visibleShell).Toolbar;
			var navigationRoot = context.GetNavigationRootManager();
			var platformToolbar = toolbar?.Handler?.PlatformView;
			if (platformToolbar == null || !ReferenceEquals(platformToolbar, navigationRoot.Toolbar))
				visibleShell.Handler?.UpdateValue(nameof(IToolbarElement.Toolbar));

			// A retained child need not raise Navigated when its ancestor reveals it again.
			if (visibleShell != sender && toolbar is ShellToolbar shellToolbar &&
				shellToolbar.Handler?.PlatformView is { } installedToolbar && ReferenceEquals(installedToolbar, navigationRoot.Toolbar))
				shellToolbar.ApplyChanges();
		}

		public static void MapFlyoutBackdrop(ShellHandler handler, Shell view)
		{
			if (Brush.IsNullOrEmpty(view.FlyoutBackdrop))
				handler.PlatformView.FlyoutBackdrop = null;
			else
				handler.PlatformView.FlyoutBackdrop = view.FlyoutBackdrop;
		}

		public static void MapCurrentItem(ShellHandler handler, Shell view)
		{
			handler.PlatformView.SwitchShellItem(view.CurrentItem, true);
		}

		public static void MapFlyoutBackground(ShellHandler handler, Shell view)
		{
			handler.PlatformView.UpdatePaneBackground(
				!Brush.IsNullOrEmpty(view.FlyoutBackground) ?
					view.FlyoutBackground :
					view.FlyoutBackgroundColor?.AsPaint());
		}

		public static void MapFlyoutBackgroundImage(ShellHandler handler, Shell view)
		{
			if (handler.PlatformView is null)
				return;

			if (view.FlyoutBackgroundImage is null)
				handler.UpdateValue(nameof(Shell.FlyoutBackground));

			var provider = handler.GetRequiredService<IImageSourceServiceProvider>();
			handler.PlatformView.UpdateBackgroundImageSourceAsync(view.FlyoutBackgroundImage, provider, view.FlyoutBackgroundImageAspect).FireAndForget(handler);
		}

		static bool TintFlyoutIcon =>
			AppContext.TryGetSwitch("Microsoft.Maui.Controls.Windows.TintShellFlyoutIcon", out var enabled) && enabled;

		static void MapFlyoutIconForeground(ShellHandler handler, Shell view)
		{
			if (TintFlyoutIcon && view?.FlyoutIcon is not null)
				handler.UpdateValue(nameof(Shell.FlyoutIcon));
		}

		public static void MapFlyoutIcon(ShellHandler handler, Shell view)
		{
			if (handler.PlatformView is null || view is null)
				return;

			var flyoutIcon = view.FlyoutIcon;
			var provider = handler.GetRequiredService<IImageSourceServiceProvider>();
			var tint = TintFlyoutIcon;
			var foreground = tint ? Shell.GetForegroundColor(view) : null;

			handler.PlatformView.UpdateFlyoutIconAsync(flyoutIcon, provider).FireAndForget(handler);
		}

		public static void MapFlyoutVerticalScrollMode(ShellHandler handler, Shell view)
		{
			handler.PlatformView.UpdateFlyoutVerticalScrollMode((WScrollMode)(int)view.FlyoutVerticalScrollMode);
		}

		public static void MapFlyout(ShellHandler handler, IFlyoutView flyoutView)
		{
			if (handler.PlatformView is RootNavigationView rnv)
				rnv.FlyoutView = flyoutView.Flyout;

			handler.PlatformView.FlyoutCustomContent = flyoutView.Flyout?.ToPlatform(handler.MauiContext);

		}

		internal static void MapFlowDirection(ShellHandler handler, Shell view)
		{
			handler.PlatformView.UpdateFlowDirection(view);
			var windowRootView = handler.MauiContext?.GetNavigationRootManager()?.RootView as WindowRootView;
			var window = handler.MauiContext?.Services?.GetService<Microsoft.UI.Xaml.Window>();

			if (window == null)
				return;

			var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(window);
			var isRtl = view.FlowDirection == FlowDirection.RightToLeft;
			int exStyle;
			// SAFETY: hwnd is the live window handle returned by WinRT interop; no managed memory is exposed.
			unsafe
			{
				exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
			}

			// Apply or remove WS_EX_LAYOUTRTL to mirror the window including title bar buttons
			var newExStyle = isRtl ? (exStyle | WS_EX_LAYOUTRTL) : (exStyle & ~WS_EX_LAYOUTRTL);
			if (exStyle != newExStyle)
			{
				// SAFETY: hwnd is the live window handle returned by WinRT interop; the style is a scalar value.
				unsafe
				{
					SetWindowLong(hwnd, GWL_EXSTYLE, newExStyle);
				}
			}

			if (windowRootView != null)
				windowRootView.FlowDirection = isRtl ? Microsoft.UI.Xaml.FlowDirection.RightToLeft : Microsoft.UI.Xaml.FlowDirection.LeftToRight;
		}

		public static void MapIsPresented(ShellHandler handler, IFlyoutView flyoutView)
		{
			// WinUI Will close the pane inside of the apply template code
			// so we wait until the control is loaded before applying IsPresented
			if (handler.PlatformView.IsLoaded)
				handler.PlatformView.IsPaneOpen = flyoutView.IsPresented;
		}

		public static void MapFlyoutWidth(ShellHandler handler, IFlyoutView flyoutView)
		{
			handler.PlatformView.UpdateFlyoutWidth(flyoutView);
		}

		public static void MapFlyoutBehavior(ShellHandler handler, IFlyoutView flyoutView)
		{
			handler.PlatformView.UpdateFlyoutBehavior(flyoutView);
		}

		public static void MapFlyoutFooter(ShellHandler handler, Shell view)
		{
			if (handler.PlatformView.PaneFooter == null)
				handler.PlatformView.PaneFooter = new ShellFooterView(view);
		}

		public static void MapFlyoutHeader(ShellHandler handler, Shell view)
		{
			if (handler.PlatformView.PaneHeader == null)
				handler.PlatformView.PaneHeader = new ShellHeaderView(view);
		}

		public static void MapFlyoutHeaderBehavior(ShellHandler handler, Shell view)
		{
			handler.UpdateFlyoutHeaderBehavior(view);
		}

		public static void MapItems(ShellHandler handler, Shell view)
		{
			handler.PlatformView.UpdateMenuItemSource();
			handler.UpdateValue(nameof(Shell.CurrentItem));
		}

		public static void MapFlyoutItems(ShellHandler handler, Shell view)
		{
			handler.PlatformView.UpdateMenuItemSource();
			handler.UpdateValue(nameof(Shell.CurrentItem));
		}

		void UpdateFlyoutHeaderBehavior(Shell view)
		{
			var flyoutHeader = (ShellHeaderView)PlatformView.PaneHeader;

			if (view.FlyoutHeaderBehavior == FlyoutHeaderBehavior.Default ||
				view.FlyoutHeaderBehavior == FlyoutHeaderBehavior.Fixed)
			{
				var defaultHeight = _headerHeight;
				var defaultTranslateY = _headerOffset;

				UpdateFlyoutHeaderTransformation(flyoutHeader, defaultHeight, defaultTranslateY);
				return;
			}

			if (_scrollViewer != null)
			{
				_scrollViewer.ViewChanged -= OnScrollViewerViewChanged;
				_scrollViewer.ViewChanged += OnScrollViewerViewChanged;
			}
		}

		void UpdateFlyoutHeaderTransformation(ShellHeaderView flyoutHeader, double? height, double? translationY)
		{
			if (translationY.HasValue)
			{
				flyoutHeader.RenderTransform = new CompositeTransform
				{
					TranslateY = translationY.Value
				};
			}

			if (height.HasValue)
			{
				flyoutHeader.Height = height.Value;
			}
		}

		void OnScrollViewerViewChanged(object sender, ScrollViewerViewChangedEventArgs e)
		{
			if (_scrollViewer == null)
				return;

			var flyoutHeader = PlatformView?.PaneHeader as ShellHeaderView;

			if (flyoutHeader == null)
				return;

			if (_headerHeight == null)
				_headerHeight = flyoutHeader.ActualHeight;

			if (_headerOffset == null)
			{
				if (flyoutHeader.RenderTransform is CompositeTransform compositeTransform)
					_headerOffset = compositeTransform.TranslateY;
				else
					_headerOffset = 0;
			}

			switch (VirtualView?.FlyoutHeaderBehavior)
			{
				case FlyoutHeaderBehavior.Scroll:
					var scrollHeight = Math.Max(_headerHeight.Value - _scrollViewer.VerticalOffset, 0);
					var scrollTranslateY = -_scrollViewer.VerticalOffset;

					UpdateFlyoutHeaderTransformation(flyoutHeader, scrollHeight, scrollTranslateY);
					break;
				case FlyoutHeaderBehavior.CollapseOnScroll:

					if (_topAreaHeight == null)
						_topAreaHeight = Math.Max(PlatformView.TopNavArea?.ActualHeight ?? 0, _headerHeight.Value);

					var calculatedHeight = _headerHeight.Value - _scrollViewer.VerticalOffset;
					var collapseOnScrollHeight = calculatedHeight < _topAreaHeight.Value ? _topAreaHeight.Value : calculatedHeight;

					var offsetY = -_scrollViewer.VerticalOffset;
					var maxOffsetY = -_topAreaHeight.Value;
					var collapseOnScrollTranslateY = offsetY < maxOffsetY ? maxOffsetY : offsetY;

					UpdateFlyoutHeaderTransformation(flyoutHeader, collapseOnScrollHeight, collapseOnScrollTranslateY);
					break;
			}
		}
	}
}
