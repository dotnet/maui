namespace Maui.Controls.Sample;

public partial class MainPage : ContentPage
{
	public MainPage()
	{
		InitializeComponent();
		Dispatcher.StartTimer(TimeSpan.FromMilliseconds(300), () =>
		{
			StatusLabel.Text = DescribeFlyoutButton(Shell.Current);
			return true;
		});
	}

	void OnOpenFlyoutClicked(object? sender, EventArgs e) => Shell.Current.FlyoutIsPresented = true;

	internal static string DescribeFlyoutButton(Shell? shell)
	{
		var label = ReadFlyoutButtonLabel(shell?.Window);
		var text = $"Flyout open: {shell?.FlyoutIsPresented}\nHamburger button label: \"{label}\"";
		Console.WriteLine($"SANDBOX: Issue41304 {text.Replace('\n', ' ')}");
		return text;
	}

	static string? ReadFlyoutButtonLabel(Window? window)
	{
#if ANDROID
		if (window?.Handler?.PlatformView is not Android.App.Activity activity || activity.Window?.DecorView is not Android.Views.View root)
			return "(no window)";
		return FindAndroidToolbar(root)?.NavigationContentDescription ?? "(toolbar not found)";
#elif WINDOWS
		if (window?.Handler?.PlatformView is not Microsoft.UI.Xaml.Window nativeWindow || nativeWindow.Content is null)
			return "(no window)";
		if (FindWindowsToggle(nativeWindow.Content) is not Microsoft.UI.Xaml.Controls.Button toggle)
			return "(toggle button not found)";
		var name = Microsoft.UI.Xaml.Automation.AutomationProperties.GetName(toggle);
		return string.IsNullOrEmpty(name) ? $"tooltip: {Microsoft.UI.Xaml.Controls.ToolTipService.GetToolTip(toggle)}" : name;
#elif IOS || MACCATALYST
		if (window?.Page is not Shell shell || shell.CurrentPage?.Handler is not Microsoft.Maui.IPlatformViewHandler pageHandler)
			return "(Shell page not ready)";
		var navigationItem = pageHandler.ViewController?.NavigationController?.TopViewController?.NavigationItem;
		if (navigationItem?.LeftBarButtonItem is not UIKit.UIBarButtonItem item)
			return "(flyout button not found)";
		return string.IsNullOrEmpty(item.AccessibilityLabel) ? "(no accessibility label)" : item.AccessibilityLabel;
#else
		return "(not implemented on this platform)";
#endif
	}

#if ANDROID
	static AndroidX.AppCompat.Widget.Toolbar? FindAndroidToolbar(Android.Views.View view)
	{
		if (view is AndroidX.AppCompat.Widget.Toolbar toolbar && toolbar.NavigationIcon is not null)
			return toolbar;
		if (view is Android.Views.ViewGroup group)
			for (int i = 0; i < group.ChildCount; i++)
				if (group.GetChildAt(i) is Android.Views.View child && FindAndroidToolbar(child) is { } found)
					return found;
		return null;
	}
#elif WINDOWS
	static Microsoft.UI.Xaml.Controls.Button? FindWindowsToggle(Microsoft.UI.Xaml.DependencyObject node)
	{
		if (node is Microsoft.UI.Xaml.Controls.Button button && button.Name == "TogglePaneButton")
			return button;
		for (int i = 0; i < Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(node); i++)
			if (FindWindowsToggle(Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(node, i)) is { } found)
				return found;
		return null;
	}
#endif
}
