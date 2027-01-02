using System;
using System.Numerics;
using Android.Content;
using Android.Graphics;
using Android.Text;
using Microsoft.Maui.Graphics.Platform.Text;
using Microsoft.Maui.Graphics.Text;
using APaint = Android.Graphics.Paint;

namespace Microsoft.Maui.Graphics.Platform
{
	public class PlatformCanvas : AbstractCanvas<PlatformCanvasState>, IBlurrableCanvas, IScaledPathCanvas
	{
		const int MaxTextLayouts = 16;
		const int MaxCachedTextLength = 256;

		private Canvas _canvas;
		private PlatformBlendRenderer _blendRenderer;
		private PlatformBlendRenderer _reusableBlendRenderer;
		private Matrix _shaderMatrix;
		private Matrix _baseMatrix;
		private float _baseScaleX = 1;
		private float _baseScaleY = 1;
		private bool _baseUsesDefaultTextSize = true;
		private (float X, float Y) _baseGradientBoundsScale = (1, 1);
		private (Paint Paint, RectF Scaled, RectF Logical, (float X, float Y) Scale)? _pendingGradientBounds;

		// Scratch objects reused by the drawing calls instead of creating a Java object for each call.
		private global::Android.Graphics.RectF _scratchDestRect;
		private global::Android.Graphics.Rect _scratchSourceRect;
		private Path _scratchPath;
		private global::Android.Graphics.Paint _imagePaint;
		private readonly PlatformCanvasStateService _stateService;
		(string Text, int Width, Layout.Alignment Alignment, StaticLayout Layout)[] _textLayouts;
		TextPaint _textLayoutPaint;
		int _textLayoutCount;
		float _textLayoutSize;
		(string Text, int? FontWeight, FontStyleType FontStyle, float FontSize, float Width)[] _textWidths;
		int _textWidthCount;
		global::Android.OS.LocaleList _textWidthLocales;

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

		internal (float X, float Y) DisplayTransformScale { get; set; } = (1, 1);

		public override void Dispose()
		{
			_reusableBlendRenderer?.Dispose();
			_reusableBlendRenderer = null;
			_blendRenderer = null;
			_baseMatrix?.Dispose();
			_baseMatrix = null;
			_platformPathIsValid = false;
			_platformPath?.Dispose();
			_platformPath = null;
			_shaderMatrix?.Dispose();
			_shaderMatrix = null;
			_scratchDestRect?.Dispose();
			_scratchDestRect = null;
			_scratchSourceRect?.Dispose();
			_scratchSourceRect = null;
			_scratchPath?.Dispose();
			_scratchPath = null;
			_imagePaint?.Dispose();
			_imagePaint = null;
			ClearTextLayouts();
			_textWidths = null;
			_textWidthCount = 0;
			_textWidthLocales = null;
			_textLayoutPaint?.Dispose();
			_textLayoutPaint = null;
			_stateService.Dispose();
			base.Dispose();
		}

		void ClearTextLayouts()
		{
			while (_textLayoutCount > 0)
			{
				ref var entry = ref _textLayouts[--_textLayoutCount];
				entry.Layout.Dispose();
				entry = default;
			}
		}

		internal StaticLayout GetTextLayout(string text, int width, Layout.Alignment alignment, out bool ownedByCaller)
		{
			var paint = CurrentState.FontPaint;
			if (_isSubclass || text.Length > MaxCachedTextLength || !OperatingSystem.IsAndroidVersionAtLeast(28))
			{
				ownedByCaller = true;
				return TextLayoutUtils.CreateLayout(text, paint, width, alignment);
			}

			ownedByCaller = false;

			// The layouts share a paint. Check size separately because Android can round it
			// when comparing measurement paints, even when the line metrics differ.
			var layoutPaint = _textLayoutPaint ??= new TextPaint();
			float size = paint.TextSize;
			if (_textLayoutCount > 0 && (_textLayoutSize != size || !layoutPaint.EqualsForTextMeasurement(paint)))
				ClearTextLayouts();
			layoutPaint.Set(paint);
			_textLayoutSize = size;

			var layouts = _textLayouts ??= new (string, int, Layout.Alignment, StaticLayout)[MaxTextLayouts];
			for (int i = _textLayoutCount - 1; i >= 0; i--)
			{
				var entry = layouts[i];
				if (entry.Width != width || entry.Alignment != alignment || entry.Text != text)
					continue;

				if (i != _textLayoutCount - 1)
				{
					Array.Copy(layouts, i + 1, layouts, i, _textLayoutCount - i - 1);
					layouts[_textLayoutCount - 1] = entry;
				}
				return entry.Layout;
			}

			var layout = TextLayoutUtils.CreateLayout(text, layoutPaint, width, alignment);
			if (_textLayoutCount == MaxTextLayouts)
			{
				layouts[0].Layout.Dispose();
				Array.Copy(layouts, 1, layouts, 0, --_textLayoutCount);
			}
			layouts[_textLayoutCount++] = (text, width, alignment, layout);
			return layout;
		}

		// Point-aligned strings measure their unwrapped width with a separate layout; remember the
		// recent results so redrawing the same centered or right-aligned labels does not rebuild it.
		float GetPointAlignedStringWidth(string text)
		{
			var font = CurrentState.Font;
			float fontSize = CurrentState.ScaledFontSize;
			// Named fonts may resolve to configuration-specific resources.
			if (_isSubclass || text.Length > MaxCachedTextLength || !OperatingSystem.IsAndroidVersionAtLeast(28) ||
				(font is not null && (font is not Microsoft.Maui.Graphics.Font || !string.IsNullOrEmpty(font.Name))))
				return GetStringSize(text, font, fontSize).Width;

			// The measuring paint resets to Android's current locale list.
			var locales = global::Android.OS.LocaleList.AdjustedDefault;
			var widths = _textWidths ??= new (string, int?, FontStyleType, float, float)[MaxTextLayouts];
			if (!ReferenceEquals(locales, _textWidthLocales))
			{
				Array.Clear(widths, 0, _textWidthCount);
				_textWidthCount = 0;
				_textWidthLocales = locales;
			}

			int? weight = font?.Weight;
			var style = font?.StyleType ?? default;
			for (int i = _textWidthCount - 1; i >= 0; i--)
			{
				var entry = widths[i];
				if (entry.FontSize != fontSize || entry.Text != text ||
					entry.FontWeight != weight || entry.FontStyle != style)
					continue;

				if (i != _textWidthCount - 1)
				{
					Array.Copy(widths, i + 1, widths, i, _textWidthCount - i - 1);
					widths[_textWidthCount - 1] = entry;
				}
				return entry.Width;
			}

			float width = GetStringSize(text, font, fontSize).Width;
			if (_textWidthCount == MaxTextLayouts)
				Array.Copy(widths, 1, widths, 0, --_textWidthCount);
			widths[_textWidthCount++] = (text, weight, style, fontSize, width);
			return width;
		}

		private protected override void ReleaseState(PlatformCanvasState state)
		{
			if (state is not null && !_isSubclass)
				_stateService.ReleaseState(state);
			else
				base.ReleaseState(state);
		}

		Path GetScratchPath()
		{
			var path = _scratchPath ??= new Path();
			path.Rewind();
			return path;
		}

		public Canvas Canvas
		{
			get
			{
				_blendRenderer?.UseNativeCanvas();
				return _canvas;
			}
			set => AttachCanvas(value);
		}

		internal void SetBitmap(Canvas canvas, Bitmap bitmap) =>
			AttachCanvas(canvas, PlatformBlendModes.IsEnabled ? bitmap : null);

		internal void BeginDraw(Canvas canvas, int width, int height) =>
			AttachCanvas(canvas, deferred: true, width: width, height: height);

		internal void BeginDirectDraw(Canvas canvas) =>
			AttachCanvas(canvas, direct: true);

		internal void BeginUnrecordedDraw(Canvas canvas) =>
			AttachCanvas(canvas, unrecorded: true);

		/// <summary>
		/// Detaches the Android canvas and returns whether the finished draw used a non-normal blend mode.
		/// </summary>
		internal bool EndDraw()
		{
			var usedBlendModes = _blendRenderer?.UsedBlendModes ?? false;
			AttachCanvas(null);
			return usedBlendModes;
		}

		void AttachCanvas(Canvas canvas, Bitmap bitmap = null, bool deferred = false, int width = 0, int height = 0, bool direct = false, bool unrecorded = false)
		{
			var previousRenderer = _blendRenderer;
			_blendRenderer = null;
			_canvas = null;
			previousRenderer?.End();
			ResetState();
			_canvas = canvas;
			if (canvas is not null)
			{
				if (!direct)
				{
					_blendRenderer = _reusableBlendRenderer ??= new PlatformBlendRenderer();
					if (unrecorded)
						_blendRenderer.BeginUnrecorded(canvas);
					else if (deferred && PlatformBlendModes.IsEnabled)
						_blendRenderer.Begin(canvas, deferred: true, width: width, height: height);
					else
						_blendRenderer.Begin(canvas, bitmap);
				}
				CaptureBaseTransform();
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
				if (!PlatformBlendModes.IsEnabled)
					return;

				if ((uint)value > (uint)BlendMode.PlusLighter)
					throw new ArgumentOutOfRangeException(nameof(value));
				if (_blendRenderer is null && _canvas is not null && value != BlendMode.Normal)
					throw new InvalidOperationException("The drawable opted out of blend-mode recording.");
				if (value != BlendMode.Normal && _blendRenderer is { IsUnrecorded: true } renderer)
				{
					// Without the drawable's earlier draws, modes such as Clear or Copy would act on whatever is
					// behind the view. Draw this frame normally; the view records the next one and blends correctly.
					renderer.MarkBlendModeUsed();
					value = BlendMode.Normal;
				}
				CurrentState.BlendOverride = value;
			}
		}

		void DrawLayout(StaticLayout layout)
		{
			if (_blendRenderer is null)
			{
				layout.Draw(_canvas);
				return;
			}

			_blendRenderer.Draw(layout, static (canvas, layout) => layout.Draw(canvas), CurrentState.BlendMode, static (canvas, layout) =>
			{
				var paint = layout.Paint;
				using var originalPaint = new APaint(paint);
				using var coverage = new ColorMatrixColorFilter(new float[]
				{
					0, 0, 0, 0, 255,
					0, 0, 0, 0, 255,
					0, 0, 0, 0, 255,
					0, 0, 0, 0, 255
				});
				try
				{
					paint.SetColorFilter(coverage);
					MakeShadowOpaque(paint);
					layout.Draw(canvas);
				}
				finally
				{
					paint.Set(originalPaint);
				}
			});
		}

		void Draw(Action<Canvas, APaint> draw, APaint paint, Action<Canvas, APaint> drawCoverage = null) =>
			Draw((draw, drawCoverage), static (canvas, paint, args) => args.draw(canvas, paint), paint,
				drawCoverage is null ? null : static (canvas, paint, args) => args.drawCoverage(canvas, paint));

		void Draw<T>(T args, Action<Canvas, APaint, T> draw, APaint paint, Action<Canvas, APaint, T> drawCoverage = null)
		{
			if (_blendRenderer is null)
			{
				draw(_canvas, paint, args);
				return;
			}

			_blendRenderer.Draw((args, draw, paint, drawCoverage), static (canvas, state) => state.draw(canvas, state.paint, state.args),
				CurrentState.BlendMode, static (canvas, state) =>
			{
				using var coveragePaint = new APaint(state.paint);
				coveragePaint.Color = global::Android.Graphics.Color.White;
				coveragePaint.SetShader(null);
				coveragePaint.SetColorFilter(null);
				PlatformBlendModes.Apply(coveragePaint, BlendMode.Normal);
				MakeShadowOpaque(coveragePaint);
				(state.drawCoverage ?? state.draw)(canvas, coveragePaint, state.args);
			});
		}

		static void MakeShadowOpaque(APaint paint)
		{
			if (OperatingSystem.IsAndroidVersionAtLeast(29) && paint.ShadowLayerRadius > 0)
			{
				// Android uses the paint alpha when the shadow color is opaque.
				paint.Alpha = 255;
				paint.SetShadowLayer(paint.ShadowLayerRadius, paint.ShadowLayerDx, paint.ShadowLayerDy, global::Android.Graphics.Color.White);
			}
		}

		void ChangeCanvasState(Action<Canvas> change)
		{
			if (_blendRenderer is { } renderer)
				renderer.ChangeState(change);
			else
				change(_canvas);
		}

		void SaveCanvasState()
		{
			if (_blendRenderer is { } renderer)
				renderer.Save();
			else
				_canvas.Save();
		}

		void RestoreCanvasState()
		{
			if (_blendRenderer is { } renderer)
				renderer.Restore();
			else
				_canvas?.Restore();
		}

		void ClipPlatformPath(Path path)
		{
			if (_blendRenderer is { } renderer)
				renderer.ClipPath(path);
			else
				_canvas.ClipPath(path);
		}

		void DrawNativePath(Path path, APaint paint) =>
			Draw(path, static (canvas, paint, path) => canvas.DrawPath(path, paint), paint);

		protected override void PlatformSetStrokeDashPattern(float[] strokePattern, float strokeDashOffset, float strokeSize)
		{
			CurrentState.SetStrokeDashPattern(strokePattern, strokeDashOffset, strokeSize);
		}

		internal void SetFillPaintWithLogicalBounds(Paint paint, RectF scaledBounds, RectF logicalBounds, (float X, float Y) scale)
		{
			// Keep virtual dispatch for PlatformCanvas subclasses while preserving collapsed logical bounds.
			var previousBounds = _pendingGradientBounds;
			_pendingGradientBounds = (paint, scaledBounds, logicalBounds, scale);
			try
			{
				SetFillPaint(paint, scaledBounds);
			}
			finally
			{
				_pendingGradientBounds = previousBounds;
			}
		}

		public override void SetFillPaint(Paint paint, RectF rectangle)
		{
			if (paint == null)
				paint = Colors.White.AsPaint();

			CurrentState.ClearFillPaintShader();

			if (paint is SolidPaint solidPaint)
			{
				FillColor = solidPaint.Color;
			}
			else if (paint is GradientPaint gradientPaint && paint is (LinearGradientPaint or RadialGradientPaint))
			{
				var currentScale = CurrentState.GradientBoundsScale;
				var bounds = rectangle;
				var referenceScale = currentScale;
				var shaderScale = currentScale;
				if (_pendingGradientBounds is { } pending && ReferenceEquals(paint, pending.Paint) && rectangle.Equals(pending.Scaled))
				{
					bounds = pending.Logical;
					referenceScale = (1, 1);
					shaderScale = pending.Scale;
				}
				var gradient = PlatformCanvasState.FillGradient.Get(gradientPaint, bounds, CurrentState.Alpha, referenceScale);
				try
				{
					CurrentState.FillColor = Colors.White;
					if (!CurrentState.SetFillGradient(gradient, shaderScale))
					{
						FillColor = gradientPaint.BlendStartAndEndColors();
						CurrentState.MarkFillColorAsGradientFallback();
					}
				}
				catch (Java.Lang.IllegalArgumentException exc)
				{
					System.Diagnostics.Debug.WriteLine(exc);
					FillColor = gradientPaint.BlendStartAndEndColors();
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

						CurrentState.SetFillBitmap(bitmap, _shaderMatrix ??= new Matrix());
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

							using var software = CopyHardwareBitmap(bitmap);
							CurrentState.SetFillBitmap(software ?? bitmap, _shaderMatrix ??= new Matrix());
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
			// Allow one path stroke with the shader until a fill is drawn.
			_strokeWithFillShader = _shader != null;
		}

		protected override void PlatformDrawLine(float x1, float y1, float x2, float y2)
		{
			//canvas.DrawLine (x1, y1, x2, y2, CurrentState.StrokePaintWithAlpha);

			var platformPath = GetScratchPath();
			platformPath.MoveTo(x1, y1);
			platformPath.LineTo(x2, y2);
			DrawNativePath(platformPath, CurrentState.StrokePaintWithAlpha);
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

			startAngle *= -1;
			if (!clockwise)
			{
				sweep *= -1;
			}

			if (closed)
			{
				var platformPath = GetScratchPath();
				platformPath.AddArc(rectX, rectY, rectX + rectWidth, rectY + rectHeight, startAngle, sweep);
				platformPath.Close();
				DrawNativePath(platformPath, CurrentState.StrokePaintWithAlpha);
			}
			else
			{
				DrawOpenArc(rectX, rectY, rectWidth, rectHeight, startAngle, sweep, CurrentState.StrokePaintWithAlpha);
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
			_strokeWithFillShader = false;
			while (startAngle < 0)
			{
				startAngle += 360;
			}

			while (endAngle < 0)
			{
				endAngle += 360;
			}

			var sweep = GeometryUtil.GetSweep(startAngle, endAngle, clockwise);
			startAngle *= -1;
			if (!clockwise)
			{
				sweep *= -1;
			}

			DrawOpenArc(x, y, width, height, startAngle, sweep, CurrentState.FillPaintWithAlpha);
		}

		void DrawOpenArc(float x, float y, float width, float height, float startAngle, float sweep, APaint paint) =>
			Draw((x, y, right: x + width, bottom: y + height, startAngle, sweep),
				static (canvas, paint, rect) => canvas.DrawArc(rect.x, rect.y, rect.right, rect.bottom, rect.startAngle, rect.sweep, false, paint), paint);

		protected override void PlatformDrawRectangle(float x, float y, float width, float height)
		{
			if (CurrentState.ScaledStrokeSize != 0)
				DrawNativeRectangle(x, y, width, height, CurrentState.StrokePaintWithAlpha);
		}

		public override void FillRectangle(float x, float y, float width, float height) =>
			DrawNativeRectangle(x, y, width, height, CurrentState.FillPaintWithAlpha);

		void DrawNativeRectangle(float x, float y, float width, float height, APaint paint) =>
			Draw((x, y, right: x + width, bottom: y + height),
				static (canvas, paint, rect) => canvas.DrawRect(rect.x, rect.y, rect.right, rect.bottom, paint), paint);

		protected override void PlatformDrawRoundedRectangle(
			float x,
			float y,
			float width,
			float height,
			float aCornerRadius) =>
			DrawNativeRoundedRectangle(x, y, width, height, aCornerRadius, CurrentState.StrokePaintWithAlpha);

		public override void FillRoundedRectangle(float x, float y, float width, float height, float aCornerRadius) =>
			DrawNativeRoundedRectangle(x, y, width, height, aCornerRadius, CurrentState.FillPaintWithAlpha);

		void DrawNativeRoundedRectangle(float x, float y, float width, float height, float radius, APaint paint) =>
			Draw((x, y, right: x + width, bottom: y + height, radius),
				static (canvas, paint, rect) => canvas.DrawRoundRect(rect.x, rect.y, rect.right, rect.bottom, rect.radius, rect.radius, paint), paint);

		protected override void PlatformDrawEllipse(float x, float y, float width, float height) =>
			DrawNativeEllipse(x, y, width, height, CurrentState.StrokePaintWithAlpha);

		public override void FillEllipse(float x, float y, float width, float height) =>
			DrawNativeEllipse(x, y, width, height, CurrentState.FillPaintWithAlpha);

		void DrawNativeEllipse(float x, float y, float width, float height, APaint paint) =>
			Draw((x, y, right: x + width, bottom: y + height),
				static (canvas, paint, rect) => canvas.DrawOval(rect.x, rect.y, rect.right, rect.bottom, paint), paint);

		public override void SubtractFromClip(float x, float y, float width, float height)
		{
#pragma warning disable CS0618, CA1416, CA1422 // clipRect(Region.Op) method deprecated in API 26 https://developer.android.com/reference/android/graphics/Canvas#clipRect(float,%20float,%20float,%20float,%20android.graphics.Region.Op)
			ChangeCanvasState(canvas => canvas.ClipRect(x, y, x + width, y + height, Region.Op.Difference));
#pragma warning restore CS0618, CA1416, CA1422 // clipRect(Region.Op) method deprecated
		}

		protected override void PlatformDrawPath(PathF aPath)
		{
			DrawPlatformPath(GetPlatformPath(aPath, WindingMode.NonZero, 1, 1));
		}

		void DrawPlatformPath(Path platformPath)
		{
			if (CurrentState.HasFillPaintShader)
			{
				// Mirror iOS ReplacePathWithStrokedPath: convert stroke geometry into a fill path
				var strokedOutline = GetScratchPath();
				CurrentState.StrokePaintWithAlpha.GetFillPath(platformPath, strokedOutline);
				DrawNativePath(strokedOutline, CurrentState.FillPaintWithAlpha);
			}
			else
			{
				DrawNativePath(platformPath, CurrentState.StrokePaintWithAlpha);
			}

		}

		public override void ClipPath(PathF path, WindingMode windingMode = WindingMode.NonZero)
		{
			ClipPlatformPath(GetPlatformPath(path, windingMode, 1, 1));
		}

		public override void ClipRectangle(float x, float y, float width, float height)
		{
			ChangeCanvasState(canvas => canvas.ClipRect(x, y, x + width, y + height));
		}

		public override void FillPath(PathF path, WindingMode windingMode)
		{
			var platformPath = GetPlatformPath(path, windingMode, 1, 1);
			DrawNativePath(platformPath, CurrentState.FillPaintWithAlpha);
		}

		bool IScaledPathCanvas.CanScalePaths => !_isSubclass;

		void IScaledPathCanvas.DrawPath(PathF path, float scaleX, float scaleY)
		{
			EnsureStrokePatternSet();
			DrawPlatformPath(GetPlatformPath(path, WindingMode.NonZero, scaleX, scaleY));
		}

		void IScaledPathCanvas.FillPath(PathF path, WindingMode windingMode, float scaleX, float scaleY)
		{
			var platformPath = GetPlatformPath(path, windingMode, scaleX, scaleY);
			DrawNativePath(platformPath, CurrentState.FillPaintWithAlpha);
		}

		void IScaledPathCanvas.ClipPath(PathF path, WindingMode windingMode, float scaleX, float scaleY)
		{
			ClipPlatformPath(GetPlatformPath(path, windingMode, scaleX, scaleY));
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
			if (value is null)
				return;

			if (horizAlignment == HorizontalAlignment.Right)
				x -= GetPointAlignedStringWidth(value);
			else if (horizAlignment != HorizontalAlignment.Left)
				x -= GetPointAlignedStringWidth(value) / 2f;

			DrawString(value, x, y);
		}

		private void DrawString(string value, float x, float y)
		{
			SaveCanvasState();
			float top = y - CurrentState.ScaledFontSize;
			ChangeCanvasState(canvas => canvas.Translate(x, top));
			var layout = GetTextLayout(value, 512, Layout.Alignment.AlignNormal, out bool ownedByCaller);
			using (ownedByCaller ? layout : null)
				DrawLayout(layout);
			RestoreCanvasState();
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

			SaveCanvasState();

			if (textFlow == TextFlow.ClipBounds)
				_canvas.ClipRect(x, y, x + width, y + height);

			var alignment = Layout.Alignment.AlignNormal;
			if (horizAlignment == HorizontalAlignment.Center)
			{
				alignment = Layout.Alignment.AlignCenter;
			}
			else if (horizAlignment == HorizontalAlignment.Right)
			{
				alignment = Layout.Alignment.AlignOpposite;
			}

			var layout = GetTextLayout(value, (int)width, alignment, out bool ownedByCaller);
			using var temporaryLayout = ownedByCaller ? layout : null;
			var offset = layout.GetOffsetsToDrawText(x, y, width, height, horizAlignment, vertAlignment);
			ChangeCanvasState(canvas => canvas.Translate(offset.Width, offset.Height));
			DrawLayout(layout);
			RestoreCanvasState();
		}

		public override void DrawText(IAttributedText value, float x, float y, float width, float height)
		{
			SaveCanvasState();
			var span = value.AsSpannableString();
			var layout = TextLayoutUtils.CreateLayoutForSpannedString(span, CurrentState.FontPaint, (int)width, Layout.Alignment.AlignNormal);
			var offset = layout.GetOffsetsToDrawText(x, y, width, height, HorizontalAlignment.Left, VerticalAlignment.Top);
			ChangeCanvasState(canvas => canvas.Translate(offset.Width, offset.Height));
			DrawLayout(layout);
			layout.Dispose();
			span.Dispose();
			RestoreCanvasState();
		}

		protected override void StateRestored(PlatformCanvasState state)
		{
			RestoreCanvasState();
		}

		public override void ResetState() => base.ResetState();

		public override bool RestoreState() => base.RestoreState();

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
			ChangeCanvasState(canvas => canvas.Rotate(degrees, x, y));
		}

		protected override void PlatformRotate(float degrees, float radians)
		{
			ChangeCanvasState(canvas => canvas.Rotate(degrees));
		}

		protected override void PlatformScale(float xFactor, float yFactor)
		{
			CurrentState.SetScale(Math.Abs(xFactor), Math.Abs(yFactor));
			if (xFactor < 0)
				ChangeCanvasState(yFactor < 0 ? static canvas => canvas.Scale(-1, -1) : static canvas => canvas.Scale(-1, 1));
			else if (yFactor < 0)
				ChangeCanvasState(static canvas => canvas.Scale(1, -1));
		}

		protected override void PlatformTranslate(float tx, float ty)
		{
			float x = tx * CurrentState.ScaleX;
			float y = ty * CurrentState.ScaleY;
			ChangeCanvasState(canvas => canvas.Translate(x, y));
		}

		protected override void PlatformConcatenateTransform(Matrix3x2 transform)
		{
			ChangeCanvasState(canvas =>
			{
#pragma warning disable CS0618 // getMatrix() method deprecated in API 16 https://developer.android.com/reference/android/graphics/Canvas#getMatrix()
				using var matrix = new Matrix(canvas.Matrix);
#pragma warning restore CS0618
				using var addition = transform.AsMatrix();
				matrix.PostConcat(addition);
				canvas.Matrix = matrix;
			});
		}

		internal void ScaleGradientBounds(float sx, float sy) => CurrentState.ScaleGradientBounds(sx, sy);

		protected override void PlatformSetTransform(Matrix3x2 transform)
		{
			var renderer = _blendRenderer ?? throw new InvalidOperationException("No Android canvas is attached.");
			var matrix = transform.AsMatrix();
			if (_baseMatrix is not null)
			{
				matrix.PostConcat(_baseMatrix);
			}

			// The renderer applies the matrix relative to each surface's starting matrix and owns it from here.
			renderer.SetMatrix(matrix);

			// The native matrix applies the new scale; paint sizes should only keep the base scale.
			CurrentState.SetGradientBoundsScale(_baseGradientBoundsScale);
			CurrentState.SetFillBitmapScale(_baseScaleX, _baseScaleY, _shaderMatrix);
			CurrentState.SetAbsoluteScale(_baseScaleX, _baseScaleY, _baseUsesDefaultTextSize);
		}

		internal override void PlatformCaptureBaseTransform()
		{
			if (_blendRenderer is { HasStateChanges: true } renderer)
			{
				renderer.GetMatrix(_baseMatrix ??= new Matrix());
			}
			else
				_baseMatrix?.Reset();

			_baseScaleX = CurrentState.ScaleX;
			_baseScaleY = CurrentState.ScaleY;
			_baseUsesDefaultTextSize = CurrentState.UsesDefaultTextSize;
			_baseGradientBoundsScale = CurrentState.GradientBoundsScale;
		}

		public override void SaveState()
		{
			SaveCanvasState();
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

					SaveCanvasState();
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

					var destRect = _scratchDestRect ??= new global::Android.Graphics.RectF();
					destRect.Set(rx1, ry1, rx2, ry2);
					var paint = CurrentState.ConfigureImagePaint(ref _imagePaint) ? _imagePaint : null;
					Draw((canvas, imagePaint) => DrawBitmap(canvas, bitmap, srcRect, destRect, imagePaint), paint,
						(canvas, coveragePaint) => canvas.DrawRect(destRect, coveragePaint));
					RestoreCanvasState();
				}
			}
		}

		static void DrawBitmap(Canvas canvas, Bitmap bitmap, global::Android.Graphics.Rect source, global::Android.Graphics.RectF destination, APaint paint)
		{
			using var software = canvas.IsHardwareAccelerated ? null : CopyHardwareBitmap(bitmap);
			canvas.DrawBitmap(software ?? bitmap, source, destination, paint);
		}

		static Bitmap CopyHardwareBitmap(Bitmap bitmap)
		{
			if (!PlatformBlendModes.IsEnabled || !OperatingSystem.IsAndroidVersionAtLeast(26) || !Bitmap.Config.Hardware.Equals(bitmap.GetConfig()))
				return null;

			return bitmap.Copy(Bitmap.Config.Argb8888, false)
				?? throw new InvalidOperationException("The hardware bitmap could not be copied for software drawing.");
		}
	}
}
