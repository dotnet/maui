#if ANDROID || IOS || MACCATALYST
using System;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls.Handlers
{
	public partial class PathHandler
	{
		static PathHandler()
		{
			Mapper.AppendToMapping(nameof(IShapeView.StrokeThickness), (handler, _) => handler.UpdateValue(nameof(Path.RenderTransform)));
			Mapper.AppendToMapping(nameof(IShapeView.StrokeMiterLimit), (handler, _) => handler.UpdateValue(nameof(Path.RenderTransform)));
		}

		public override bool NeedsContainer =>
			VirtualView is Path { RenderTransform: not null } || base.NeedsContainer;

		public override void PlatformArrange(Rect frame)
		{
			if (PlatformView?.Drawable is ShapeDrawable drawable)
			{
				drawable.DrawingBounds = null;
				drawable.RenderingBounds = null;
				if (VirtualView is Path { RenderTransform: { } transform } path && frame.Width > 0 && frame.Height > 0)
				{
					var drawingBounds = new Rect(0, 0, frame.Width, frame.Height);
					var geometry = ((IShape)path).PathForBounds(drawingBounds);
					geometry.Transform(transform.Value.ToMatrix3X2());
					var bounds = geometry.Bounds;
					var strokeExtent = path.Stroke is null ? 0 : path.StrokeThickness * Math.Max(1, path.StrokeMiterLimit);
					var left = Math.Min(0, bounds.Left - strokeExtent);
					var top = Math.Min(0, bounds.Top - strokeExtent);
					var right = Math.Max(frame.Width, bounds.Right + strokeExtent);
					var bottom = Math.Max(frame.Height, bounds.Bottom + strokeExtent);
					if (double.IsFinite(left) && double.IsFinite(top) && double.IsFinite(right) && double.IsFinite(bottom))
					{
						drawable.DrawingBounds = new RectF(0, 0, (float)frame.Width, (float)frame.Height);
						drawable.RenderingBounds = new RectF((float)left, (float)top, (float)(right - left), (float)(bottom - top));
					}
				}
			}

			// The wrapper keeps layout, transforms, background and explicit clipping at the
			// original size. Only its drawing surface expands to include transformed geometry.
			base.PlatformArrange(frame);
		}
	}
}
#endif
