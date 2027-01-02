#nullable disable
namespace Microsoft.Maui.Controls.Shapes
{
	/// <summary>
	/// A transform that combines multiple transform operations (scale, skew, rotate, translate) into a single transform.
	/// </summary>
	public sealed class CompositeTransform : Transform
	{
		/// <summary>Bindable property for <see cref="CenterX"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty CenterXProperty =
			BindableProperty<double>.CreateCompatible(nameof(CenterX), typeof(CompositeTransform), 0.0,
				propertyChanged: OnTransformPropertyChanged);

		/// <summary>Bindable property for <see cref="CenterY"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty CenterYProperty =
			BindableProperty<double>.CreateCompatible(nameof(CenterY), typeof(CompositeTransform), 0.0,
				propertyChanged: OnTransformPropertyChanged);

		/// <summary>Bindable property for <see cref="ScaleX"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty ScaleXProperty =
			BindableProperty<double>.CreateCompatible(nameof(ScaleX), typeof(CompositeTransform), 1.0, propertyChanged: OnTransformPropertyChanged);

		/// <summary>Bindable property for <see cref="ScaleY"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty ScaleYProperty =
			BindableProperty<double>.CreateCompatible(nameof(ScaleY), typeof(CompositeTransform), 1.0,
				propertyChanged: OnTransformPropertyChanged);

		/// <summary>Bindable property for <see cref="SkewX"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty SkewXProperty =
			BindableProperty<double>.CreateCompatible(nameof(SkewX), typeof(CompositeTransform), 0.0,
				propertyChanged: OnTransformPropertyChanged);

		/// <summary>Bindable property for <see cref="SkewY"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty SkewYProperty =
			BindableProperty<double>.CreateCompatible(nameof(SkewY), typeof(CompositeTransform), 0.0,
				propertyChanged: OnTransformPropertyChanged);

		/// <summary>Bindable property for <see cref="Rotation"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty RotationProperty =
			BindableProperty<double>.CreateCompatible(nameof(Rotation), typeof(CompositeTransform), 0.0,
				propertyChanged: OnTransformPropertyChanged);

		/// <summary>Bindable property for <see cref="TranslateX"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty TranslateXProperty =
			BindableProperty<double>.CreateCompatible(nameof(TranslateX), typeof(CompositeTransform), 0.0,
				propertyChanged: OnTransformPropertyChanged);

		/// <summary>Bindable property for <see cref="TranslateY"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty TranslateYProperty =
			BindableProperty<double>.CreateCompatible(nameof(TranslateY), typeof(CompositeTransform), 0.0,
				propertyChanged: OnTransformPropertyChanged);

		/// <summary>
		/// Gets or sets the x-coordinate of the center point for all transforms. This is a bindable property.
		/// </summary>
		public double CenterX
		{
			set { SetValue((BindableProperty<double>)CenterXProperty, value); }
			get { return GetValue((BindableProperty<double>)CenterXProperty); }
		}

		/// <summary>
		/// Gets or sets the y-coordinate of the center point for all transforms. This is a bindable property.
		/// </summary>
		public double CenterY
		{
			set { SetValue((BindableProperty<double>)CenterYProperty, value); }
			get { return GetValue((BindableProperty<double>)CenterYProperty); }
		}

		/// <summary>
		/// Gets or sets the x-axis scale factor. This is a bindable property.
		/// </summary>
		public double ScaleX
		{
			set { SetValue((BindableProperty<double>)ScaleXProperty, value); }
			get { return GetValue((BindableProperty<double>)ScaleXProperty); }
		}

		/// <summary>
		/// Gets or sets the y-axis scale factor. This is a bindable property.
		/// </summary>
		public double ScaleY
		{
			set { SetValue((BindableProperty<double>)ScaleYProperty, value); }
			get { return GetValue((BindableProperty<double>)ScaleYProperty); }
		}

		/// <summary>
		/// Gets or sets the x-axis skew angle, in degrees. This is a bindable property.
		/// </summary>
		public double SkewX
		{
			set { SetValue((BindableProperty<double>)SkewXProperty, value); }
			get { return GetValue((BindableProperty<double>)SkewXProperty); }
		}

		/// <summary>
		/// Gets or sets the y-axis skew angle, in degrees. This is a bindable property.
		/// </summary>
		public double SkewY
		{
			set { SetValue((BindableProperty<double>)SkewYProperty, value); }
			get { return GetValue((BindableProperty<double>)SkewYProperty); }
		}

		/// <summary>
		/// Gets or sets the rotation angle, in degrees. This is a bindable property.
		/// </summary>
		public double Rotation
		{
			set { SetValue((BindableProperty<double>)RotationProperty, value); }
			get { return GetValue((BindableProperty<double>)RotationProperty); }
		}

		/// <summary>
		/// Gets or sets the x-axis translation offset. This is a bindable property.
		/// </summary>
		public double TranslateX
		{
			set { SetValue((BindableProperty<double>)TranslateXProperty, value); }
			get { return GetValue((BindableProperty<double>)TranslateXProperty); }
		}

		/// <summary>
		/// Gets or sets the y-axis translation offset. This is a bindable property.
		/// </summary>
		public double TranslateY
		{
			set { SetValue((BindableProperty<double>)TranslateYProperty, value); }
			get { return GetValue((BindableProperty<double>)TranslateYProperty); }
		}

		static void OnTransformPropertyChanged(BindableObject bindable, double oldValue, double newValue)
		{
			(bindable as CompositeTransform).OnTransformPropertyChanged();
		}

		void OnTransformPropertyChanged()
		{
			TransformGroup xformGroup = new TransformGroup
			{
				Children =
				{
					new TranslateTransform
					{
						X = -CenterX,
						Y = -CenterY
					},
					new ScaleTransform
					{
						ScaleX = ScaleX,
						ScaleY = ScaleY
					},
					new SkewTransform
					{
						AngleX = SkewX,
						AngleY = SkewY
					},
					new RotateTransform
					{
						Angle = Rotation
					},
					new TranslateTransform
					{
						X = CenterX,
						Y = CenterY
					},
					new TranslateTransform
					{
						X = TranslateX,
						Y = TranslateY
					}
				}
			};

			Value = xformGroup.Value;
		}
	}
}