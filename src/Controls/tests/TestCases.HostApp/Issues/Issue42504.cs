namespace Maui.Controls.Sample.Issues;

[Issue(IssueTracker.Github, 42504, "Font toolbar icon badges are clipped on Windows", PlatformAffected.UWP)]
public class Issue42504 : ContentPage
{
	public Issue42504()
	{
		Title = "Badges";

		ToolbarItems.Add(new ToolbarItem
		{
			Text = "Notes",
			AutomationId = "NotesToolbarItem",
			IconImageSource = new FontImageSource
			{
				FontFamily = "Segoe MDL2 Assets",
				Glyph = "\uE70B",
				Color = Colors.Blue,
				Size = 20
			},
			BadgeText = "3",
			BadgeColor = Colors.Red,
			BadgeTextColor = Colors.White
		});

		Content = new Label
		{
			Padding = 20,
			Text = "The numeric toolbar badge should be fully visible.",
			AutomationId = "NumericBadgesReady"
		};
	}
}
