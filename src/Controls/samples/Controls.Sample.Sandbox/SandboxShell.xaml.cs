namespace Maui.Controls.Sample;

public partial class SandboxShell : Shell
{
	public SandboxShell()
	{
		InitializeComponent();
		Dispatcher.StartTimer(TimeSpan.FromMilliseconds(300), () =>
		{
			FlyoutHeaderLabel.Text = MainPage.DescribeFlyoutButton(this);
			return true;
		});
	}
}
