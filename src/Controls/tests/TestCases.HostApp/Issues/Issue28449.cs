namespace Maui.Controls.Sample.Issues;

[Issue(IssueTracker.Github, 28449, "CollectionView item root tap gestures must not consume selection", PlatformAffected.All)]
public class Issue28449 : TestContentPage
{
	protected override void Init()
	{
		var host = new Grid();
		var configurations = new HorizontalStackLayout { Spacing = 4 };
		AddConfiguration("Double", 2, SelectionMode.Single);
		AddConfiguration("Single", 1, SelectionMode.Single);
		AddConfiguration("Neither", 0, SelectionMode.Single);
		AddConfiguration("No select", 2, SelectionMode.None);

		Content = new VerticalStackLayout
		{
			Padding = 10,
			Spacing = 4,
			Children = { configurations, host }
		};
		ShowCollection(2, SelectionMode.Single);

		void AddConfiguration(string text, int taps, SelectionMode mode)
		{
			configurations.Children.Add(new Button
			{
				Text = text,
				FontSize = 12,
				Padding = new Thickness(8, 4),
				AutomationId = $"Configure{taps}{mode}",
				Command = new Command(() => ShowCollection(taps, mode))
			});
		}

		void ShowCollection(int taps, SelectionMode mode)
		{
			var selectedItem = new Label { AutomationId = "SelectedItem", Text = "null" };
			var selectionChanged = new Label { AutomationId = "SelectionChanged", Text = "0" };
			var tapped = new Label { AutomationId = "Tapped", Text = "0" };
			var firstState = new Label { AutomationId = "FirstItemState", Text = "Normal" };
			var secondState = new Label { AutomationId = "SecondItemState", Text = "Normal" };
			int selectionCount = 0;
			int tapCount = 0;

			var collection = new CollectionView();
			collection.AutomationId = "Items";
			collection.SelectionMode = mode;
			collection.HeightRequest = 180;
			collection.ItemsSource = new[] { "FirstItem", "SecondItem" };
			collection.ItemTemplate = new DataTemplate(() =>
			{
				// The recognizer must be on the template root, not the
				// CollectionView or a child of the root.
				var root = new Grid { HeightRequest = 80 };
				root.SetBinding(AutomationIdProperty, ".");
				var label = new Label { InputTransparent = true, VerticalOptions = LayoutOptions.Center };
				label.SetBinding(Label.TextProperty, ".");
				root.Add(label);
				VisualStateManager.SetVisualStateGroups(root, new VisualStateGroupList
				{
					new VisualStateGroup
					{
						Name = "CommonStates",
						States =
						{
							new VisualState
							{
								Name = "Normal",
								Setters = { new Setter { Property = BackgroundColorProperty, Value = Colors.LightGray } }
							},
							new VisualState
							{
								Name = "Selected",
								Setters = { new Setter { Property = BackgroundColorProperty, Value = Colors.LimeGreen } }
							}
						}
					}
				});

				// Observe the actual VSM-applied background independently of
				// SelectedItem and SelectionChanged. Never select in a gesture.
				void UpdateState()
				{
					var state = root.BindingContext as string == "FirstItem" ? firstState : secondState;
					state.Text = root.BackgroundColor == Colors.LimeGreen ? "Selected" : "Normal";
				}
				root.BindingContextChanged += (_, _) => UpdateState();
				root.PropertyChanged += (_, e) =>
				{
					if (e.PropertyName == BackgroundColorProperty.PropertyName)
						UpdateState();
				};

				if (taps > 0)
				{
					var gesture = new TapGestureRecognizer { NumberOfTapsRequired = taps };
					gesture.Tapped += (_, _) => tapped.Text = (++tapCount).ToString();
					root.GestureRecognizers.Add(gesture);
				}
				return root;
			});
			collection.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == CollectionView.SelectedItemProperty.PropertyName)
					selectedItem.Text = collection.SelectedItem as string ?? "null";
			};
			collection.SelectionChanged += (_, _) => selectionChanged.Text = (++selectionCount).ToString();

			host.Children.Clear();
			host.Add(new VerticalStackLayout
			{
				Spacing = 2,
				Children = { selectedItem, selectionChanged, tapped, firstState, secondState, collection }
			});
		}
	}
}
