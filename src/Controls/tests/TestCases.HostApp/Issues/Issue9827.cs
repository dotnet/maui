using System.Globalization;

namespace Maui.Controls.Sample.Issues;

[Issue(IssueTracker.Github, 9827, "[Android] Scrolls conflicts with nested ScrollView(s) (CarouselView, CollectionView, ListView)", PlatformAffected.Android, issueTestNumber: 1)]
public class Issue9827 : ContentPage
{
	const int ScrollableItemCount = 30;
	const string NestedScrollIsolationSwitch = "Microsoft.Maui.RuntimeFeature.IsAndroidScrollableListNestedScrollIsolationEnabled";

	readonly ScrollView _pageScrollView;
	readonly ContentView _scrollableListHost;
	readonly Label _pageScrollYLabel;
	readonly Label _firstVisibleItemLabel;
	readonly Label _lastVisibleItemLabel;
	readonly Label _innerScrollYLabel;
	readonly Label _refreshCountLabel;
	CollectionView _scrollableList;
	int _refreshCount;

	public Issue9827()
	{
		// The switch is process-wide; start each visit with the default.
		AppContext.SetSwitch(NestedScrollIsolationSwitch, true);

		_pageScrollYLabel = CreateValueLabel("Issue9827PageScrollY", "0");
		_firstVisibleItemLabel = CreateValueLabel("Issue9827FirstVisibleItem", "0");
		_lastVisibleItemLabel = CreateValueLabel("Issue9827LastVisibleItem", "-1");
		_innerScrollYLabel = CreateValueLabel("Issue9827InnerScrollY", "0");
		_refreshCountLabel = CreateValueLabel("Issue9827RefreshCount", "0");

		_scrollableListHost = new ContentView();
		_scrollableList = CreateScrollableList();
		_scrollableListHost.Content = _scrollableList;

		var fittingList = new CollectionView
		{
			AutomationId = "Issue9827FittingList",
			HeightRequest = 140,
			BackgroundColor = Colors.LightBlue,
			ItemsSource = new[] { "Fitting item 0", "Fitting item 1" },
			ItemTemplate = CreateItemTemplate()
		};

		_pageScrollView = new ScrollView
		{
			AutomationId = "Issue9827PageScrollView",
			Content = new VerticalStackLayout
			{
				Spacing = 8,
				Children =
				{
					new Label
					{
						Text = "Scrolling inside the yellow list must not scroll the page. Dragging the blue list, whose items fit, scrolls the page.",
						Padding = new Thickness(8, 0)
					},
					_scrollableListHost,
					fittingList,
					new BoxView { HeightRequest = 1500, Color = Colors.LightGray }
				}
			}
		};

		_pageScrollView.Scrolled += (_, e) =>
			_pageScrollYLabel.Text = Math.Round(e.ScrollY).ToString(CultureInfo.InvariantCulture);

		var buttons = new FlexLayout
		{
			Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
			Children =
			{
				CreateButton("Issue9827ScrollListToEnd", "List end", () => _scrollableList.ScrollTo(ScrollableItemCount - 1, position: ScrollToPosition.End, animate: true)),
				CreateButton("Issue9827ScrollListNearEnd", "List near end", () => _scrollableList.ScrollTo(ScrollableItemCount - 12, position: ScrollToPosition.Start, animate: true)),
				CreateButton("Issue9827ScrollPage", "Page to 100", async () => await _pageScrollView.ScrollToAsync(0, 100, false)),
				CreateButton("Issue9827UseRefreshView", "In RefreshView", UseRefreshView),
				CreateButton("Issue9827UseInnerScrollView", "In ScrollView", UseInnerScrollView),
				CreateButton("Issue9827DisableIsolation", "Switch off", () => AppContext.SetSwitch(NestedScrollIsolationSwitch, false))
			}
		};

		var grid = new Grid
		{
			RowDefinitions =
			{
				new RowDefinition(GridLength.Auto),
				new RowDefinition(GridLength.Auto),
				new RowDefinition(GridLength.Star)
			}
		};

		grid.Add(new HorizontalStackLayout
		{
			Spacing = 6,
			Padding = new Thickness(8, 4),
			Children =
			{
				new Label { Text = "Page:" },
				_pageScrollYLabel,
				new Label { Text = "First:" },
				_firstVisibleItemLabel,
				new Label { Text = "Last:" },
				_lastVisibleItemLabel,
				new Label { Text = "Inner:" },
				_innerScrollYLabel,
				new Label { Text = "Refresh:" },
				_refreshCountLabel
			}
		}, 0, 0);
		grid.Add(buttons, 0, 1);
		grid.Add(_pageScrollView, 0, 2);

		Content = grid;
	}

	CollectionView CreateScrollableList()
	{
		var list = new CollectionView
		{
			AutomationId = "Issue9827ScrollableList",
			HeightRequest = 240,
			BackgroundColor = Colors.LightYellow,
			ItemsSource = Enumerable.Range(0, ScrollableItemCount).Select(i => $"Scrollable item {i}").ToList(),
			ItemTemplate = CreateItemTemplate()
		};

		list.Scrolled += (_, e) =>
		{
			_firstVisibleItemLabel.Text = e.FirstVisibleItemIndex.ToString(CultureInfo.InvariantCulture);
			_lastVisibleItemLabel.Text = e.LastVisibleItemIndex.ToString(CultureInfo.InvariantCulture);
		};

		return list;
	}

	void UseRefreshView()
	{
		_scrollableList = CreateScrollableList();

		var refreshView = new RefreshView { Content = _scrollableList };
		refreshView.Command = new Command(() =>
		{
			_refreshCount++;
			_refreshCountLabel.Text = _refreshCount.ToString(CultureInfo.InvariantCulture);
			refreshView.IsRefreshing = false;
		});

		_scrollableListHost.Content = refreshView;
	}

	void UseInnerScrollView()
	{
		_scrollableList = CreateScrollableList();

		var innerScrollView = new ScrollView
		{
			AutomationId = "Issue9827InnerScrollView",
			HeightRequest = 300,
			Content = new VerticalStackLayout
			{
				Children =
				{
					new BoxView { HeightRequest = 60, Color = Colors.Orange },
					_scrollableList,
					new BoxView { HeightRequest = 60, Color = Colors.Orange }
				}
			}
		};

		innerScrollView.Scrolled += (_, e) =>
			_innerScrollYLabel.Text = Math.Round(e.ScrollY).ToString(CultureInfo.InvariantCulture);

		_scrollableListHost.Content = innerScrollView;
	}

	static Label CreateValueLabel(string automationId, string text) =>
		new Label { AutomationId = automationId, Text = text };

	static Button CreateButton(string automationId, string text, Action clicked)
	{
		var button = new Button { AutomationId = automationId, Text = text, Margin = new Thickness(4, 2), Padding = new Thickness(8, 4) };
		button.Clicked += (_, _) => clicked();
		return button;
	}

	static DataTemplate CreateItemTemplate() => new(() =>
	{
		var label = new Label { Padding = new Thickness(12), FontSize = 16 };
		label.SetBinding(Label.TextProperty, ".");
		return label;
	});
}
