#if WINDOWS
using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using Windows.System;
using NativeSlider = Microsoft.UI.Xaml.Controls.Slider;

namespace Maui.Controls.Sample.Issues;

[Issue(IssueTracker.Github, 41645, "Stepped Slider handles routed Down input on Windows", PlatformAffected.UWP)]
public class Issue41645 : ContentPage
{
	public Issue41645()
	{
		var source = new Slider(0, 10, 9);
		var slider = new Slider(0, 10, 9) { StepSize = 3, AutomationId = "SteppedSlider" };
		slider.SetBinding(Slider.ValueProperty, new Binding(nameof(Slider.Value), mode: BindingMode.TwoWay, source: source));
		var status = new Label { AutomationId = "KeyResult" };
		var focus = new Button { AutomationId = "FocusSlider", Text = "Focus slider at 9" };
		var reportKey = new KeyEventHandler(ReportKey);
		focus.Clicked += (_, _) =>
		{
			if (slider.Handler?.PlatformView is not NativeSlider native)
				throw new InvalidOperationException("The slider has no Windows platform view.");

			native.RemoveHandler(UIElement.PreviewKeyDownEvent, reportKey);
			native.AddHandler(UIElement.PreviewKeyDownEvent, reportKey, handledEventsToo: true);
			source.Value = 9;
			status.Text = native.Focus(FocusState.Programmatic)
				? FormatSelection(native, "Ready")
				: "Slider did not receive focus";
		};
		Content = new VerticalStackLayout { focus, slider, status };

		void ReportKey(object sender, KeyRoutedEventArgs args)
		{
			if (args.Key == VirtualKey.Down && sender is NativeSlider native)
				status.Text = FormatSelection(native, args.Handled ? "Handled" : "Unhandled");
		}

		string FormatSelection(NativeSlider native, string state) =>
			string.Create(CultureInfo.InvariantCulture, $"{state}: {native.Value}, {slider.Value}, {source.Value}");
	}
}
#endif
