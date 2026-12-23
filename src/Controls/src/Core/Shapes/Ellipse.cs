#nullable disable
using System;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;

namespace Microsoft.Maui.Controls.Shapes
{
	/// <summary>
	/// A shape that draws an ellipse or circle.
	/// </summary>
	[ElementHandler(typeof(ShapeViewHandler))]
	public sealed partial class Ellipse : Shape, IShape, INativeShape
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="Ellipse"/> class.
		/// </summary>
		public Ellipse() : base()
		{
		}

		private protected override Stretch DefaultAspect => Stretch.Fill;

		// Not a Controls mapper remap: custom IShapeView handlers only know the Core Shape key, so redraw through it.
		protected override void OnPropertyChanged([CallerMemberName] string propertyName = null)
		{
			base.OnPropertyChanged(propertyName);

			if (propertyName == XProperty.PropertyName ||
				propertyName == YProperty.PropertyName ||
				propertyName == WidthProperty.PropertyName ||
				propertyName == HeightProperty.PropertyName)
			{
				Handler?.UpdateValue(nameof(IShapeView.Shape));
			}
		}

		bool INativeShape.TryGetNativeShape(out NativeShapeKind kind, out float cornerRadius, out float strokeThickness)
		{
			cornerRadius = 0;
			if (CanUseNativeShape)
			{
				kind = NativeShapeKind.Ellipse;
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

		internal override PathF GetPath(double strokeInset)
		{
			var width = WidthForPathComputation;
			var height = HeightForPathComputation;

			var path = new PathF();

			float x = (float)strokeInset / 2;
			float y = (float)strokeInset / 2;
			float w = (float)(width - strokeInset);
			float h = (float)(height - strokeInset);

			path.AppendEllipse(x, y, w, h);

			return path;
		}
	}
}