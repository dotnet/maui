using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using Microsoft.Maui.Graphics;
using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.Win32;
using Windows.Foundation;
using FRect = Windows.Foundation.Rect;
using Rect32 = Windows.Graphics.RectInt32;
using ViewManagement = Windows.UI.ViewManagement;
using WThickness = Microsoft.UI.Xaml.Thickness;

namespace Microsoft.Maui.Platform
{
	[WinRT.GeneratedBindableCustomProperty(new[] { nameof(WindowTitle), nameof(WindowTitleMargin), nameof(WindowTitleIconVisibility), nameof(WindowTitleForeground), nameof(WindowTitleBarContentControlVisibility), nameof(WindowTitleBarContentControlMinHeight) }, new Type[] { })]
	public partial class WindowRootView : ContentControl
	{
		public static readonly DependencyProperty AppTitleBarTemplateProperty
			= DependencyProperty.Register(nameof(AppTitleBarTemplate), typeof(object), typeof(WindowRootView),
				new PropertyMetadata(null, OnAppTitleBarTemplateChanged));

		double _appTitleBarHeight;
		bool _useCustomAppTitleBar;
		internal event EventHandler? OnApplyTemplateFinished;
		internal event EventHandler? OnWindowTitleBarContentSizeChanged;
		internal event EventHandler? ContentChanged;
		MauiToolbar? _toolbar;
		MenuBar? _menuBar;
		ITitleBar? _titleBar;
		long? _titleBarVisibilityToken;
		FrameworkElement? _appTitleBar;
		TemplateValueSource? _templateTitleText, _templateTitleForeground;
		TemplateValueSource? _templateTitleBarMinHeight, _templateTitleBarVisibility;
		TemplateValueSource? _templateTitleMargin, _templateTitleIconVisibility;
		long _appTitleBarContainerForegroundChangedToken;
		long _appTitleBarContentTemplateChangedToken;
		long _appTitleBarContentTemplateSelectorChangedToken;
		EventHandler<object>? _defaultAppTitleBarLayoutUpdated;
		bool _waitingForStockAppTitleBar;
		bool _hasTitleBarImage;
		ViewManagement.UISettings _viewSettings;
		public event TypedEventHandler<NavigationView, NavigationViewBackRequestedEventArgs>? BackRequested;

		public WindowRootView()
		{
			IsTabStop = false;
			PassthroughTitlebarElements = new List<FrameworkElement>();
			_viewSettings = new ViewManagement.UISettings();
			Loaded += OnLoaded;
			Unloaded += OnUnloaded;
		}

		void OnLoaded(object sender, RoutedEventArgs e)
		{
			_viewSettings.ColorValuesChanged -= ViewSettingsColorValuesChanged;
			_viewSettings.ColorValuesChanged += ViewSettingsColorValuesChanged;
			ApplyTitlebarColorPrevalence();
		}

		void OnUnloaded(object sender, RoutedEventArgs e)
		{
			_viewSettings.ColorValuesChanged -= ViewSettingsColorValuesChanged;
		}

		internal double AppTitleBarActualHeight => AppTitleBarContentControl?.ActualHeight ?? 0;
		internal ContentControl? AppTitleBarContentControl { get; private set; }
		internal FrameworkElement? AppTitleBarContainer { get; private set; }

		Image? AppFontIcon { get; set; }
		internal TextBlock? AppTitle { get; private set; }
		internal WindowId? AppWindowId { get; set; }

		public RootNavigationView? NavigationViewControl { get; private set; }

		internal MauiToolbar? Toolbar
		{
			get => _toolbar;
			set
			{
				_toolbar?.SetMenuBar(null);

				_toolbar = value;
				if (NavigationViewControl != null)
					NavigationViewControl.Toolbar = Toolbar;

				_toolbar?.SetMenuBar(MenuBar);
			}
		}

		internal MenuBar? MenuBar
		{
			get => _menuBar;
			set
			{
				_menuBar = value;
				Toolbar?.SetMenuBar(value);
			}
		}

		internal ITitleBar? TitleBar => _titleBar;

		public DataTemplate? AppTitleBarTemplate
		{
			get => (DataTemplate?)GetValue(AppTitleBarTemplateProperty);
			set => SetValue(AppTitleBarTemplateProperty, value);
		}

		internal FrameworkElement? AppTitleBar
		{
			get
			{
				if (_appTitleBar != null)
					return _appTitleBar;

				if (AppTitleBarContentControl is null)
					return null;

				var cp = AppTitleBarContentControl.GetFirstDescendant<ContentPresenter>();

				if (cp is null)
					return null;

				_appTitleBar = cp.GetFirstDescendant<FrameworkElement>();
				return _appTitleBar ?? cp;
			}
		}

		internal void UpdateAppTitleBar(int appTitleBarHeight, bool useCustomAppTitleBar, WThickness margin)
		{
			_useCustomAppTitleBar = useCustomAppTitleBar;
			WindowTitleBarContentControlMinHeight = appTitleBarHeight;

			double topMargin = appTitleBarHeight;
			if (AppTitleBarContentControl != null)
			{
				topMargin = Math.Min(appTitleBarHeight, AppTitleBarContentControl.ActualHeight);
			}

			if (useCustomAppTitleBar)
			{
				WindowTitleBarContentControlVisibility = UI.Xaml.Visibility.Visible;
			}
			else
			{
				WindowTitleBarContentControlVisibility = UI.Xaml.Visibility.Collapsed;
			}

			WindowTitleMargin = margin;
			UpdateRootNavigationViewMargins(topMargin);
			this.RefreshThemeResources();
		}

		protected override void OnApplyTemplate()
		{
			if (AppTitleBarContainer is not null)
				AppTitleBarContainer.Loaded -= OnAppTitleBarContainerLoaded;

			if (AppTitleBarContainer is Control oldContainer)
				oldContainer.UnregisterPropertyChangedCallback(Control.ForegroundProperty, _appTitleBarContainerForegroundChangedToken);

			if (AppTitleBarContentControl is { } oldControl)
			{
				oldControl.UnregisterPropertyChangedCallback(ContentTemplateProperty, _appTitleBarContentTemplateChangedToken);
				oldControl.UnregisterPropertyChangedCallback(ContentTemplateSelectorProperty, _appTitleBarContentTemplateSelectorChangedToken);
				StopWaitingForAppTitleBarLayout(oldControl);
				oldControl.SizeChanged -= OnAppTitleBarContentControlSizeChanged;
				if (WindowTitleBarContent is { } customContent && ReferenceEquals(oldControl.Content, customContent))
					oldControl.Content = null;
			}

			_templateTitleBarMinHeight = null;
			_templateTitleBarVisibility = null;
			ResetAppTitleBarControls();
			base.OnApplyTemplate();

			AppTitleBarContainer = (FrameworkElement)GetTemplateChild("AppTitleBarContainer");
			AppTitleBarContentControl = (ContentControl?)GetTemplateChild("AppTitleBarContentControl") ??
				AppTitleBarContainer.GetDescendantByName<ContentControl>("AppTitleBarContentControl");

			if (AppTitleBarContainer is Control container)
			{
				_appTitleBarContainerForegroundChangedToken = container.RegisterPropertyChangedCallback(
					Control.ForegroundProperty, OnAppTitleBarContainerForegroundChanged);
			}

			SyncWindowTitleForeground();

			if (AppTitleBarContentControl != null)
			{
				LoadAppTitleBarContainer();
			}
			else
			{
				AppTitleBarContainer.Loaded += OnAppTitleBarContainerLoaded;
			}

			OnApplyTemplateFinished?.Invoke(this, EventArgs.Empty);

			UpdateAppTitleBarMargins();
		}

		internal void SyncWindowTitleForeground()
		{
			if (AppTitleBarContainer is Control container)
			{
				WindowTitleForeground = container.Foreground;
			}
		}

		// WinUI can refresh the container's theme brush after the root's theme event has been handled.
		void OnAppTitleBarContainerForegroundChanged(DependencyObject sender, DependencyProperty property) =>
			SyncWindowTitleForeground();

		void OnAppTitleBarContainerLoaded(object sender, RoutedEventArgs e)
		{
			if (AppTitleBarContainer != null)
			{
				AppTitleBarContainer.Loaded -= OnAppTitleBarContainerLoaded;

				AppTitleBarContentControl =
					AppTitleBarContainer.GetDescendantByName<ContentControl>("AppTitleBarContentControl");
			}

			LoadAppTitleBarContainer();
		}

		void LoadAppTitleBarContainer()
		{
			if (AppTitleBarContentControl == null)
				return;

			_appTitleBarContentTemplateChangedToken = AppTitleBarContentControl.RegisterPropertyChangedCallback(
				ContentTemplateProperty, OnAppTitleBarContentTemplateChanged);
			_appTitleBarContentTemplateSelectorChangedToken = AppTitleBarContentControl.RegisterPropertyChangedCallback(
				ContentTemplateSelectorProperty, OnAppTitleBarContentTemplateChanged);

			_ = AppTitleBar;
			if (WindowTitleBarContent is null && _appTitleBar is null)
			{
				UpdateDefaultAppTitleBar();
				WaitForAppTitleBarLayout(AppTitleBarContentControl);
			}
			else
				LoadAppTitleBarControls();

			OnWindowTitleBarContentSizeChanged?.Invoke(AppTitleBarContentControl, EventArgs.Empty);
			AppTitleBarContentControl.SizeChanged += OnAppTitleBarContentControlSizeChanged;

			UpdateTitleBarContentSize();
		}

		void OnAppTitleBarContentControlSizeChanged(object sender, SizeChangedEventArgs e)
		{
			OnWindowTitleBarContentSizeChanged?.Invoke(sender, EventArgs.Empty);
			UpdateTitleBarContentSize();
		}

		internal void UpdateTitleBarContentSize()
		{
			if (AppTitleBarContentControl is null)
				return;

			// Cache visibility check to avoid duplicate property access
			bool isTitleBarVisible = AppTitleBarContentControl.Visibility == UI.Xaml.Visibility.Visible;

			if (_appTitleBarHeight != AppTitleBarContentControl.ActualHeight && isTitleBarVisible)
			{
				UpdateRootNavigationViewMargins(AppTitleBarContentControl.ActualHeight);

				if (AppWindowId.HasValue)
				{
					AppWindow.GetFromWindowId(AppWindowId.Value).TitleBar.PreferredHeightOption =
						_appTitleBarHeight >= 48 ? TitleBarHeightOption.Tall : TitleBarHeightOption.Standard;
				}

				this.RefreshThemeResources();
			}

			if (AppWindowId.HasValue)
			{
				var nonClientInputSrc =
					InputNonClientPointerSource.GetForWindowId(AppWindowId.Value);

				// Only set passthrough regions when the title bar is actually visible
				// to avoid blocking caption button input when title bar is hidden
				if (isTitleBarVisible)
				{
					var rectArray = new List<Rect32>();
					foreach (var child in PassthroughTitlebarElements)
					{
						var transform = child.TransformToVisual(null);
						var bounds = transform.TransformBounds(
							new FRect(0, 0, child.ActualWidth, child.ActualHeight));
						var rect = GetRect(bounds, XamlRoot.RasterizationScale);
						rectArray.Add(rect);
					}

					if (rectArray.Count > 0)
					{
						nonClientInputSrc.SetRegionRects(NonClientRegionKind.Passthrough, [.. rectArray]);
					}
					else
					{
						nonClientInputSrc.ClearRegionRects(NonClientRegionKind.Passthrough);
					}
				}
				else
				{
					nonClientInputSrc.ClearRegionRects(NonClientRegionKind.Passthrough);
				}
			}
		}

		private static Rect32 GetRect(FRect bounds, double scale)
		{
			return new Rect32(
				_X: (int)Math.Round(bounds.X * scale),
				_Y: (int)Math.Round(bounds.Y * scale),
				_Width: (int)Math.Round(bounds.Width * scale),
				_Height: (int)Math.Round(bounds.Height * scale)
			);
		}

		void UpdateRootNavigationViewMargins(double margin)
		{
			bool heightChanged = _appTitleBarHeight != margin;
			_appTitleBarHeight = margin;
			NavigationViewControl?.UpdateAppTitleBar(_appTitleBarHeight, _useCustomAppTitleBar);

			if (!heightChanged)
				return;

			var contentMargin = new WThickness(0, _appTitleBarHeight, 0, 0);
			this.SetApplicationResource("NavigationViewContentMargin", contentMargin);
			this.SetApplicationResource("NavigationViewMinimalContentMargin", contentMargin);
			this.SetApplicationResource("NavigationViewBorderThickness", new WThickness(0));
		}

		void LoadAppTitleBarControls()
		{
			if (WindowTitleBarContent is not null && AppTitleBarContentControl is not null)
			{
				AppTitleBarContentControl.ContentTemplateSelector = null;
				AppTitleBarContentControl.Content = WindowTitleBarContent;
			}
			else if (AppTitleBar != null && AppFontIcon is null)
			{
				AppFontIcon = (Image?)AppTitleBar?.FindName("AppFontIcon");
				AppTitle = (TextBlock?)AppTitleBar?.FindName("AppTitle");

				if (AppFontIcon != null)
				{
					AppFontIcon.ImageOpened += OnImageOpened;
					AppFontIcon.ImageFailed += OnImageFailed;
				}

				ApplyTitlebarColorPrevalence();
			}

			UpdateDefaultAppTitleBar();
			UpdateAppTitleBarMargins();
		}

		void UpdateDefaultAppTitleBar(DependencyProperty? property = null)
		{
			if (AppTitleBarContentControl is { Tag: "MauiAppTitleBarContainerTemplateDefault" } control)
			{
				if (property is null || property == WindowTitleBarContentControlMinHeightProperty)
					TemplateValueSource.Update(ref _templateTitleBarMinHeight, control, MinHeightProperty, WindowTitleBarContentControlMinHeight);
				if (property is null || property == WindowTitleBarContentControlVisibilityProperty)
					TemplateValueSource.Update(ref _templateTitleBarVisibility, control, VisibilityProperty, WindowTitleBarContentControlVisibility);
			}

			if (_appTitleBar is not Grid { Name: "DefaultAppTitleBar" } titleBar)
				return;

			if (property is null || property == WindowTitleMarginProperty)
				TemplateValueSource.Update(ref _templateTitleMargin, titleBar, MarginProperty, WindowTitleMargin);
			if (AppFontIcon is not null &&
				(property is null || property == WindowTitleIconVisibilityProperty))
				TemplateValueSource.Update(ref _templateTitleIconVisibility, AppFontIcon, VisibilityProperty, WindowTitleIconVisibility);
			if (AppTitle is not null)
			{
				if (property is null || property == WindowTitleProperty)
					TemplateValueSource.Update(ref _templateTitleText, AppTitle, TextBlock.TextProperty, WindowTitle ?? string.Empty);
				if (property is null || property == WindowTitleForegroundProperty)
					TemplateValueSource.Update(ref _templateTitleForeground, AppTitle, TextBlock.ForegroundProperty, WindowTitleForeground);
			}
		}

		void ResetAppTitleBarControls()
		{
			if (_appTitleBar is not null)
				_appTitleBar.Unloaded -= OnAppTitleBarUnloaded;

			if (AppFontIcon is not null)
			{
				AppFontIcon.ImageOpened -= OnImageOpened;
				AppFontIcon.ImageFailed -= OnImageFailed;
			}

			AppFontIcon = null;
			AppTitle = null;
			_templateTitleText = null;
			_templateTitleForeground = null;
			_templateTitleMargin = null;
			_templateTitleIconVisibility = null;
			_appTitleBar = null;
			_hasTitleBarImage = false;
		}

		void OnAppTitleBarContentTemplateChanged(DependencyObject sender, DependencyProperty property)
		{
			if (WindowTitleBarContent is null && sender is ContentControl control && ReferenceEquals(control, AppTitleBarContentControl))
			{
				if (property == ContentTemplateSelectorProperty && control.ContentTemplate is not null)
					return;

				ResetAppTitleBarControls();
				if (control.ContentTemplate is null)
				{
					WaitForAppTitleBarLayout(control);
				}
				else if (Application.Current.Resources.TryGetValue("MauiAppTitleBarTemplateDefault", out var stockTemplate) &&
					ReferenceEquals(control.ContentTemplate, stockTemplate))
				{
					WaitForAppTitleBarLayout(control, waitForStockTemplate: true);
				}
				else
				{
					StopWaitingForAppTitleBarLayout(control);
				}
			}
		}

		void WaitForAppTitleBarLayout(ContentControl control, bool waitForStockTemplate = false)
		{
			StopWaitingForAppTitleBarLayout(control);
			_waitingForStockAppTitleBar = waitForStockTemplate;
			control.LayoutUpdated += _defaultAppTitleBarLayoutUpdated ??= OnDefaultAppTitleBarLayoutUpdated;
		}

		void StopWaitingForAppTitleBarLayout(ContentControl control)
		{
			if (_defaultAppTitleBarLayoutUpdated is not null)
				control.LayoutUpdated -= _defaultAppTitleBarLayoutUpdated;
			_waitingForStockAppTitleBar = false;
		}

		void OnDefaultAppTitleBarLayoutUpdated(object? sender, object e)
		{
			if (AppTitleBarContentControl is not { } control)
				return;

			var presenter = control.GetFirstDescendant<ContentPresenter>();
			var titleBar = presenter?.GetFirstDescendant<FrameworkElement>();
			if (titleBar is null)
				return;

			// The outgoing custom template can still be realized when layout first runs.
			if (_waitingForStockAppTitleBar && titleBar is not Grid { Name: "DefaultAppTitleBar" })
				return;

			StopWaitingForAppTitleBarLayout(control);
			_appTitleBar = titleBar;

			// A selector may leave the outgoing visual realized until a later layout pass.
			if (control.ContentTemplate is null && control.ContentTemplateSelector is not null)
				titleBar.Unloaded += OnAppTitleBarUnloaded;

			LoadAppTitleBarControls();
		}

		void OnAppTitleBarUnloaded(object sender, RoutedEventArgs e)
		{
			if (ReferenceEquals(sender, _appTitleBar) && AppTitleBarContentControl is { IsLoaded: true } control)
			{
				ResetAppTitleBarControls();
				WaitForAppTitleBarLayout(control);
			}
		}

		private void ViewSettingsColorValuesChanged(ViewManagement.UISettings sender, object args)
		{
			ApplyTitlebarColorPrevalence();
		}

		void ApplyTitlebarColorPrevalence()
		{
			try
			{
				// Figure out if the "show accent color on title bars" setting is enabled
				using var dwmSubKey = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM\");
				var enableAccentColor = dwmSubKey?.GetValue("ColorPrevalence");
				if (enableAccentColor != null &&
					int.TryParse(enableAccentColor.ToString(), out var enableValue) &&
					_appTitleBar is Border border)
				{
					DispatcherQueue.TryEnqueue(() =>
					{
						border.Background = enableValue == 1 ?
							new SolidColorBrush(_viewSettings.GetColorValue(ViewManagement.UIColorType.Accent)) :
							new SolidColorBrush(UI.Colors.Transparent);

						if (NavigationViewControl != null && NavigationViewControl.ButtonHolderGrid != null)
							NavigationViewControl.ButtonHolderGrid.Background = border.Background;
					});
				}
			}
			catch (Exception) { }
		}

		ActionDisposable? _contentChanged;

		protected override void OnContentChanged(object oldContent, object newContent)
		{
			_contentChanged?.Dispose();
			_contentChanged = null;

			base.OnContentChanged(oldContent, newContent);

			if (newContent is RootNavigationView mnv)
			{
				NavigationViewControl = mnv;
				UpdateNavigationViewTitleBarClip();
				NavigationViewControl.DisplayModeChanged += OnNavigationViewControlDisplayModeChanged;
				NavigationViewControl.BackRequested += OnNavigationViewBackRequested;
				NavigationViewControl.Toolbar = Toolbar;
				NavigationViewControl.OnApplyTemplateFinished += OnNavigationViewControlOnApplyTemplateFinished;
				var backButtonToken = NavigationViewControl.RegisterPropertyChangedCallback(NavigationView.IsBackButtonVisibleProperty, AppBarNavigationIconsChanged);
				var paneToggleToken = NavigationViewControl.RegisterPropertyChangedCallback(NavigationView.IsPaneToggleButtonVisibleProperty, AppBarNavigationIconsChanged);
				var backButtonWidthToken = NavigationViewControl.RegisterPropertyChangedCallback(MauiNavigationView.NavigationBackButtonWidthProperty, AppBarNavigationIconsChanged);

				_contentChanged = new ActionDisposable(() =>
				{
					mnv.DisplayModeChanged -= OnNavigationViewControlDisplayModeChanged;
					mnv.BackRequested -= OnNavigationViewBackRequested;
					mnv.Toolbar = null;
					mnv.ClipSplitViewForTitleBar = false;
					NavigationViewControl.UnregisterPropertyChangedCallback(NavigationView.IsBackButtonVisibleProperty, backButtonToken);
					NavigationViewControl.UnregisterPropertyChangedCallback(NavigationView.IsPaneToggleButtonVisibleProperty, paneToggleToken);
					NavigationViewControl.UnregisterPropertyChangedCallback(MauiNavigationView.NavigationBackButtonWidthProperty, backButtonWidthToken);
					NavigationViewControl = null;
				});

				NavigationViewControl.UpdateAppTitleBar(_appTitleBarHeight, _useCustomAppTitleBar);
			}

			ContentChanged?.Invoke(this, EventArgs.Empty);
		}

		void OnNavigationViewControlOnApplyTemplateFinished(object? sender, EventArgs e)
		{
			if (NavigationViewControl != null)
			{
				NavigationViewControl.OnApplyTemplateFinished -= OnNavigationViewControlOnApplyTemplateFinished;
				NavigationViewControl.ButtonHolderGrid!.SizeChanged += OnButtonHolderGridSizeChanged;

				// Need to update the background color for the buttons after the template is applied
				UpdateBackgroundColorForButtons();
			}

			ContentChanged?.Invoke(this, EventArgs.Empty);
		}

		void OnNavigationViewBackRequested(NavigationView sender, NavigationViewBackRequestedEventArgs args) =>
			BackRequested?.Invoke(sender, args);

		void OnNavigationViewControlDisplayModeChanged(NavigationView sender, NavigationViewDisplayModeChangedEventArgs args)
		{
			UpdateAppTitleBarMargins();
		}

		void AppBarNavigationIconsChanged(DependencyObject sender, DependencyProperty dp)
		{
			UpdateAppTitleBarMargins();
		}

		void OnImageOpened(object sender, RoutedEventArgs e)
		{
			_hasTitleBarImage = true;
			UpdateAppTitleBarMargins();
		}

		void OnImageFailed(object sender, ExceptionRoutedEventArgs e)
		{
			_hasTitleBarImage = false;
			UpdateAppTitleBarMargins();
		}

		void UpdateAppTitleBarMargins()
		{
			if (NavigationViewControl?.ButtonHolderGrid is not Grid buttonHolderGrid)
			{
				return;
			}

			WThickness currMargin = WindowTitleBarContainerMargin;
			var leftIndent = buttonHolderGrid.ActualWidth;
			WindowTitleBarContainerMargin = new WThickness(leftIndent, currMargin.Top, currMargin.Right, currMargin.Bottom);

			// If the AppIcon loads correctly then we set a margin for the text from the image
			if (_hasTitleBarImage)
			{
				WindowTitleIconVisibility = UI.Xaml.Visibility.Visible;
			}
			else
			{
				WindowTitleIconVisibility = UI.Xaml.Visibility.Collapsed;
			}
		}

		void OnButtonHolderGridSizeChanged(object sender, SizeChangedEventArgs e)
		{
			UpdateAppTitleBarMargins();
		}

		internal void SetTitleBar(ITitleBar? titlebar, IMauiContext? mauiContext)
		{
			if (WindowTitleBarContent is not null)
			{
				WindowTitleBarContent.LayoutUpdated -= PlatformView_LayoutUpdated;
				if (_titleBarVisibilityToken is long token)
				{
					WindowTitleBarContent.UnregisterPropertyChangedCallback(UIElement.VisibilityProperty, token);
					_titleBarVisibilityToken = null;
				}
			}

			if (_titleBar is INotifyPropertyChanged p)
			{
				p.PropertyChanged -= TitlebarPropChanged_PropertyChanged;
			}

			_titleBar = titlebar;
			UpdateNavigationViewTitleBarClip();

			if (_titleBar is null || mauiContext is null)
			{
				WindowTitleBarContent = null;
				UpdateBackgroundColorForButtons();
				if (AppTitleBarContentControl is not null &&
					(AppTitleBarContentControl.ContentTemplateSelector is null || AppTitleBarContentControl.Content is not null))
				{
					ResetAppTitleBarControls();
					WaitForAppTitleBarLayout(AppTitleBarContentControl);
					AppTitleBarContentControl.Content = null;
					UpdateAppTitleBarTemplate();
				}
				return;
			}

			if (_titleBar is IView titleBarView && titleBarView.Handler?.MauiContext is { } currentContext && currentContext != mauiContext)
			{
				if (currentContext.GetNavigationRootManager()?.RootView is WindowRootView currentRootView &&
					!ReferenceEquals(currentRootView, this) &&
					ReferenceEquals(currentRootView.TitleBar, titlebar))
				{
					currentRootView.SetTitleBar(null, null);
				}

				titleBarView.DisconnectHandlers();
			}

			var handler = _titleBar?.ToHandler(mauiContext);
			if (handler is not null &&
				handler.PlatformView is not null)
			{
				WindowTitleBarContent = handler.PlatformView;
				_titleBarVisibilityToken = WindowTitleBarContent.RegisterPropertyChangedCallback(
					UIElement.VisibilityProperty, OnTitleBarVisibilityChanged);

				// This will handle all size changed events when leading/trailing/main content
				// changes size or is added
				WindowTitleBarContent.LayoutUpdated += PlatformView_LayoutUpdated;

				// Override the template selector and content
				if (AppTitleBarContentControl is not null)
				{
					StopWaitingForAppTitleBarLayout(AppTitleBarContentControl);
					ResetAppTitleBarControls();
					AppTitleBarContentControl.ContentTemplateSelector = null;
					AppTitleBarContentControl.Content = WindowTitleBarContent;
				}

				// To handle when leading/trailing/main content is added/removed
				if (_titleBar is INotifyPropertyChanged tpc)
				{
					tpc.PropertyChanged += TitlebarPropChanged_PropertyChanged;
				}

				UpdateBackgroundColorForButtons();
				SetTitleBarInputElements();
				UpdateNavigationViewTitleBarClip();
			}
		}

		void OnTitleBarVisibilityChanged(DependencyObject sender, DependencyProperty property)
		{
			UpdateNavigationViewTitleBarClip();
			UpdateBackgroundColorForButtons();
		}

		internal void SetTitleBarVisibility(UI.Xaml.Visibility visibility)
		{
			// Set default and custom titlebar container visibility
			if (AppTitleBarContainer is not null)
			{
				AppTitleBarContainer.Visibility = visibility;
			}

			// Set the back/flyout button container visibility
			if (NavigationViewControl is not null &&
				NavigationViewControl.ButtonHolderGrid is not null)
			{
				NavigationViewControl.ButtonHolderGrid.Visibility = visibility;
			}
		}

		void UpdateNavigationViewTitleBarClip()
		{
			if (NavigationViewControl is not null)
			{
				NavigationViewControl.ClipSplitViewForTitleBar = _titleBar is
					{ Visibility: Microsoft.Maui.Visibility.Visible, Opacity: > 0 } titleBar &&
					HasVisibleTitleBarBackground(titleBar.Background);
			}
		}

		static bool HasVisibleTitleBarBackground(Paint? background)
		{
			if (background is null or SolidPaint { Color.Alpha: 0 })
				return false;

			if (background is GradientPaint gradient)
			{
				foreach (var stop in gradient.GradientStops)
				{
					if (stop is not { Color.Alpha: 0 })
						return true;
				}

				return false;
			}

			return true;
		}

		private void TitlebarPropChanged_PropertyChanged(object? sender, PropertyChangedEventArgs e)
		{
			if (_titleBar is not null && _titleBar.Handler?.MauiContext is not null)
			{
				SetTitleBarInputElements();

				if (string.IsNullOrEmpty(e.PropertyName) ||
					e.PropertyName == "BackgroundColor" ||
					e.PropertyName == nameof(IView.Background))
				{
					UpdateNavigationViewTitleBarClip();
					UpdateBackgroundColorForButtons();
				}
				else if (e.PropertyName == nameof(IView.Opacity))
				{
					UpdateNavigationViewTitleBarClip();
				}
			}
		}

		private void UpdateBackgroundColorForButtons()
		{
			if (NavigationViewControl?.ButtonHolderGrid is not null)
			{
				if (_titleBar is { Visibility: Microsoft.Maui.Visibility.Visible, Background: SolidPaint bg })
				{
					NavigationViewControl.ButtonHolderGrid.Background = new SolidColorBrush(bg.Color.ToWindowsColor());
				}
				else
				{
					NavigationViewControl.ButtonHolderGrid.Background = new SolidColorBrush(UI.Colors.Transparent);
				}
			}
		}

		private void PlatformView_LayoutUpdated(object? sender, object e)
		{
			UpdateTitleBarContentSize();
		}

		private void SetTitleBarInputElements()
		{
			var mauiContext = _titleBar?.Handler?.MauiContext;
			if (mauiContext is null || _titleBar is null)
			{
				return;
			}

			var passthroughElements = new List<FrameworkElement>();
			foreach (var element in _titleBar.PassthroughElements)
			{
				if (element is IContentView container && container.PresentedContent is not null)
				{
					var platformView = container.PresentedContent.ToHandler(mauiContext).PlatformView;
					if (platformView is not null)
					{
						passthroughElements.Add(platformView);
					}
				}
				else
				{
					var platformView = element.ToHandler(mauiContext).PlatformView;
					if (platformView is not null)
					{
						passthroughElements.Add(platformView);
					}
				}
			}
			PassthroughTitlebarElements = passthroughElements;
		}

		void UpdateAppTitleBarTemplate()
		{
			// Ensure the default Window Title template is reapplied when switching from a TitleBar.
			// The ContentTemplateSelector is reset to the default when ContentTemplate is null, restoring proper title display.
			if (AppTitleBarContentControl is not null && AppTitleBarContentControl.ContentTemplateSelector is null)
			{
				AppTitleBarContentControl.ContentTemplateSelector =
				(DataTemplateSelector)Application.Current.Resources["MauiAppTitleBarTemplateSelector"];
			}
		}

		static void OnAppTitleBarTemplateChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
		{
			((WindowRootView)d)._appTitleBar = null;
		}

		internal static readonly DependencyProperty WindowTitleProperty =
			DependencyProperty.Register(
				nameof(WindowTitle),
				typeof(String),
				typeof(WindowRootView),
				new PropertyMetadata(null, static (d, _) => ((WindowRootView)d).UpdateDefaultAppTitleBar(WindowTitleProperty)));

		internal String? WindowTitle
		{
			get => (String?)GetValue(WindowTitleProperty);
			set => SetValue(WindowTitleProperty, value);
		}

		internal static readonly DependencyProperty WindowTitleBarContentProperty =
			DependencyProperty.Register(
				nameof(WindowTitleBarContent),
				typeof(FrameworkElement),
				typeof(WindowRootView),
				new PropertyMetadata(null));

		internal FrameworkElement? WindowTitleBarContent
		{
			get => (FrameworkElement?)GetValue(WindowTitleBarContentProperty);
			set => SetValue(WindowTitleBarContentProperty, value);
		}

		internal static readonly DependencyProperty WindowTitleForegroundProperty =
			DependencyProperty.Register(
				nameof(WindowTitleForeground),
				typeof(UI.Xaml.Media.Brush),
				typeof(WindowRootView),
				new PropertyMetadata(null, static (d, _) => ((WindowRootView)d).UpdateDefaultAppTitleBar(WindowTitleForegroundProperty)));

		internal UI.Xaml.Media.Brush? WindowTitleForeground
		{
			get => (UI.Xaml.Media.Brush?)GetValue(WindowTitleForegroundProperty);
			set => SetValue(WindowTitleForegroundProperty, value);
		}

		internal static readonly DependencyProperty WindowTitleBarContainerMarginProperty =
			DependencyProperty.Register(
				nameof(WindowTitleBarContainerMargin),
				typeof(WThickness),
				typeof(WindowRootView),
				new PropertyMetadata(new WThickness(0)));

		internal WThickness WindowTitleBarContainerMargin
		{
			get => (WThickness)GetValue(WindowTitleBarContainerMarginProperty);
			set => SetValue(WindowTitleBarContainerMarginProperty, value);
		}

		internal static readonly DependencyProperty WindowTitleMarginProperty =
			DependencyProperty.Register(
				nameof(WindowTitleMargin),
				typeof(WThickness),
				typeof(WindowRootView),
				new PropertyMetadata(new WThickness(0), static (d, _) => ((WindowRootView)d).UpdateDefaultAppTitleBar(WindowTitleMarginProperty)));

		internal WThickness WindowTitleMargin
		{
			get => (WThickness)GetValue(WindowTitleMarginProperty);
			set => SetValue(WindowTitleMarginProperty, value);
		}

		internal static readonly DependencyProperty WindowTitleIconVisibilityProperty =
			DependencyProperty.Register(
				nameof(WindowTitleIconVisibility),
				typeof(UI.Xaml.Visibility),
				typeof(WindowRootView),
				new PropertyMetadata(UI.Xaml.Visibility.Collapsed, static (d, _) => ((WindowRootView)d).UpdateDefaultAppTitleBar(WindowTitleIconVisibilityProperty)));

		internal UI.Xaml.Visibility WindowTitleIconVisibility
		{
			get => (UI.Xaml.Visibility)GetValue(WindowTitleIconVisibilityProperty);
			set => SetValue(WindowTitleIconVisibilityProperty, value);
		}

		internal static readonly DependencyProperty WindowTitleBarContentControlVisibilityProperty =
			DependencyProperty.Register(
				nameof(WindowTitleBarContentControlVisibility),
				typeof(UI.Xaml.Visibility),
				typeof(WindowRootView),
				new PropertyMetadata(UI.Xaml.Visibility.Visible, static (d, _) => ((WindowRootView)d).UpdateDefaultAppTitleBar(WindowTitleBarContentControlVisibilityProperty)));

		internal UI.Xaml.Visibility WindowTitleBarContentControlVisibility
		{
			get => (UI.Xaml.Visibility)GetValue(WindowTitleBarContentControlVisibilityProperty);
			set => SetValue(WindowTitleBarContentControlVisibilityProperty, value);
		}

		internal static readonly DependencyProperty WindowTitleBarContentControlMinHeightProperty =
			DependencyProperty.Register(
				nameof(WindowTitleBarContentControlMinHeight),
				typeof(double),
				typeof(WindowRootView),
				new PropertyMetadata(0d, static (d, _) => ((WindowRootView)d).UpdateDefaultAppTitleBar(WindowTitleBarContentControlMinHeightProperty)));

		internal double WindowTitleBarContentControlMinHeight
		{
			get => (double)GetValue(WindowTitleBarContentControlMinHeightProperty);
			set => SetValue(WindowTitleBarContentControlMinHeightProperty, value);
		}

		internal IEnumerable<FrameworkElement> PassthroughTitlebarElements { get; set; }
	}
}