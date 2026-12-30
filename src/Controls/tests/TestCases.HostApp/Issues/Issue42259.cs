namespace Maui.Controls.Sample.Issues;

[Issue(IssueTracker.Github, 42259, "Entry with TapGestureRecognizer remains interactive", PlatformAffected.Android)]
public class Issue42259 : ContentPage
{
	int _tapCount;

	public Issue42259()
	{
		var entry = new Entry
		{
			AutomationId = "Issue42259Entry",
			Text = "very long text, very long text, very long text, very long text"
		};

		var tapCountLabel = new Label
		{
			AutomationId = "Issue42259TapCount",
			Text = "Entry tap count: 0"
		};

		var tapGesture = new TapGestureRecognizer();
		tapGesture.Tapped += OnEntryTapped;
		entry.GestureRecognizers.Add(tapGesture);

		var switchControl = new Switch
		{
			AutomationId = "Issue42259Switch",
			HorizontalOptions = LayoutOptions.Start
		};

		var switchTapCountLabel = new Label
		{
			AutomationId = "Issue42259SwitchTapCount",
			Text = "Switch tap count: 0"
		};

		var switchStatusLabel = new Label
		{
			AutomationId = "Issue42259SwitchStatus",
			Text = "Switch: Off"
		};
		switchControl.Toggled += (_, e) => switchStatusLabel.Text = e.Value ? "Switch: On" : "Switch: Off";

		int switchTapCount = 0;
		var switchTapGesture = new TapGestureRecognizer();
		switchTapGesture.Tapped += (_, _) => switchTapCountLabel.Text = $"Switch tap count: {++switchTapCount}";
		switchControl.GestureRecognizers.Add(switchTapGesture);

		Content = new VerticalStackLayout
		{
			Padding = 24,
			Spacing = 12,
			Children =
			{
				new Label
				{
					Text = "Tap the Entry, then edit its text. The tap count should increase and the Entry should remain interactive."
				},
				entry,
				tapCountLabel,
				switchControl,
				switchTapCountLabel,
				switchStatusLabel
			}
		};

		_tapCountLabel = tapCountLabel;
	}

	readonly Label _tapCountLabel;

	void OnEntryTapped(object sender, TappedEventArgs e)
	{
		_tapCountLabel.Text = $"Entry tap count: {++_tapCount}";
	}
}
