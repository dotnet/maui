namespace Maui.Controls.Sample.Issues;

[Issue(IssueTracker.Github, 41588, "[iOS] Changing app theme with bound Shell flyout icons crashes after CollectionView.ScrollTo", PlatformAffected.iOS)]
public class Issue41588 : TestShell
{
	protected override void Init()
	{
		FlyoutBehavior = FlyoutBehavior.Flyout;

		AddFlyoutContent("Home", "Issue41588FlyoutHome");
		AddFlyoutContent("Home 2", "Issue41588FlyoutHome2");
		AddFlyoutContent("Home 3", "Issue41588FlyoutHome3");
		AddFlyoutContent("Home 4", "Issue41588FlyoutHome4");
	}

	void AddFlyoutContent(string title, string automationId)
	{
		Items.Add(new ShellContent
		{
			Title = title,
			AutomationId = automationId,
			Icon = CreateThemedIcon(),
			ContentTemplate = new DataTemplate(() => new Issue41588Page())
		});
	}

	static FontImageSource CreateThemedIcon()
	{
		var icon = new FontImageSource
		{
			Glyph = "A",
			FontFamily = "OpenSansRegular",
			Size = 20
		};
		icon.SetBinding(FontImageSource.ColorProperty, new AppThemeBinding
		{
			Light = Colors.Black,
			Dark = Colors.White
		});

		return icon;
	}
}

public class Issue41588Page : ContentPage
{
	public Issue41588Page()
	{
		var collectionView = new CollectionView
		{
			AutomationId = "Issue41588CollectionView",
			HeightRequest = 120,
			ItemsSource = new[]
			{
				"Item 1", "Item 2", "Item 3", "Item 4", "Item 5",
				"Item 6", "Item 7", "Item 8", "Item 9", "Item 10"
			},
			ItemTemplate = new DataTemplate(() => new Label { Text = "Collection item" })
		};

		var themeChangeStatus = new Label
		{
			AutomationId = "Issue41588ThemeChangeStatus",
			Text = "Theme changes: 0"
		};
		var themeChangeCount = 0;

		var toggleThemeButton = new Button
		{
			AutomationId = "Issue41588ToggleTheme",
			Text = "Toggle Theme"
		};
		toggleThemeButton.Clicked += (_, _) =>
		{
			var application = Application.Current!;
			application.UserAppTheme = application.UserAppTheme == AppTheme.Dark
				? AppTheme.Light
				: AppTheme.Dark;
			themeChangeStatus.Text = $"Theme changes: {++themeChangeCount}";
		};

		var scrollToFirstItemButton = new Button
		{
			AutomationId = "Issue41588ScrollToFirstItem",
			Text = "Scroll to First Item",
			Command = new Command(() =>
			{
				collectionView.ScrollTo(0, animate: false);
				themeChangeStatus.Text = "Scroll requested";
			})
		};

		var openFlyoutButton = new Button
		{
			AutomationId = "Issue41588OpenFlyout",
			Text = "Open Flyout",
			Command = new Command(() => Shell.Current.FlyoutIsPresented = true)
		};

		Content = new VerticalStackLayout
		{
			Children =
			{
				collectionView,
				themeChangeStatus,
				toggleThemeButton,
				scrollToFirstItemButton,
				openFlyoutButton
			}
		};
	}
}
