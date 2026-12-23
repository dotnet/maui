using System;
using System.Linq;
using Android.Graphics;
using static Android.Graphics.Paint;
using AColor = Android.Graphics.Color;
using AContext = Android.Content.Context;
using APaint = Android.Graphics.Paint;
using GPaint = Microsoft.Maui.Graphics.Paint;

namespace Microsoft.Maui.Graphics
{
	public class MauiDrawable : PlatformDrawable
	{
		static Join? JoinMiter;
		static Join? JoinBevel;
		static Join? JoinRound;

		static Cap? CapButt;
		static Cap? CapSquare;
		static Cap? CapRound;

		readonly AContext? _context;

		// Cache values on .NET side to avoid unnecessary calls to Java
		GPaint? _background;
		GPaint? _stroke;
		IShape? _shape;
		int _shapeVersion;
		double _strokeWidth;
		float _strokeMiterLimit;
		Join? _strokeLineJoin;
		Cap? _strokeLineCap;
		float[]? _strokeDashArray;
		float _strokeThickness;
		double _strokeDashOffset;

		internal bool IsViewGradientBackground { get; set; }

		public MauiDrawable(AContext? context) : base(context)
		{
			_context = context;

			// Initialize cached values
			_strokeWidth = 0;
			_strokeMiterLimit = 0;
			_strokeLineJoin = null;
			_strokeLineCap = null;
		}

		[Obsolete("Use `SetBackground(Microsoft.Maui.Graphics.Paint paint)` instead.")]
		public void SetBackgroundColor(AColor? backgroundColor)
		{
			if (backgroundColor is null)
			{
				SetBackground((GPaint?)null);
			}
			else
			{
				var solidPaint = new SolidPaint(backgroundColor.Value.ToColor());
				SetBackground(solidPaint);
			}
		}

		public void SetBackground(GPaint? paint)
		{
			switch (paint)
			{
				case SolidPaint solidPaint:
					SetBackground(solidPaint);
					break;
				case LinearGradientPaint linearGradientPaint:
					SetBackground(linearGradientPaint);
					break;
				case RadialGradientPaint radialGradientPaint:
					SetBackground(radialGradientPaint);
					break;
				case ImagePaint imagePaint:
					SetBackground(imagePaint);
					break;
				case PatternPaint patternPaint:
					SetBackground(patternPaint);
					break;
				default:
					SetDefaultBackgroundColor();
					break;
			}
		}

		public void SetBackground(SolidPaint solidPaint)
		{
			if (_background == solidPaint)
			{
				return;
			}

			_background = solidPaint;

			if (solidPaint.Color is { } color)
			{
				SetSolidBackground(color.ToPlatform());
			}
			else
			{
				SetDefaultBackgroundColor();
			}
		}

		public void SetBackground(LinearGradientPaint linearGradientPaint)
		{
			if (_background != linearGradientPaint)
				SetGradientBackground(linearGradientPaint);
		}

		void SetGradientBackground(LinearGradientPaint linearGradientPaint)
		{
			_background = linearGradientPaint;

			if (linearGradientPaint.GradientStops is [{ } first, { } second])
			{
				if (first.Offset > second.Offset)
					(first, second) = (second, first);

				var start = linearGradientPaint.StartPoint;
				var end = linearGradientPaint.EndPoint;
				SetLinearGradientBackground((float)start.X, (float)start.Y, (float)end.X, (float)end.Y,
					(first.Color ?? Colors.Transparent).ToPlatform().ToArgb(), first.Offset,
					(second.Color ?? Colors.Transparent).ToPlatform().ToArgb(), second.Offset);
				return;
			}

			var gradientData = linearGradientPaint.GetGradientData(null);

			SetLinearGradientBackground(gradientData.X1, gradientData.Y1, gradientData.X2, gradientData.Y2, gradientData.Colors, gradientData.Offsets);
		}

		public void SetBackground(RadialGradientPaint radialGradientPaint)
		{
			if (_background != radialGradientPaint)
				SetGradientBackground(radialGradientPaint);
		}

		void SetGradientBackground(RadialGradientPaint radialGradientPaint)
		{
			_background = radialGradientPaint;

			var gradientData = radialGradientPaint.GetGradientData(null);

			SetRadialGradientBackground(gradientData.CenterX, gradientData.CenterY, gradientData.Radius, gradientData.Colors, gradientData.Offsets);
		}

		internal bool TryUpdateViewGradientBackground(GPaint? paint)
		{
			if (!IsViewGradientBackground)
				return false;

			// A mapped paint can be mutated in place. Refresh it even if its identity is unchanged.
			switch (paint)
			{
				case LinearGradientPaint linear:
					SetGradientBackground(linear);
					return true;
				case RadialGradientPaint radial:
					SetGradientBackground(radial);
					return true;
				default:
					return false;
			}
		}

		public void SetBackground(ImagePaint imagePaint)
		{
			throw new NotImplementedException();
		}

		public void SetBackground(PatternPaint patternPaint)
		{
			throw new NotImplementedException();
		}

		void SetDefaultBackgroundColor()
		{
			if (_background is null)
			{
				return;
			}

			_background = null;

			SetNoBackground();
		}

		public void SetBorderShape(IShape? shape)
		{
			// Border's shape is allowed to be a BindableObject so it can change even without changing instance
			// and trigger a shape update, so even if the instance is the same we need to update the shape unless
			// it implements our internal IVersionedShape and the version hasn't changed
			// (this is an internal optimization to avoid unnecessary updates)
			if (shape is IVersionedShape versionedShape)
			{
				if (shape == _shape && _shapeVersion == versionedShape.Version)
				{
					return;
				}

				_shapeVersion = versionedShape.Version;
			}
			else
			{
				// When not versioned, we have no way to know if something changed,
				// so we just assume it did at cost of performance.
				_shapeVersion = 0;
			}

			_shape = shape;

			var kind = shape.GetNativeShape(_context.GetDisplayDensity(), out var cornerRadius, out var shapeStrokeThickness);
			SetNativeShape((int)kind, cornerRadius, shapeStrokeThickness);

			ShapeChanged(shape != null);
		}

		[Obsolete("Use `SetBorderBrush(Microsoft.Maui.Graphics.Paint paint)` instead.")]
		public void SetBorderColor(AColor? borderColor)
		{
			if (borderColor is null)
			{
				SetEmptyBorderBrush();
			}
			else
			{
				var solidPaint = new SolidPaint(borderColor.Value.ToColor());
				SetBorderBrush(solidPaint);
			}
		}

		public void SetBorderBrush(GPaint? paint)
		{
			switch (paint)
			{
				case SolidPaint solidPaint:
					SetBorderBrush(solidPaint);
					break;
				case LinearGradientPaint linearGradientPaint:
					SetBorderBrush(linearGradientPaint);
					break;
				case RadialGradientPaint radialGradientPaint:
					SetBorderBrush(radialGradientPaint);
					break;
				case ImagePaint imagePaint:
					SetBorderBrush(imagePaint);
					break;
				case PatternPaint patternPaint:
					SetBorderBrush(patternPaint);
					break;
				default:
					SetEmptyBorderBrush();
					break;
			}
		}

		public void SetBorderBrush(SolidPaint solidPaint)
		{
			if (_stroke == solidPaint)
			{
				return;
			}

			_stroke = solidPaint;

			if (solidPaint.Color is { } color)
			{
				SetSolidBorder(color.ToPlatform());
			}
			else
			{
				SetEmptyBorderBrush();
			}
		}

		public void SetBorderBrush(LinearGradientPaint linearGradientPaint)
		{
			if (_stroke == linearGradientPaint)
			{
				return;
			}

			_stroke = linearGradientPaint;

			var gradientData = linearGradientPaint.GetGradientData(null);

			SetLinearGradientBorder(gradientData.X1, gradientData.Y1, gradientData.X2, gradientData.Y2, gradientData.Colors, gradientData.Offsets);
		}

		public void SetBorderBrush(RadialGradientPaint radialGradientPaint)
		{
			if (_stroke == radialGradientPaint)
			{
				return;
			}

			_stroke = radialGradientPaint;

			var gradientData = radialGradientPaint.GetGradientData(null);

			SetRadialGradientBorder(gradientData.CenterX, gradientData.CenterY, gradientData.Radius, gradientData.Colors, gradientData.Offsets);
		}

		public void SetEmptyBorderBrush()
		{
			if (_stroke is null)
			{
				return;
			}

			_stroke = null;

			SetNoBorder();
		}

		public void SetBorderBrush(ImagePaint imagePaint)
		{
			throw new NotImplementedException();
		}

		public void SetBorderBrush(PatternPaint patternPaint)
		{
			throw new NotImplementedException();
		}

		public void SetBorderWidth(double strokeWidth)
		{
			if (_strokeWidth == strokeWidth)
			{
				return;
			}

			_strokeWidth = strokeWidth;

			float density = _context.GetDisplayDensity();
			var strokeThickness = (float)(strokeWidth * density);
			_strokeThickness = strokeThickness;
			StrokeThickness = strokeThickness;
		}

		public void SetBorderDash(float[]? strokeDashArray, double strokeDashOffset)
		{
			if (strokeDashArray == _strokeDashArray && _strokeDashOffset == strokeDashOffset)
			{
				return;
			}

			_strokeDashArray = strokeDashArray;
			_strokeDashOffset = strokeDashOffset;

			PathEffect? pathEffect = null;
			if (strokeDashArray is not null && strokeDashArray.Length > 0)
			{
				float[] strokeDash = new float[strokeDashArray.Length];
				float strokeThickness = _strokeThickness;

				for (int i = 0; i < strokeDashArray.Length; i++)
				{
					strokeDash[i] = strokeDashArray[i] * strokeThickness;
				}

				if (strokeDash.Length > 1)
				{
					pathEffect = new DashPathEffect(strokeDash, (float)strokeDashOffset * strokeThickness);
				}
			}

			BorderPathEffect = pathEffect;
		}

		public void SetBorderMiterLimit(float strokeMiterLimit)
		{
			if (_strokeMiterLimit == strokeMiterLimit)
			{
				return;
			}

			_strokeMiterLimit = strokeMiterLimit;

			StrokeMiterLimit = strokeMiterLimit;
		}

		public void SetBorderLineJoin(LineJoin lineJoin)
		{
			Join? aLineJoin = lineJoin switch
			{
				LineJoin.Miter => JoinMiter ??= Join.Miter,
				LineJoin.Bevel => JoinBevel ??= Join.Bevel,
				LineJoin.Round => JoinRound ??= Join.Round,
				_ => JoinMiter ??= Join.Miter,
			};

			if (_strokeLineJoin == aLineJoin)
			{
				return;
			}

			_strokeLineJoin = aLineJoin;

			StrokeLineJoin = aLineJoin;
		}

		public void SetBorderLineCap(LineCap lineCap)
		{
			Cap? aLineCap = lineCap switch
			{
				LineCap.Butt => CapButt ??= Cap.Butt,
				LineCap.Square => CapSquare ??= Cap.Square,
				LineCap.Round => CapRound ??= Cap.Round,
				_ => CapButt ??= Cap.Butt,
			};

			if (_strokeLineCap == aLineCap)
			{
				return;
			}

			_strokeLineCap = aLineCap;

			StrokeLineCap = aLineCap;
		}

		public void InvalidateBorderBounds()
		{
			InvalidateSelf();
		}

		internal override void UpdateClipPath(int width, int height)
		{
			if (_shape is null)
			{
				return;
			}

			float density = _context.GetDisplayDensity();
			float strokeWidth = (float)(_strokeThickness / density);
			float fw = width / density;
			float w = fw - strokeWidth;
			float fh = height / density;
			float h = fh - strokeWidth;
			float x = strokeWidth / 2;
			float y = strokeWidth / 2;

			var bounds = new Rect(x, y, w, h);
			var clipPath = _shape.ToPlatform(bounds, strokeWidth, density, innerPath: false, includeShapeStroke: true);

			ClipPath = clipPath;

			var fullClipPath = _shape.ToPlatform(new Rect(0, 0, fw, fh), 0, density, innerPath: false, includeShapeStroke: true);
			FullClipPath = fullClipPath;
		}

		[Obsolete("This was part of internal logic and was public by mistake, it will be removed in the next major version.")]
		public void SetRadialGradientPaint(APaint platformPaint, RadialGradientPaint radialGradientPaint)
		{
			// No-op - functionality moved to Java
		}

		[Obsolete("This was part of internal logic and was public by mistake, it will be removed in the next major version.")]
		protected virtual void DisposeBorder(bool disposing)
		{
			// No-op - functionality moved to Java
		}
	}
}