namespace Maui.Controls.Sample.Issues
{
	[Issue(IssueTracker.Github, 22853, "WordWrap LineBreakMode leaves extra space on Android", PlatformAffected.Android
		)]
	public partial class Issue22853 : ContentPage
	{
		public Issue22853()
		{
			InitializeComponent();
#if IOS
			var captionSize = (double)UIKit.UIFont.PreferredCaption1.PointSize;
			DescriptionLabel.FontSize = captionSize;
			SeparatorLabel.FontSize = captionSize;
			DateLabel.FontSize = captionSize;
#endif
		}
	}
}