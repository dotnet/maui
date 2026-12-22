#if WINDOWS
using Microsoft.Maui.Controls.Handlers.Items;

namespace Maui.Controls.Sample.Issues;

[Issue(IssueTracker.Github, 31408, "Parent pan over legacy Windows CollectionView items", PlatformAffected.UWP)]
public class Issue31408 : ContentPage
{
	public Issue31408()
	{
		var list = CreatePanSurface("List", LinearItemsLayout.Vertical);
		var grid = CreatePanSurface("Grid", new GridItemsLayout(2, ItemsLayoutOrientation.Vertical));
		Content = new VerticalStackLayout { Children = { list, grid } };
	}

	static ContentView CreatePanSurface(string id, IItemsLayout layout)
	{
		var result = new Label { AutomationId = $"{id}PanStatus", Text = "Waiting" };
		var pan = new PanGestureRecognizer();
		var stages = "";
		int completed = 0;
		pan.PanUpdated += (_, e) =>
		{
			switch (e.StatusType)
			{
				case GestureStatus.Started:
					stages = "Started";
					break;
				case GestureStatus.Running when stages == "Started":
					stages = "Started, Running";
					break;
				case GestureStatus.Completed:
					result.Text = $"{stages}, Completed ({++completed})";
					stages = "";
					break;
			}
		};

		var collection = new CollectionView
		{
			ItemsLayout = layout,
			ItemsSource = new[] { "Item" },
			SelectionMode = SelectionMode.Single,
			Header = new Label { AutomationId = $"{id}Header", Text = "Header", WidthRequest = 160, HeightRequest = 44 },
			ItemTemplate = new DataTemplate(() => new Label { AutomationId = $"{id}Item", Text = "Item", WidthRequest = 160, HeightRequest = 44 }),
			HeightRequest = 120,
		};
		var content = new VerticalStackLayout { Children = { result } };
		content.Loaded += AddLegacyCollection;
		var surface = new ContentView { Content = content };
		surface.GestureRecognizers.Add(pan);
		return surface;

		void AddLegacyCollection(object sender, EventArgs e)
		{
			content.Loaded -= AddLegacyCollection;
			var handler = new CollectionViewHandler();
			handler.SetMauiContext(content.Handler!.MauiContext!);
			collection.Handler = handler;
			content.Children.Add(collection);
		}
	}
}
#endif
