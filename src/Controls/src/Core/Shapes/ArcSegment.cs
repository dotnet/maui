#nullable disable
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Graphics.Converters;

namespace Microsoft.Maui.Controls.Shapes
{
	/// <summary>
	/// Represents a path segment that draws an elliptical arc between two points.
	/// </summary>
	public class ArcSegment : PathSegment
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="ArcSegment"/> class.
		/// </summary>
		public ArcSegment()
		{

		}

		/// <summary>
		/// Initializes a new instance of the <see cref="ArcSegment"/> class with the specified arc parameters.
		/// </summary>
		/// <param name="point">The endpoint of the arc.</param>
		/// <param name="size">The x- and y-radius of the arc.</param>
		/// <param name="rotationAngle">The rotation angle of the ellipse in degrees.</param>
		/// <param name="sweepDirection">The direction in which the arc is drawn.</param>
		/// <param name="isLargeArc">Whether the arc should be greater than 180 degrees.</param>
		public ArcSegment(Point point, Size size, double rotationAngle, SweepDirection sweepDirection, bool isLargeArc)
		{
			Point = point;
			Size = size;
			RotationAngle = rotationAngle;
			SweepDirection = sweepDirection;
			IsLargeArc = isLargeArc;
		}

		/// <summary>Bindable property for <see cref="Point"/>.</summary>
		[BindableProperty<Point>]
		public static readonly BindableProperty PointProperty =
			BindableProperty<Point>.CreateCompatible(nameof(Point), typeof(ArcSegment), new Point(0, 0));

		/// <summary>Bindable property for <see cref="Size"/>.</summary>
		[BindableProperty<Size>]
		public static readonly BindableProperty SizeProperty =
			BindableProperty<Size>.CreateCompatible(nameof(Size), typeof(ArcSegment), new Size(0, 0));

		/// <summary>Bindable property for <see cref="RotationAngle"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty RotationAngleProperty =
			BindableProperty<double>.CreateCompatible(nameof(RotationAngle), typeof(ArcSegment), 0.0);

		/// <summary>Bindable property for <see cref="SweepDirection"/>.</summary>
		[BindableProperty<SweepDirection>]
		public static readonly BindableProperty SweepDirectionProperty =
			BindableProperty<SweepDirection>.CreateCompatible(nameof(SweepDirection), typeof(ArcSegment), SweepDirection.CounterClockwise);

		/// <summary>Bindable property for <see cref="IsLargeArc"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty IsLargeArcProperty =
			BindableProperty<bool>.CreateCompatible(nameof(IsLargeArc), typeof(ArcSegment), false);

		/// <summary>
		/// Gets or sets the endpoint of the arc. This is a bindable property.
		/// </summary>
		public Point Point
		{
			set { SetValue((BindableProperty<Point>)PointProperty, value); }
			get { return GetValue((BindableProperty<Point>)PointProperty); }
		}

		/// <summary>
		/// Gets or sets the x- and y-radius of the arc. This is a bindable property.
		/// </summary>
		[System.ComponentModel.TypeConverter(typeof(SizeTypeConverter))]
		public Size Size
		{
			set { SetValue((BindableProperty<Size>)SizeProperty, value); }
			get { return GetValue((BindableProperty<Size>)SizeProperty); }
		}

		/// <summary>
		/// Gets or sets the rotation angle of the ellipse in degrees. This is a bindable property.
		/// </summary>
		public double RotationAngle
		{
			set { SetValue((BindableProperty<double>)RotationAngleProperty, value); }
			get { return GetValue((BindableProperty<double>)RotationAngleProperty); }
		}

		/// <summary>
		/// Gets or sets the direction in which the arc is drawn (clockwise or counterclockwise). This is a bindable property.
		/// </summary>
		public SweepDirection SweepDirection
		{
			set { SetValue((BindableProperty<SweepDirection>)SweepDirectionProperty, value); }
			get { return GetValue((BindableProperty<SweepDirection>)SweepDirectionProperty); }
		}

		/// <summary>
		/// Gets or sets whether the arc should be greater than 180 degrees. This is a bindable property.
		/// </summary>
		public bool IsLargeArc
		{
			set { SetValue((BindableProperty<bool>)IsLargeArcProperty, value); }
			get { return GetValue((BindableProperty<bool>)IsLargeArcProperty); }
		}
	}
}
