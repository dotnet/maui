#if WINDOWS
using Microsoft.Maui;
using Microsoft.Maui.Controls.Handlers.Items;
using Microsoft.UI.Xaml.Input;
using ScrollMode = Microsoft.UI.Xaml.Controls.ScrollMode;
using ScrollViewer = Microsoft.UI.Xaml.Controls.ScrollViewer;
using UIElement = Microsoft.UI.Xaml.UIElement;

namespace Maui.Controls.Sample.Issues;

[Issue(IssueTracker.Github, 31408, "Parent pan over legacy Windows CollectionView items", PlatformAffected.UWP)]
public class Issue31408 : ContentPage
{
	public Issue31408()
	{
		var rowPan = new PanGestureRecognizer();
		var list = CreatePanSurface("List", LinearItemsLayout.Vertical, rowPan, out var listStatus);
		var grid = CreatePanSurface("Grid", new GridItemsLayout(2, ItemsLayoutOrientation.Vertical), new PanGestureRecognizer(), out _);
		var toggle = new Button { AutomationId = "TogglePan", Text = "Remove pan on next row press" };
		toggle.Clicked += (_, _) =>
		{
			if (!list.GestureRecognizers.Contains(rowPan))
			{
				listStatus.Text = "Pan restored";
				list.GestureRecognizers.Add(rowPan);
				return;
			}

			var handler = (IViewHandler)list.Handler!;
			var native = (UIElement)(handler.ContainerView ?? handler.PlatformView!);
			PointerEventHandler removePan = null!;
			removePan = (_, e) =>
			{
				if (!e.Handled)
				{
					return;
				}

				native.RemoveHandler(UIElement.PointerPressedEvent, removePan);
				list.GestureRecognizers.Remove(rowPan);
				listStatus.Text = "Pan removed during press";
			};
			// Run after the gesture manager has received the handled press, but before the contact lifts.
			native.AddHandler(UIElement.PointerPressedEvent, removePan, true);
		};

		Content = new VerticalStackLayout { Children = { list, grid, toggle } };
	}

	static ContentView CreatePanSurface(string id, IItemsLayout layout, PanGestureRecognizer pan, out Label status)
	{
		var result = new Label { AutomationId = $"{id}PanStatus", Text = "Waiting" };
		status = result;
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
			// Keep the native selectable items, but let the parent own touch manipulations in this fixture.
			ScrollViewer.SetHorizontalScrollMode(handler.PlatformView, ScrollMode.Disabled);
			ScrollViewer.SetVerticalScrollMode(handler.PlatformView, ScrollMode.Disabled);
			content.Children.Add(collection);
		}
	}
}
#endif
