#nullable disable
using System.Runtime.CompilerServices;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Controls.Handlers;

namespace Microsoft.Maui.Controls.Shapes
{
	/// <summary>
	/// A shape that draws a straight line between two points.
	/// </summary>
	[ElementHandler(typeof(LineHandler))]
	public sealed partial class Line : Shape, IShape
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="Line"/> class.
		/// </summary>
		public Line() : base()
		{
		}

		public Line(double x1, double y1, double x2, double y2) : this()
		{
			X1 = x1;
			Y1 = y1;
			X2 = x2;
			Y2 = y2;
		}

		/// <summary>Bindable property for <see cref="X1"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty X1Property =
			BindableProperty<double>.CreateCompatible(nameof(X1), typeof(Line), 0.0d);

		/// <summary>Bindable property for <see cref="Y1"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty Y1Property =
			BindableProperty<double>.CreateCompatible(nameof(Y1), typeof(Line), 0.0d);

		/// <summary>Bindable property for <see cref="X2"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty X2Property =
			BindableProperty<double>.CreateCompatible(nameof(X2), typeof(Line), 0.0d);

		/// <summary>Bindable property for <see cref="Y2"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty Y2Property =
			BindableProperty<double>.CreateCompatible(nameof(Y2), typeof(Line), 0.0d);

		/// <summary>
		/// Gets or sets the x-coordinate of the line's start point. This is a bindable property.
		/// </summary>
		public double X1
		{
			set { SetValue((BindableProperty<double>)X1Property, value); }
			get { return GetValue((BindableProperty<double>)X1Property); }
		}

		/// <summary>
		/// Gets or sets the y-coordinate of the line's start point. This is a bindable property.
		/// </summary>
		public double Y1
		{
			set { SetValue((BindableProperty<double>)Y1Property, value); }
			get { return GetValue((BindableProperty<double>)Y1Property); }
		}

		/// <summary>
		/// Gets or sets the x-coordinate of the line's end point. This is a bindable property.
		/// </summary>
		public double X2
		{
			set { SetValue((BindableProperty<double>)X2Property, value); }
			get { return GetValue((BindableProperty<double>)X2Property); }
		}

		/// <summary>
		/// Gets or sets the y-coordinate of the line's end point. This is a bindable property.
		/// </summary>
		public double Y2
		{
			set { SetValue((BindableProperty<double>)Y2Property, value); }
			get { return GetValue((BindableProperty<double>)Y2Property); }
		}

		// Not a Controls mapper remap: custom IShapeView handlers only know the Core Shape key, so redraw through it.
		protected override void OnPropertyChanged([CallerMemberName] string propertyName = null)
		{
			base.OnPropertyChanged(propertyName);

			if (propertyName == X1Property.PropertyName ||
				propertyName == Y1Property.PropertyName ||
				propertyName == X2Property.PropertyName ||
				propertyName == Y2Property.PropertyName)
				Handler?.UpdateValue(nameof(IShapeView.Shape));
		}

		public override PathF GetPath()
		{
			var path = new PathF();

			path.MoveTo((float)X1, (float)Y1);
			path.LineTo((float)X2, (float)Y2);

			return path;
		}
	}
}
