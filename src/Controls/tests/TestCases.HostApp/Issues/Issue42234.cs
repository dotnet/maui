#if ANDROID
using Microsoft.Maui.ApplicationModel.DataTransfer;

namespace Maui.Controls.Sample.Issues;

[Issue(IssueTracker.Github, 42234, "Clipboard.HasText does not show a paste toast", PlatformAffected.Android)]
public class Issue42234 : ContentPage
{
	public Issue42234()
	{
		var result = new Label
		{
			AutomationId = "ClipboardResult",
			Text = OperatingSystem.IsAndroidVersionAtLeast(31) ? "Ready" : "Requires Android 12"
		};
		var check = new Button { AutomationId = "CheckClipboard", Text = "Check clipboard" };
		var paste = new Button { AutomationId = "PasteClipboard", Text = "Paste clipboard" };

		check.Clicked += (_, _) => result.Text = Clipboard.HasText ? "Has text" : "No text";
		paste.Clicked += async (_, _) => result.Text = await Clipboard.GetTextAsync();

		Content = new VerticalStackLayout { Children = { check, paste, result } };
	}
}
#endif
