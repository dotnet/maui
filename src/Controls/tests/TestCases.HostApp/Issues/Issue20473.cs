#if IOS
#nullable enable
using Microsoft.Maui.Controls.Handlers.Compatibility;
using Microsoft.Maui.Controls.PlatformConfiguration;
using UIKit;
using MauiModalPresentationStyle = Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific.UIModalPresentationStyle;

namespace Maui.Controls.Sample.Issues;

[Issue(IssueTracker.Github, 20473, "PageSheet swipe dismissal does not notify the modal page delegate", PlatformAffected.iOS)]
public class Issue20473 : ContentPage
{
	readonly Label _status;
	int _dismissCount;

	public Issue20473()
	{
		_status = new Label
		{
			AutomationId = "Issue20473Status",
			Text = "DidDismiss: 0; ModalStack: 0"
		};

		var openButton = new Button
		{
			AutomationId = "Issue20473OpenSheet",
			Text = "Open PageSheet"
		};
		openButton.Clicked += OpenSheet;

		Content = new VerticalStackLayout
		{
			Padding = new Thickness(24),
			Children = { openButton, _status }
		};
	}

	async void OpenSheet(object? sender, EventArgs e)
	{
		_dismissCount = 0;
		var sheet = new Issue20473Sheet(() =>
		{
			_dismissCount++;
			UpdateStatus();
		});
		Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific.Page.SetModalPresentationStyle(
			sheet.On<iOS>(), MauiModalPresentationStyle.PageSheet);

		var window = Window ?? throw new InvalidOperationException("The issue page must be attached to a window.");
		window.ModalPopped += OnModalPopped;
		await Navigation.PushModalAsync(sheet);
		UpdateStatus();

		void OnModalPopped(object? source, ModalPoppedEventArgs args)
		{
			if (args.Modal != sheet)
				return;

			window.ModalPopped -= OnModalPopped;
			UpdateStatus();
		}
	}

	void UpdateStatus() => _status.Text = $"DidDismiss: {_dismissCount}; ModalStack: {Navigation.ModalStack.Count}";
}

public class Issue20473Sheet : NavigationPage
{
	readonly Action _onDismiss;
	UIAdaptivePresentationControllerDelegate? _dismissObserver;

	public Issue20473Sheet(Action onDismiss) : base(new ContentPage
	{
		Title = "Swipe down to dismiss",
		Content = new Label
		{
			AutomationId = "Issue20473SheetContent",
			Text = "Swipe down from here to dismiss the sheet",
			Margin = new Thickness(24, 16)
		}
	})
	{
		_onDismiss = onDismiss;
	}

	internal void InstallDismissObserver(UIPresentationController presentation)
	{
		_dismissObserver = new Issue20473DismissObserver(_onDismiss);
		presentation.Delegate = _dismissObserver;
	}

	sealed class Issue20473DismissObserver : UIAdaptivePresentationControllerDelegate
	{
		readonly Action _onDismiss;

		public Issue20473DismissObserver(Action onDismiss) => _onDismiss = onDismiss;

		public override void DidDismiss(UIPresentationController presentationController) => _onDismiss();
	}
}

public class Issue20473NavigationRenderer : NavigationRenderer
{
	public override void ViewDidLoad()
	{
		base.ViewDidLoad();

		if (Element is Issue20473Sheet sheet && PresentationController is { } presentation)
			sheet.InstallDismissObserver(presentation);
	}
}
#endif
