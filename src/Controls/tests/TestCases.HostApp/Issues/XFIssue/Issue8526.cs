namespace Maui.Controls.Sample.Issues;

[Issue(IssueTracker.Github, 8526, "[Bug] DisplayPromptAsync hangs app, doesn't display when called in page load",
	PlatformAffected.All)]
public class Issue8526 : TestContentPage
{
	protected override async void Init()
	{
		var resultLabel = new Label { AutomationId = "PromptResult" };
		Content = resultLabel;
		resultLabel.Text = await DisplayPromptAsync("Startup prompt", "This prompt should display when the page loads.",
			accept: "Submit startup prompt", initialValue: "Startup value");
	}
}
