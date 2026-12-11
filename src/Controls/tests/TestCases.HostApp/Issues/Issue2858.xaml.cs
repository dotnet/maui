namespace Maui.Controls.Sample.Issues
{

	[Issue(IssueTracker.Github, 2858, "Transparency Cascading", PlatformAffected.Android)]
	public partial class Issue2858 : TestContentPage
	{
		const string Success = "Success";
		const string Failure = "Fail";
		const string RedTapped = "Red tapped";

		public Issue2858()
		{
			InitializeComponent();
		}
		void OnInnerGridTapped(object sender, EventArgs e)
		{
			Result.Text = Result.Text == "Running..." ? RedTapped : Failure;
		}

		void TapGestureRecognizer_OnTapped(object sender, EventArgs e)
		{
			Result.Text = Result.Text == RedTapped ? Success : Failure;
		}

		protected override void Init()
		{

		}
	}
}