#nullable enable
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// Marks the controls that share the <see cref="InputBorderElement"/> bindable properties.
	/// </summary>
	interface IInputBorderElement
	{
	}

	/// <summary>
	/// The bindable properties behind <see cref="IInputBorder"/>, shared by <see cref="Entry"/>, <see cref="Editor"/>,
	/// <see cref="Picker"/>, <see cref="DatePicker"/> and <see cref="TimePicker"/>.
	/// </summary>
	/// <remarks>
	/// The defaults are sentinels that mean "not set", so that a control keeps its native border until one of the
	/// properties is given a value: <see langword="null"/> for the stroke, -1 for the thickness and a radius of -1 for
	/// the corners. Setting a property back to its default restores the native look.
	/// </remarks>
	static class InputBorderElement
	{
		/// <summary>The default (unset) value of <see cref="StrokeThicknessProperty"/>.</summary>
		public const double DefaultStrokeThickness = -1d;

		/// <summary>The default (unset) value of <see cref="CornerRadiusProperty"/>.</summary>
		public static readonly CornerRadius DefaultCornerRadius = new(-1d);

		/// <summary>Bindable property for the input border stroke.</summary>
		[BindableProperty<Brush>]
		public static readonly BindableProperty StrokeProperty =
			BindableProperty<Brush?>.CreateCompatible(nameof(IInputBorder.Stroke), typeof(IInputBorderElement), null);

		/// <summary>Bindable property for the input border stroke thickness.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty StrokeThicknessProperty =
			BindableProperty<double>.CreateCompatible(nameof(IInputBorder.StrokeThickness), typeof(IInputBorderElement), DefaultStrokeThickness);

		/// <summary>Bindable property for the input border corner radius.</summary>
		[BindableProperty<CornerRadius>]
		public static readonly BindableProperty CornerRadiusProperty =
			BindableProperty<CornerRadius>.CreateCompatible(nameof(IInputBorder.CornerRadius), typeof(IInputBorderElement), DefaultCornerRadius);

		/// <summary>Converts the stroke brush for <see cref="IInputBorder.Stroke"/>; an empty brush means "not set".</summary>
		public static Paint? GetStrokePaint(Brush? stroke)
		{
			if (stroke is null || stroke.IsEmpty)
				return null;

			return stroke;
		}

		/// <summary>Converts the thickness for <see cref="IInputBorder.StrokeThickness"/>; a negative value means "not set".</summary>
		public static double? GetStrokeThickness(double strokeThickness) =>
			strokeThickness >= 0 ? strokeThickness : null;

		/// <summary>Converts the radius for <see cref="IInputBorder.CornerRadius"/>; a negative corner means "not set".</summary>
		public static CornerRadius? GetCornerRadius(CornerRadius cornerRadius)
		{
			if (cornerRadius.TopLeft < 0 || cornerRadius.TopRight < 0 || cornerRadius.BottomLeft < 0 || cornerRadius.BottomRight < 0)
				return null;

			return cornerRadius;
		}
	}
}
