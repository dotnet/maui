#nullable disable
using System;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Controls.Handlers;

namespace Microsoft.Maui.Controls.Shapes
{
	/// <summary>
	/// A <see cref="Shape"/> that draws a rectangle, optionally with rounded corners via <see cref="RadiusX"/> and <see cref="RadiusY"/>.
	/// </summary>
	[ElementHandler(typeof(RectangleHandler))]
	public sealed partial class Rectangle : Shape, IShape, INativeShape
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="Rectangle"/> class.
		/// </summary>
		public Rectangle() : base()
		{
		}

		private protected override Stretch DefaultAspect => Stretch.Fill;

		/// <summary>Bindable property for <see cref="RadiusX"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty RadiusXProperty =
			BindableProperty<double>.CreateCompatible(nameof(RadiusX), typeof(Rectangle), 0.0d);

		/// <summary>Bindable property for <see cref="RadiusY"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty RadiusYProperty =
			BindableProperty<double>.CreateCompatible(nameof(RadiusY), typeof(Rectangle), 0.0d);

		/// <summary>
		/// Gets or sets the x-axis radius used to round the corners of the rectangle. This is a bindable property.
		/// </summary>
		public double RadiusX
		{
			set { SetValue((BindableProperty<double>)RadiusXProperty, value); }
			get { return GetValue((BindableProperty<double>)RadiusXProperty); }
		}

		/// <summary>
		/// Gets or sets the y-axis radius used to round the corners of the rectangle. This is a bindable property.
		/// </summary>
		public double RadiusY
		{
			set { SetValue((BindableProperty<double>)RadiusYProperty, value); }
			get { return GetValue((BindableProperty<double>)RadiusYProperty); }
		}

		// Not a Controls mapper remap: custom IShapeView handlers only know the Core Shape key, so redraw through it.
		protected override void OnPropertyChanged([CallerMemberName] string propertyName = null)
		{
			base.OnPropertyChanged(propertyName);

			if (propertyName == RadiusXProperty.PropertyName ||
				propertyName == RadiusYProperty.PropertyName)
				Handler?.UpdateValue(nameof(IShapeView.Shape));
		}

		bool INativeShape.TryGetNativeShape(out NativeShapeKind kind, out float cornerRadius, out float strokeThickness)
		{
			cornerRadius = 0;
			// Rounded rectangles use the inner path rules of other shapes, so only plain ones are native.
			if (CanUseNativeShape && RadiusX == 0 && RadiusY == 0)
			{
				kind = NativeShapeKind.Rectangle;
				strokeThickness = (float)StrokeThickness;
				return true;
			}

			kind = NativeShapeKind.None;
			strokeThickness = 0;
			return false;
		}

		public override PathF GetPath()
		{
			return GetPath(GetPathStrokeInset());
		}

		internal override PathF GetPath(double strokeInset) =>
			CreatePath(WidthForPathComputation, HeightForPathComputation, strokeInset, Math.Max(RadiusX, RadiusY));

		internal static PathF CreatePath(double width, double height, double strokeInset, double radius)
		{
			var path = new PathF();

			float x = (float)strokeInset / 2;
			float y = (float)strokeInset / 2;
			float w = (float)(width - strokeInset);
			float h = (float)(height - strokeInset);
			float cornerRadius = (float)radius;

			// TODO: Create specific Path taking into account RadiusX and RadiusY
			if (cornerRadius == 0)
			{
				// AppendRoundedRectangle will slash the corners even for cornerRadius = 0
				// so in that case we use AppendRectangle instead
				path.AppendRectangle(x, y, w, h);
			}
			else
			{
				path.AppendRoundedRectangle(x, y, w, h, cornerRadius);
			}

			return path;
		}
	}
}