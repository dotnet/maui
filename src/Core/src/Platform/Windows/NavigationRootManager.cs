using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Microsoft.Maui.Platform
{
	public partial class NavigationRootManager
	{
		readonly WeakReference<Window> _platformWindow;
		WindowRootView _rootView;
		bool _disconnected = true;
		bool _isWindowActive;
		bool? _titleBarVisible;
		bool? _nativeTitleBarVisible;
		internal event EventHandler? OnApplyTemplateFinished;

		public NavigationRootManager(Window platformWindow)
		{
			_platformWindow = new(platformWindow);
			_rootView = new WindowRootView();
			_rootView.BackRequested += OnBackRequested;
			_rootView.OnApplyTemplateFinished += WindowRootViewOnApplyTemplateFinished;

			var titleBar = platformWindow.GetAppWindow()?.TitleBar;
			if (titleBar is not null)
			{
				SetTitleBarVisibility(titleBar.ExtendsContentIntoTitleBar);
			}
		}

		internal void SetTitleBarVisibility(bool isVisible)
		{
			var platformWindow = _platformWindow.GetTargetOrDefault();
			if (platformWindow is null)
				return;

			_titleBarVisible = isVisible;

			// https://learn.microsoft.com/en-us/windows/apps/design/basics/titlebar-design
			// Standard title bar height is 32px
			// This should always get set by the code after but
			// we are setting it just in case
			var appbarHeight = isVisible ? 32 : 0;
			var titlebarMargins = new UI.Xaml.Thickness(0, 0, 0, 0);
			if (isVisible && UI.Windowing.AppWindowTitleBar.IsCustomizationSupported())
			{
				var titleBar = platformWindow.GetAppWindow()?.TitleBar;
				if (titleBar is not null)
				{
					var density = platformWindow.GetDisplayDensity();
					appbarHeight = (int)(titleBar.Height / density);
					titlebarMargins = new UI.Xaml.Thickness(titleBar.LeftInset, 0, titleBar.RightInset, 0);
				}
			}

			_rootView.UpdateAppTitleBar(
					appbarHeight,
					UI.Windowing.AppWindowTitleBar.IsCustomizationSupported() &&
					isVisible,
					titlebarMargins
				);
		}

		bool? GetNativeTitleBarVisibility()
		{
			if (_platformWindow.TryGetTarget(out var window) && window.GetAppWindow() is { } appWindow)
			{
				return appWindow.TitleBar.ExtendsContentIntoTitleBar &&
					appWindow.Presenter is UI.Windowing.OverlappedPresenter { HasTitleBar: true };
			}

			return null;
		}

		void OnWindowSizeChanged(object sender, WindowSizeChangedEventArgs args)
		{
			// Only follow changes to the native title bar mode. An ordinary resize must not
			// re-show a title bar the app hid, for example with TitleBar.IsVisible = false.
			if (GetNativeTitleBarVisibility() is bool isVisible && _nativeTitleBarVisible != isVisible)
			{
				_nativeTitleBarVisible = isVisible;
				if (_titleBarVisible != isVisible)
					SetTitleBarVisibility(isVisible);
			}
		}

		void WindowRootViewOnWindowTitleBarContentSizeChanged(object? sender, EventArgs e)
		{
			if (_disconnected)
				return;

			// A modal root can still receive size changes while the window handler is being disconnected.
			if (_platformWindow.TryGetTarget(out var platformWindow) &&
				platformWindow.GetWindow()?.Handler is { PlatformView: Window handlerWindow } handler &&
				handlerWindow == platformWindow)
			{
				handler.UpdateValue(nameof(IWindow.TitleBarDragRectangles));
			}
		}

		void WindowRootViewOnApplyTemplateFinished(object? sender, System.EventArgs e) =>
			OnApplyTemplateFinished?.Invoke(this, EventArgs.Empty);

		void OnBackRequested(NavigationView sender, NavigationViewBackRequestedEventArgs args)
		{
			_platformWindow.GetTargetOrDefault()?
				.GetWindow()?
				.BackButtonClicked();
		}

		internal FrameworkElement? AppTitleBar => _rootView.AppTitleBar;
		internal MauiToolbar? Toolbar => _rootView.Toolbar;
		public FrameworkElement RootView => _rootView;

		internal void Connect(IWindowHandler handler)
		{
			_ = handler.MauiContext ?? throw new InvalidOperationException($"{nameof(MauiContext)} should have been set by base class.");

			var platformWindow = _platformWindow.GetTargetOrDefault();
			if (platformWindow is null)
			{
				return;
			}

			var previousRootView = RootView;

			Disconnect();
			Connect(handler.VirtualView.Content?.ToPlatform(handler.MauiContext));

			if (platformWindow.Content is WindowRootViewContainer container)
			{
				if (previousRootView is not null && previousRootView != RootView)
				{
					container.RemovePage(previousRootView);
				}

				container.AddPage(RootView);
			}
		}

		public virtual void Connect(UIElement? platformView)
		{
			if (_rootView.Content != null)
			{
				// Clear out the toolbar that was set from the previous content
				SetToolbar(null);

				// We need to make sure to clear out the root view content
				// before creating the new view.
				// Otherwise the new view might try to act on the old content.
				// It might have code in the handler that retrieves this class.
				_rootView.Content = null;
			}

			_rootView.Content = platformView is NavigationView ? platformView : new RootNavigationView()
			{
				Content = platformView
			};

			if (_disconnected && _platformWindow.TryGetTarget(out var platformWindow))
			{
				platformWindow.Activated += OnWindowActivated;
				_rootView.ActualThemeChanged += OnRootViewActualThemeChanged;
				platformWindow.SizeChanged += OnWindowSizeChanged;
				_nativeTitleBarVisible = GetNativeTitleBarVisibility();
				_disconnected = false;
			}

			_rootView.OnWindowTitleBarContentSizeChanged += WindowRootViewOnWindowTitleBarContentSizeChanged;
		}

		public virtual void Disconnect()
		{
			_rootView.OnWindowTitleBarContentSizeChanged -= WindowRootViewOnWindowTitleBarContentSizeChanged;
			_rootView.ActualThemeChanged -= OnRootViewActualThemeChanged;

			if (_platformWindow.TryGetTarget(out var platformWindow))
			{
				platformWindow.Activated -= OnWindowActivated;
				platformWindow.SizeChanged -= OnWindowSizeChanged;
			}

			SetToolbar(null);

			_rootView.AppWindowId = null;

			if (_rootView.Content is RootNavigationView navView)
				navView.Content = null;

			_rootView.Content = null;
			_disconnected = true;
		}

		internal void SetMenuBar(MenuBar? menuBar)
		{
			_rootView.MenuBar = menuBar;
		}

		internal void SetToolbar(FrameworkElement? toolBar)
		{
			_rootView.Toolbar = toolBar as MauiToolbar;
		}

		internal string? WindowTitle
		{
			get => _rootView.WindowTitle;
			set => _rootView.WindowTitle = value;
		}

		internal void SetTitle(string? title) =>
			_rootView.WindowTitle = title;

		internal void SetTitleBar(ITitleBar? titlebar, IMauiContext? mauiContext)
		{
			if (_platformWindow.TryGetTarget(out var window))
			{
				_rootView.AppWindowId = window.GetAppWindow()?.Id;
				_rootView.SetTitleBar(titlebar, mauiContext);
			}
		}

		void OnWindowActivated(object sender, WindowActivatedEventArgs e)
		{
			_isWindowActive = e.WindowActivationState != WindowActivationState.Deactivated;
			UpdateWindowTitleForeground();
		}

		void OnRootViewActualThemeChanged(FrameworkElement sender, object args)
		{
			if (!_disconnected)
			{
				UpdateWindowTitleForeground();
			}
		}

		void UpdateWindowTitleForeground()
		{
			VisualStateManager.GoToState(_rootView, _isWindowActive ? "WindowActivated" : "WindowDeactivated", false);

			// The root theme event can run before WinUI refreshes the container's theme resource.
			// Low priority lets theme work that is already queued finish first.
			if (!_rootView.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, SyncWindowTitleForeground))
			{
				System.Diagnostics.Debug.WriteLine("Could not queue the window title foreground refresh.");
			}
		}

		void SyncWindowTitleForeground()
		{
			if (!_disconnected)
			{
				_rootView.SyncWindowTitleForeground();
			}
		}
	}
}
