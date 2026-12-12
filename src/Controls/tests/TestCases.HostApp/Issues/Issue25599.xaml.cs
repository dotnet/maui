namespace Maui.Controls.Sample.Issues;

[Issue(IssueTracker.Github, 25599, "OnNavigating wrong target when tapping the same tab", PlatformAffected.iOS)]
public partial class Issue25599 : Shell
{
	int _reselectionCount;

	public Issue25599()
	{
		InitializeComponent();
		Routing.RegisterRoute("CancelDetail", typeof(DetailsPage));
	}

	protected override void OnNavigating(ShellNavigatingEventArgs args)
	{
		base.OnNavigating(args);

		if (args.Source == ShellNavigationSource.ShellSectionChanged && CurrentPage is DetailsPage detail)
		{
			args.Cancel();
			detail.Proposal.Text = $"{++_reselectionCount}: {args.Current?.Location} -> {args.Target?.Location}";
		}
	}

	private async void Button_Clicked(object sender, EventArgs e) =>
		await GoToAsync("CancelDetail", animate: false);

	public class DetailsPage : ContentPage
	{
		internal Label Proposal { get; } = new() { AutomationId = "CanceledReselection", Text = "Not triggered" };

		public DetailsPage()
		{
			Title = "DetailsPage";

			Content = new StackLayout
			{
				Children =
				{
					new Label
					{
						Text = "Details Page",
						AutomationId = "DetailsPageLabel"
					},
					Proposal
				}
			};
		}
	}
}