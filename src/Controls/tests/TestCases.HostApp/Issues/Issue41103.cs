namespace Maui.Controls.Sample.Issues;

[Issue(IssueTracker.Github, 41103, "[iOS] Shell absolute routes into tabs under More lose their navigation stack", PlatformAffected.iOS)]
public class Issue41103 : TestShell
{
	const string DetailRoute = "issue41103-detail";
	const string SubRoute = "issue41103-sub";
	const string ThirdRoute = "issue41103-third";

	protected override void Init()
	{
		Routing.RegisterRoute(DetailRoute, typeof(Issue41103DetailPage));
		Routing.RegisterRoute(SubRoute, typeof(Issue41103SubPage));
		Routing.RegisterRoute(ThirdRoute, typeof(Issue41103ThirdPage));

		AddBottomTab(new Issue41103HomePage(), "tab1");
		AddBottomTab("tab2");
		AddBottomTab("tab3");
		AddBottomTab("tab4");
		AddBottomTab("tab5");
		AddBottomTab(new Issue41103Tab6Page(), "tab6");
		AddBottomTab("tab7");
	}
}

class Issue41103HomePage : ContentPage
{
	public Issue41103HomePage()
	{
		Title = "Tab 1";
		Content = new VerticalStackLayout
		{
			Children =
			{
				new Button
				{
					AutomationId = "AbsoluteRouteToMoreTabButton",
					Text = "Absolute route to Tab 6",
					Command = new Command(async () =>
					{
						Issue41103AppearanceState.Reset();
						await Shell.Current.GoToAsync("//tab6/issue41103-detail/issue41103-sub/issue41103-third");
					}),
				},
				new Button
				{
					AutomationId = "RelativeRouteToMoreTabButton",
					Text = "Tab 6, then detail/sub/third",
					Command = new Command(async () =>
					{
						Issue41103AppearanceState.Reset();
						await Shell.Current.GoToAsync("//tab6");
						await Shell.Current.GoToAsync("issue41103-detail/issue41103-sub/issue41103-third");
					}),
				},
			},
		};
	}
}

class Issue41103LoggedPage : ContentPage
{
	readonly Label _appearingLabel;
	readonly string _appearingLabelAutomationId;

	protected Issue41103LoggedPage(string title, string appearingLabelAutomationId, string pageDescription)
	{
		Title = title;
		_appearingLabelAutomationId = appearingLabelAutomationId;
		_appearingLabel = new Label
		{
			AutomationId = appearingLabelAutomationId,
			Text = "Appearing: 0",
		};
		PageLayout = new VerticalStackLayout
		{
			Padding = 24,
			Spacing = 16,
			Children =
			{
				new Label { Text = pageDescription },
				_appearingLabel,
			},
		};
		Content = PageLayout;
	}

	protected VerticalStackLayout PageLayout { get; }

	protected override void OnAppearing()
	{
		base.OnAppearing();
		_appearingLabel.Text = $"Appearing: {Issue41103AppearanceState.Increment(_appearingLabelAutomationId)}";
	}
}

class Issue41103Tab6Page : Issue41103LoggedPage
{
	public Issue41103Tab6Page() : base("Tab 6", "Tab6AppearingLabel", "Initial route page")
	{
	}
}

class Issue41103DetailPage : Issue41103LoggedPage
{
	readonly Label _tab6AppearingCountBeforeBack = new()
	{
		AutomationId = "Tab6AppearingCountBeforeBackLabel",
		Text = "0",
	};

	public Issue41103DetailPage() : base("Detail", "DetailAppearingLabel", "Intermediate route page")
	{
		PageLayout.Children.Add(_tab6AppearingCountBeforeBack);
	}

	protected override void OnAppearing()
	{
		base.OnAppearing();
		_tab6AppearingCountBeforeBack.Text = Issue41103AppearanceState.Tab6Count.ToString();
	}
}

class Issue41103SubPage : Issue41103LoggedPage
{
	readonly Label _detailAppearingCountBeforeBack = new()
	{
		AutomationId = "DetailAppearingCountBeforeBackLabel",
		Text = "0",
	};

	public Issue41103SubPage() : base("Sub", "SubAppearingLabel", "Second route page")
	{
		PageLayout.Children.Add(_detailAppearingCountBeforeBack);
	}

	protected override void OnAppearing()
	{
		base.OnAppearing();
		_detailAppearingCountBeforeBack.Text = Issue41103AppearanceState.DetailCount.ToString();
	}
}

class Issue41103ThirdPage : ContentPage
{
	readonly Label _subAppearingCountBeforeBack = new() { AutomationId = "SubAppearingCountBeforeBackLabel" };

	public Issue41103ThirdPage()
	{
		Title = "Third";
		Content = _subAppearingCountBeforeBack;
	}

	protected override void OnAppearing()
	{
		base.OnAppearing();
		_subAppearingCountBeforeBack.Text = Issue41103AppearanceState.SubCount.ToString();
	}
}

static class Issue41103AppearanceState
{
	public static int Tab6Count { get; private set; }
	public static int DetailCount { get; private set; }
	public static int SubCount { get; private set; }

	public static void Reset()
	{
		Tab6Count = 0;
		DetailCount = 0;
		SubCount = 0;
	}

	public static int Increment(string labelAutomationId) => labelAutomationId switch
	{
		"Tab6AppearingLabel" => ++Tab6Count,
		"DetailAppearingLabel" => ++DetailCount,
		"SubAppearingLabel" => ++SubCount,
		_ => throw new InvalidOperationException($"Unexpected appearing label: {labelAutomationId}"),
	};
}

