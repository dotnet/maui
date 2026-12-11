namespace Maui.Controls.Sample.Issues;

[Issue(IssueTracker.Github, 25599_1, "Shell Navigating event shows identical Current and Target on tab click", PlatformAffected.All)]
public class Issue25599_1 : Shell
{
	public Issue25599_1()
	{
		Routing.RegisterRoute("FirstReselectionRoute", typeof(FirstReselectionPage));
		Routing.RegisterRoute("SecondReselectionRoute", typeof(SecondReselectionPage));
		var tabBar = new TabBar();

		var homeTab = new Tab
		{
			Title = "Home"
		};
		var homeShellContent = new ShellContent
		{
			ContentTemplate = new DataTemplate(() => new ContentPage
			{
				Content = new Label { Text = "Home", AutomationId = "ReselectionHome" }
			}),
			Route = "MainPage"
		};
		homeTab.Items.Add(homeShellContent);
		tabBar.Items.Add(homeTab);

		var settingsTab = new Tab
		{
			Title = "Settings",
			AutomationId = "ReselectionSettingsTab"
		};
		var settingsShellContent = new ShellContent
		{
			ContentTemplate = new DataTemplate(() => new Issue25599_1MainPage(this)),
			Route = "SettingsPage"
		};
		settingsTab.Items.Add(settingsShellContent);

		// On Windows, the active tab header and the selected content are separate menu items.
		if (OperatingSystem.IsWindows())
		{
			settingsShellContent.Title = "General";
			settingsTab.Items.Add(new ShellContent
			{
				Title = "Advanced",
				ContentTemplate = new DataTemplate(() => new ContentPage())
			});
		}

		tabBar.Items.Add(settingsTab);
		Items.Add(tabBar);
	}

	public class FirstReselectionPage : ContentPage
	{
		public FirstReselectionPage() =>
			Content = new Label { Text = "First detail", AutomationId = "FirstReselectionDetail" };
	}

	public class SecondReselectionPage : ContentPage
	{
		public SecondReselectionPage() =>
			Content = new Label { Text = "Second detail", AutomationId = "SecondReselectionDetail" };
	}
}

public class Issue25599_1MainPage : ContentPage
{
	public Issue25599_1MainPage(Issue25599_1 shell)
	{
		var layout = new StackLayout
		{
			Padding = 20,
			Spacing = 10
		};

		var button = new Button
		{
			Text = "Push Detail Page",
			AutomationId = "PushButton"
		};
		var proposal = new Label { AutomationId = "ReselectionProposal", Text = "Not triggered" };
		var result = new Label { AutomationId = "ReselectionResult", Text = "Not triggered" };
		int sectionChanges = 0;
		int pops = 0;
		button.Clicked += async (_, _) =>
		{
			sectionChanges = 0;
			pops = 0;
			proposal.Text = "Not triggered";
			result.Text = "Not triggered";
			await shell.GoToAsync("FirstReselectionRoute/SecondReselectionRoute", animate: false);
		};
		shell.Navigating += (_, args) =>
		{
			if (args.Source == ShellNavigationSource.ShellSectionChanged)
				proposal.Text = $"{++sectionChanges}: {args.Current?.Location} -> {args.Target?.Location}";
		};
		shell.Navigated += (_, args) =>
		{
			if (args.Source is ShellNavigationSource.PopToRoot or ShellNavigationSource.Pop)
				result.Text = $"{++pops}: {args.Source}, stack {Navigation.NavigationStack.Count}";
		};
		layout.Add(button);
		layout.Add(proposal);
		layout.Add(result);
		Content = layout;
	}
}
