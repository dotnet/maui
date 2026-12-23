#nullable enable
using Microsoft.Maui.Graphics;
using Microsoft.UI.Xaml.Controls;

namespace Microsoft.Maui.Platform
{
	/// <summary>
	/// Applies <see cref="IInputBorder"/> to the WinUI controls behind Entry and Editor (TextBox),
	/// Picker (ComboBox), DatePicker (CalendarDatePicker) and TimePicker (TimePicker).
	/// </summary>
	/// <remarks>
	/// The control templates switch BorderBrush and BorderThickness from theme resources in their
	/// visual states (pointer over, focused, pressed, disabled), so setting the properties directly would be
	/// undone on the first state change. Instead the theme resource keys are overridden in the control's own
	/// resources, the same way <see cref="ButtonExtensions"/> does. Unset members remove the keys again,
	/// restoring the theme look. Corner radius is not changed by any visual state, so it is set directly.
	/// </remarks>
	internal static class InputBorderExtensions
	{
		internal static void UpdateInputBorderStroke(this Control platformView, IInputBorder border)
		{
			var keys = GetResourceKeys(platformView);

			if (keys is null)
				return;

			var brush = border.GetStroke()?.ToPlatform();

			if (brush is null)
				platformView.Resources.RemoveKeys(keys.Stroke);
			else
				platformView.Resources.SetValueForAllKey(keys.Stroke, brush);

			platformView.RefreshThemeResources();
		}

		internal static void UpdateInputBorderStrokeThickness(this Control platformView, IInputBorder border)
		{
			var keys = GetResourceKeys(platformView);

			if (keys is null)
				return;

			var thickness = border.GetStrokeThickness();

			if (thickness is double value)
				platformView.Resources.SetValueForAllKey(keys.StrokeThickness, WinUIHelpers.CreateThickness(value));
			else
				platformView.Resources.RemoveKeys(keys.StrokeThickness);

			platformView.RefreshThemeResources();
		}

		internal static void UpdateInputBorderCornerRadius(this Control platformView, IInputBorder border)
		{
			var radius = border.GetCornerRadius();

			if (radius is CornerRadius value)
			{
				platformView.CornerRadius = new UI.Xaml.CornerRadius(value.TopLeft, value.TopRight, value.BottomRight, value.BottomLeft);
			}
			else
			{
				// Back to the style's ControlCornerRadius.
				platformView.ClearValue(Control.CornerRadiusProperty);
			}
		}

		static InputBorderResourceKeys? GetResourceKeys(Control platformView) =>
			platformView switch
			{
				TextBox => TextBoxKeys,
				ComboBox => ComboBoxKeys,
				CalendarDatePicker => CalendarDatePickerKeys,
				TimePicker => TimePickerKeys,
				_ => null,
			};

		static readonly InputBorderResourceKeys TextBoxKeys = new(
			Stroke: new[]
			{
				"TextControlBorderBrush",
				"TextControlBorderBrushPointerOver",
				"TextControlBorderBrushFocused",
				"TextControlBorderBrushDisabled",
			},
			StrokeThickness: new[]
			{
				"TextControlBorderThemeThickness",
				// The focused state thickens the bottom edge into the accent "focus underline".
				"TextControlBorderThemeThicknessFocused",
			});

		static readonly InputBorderResourceKeys ComboBoxKeys = new(
			Stroke: new[]
			{
				"ComboBoxBorderBrush",
				"ComboBoxBorderBrushPointerOver",
				"ComboBoxBorderBrushPressed",
				"ComboBoxBorderBrushDisabled",
			},
			StrokeThickness: new[]
			{
				"ComboBoxBorderThemeThickness",
			});

		static readonly InputBorderResourceKeys CalendarDatePickerKeys = new(
			Stroke: new[]
			{
				"CalendarDatePickerBorderBrush",
				"CalendarDatePickerBorderBrushPointerOver",
				"CalendarDatePickerBorderBrushPressed",
				"CalendarDatePickerBorderBrushDisabled",
			},
			StrokeThickness: new[]
			{
				"CalendarDatePickerBorderThemeThickness",
			});

		// The WinUI TimePicker style shares its normal-state border resources with DatePicker.
		static readonly InputBorderResourceKeys TimePickerKeys = new(
			Stroke: new[]
			{
				"DatePickerButtonBorderBrush",
				"TimePickerButtonBorderBrushPointerOver",
				"TimePickerButtonBorderBrushPressed",
				"TimePickerButtonBorderBrushDisabled",
			},
			StrokeThickness: new[]
			{
				"DatePickerBorderThemeThickness",
			});

		sealed record InputBorderResourceKeys(string[] Stroke, string[] StrokeThickness);
	}
}
