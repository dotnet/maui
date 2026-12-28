namespace Maui.Controls.Sample.Issues;


[Issue(IssueTracker.Bugzilla, 43469, "Calling DisplayAlert twice in WinRT causes a crash", PlatformAffected.WinRT)]

public class Bugzilla43469 : TestContentPage
{
	const string kButtonText = "Click to call DisplayAlert six times. Click as fast as you can to close them as they popup to ensure it doesn't crash.";
	protected override void Init()
	{
		var button = new Button { Text = kButtonText, AutomationId = "kButton" };
		var completion = new Label
		{
			AutomationId = "AllAlertsCancelled",
			Text = "All six alerts cancelled",
			IsVisible = false
		};

		button.Clicked += async (sender, args) =>
		{
			int cancelled = 0;
			completion.IsVisible = false;

			async Task ShowAlert(string title)
			{
				if (!await DisplayAlertAsync(title, "Text", "OK", "Cancel") && ++cancelled == 6)
					completion.IsVisible = true;
			}

			await ShowAlert("First");
			await ShowAlert("Second");
			await ShowAlert("Three");
#pragma warning disable CS0612, CS0618 // Preserve the original concurrent dispatch path.
			Microsoft.Maui.ApplicationModel.MainThread.BeginInvokeOnMainThread(async () => await ShowAlert("Fourth"));
			Microsoft.Maui.ApplicationModel.MainThread.BeginInvokeOnMainThread(async () => await ShowAlert("Fifth"));
			Microsoft.Maui.ApplicationModel.MainThread.BeginInvokeOnMainThread(async () => await ShowAlert("Sixth"));
#pragma warning restore CS0612, CS0618
		};

		Content = new VerticalStackLayout { Children = { button, completion } };
	}
}