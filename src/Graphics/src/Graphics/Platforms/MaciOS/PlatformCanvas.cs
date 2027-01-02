#if __MACOS__
using AppKit;
#else
using UIKit;
#endif
using Microsoft.Maui.Graphics.Text;
using CoreGraphics;
using CoreText;
using Foundation;
using ObjCRuntime;
using System;
using System.Numerics;

namespace Microsoft.Maui.Graphics.Platform
{
	public partial class PlatformCanvas : AbstractCanvas<PlatformCanvasState>
	{
		private static readonly nfloat[] EmptyNFloatArray = Array.Empty<nfloat>();
		private static readonly CGAffineTransform FlipTransform = new CGAffineTransform(1.0f, 0.0f, 0.0f, -1.0f, 0.0f, 0.0f);

		private bool _antialias = true;
		private CGContext _context;
		private CGAffineTransform _baseTransform = CGAffineTransform.MakeIdentity();
		private readonly Func<CGColorSpace> _getColorspace;

		private IFont _font;
		private float _fontSize = 10f;

		private PlatformCanvas _fillPatternCanvas;
		private CGRect _fillPatternRect;

		private CGGradient Gradient => CurrentState.Gradient;
		private IPattern FillPattern => CurrentState.FillPattern;
		private IImage FillImage => CurrentState.FillImage;

		// A local instance of a rectangle to avoid lots of object creation.
		private CGRect _rect = new CGRect(0, 0, 0, 0);

		public PlatformCanvas(Func<CGColorSpace> getColorspace)
			: base(new PlatformCanvasStateService(), new PlatformStringSizeService())
		{
			_getColorspace = getColorspace;
			_font = null;
		}

		internal bool ShouldMirrorShadowOffsetX { get; set; }

		public CGContext Context
		{
			get => _context;
			set
			{
				// Saved native states belong to the outgoing context.
				ResetState();
				_context = value;
				if (_context != null)
				{
					var colorspace = _getColorspace?.Invoke() ?? CGColorSpace.CreateDeviceRGB();
					_context.SetFillColorSpace(colorspace);
					_context.SetStrokeColorSpace(colorspace);
				}
				ResetState();
				CaptureBaseTransform();
			}
		}

		public override bool Antialias
		{
			set => _antialias = value;
		}

		protected override float PlatformStrokeSize
		{
			set => _context.SetLineWidth(value);
		}

		public override float MiterLimit
		{
			set => _context.SetMiterLimit(value);
		}

		public override float Alpha
		{
			set => _context.SetAlpha(value);
		}

		public override LineCap StrokeLineCap
		{
			set
			{
				if (value == LineCap.Butt)
				{
					_context.SetLineCap(CGLineCap.Butt);
				}
				else if (value == LineCap.Round)
				{
					_context.SetLineCap(CGLineCap.Round);
				}
				else if (value == LineCap.Square)
				{
					_context.SetLineCap(CGLineCap.Square);
				}
			}
		}

		public override LineJoin StrokeLineJoin
		{
			set
			{
				if (value == LineJoin.Miter)
				{
					_context.SetLineJoin(CGLineJoin.Miter);
				}
				else if (value == LineJoin.Round)
				{
					_context.SetLineJoin(CGLineJoin.Round);
				}
				else if (value == LineJoin.Bevel)
				{
					_context.SetLineJoin(CGLineJoin.Bevel);
				}
			}
		}

		public override Color StrokeColor
		{
			set
			{
				if (value != null)
				{
					_context.SetStrokeColor(value.Red, value.Green, value.Blue, value.Alpha);
				}
				else
				{
					_context.SetStrokeColor(0, 0, 0, 1); // Black
				}
			}
		}

		public override Color FontColor
		{
			set => CurrentState.FontColor = value ?? Colors.Black;
		}

		public override IFont Font
		{
			set => _font = value;
		}

		public override float FontSize
		{
			set => _fontSize = value;
		}

		public override Color FillColor
		{
			set
			{
				if (value != null)
				{
					_context.SetFillColor(value.Red, value.Green, value.Blue, value.Alpha);
				}
				else
				{
					_context.SetFillColor(1, 1, 1, 1); // White
				}

				CurrentState.ClearFillPaint();
			}
		}

		public override BlendMode BlendMode
		{
			set
			{
				var blendMode = CGBlendMode.Normal;

				switch (value)
				{
					case BlendMode.Clear:
						blendMode = CGBlendMode.Clear;
						break;
					case BlendMode.Color:
						blendMode = CGBlendMode.Color;
						break;
					case BlendMode.ColorBurn:
						blendMode = CGBlendMode.ColorBurn;
						break;
					case BlendMode.ColorDodge:
						blendMode = CGBlendMode.ColorDodge;
						break;
					case BlendMode.Copy:
						blendMode = CGBlendMode.Copy;
						break;
					case BlendMode.Darken:
						blendMode = CGBlendMode.Darken;
						break;
					case BlendMode.DestinationAtop:
						blendMode = CGBlendMode.DestinationAtop;
						break;
					case BlendMode.DestinationIn:
						blendMode = CGBlendMode.DestinationIn;
						break;
					case BlendMode.DestinationOut:
						blendMode = CGBlendMode.DestinationOut;
						break;
					case BlendMode.DestinationOver:
						blendMode = CGBlendMode.DestinationOver;
						break;
					case BlendMode.Difference:
						blendMode = CGBlendMode.Difference;
						break;
					case BlendMode.Exclusion:
						blendMode = CGBlendMode.Exclusion;
						break;
					case BlendMode.HardLight:
						blendMode = CGBlendMode.HardLight;
						break;
					case BlendMode.Hue:
						blendMode = CGBlendMode.Hue;
						break;
					case BlendMode.Lighten:
						blendMode = CGBlendMode.Lighten;
						break;
					case BlendMode.Luminosity:
						blendMode = CGBlendMode.Luminosity;
						break;
					case BlendMode.Multiply:
						blendMode = CGBlendMode.Multiply;
						break;
					case BlendMode.Normal:
						blendMode = CGBlendMode.Normal;
						break;
					case BlendMode.Overlay:
						blendMode = CGBlendMode.Overlay;
						break;
					case BlendMode.PlusDarker:
						blendMode = CGBlendMode.PlusDarker;
						break;
					case BlendMode.PlusLighter:
						blendMode = CGBlendMode.PlusLighter;
						break;
					case BlendMode.Saturation:
						blendMode = CGBlendMode.Saturation;
						break;
					case BlendMode.Screen:
						blendMode = CGBlendMode.Screen;
						break;
					case BlendMode.SoftLight:
						blendMode = CGBlendMode.SoftLight;
						break;
					case BlendMode.SourceAtop:
						blendMode = CGBlendMode.SourceAtop;
						break;
					case BlendMode.SourceIn:
						blendMode = CGBlendMode.SourceIn;
						break;
					case BlendMode.SourceOut:
						blendMode = CGBlendMode.SourceOut;
						break;
					case BlendMode.Xor:
						blendMode = CGBlendMode.XOR;
						break;
				}

				_context.SetBlendMode(blendMode);
			}
		}

		protected override void PlatformSetStrokeDashPattern(float[] strokePattern, float strokeDashOffset, float strokeSize)
		{
			if (strokePattern == null)
			{
				_context.SetLineDash(0, EmptyNFloatArray);
			}
			else
			{
				float actualStrokeSize = strokeSize;

				if (LimitStrokeScalingEnabled)
				{
					var strokeLimit = AssignedStrokeLimit;
					var scale = CurrentState.Scale;
					var scaledStrokeSize = scale * actualStrokeSize;
					if (scaledStrokeSize < strokeLimit)
						actualStrokeSize = strokeLimit / scale;
				}

				var actualDashPattern = new nfloat[strokePattern.Length];
				for (var i = 0; i < strokePattern.Length; i++)
				{
					actualDashPattern[i] = strokePattern[i] * actualStrokeSize;
				}

				var actualDashOffset = strokeDashOffset * actualStrokeSize;

				_context.SetLineDash(actualDashOffset, actualDashPattern, actualDashPattern.Length);
			}
		}

		public override void SetFillPaint(Paint paint, RectF rectangle)
		{
			if (paint == null)
			{
				paint = Colors.White.AsPaint();
			}

			CurrentState.ClearFillPaint();

			if (paint is SolidPaint solidPaint)
			{
				FillColor = solidPaint.Color;
			}
			else if (paint is LinearGradientPaint linearGradientPaint)
			{
				var gradientColors = new nfloat[linearGradientPaint.GradientStops.Length * 4];
				var offsets = new nfloat[linearGradientPaint.GradientStops.Length];

				int g = 0;
				for (int i = 0; i < linearGradientPaint.GradientStops.Length; i++)
				{
					Color vColor = linearGradientPaint.GradientStops[i].Color;
					offsets[i] = linearGradientPaint.GradientStops[i].Offset;

					if (vColor == null)
						vColor = Colors.White;

					gradientColors[g++] = vColor.Red;
					gradientColors[g++] = vColor.Green;
					gradientColors[g++] = vColor.Blue;
					gradientColors[g++] = vColor.Alpha;
				}

				var colorspace = _getColorspace?.Invoke() ?? CGColorSpace.CreateDeviceRGB();
				CurrentState.SetGradient(new CGGradient(colorspace, gradientColors, offsets), paint, rectangle);
			}
			else if (paint is RadialGradientPaint radialGradientPaint)
			{
				var gradientColors = new nfloat[radialGradientPaint.GradientStops.Length * 4];
				var offsets = new nfloat[radialGradientPaint.GradientStops.Length];

				int g = 0;
				for (int i = 0; i < radialGradientPaint.GradientStops.Length; i++)
				{
					Color vColor = radialGradientPaint.GradientStops[i].Color;
					offsets[i] = radialGradientPaint.GradientStops[i].Offset;

					if (vColor == null)
						vColor = Colors.White;

					gradientColors[g++] = vColor.Red;
					gradientColors[g++] = vColor.Green;
					gradientColors[g++] = vColor.Blue;
					gradientColors[g++] = vColor.Alpha;
				}

				var colorspace = _getColorspace?.Invoke() ?? CGColorSpace.CreateDeviceRGB();
				CurrentState.SetGradient(new CGGradient(colorspace, gradientColors, offsets), paint, rectangle);
			}
			else if (paint is PatternPaint patternPaint)
			{
				CurrentState.FillPattern = patternPaint.Pattern;
			}
			else if (paint is ImagePaint imagePaint)
			{
				CurrentState.FillImage = imagePaint.Image;
			}
			else
			{
				FillColor = paint.BackgroundColor;
			}

			//System.Diagnostics.Debug.WriteLine("Gradient Set To: "+aPaint.PaintType);
		}

		protected override void PlatformDrawLine(float x1, float y1, float x2, float y2)
		{
			if (!_antialias)
				_context.SetShouldAntialias(false);

			_context.MoveTo(x1, y1);
			_context.AddLineToPoint(x2, y2);
			_context.StrokePath();

			if (!_antialias)
				_context.SetShouldAntialias(true);
		}

		// Normalize the angle to be between 0 and 2PI
		float NormalizeAngle(float angle)
		{
			var twoPi = MathF.PI * 2;
			return (angle % twoPi + twoPi) % twoPi;
		}

		protected override void PlatformDrawArc(float x, float y, float width, float height, float startAngle, float endAngle, bool clockwise, bool close)
		{
			_rect.X = x;
			_rect.Y = y;
			_rect.Width = width;
			_rect.Height = height;

			if (!_antialias)
				_context.SetShouldAntialias(false);

			var startAngleInRadians = NormalizeAngle(GeometryUtil.DegreesToRadians(-startAngle));
			var endAngleInRadians = NormalizeAngle(GeometryUtil.DegreesToRadians(-endAngle));

			if (width == height)
			{
				_context.AddArc(_rect.GetMidX(), _rect.GetMidY(), _rect.Width / 2, startAngleInRadians, endAngleInRadians, !clockwise);
				if (close)
				{
					_context.ClosePath();
				}

				_context.StrokePath();
			}
			else
			{
				var cx = _rect.GetMidX();
				var cy = _rect.GetMidY();
				var transform = CGAffineTransform.MakeTranslation(cx, cy);
				transform = CGAffineTransform.Multiply(CGAffineTransform.MakeScale(1, _rect.Height / _rect.Width), transform);

				var path = new CGPath();
				path.AddArc(transform, 0, 0, _rect.Width / 2, startAngleInRadians, endAngleInRadians, !clockwise);
				if (close)
				{
					path.CloseSubpath();
				}

				_context.AddPath(path);
				_context.StrokePath();
				path.Dispose();
			}

			if (!_antialias)
				_context.SetShouldAntialias(true);
		}

		public override void FillArc(float x, float y, float width, float height, float startAngle, float endAngle, bool clockwise)
		{
			_rect.X = x;
			_rect.Y = y;
			_rect.Width = width;
			_rect.Height = height;

			var startAngleInRadians = GeometryUtil.DegreesToRadians(-startAngle);
			var endAngleInRadians = GeometryUtil.DegreesToRadians(-endAngle);

			while (startAngleInRadians < 0)
				startAngleInRadians += MathF.PI * 2;

			while (endAngleInRadians < 0)
				endAngleInRadians += MathF.PI * 2;

			if (width == height)
			{
				if (Gradient != null)
				{
					FillWithGradient(
						() =>
						{
							_context.AddArc(_rect.GetMidX(), _rect.GetMidY(), _rect.Width / 2, startAngleInRadians, endAngleInRadians, !clockwise);
							return true;
						});
				}
				else if (FillPattern != null)
				{
					_context.AddArc(_rect.GetMidX(), _rect.GetMidY(), _rect.Width / 2, startAngleInRadians, endAngleInRadians, !clockwise);
					FillWithPattern(x, y, () => _context.FillPath());
				}
				else if (FillImage != null)
				{
					_context.AddArc(_rect.GetMidX(), _rect.GetMidY(), _rect.Width / 2, startAngleInRadians, endAngleInRadians, !clockwise);
					FillWithImage(x, y, () => _context.FillPath());
				}
				else
				{
					_context.AddArc(_rect.GetMidX(), _rect.GetMidY(), _rect.Width / 2, startAngleInRadians, endAngleInRadians, !clockwise);
					_context.FillPath();
				}
			}
			else
			{
				var cx = _rect.GetMidX();
				var cy = _rect.GetMidY();
				var transform = CGAffineTransform.MakeTranslation(cx, cy);
				transform = CGAffineTransform.Multiply(CGAffineTransform.MakeScale(1, _rect.Height / _rect.Width), transform);
				var path = new CGPath();
				path.AddArc(transform, 0, 0, _rect.Width / 2, startAngleInRadians, endAngleInRadians, !clockwise);

				if (Gradient != null)
				{
					FillWithGradient(
						() =>
						{
							// ReSharper disable once AccessToDisposedClosure
							_context.AddPath(path);
							return true;
						});
				}
				else if (FillPattern != null)
				{
					_context.AddPath(path);
					FillWithPattern(x, y, () => _context.FillPath());
				}
				else if (FillImage != null)
				{
					_context.AddPath(path);
					FillWithImage(x, y, () => _context.FillPath());
				}
				else
				{
					_context.AddPath(path);
					_context.FillPath();
				}

				path.Dispose();
			}
		}

		/// <summary>
		/// Fills the with gradient.
		///
		/// The function should return whether or not this method should handle clipping.
		/// </summary>
		/// <param name="action">Action.</param>
		public void FillWithGradient(Func<bool> action)
		{
			// If we are doing a fill, then we need to fill the shape with a solid color
			// to get the shadow because the gradient fills are done withing a clipped
			// area.
			if (CurrentState.Shadowed && CurrentState.GradientPaint is GradientPaint gradientPaint)
			{
				float minimumTransparent = Math.Min(gradientPaint.StartColor.Alpha, gradientPaint.EndColor.Alpha);
				var color = Colors.White.WithAlpha(minimumTransparent);
				_context.SetFillColor(color.Red, color.Green, color.Blue, color.Alpha);
				action();
				_context.FillPath();
			}

			_context.SaveState();
			if (action())
			{
				_context.Clip();
			}

			DrawGradient();
			_context.RestoreState();
		}

		protected override void PlatformDrawRectangle(float x, float y, float width, float height)
		{
			_rect.X = x;
			_rect.Y = y;
			_rect.Width = width;
			_rect.Height = height;

			if (!_antialias)
				_context.SetShouldAntialias(false);
			_context.StrokeRect(_rect);
			if (!_antialias)
				_context.SetShouldAntialias(true);
		}

		private void DrawGradient()
		{
			var bounds = CurrentState.GradientRectangle;
			if (CurrentState.GradientPaint is LinearGradientPaint linearGradientPaint)
			{
				float x1 = bounds.Left + (float)linearGradientPaint.StartPoint.X * bounds.Width;
				float y1 = bounds.Top + (float)linearGradientPaint.StartPoint.Y * bounds.Height;

				float x2 = bounds.Left + (float)linearGradientPaint.EndPoint.X * bounds.Width;
				float y2 = bounds.Top + (float)linearGradientPaint.EndPoint.Y * bounds.Height;

				_context.DrawLinearGradient(Gradient, new CGPoint(x1, y1), new CGPoint(x2, y2), CGGradientDrawingOptions.DrawsAfterEndLocation | CGGradientDrawingOptions.DrawsBeforeStartLocation);
			}
			else if (CurrentState.GradientPaint is RadialGradientPaint radialGradientPaint)
			{
				float centerX = (float)radialGradientPaint.Center.X * bounds.Width + bounds.Left;
				float centerY = (float)radialGradientPaint.Center.Y * bounds.Height + bounds.Top;
				CGPoint center = new CGPoint(centerX, centerY);

				float radius = (float)radialGradientPaint.Radius * Math.Max(bounds.Height, bounds.Width);

				if (radius == 0)
				{
					CGPoint point1 = new CGPoint(bounds.Left, bounds.Top);
					CGPoint point2 = new CGPoint(bounds.Right, bounds.Bottom);
					radius = GetDistance(point1, point2);
				}

				_context.DrawRadialGradient(Gradient, center, 0, center, radius,
					CGGradientDrawingOptions.DrawsBeforeStartLocation | CGGradientDrawingOptions.DrawsAfterEndLocation);
			}

			CurrentState.ClearGradient();
			//System.Diagnostics.Debug.WriteLine("Gradient Painted and Cleared");
		}

		private static float GetDistance(CGPoint point1, CGPoint point2)
		{
			var a = point2.X - point1.X;
			var b = point2.Y - point1.Y;

			return (float)Math.Sqrt(a * a + b * b);
		}

		private void DrawPatternCallback(CGContext context, IPattern fillPattern)
		{
			if (fillPattern != null)
			{
				context.SetLineDash(0, EmptyNFloatArray);
				if (_fillPatternCanvas == null)
					_fillPatternCanvas = new PlatformCanvas(_getColorspace);
				_fillPatternCanvas.Context = context;
				fillPattern.Draw(_fillPatternCanvas);
			}
		}

		private void DrawImageCallback(CGContext context, IImage fillImage)
		{
			var platformWrapper = fillImage?.ToPlatformImage() as PlatformImage;
			var platformImage = platformWrapper?.PlatformRepresentation;
			if (platformImage != null)
			{
				var rect = new CGRect
				{
					Width = platformWrapper.Width,
					Height = platformWrapper.Height
				};
#if MONOMAC
				var cgImage = platformImage.AsCGImage (ref rect, null, null);
#else
				var cgImage = platformImage.CGImage;
#endif
				context.DrawImage(rect, cgImage);
			}
		}

		public override void DrawImage(IImage image, float x, float y, float width, float height)
		{
			var platformImage = image.ToPlatformImage() as PlatformImage;
			var platformRepresentation = platformImage?.PlatformRepresentation;
			if (platformRepresentation != null)
			{
				_rect.X = x;
				_rect.Y = -y;
				_rect.Width = width;
				_rect.Height = height;

				var cgImage = platformRepresentation.CGImage;
				_context.SaveState();
				_context.ScaleCTM(1, -1);
				_context.TranslateCTM(0, -_rect.Height);
				_context.DrawImage(_rect, cgImage);
				_context.RestoreState();
			}
		}

		public override void FillRectangle(float x, float y, float width, float height)
		{
			_rect.X = x;
			_rect.Y = y;
			_rect.Width = width;
			_rect.Height = height;

			if (Gradient != null)
			{
				FillWithGradient(
					() =>
					{
						_context.AddRect(_rect);
						return true;
					});
			}
			else if (FillPattern != null)
			{
				FillWithPattern(x, y, () => _context.FillRect(_rect));
			}
			else if (FillImage != null)
			{
				FillWithImage(x, y, () => _context.FillRect(_rect));
			}
			else
			{
				_context.FillRect(_rect);
			}
		}

		private void FillWithPattern(nfloat x, nfloat y, Action drawingAction)
		{
			_context.SaveState();

			// Reset the pattern phase so the pattern starts at the correct origin.
			_context.SetPatternPhase(CGSize.Empty);

			var colorspace = CGColorSpace.CreatePattern(null);
			_context.SetFillColorSpace(colorspace);

			_fillPatternRect.X = 0;
			_fillPatternRect.Y = 0;
			var patternToDraw = FillPattern;
			_fillPatternRect.Width = patternToDraw.Width;
			_fillPatternRect.Height = patternToDraw.Height;

			var currentTransform = CurrentState.Transform.AsCGAffineTransform();
			var transform = CGAffineTransform.MakeTranslation(x, y);
			transform.Multiply(currentTransform);
#if MONOMAC
			transform.Multiply(FlipTransform);
#endif

			// Note: We need to create a local variable for the pattern, and send that to the callback to be drawn because when
			// creating PDF documents, the callback is called with the PDF context is closed, not immediately as when rendering
			// to the screen.
			var pattern = new CGPattern(_fillPatternRect, transform, patternToDraw.StepX, patternToDraw.StepY, CGPatternTiling.ConstantSpacing, true,
				(handle) => DrawPatternCallback(handle, patternToDraw));
			_context.SetFillPattern(pattern, new nfloat[] { 1 });
			drawingAction();

			// Dispose of the patterns and it's colorspace
			pattern.Dispose();
			colorspace.Dispose();
			_context.RestoreState();
		}

		private void FillWithImage(nfloat x, nfloat y, Action drawingAction)
		{
			_context.SaveState();

			// The view's PatternPhase is pre-set by PlatformGraphicsView,
			// which shifts the image tile and causes it to split across the fill rect.
			// Reset it here to the fill rect origin so the image starts at the right place.
			_context.SetPatternPhase(CGSize.Empty);

			var baseColorspace = _getColorspace?.Invoke();
			var colorspace = CGColorSpace.CreatePattern(baseColorspace);
			_context.SetFillColorSpace(colorspace);

			_fillPatternRect.X = 0;
			_fillPatternRect.Y = 0;
			var imageToDraw = FillImage;
			_fillPatternRect.Width = imageToDraw.Width;
			_fillPatternRect.Height = imageToDraw.Height;

			var currentTransform = CurrentState.Transform.AsCGAffineTransform();
			var transform = CGAffineTransform.MakeTranslation(x, y);
			transform.Multiply(currentTransform);
			transform.Multiply(new CGAffineTransform(1.0f, 0.0f, 0.0f, -1.0f, 0.0f, 0.0f));

			var pattern = new CGPattern(_fillPatternRect, transform, imageToDraw.Width, imageToDraw.Height, CGPatternTiling.NoDistortion, true, (handle) => DrawImageCallback(handle, imageToDraw));
			_context.SetFillPattern(pattern, new nfloat[] { 1 });
			drawingAction();

			// Dispose of the patterns and it's colorspace
			pattern.Dispose();
			colorspace.Dispose();
			_context.RestoreState();
		}

		protected override void PlatformDrawRoundedRectangle(float x, float y, float width, float height, float cornerRadius)
		{
			_context.AddRoundedRectangle(x, y, width, height, cornerRadius);
			_context.DrawPath(CGPathDrawingMode.Stroke);
		}

		public override void FillRoundedRectangle(float x, float y, float width, float height, float cornerRadius)
		{
			var halfHeight = Math.Abs(height / 2);
			if (cornerRadius > halfHeight)
			{
				cornerRadius = halfHeight;
			}

			var halfWidth = Math.Abs(width / 2);
			if (cornerRadius > halfWidth)
			{
				cornerRadius = halfWidth;
			}

			if (Gradient != null)
			{
				FillWithGradient(
					() =>
					{
						_context.AddRoundedRectangle(x, y, width, height, cornerRadius);
						return true;
					});
			}
			else if (FillPattern != null)
			{
				_context.AddRoundedRectangle(x, y, width, height, cornerRadius);
				FillWithPattern(x, y, _context.FillPath);
			}
			else if (FillImage != null)
			{
				_context.AddRoundedRectangle(x, y, width, height, cornerRadius);
				FillWithImage(x, y, _context.FillPath);
			}
			else
			{
				_context.AddRoundedRectangle(x, y, width, height, cornerRadius);
				_context.FillPath();
			}
		}

		protected override void PlatformDrawEllipse(float x, float y, float width, float height)
		{
			_rect.X = x;
			_rect.Y = y;
			_rect.Width = width;
			_rect.Height = height;
			_context.StrokeEllipseInRect(_rect);
		}

		public override void FillEllipse(float x, float y, float width, float height)
		{
			_rect.X = x;
			_rect.Y = y;
			_rect.Width = width;
			_rect.Height = height;

			if (Gradient != null)
			{
				FillWithGradient(
					() =>
					{
						_context.AddEllipseInRect(_rect);
						return true;
					});
			}
			else if (FillPattern != null)
			{
				FillWithPattern(x, y, () => _context.FillEllipseInRect(_rect));
			}
			else if (FillImage != null)
			{
				FillWithImage(x, y, () => _context.FillEllipseInRect(_rect));
			}
			else
			{
				_context.FillEllipseInRect(_rect);
			}
		}

		public override void SubtractFromClip(float x, float y, float width, float height)
		{
			var clipBoundingBox = _context.GetClipBoundingBox();
			var innerClip = new CGRect(x, y, width, height);

			var clip = new CGPath();
			clip.AddRect(clipBoundingBox);
			clip.AddRect(innerClip);

			_context.AddPath(clip);
			_context.EOClip();
			clip.Dispose();
		}

		private CGPath GetPlatformPath(PathF path)
		{
			var platformPath = path.PlatformPath as CGPath;

			if (platformPath == null || platformPath.Handle == IntPtr.Zero)
			{
				platformPath = path.AsCGPath();
				path.PlatformPath = platformPath;
			}

			return platformPath;
		}

		protected override void PlatformDrawPath(PathF path)
		{
			var platformPath = GetPlatformPath(path);

			if (Gradient != null)
			{
				FillWithGradient(() =>
				{
					_context.AddPath(platformPath);
					_context.ReplacePathWithStrokedPath();
					return true;
				});
			}
			else
			{
				_context.AddPath(platformPath);
				_context.DrawPath(CGPathDrawingMode.Stroke);
			}
		}

		public override void ClipPath(PathF path, WindingMode windingMode = WindingMode.NonZero)
		{
			var platformPath = GetPlatformPath(path);
			_context.AddPath(platformPath);

			if (windingMode == WindingMode.EvenOdd)
			{
				_context.EOClip();
			}
			else
			{
				_context.Clip();
			}
		}

		public override void ClipRectangle(
			float x,
			float y,
			float width,
			float height)
		{
			_rect.X = x;
			_rect.Y = y;
			_rect.Width = width;
			_rect.Height = height;

			_context.AddRect(_rect);
			_context.Clip();
		}

		public override void FillPath(PathF path, WindingMode windingMode)
		{
			var platformPath = GetPlatformPath(path);

			if (Gradient != null)
			{
				FillWithGradient(
					() =>
					{
						_context.AddPath(platformPath);
						if (windingMode == WindingMode.EvenOdd)
						{
							_context.EOClip();
							return false;
						}

						return true;
					});
			}
			else if (FillPattern != null)
			{
				var boundingBox = platformPath.PathBoundingBox;
				var x = boundingBox.Left;
				var y = boundingBox.Top;

				_context.AddPath(platformPath);
				if (windingMode == WindingMode.EvenOdd)
				{
					FillWithPattern(x, y, _context.EOFillPath);
				}
				else
				{
					FillWithPattern(x, y, _context.FillPath);
				}
			}
			else if (FillImage != null)
			{
				var boundingBox = platformPath.PathBoundingBox;
				var x = boundingBox.Left;
				var y = boundingBox.Top;

				_context.AddPath(platformPath);
				if (windingMode == WindingMode.EvenOdd)
				{
					FillWithImage(x, y, _context.EOFillPath);
				}
				else
				{
					FillWithImage(x, y, _context.FillPath);
				}
			}
			else
			{
				_context.AddPath(platformPath);
				if (windingMode == WindingMode.EvenOdd)
				{
					_context.EOFillPath();
				}
				else
				{
					_context.FillPath();
				}
			}
		}

		public override void DrawString(
			string value,
			float x,
			float y,
			HorizontalAlignment horizontalAlignment)
		{
			if (horizontalAlignment == HorizontalAlignment.Right)
			{
				var size = GetStringSize(value, _font, _fontSize);
				x -= size.Width;
			}
			else if (horizontalAlignment == HorizontalAlignment.Center)
			{
				var size = GetStringSize(value, _font, _fontSize);
				x -= size.Width / 2f;
			}
			DrawString(value, x, y);
		}

		private void DrawString(string value, float x, float y)
		{
			using var font = _font?.ToCTFont(_fontSize) ?? FontExtensions.GetDefaultCTFont(_fontSize);
			using var color = _fontColor.AsCGColor();
			var attributes = new CTStringAttributes { Font = font, ForegroundColor = color };
			using var attributedString = new NSAttributedString(value, attributes);
			using var textLine = new CTLine(attributedString);
			_context.TextMatrix = new CGAffineTransform(1, 0, 0, -1, x, y);
			textLine.Draw(_context);
		}

		public override void DrawString(
			string value,
			float x,
			float y,
			float width,
			float height,
			HorizontalAlignment horizontalAlignment,
			VerticalAlignment verticalAlignment,
			TextFlow textFlow = TextFlow.ClipBounds,
			float lineSpacingAdjustment = 0)
		{
			if (width == 0 || height == 0 || string.IsNullOrEmpty(value))
			{
				return;
			}

			// Initialize a rectangular path.
			var path = new CGPath();
			float rx = x;
			float ry = -y;
			float rw = width;
			float rh = height;
			var rect = new CGRect(rx, ry, rw, rh);
			path.AddRect(rect);

#if DEBUG_FONT
			_context.SaveState();
			_context.TranslateCTM(0, rect.Height);
			_context.ScaleCTM(1, -1f);
			_context.SetStrokeColor(StandardColors.Blue.AsCGColor());
			_context.SetLineWidth(1);
			_context.AddPath(path);
			_context.StrokePath();
			_context.RestoreState();

			System.Diagnostics.Debug.WriteLine("[x:{1:0.000},y:{2:0.000}] [w:{3:0.000},h:{4:0.000}] {0}",value,rx,ry,rw,rh);
#endif

			var currentPath = _context.IsPathEmpty() ? null : _context.CopyPath();

			_context.SaveState();
			try
			{
				if (textFlow == TextFlow.ClipBounds)
				{
					// Clip in the caller's coordinates before the Core Text flip and any
					// alignment translation. The complete text is always laid out, so this clip
					// is what keeps ClipBounds text inside the box.
					_context.ClipToRect(new CGRect(x, y, width, height));
				}

				DrawStringInPlatformPath(path, value, horizontalAlignment, verticalAlignment, textFlow, _context, _font, _fontSize, CurrentState.FontColor, 0, 0);
			}
			finally
			{
				_context.RestoreState();

				if (currentPath is not null)
				{
					_context.BeginPath();
					_context.AddPath(currentPath);
					currentPath.Dispose();
				}

				path.Dispose();
			}
		}

		public override void DrawText(IAttributedText value, float x, float y, float width, float height)
		{
			var rect = new CGRect(x, y, width, height);
			DrawAttributedText(_context, value, rect, _font, _fontSize, CurrentState.FontColor);
		}

		private void DrawStringInPlatformPath(
			CGPath path,
			string value,
			HorizontalAlignment horizontalAlignment,
			VerticalAlignment verticalAlignment,
			TextFlow textFlow,
			CGContext context,
			IFont font,
			float fontSize,
			Color fontColor,
			float ix,
			float iy)
		{
			var rect = path.PathBoundingBox;

			context.TranslateCTM(0, rect.Height);
			context.ScaleCTM(1, -1f);

			using var attributedString = new NSMutableAttributedString(value);

			var attributes = new CTStringAttributes();

			// Create a color and add it as an attribute to the string.
			using var color = fontColor.AsCGColor();
			attributes.ForegroundColor = color;

			using var ctFont = font?.ToCTFont(fontSize) ?? FontExtensions.GetDefaultCTFont(fontSize);

			if (ctFont != null && ctFont.Handle != IntPtr.Zero)
				attributes.Font = ctFont;


			// Set the horizontal alignment
			var paragraphSettings = new CTParagraphStyleSettings();
			switch (horizontalAlignment)
			{
				case HorizontalAlignment.Left:
					paragraphSettings.Alignment = CTTextAlignment.Left;
					break;
				case HorizontalAlignment.Center:
					paragraphSettings.Alignment = CTTextAlignment.Center;
					break;
				case HorizontalAlignment.Right:
					paragraphSettings.Alignment = CTTextAlignment.Right;
					break;
				case HorizontalAlignment.Justified:
					paragraphSettings.Alignment = CTTextAlignment.Justified;
					break;
			}

			using var paragraphStyle = new CTParagraphStyle(paragraphSettings);
			attributes.ParagraphStyle = paragraphStyle;

			// Set the attributes for the complete length of the string
			attributedString.SetAttributes(attributes, new NSRange(0, value.Length));

			// Create the framesetter with the attributed string.
			using var frameSetter = new CTFramesetter(attributedString);

			// Create the frame and draw it into the graphics context
			// Lay out the complete text for every TextFlow; ClipBounds is handled by the caller's clip.
			using var frame = CreateFrame(frameSetter, path, value.Length);

			context.TextMatrix = CGAffineTransform.MakeIdentity();

			if (frame != null)
			{
				if (verticalAlignment != VerticalAlignment.Top)
				{
					var textHeight = GetTextHeight(frame);
					if (textHeight > 0)
					{
						if (verticalAlignment == VerticalAlignment.Bottom)
						{
							var dy = rect.Height - textHeight + iy;
							context.TranslateCTM(-ix, -dy);
						}
						else
						{
							var dy = (rect.Height - textHeight) / 2 + iy;
							context.TranslateCTM(-ix, -dy);
						}
					}
				}
				else
				{
					context.TranslateCTM(-ix, -iy);
				}

				frame.Draw(context);
			}

			frameSetter.Dispose();
			attributedString.Dispose();
			paragraphStyle.Dispose();
			path.Dispose();

		// A frame for the box only contains the lines that fit. When text is missing, retry with taller
		// frames that keep the original top edge, so the caller's flip and alignment math are unchanged.
		static CTFrame CreateFrame(CTFramesetter frameSetter, CGPath path, int length)
		{
			var frame = frameSetter.GetFrame(new NSRange(0, 0), path, null);

			try
			{
				if (frame is null || (int)frame.GetVisibleStringRange().Length >= length)
					return frame;

				var rect = path.PathBoundingBox;
				var suggested = frameSetter.SuggestFrameSize(new NSRange(0, 0), null, new CGSize(rect.Width, nfloat.MaxValue), out _);
				var height = Math.Max(rect.Height, (float)Math.Ceiling((double)suggested.Height)) + 1;

				for (var attempt = 0; attempt < 3 && (int)frame.GetVisibleStringRange().Length < length; attempt++, height = height * 2)
				{
					// The frame retains its path, so the local reference can be released immediately.
					using var candidatePath = new CGPath();
					candidatePath.AddRect(new CGRect(rect.X, rect.Y + rect.Height - height, rect.Width, height));

					var candidate = frameSetter.GetFrame(new NSRange(0, 0), candidatePath, null);
					try
					{
						if (candidate is not null && candidate.GetVisibleStringRange().Length > frame.GetVisibleStringRange().Length)
						{
							var previous = frame;
							frame = candidate;
							candidate = null;
							previous.Dispose();
						}
					}
					finally
					{
						candidate?.Dispose();
					}
				}

				return frame;
			}
			catch
			{
				frame.Dispose();
				throw;
			}
		}

		// Core Text line origins are baselines in a bottom-up coordinate space. The previous
		// shared helper used the ascent for the lower edge and the descent for the upper edge,
		// which only produces the right block height when every line has the same metrics.
		static float GetTextHeight(CTFrame frame)
		{
			var lines = frame.GetLines();
			var origins = new CGPoint[lines.Length];
			frame.GetLineOrigins(new NSRange(0, 0), origins);

			var top = float.MinValue;
			var bottom = float.MaxValue;

			for (var i = 0; i < lines.Length; i++)
			{
				var line = lines[i];
				line.GetTypographicBounds(out var ascent, out var descent, out _);

				var origin = origins[i];
				top = (float)Math.Max(top, origin.Y + ascent);
				bottom = (float)Math.Min(bottom, origin.Y - descent);

				line.Dispose();
			}

			return lines.Length == 0 ? 0 : MathF.Max(0, top - bottom);
		}

		public static void DrawAttributedText(
			CGContext context,
			IAttributedText text,
			CGRect rect,
			IFont font,
			float fontSize,
			Color fontColor,
			TextFlow textFlow = TextFlow.ClipBounds,
			float ix = 0,
			float iy = 0)
		{
			var path = new CGPath();
			path.AddRect(rect);
			DrawAttributedText(context, text, path, font, fontSize, fontColor, textFlow, ix, iy);
			path.Dispose();
		}

		public static void DrawAttributedText(
			CGContext context,
			IAttributedText text,
			CGPath path,
			IFont font,
			float fontSize,
			Color fontColor,
			TextFlow textFlow = TextFlow.ClipBounds,
			float ix = 0,
			float iy = 0)
		{
			var rect = path.PathBoundingBox;
			var verticalAlignment = VerticalAlignment.Top;

			context.SaveState();
			context.TranslateCTM(0, rect.Height);
			context.ScaleCTM(1, -1f);
			context.TranslateCTM(0, rect.GetMinY() * -2);

			context.TextMatrix = CGAffineTransform.MakeIdentity();
			context.TextMatrix.Translate(ix, iy);

			var attributedString = text.AsNSAttributedStringForCanvas(font, fontSize, fontColor?.ToHex());
			if (attributedString == null)
				return;

			var hasStrikethrough = HasStrikethrough(text);

			// Create the frame setter with the attributed string.
			var framesetter = new CTFramesetter(attributedString);

			// Create the frame and draw it into the graphics context
			var frame = framesetter.GetFrame(new NSRange(0, 0), path, null);

			if (frame != null)
			{
				if (verticalAlignment != VerticalAlignment.Top)
				{
					var textSize = PlatformStringSizeService.GetTextSize(frame);
					if (textSize.Height > 0)
					{
						if (verticalAlignment == VerticalAlignment.Bottom)
						{
							var dy = rect.Height - textSize.Height + iy;
							context.TranslateCTM(-ix, -dy);
						}
						else
						{
							var dy = (rect.Height - textSize.Height) / 2 + iy;
							context.TranslateCTM(-ix, -dy);
						}
					}
				}
				else
				{
					context.TranslateCTM(-ix, -iy);
				}

				// Core Text can render the standard strikethrough attribute itself, but it does
				// not inherit the CGContext fill. The canvas conversion uses a private marker
				// instead, so this pass is the only renderer and the strike follows the text color.
				// Isolate the frame drawing state and paint the decorated runs over the same layout.
				if (hasStrikethrough)
				{
					context.SaveState();
					frame.Draw(context);
					context.RestoreState();

					DrawStrikethroughs(context, frame, path, rect, font, fontSize, fontColor);
				}
				else
				{
					frame.Draw(context);
				}

				frame.Dispose();
			}

			framesetter.Dispose();
			attributedString.Dispose();
			context.RestoreState();
		}

		static bool HasStrikethrough(IAttributedText text)
		{
			if (text?.Runs == null)
				return false;

			foreach (var run in text.Runs)
			{
				if (run.Attributes?.GetStrikethrough() == true)
					return true;
			}

			return false;
		}

		static void DrawStrikethroughs(
			CGContext context,
			CTFrame frame,
			CGPath framePath,
			CGRect frameBounds,
			IFont font,
			float fontSize,
			Color fontColor)
		{
			var lines = frame.GetLines();
			if (lines.Length == 0)
				return;

			var origins = new CGPoint[lines.Length];
			frame.GetLineOrigins(new NSRange(0, 0), origins);

			var currentPath = context.IsPathEmpty() ? null : context.CopyPath();

			context.SaveState();
			try
			{
				context.BeginPath();
				context.AddPath(framePath);
				context.Clip();

				for (var i = 0; i < lines.Length; i++)
				{
					var line = lines[i];
					using (line)
					{
						var lineOrigin = origins[i];

						foreach (var run in line.GetGlyphRuns())
						{
							using (run)
							{
								if (run.GlyphCount == 0)
									continue;

								var attributes = run.GetAttributes();
								if (attributes is null)
									continue;

								var dictionary = attributes.Dictionary;
								if (dictionary is null
									|| !dictionary.TryGetValue(AttributedTextExtensions.MauiStrikethroughAttribute, out var strike)
									|| strike is not NSNumber number
									|| number.Int32Value <= 0)
									continue;

								var positions = run.GetPositions();
								var advances = run.GetAdvances();
								if (positions.Length == 0 || advances.Length != positions.Length)
									continue;

								var minX = float.MaxValue;
								var maxX = float.MinValue;

								for (var glyph = 0; glyph < positions.Length; glyph++)
								{
									var start = (float)positions[glyph].X;
									var end = start + (float)advances[glyph].Width;

									if (start > end)
										(start, end) = (end, start);

									minX = Math.Min(minX, start);
									maxX = Math.Max(maxX, end);
								}

								if (maxX <= minX)
									continue;

								using var runFont = attributes.Font ?? font?.ToCTFont(fontSize) ?? FontExtensions.GetDefaultCTFont(fontSize);
								var thickness = Math.Max((float)runFont.UnderlineThickness, 0.5f);
								var baseline = (float)(frameBounds.Y + lineOrigin.Y + positions[0].Y);
								var strikeCenter = baseline + (float)runFont.XHeightMetric / 2f;
								var strikeBounds = new CGRect(
									frameBounds.X + (float)lineOrigin.X + minX,
									strikeCenter - thickness / 2f,
									maxX - minX,
									thickness);

								using var attributedColor = attributes.ForegroundColor;
								using var fallbackColor = attributedColor is null && fontColor is not null ? fontColor.AsCGColor() : null;
								var runColor = attributedColor ?? fallbackColor;

								if (runColor is null)
								{
									context.FillRect(strikeBounds);
								}
								else
								{
									context.SaveState();
									try
									{
										context.SetFillColor(runColor);
										context.FillRect(strikeBounds);
									}
									finally
									{
										context.RestoreState();
									}
								}
							}
						}
					}
				}
			}
			finally
			{
				context.RestoreState();

				if (currentPath is not null)
				{
					context.BeginPath();
					context.AddPath(currentPath);
					currentPath.Dispose();
				}
			}
		}

		public override void SetShadow(SizeF offset, float blur, Color color)
		{
			var actualOffset = offset;
			var sizeF = actualOffset.AsCGSize();

			// Core Graphics shadow offsets do not follow the RTL canvas transform.
			if (ShouldMirrorShadowOffsetX)
			{
				sizeF.Width *= -1;
			}

#if MONOMAC
			sizeF.Height *= -1;
#endif

			var actualBlur = blur;

			if (color == null)
			{
				_context.SetShadow(sizeF, actualBlur);
			}
			else
			{
				_context.SetShadow(sizeF, actualBlur, new CGColor(color.Red, color.Green, color.Blue, color.Alpha));
			}

			CurrentState.Shadowed = true;
		}

		protected override void PlatformRotate(float degrees, float radians, float x, float y)
		{
			_context.TranslateCTM(x, y);
			_context.RotateCTM(radians);
			_context.TranslateCTM(-x, -y);
		}

		protected override void PlatformRotate(float degrees, float radians)
		{
			_context.RotateCTM(radians);
		}

		protected override void PlatformScale(float sx, float sy)
		{
			_context.ScaleCTM(sx, sy);
		}

		protected override void PlatformTranslate(float tx, float ty)
		{
			_context.TranslateCTM(tx, ty);
		}

		protected override void PlatformConcatenateTransform(Matrix3x2 transform)
		{
			_context.ConcatCTM(transform.AsCGAffineTransform());
		}

		protected override void PlatformSetTransform(Matrix3x2 transform)
		{
			// CoreGraphics only supports concatenating, so apply the difference from the current CTM.
			var current = _context.GetCTM();
			var determinant = (double)(current.A * current.D - current.B * current.C);
			if (determinant == 0)
			{
				throw new InvalidOperationException("The current transform is not invertible, so it cannot be replaced.");
			}

			var target = CGAffineTransform.Multiply(transform.AsCGAffineTransform(), _baseTransform);
			_context.ConcatCTM(CGAffineTransform.Multiply(target, current.Invert()));
		}

		internal override void PlatformCaptureBaseTransform()
		{
			_baseTransform = _context?.GetCTM() ?? CGAffineTransform.MakeIdentity();
		}

		public override void SaveState()
		{
			_context.SaveState();
			base.SaveState();
		}

		public override void ResetState()
		{
			base.ResetState();
			InvalidateStrokeDashPattern();
		}

		public override bool RestoreState() => base.RestoreState();

		protected override void StateRestored(PlatformCanvasState state)
		{
			_context.RestoreState();
		}
	}

	public static class CgContextExtensions
	{
		public static CGPath AddPath(this CGContext target, PathF path, float ox, float oy, float fx, float fy)
		{
			var platformPath = path.AsCGPath(ox, oy, fx, fy);
			target.AddPath(platformPath);
			return platformPath;
		}

		public static void AddRoundedRectangle(this CGContext target, CGRect rect, float cornerRadius)
		{
			AddRoundedRectangle(target, rect.X, rect.Y, rect.Width, rect.Height, cornerRadius);
		}

		public static void AddRoundedRectangle(
			this CGContext target,
			nfloat x,
			nfloat y,
			nfloat width,
			nfloat height,
			nfloat cornerRadius)
		{
			var finalCornerRadius = cornerRadius;

			var rect = new CGRect(x, y, width, height);

			if (finalCornerRadius > rect.Width)
				finalCornerRadius = rect.Width / 2;

			if (finalCornerRadius > rect.Height)
				finalCornerRadius = rect.Height / 2;

			var minX = rect.X;
			var minY = rect.Y;
			var maxX = minX + rect.Width;
			var maxY = minY + rect.Height;
			var midX = minX + (rect.Width / 2);
			var midY = minY + (rect.Height / 2);

			target.MoveTo(minX, midY);
			target.AddArcToPoint(minX, minY, midX, minY, finalCornerRadius);
			target.AddArcToPoint(maxX, minY, maxX, midY, finalCornerRadius);
			target.AddArcToPoint(maxX, maxY, midX, maxY, finalCornerRadius);
			target.AddArcToPoint(minX, maxY, minX, midY, finalCornerRadius);
			target.ClosePath();
		}
	}
}
