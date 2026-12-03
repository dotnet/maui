using System;
using System.Numerics;
using Android.Content;
using Android.Graphics;
using Android.Text;
using Microsoft.Maui.Graphics.Platform.Text;
using Microsoft.Maui.Graphics.Text;

namespace Microsoft.Maui.Graphics.Platform
{
	public class PlatformCanvas : AbstractCanvas<PlatformCanvasState>, IBlurrableCanvas, IScaledPathCanvas
	{
		private Canvas _canvas;
		private Shader _shader;

		private Matrix _shaderMatrix;

		// Scratch objects reused by the drawing calls instead of creating a Java object for each call.
		private global::Android.Graphics.RectF _scratchRect;
		private global::Android.Graphics.Rect _scratchSourceRect;
		private Path _scratchPath;
		private global::Android.Graphics.Paint _imagePaint;
		private readonly PlatformCanvasStateService _stateService;

		// Subclasses can override how paths are drawn, and can reach the states and their Java paints through
		// CurrentState, so only PlatformCanvas itself reuses states and lets ScalingCanvas pass it unscaled paths.
		private readonly bool _isSubclass;

		// The Android path that every drawn, filled or clipped path is converted to. It's converted again
		// only when a different path, a changed path or a different scale is used.
		private Path _platformPath;
		private bool _platformPathIsValid;
		private WeakReference<PathF> _platformPathSource;
		private int _platformPathSourceVersion;
		private float _platformPathScaleX;
		private float _platformPathScaleY;
		private bool _platformPathIsEvenOdd;

		public PlatformCanvas(Context context = null)
			: base(CreateStateService(out var stateService), new PlatformStringSizeService())
		{
			_stateService = stateService;
			_isSubclass = GetType() != typeof(PlatformCanvas);
			DisplayScale = (context ?? global::Android.App.Application.Context)?.Resources?.DisplayMetrics?.Density ?? 1;
		}

		static PlatformCanvasStateService CreateStateService(out PlatformCanvasStateService stateService) =>
			stateService = new PlatformCanvasStateService();

		public override void Dispose()
		{
			_platformPathIsValid = false;
			_platformPath?.Dispose();
			_platformPath = null;
			_shaderMatrix?.Dispose();
			_shaderMatrix = null;
			_scratchRect?.Dispose();
			_scratchRect = null;
			_scratchSourceRect?.Dispose();
			_scratchSourceRect = null;
			_scratchPath?.Dispose();
			_scratchPath = null;
			_imagePaint?.Dispose();
			_imagePaint = null;
			_stateService.Dispose();
			base.Dispose();
		}

		private protected override void ReleaseState(PlatformCanvasState state)
		{
			if (state is not null && !_isSubclass)
				_stateService.ReleaseState(state);
			else
				base.ReleaseState(state);
		}

		global::Android.Graphics.RectF GetScratchRect(float left, float top, float right, float bottom)
		{
			var rect = _scratchRect ??= new global::Android.Graphics.RectF();
			rect.Set(left, top, right, bottom);
			return rect;
		}

		Path GetScratchPath()
		{
			var path = _scratchPath ??= new Path();
			path.Rewind();
			return path;
		}

		public Canvas Canvas
		{
			get => _canvas;
			set
			{
				_canvas = null;
				ResetState();
				_canvas = value;
			}
		}

		public override bool Antialias
		{
			set => CurrentState.AntiAlias = value;
		}

		protected override float PlatformStrokeSize
		{
			set => CurrentState.PlatformStrokeSize = value;
		}

		public override float MiterLimit
		{
			set => CurrentState.MiterLimit = value;
		}

		public override float Alpha
		{
			set => CurrentState.Alpha = value;
		}

		public override LineCap StrokeLineCap
		{
			set => CurrentState.StrokeLineCap = value;
		}

		public override LineJoin StrokeLineJoin
		{
			set => CurrentState.StrokeLineJoin = value;
		}

		public override Color StrokeColor
		{
			set => CurrentState.StrokeColor = value ?? Colors.Black;
		}

		public override Color FontColor
		{
			set => CurrentState.FontColor = value ?? Colors.Black;
		}

		public override IFont Font
		{
			set => CurrentState.Font = value;
		}

		public override float FontSize
		{
			set => CurrentState.FontSize = value;
		}

		public override Color FillColor
		{
			set => CurrentState.FillColor = value ?? Colors.White;
		}

		public override BlendMode BlendMode
		{
			set
			{
				/* todo: implement this
				CGBlendMode vBlendMode = CGBlendMode.Normal;

				switch (value)
				{
					case BlendMode.Clear:
						vBlendMode = CGBlendMode.Clear;
						break;
					case BlendMode.Color:
						vBlendMode = CGBlendMode.Color;
						break;
					case BlendMode.ColorBurn:
						vBlendMode = CGBlendMode.ColorBurn;
						break;
					case BlendMode.ColorDodge:
						vBlendMode = CGBlendMode.ColorDodge;
						break;
					case BlendMode.Copy:
						vBlendMode = CGBlendMode.Copy;
						break;
					case BlendMode.Darken:
						vBlendMode = CGBlendMode.Darken;
						break;
					case BlendMode.DestinationAtop:
						vBlendMode = CGBlendMode.DestinationAtop;
						break;
					case BlendMode.DestinationIn:
						vBlendMode = CGBlendMode.DestinationIn;
						break;
					case BlendMode.DestinationOut:
						vBlendMode = CGBlendMode.DestinationOut;
						break;
					case BlendMode.DestinationOver:
						vBlendMode = CGBlendMode.DestinationOver;
						break;
					case BlendMode.Difference:
						vBlendMode = CGBlendMode.Difference;
						break;
					case BlendMode.Exclusion:
						vBlendMode = CGBlendMode.Exclusion;
						break;
					case BlendMode.HardLight:
						vBlendMode = CGBlendMode.HardLight;
						break;
					case BlendMode.Hue:
						vBlendMode = CGBlendMode.Hue;
						break;
					case BlendMode.Lighten:
						vBlendMode = CGBlendMode.Lighten;
						break;
					case BlendMode.Luminosity:
						vBlendMode = CGBlendMode.Luminosity;
						break;
					case BlendMode.Multiply:
						vBlendMode = CGBlendMode.Multiply;
						break;
					case BlendMode.Normal:
						vBlendMode = CGBlendMode.Normal;
						break;
					case BlendMode.Overlay:
						vBlendMode = CGBlendMode.Overlay;
						break;
					case BlendMode.PlusDarker:
						vBlendMode = CGBlendMode.PlusDarker;
						break;
					case BlendMode.PlusLighter:
						vBlendMode = CGBlendMode.PlusLighter;
						break;
					case BlendMode.Saturation:
						vBlendMode = CGBlendMode.Saturation;
						break;
					case BlendMode.Screen:
						vBlendMode = CGBlendMode.Screen;
						break;
					case BlendMode.SoftLight:
						vBlendMode = CGBlendMode.SoftLight;
						break;
					case BlendMode.SourceAtop:
						vBlendMode = CGBlendMode.SourceAtop;
						break;
					case BlendMode.SourceIn:
						vBlendMode = CGBlendMode.SourceIn;
						break;
					case BlendMode.SourceOut:
						vBlendMode = CGBlendMode.SourceOut;
						break;
					case BlendMode.XOR:
						vBlendMode = CGBlendMode.XOR;
						break;
				}

				canvas.SetBlendMode(vBlendMode);*/

				//CurrentState.FillPaint.SetXfermode(new
			}
		}

		protected override void PlatformSetStrokeDashPattern(float[] strokePattern, float strokeDashOffset, float strokeSize)
		{
			CurrentState.SetStrokeDashPattern(strokePattern, strokeDashOffset, strokeSize);
		}

		public override void SetFillPaint(Paint paint, RectF rectangle)
		{
			if (paint == null)
				paint = Colors.White.AsPaint();

			if (_shader != null)
			{
				CurrentState.SetFillPaintShader(null);
				_shader.Dispose();
				_shader = null;
			}

			if (paint is SolidPaint solidPaint)
			{
				FillColor = solidPaint.Color;
			}
			else if (paint is LinearGradientPaint linearGradientPaint)
			{
				var colors = new int[linearGradientPaint.GradientStops.Length];
				var stops = new float[colors.Length];

				PaintGradientStop[] vStops = linearGradientPaint.GetSortedStops();

				for (int i = 0; i < vStops.Length; i++)
				{
					colors[i] = vStops[i].Color.MultiplyAlpha(CurrentState.Alpha).ToInt();
					stops[i] = vStops[i].Offset;
				}

				try
				{
					CurrentState.FillColor = Colors.White;

					float x1 = (float)(linearGradientPaint.StartPoint.X * rectangle.Width) + rectangle.X;
					float y1 = (float)(linearGradientPaint.StartPoint.Y * rectangle.Height) + rectangle.Y;

					float x2 = (float)(linearGradientPaint.EndPoint.X * rectangle.Width) + rectangle.X;
					float y2 = (float)(linearGradientPaint.EndPoint.Y * rectangle.Height) + rectangle.Y;

					_shader = new LinearGradient(x1, y1, x2, y2, colors, stops, Shader.TileMode.Clamp);
					CurrentState.SetFillPaintShader(_shader);
				}
				catch (Exception exc)
				{
					System.Diagnostics.Debug.WriteLine(exc);
					FillColor = linearGradientPaint.BlendStartAndEndColors();
				}
			}
			else if (paint is RadialGradientPaint radialGradientPaint)
			{
				var colors = new int[radialGradientPaint.GradientStops.Length];
				var stops = new float[colors.Length];

				PaintGradientStop[] vStops = radialGradientPaint.GetSortedStops();

				for (int i = 0; i < vStops.Length; i++)
				{
					colors[i] = vStops[i].Color.MultiplyAlpha(CurrentState.Alpha).ToInt();
					stops[i] = vStops[i].Offset;
				}

				float centerX = (float)(radialGradientPaint.Center.X * rectangle.Width) + rectangle.X;
				float centerY = (float)(radialGradientPaint.Center.Y * rectangle.Height) + rectangle.Y;
				float radius = (float)radialGradientPaint.Radius * Math.Max(rectangle.Height, rectangle.Width);

				if (radius == 0)
					radius = GeometryUtil.GetDistance(rectangle.Left, rectangle.Top, rectangle.Right, rectangle.Bottom);

				try
				{
					CurrentState.FillColor = Colors.White;
					_shader = new RadialGradient(centerX, centerY, radius, colors, stops, Shader.TileMode.Clamp);
					CurrentState.SetFillPaintShader(_shader);
				}
				catch (Exception exc)
				{
					System.Diagnostics.Debug.WriteLine(exc);
					FillColor = radialGradientPaint.BlendStartAndEndColors();
				}
			}
			else if (paint is PatternPaint patternPaint)
			{
				var bitmap = patternPaint.GetPatternBitmap(DisplayScale);

				if (bitmap != null)
				{
					try
					{
						CurrentState.FillColor = Colors.White;
						CurrentState.SetFillPaintFilterBitmap(true);

						_shader = new BitmapShader(bitmap, Shader.TileMode.Repeat, Shader.TileMode.Repeat);
						(_shaderMatrix ??= new Matrix()).Reset();
						_shaderMatrix.PreScale(CurrentState.ScaleX, CurrentState.ScaleY);
						_shader.SetLocalMatrix(_shaderMatrix);

						CurrentState.SetFillPaintShader(_shader);
					}
					catch (Exception exc)
					{
						System.Diagnostics.Debug.WriteLine(exc);
						FillColor = patternPaint.BackgroundColor;
					}
				}
				else
				{
					FillColor = patternPaint.BackgroundColor;
				}
			}
			else if (paint is ImagePaint imagePaint)
			{
				if (imagePaint.Image is PlatformImage image)
				{
					var bitmap = image.PlatformRepresentation;

					if (bitmap != null)
					{
						try
						{
							CurrentState.FillColor = Colors.White;
							CurrentState.SetFillPaintFilterBitmap(true);

							_shader = new BitmapShader(bitmap, Shader.TileMode.Repeat, Shader.TileMode.Repeat);
							(_shaderMatrix ??= new Matrix()).Reset();
							_shaderMatrix.PreScale(CurrentState.ScaleX, CurrentState.ScaleY);
							_shader.SetLocalMatrix(_shaderMatrix);

							CurrentState.SetFillPaintShader(_shader);
						}
						catch (Exception exc)
						{
							System.Diagnostics.Debug.WriteLine(exc);
							FillColor = paint.BackgroundColor;
						}
					}
					else
						FillColor = Colors.White;
				}
				else
				{
					FillColor = Colors.White;
				}
			}
			else
				FillColor = paint.BackgroundColor;

			//System.Diagnostics.Debug.WriteLine("Gradient Set To: "+aPaint.PaintType);
		}

		protected override void PlatformDrawLine(float x1, float y1, float x2, float y2)
		{
			//canvas.DrawLine (x1, y1, x2, y2, CurrentState.StrokePaintWithAlpha);

			var platformPath = GetScratchPath();
			platformPath.MoveTo(x1, y1);
			platformPath.LineTo(x2, y2);
			_canvas.DrawPath(platformPath, CurrentState.StrokePaintWithAlpha);
		}

		protected override void PlatformDrawArc(
			float x,
			float y,
			float width,
			float height,
			float startAngle,
			float endAngle,
			bool clockwise,
			bool closed)
		{
			while (startAngle < 0)
			{
				startAngle += 360;
			}

			while (endAngle < 0)
			{
				endAngle += 360;
			}

			var rectX = x;
			var rectY = y;
			var rectWidth = width;
			var rectHeight = height;

			float sweep = GeometryUtil.GetSweep(startAngle, endAngle, clockwise);

			var rect = GetScratchRect(rectX, rectY, rectX + rectWidth, rectY + rectHeight);

			startAngle *= -1;
			if (!clockwise)
			{
				sweep *= -1;
			}

			if (closed)
			{
				var platformPath = GetScratchPath();
				platformPath.AddArc(rect, startAngle, sweep);
				platformPath.Close();
				_canvas.DrawPath(platformPath, CurrentState.StrokePaintWithAlpha);
			}
			else
			{
				_canvas.DrawArc(rect, startAngle, sweep, false, CurrentState.StrokePaintWithAlpha);
			}
		}

		public override void FillArc(
			float x,
			float y,
			float width,
			float height,
			float startAngle,
			float endAngle,
			bool clockwise)
		{
			while (startAngle < 0)
			{
				startAngle += 360;
			}

			while (endAngle < 0)
			{
				endAngle += 360;
			}

			var sweep = GeometryUtil.GetSweep(startAngle, endAngle, clockwise);
			var rect = GetScratchRect(x, y, x + width, y + height);

			startAngle *= -1;
			if (!clockwise)
			{
				sweep *= -1;
			}

			_canvas.DrawArc(rect, startAngle, sweep, false, CurrentState.FillPaintWithAlpha);
		}

		protected override void PlatformDrawRectangle(float x, float y, float width, float height)
		{
			float rectX = 0, rectY = 0, rectWidth = 0, rectHeight = 0;

			float strokeSize = CurrentState.ScaledStrokeSize;
			if (strokeSize == 0)
				return;

			rectX = x;
			rectY = y;
			rectWidth = width;
			rectHeight = height;

			_canvas.DrawRect(rectX, rectY, rectX + rectWidth, rectY + rectHeight, CurrentState.StrokePaintWithAlpha);
		}

		public override void FillRectangle(float x, float y, float width, float height)
		{
			var rectX = x;
			var rectY = y;
			var rectWidth = width;
			var rectHeight = height;

			_canvas.DrawRect(rectX, rectY, rectX + rectWidth, rectY + rectHeight, CurrentState.FillPaintWithAlpha);
		}

		protected override void PlatformDrawRoundedRectangle(
			float x,
			float y,
			float width,
			float height,
			float aCornerRadius)
		{
			// These values work for a stroke location of center.
			float strokeSize = CurrentState.ScaledStrokeSize;

			var rectX = x;
			var rectY = y;
			var rectWidth = width;
			var rectHeight = height;
			var radius = aCornerRadius;

			var rect = GetScratchRect(rectX, rectY, rectX + rectWidth, rectY + rectHeight);
			_canvas.DrawRoundRect(rect, radius, radius, CurrentState.StrokePaintWithAlpha);
		}

		public override void FillRoundedRectangle(float x, float y, float width, float height, float aCornerRadius)
		{
			var rectX = x;
			var rectY = y;
			var rectWidth = width;
			var rectHeight = height;
			var radius = aCornerRadius;

			var rect = GetScratchRect(rectX, rectY, rectX + rectWidth, rectY + rectHeight);
			_canvas.DrawRoundRect(rect, radius, radius, CurrentState.FillPaintWithAlpha);
		}

		protected override void PlatformDrawEllipse(float x, float y, float width, float height)
		{
			// These values work for a stroke location of center.
			float strokeSize = CurrentState.ScaledStrokeSize;

			var rectX = x;
			var rectY = y;
			var rectWidth = width;
			var rectHeight = height;

			var rect = GetScratchRect(rectX, rectY, rectX + rectWidth, rectY + rectHeight);
			_canvas.DrawOval(rect, CurrentState.StrokePaintWithAlpha);
		}

		public override void FillEllipse(float x, float y, float width, float height)
		{
			/* todo: support gradients here */

			// These values work for a stroke location of center.
			var rectX = x;
			var rectY = y;
			var rectWidth = width;
			var rectHeight = height;

			var rect = GetScratchRect(rectX, rectY, rectX + rectWidth, rectY + rectHeight);
			_canvas.DrawOval(rect, CurrentState.FillPaintWithAlpha);
		}

		public override void SubtractFromClip(float x, float y, float width, float height)
		{
#pragma warning disable CS0618, CA1416, CA1422 // clipRect(Region.Op) method deprecated in API 26 https://developer.android.com/reference/android/graphics/Canvas#clipRect(float,%20float,%20float,%20float,%20android.graphics.Region.Op)
			_canvas.ClipRect(x, y, x + width, y + height, Region.Op.Difference);
#pragma warning restore CS0618, CA1416, CA1422 // clipRect(Region.Op) method deprecated
		}

		protected override void PlatformDrawPath(PathF aPath)
		{
			DrawPlatformPath(GetPlatformPath(aPath, WindingMode.NonZero, 1, 1));
		}

		void DrawPlatformPath(Path platformPath)
		{
			if (_shader != null)
			{
				// Mirror iOS ReplacePathWithStrokedPath: convert stroke geometry into a fill path
				var strokedOutline = GetScratchPath();
				CurrentState.StrokePaintWithAlpha.GetFillPath(platformPath, strokedOutline);
				// FillPaintWithAlpha already has the gradient shader from SetFillPaint
				_canvas.DrawPath(strokedOutline, CurrentState.FillPaintWithAlpha);
			}
			else
			{
				_canvas.DrawPath(platformPath, CurrentState.StrokePaintWithAlpha);
			}
		}

		public override void ClipPath(PathF path, WindingMode windingMode = WindingMode.NonZero)
		{
			_canvas.ClipPath(GetPlatformPath(path, windingMode, 1, 1));
		}

		public override void ClipRectangle(float x, float y, float width, float height)
		{
			_canvas.ClipRect(x, y, x + width, y + height);
		}

		public override void FillPath(PathF path, WindingMode windingMode)
		{
			_canvas.DrawPath(GetPlatformPath(path, windingMode, 1, 1), CurrentState.FillPaintWithAlpha);
		}

		bool IScaledPathCanvas.CanScalePaths => !_isSubclass;

		void IScaledPathCanvas.DrawPath(PathF path, float scaleX, float scaleY)
		{
			EnsureStrokePatternSet();
			DrawPlatformPath(GetPlatformPath(path, WindingMode.NonZero, scaleX, scaleY));
		}

		void IScaledPathCanvas.FillPath(PathF path, WindingMode windingMode, float scaleX, float scaleY)
		{
			_canvas.DrawPath(GetPlatformPath(path, windingMode, scaleX, scaleY), CurrentState.FillPaintWithAlpha);
		}

		void IScaledPathCanvas.ClipPath(PathF path, WindingMode windingMode, float scaleX, float scaleY)
		{
			_canvas.ClipPath(GetPlatformPath(path, windingMode, scaleX, scaleY));
		}

		// The Android canvas copies the path it draws or clips to, so the same Android path can be changed and used again.
		Path GetPlatformPath(PathF path, WindingMode windingMode, float scaleX, float scaleY)
		{
			var platformPath = _platformPath ??= new Path();

			if (!IsPlatformPathFor(path, scaleX, scaleY))
			{
				_platformPathIsValid = false;
				platformPath.Reset();
				path.AppendToAndroidPath(platformPath, 0, 0, scaleX, scaleY);

				if (_platformPathSource is null)
					_platformPathSource = new WeakReference<PathF>(path);
				else
					_platformPathSource.SetTarget(path);

				_platformPathSourceVersion = path.Version;
				_platformPathScaleX = scaleX;
				_platformPathScaleY = scaleY;
				_platformPathIsValid = true;
			}

			// Path.Reset keeps the fill type, so it's set only when it changes.
			var isEvenOdd = windingMode != WindingMode.NonZero;
			if (isEvenOdd != _platformPathIsEvenOdd)
			{
				platformPath.SetFillType(isEvenOdd ? Path.FillType.EvenOdd : Path.FillType.Winding);
				_platformPathIsEvenOdd = isEvenOdd;
			}

			return platformPath;
		}

		bool IsPlatformPathFor(PathF path, float scaleX, float scaleY) =>
			_platformPathIsValid &&
			_platformPathSource.TryGetTarget(out var source) &&
			ReferenceEquals(source, path) &&
			_platformPathSourceVersion == path.Version &&
			_platformPathScaleX == scaleX &&
			_platformPathScaleY == scaleY;

		public override void DrawString(string value, float x, float y, HorizontalAlignment horizAlignment)
		{
			if (horizAlignment == HorizontalAlignment.Left)
				DrawString(value, x, y);
			else if (horizAlignment == HorizontalAlignment.Right)
			{
				SizeF vSize = GetStringSize(
					value,
					CurrentState.Font,
					CurrentState.ScaledFontSize);
				x -= vSize.Width;
				DrawString(value, x, y);
			}
			else
			{
				SizeF vSize = GetStringSize(
					value,
					CurrentState.Font,
					CurrentState.ScaledFontSize);
				x -= vSize.Width / 2f;
				DrawString(value, x, y);
			}
		}

		private void DrawString(string value, float x, float y)
		{
			if (value == null)
				return;

			_canvas.Save();
			_canvas.Translate(x, y - CurrentState.ScaledFontSize);
			using StaticLayout layout = TextLayoutUtils.CreateLayout(value, CurrentState.FontPaint, 512, Layout.Alignment.AlignNormal);
			layout.Draw(_canvas);
			_canvas.Restore();
		}

		public override void DrawString(
			string value,
			float x,
			float y,
			float width,
			float height,
			HorizontalAlignment horizAlignment,
			VerticalAlignment vertAlignment,
			TextFlow textFlow = TextFlow.ClipBounds,
			float lineSpacingAdjustment = 0)
		{
			if (value == null || value.Length == 0 || width == 0 || height == 0)
				return;

			_canvas.Save();

			var alignment = Layout.Alignment.AlignNormal;
			if (horizAlignment == HorizontalAlignment.Center)
			{
				alignment = Layout.Alignment.AlignCenter;
			}
			else if (horizAlignment == HorizontalAlignment.Right)
			{
				alignment = Layout.Alignment.AlignOpposite;
			}

			using var layout = TextLayoutUtils.CreateLayout(value, CurrentState.FontPaint, (int)width, alignment);
			var offset = layout.GetOffsetsToDrawText(x, y, width, height, horizAlignment, vertAlignment);
			_canvas.Translate(offset.Width, offset.Height);
			layout.Draw(_canvas);
			_canvas.Restore();
		}

		public override void DrawText(IAttributedText value, float x, float y, float width, float height)
		{
			_canvas.Save();
			var span = value.AsSpannableString();
			var layout = TextLayoutUtils.CreateLayoutForSpannedString(span, CurrentState.FontPaint, (int)width, Layout.Alignment.AlignNormal);
			var offset = layout.GetOffsetsToDrawText(x, y, width, height, HorizontalAlignment.Left, VerticalAlignment.Top);
			_canvas.Translate(offset.Width, offset.Height);
			layout.Draw(_canvas);
			layout.Dispose();
			span.Dispose();
			_canvas.Restore();
		}

		public override void ResetState()
		{
			base.ResetState();

			_shader?.Dispose();
			_shader = null;
		}

		public override bool RestoreState()
		{
			_shader?.Dispose();
			_shader = null;

			return base.RestoreState();
		}

		protected override void StateRestored(PlatformCanvasState state)
		{
			_canvas?.Restore();
		}

		public override void SetShadow(SizeF offset, float blur, Color color)
		{
			SizeF actualOffset = offset;
			var sx = actualOffset.Width;
			var sy = actualOffset.Height;

			if (color == null)
			{
				var actualColor = Colors.Black.AsColorMultiplyAlpha(CurrentState.Alpha);
				CurrentState.SetShadow(blur, sx, sy, actualColor);
			}
			else
			{
				var actualColor = color.AsColorMultiplyAlpha(CurrentState.Alpha);
				CurrentState.SetShadow(blur, sx, sy, actualColor);
			}
		}

		protected override void PlatformRotate(float degrees, float radians, float x, float y)
		{
			_canvas.Rotate(degrees, x, y);
		}

		protected override void PlatformRotate(float degrees, float radians)
		{
			_canvas.Rotate(degrees);
		}

		protected override void PlatformScale(float xFactor, float yFactor)
		{
			CurrentState.SetScale(Math.Abs(xFactor), Math.Abs(yFactor));
			if (xFactor < 0 || yFactor < 0)
				_canvas.Scale(xFactor < 0 ? -1 : 1, yFactor < 0 ? -1 : 1);
		}

		protected override void PlatformTranslate(float tx, float ty)
		{
			_canvas.Translate(tx * CurrentState.ScaleX, ty * CurrentState.ScaleY);
		}

		protected override void PlatformConcatenateTransform(Matrix3x2 transform)
		{
#pragma warning disable CS0618 // getMatrix() method deprecated in API 16 https://developer.android.com/reference/android/graphics/Canvas#getMatrix()
			var matrix = new Matrix(_canvas.Matrix);
#pragma warning restore CS0618 // getMatrix() method deprecated
			matrix.PostConcat(transform.AsMatrix());
			_canvas.Matrix = matrix;
		}

		public override void SaveState()
		{
			_canvas.Save();
			base.SaveState();
		}

		public void SetBlur(float radius)
		{
			CurrentState.SetBlur(radius);
		}

		public override void DrawImage(IImage image, float x, float y, float width, float height)
		{
			var mdimage = image.ToPlatformImage() as PlatformImage;

			if (mdimage != null)
			{
				var bitmap = mdimage.PlatformRepresentation;
				if (bitmap != null)
				{
					var scaleX = CurrentState.ScaleX < 0 ? -1 : 1;
					var scaleY = CurrentState.ScaleY < 0 ? -1 : 1;

					_canvas.Save();
					//canvas.Scale (scaleX, scaleY);
					var srcRect = _scratchSourceRect ??= new global::Android.Graphics.Rect();
					srcRect.Set(0, 0, bitmap.Width, bitmap.Height);

					x *= scaleX;
					y *= scaleY;
					width *= scaleX;
					height *= scaleY;

					var rx1 = Math.Min(x, x + width);
					var ry1 = Math.Min(y, y + height);
					var rx2 = Math.Max(x, x + width);
					var ry2 = Math.Max(y, y + height);

					var destRect = GetScratchRect(rx1, ry1, rx2, ry2);
					var paint = CurrentState.ConfigureImagePaint(ref _imagePaint) ? _imagePaint : null;
					_canvas.DrawBitmap(bitmap, srcRect, destRect, paint);
					_canvas.Restore();
				}
			}
		}
	}
}
