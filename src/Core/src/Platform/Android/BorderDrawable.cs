using System;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Graphics.Drawables.Shapes;
using Android.Util;
using AndroidX.Core.Content;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Graphics.Platform;
using AColor = Android.Graphics.Color;
using AContext = Android.Content.Context;
using APaint = Android.Graphics.Paint;
using ARect = Android.Graphics.Rect;
using GPaint = Microsoft.Maui.Graphics.Paint;

namespace Microsoft.Maui.Platform
{
	public class BorderDrawable : PaintDrawable
	{
		readonly AContext? _context;
		readonly float _density;

		bool _invalidatePath;

		bool _disposed;

		int _width;
		int _height;

		Path? _clipPath;
		APaint? _borderPaint;

		GPaint? _background;
		AColor? _backgroundColor;
		GradientShader? _backgroundShader;

		GPaint? _stroke;
		AColor? _borderColor;
		GradientShader? _strokeShader;

		float _strokeThickness;

		CornerRadius _cornerRadius;

		public BorderDrawable(AContext? context)
		{
			Shape = new RectShape();

			_invalidatePath = true;

			_clipPath = new Path();

			_context = context;
			_density = context?.Resources?.DisplayMetrics?.Density ?? 1.0f;
		}

		public void SetBackgroundColor(AColor? backgroundColor)
		{
			if (_backgroundColor == backgroundColor)
				return;

			if (backgroundColor is not null && _backgroundShader is { } backgroundShader)
			{
				if (Paint is { } paint && ReferenceEquals(paint.Shader, backgroundShader.Shader))
					paint.SetShader(null);
				_backgroundShader = null;
			}

			_backgroundColor = backgroundColor;

			InvalidateSelf();
		}

		public void SetBackground(GPaint? paint)
		{
			if (paint is SolidPaint solidPaint)
				SetBackground(solidPaint);
			else if (paint is LinearGradientPaint linearGradientPaint)
				SetBackground(linearGradientPaint);
			else if (paint is RadialGradientPaint radialGradientPaint)
				SetBackground(radialGradientPaint);
			else if (paint is ImagePaint imagePaint)
				SetBackground(imagePaint);
			else if (paint is PatternPaint patternPaint)
				SetBackground(patternPaint);
			else
				SetDefaultBackgroundColor();
		}

		public void SetBackground(SolidPaint solidPaint)
		{
			_invalidatePath = true;

			// Clear the gradient shader once at transition time, not on every OnDraw
			if (_background is not null)
			{
				Paint?.SetShader(null);
				_backgroundShader = null;
			}

			_backgroundColor = null;
			_background = null;

			if (solidPaint.Color == null)
				SetDefaultBackgroundColor();
			else
			{
				var backgroundColor = solidPaint.Color.ToPlatform();
				SetBackgroundColor(backgroundColor);
			}
		}

		public void SetBackground(LinearGradientPaint linearGradientPaint)
		{
			if (_background == linearGradientPaint)
				return;

			_invalidatePath = true;

			_backgroundColor = null;
			_background = linearGradientPaint;

			InitializeBorderIfNeeded();
			InvalidateSelf();
		}

		public void SetBackground(RadialGradientPaint radialGradientPaint)
		{
			if (_background == radialGradientPaint)
				return;

			_invalidatePath = true;

			_backgroundColor = null;
			_background = radialGradientPaint;

			InitializeBorderIfNeeded();
			InvalidateSelf();
		}

		public void SetBackground(ImagePaint imagePaint)
		{
			throw new NotImplementedException();
		}

		public void SetBackground(PatternPaint patternPaint)
		{
			throw new NotImplementedException();
		}

		public void SetCornerRadius(CornerRadius cornerRadius)
		{
			if (_cornerRadius == cornerRadius)
				return;

			_invalidatePath = true;

			_cornerRadius = cornerRadius;

			InitializeBorderIfNeeded();
			InvalidateSelf();
		}

		public void SetBorderColor(AColor? borderColor)
		{
			if (_borderColor == borderColor)
				return;

			if (borderColor is not null)
				ClearStrokeShader();

			_borderColor = borderColor;

			InvalidateSelf();
		}

		public void SetBorderBrush(GPaint? paint)
		{
			if (paint is SolidPaint solidPaint)
				SetBorderBrush(solidPaint);

			if (paint is LinearGradientPaint linearGradientPaint)
				SetBorderBrush(linearGradientPaint);

			if (paint is RadialGradientPaint radialGradientPaint)
				SetBorderBrush(radialGradientPaint);

			if (paint is ImagePaint imagePaint)
				SetBorderBrush(imagePaint);

			if (paint is PatternPaint patternPaint)
				SetBorderBrush(patternPaint);
		}

		public void SetBorderBrush(SolidPaint solidPaint)
		{
			_invalidatePath = true;
			_borderColor = null;
			ClearStrokeShader();

			var borderColor = solidPaint.Color == null
				? (AColor?)null
				: solidPaint.Color.ToPlatform();

			_stroke = null;
			SetBorderColor(borderColor);
		}

		public void SetBorderBrush(LinearGradientPaint linearGradientPaint)
		{
			if (_stroke == linearGradientPaint)
				return;

			_invalidatePath = true;

			_borderColor = null;
			_stroke = linearGradientPaint;

			InitializeBorderIfNeeded();
			InvalidateSelf();
		}

		public void SetBorderBrush(RadialGradientPaint radialGradientPaint)
		{
			if (_stroke == radialGradientPaint)
				return;

			_invalidatePath = true;

			_borderColor = null;
			_stroke = radialGradientPaint;

			InitializeBorderIfNeeded();
			InvalidateSelf();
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
			float strokeThickness = (float)(strokeWidth * _density);

			if (_strokeThickness == strokeThickness)
				return;

			_invalidatePath = true;

			_strokeThickness = strokeThickness;

			InitializeBorderIfNeeded();
			InvalidateSelf();
		}

		protected override void OnBoundsChange(ARect bounds)
		{
			var width = bounds.Width();
			var height = bounds.Height();
			if (_width != width || _height != height)
				_invalidatePath = true;

			_width = width;
			_height = height;

			base.OnBoundsChange(bounds);
		}

		protected override void OnDraw(Shape? shape, Canvas? canvas, APaint? paint)
		{
			if (_disposed)
				return;

			if (Paint != null)
				SetBackground(Paint);

			if (HasBorder())
			{
				if (_borderPaint != null)
				{
					_borderPaint.StrokeWidth = _strokeThickness;

					if (_borderColor != null)
#pragma warning disable CA1416 // https://github.com/xamarin/xamarin-android/issues/6962
						_borderPaint.Color = _borderColor.Value;
#pragma warning restore CA1416
					else
					{
						if (_stroke is GradientPaint stroke)
							ApplyGradient(_borderPaint, stroke, ref _strokeShader, isPublicPaint: false);
					}
				}
			}

			if (_invalidatePath)
			{
				_invalidatePath = false;

				// TODO: Should this do the same thing as MauiDrawable.Android.cs? I suspect it should.
				var path = GetPath(_width, _height, _cornerRadius, _strokeThickness);
				var clipPath = path?.AsAndroidPath();

				if (clipPath == null)
					return;

				if (_clipPath != null)
				{
					_clipPath.Reset();
					_clipPath.Set(clipPath);
				}
			}

			if (canvas == null)
				return;

			var saveCount = canvas.SaveLayer(0, 0, _width, _height, null);

			if (_clipPath != null && Paint != null)
				canvas.DrawPath(_clipPath, Paint);

			if (HasBorder())
			{
				if (_clipPath != null && _borderPaint != null)
					canvas.DrawPath(_clipPath, _borderPaint);
			}

			canvas.RestoreToCount(saveCount);
		}

		protected override void Dispose(bool disposing)
		{
			if (_disposed)
				return;

			_disposed = true;

			if (disposing)
			{
				_backgroundShader = null;
				_clipPath?.Dispose();
				_clipPath = null;
			}

			DisposeBorder(disposing);

			base.Dispose(disposing);
		}

		protected virtual void DisposeBorder(bool disposing)
		{
			if (disposing)
			{
				ClearStrokeShader();
				_borderPaint?.Dispose();
				_borderPaint = null;
			}
		}

		bool HasBorder()
		{
			InitializeBorderIfNeeded();

			return _stroke != null || _borderColor != null;
		}

		void InitializeBorderIfNeeded()
		{
			if (_strokeThickness == 0)
			{
				DisposeBorder(true);
				return;
			}

			if (_borderPaint == null)
			{
				_borderPaint = new APaint(PaintFlags.AntiAlias);
				_borderPaint.SetStyle(APaint.Style.Stroke);
			}
		}

		void SetDefaultBackgroundColor()
		{
			using (var background = new TypedValue())
			{
				if (_context == null || _context.Theme == null || _context.Resources == null)
					return;

				if (_context.Theme.ResolveAttribute(global::Android.Resource.Attribute.WindowBackground, background, true))
				{
					var resource = _context.Resources.GetResourceTypeName(background.ResourceId);
					var type = resource?.ToLowerInvariant();

					if (type == "color")
					{
						var color = new AColor(ContextCompat.GetColor(_context, background.ResourceId));
						_backgroundColor = color;
					}
				}
			}
		}

		void SetBackground(APaint platformPaint)
		{
			if (platformPaint != null)
			{
				if (_backgroundColor != null)
#pragma warning disable CA1416 // https://github.com/xamarin/xamarin-android/issues/6962
					platformPaint.Color = _backgroundColor.Value;
#pragma warning restore CA1416
				else
				{
					if (_background is GradientPaint background)
						ApplyGradient(platformPaint, background, ref _backgroundShader, isPublicPaint: true);
				}
			}
		}

		void ApplyGradient(APaint paint, GradientPaint gradient, ref GradientShader? cached, bool isPublicPaint)
		{
			if ((_width == 0 && _height == 0) || gradient.GradientStops.Length < 2)
				return;

			if (cached is not null && cached.Matches(gradient, _width, _height))
			{
				if (isPublicPaint && !ReferenceEquals(paint.Shader, cached.Shader))
					paint.SetShader(cached.Shader);
				return;
			}

			var data = GetGradientData(gradient);
			if (data.ToShader(_width, _height) is { } shader)
			{
				paint.SetShader(shader);
				// Callers can retain the shader exposed through the drawable's public Paint.
				if (!isPublicPaint)
					cached?.Shader.Dispose();
				cached = new GradientShader(shader, data, _width, _height);
			}
		}

		public void SetRadialGradientPaint(APaint platformPaint, RadialGradientPaint radialGradientPaint)
		{
			if (GetGradientData(radialGradientPaint).ToShader(_width, _height) is { } shader)
				platformPaint.SetShader(shader);
		}

		void ClearStrokeShader()
		{
			if (_strokeShader is not { } gradientShader)
				return;

			_borderPaint?.SetShader(null);
			gradientShader.Shader.Dispose();
			_strokeShader = null;
		}

		static GradientData GetGradientData(GradientPaint gradientPaint)
		{
			var stops = gradientPaint.GradientStops;
			var colors = new int[stops.Length];
			var offsets = new float[stops.Length];
			for (int i = 0; i < stops.Length; i++)
			{
				colors[i] = stops[i].Color.ToPlatform().ToArgb();
				offsets[i] = stops[i].Offset;
			}

			return gradientPaint switch
			{
				LinearGradientPaint linear => new LinearGradientData(colors, offsets,
					(float)linear.StartPoint.X, (float)linear.StartPoint.Y, (float)linear.EndPoint.X, (float)linear.EndPoint.Y),
				RadialGradientPaint radial => new RadialGradientData(colors, offsets,
					(float)radial.Center.X, (float)radial.Center.Y, (float)radial.Radius),
				_ => throw new ArgumentException("Unsupported gradient paint.", nameof(gradientPaint)),
			};
		}

		sealed class GradientShader(Shader shader, GradientData data, int width, int height)
		{
			public Shader Shader { get; } = shader;

			public bool Matches(GradientPaint gradient, int currentWidth, int currentHeight)
			{
				if (!Shader.PeerReference.IsValid || width != currentWidth || height != currentHeight)
					return false;

				var matchesGeometry = (gradient, data) switch
				{
					(LinearGradientPaint linear, LinearGradientData snapshot) =>
						(float)linear.StartPoint.X == snapshot.X1 && (float)linear.StartPoint.Y == snapshot.Y1 &&
						(float)linear.EndPoint.X == snapshot.X2 && (float)linear.EndPoint.Y == snapshot.Y2,
					(RadialGradientPaint radial, RadialGradientData snapshot) =>
						(float)radial.Center.X == snapshot.CenterX && (float)radial.Center.Y == snapshot.CenterY &&
						(float)radial.Radius == snapshot.Radius,
					_ => false,
				};

				// The paint's geometry and stop objects can change in place between draws.
				var stops = gradient.GradientStops;
				if (!matchesGeometry || stops.Length != data.Colors.Length)
					return false;

				for (int i = 0; i < stops.Length; i++)
				{
					if (!stops[i].Offset.Equals(data.Offsets[i]) || stops[i].Color.ToPlatform().ToArgb() != data.Colors[i])
						return false;
				}

				return true;
			}
		}

		PathF GetPath(float width, float height, CornerRadius cornerRadius, float strokeThickness)
		{
			var path = new PathF();

			float x = (float)strokeThickness / 2;
			float y = (float)strokeThickness / 2;

			float w = (float)(width - strokeThickness);
			float h = (float)(height - strokeThickness);

			float topLeftCornerRadius = _context.ToPixels(cornerRadius.TopLeft);
			float topRightCornerRadius = _context.ToPixels(cornerRadius.TopRight);
			float bottomLeftCornerRadius = _context.ToPixels(cornerRadius.BottomLeft);
			float bottomRightCornerRadius = _context.ToPixels(cornerRadius.BottomRight);

			path.AppendRoundedRectangle(x, y, w, h, topLeftCornerRadius, topRightCornerRadius, bottomLeftCornerRadius, bottomRightCornerRadius);

			return path;
		}
	}
}
