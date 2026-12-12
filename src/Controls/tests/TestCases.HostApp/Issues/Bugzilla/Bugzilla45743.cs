namespace Maui.Controls.Sample.Issues;


[Issue(IssueTracker.Bugzilla, 45743, "[iOS] Calling DisplayAlert via BeginInvokeOnMainThread blocking other calls on iOS", PlatformAffected.iOS)]
public class Bugzilla45743 : TestNavigationPage
{
	protected override void Init()
	{
		PushAsync(new ContentPage
		{
			Content = new StackLayout
			{
				AutomationId = "Page1",
				Children =
				{
					new Label { Text = "Page 1" }
				}
			}
		});

		Dispatcher.Dispatch(async () =>
		{
			await DisplayAlertAsync("Title", "Message", "Accept", "Cancel");
		});

		Dispatcher.Dispatch(async () =>
		{
			await PushAsync(new ContentPage
			{
				AutomationId = "Page2",
				Content = new StackLayout
				{
					Children =
					{
						new Label { Text = "Page 2", AutomationId = "Page 2" }
					}
				}
			});
		});

		Dispatcher.Dispatch(async () =>
		{
			await DisplayAlertAsync("Title 2", "Message", "Accept", "Cancel");
		});

		Dispatcher.Dispatch(async () =>
		{
			await DisplayActionSheetAsync("ActionSheet Title", "Cancel", "Close", new string[] { "Test", "Test 2" });
		});
	}
}