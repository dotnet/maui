using System;
using System.Numerics;

namespace Microsoft.Maui.Graphics
{
	public class ShapeDrawable : IDrawable
#if ANDROID
		, Platform.IDirectDrawable
#endif
	{
#if ANDROID
		// Subclasses may reimplement IDrawable.Draw and use blend modes.
		bool Platform.IDirectDrawable.CanDrawDirectly => GetType() == typeof(ShapeDrawable);
#endif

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

			PathF? path = GetPath(shape, rect);

			if (path == null)
				return;

			ApplyTransform(path);

			var origin = RenderingBounds?.Location ?? default;
			// Draw fill first, then stroke on top to ensure stroke is fully visible
			DrawFillPath(canvas, rect, path, origin);
			DrawStrokePath(canvas, path, origin);
		}

#if WINDOWS
		// Windows doesn't draw reusable paths, because its canvas keeps device-dependent geometry with the path it draws.
		static PathF? GetPath(IShape shape, RectF bounds) => shape.PathForBounds(bounds);
#else
		PathF? GetPath(IShape shape, RectF bounds)
		{
			// A reusable path is only drawn, as long as there's no render transform to apply to it.
			if (RenderTransform is null && shape is IShapeWithReusablePath shapeWithReusablePath)
				return shapeWithReusablePath.GetReusablePathForBounds(bounds);

			return shape.PathForBounds(bounds);
		}
#endif

		void DrawStrokePath(ICanvas canvas, RectF dirtyRect, PathF path)
		{
			if (ShapeView == null || ShapeView.Shape == null || ShapeView.StrokeThickness <= 0)
				return;

			var stroke = ShapeView.Stroke;
			if (stroke == null)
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

			// Set Stroke
			// TODO: Add Paint support for Stroke in Microsoft.Maui.Graphics for Windows
			canvas.StrokeColor = stroke.ToColor();

			// Set StrokeLineCap
			var strokeLineCap = ShapeView.StrokeLineCap;
			canvas.StrokeLineCap = strokeLineCap;

			// Set StrokeLineJoin
			var strokeLineJoin = ShapeView.StrokeLineJoin;
			canvas.StrokeLineJoin = strokeLineJoin;

			// Set StrokeDashPattern
			var strokeDashPattern = ShapeView.StrokeDashPattern;
			canvas.StrokeDashPattern = strokeDashPattern;

			// Set StrokeDashOffset	
			var strokeDashOffset = ShapeView.StrokeDashOffset;
			canvas.StrokeDashOffset = strokeDashOffset;

			// Set StrokeMiterLimit
			var strokeMiterLimit = ShapeView.StrokeMiterLimit;
			canvas.MiterLimit = strokeMiterLimit;

			// Use SetFillPaint to configure gradient state (shader/CGGradient)
			// which PlatformDrawPath will apply to the stroke rendering.
			// Use path.Bounds so the gradient maps to the shape geometry,
			// not the full dirty rect (which would misalign gradients on
			// shapes that don't fill the entire view).
			canvas.SetFillPaint(stroke, path.Bounds);
			canvas.DrawPath(path);

			canvas.RestoreState();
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

			// Set Fill
			var fillPaint = GetFillPaint(ShapeView);

			if (fillPaint != null)
				canvas.SetFillPaint(fillPaint, dirtyRect);

			canvas.FillPath(path);

			canvas.RestoreState();
		}

#if ANDROID
		// Only passed to the canvas, which reads its color right away.
		SolidPaint? _solidFill;

		Paint? GetFillPaint(IShapeView shapeView)
		{
			// A plain color fill would otherwise need a new paint whenever the color changes.
			if (shapeView is IShapeViewWithSolidFill { SolidFillColor: { } color })
			{
				var paint = _solidFill ??= new SolidPaint();
				paint.Color = color;
				return paint;
			}

			return shapeView.Fill ?? shapeView.Background;
		}
#else
		static Paint? GetFillPaint(IShapeView shapeView) => shapeView.Fill ?? shapeView.Background;
#endif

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