namespace Maui.Controls.Sample.Issues;

[Issue(IssueTracker.Github, 13647, "Clear selection in an open Picker", PlatformAffected.iOS | PlatformAffected.macOS | PlatformAffected.UWP)]
public class Issue13647 : ContentPage
{
	public Issue13647()
	{
		var selection = new Selection();
		var picker = new Picker
		{
			AutomationId = "ClearablePicker",
			IsClearButtonVisible = true,
			Items = { "One", "Two" },
			WidthRequest = 240,
			HorizontalOptions = LayoutOptions.Start
		};
		picker.SetBinding(Picker.SelectedIndexProperty,
			new Binding(nameof(Selection.Index), BindingMode.TwoWay, source: selection));

		var status = new Label { AutomationId = "PickerSelectionStatus" };
		void UpdateStatus()
		{
			var text = $"{picker.IsOpen}:{picker.SelectedIndex}:{picker.SelectedItem ?? "none"}:{selection.Index}";
#if WINDOWS
			if (picker.Handler?.PlatformView is Microsoft.UI.Xaml.Controls.ComboBox native)
				text += $":{native.SelectedIndex}";
#endif
			status.Text = text;
		}

#if WINDOWS
		picker.HandlerChanged += (_, _) => UpdateStatus();
#endif
		picker.PropertyChanged += (_, e) =>
		{
			if (e.PropertyName is nameof(Picker.IsOpen) or nameof(Picker.SelectedIndex) or nameof(Picker.SelectedItem))
				UpdateStatus();
		};
		selection.PropertyChanged += (_, _) => UpdateStatus();
		UpdateStatus();

		Content = new Grid
		{
			Padding = 20,
			Children =
			{
				new Button
				{
					AutomationId = "OutsidePicker",
					Text = "Outside",
					HorizontalOptions = LayoutOptions.End,
					VerticalOptions = LayoutOptions.Start
				},
				new VerticalStackLayout
				{
					Margin = new Thickness(0, 80, 0, 0),
					Spacing = 12,
					Children = { picker, status }
				}
			}
		};
	}

	sealed class Selection : BindableObject
	{
		int _index = 1;

		public int Index
		{
			get => _index;
			set
			{
				if (_index == value)
					return;
				_index = value;
				OnPropertyChanged();
			}
		}
	}
}
