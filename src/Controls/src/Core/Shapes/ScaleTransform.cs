#nullable disable
namespace Microsoft.Maui.Controls.Shapes
{
	/// <summary>
	/// A transform that scales an element horizontally and/or vertically from a specified center point.
	/// </summary>
	public class ScaleTransform : Transform
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="ScaleTransform"/> class with default values.
		/// </summary>
		public ScaleTransform()
		{

		}

		/// <summary>
		/// Initializes a new instance of the <see cref="ScaleTransform"/> class with the specified scale factors.
		/// </summary>
		/// <param name="scaleX">The horizontal scale factor.</param>
		/// <param name="scaleY">The vertical scale factor.</param>
		public ScaleTransform(double scaleX, double scaleY)
		{
			ScaleX = scaleX;
			ScaleY = scaleY;
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="ScaleTransform"/> class with the specified scale factors and center point.
		/// </summary>
		/// <param name="scaleX">The horizontal scale factor.</param>
		/// <param name="scaleY">The vertical scale factor.</param>
		/// <param name="centerX">The x-coordinate of the scale center point.</param>
		/// <param name="centerY">The y-coordinate of the scale center point.</param>
		public ScaleTransform(double scaleX, double scaleY, double centerX, double centerY)
		{
			ScaleX = scaleX;
			ScaleY = scaleY;
			CenterX = centerX;
			CenterY = centerY;
		}

		/// <summary>Bindable property for <see cref="ScaleX"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty ScaleXProperty =
			BindableProperty<double>.CreateCompatible(nameof(ScaleX), typeof(ScaleTransform), 1.0,
				propertyChanged: OnTransformPropertyChanged);

		/// <summary>Bindable property for <see cref="ScaleY"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty ScaleYProperty =
			BindableProperty<double>.CreateCompatible(nameof(ScaleY), typeof(ScaleTransform), 1.0,
				propertyChanged: OnTransformPropertyChanged);

		/// <summary>Bindable property for <see cref="CenterX"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty CenterXProperty =
			BindableProperty<double>.CreateCompatible(nameof(CenterX), typeof(ScaleTransform), 0.0,
				propertyChanged: OnTransformPropertyChanged);

		/// <summary>Bindable property for <see cref="CenterY"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty CenterYProperty =
			BindableProperty<double>.CreateCompatible(nameof(CenterY), typeof(ScaleTransform), 0.0,
				propertyChanged: OnTransformPropertyChanged);

		/// <summary>
		/// Gets or sets the horizontal scale factor. Default is 1.0. This is a bindable property.
		/// </summary>
		public double ScaleX
		{
			set { SetValue((BindableProperty<double>)ScaleXProperty, value); }
			get { return GetValue((BindableProperty<double>)ScaleXProperty); }
		}

		/// <summary>
		/// Gets or sets the vertical scale factor. Default is 1.0. This is a bindable property.
		/// </summary>
		public double ScaleY
		{
			set { SetValue((BindableProperty<double>)ScaleYProperty, value); }
			get { return GetValue((BindableProperty<double>)ScaleYProperty); }
		}

		/// <summary>
		/// Gets or sets the x-coordinate of the scale origin. Default is 0. This is a bindable property.
		/// </summary>
		public double CenterX
		{
			set { SetValue((BindableProperty<double>)CenterXProperty, value); }
			get { return GetValue((BindableProperty<double>)CenterXProperty); }
		}

		/// <summary>
		/// Gets or sets the y-coordinate of the scale origin. Default is 0. This is a bindable property.
		/// </summary>
		public double CenterY
		{
			set { SetValue((BindableProperty<double>)CenterYProperty, value); }
			get { return GetValue((BindableProperty<double>)CenterYProperty); }
		}

		static void OnTransformPropertyChanged(BindableObject bindable, double oldValue, double newValue)
		{
			(bindable as ScaleTransform).OnTransformPropertyChanged();
		}

		void OnTransformPropertyChanged()
		{
			Value = new Matrix(ScaleX, 0, 0, ScaleY, CenterX * (1 - ScaleX), CenterY * (1 - ScaleY));
		}
	}
}