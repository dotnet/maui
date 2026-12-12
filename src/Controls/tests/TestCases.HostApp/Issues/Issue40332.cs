using System.Collections.ObjectModel;
#if WINDOWS
using Microsoft.UI.Xaml.Media;
using WAutomationProperties = Microsoft.UI.Xaml.Automation.AutomationProperties;
using WDependencyObject = Microsoft.UI.Xaml.DependencyObject;
using WControl = Microsoft.UI.Xaml.Controls.Control;
using WItemContainer = Microsoft.UI.Xaml.Controls.ItemContainer;
using WKeyEventHandler = Microsoft.UI.Xaml.Input.KeyEventHandler;
using WUIElement = Microsoft.UI.Xaml.UIElement;
#endif

namespace Maui.Controls.Sample.Issues;

[Issue(IssueTracker.Github, 40332, "[CollectionView] ItemTapped event - Parity with ListView", PlatformAffected.All)]
public class Issue40332 : ContentPage
{
	CollectionView _collectionView;
	readonly Label _eventLog;
	readonly List<string> _entries = new();
	readonly List<string> _items = new() { "A", "B", "C" };
	readonly List<string> _duplicates = new() { "A", "B", "A" };
	readonly List<string> _plainItems = new() { "Plain1", "Plain2" };
	readonly DataTemplate _itemTemplate;
#if WINDOWS
	readonly CollectionView _defaultCollectionView;
	WItemContainer _spaceRow;
	WKeyEventHandler _spaceKeyDownHandler;
	readonly Label _spaceStatus = new() { AutomationId = "SpaceStatus", Text = "Space:" };
#endif
	readonly List<Issue40332Group> _groups = new()
	{
		new Issue40332Group("G1", new[] { "A", "B" }),
		new Issue40332Group("G2", new[] { "C", "D", "E" }),
	};

	public Issue40332()
	{
		_eventLog = new Label { AutomationId = "EventLog", Text = "Log:" };

		_collectionView = new CollectionView
		{
			AutomationId = "TapCollectionView",
			SelectionMode = SelectionMode.Single,
			ItemsSource = _items,
			ItemTemplate = _itemTemplate = new DataTemplate(() =>
			{
				var label = new Label { FontSize = 20, VerticalOptions = LayoutOptions.Center };
				label.SetBinding(Label.TextProperty, ".");
				label.SetBinding(AutomationIdProperty, new Binding(".", stringFormat: "Item{0}"));

				var button = new Button { Text = "Inner" };
				button.SetBinding(AutomationIdProperty, new Binding(".", stringFormat: "Inner{0}"));
				button.Clicked += (s, e) => Log($"Inner:{((Button)s).BindingContext}");

				var grid = new Grid
				{
					Padding = new Thickness(12),
					ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
					Children = { label, button }
				};
				grid.SetColumn(button, 1);
				var gestureLabel = new Label { Text = "Gesture", Padding = new Thickness(12), VerticalOptions = LayoutOptions.Center };
				gestureLabel.SetBinding(AutomationIdProperty, new Binding(".", stringFormat: "Gesture{0}"));
				gestureLabel.SetBinding(SemanticProperties.DescriptionProperty, new Binding(".", stringFormat: "Gesture{0}"));
				var tap = new TapGestureRecognizer();
				tap.Tapped += (s, e) => Log($"Gesture:{gestureLabel.BindingContext}");
				gestureLabel.GestureRecognizers.Add(tap);
				grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
				grid.SetColumn(gestureLabel, 2);
				grid.Children.Add(gestureLabel);
				return grid;
			}),
			GroupHeaderTemplate = new DataTemplate(() =>
			{
				var header = new Label { FontAttributes = FontAttributes.Bold, BackgroundColor = Colors.LightGray, Padding = new Thickness(12, 4) };
				header.SetBinding(Label.TextProperty, nameof(Issue40332Group.Name));
				return header;
			}),
		};

		_collectionView.SelectionChanged += (s, e) =>
			Log($"Selection:{string.Join(",", e.CurrentSelection)}");
		_collectionView.ItemTapped += OnItemTapped;
#if WINDOWS
		_defaultCollectionView = _collectionView;
#endif

		Grid.SetRow(_eventLog, 1);
		Grid.SetRow(_collectionView, 2);

		Content = new Grid
		{
			RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) },
			Children =
			{
				new VerticalStackLayout
				{
					Spacing = 4,
					Children =
					{
						new HorizontalStackLayout
						{
							Spacing = 4,
							Children =
							{
								CreateButton("ModeNone", () => _collectionView.SelectionMode = SelectionMode.None),
								CreateButton("ModeSingle", () => _collectionView.SelectionMode = SelectionMode.Single),
								CreateButton("ModeMultiple", () => _collectionView.SelectionMode = SelectionMode.Multiple),
							}
						},
						new HorizontalStackLayout
						{
							Spacing = 4,
							Children =
							{
								CreateButton("Grouped", () =>
								{
									_collectionView.IsGrouped = true;
									_collectionView.ItemsSource = _groups;
								}),
								CreateButton("Unsubscribe", () => _collectionView.ItemTapped -= OnItemTapped),
								CreateButton("Reset", Reset),
							}
						},
						new HorizontalStackLayout
						{
							Spacing = 4,
							Children =
							{
								CreateButton("Duplicates", () => _collectionView.ItemsSource = _duplicates),
								CreateButton("NoTemplate", () =>
								{
									_collectionView.ItemTemplate = null;
									_collectionView.ItemsSource = _plainItems;
								}),
								CreateButton("UseCommand", () =>
								{
									_collectionView.ItemTapped -= OnItemTapped;
									_collectionView.ItemTappedCommand = new Command(p => Log($"Command:{p}"));
								}),
							}
						},
						CreateButton("UseCommandAndEvent", () => _collectionView.ItemTappedCommand = new Command(p => Log($"Command:{p}"))),
#if WINDOWS
						new HorizontalStackLayout
						{
							Spacing = 4,
							Children =
							{
								CreateButton("UseItems2WithCommandAndEvent", ShowItems2Scenario),
								CreateButton("ReplaceGroupedSource", ShowGroupedReplacementScenario),
								CreateButton("GroupedDuplicates", ShowGroupedDuplicates),
							}
						},
						new HorizontalStackLayout
						{
							Spacing = 4,
							Children =
							{
								CreateButton("FocusRowForSpace", () => FocusForSpace(inner: false)),
								CreateButton("FocusChildForSpace", () => FocusForSpace(inner: true)),
								_spaceStatus,
							}
						},
#endif
					}
				},
				_eventLog,
				_collectionView,
			}
		};
	}

	void Reset()
	{
#if WINDOWS
		ClearSpaceRow();
		_spaceStatus.Text = "Space:";
		var grid = (Grid)Content;
		if (!ReferenceEquals(grid.Children[2], _defaultCollectionView))
			grid.Children[2] = _defaultCollectionView;
		_collectionView = _defaultCollectionView;
#endif
		_collectionView.ItemTapped -= OnItemTapped;
		_collectionView.ItemTapped += OnItemTapped;
		_collectionView.ItemTappedCommand = null;
		_collectionView.ItemTemplate = _itemTemplate;
		_collectionView.SelectionMode = SelectionMode.None;
		_collectionView.SelectedItem = null;
		_collectionView.IsGrouped = false;
		_collectionView.ItemsSource = _items;
		_collectionView.SelectionMode = SelectionMode.Single;
		_entries.Clear();
		_eventLog.Text = "Log:";
	}

#if WINDOWS
	void ShowItems2Scenario()
	{
		_collectionView = new Issue40332Items2CollectionView
		{
			SelectionMode = SelectionMode.Single,
			ItemsSource = _items,
			ItemTemplate = _itemTemplate,
			ItemTappedCommand = new Command(p => Log($"Command:{p}")),
		};
		_collectionView.SelectionChanged += (_, e) => Log($"Selection:{string.Join(",", e.CurrentSelection)}");
		_collectionView.ItemTapped += OnItemTapped;
		Grid.SetRow(_collectionView, 2);
		((Grid)Content).Children[2] = _collectionView;
	}

	void FocusForSpace(bool inner)
	{
		ClearSpaceRow();
		if (_collectionView.Handler?.PlatformView is WDependencyObject platformView &&
			FindDescendant<WControl>(platformView, element => WAutomationProperties.GetAutomationId(element) == "InnerB") is { } button)
		{
			for (var current = VisualTreeHelper.GetParent(button); current is not null; current = VisualTreeHelper.GetParent(current))
			{
				if (current is WItemContainer row)
				{
					_spaceRow = row;
					row.AddHandler(WUIElement.KeyDownEvent, _spaceKeyDownHandler ??= OnSpaceRowKeyDown, true);
					if ((inner ? button : row).Focus(Microsoft.UI.Xaml.FocusState.Programmatic))
					{
						if (!inner)
						{
							_spaceStatus.Text = "Space:RowFocused";
							return;
						}

						// WinUI queues the selection update at normal priority after the repeated key.
						if (row.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low,
							() => _spaceStatus.Text = "Space:ChildFocused"))
							return;
					}

					break;
				}
			}
		}

		_spaceStatus.Text = "Space:FocusFailed";
	}

	void ClearSpaceRow()
	{
		_spaceRow?.RemoveHandler(WUIElement.KeyDownEvent, _spaceKeyDownHandler);
		_spaceRow = null;
	}

	void OnSpaceRowKeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
	{
		if (ReferenceEquals(e.OriginalSource, sender) && e.Key == global::Windows.System.VirtualKey.Space && e.KeyStatus.WasKeyDown)
			_spaceStatus.Text = "Space:Repeated";
	}

	static T FindDescendant<T>(WDependencyObject parent, Func<T, bool> predicate) where T : WDependencyObject
	{
		for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
		{
			var child = VisualTreeHelper.GetChild(parent, i);
			if (child is T candidate && predicate(candidate))
				return candidate;

			if (FindDescendant(child, predicate) is { } match)
				return match;
		}

		return null;
	}

	void ShowGroupedReplacementScenario()
	{
		var first = new Issue40332Group("G1", new[] { "A" });
		var second = new Issue40332Group("G2", new[] { "B" });
		var view = new CollectionView
		{
			IsGrouped = true,
			SelectionMode = SelectionMode.Single,
			ItemTemplate = _itemTemplate,
			GroupHeaderTemplate = _collectionView.GroupHeaderTemplate,
			ItemsSource = new[] { first, second },
		};
		view.SelectionChanged += (_, e) =>
		{
			if (e.CurrentSelection.Count == 1 && Equals(e.CurrentSelection[0], "B"))
			{
				Log("Selection:B");
				view.ItemsSource = new[] { new Issue40332Group("G2", new[] { "Replacement" }) };
			}
		};
		view.ItemTapped += (_, e) =>
			Log($"Tapped:{e.Item}@{e.ItemIndex}/{(ReferenceEquals(e.Group, second) ? "OriginalG2" : "UnexpectedGroup")}");
		Grid.SetRow(view, 2);
		((Grid)Content).Children[2] = view;
	}

	void ShowGroupedDuplicates()
	{
		var view = new CollectionView
		{
			IsGrouped = true,
			SelectionMode = SelectionMode.None,
			ItemTemplate = _itemTemplate,
			GroupHeaderTemplate = _defaultCollectionView.GroupHeaderTemplate,
			GroupFooterTemplate = new DataTemplate(() =>
			{
				var footer = new Label { Padding = new Thickness(12, 4) };
				footer.SetBinding(Label.TextProperty, new Binding(nameof(Issue40332Group.Name), stringFormat: "Footer {0}"));
				footer.SetBinding(AutomationIdProperty, new Binding(nameof(Issue40332Group.Name), stringFormat: "Footer{0}"));
				return footer;
			}),
			ItemsSource = new[] { new Issue40332Group("G1", new[] { "A" }), new Issue40332Group("G2", new[] { "A" }) },
			ItemTappedCommand = new Command(p => Log($"Command:{p}")),
		};
		view.ItemTapped += OnItemTapped;
		Grid.SetRow(view, 2);
		((Grid)Content).Children[2] = view;
	}
#endif

	void OnItemTapped(object sender, ItemTappedEventArgs e)
	{
		var group = e.Group is Issue40332Group g ? $"/{g.Name}" : string.Empty;
		Log($"Tapped:{e.Item}@{e.ItemIndex}{group}");
	}

	void Log(string entry)
	{
		_entries.Add(entry);
		_eventLog.Text = "Log:" + string.Join(";", _entries);
	}

	static Button CreateButton(string automationId, Action action)
	{
		var button = new Button { Text = automationId, AutomationId = automationId, Padding = new Thickness(6, 2) };
		button.Clicked += (s, e) => action();
		return button;
	}
}

#if WINDOWS
class Issue40332Items2CollectionView : CollectionView { }
#endif

public class Issue40332Group : ObservableCollection<string>
{
	public Issue40332Group(string name, IEnumerable<string> items) : base(items)
	{
		Name = name;
	}

	public string Name { get; }
}
