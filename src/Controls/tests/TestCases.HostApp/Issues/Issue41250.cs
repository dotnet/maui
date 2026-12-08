namespace Maui.Controls.Sample.Issues;

[Issue(IssueTracker.Github, 41250, "Android animations respect live animator duration scale changes", PlatformAffected.Android)]
public class Issue41250 : ContentPage
{
	public Issue41250()
	{
		var target = new Label { Text = "Fade target" };
		var result = new Label { Text = "Ready" };
		var fade = new Button { Text = "Fade", AutomationId = "Issue41250Fade" };
		var longFade = new Button { Text = "Long fade", AutomationId = "Issue41250LongFade" };
		fade.Clicked += async (_, _) => await FadeAsync(250);
		longFade.Clicked += async (_, _) => await FadeAsync(60_000);

		Content = new VerticalStackLayout { Children = { fade, longFade, target, result } };

		async Task FadeAsync(uint duration)
		{
			target.Opacity = 1;
			var animation = target.FadeToAsync(0, duration);
			var completedImmediately = animation.IsCompleted;
			result.Text = "Fade pending";
			await animation;
			result.Text = target.Opacity != 0 ? "Wrong final opacity" :
				completedImmediately ? "Fade completed immediately" : "Fade completed asynchronously";
		}
	}
}