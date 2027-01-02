#nullable disable
using Microsoft.Maui.Devices;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls.Shapes
{
	/// <summary>
	/// Represents the geometry of an ellipse or circle.
	/// </summary>
	public class EllipseGeometry : Geometry
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="EllipseGeometry"/> class.
		/// </summary>
		public EllipseGeometry()
		{

		}

		/// <summary>
		/// Initializes a new instance of the <see cref="EllipseGeometry"/> class with the specified center point and radii.
		/// </summary>
		/// <param name="center">The center point of the ellipse.</param>
		/// <param name="radiusX">The x-radius of the ellipse.</param>
		/// <param name="radiusY">The y-radius of the ellipse.</param>
		public EllipseGeometry(Point center, double radiusX, double radiusY)
		{
			Center = center;
			RadiusX = radiusX;
			RadiusY = radiusY;
		}

		/// <summary>Bindable property for <see cref="Center"/>.</summary>
		[BindableProperty<Point>]
		public static readonly BindableProperty CenterProperty =
			BindableProperty<Point>.CreateCompatible(nameof(Center), typeof(EllipseGeometry), new Point());

		/// <summary>Bindable property for <see cref="RadiusX"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty RadiusXProperty =
			BindableProperty<double>.CreateCompatible(nameof(RadiusX), typeof(EllipseGeometry), 0.0);

		/// <summary>Bindable property for <see cref="RadiusY"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty RadiusYProperty =
			BindableProperty<double>.CreateCompatible(nameof(RadiusY), typeof(EllipseGeometry), 0.0);

		/// <summary>
		/// Gets or sets the center point of the ellipse. This is a bindable property.
		/// </summary>
		public Point Center
		{
			set { SetValue((BindableProperty<Point>)CenterProperty, value); }
			get { return GetValue((BindableProperty<Point>)CenterProperty); }
		}

		/// <summary>
		/// Gets or sets the x-radius of the ellipse. This is a bindable property.
		/// </summary>
		public double RadiusX
		{
			set { SetValue((BindableProperty<double>)RadiusXProperty, value); }
			get { return GetValue((BindableProperty<double>)RadiusXProperty); }
		}

		/// <summary>
		/// Gets or sets the y-radius of the ellipse. This is a bindable property.
		/// </summary>
		public double RadiusY
		{
			set { SetValue((BindableProperty<double>)RadiusYProperty, value); }
			get { return GetValue((BindableProperty<double>)RadiusYProperty); }
		}

		public override void AppendPath(PathF path)
		{
			var centerX = (float)Center.X;
			var centerY = (float)Center.Y;

			var radiusX = (float)RadiusX;
			var radiusY = (float)RadiusY;

			path.AppendEllipse(centerX - radiusX, centerY - radiusY, radiusX * 2f, radiusY * 2f);
		}
	}
}
