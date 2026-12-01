namespace Maui.Controls.Sample.Issues;

[Issue(IssueTracker.Github, 27338, "[Windows] PopModalAsync in Appearing can leave the modal visible", PlatformAffected.UWP)]
public class Issue27338 : ContentPage
{
	const string SuccessText = "If this is visible, the PopOnAppearing test has passed.";

	public Issue27338()
	{
		var successLabel = new Label
		{
			AutomationId = "SuccessLabel",
			IsVisible = false
		};

		var modal = new ContentPage
		{
			Title = "PopOnAppearing",
			Content = new VerticalStackLayout()
		};

		modal.Appearing += async (_, _) =>
		{
			await Task.Yield();
			await modal.Navigation.PopModalAsync();
		};

		var startButton = new Button
		{
			Text = "Start PopOnAppearing Test",
			AutomationId = "StartPopOnAppearing"
		};

		startButton.Clicked += async (_, _) =>
		{
			successLabel.IsVisible = false;
			successLabel.Text = string.Empty;
			await Navigation.PushModalAsync(modal);
			successLabel.Text = SuccessText;
			successLabel.IsVisible = true;
		};

		Content = new VerticalStackLayout
		{
			Children = { startButton, successLabel }
		};
	}
}
