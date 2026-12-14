using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// The geometry of the <see cref="Rectangle"/> that <see cref="Border.StrokeShape"/> creates by default, for borders
	/// that only need to draw it. Unlike that Rectangle, it isn't an element, so borders can share it.
	/// </summary>
	sealed class DefaultStrokeShape : IShapeWithStroke, INativeShape, IVersionedShape
	{
		static readonly DefaultStrokeShape s_default = new(strokeThickness: 1);
		static readonly DefaultStrokeShape s_withoutStrokeThickness = new(strokeThickness: 0);

		readonly double _strokeThickness;

		DefaultStrokeShape(double strokeThickness) => _strokeThickness = strokeThickness;

		/// <summary>Gets the geometry of a default Rectangle, or of one whose StrokeThickness is 0.</summary>
		internal static DefaultStrokeShape Get(bool withoutStrokeThickness) =>
			withoutStrokeThickness ? s_withoutStrokeThickness : s_default;

		// It never changes.
		int IVersionedShape.Version => 0;

		PathF IShape.PathForBounds(Rect bounds) => PathForBounds(bounds, includeStroke: false);

		PathF IShapeWithStroke.PathForBounds(Rect bounds, bool includeStroke) => PathForBounds(bounds, includeStroke);

		// The same path as an unarranged default Rectangle: it has no Stroke, so only an included stroke insets it,
		// and its Aspect is Fill.
		PathF PathForBounds(Rect bounds, bool includeStroke)
		{
			var strokeInset = includeStroke ? _strokeThickness : 0;
			var path = Rectangle.CreatePath(bounds.Width, bounds.Height, strokeInset, radius: 0);

			Shape.TransformPathForBounds(path, bounds, strokeInset, Stretch.Fill);

			return path;
		}

		bool INativeShape.TryGetNativeShape(out NativeShapeKind kind, out float cornerRadius, out float strokeThickness)
		{
			kind = NativeShapeKind.Rectangle;
			cornerRadius = 0;
			strokeThickness = (float)_strokeThickness;
			return true;
		}
	}
}
