namespace Maui.Controls.Sample.Issues;

[Issue(IssueTracker.Github, 22849, "CollectionView group footer button executes its command", PlatformAffected.UWP)]
public class Issue22849 : ContentPage
{
	public Issue22849()
	{
		var status = new Label { AutomationId = "GroupFooterCommandStatus", Text = "Not executed" };
		var collectionView = new CollectionView
		{
			IsGrouped = true,
			ItemsSource = new[] { new[] { "Item" } },
			SelectionMode = SelectionMode.Single,
			ItemTemplate = new DataTemplate(() => new Label { Text = "Item" }),
			GroupFooterTemplate = new DataTemplate(() => new Button
			{
				AutomationId = "GroupFooterButton",
				Text = "Execute command",
				Command = new Command(() => status.Text = "Command executed")
			})
		};

		var layout = new Grid { RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) } };
		layout.Add(status);
		Content = layout;
		layout.Loaded += AddCollectionView;

		void AddCollectionView(object sender, EventArgs args)
		{
			layout.Loaded -= AddCollectionView;

			const string switchName = "Microsoft.Maui.Controls.Windows.EnableLegacyCollectionViewGroupFooterInteraction";
			AppContext.TryGetSwitch(switchName, out var previousValue);
			AppContext.SetSwitch(switchName, true);
			try
			{
				layout.Add(collectionView, 0, 1);
			}
			finally
			{
				AppContext.SetSwitch(switchName, previousValue);
			}
		}
	}
}
