using Microsoft.Maui.Graphics;
using Microsoft.Maui.Graphics.Platform;

namespace Microsoft.Maui.Platform
{
	public static class ShapeViewExtensions
	{
		public static void UpdateShape(this PlatformGraphicsView platformView, IShapeView shapeView)
		{
			// Reuse the drawable that already draws this shape, reset to how a new one starts.
			if (platformView.Drawable is ShapeDrawable shapeDrawable &&
				shapeDrawable.GetType() == typeof(ShapeDrawable) &&
				shapeDrawable.ShapeView == shapeView)
			{
				shapeDrawable.UpdateWindingMode(default);
				shapeDrawable.UpdateRenderTransform(null);
				platformView.Invalidate();
				return;
			}

			platformView.Drawable = new ShapeDrawable(shapeView);
		}

		public static void InvalidateShape(this PlatformGraphicsView platformView, IShapeView shapeView)
		{
			platformView.Invalidate();
		}
	}
}