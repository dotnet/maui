namespace Maui.Controls.Sample.Issues;

[Issue(IssueTracker.Github, 27111, "Tap gesture on a read-only Entry", PlatformAffected.iOS | PlatformAffected.macOS)]
public class Issue27111 : ContentPage
{
	const string ReadOnlyEntryGesturesSwitch = "Microsoft.Maui.RuntimeFeature.EnableReadOnlyEntryGestures";

	public Issue27111()
	{
		var status = new Label { AutomationId = "ReadOnlyEntryStatus", Text = "Taps: 0; Focused: False" };
		var layout = new VerticalStackLayout { Padding = 20, Children = { status } };
		Content = layout;

		layout.Loaded += AddEntry;

		void AddEntry(object sender, EventArgs args)
		{
			layout.Loaded -= AddEntry;
			var tapCount = 0;
			var wasFocused = false;
			var entry = new Entry
			{
				AutomationId = "ReadOnlyEntry",
				Text = "Tap this read-only Entry",
				IsReadOnly = true
			};
			entry.Focused += (_, _) =>
			{
				wasFocused = true;
				UpdateStatus();
			};
			entry.GestureRecognizers.Add(new TapGestureRecognizer
			{
				Command = new Command(() =>
				{
					tapCount++;
					UpdateStatus();
				})
			});

			AppContext.TryGetSwitch(ReadOnlyEntryGesturesSwitch, out bool previous);
			AppContext.SetSwitch(ReadOnlyEntryGesturesSwitch, true);
			try
			{
				layout.Add(entry);
			}
			finally
			{
				AppContext.SetSwitch(ReadOnlyEntryGesturesSwitch, previous);
			}

			void UpdateStatus() =>
				status.Text = $"Taps: {tapCount}; Focused: {wasFocused || entry.IsFocused}";
		}
	}
}
