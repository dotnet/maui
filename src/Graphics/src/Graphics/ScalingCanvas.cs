using System;
using System.Collections.Generic;
using System.Numerics;

using Microsoft.Maui.Graphics.Text;

namespace Microsoft.Maui.Graphics
{
	internal interface INativeAffineTransformCanvas
	{
	}

	/// <summary>
	/// A canvas implementation that applies scaling to drawing operations before delegating to a wrapped canvas.
	/// </summary>
	public class ScalingCanvas : ICanvas, IBlurrableCanvas
	{
		private readonly ICanvas _canvas;
		private readonly IBlurrableCanvas _blurrableCanvas;
		private readonly IScaledPathCanvas _scaledPathCanvas;
		private readonly Stack<float> _scaleXStack = new Stack<float>();
		private readonly Stack<float> _scaleYStack = new Stack<float>();
		private float _scaleX = 1f;
		private float _scaleY = 1f;
		private float _baseScaleX = 1f;
		private float _baseScaleY = 1f;

		/// <summary>
		/// Initializes a new instance of the <see cref="ScalingCanvas"/> class.
		/// </summary>
		/// <param name="wrapped">The canvas to wrap and apply scaling to.</param>
		/// <exception cref="ArgumentNullException">Thrown when <paramref name="wrapped"/> is null.</exception>
		public ScalingCanvas(ICanvas wrapped)
		{
			_canvas = wrapped;
			_blurrableCanvas = _canvas as IBlurrableCanvas;
			_scaledPathCanvas = _canvas is IScaledPathCanvas { CanScalePaths: true } scaledPathCanvas ? scaledPathCanvas : null;
		}

		/// <inheritdoc/>
		public float DisplayScale
		{
			get => _canvas.DisplayScale;
			set => _canvas.DisplayScale = value;
		}

		/// <summary>
		/// Gets the wrapped canvas instance.
		/// </summary>
		public object Wrapped => _canvas;

		/// <summary>
		/// Gets the parent canvas.
		/// </summary>
		public ICanvas ParentCanvas => _canvas;

		/// <inheritdoc/>
		public float StrokeSize
		{
			set => _canvas.StrokeSize = value;
		}

		/// <inheritdoc/>
		public float MiterLimit
		{
			set => _canvas.MiterLimit = value;
		}

		/// <inheritdoc/>
		public Color StrokeColor
		{
			set => _canvas.StrokeColor = value;
		}

		/// <inheritdoc/>
		public LineCap StrokeLineCap
		{
			set => _canvas.StrokeLineCap = value;
		}

		/// <inheritdoc/>
		public float Alpha
		{
			set => _canvas.Alpha = value;
		}

		/// <inheritdoc/>
		public LineJoin StrokeLineJoin
		{
			set => _canvas.StrokeLineJoin = value;
		}

		/// <inheritdoc/>
		public float[] StrokeDashPattern
		{
			set => _canvas.StrokeDashPattern = value;
		}

		/// <inheritdoc/>
		public float StrokeDashOffset
		{
			set => _canvas.StrokeDashOffset = value;
		}

		/// <inheritdoc/>
		public Color FillColor
		{
			set => _canvas.FillColor = value;
		}

		/// <inheritdoc/>
		public Color FontColor
		{
			set => _canvas.FontColor = value;
		}

		/// <inheritdoc/>
		public IFont Font
		{
			set => _canvas.Font = value;
		}

		/// <inheritdoc/>
		public float FontSize
		{
			set => _canvas.FontSize = value;
		}

		/// <inheritdoc/>
		public BlendMode BlendMode
		{
			set => _canvas.BlendMode = value;
		}

		/// <inheritdoc/>
		public bool Antialias
		{
			set => _canvas.Antialias = value;
		}

		public void SubtractFromClip(float x1, float y1, float x2, float y2)
		{
			_canvas.SubtractFromClip(x1 * _scaleX, y1 * _scaleY, x2 * _scaleX, y2 * _scaleY);
		}

		public void DrawLine(float x1, float y1, float x2, float y2)
		{
			_canvas.DrawLine(x1 * _scaleX, y1 * _scaleY, x2 * _scaleX, y2 * _scaleY);
		}

		public void DrawArc(float x, float y, float width, float height, float startAngle, float endAngle, bool clockwise, bool closed)
		{
			_canvas.DrawArc(x * _scaleX, y * _scaleY, width * _scaleX, height * _scaleY, startAngle, endAngle, clockwise, closed);
		}

		public void FillArc(float x, float y, float width, float height, float startAngle, float endAngle, bool clockwise)
		{
			_canvas.FillArc(x * _scaleX, y * _scaleY, width * _scaleX, height * _scaleY, startAngle, endAngle, clockwise);
		}

		public void DrawEllipse(float x, float y, float width, float height)
		{
			_canvas.DrawEllipse(x * _scaleX, y * _scaleY, width * _scaleX, height * _scaleY);
		}

		public void DrawImage(IImage image, float x, float y, float width, float height)
		{
			_canvas.DrawImage(image, x * _scaleX, y * _scaleY, width * _scaleX, height * _scaleY);
		}

		public void DrawRectangle(float x, float y, float width, float height)
		{
			_canvas.DrawRectangle(x * _scaleX, y * _scaleY, width * _scaleX, height * _scaleY);
		}

		public void DrawRoundedRectangle(float x, float y, float width, float height, float cornerRadius)
		{
			_canvas.DrawRoundedRectangle(x * _scaleX, y * _scaleY, width * _scaleX, height * _scaleY, cornerRadius * _scaleX);
		}

		public void DrawString(string value, float x, float y, HorizontalAlignment horizontalAlignment)
		{
			_canvas.DrawString(value, x * _scaleX, y * _scaleY, horizontalAlignment);
		}

		public void DrawString(string value, float x, float y, float width, float height, HorizontalAlignment horizontalAlignment, VerticalAlignment verticalAlignment,
			TextFlow textFlow = TextFlow.ClipBounds, float lineSpacingAdjustment = 0)
		{
			_canvas.DrawString(value, x * _scaleX, y * _scaleY, width * _scaleX, height * _scaleY, horizontalAlignment, verticalAlignment, textFlow);
		}

		public void DrawText(IAttributedText value, float x, float y, float width, float height)
		{
			_canvas.DrawText(value, x * _scaleX, y * _scaleY, width * _scaleX, height * _scaleY);
		}

		public void FillEllipse(float x, float y, float width, float height)
		{
			_canvas.FillEllipse(x * _scaleX, y * _scaleY, width * _scaleX, height * _scaleY);
		}

		public void FillRectangle(float x, float y, float width, float height)
		{
			_canvas.FillRectangle(x * _scaleX, y * _scaleY, width * _scaleX, height * _scaleY);
		}

		public void FillRoundedRectangle(float x, float y, float width, float height, float cornerRadius)
		{
			_canvas.FillRoundedRectangle(x * _scaleX, y * _scaleY, width * _scaleX, height * _scaleY, cornerRadius * _scaleX);
		}

		public void DrawPath(PathF path)
		{
			if (_scaledPathCanvas is not null)
			{
				_scaledPathCanvas.DrawPath(path, _scaleX, _scaleY);
				return;
			}

			var scaledPath = path.AsScaledPath(_scaleX, _scaleY);
			_canvas.DrawPath(scaledPath);
		}

		public void FillPath(PathF path, WindingMode windingMode)
		{
			if (_scaledPathCanvas is not null)
			{
				_scaledPathCanvas.FillPath(path, windingMode, _scaleX, _scaleY);
				return;
			}

			var scaledPath = path.AsScaledPath(_scaleX, _scaleY);
			_canvas.FillPath(scaledPath, windingMode);
		}

		public void ClipPath(PathF path, WindingMode windingMode = WindingMode.NonZero)
		{
			if (_scaledPathCanvas is not null)
			{
				_scaledPathCanvas.ClipPath(path, windingMode, _scaleX, _scaleY);
				return;
			}

			var scaledPath = path.AsScaledPath(_scaleX, _scaleY);
			_canvas.ClipPath(scaledPath, windingMode);
		}

		public void ClipRectangle(float x, float y, float width, float height)
		{
			_canvas.ClipRectangle(x * _scaleX, y * _scaleY, width * _scaleX, height * _scaleY);
		}

		public void Rotate(float degrees, float x, float y)
		{
			_canvas.Rotate(degrees, x * _scaleX, y * _scaleY);
		}

		public void SetFillPaint(Paint paint, RectF rectangle)
		{
			var scaledBounds = new RectF(rectangle.X * _scaleX, rectangle.Y * _scaleY, rectangle.Width * _scaleX, rectangle.Height * _scaleY);
#if ANDROID
			if ((_scaleX == 0 || _scaleY == 0) &&
				paint is (LinearGradientPaint or RadialGradientPaint) &&
				_canvas is Platform.PlatformCanvas platformCanvas)
			{
				platformCanvas.SetFillPaintWithLogicalBounds(paint, scaledBounds, rectangle, (_scaleX, _scaleY));
				return;
			}
#endif
			_canvas.SetFillPaint(paint, scaledBounds);
		}

		public void Rotate(float degrees)
		{
			_canvas.Rotate(degrees);
		}

		public void Scale(float sx, float sy)
		{
			_scaleX *= Math.Abs(sx);
			_scaleY *= Math.Abs(sy);
			_canvas.Scale(sx, sy);
		}

		public void Translate(float tx, float ty)
		{
			_canvas.Translate(tx, ty);
		}

		public void ConcatenateTransform(Matrix3x2 transform)
		{
			if (!_appliesAffineTransformNatively)
			{
				transform.DeconstructScales(out _, out var sx, out var sy);
				_scaleX *= sx;
				_scaleY *= sy;
			}
			_canvas.ConcatenateTransform(transform);
#if ANDROID
			if (_canvas is Platform.PlatformCanvas platformCanvas)
			{
				platformCanvas.ScaleGradientBounds(sx, sy);
			}
#endif
		}

		/// <inheritdoc/>
		public void SetTransform(Matrix3x2 transform)
		{
			// The wrapped canvas receives pre-scaled coordinates: convert to logical units,
			// apply the transform, then convert back to the wrapped canvas' units.
			var forwarded = transform;
			if (_baseScaleX != 0 && _baseScaleY != 0)
			{
				forwarded = Matrix3x2.CreateScale(1 / _baseScaleX, 1 / _baseScaleY) *
					transform *
					Matrix3x2.CreateScale(_baseScaleX, _baseScaleY);
			}

			_canvas.SetTransform(forwarded);
			_scaleX = _baseScaleX;
			_scaleY = _baseScaleY;
		}

		/// <inheritdoc/>
		public void ResetTransform()
		{
			_canvas.ResetTransform();
			_scaleX = _baseScaleX;
			_scaleY = _baseScaleY;
		}

		internal void CaptureBaseTransform()
		{
			_baseScaleX = _scaleX;
			_baseScaleY = _scaleY;
		}

		public void SaveState()
		{
			_canvas.SaveState();
			_scaleXStack.Push(_scaleX);
			_scaleYStack.Push(_scaleY);
		}

		public void ResetState()
		{
			_canvas.ResetState();
			_scaleXStack.Clear();
			_scaleYStack.Clear();
			_scaleX = 1;
			_scaleY = 1;
		}

		public bool RestoreState()
		{
			var restored = _canvas.RestoreState();
			if (_scaleXStack.Count > 0)
			{
				_scaleX = _scaleXStack.Pop();
				_scaleY = _scaleYStack.Pop();
			}
			else
			{
				_scaleX = 1;
				_scaleY = 1;
			}

			return restored;
		}

		public float GetScale()
		{
			return _scaleX;
		}

		public void SetShadow(SizeF offset, float blur, Color color)
		{
			_canvas.SetShadow(offset, blur, color);
		}

		public void SetBlur(float blurRadius)
		{
			_blurrableCanvas?.SetBlur(blurRadius);
		}

		public SizeF GetStringSize(string value, IFont font, float fontSize)
			=> _canvas.GetStringSize(value, font, fontSize);

		public SizeF GetStringSize(string value, IFont font, float fontSize, HorizontalAlignment horizontalAlignment, VerticalAlignment verticalAlignment)
			=> _canvas.GetStringSize(value, font, fontSize, horizontalAlignment, verticalAlignment);
	}
}
