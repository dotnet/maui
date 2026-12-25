namespace Maui.Controls.Sample.Issues;

[Issue(IssueTracker.Github, 21705, "Label LineHeight renders single-line text off center", PlatformAffected.iOS | PlatformAffected.macOS)]
public class Issue21705 : ContentPage
{
	public Issue21705()
	{
		Content = new VerticalStackLayout
		{
			Children =
			{
				new Label
				{
					AutomationId = "LineHeightLabel",
					Text = "BEHAVIOR DIFFERENCE",
					FontSize = 14,
					LineHeight = 2,
					TextColor = Colors.Brown,
					BackgroundColor = Colors.LightGray,
					HorizontalOptions = LayoutOptions.Start
				}
			}
		};
	}
}
