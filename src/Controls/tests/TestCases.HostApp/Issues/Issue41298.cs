using Microsoft.Maui;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls;

namespace Maui.Controls.Sample.Issues;

[Issue(IssueTracker.Github, 41298, "Empty image sources report a loading failure on Android", PlatformAffected.Android)]
public class Issue41298 : ContentPage
{
	public Issue41298()
	{
		Content = new VerticalStackLayout
		{
			Padding = 16,
			Spacing = 8,
			Children =
			{
				new Label { Text = "Empty image source loading events" },
				CreateSourceCase("Empty FileImageSource", new FileImageSource(), "FileImageSourceEvents"),
				CreateSourceCase("Empty UriImageSource", new UriImageSource(), "UriImageSourceEvents"),
				CreateSourceCase("Empty StreamImageSource", new StreamImageSource(), "StreamImageSourceEvents")
			}
		};
	}

	static View CreateSourceCase(string title, ImageSource source, string automationId)
	{
		var resultLabel = new Label
		{
			AutomationId = automationId,
			Text = "Waiting"
		};
		var image = new EventImage
		{
			HeightRequest = 40,
			WidthRequest = 40,
			Source = source
		};
		image.EventsChanged += events =>
			MainThread.BeginInvokeOnMainThread(() => resultLabel.Text = events);

		var details = new VerticalStackLayout
		{
			Spacing = 4,
			Children =
			{
				new Label { Text = title },
				resultLabel
			}
		};
		var row = new Grid
		{
			ColumnDefinitions =
			{
				new ColumnDefinition(GridLength.Auto),
				new ColumnDefinition(GridLength.Star)
			},
			ColumnSpacing = 12,
			Children = { image, details }
		};
		Grid.SetColumn(details, 1);

		return new Border
		{
			Padding = 8,
			Content = row
		};
	}

	sealed class EventImage : Image, IImageSourcePartEvents
	{
		readonly List<string> _events = [];

		public event Action<string> EventsChanged;

		void Report(string value)
		{
			_events.Add(value);
			EventsChanged?.Invoke(string.Join(",", _events));
		}

		void IImageSourcePartEvents.LoadingStarted() => Report("Started");

		void IImageSourcePartEvents.LoadingCompleted(bool successful) => Report($"Completed({successful})");

		void IImageSourcePartEvents.LoadingFailed(Exception exception) =>
			Report($"Failed({exception.GetType().Name}: {exception.Message.ReplaceLineEndings(" ")})");
	}
}
