using System;
using System.Diagnostics.CodeAnalysis;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WGridLength = Microsoft.UI.Xaml.GridLength;
using WThickness = Microsoft.UI.Xaml.Thickness;

namespace Microsoft.Maui.Platform
{
	// This is needed by WinUI because of 
	// https://github.com/microsoft/microsoft-ui-xaml/issues/2698#issuecomment-648751713
	[Microsoft.UI.Xaml.Data.Bindable]
	public partial class MauiNavigationView : NavigationView
	{
		private int _currentFlyoutBehavior = -1;

		internal StackPanel? TopNavArea { get; private set; }
		internal ItemsRepeater? TopNavMenuItemsHost { get; private set; }
		internal ItemsRepeater? TopNavMenuItemsOverflowHost { get; private set; }
		internal Grid? PaneContentGrid { get; private set; }
		internal event EventHandler? OnApplyTemplateFinished;
		internal SplitView? RootSplitView { get; private set; }
		internal ScrollViewer? MenuItemsScrollViewer { get; private set; }
		internal Grid? ContentPaneTopPadding { get; private set; }
		internal Grid? PaneToggleButtonGrid { get; private set; }
		internal Grid? ButtonHolderGrid { get; private set; }
		internal Grid? ContentGrid { get; private set; }
		internal Button? NavigationViewBackButton { get; private set; }
		internal Button? TogglePaneButton { get; private set; }
		internal Button? NavigationViewCloseButton { get; private set; }
		internal ColumnDefinition? PaneHeaderCloseButtonColumn { get; private set; }
		internal ColumnDefinition? PaneHeaderToggleButtonColumn { get; private set; }
		internal ContentControl? PaneCustomContentBorder { get; private set; }
		internal RowDefinition? ItemsContainerRow { get; private set; }
		internal RowDefinition? PaneContentGridToggleButtonRow { get; private set; }
		internal RowDefinition? PaneHeaderContentBorderRow { get; private set; }

		// The NavigationView occasionally likes to switch back to "LeftMinimal"
		// So we use this to switch it back whenver that happens.
		internal NavigationViewPaneDisplayMode? PinPaneDisplayModeTo
		{
			get => _pinPaneDisplayModeTo;
			set
			{
				_pinPaneDisplayModeTo = value;
				UpdateToPinnedDisplayMode();

			}
		}

		public MauiNavigationView()
		{
			this.RegisterPropertyChangedCallback(MenuItemsSourceProperty, (_, __) => UpdateMenuItemsContainerHeight());
			this.RegisterPropertyChangedCallback(MenuItemsProperty, (_, __) => UpdateMenuItemsContainerHeight());
			RegisterPropertyChangedCallback(PaneDisplayModeProperty, PaneDisplayModeChanged);
		}

		void PaneDisplayModeChanged(DependencyObject sender, DependencyProperty dp) =>
			UpdateToPinnedDisplayMode();

		void UpdateToPinnedDisplayMode()
		{
			if (PinPaneDisplayModeTo != null && PinPaneDisplayModeTo.Value != this.PaneDisplayMode)
			{
				PaneDisplayMode = PinPaneDisplayModeTo.Value;
			}
		}

		[DynamicDependency(DynamicallyAccessedMemberTypes.NonPublicConstructors | DynamicallyAccessedMemberTypes.PublicFields, typeof(ScrollViewer))]
		[DynamicDependency(DynamicallyAccessedMemberTypes.NonPublicConstructors | DynamicallyAccessedMemberTypes.PublicFields, typeof(Grid))]
		[DynamicDependency(DynamicallyAccessedMemberTypes.NonPublicConstructors | DynamicallyAccessedMemberTypes.PublicFields, typeof(StackPanel))]
		[DynamicDependency(DynamicallyAccessedMemberTypes.NonPublicConstructors | DynamicallyAccessedMemberTypes.PublicFields, typeof(SplitView))]
		[DynamicDependency(DynamicallyAccessedMemberTypes.NonPublicConstructors | DynamicallyAccessedMemberTypes.PublicFields, typeof(ItemsRepeater))]
		[DynamicDependency(DynamicallyAccessedMemberTypes.NonPublicConstructors | DynamicallyAccessedMemberTypes.PublicFields, typeof(Button))]
		[DynamicDependency(DynamicallyAccessedMemberTypes.NonPublicConstructors | DynamicallyAccessedMemberTypes.PublicFields, typeof(ColumnDefinition))]
		[DynamicDependency(DynamicallyAccessedMemberTypes.NonPublicConstructors | DynamicallyAccessedMemberTypes.PublicFields, typeof(RowDefinition))]
		[DynamicDependency(DynamicallyAccessedMemberTypes.NonPublicConstructors | DynamicallyAccessedMemberTypes.PublicFields, typeof(ContentControl))]
		protected override void OnApplyTemplate()
		{
			DetachPreviousTopNavItemsHosts();

			base.OnApplyTemplate();

			MenuItemsScrollViewer = (ScrollViewer)GetTemplateChild("MenuItemsScrollViewer");
			PaneContentGrid = (Grid)GetTemplateChild("PaneContentGrid");
			RootSplitView = (SplitView)GetTemplateChild("RootSplitView");
			TopNavArea = (StackPanel)GetTemplateChild("TopNavArea");
			TopNavMenuItemsHost = (ItemsRepeater)GetTemplateChild("TopNavMenuItemsHost");
			TopNavMenuItemsOverflowHost = (ItemsRepeater)GetTemplateChild("TopNavMenuItemsOverflowHost");
			ContentPaneTopPadding = (Grid)GetTemplateChild("ContentPaneTopPadding");
			PaneToggleButtonGrid = (Grid)GetTemplateChild("PaneToggleButtonGrid");
			ButtonHolderGrid = (Grid)GetTemplateChild("ButtonHolderGrid");
			ContentGrid = (Grid)GetTemplateChild("ContentGrid");
			NavigationViewBackButton = (Button)GetTemplateChild("NavigationViewBackButton");
			TogglePaneButton = (Button)GetTemplateChild("TogglePaneButton");
			NavigationViewCloseButton = (Button)GetTemplateChild("NavigationViewCloseButton");
			PaneHeaderCloseButtonColumn = (ColumnDefinition)GetTemplateChild("PaneHeaderCloseButtonColumn");
			PaneHeaderToggleButtonColumn = (ColumnDefinition)GetTemplateChild("PaneHeaderToggleButtonColumn");
			PaneCustomContentBorder = (ContentControl)GetTemplateChild("PaneCustomContentBorder");
			ItemsContainerRow = (RowDefinition)GetTemplateChild("ItemsContainerRow");
			PaneContentGridToggleButtonRow = (RowDefinition)GetTemplateChild("PaneContentGridToggleButtonRow");
			PaneHeaderContentBorderRow = (RowDefinition)GetTemplateChild("PaneHeaderContentBorderRow");

			UpdateNavigationBackButtonSize();
			UpdateNavigationViewBackButtonMargin();
			UpdateNavigationViewButtonHolderGridMargin();
			OnApplyTemplateCore();
			OnApplyTemplateFinished?.Invoke(this, EventArgs.Empty);

			TogglePaneButton.RegisterPropertyChangedCallback(Button.HeightProperty, (_, __) => UpdatePaneToggleButtonSize());
			TogglePaneButton.RegisterPropertyChangedCallback(Button.WidthProperty, (_, __) => UpdatePaneToggleButtonSize());

			NavigationViewBackButton.RegisterPropertyChangedCallback(Button.HeightProperty, (_, __) => UpdateNavigationBackButtonSize());
			NavigationViewBackButton.RegisterPropertyChangedCallback(Button.WidthProperty, (_, __) => UpdateNavigationBackButtonSize());

			NavigationViewCloseButton.RegisterPropertyChangedCallback(Button.HeightProperty, (_, __) => UpdateNavigationBackButtonSize());
			NavigationViewCloseButton.RegisterPropertyChangedCallback(Button.WidthProperty, (_, __) => UpdateNavigationBackButtonSize());


			// These columns create a left padding on the PaneHeader
			// So this code just removes that padding
			PaneHeaderCloseButtonColumn.RegisterPropertyChangedCallback(ColumnDefinition.WidthProperty, (_, __) => PaneHeaderCloseButtonColumn.Width = new WGridLength(0));
			PaneHeaderToggleButtonColumn.RegisterPropertyChangedCallback(ColumnDefinition.WidthProperty, (_, __) => PaneHeaderToggleButtonColumn.Width = new WGridLength(0));
			PaneHeaderToggleButtonColumn.Width = new WGridLength(0);
			PaneHeaderCloseButtonColumn.Width = new WGridLength(0);

			// When the NavigationView is in locked mode the min height on the PaneHeader row gets set to 40
			// Which creates space between the title bar and the top of the flyout content
			PaneContentGridToggleButtonRow.MinHeight = 0;
			PaneContentGridToggleButtonRow.RegisterPropertyChangedCallback(RowDefinition.MinHeightProperty, (_, __) =>
				PaneContentGridToggleButtonRow.MinHeight = 0);

			PaneHeaderContentBorderRow.MinHeight = 0;
			PaneHeaderContentBorderRow.RegisterPropertyChangedCallback(RowDefinition.MinHeightProperty, (_, __) =>
				PaneHeaderContentBorderRow.MinHeight = 0);

			// WinUI has this set to -1,3,-1,3 but I'm not really sure why
			// It causes the content to not be flush up against the title bar
			PaneContentGrid.Margin = new WThickness(0, 0, 0, 0);
			UpdateMenuItemsContainerHeight();
			RootSplitView.CornerRadius = new UI.Xaml.CornerRadius(0);
			CornerRadius = new UI.Xaml.CornerRadius(0);

			// On WinAppSDK 1.7, it seems that if the PaneContentGrid width is not explicitly set,
			// it takes on the desired width of its child.
			PaneContentGrid.Width = OpenPaneLength;
		}

		// NavigationView keeps the repeaters of a replaced template subscribed to its primary and overflow item lists.
		// Once the GC finds such a repeater unreachable, the next item that moves between those lists makes the repeater
		// fail with E_FAIL during layout, which crashes the app. Clear them while the properties still reference them.
		// Remove once the WinUI dependency has an ItemsRepeater that subscribes to its ItemsSourceView weakly.
		void DetachPreviousTopNavItemsHosts()
		{
			if (TopNavMenuItemsHost is not null)
				TopNavMenuItemsHost.ItemsSource = null;

			if (TopNavMenuItemsOverflowHost is not null)
				TopNavMenuItemsOverflowHost.ItemsSource = null;
		}


		void UpdateMenuItemsContainerHeight()
		{
			if (ItemsContainerRow == null || PaneContentGrid == null)
				return;

			// If we're not using the menu items then let the custom content row 
			// occupy all available space
			if (MenuItems?.Count > 0 || MenuItemsSource != null)
			{
				ItemsContainerRow.Height = new WGridLength(1, UI.Xaml.GridUnitType.Star);
				PaneContentGrid.RowDefinitions[4].Height = new WGridLength(1, UI.Xaml.GridUnitType.Auto);
			}
			else
			{
				// This changes the menu items grid so it just sizes to its content
				// By default it was always filling the entire container but we don't want that
				ItemsContainerRow.Height = new WGridLength(1, UI.Xaml.GridUnitType.Auto);

				// this forces the custom content to take up the entire height that it can
				PaneContentGrid.RowDefinitions[4].Height = new WGridLength(1, UI.Xaml.GridUnitType.Star);
			}
		}

		private protected virtual void OnApplyTemplateCore()
		{
		}

		internal void UpdatePaneDisplayModeFromFlyoutBehavior(FlyoutBehavior flyoutBehavior)
		{
			if (_currentFlyoutBehavior == (int)flyoutBehavior)
			{
				return;
			}

			_currentFlyoutBehavior = (int)flyoutBehavior;
			switch (flyoutBehavior)
			{
				case FlyoutBehavior.Flyout:
					IsPaneToggleButtonVisible = true;
					var flyoutMode = FlyoutPaneDisplayMode ?? NavigationViewPaneDisplayMode.LeftMinimal;
					// WinUI bug: Setting PaneDisplayMode to the same value and updating SelectedItem during navigation
					// causes the selection and selected item indicator to not update correctly.
					// Workaround: Only set PaneDisplayMode when the value actually changes.
					// Related: https://github.com/microsoft/microsoft-ui-xaml/issues/9812
					if (PaneDisplayMode != flyoutMode)
					{
						PaneDisplayMode = flyoutMode;
					}
					break;
				case FlyoutBehavior.Locked:
					PaneDisplayMode = NavigationViewPaneDisplayMode.Left;
					IsPaneToggleButtonVisible = false;
					break;
				case FlyoutBehavior.Disabled:
					PaneDisplayMode = NavigationViewPaneDisplayMode.LeftMinimal;
					IsPaneToggleButtonVisible = false;
					IsPaneOpen = false;
					break;
			}
		}

		#region Toolbar
		internal static readonly DependencyProperty ToolbarProperty
			= DependencyProperty.Register(nameof(Toolbar), typeof(UIElement), typeof(MauiNavigationView),
				new PropertyMetadata(null, (d, _) => ((RootNavigationView)d).ToolbarChanged()));

		internal UIElement? Toolbar
		{
			get => (UIElement?)GetValue(ToolbarProperty);
			set => SetValue(ToolbarProperty, value);
		}

		protected private virtual void ToolbarChanged()
		{
			Header = Toolbar;
		}

		#endregion

		#region NavigationViewBackButtonMargin
		public static readonly DependencyProperty NavigationViewBackButtonMarginProperty
			= DependencyProperty.Register(nameof(NavigationViewBackButtonMargin), typeof(WThickness), typeof(MauiNavigationView),
				new PropertyMetadata(new WThickness(4, 2, 0, 2), NavigationViewBackButtonMarginChanged));

		public WThickness NavigationViewBackButtonMargin
		{
			get => (WThickness)GetValue(NavigationViewBackButtonMarginProperty);
			set => SetValue(NavigationViewBackButtonMarginProperty, value);
		}

		static void NavigationViewBackButtonMarginChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
		{
			((MauiNavigationView)d).UpdateNavigationViewBackButtonMargin();
		}

		void UpdateNavigationViewBackButtonMargin()
		{
			if (NavigationViewBackButton != null)
				NavigationViewBackButton.Margin = NavigationViewBackButtonMargin;

			if (NavigationViewCloseButton != null)
				NavigationViewCloseButton.Margin = NavigationViewBackButtonMargin;
		}
		#endregion

		#region NavigationViewButtonHolderGridMargin
		internal static readonly DependencyProperty NavigationViewButtonHolderGridMarginProperty
			= DependencyProperty.Register(nameof(NavigationViewButtonHolderGridMargin), typeof(WThickness), typeof(MauiNavigationView),
				new PropertyMetadata((WThickness)Application.Current.Resources["NavigationViewButtonHolderGridMargin"], NavigationViewButtonHolderGridMarginChanged));

		internal WThickness NavigationViewButtonHolderGridMargin
		{
			get => (WThickness)GetValue(NavigationViewButtonHolderGridMarginProperty);
			set => SetValue(NavigationViewButtonHolderGridMarginProperty, value);
		}

		static void NavigationViewButtonHolderGridMarginChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
		{
			((MauiNavigationView)d).UpdateNavigationViewButtonHolderGridMargin();
		}

		void UpdateNavigationViewButtonHolderGridMargin()
		{
			if (ButtonHolderGrid != null)
				ButtonHolderGrid.Margin = NavigationViewButtonHolderGridMargin;
		}
		#endregion

		#region NavigationBackButtonHeight/Width
		// Note: this value is normaly 36, but we're using 32 to match the default titlebar height
		internal static double DefaultNavigationBackButtonHeight => 32; // (double)Application.Current.Resources["NavigationBackButtonHeight"];
		internal static double DefaultNavigationBackButtonWidth => (double)Application.Current.Resources["NavigationBackButtonWidth"];

		internal static readonly DependencyProperty NavigationBackButtonHeightProperty
			= DependencyProperty.Register(nameof(NavigationBackButtonHeight), typeof(double), typeof(MauiNavigationView),
				new PropertyMetadata(DefaultNavigationBackButtonHeight, OnNavigationBackButtonSizeChanged));

		internal double NavigationBackButtonHeight
		{
			get => (double)GetValue(NavigationBackButtonHeightProperty);
			set => SetValue(NavigationBackButtonHeightProperty, value);
		}

		internal static readonly DependencyProperty NavigationBackButtonWidthProperty
			= DependencyProperty.Register(nameof(NavigationBackButtonWidth), typeof(double), typeof(MauiNavigationView),
				new PropertyMetadata(DefaultNavigationBackButtonWidth, OnNavigationBackButtonSizeChanged));

		internal double NavigationBackButtonWidth
		{
			get => (double)GetValue(NavigationBackButtonWidthProperty);
			set => SetValue(NavigationBackButtonWidthProperty, value);
		}

		static void OnNavigationBackButtonSizeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
		{
			((MauiNavigationView)d).UpdateNavigationBackButtonSize();
		}


		void UpdateNavigationBackButtonSize()
		{
			if (NavigationViewBackButton != null && NavigationViewCloseButton != null)
			{
				if (NavigationViewBackButton.Height != NavigationBackButtonHeight)
					NavigationViewBackButton.Height = NavigationBackButtonHeight;

				if (NavigationViewBackButton.Width != NavigationBackButtonWidth)
					NavigationViewBackButton.Width = NavigationBackButtonWidth;

				if (NavigationViewCloseButton.Height != NavigationBackButtonHeight)
					NavigationViewCloseButton.Height = NavigationBackButtonHeight;

				if (NavigationViewCloseButton.Width != NavigationBackButtonWidth)
					NavigationViewCloseButton.Width = NavigationBackButtonWidth;
			}
		}
		#endregion

		#region Flyout Custom Content
		internal static readonly DependencyProperty FlyoutCustomContentProperty
			= DependencyProperty.Register(nameof(FlyoutCustomContent), typeof(UIElement), typeof(MauiNavigationView),
				new PropertyMetadata(null, (d, _) => ((RootNavigationView)d).UpdateFlyoutCustomContent()));

		internal UIElement? FlyoutCustomContent
		{
			get => (UIElement?)GetValue(FlyoutCustomContentProperty);
			set => SetValue(FlyoutCustomContentProperty, value);
		}

		protected private virtual void UpdateFlyoutCustomContent()
		{
			PaneCustomContent = FlyoutCustomContent;
		}
		#endregion

		#region PaneToggleButton
		// Note: this value is normaly 36, but we're using 32 to match the default titlebar height
		internal static double DefaultPaneToggleButtonHeight => 32; // (double)Application.Current.Resources["PaneToggleButtonHeight"];

		// The resource is set to 40 but it appears that the NavigationView manually sets the width to 48
		internal static double DefaultPaneToggleButtonWidth => 48;//(double)Application.Current.Resources["PaneToggleButtonWidth"];

		internal static WThickness DefaultPaneToggleButtonPadding => (WThickness)Application.Current.Resources["NavigationViewItemButtonMargin"];

		internal static readonly DependencyProperty PaneToggleButtonPaddingProperty
			= DependencyProperty.Register(nameof(PaneToggleButtonPadding), typeof(WThickness), typeof(MauiNavigationView),
				new PropertyMetadata(DefaultPaneToggleButtonPadding, OnPaneToggleButtonSizeChanged));

		internal WThickness PaneToggleButtonPadding
		{
			get => (WThickness)GetValue(PaneToggleButtonPaddingProperty);
			set => SetValue(PaneToggleButtonPaddingProperty, value);
		}

		internal static readonly DependencyProperty PaneToggleButtonHeightProperty
			= DependencyProperty.Register(nameof(PaneToggleButtonHeight), typeof(double), typeof(MauiNavigationView),
				new PropertyMetadata(DefaultPaneToggleButtonHeight, OnPaneToggleButtonSizeChanged));

		internal double PaneToggleButtonHeight
		{
			get => (double)GetValue(PaneToggleButtonHeightProperty);
			set => SetValue(PaneToggleButtonHeightProperty, value);
		}

		internal static readonly DependencyProperty PaneToggleButtonWidthProperty
			= DependencyProperty.Register(nameof(PaneToggleButtonWidth), typeof(double), typeof(MauiNavigationView),
				new PropertyMetadata(DefaultPaneToggleButtonWidth, OnPaneToggleButtonSizeChanged));
		private NavigationViewPaneDisplayMode? _pinPaneDisplayModeTo;

		// Stores the preferred pane display mode for FlyoutBehavior.Flyout, set by CollapseStyle on Windows.
		// When null, the default LeftMinimal is used. This ensures CollapseStyle.Partial (LeftCompact) survives
		// layout-driven FlyoutBehavior re-evaluations (e.g. size/orientation changes).
		internal NavigationViewPaneDisplayMode? FlyoutPaneDisplayMode { get; set; }

		internal double PaneToggleButtonWidth
		{
			get => (double)GetValue(PaneToggleButtonWidthProperty);
			set => SetValue(PaneToggleButtonWidthProperty, value);
		}

		static void OnPaneToggleButtonSizeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
		{
			((MauiNavigationView)d).UpdatePaneToggleButtonSize();
		}


		void UpdatePaneToggleButtonSize()
		{
			if (TogglePaneButton != null)
			{
				if (PaneToggleButtonHeight != TogglePaneButton.Height)
				{
					TogglePaneButton.Height = PaneToggleButtonHeight;
					var togglePaneButtonMinHeight = Math.Min((double)Application.Current.Resources["PaneToggleButtonHeight"], PaneToggleButtonHeight);
					if (TogglePaneButton.MinHeight != togglePaneButtonMinHeight)
						TogglePaneButton.MinHeight = togglePaneButtonMinHeight;
				}

				if (TogglePaneButton.GetFirstDescendant<Grid>() is Grid grid)
				{
					if (grid.Height != PaneToggleButtonHeight)
						grid.Height = PaneToggleButtonHeight;

					// The row definition is bound to PaneToggleButtonHeight
					// the height is bound to MinHeight of the button
					if (grid.RowDefinitions[0].Height.Value != PaneToggleButtonHeight)
						grid.RowDefinitions[0].Height = new WGridLength(PaneToggleButtonHeight);
				}

				if (PaneToggleButtonWidth != TogglePaneButton.Width)
					TogglePaneButton.Width = PaneToggleButtonWidth;

				var togglePaneButtonMinWidth = Math.Min((double)Application.Current.Resources["PaneToggleButtonWidth"], PaneToggleButtonWidth);
				if (TogglePaneButton.MinWidth != togglePaneButtonMinWidth)
					TogglePaneButton.MinWidth = togglePaneButtonMinWidth;

				if (TogglePaneButton.Padding != PaneToggleButtonPadding)
					TogglePaneButton.Padding = PaneToggleButtonPadding;
			}
		}
		#endregion
	}
}