#nullable disable
using System;

namespace Microsoft.Maui.Controls.Shapes
{
	/// <summary>
	/// A transform that skews (shears) an element by the specified angles.
	/// </summary>
	public class SkewTransform : Transform
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="SkewTransform"/> class.
		/// </summary>
		public SkewTransform()
		{

		}

		/// <summary>
		/// Initializes a new instance of the <see cref="SkewTransform"/> class with the specified skew angles.
		/// </summary>
		/// <param name="angleX">The x-axis skew angle in degrees.</param>
		/// <param name="angleY">The y-axis skew angle in degrees.</param>
		public SkewTransform(double angleX, double angleY)
		{
			AngleX = angleX;
			AngleY = angleY;
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="SkewTransform"/> class with the specified skew angles and center point.
		/// </summary>
		/// <param name="angleX">The x-axis skew angle in degrees.</param>
		/// <param name="angleY">The y-axis skew angle in degrees.</param>
		/// <param name="centerX">The x-coordinate of the skew center point.</param>
		/// <param name="centerY">The y-coordinate of the skew center point.</param>
		public SkewTransform(double angleX, double angleY, double centerX, double centerY)
		{
			AngleX = angleX;
			AngleY = angleY;
			CenterX = centerX;
			CenterY = centerY;
		}

		/// <summary>Bindable property for <see cref="AngleX"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty AngleXProperty =
			BindableProperty<double>.CreateCompatible(nameof(AngleX), typeof(SkewTransform), 0.0,
				propertyChanged: OnTransformPropertyChanged);

		/// <summary>Bindable property for <see cref="AngleY"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty AngleYProperty =
			BindableProperty<double>.CreateCompatible(nameof(AngleY), typeof(SkewTransform), 0.0,
				propertyChanged: OnTransformPropertyChanged);

		/// <summary>Bindable property for <see cref="CenterX"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty CenterXProperty =
			BindableProperty<double>.CreateCompatible(nameof(CenterX), typeof(SkewTransform), 0.0,
				propertyChanged: OnTransformPropertyChanged);

		/// <summary>Bindable property for <see cref="CenterY"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty CenterYProperty =
			BindableProperty<double>.CreateCompatible(nameof(CenterY), typeof(SkewTransform), 0.0,
				propertyChanged: OnTransformPropertyChanged);

		/// <summary>
		/// Gets or sets the x-axis skew angle in degrees. This is a bindable property.
		/// </summary>
		public double AngleX
		{
			set { SetValue((BindableProperty<double>)AngleXProperty, value); }
			get { return GetValue((BindableProperty<double>)AngleXProperty); }
		}

		/// <summary>
		/// Gets or sets the y-axis skew angle in degrees. This is a bindable property.
		/// </summary>
		public double AngleY
		{
			set { SetValue((BindableProperty<double>)AngleYProperty, value); }
			get { return GetValue((BindableProperty<double>)AngleYProperty); }
		}

		/// <summary>
		/// Gets or sets the x-coordinate of the skew origin. This is a bindable property.
		/// </summary>
		public double CenterX
		{
			set { SetValue((BindableProperty<double>)CenterXProperty, value); }
			get { return GetValue((BindableProperty<double>)CenterXProperty); }
		}

		/// <summary>
		/// Gets or sets the y-coordinate of the skew origin. This is a bindable property.
		/// </summary>
		public double CenterY
		{
			set { SetValue((BindableProperty<double>)CenterYProperty, value); }
			get { return GetValue((BindableProperty<double>)CenterYProperty); }
		}

		static void OnTransformPropertyChanged(BindableObject bindable, double oldValue, double newValue)
		{
			(bindable as SkewTransform).OnTransformPropertyChanged();
		}

		void OnTransformPropertyChanged()
		{
			double radiansX = Math.PI * AngleX / 180;
			double radiansY = Math.PI * AngleY / 180;
			double tanX = Math.Tan(radiansX);
			double tanY = Math.Tan(radiansY);

			Value = new Matrix(1, tanY, tanX, 1, -CenterY * tanX, -CenterX * tanY);
		}
	}
}