#nullable enable
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls
{
	public partial class TimePicker : IInputBorderElement
	{
		/// <summary>Bindable property for <see cref="Stroke"/>.</summary>
		[BindableProperty<Brush>]
		public static readonly BindableProperty StrokeProperty = InputBorderElement.StrokeProperty;

		/// <summary>Bindable property for <see cref="StrokeThickness"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty StrokeThicknessProperty = InputBorderElement.StrokeThicknessProperty;

		/// <summary>Bindable property for <see cref="CornerRadius"/>.</summary>
		[BindableProperty<CornerRadius>]
		public static readonly BindableProperty CornerRadiusProperty = InputBorderElement.CornerRadiusProperty;

		/// <summary>
		/// Gets or sets the brush used to draw the border of the control. This is a bindable property.
		/// </summary>
		/// <remarks>
		/// The default, <see langword="null"/>, keeps the platform border color. Setting this, <see cref="StrokeThickness"/>
		/// or <see cref="CornerRadius"/> replaces the native border, underline and focus line with a border drawn by .NET MAUI;
		/// to restyle the border per state (for example when focused), set it from a visual state.
		/// </remarks>
		public Brush? Stroke
		{
			get => GetValue((BindableProperty<Brush?>)StrokeProperty);
			set => SetValue((BindableProperty<Brush?>)StrokeProperty, value);
		}

		/// <summary>
		/// Gets or sets the thickness of the border of the control, in device-independent units. This is a bindable property.
		/// </summary>
		/// <remarks>
		/// The default, -1, keeps the platform border. A value of 0 removes the native border, underline and focus line
		/// entirely. When the border is replaced (see <see cref="Stroke"/>) and this is not set, a thickness of 1 is used
		/// on Android and iOS, and the theme thickness on Windows.
		/// </remarks>
		public double StrokeThickness
		{
			get => GetValue((BindableProperty<double>)StrokeThicknessProperty);
			set => SetValue((BindableProperty<double>)StrokeThicknessProperty, value);
		}

		/// <summary>
		/// Gets or sets the radius of each corner of the border and the background of the control. This is a bindable property.
		/// </summary>
		/// <remarks>
		/// The default, a radius of -1, keeps the platform corners. The background is clipped to the corners.
		/// In XAML a single value (<c>"8"</c>) sets every corner and four values (<c>"8,8,0,0"</c>) set the top-left,
		/// top-right, bottom-left and bottom-right corners.
		/// </remarks>
		public CornerRadius CornerRadius
		{
			get => GetValue((BindableProperty<CornerRadius>)CornerRadiusProperty);
			set => SetValue((BindableProperty<CornerRadius>)CornerRadiusProperty, value);
		}

		InputBorderStrokeObserver? IInputBorderElement.StrokeObserver { get; set; }

		Paint? IInputBorder.Stroke => InputBorderElement.GetStrokePaint(Stroke);

		double? IInputBorder.StrokeThickness => InputBorderElement.GetStrokeThickness(StrokeThickness);

		CornerRadius? IInputBorder.CornerRadius => InputBorderElement.GetCornerRadius(CornerRadius);
	}
}
