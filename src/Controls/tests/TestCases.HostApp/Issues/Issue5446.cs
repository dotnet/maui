namespace Maui.Controls.Sample.Issues;

[Issue(IssueTracker.Github, 5446, "Entry Unfocused should be raised before CollectionView SelectionChanged", PlatformAffected.UWP)]
public class Issue5446 : ContentPage
{
	public Issue5446()
	{
		var eventLog = new Label { AutomationId = "EventLog" };

		var collectionView = new CollectionView
		{
			AutomationId = "CollectionView",
			SelectionMode = SelectionMode.Single,
			ItemsSource = new[] { "First", "Second" },
			SelectedItem = "First",
			ItemTemplate = new DataTemplate(() =>
			{
				var label = new Label { Padding = 10 };
				label.SetBinding(Label.TextProperty, ".");
				label.SetBinding(AutomationIdProperty, ".");
				return label;
			})
		};

		var entry = new Entry { AutomationId = "Entry" };

		entry.Focused += (s, e) => eventLog.Text += "Focused|";
		entry.Unfocused += (s, e) => eventLog.Text += $"Unfocused:{collectionView.SelectedItem}|";
		collectionView.SelectionChanged += (s, e) => eventLog.Text += $"SelectionChanged:{e.CurrentSelection.FirstOrDefault()}|";

		Content = new VerticalStackLayout
		{
			Spacing = 10,
			Children = { collectionView, entry, eventLog }
		};
	}
}
