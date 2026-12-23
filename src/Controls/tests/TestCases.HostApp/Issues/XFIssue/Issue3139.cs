namespace Maui.Controls.Sample.Issues;

[Issue(IssueTracker.Github, 3139, "DisplayActionSheet is hiding behind Dialogs", PlatformAffected.UWP)]
public class Issue3139 : TestContentPage
{
	protected override void Init()
	{
		var statusLabel = new Label()
		{
			FontSize = 40,
			TextColor = Colors.White,
			AutomationId = "StatusLabel"
		};
		Content = new StackLayout()
		{
			Children = {
				statusLabel,
				new Label {
					Text = "Pop-ups should appear on top of the dialog. And it's got any button pressed.",
					TextColor = Colors.Yellow
				}
			}
		};

		var alertTask = DisplayAlertAsync("AlertDialog", "Close me", "CLOSE STARTUP ALERT");
		Loaded += OnLoaded;

		async void OnLoaded(object sender, EventArgs e)
		{
			Loaded -= OnLoaded;
			bool isCatalyst = OperatingSystem.IsMacCatalyst();
			// Catalyst presents the startup alert as a native sheet; dismiss it before opening the action sheets.
			if (isCatalyst)
				await alertTask;
			else
				await Task.Delay(750);

			var result1 = await DisplayActionSheetAsync("ActionSheet", "Cancel", null, "Page option");
			var result2 = await Window.Page.DisplayActionSheetAsync("Main page ActionSheet", "Cancel", null, "Root option");
			var testPassed = result1 == "Page option" && result2 == "Root option" &&
				alertTask.IsCompleted == isCatalyst;
			statusLabel.Text = testPassed ? "Test passed" : "Test failed";
			BackgroundColor = testPassed ? Colors.DarkGreen : Colors.DarkRed;
		}
	}
}