namespace Maui.Controls.Sample.Issues;

[Issue(IssueTracker.Github, 42333, "Per-corner button radii", PlatformAffected.All)]
public class Issue42333 : ContentPage
{
	public Issue42333()
	{
		var radius = new CornerRadius(topLeft: 36, topRight: 0, bottomLeft: 0, bottomRight: 36);
		var button = new Button
		{
			AutomationId = "SampleButton",
			Text = "Button",
			BackgroundColor = Color.FromArgb("#F010F0"),
			BorderWidth = 0,
			CornerRadius = radius
		};
		var imageButton = new ImageButton
		{
			AutomationId = "SampleImageButton",
			Source = "dotnet_bot_resized.png",
			Padding = 16,
			Aspect = Aspect.AspectFit,
			BackgroundColor = Color.FromArgb("#10D0F0"),
			BorderWidth = 0,
			CornerRadius = radius
		};
		var radioButton = new RadioButton
		{
			AutomationId = "SampleRadioButton",
			Content = "Radio",
			BackgroundColor = Color.FromArgb("#87FF00"),
			BorderWidth = 0,
			CornerRadius = radius
		};
		var contentButton = new ContentButton
		{
			AutomationId = "SampleContentButton",
			Content = new Label
			{
				Text = "Content",
				HorizontalOptions = LayoutOptions.Center,
				VerticalOptions = LayoutOptions.Center
			},
			BackgroundColor = Color.FromArgb("#F87810"),
			BorderWidth = 0,
			CornerRadius = radius
		};

		var samples = new Grid
		{
			ColumnDefinitions = { new ColumnDefinition(128), new ColumnDefinition(128) },
			RowDefinitions = { new RowDefinition(80), new RowDefinition(80) },
			ColumnSpacing = 12,
			RowSpacing = 12
		};
		samples.Add(button, 0, 0);
		samples.Add(imageButton, 1, 0);
		samples.Add(radioButton, 0, 1);
		samples.Add(contentButton, 1, 1);

		var setSquareCorners = new Button
		{
			AutomationId = "SetSquareCorners",
			Text = "Set square corners",
			Command = new Command(() =>
			{
				button.CornerRadius = 0;
				imageButton.CornerRadius = 0;
				radioButton.CornerRadius = 0;
				contentButton.CornerRadius = 0;
			})
		};

		BackgroundColor = Colors.White;
		Content = new VerticalStackLayout
		{
			Padding = 16,
			Spacing = 12,
			HorizontalOptions = LayoutOptions.Center,
			Children = { samples, setSquareCorners }
		};
	}
}
