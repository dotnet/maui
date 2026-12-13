#nullable disable
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls.Handlers
{
	public partial class PathHandler
	{
		public static void MapShape(IShapeViewHandler handler, Path path)
		{
			handler.PlatformView?.UpdatePath(path);
			handler.UpdateValue(nameof(Path.RenderTransform));
		}

		public static void MapData(IShapeViewHandler handler, Path path)
		{
			handler.PlatformView?.UpdatePath(path);
			handler.UpdateValue(nameof(Path.RenderTransform));
		}

		public static void MapRenderTransform(IShapeViewHandler handler, Path path)
		{
			IDrawable drawable = handler.PlatformView?.Drawable;

			if (drawable == null)
				return;

			if (drawable is ShapeDrawable shapeDrawable)
			{
				Matrix? matrix = path.RenderTransform?.Value;

				shapeDrawable.UpdateRenderTransform(matrix?.ToMatrix3X2());
			}

			handler.UpdateValue(nameof(IViewHandler.ContainerView));
			if (handler is PathHandler pathHandler && ((IView)path).Frame is { Width: > 0, Height: > 0 } frame)
				pathHandler.PlatformArrange(frame);
			handler.PlatformView?.Superview?.SetNeedsLayout();

			handler.PlatformView?.InvalidateShape(path);
		}
	}
}