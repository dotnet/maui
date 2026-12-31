#nullable enable
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Graphics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;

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
	/// resources, the same way <see cref="ButtonExtensions"/> does. Only members that are set change anything:
	/// the values they replace are kept and put back when the member is unset again, so a control that never sets
	/// them keeps the theme's (or a custom handler's) border untouched. Corner radius is not changed by any visual state, so it is set directly.
	/// </remarks>
	internal static class InputBorderExtensions
	{
		// What each control looked like before a border member overrode it, so that clearing the member puts back
		// exactly that (a value from the theme, a custom handler or platform code) rather than always the theme's.
		static readonly ConditionalWeakTable<Control, InputBorderState> States = new();

		internal static void UpdateInputBorderStroke(this Control platformView, IInputBorder border)
		{
			var keys = GetResourceKeys(platformView);

			if (keys is null)
				return;

			var brush = border.GetDrawableStroke()?.ToPlatform();
			var state = GetState(platformView, brush is not null);

			if (state is null)
				return;

			if (brush is null)
			{
				if (state.Stroke is null)
					return;

				platformView.Resources.Restore(state.Stroke);
				state.Stroke = null;
			}
			else
			{
				state.Stroke ??= platformView.Resources.Capture(keys.Stroke);
				platformView.Resources.SetValueForAllKey(keys.Stroke, brush);
			}

			platformView.RefreshThemeResources();
		}

		internal static void UpdateInputBorderStrokeThickness(this Control platformView, IInputBorder border)
		{
			var keys = GetResourceKeys(platformView);

			if (keys is null)
				return;

			var thickness = border.GetStrokeThickness();
			var state = GetState(platformView, thickness is not null);

			if (state is null)
				return;

			if (thickness is double value)
			{
				state.StrokeThickness ??= platformView.Resources.Capture(keys.StrokeThickness);
				platformView.Resources.SetValueForAllKey(keys.StrokeThickness, WinUIHelpers.CreateThickness(value));
			}
			else
			{
				if (state.StrokeThickness is null)
					return;

				platformView.Resources.Restore(state.StrokeThickness);
				state.StrokeThickness = null;
			}

			platformView.RefreshThemeResources();
		}

		internal static void UpdateInputBorderCornerRadius(this Control platformView, IInputBorder border)
		{
			var radius = border.GetCornerRadius();
			var state = GetState(platformView, radius is not null);

			if (state is null)
				return;

			if (radius is CornerRadius value)
			{
				if (!state.HasCornerRadius)
				{
					state.CornerRadius = platformView.ReadLocalValue(Control.CornerRadiusProperty);
					state.HasCornerRadius = true;
				}

				platformView.CornerRadius = new UI.Xaml.CornerRadius(value.TopLeft, value.TopRight, value.BottomRight, value.BottomLeft);
			}
			else if (state.HasCornerRadius)
			{
				var previous = state.CornerRadius;
				state.CornerRadius = null;
				state.HasCornerRadius = false;

				if (previous is BindingExpression expression)
					platformView.SetBinding(Control.CornerRadiusProperty, expression.ParentBinding);
				else if (previous is null || previous == DependencyProperty.UnsetValue)
					platformView.ClearValue(Control.CornerRadiusProperty);
				else
					platformView.SetValue(Control.CornerRadiusProperty, previous);
			}
		}

		// Unset members on a control that never had a border have nothing to restore, so no state is created for them.
		static InputBorderState? GetState(Control platformView, bool overriding)
		{
			if (States.TryGetValue(platformView, out var state))
				return state;

			if (!overriding)
				return null;

			state = new InputBorderState();
			States.Add(platformView, state);
			return state;
		}

		static KeyValuePair<string, object?>[] Capture(this UI.Xaml.ResourceDictionary resources, string[] keys)
		{
			var values = new KeyValuePair<string, object?>[keys.Length];

			for (int i = 0; i < keys.Length; i++)
				values[i] = new(keys[i], null);

			// WinRT's Keys.Contains delegates to HasKey, which can resolve theme resources.
			foreach (var (key, value) in resources)
			{
				if (key is not string resourceKey)
					continue;

				var index = System.Array.IndexOf(keys, resourceKey);
				if (index >= 0)
					values[index] = new(resourceKey, value);
			}

			return values;
		}

		static void Restore(this UI.Xaml.ResourceDictionary resources, KeyValuePair<string, object?>[] values)
		{
			foreach (var (key, value) in values)
			{
				if (value is null)
					resources.Remove(key);
				else
					resources[key] = value;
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

		sealed class InputBorderState
		{
			// The control's own values for the overridden resource keys, null where it had none.
			public KeyValuePair<string, object?>[]? Stroke { get; set; }

			public KeyValuePair<string, object?>[]? StrokeThickness { get; set; }

			// The local CornerRadius value (UnsetValue when there was none), valid while HasCornerRadius is set.
			public object? CornerRadius { get; set; }

			public bool HasCornerRadius { get; set; }
		}
	}
}
