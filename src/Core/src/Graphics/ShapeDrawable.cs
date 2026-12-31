using System;
using System.Numerics;

namespace Microsoft.Maui.Graphics
{
	public class ShapeDrawable : IDrawable
	{
		WeakReference<IShapeView>? _shapeView;
		public ShapeDrawable()
		{

		}

		public ShapeDrawable(IShapeView? shape)
		{
			UpdateShapeView(shape);
		}

		internal IShapeView? ShapeView
		{
			get => _shapeView is not null && _shapeView.TryGetTarget(out var d) ? d : null;
			set
			{
				if (value is null)
				{
					_shapeView = null;
					return;
				}

				_shapeView = new(value);
			}
		}

		internal WindingMode WindingMode { get; set; }
		internal Matrix3x2? RenderTransform { get; set; }
		internal RectF? DrawingBounds { get; set; }
		internal RectF? RenderingBounds { get; set; }
#if ANDROID
		internal RectF? ShadowBounds { get; set; }
#endif

		public void UpdateShapeView(IShapeView? shape)
		{
			ShapeView = shape;
		}

		public void UpdateWindingMode(WindingMode windingMode)
		{
			WindingMode = windingMode;
		}

		public void UpdateRenderTransform(Matrix3x2? renderTransform)
		{
			RenderTransform = renderTransform;
		}

		public void Draw(ICanvas canvas, RectF dirtyRect)
		{
			var rect = DrawingBounds ?? dirtyRect;

			IShape? shape = ShapeView?.Shape;

			if (shape == null)
				return;

			PathF? path = shape.PathForBounds(rect);

			if (path == null)
				return;

			ApplyTransform(path);

			var origin = RenderingBounds?.Location ?? default;
			// Draw fill first, then stroke on top to ensure stroke is fully visible
			DrawFillPath(canvas, rect, path, origin);
			DrawStrokePath(canvas, path, origin);
		}

		void DrawStrokePath(ICanvas canvas, PathF path, PointF origin)
		{
			if (ShapeView == null || ShapeView.Shape == null || ShapeView.StrokeThickness <= 0 || ShapeView.Stroke == null)
				return;

			canvas.SaveState();
			try
			{
				ApplyRenderingOffset(canvas, origin);

				canvas.StrokeSize = (float)ShapeView.StrokeThickness;
				var stroke = ShapeView.Stroke;
				// TODO: Add Paint support for Stroke in Microsoft.Maui.Graphics for Windows
				canvas.StrokeColor = stroke.ToColor();
				canvas.StrokeLineCap = ShapeView.StrokeLineCap;
				canvas.StrokeLineJoin = ShapeView.StrokeLineJoin;
				canvas.StrokeDashPattern = ShapeView.StrokeDashPattern;
				canvas.StrokeDashOffset = ShapeView.StrokeDashOffset;
				canvas.MiterLimit = ShapeView.StrokeMiterLimit;

				// Map a stroke gradient to the shape geometry rather than the full dirty rect.
				canvas.SetFillPaint(stroke, path.Bounds);
				canvas.DrawPath(path);
			}
			finally
			{
				canvas.RestoreState();
			}
		}

		void DrawFillPath(ICanvas canvas, RectF dirtyRect, PathF path, PointF origin)
		{
			if (ShapeView == null || ShapeView.Shape == null)
				return;

			canvas.SaveState();
			try
			{
				ApplyRenderingOffset(canvas, origin);
				canvas.FillColor = Colors.Transparent;
				ClipPath(canvas, path);

				var fillPaint = ShapeView.Fill ?? ShapeView.Background;
				if (fillPaint != null)
					canvas.SetFillPaint(fillPaint, dirtyRect);

				canvas.FillPath(path);
			}
			finally
			{
				canvas.RestoreState();
			}
		}

		static void ApplyRenderingOffset(ICanvas canvas, PointF origin)
		{
			if (origin.X != 0 || origin.Y != 0)
				canvas.Translate(-origin.X, -origin.Y);
		}

		void ClipPath(ICanvas canvas, PathF path)
		{
			canvas.ClipPath(path, WindingMode);
		}

		void ApplyTransform(PathF path)
		{
			if (RenderTransform == null)
				return;

			path.Transform(RenderTransform.Value);
		}
	}
}