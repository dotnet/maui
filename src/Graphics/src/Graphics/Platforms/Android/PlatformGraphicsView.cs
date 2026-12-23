using System;
using Android.Content;
using Android.Graphics;
using Android.Text;
using Android.Util;
using Android.Views;
using ALayoutDirection = Android.Views.LayoutDirection;

namespace Microsoft.Maui.Graphics.Platform
{
	// Only framework drawables that never use blend modes or replace the canvas transform can opt in.
	internal interface IDirectDrawable : IDrawable
	{
		bool CanDrawDirectly { get; }
	}

	public class PlatformGraphicsView : View
	{
		private int _width, _height;
		private readonly PlatformCanvas _canvas;
		private readonly ScalingCanvas _scalingCanvas;
		private IDrawable _drawable;
		private float _scale;
		private Color _backgroundColor;
		float _logicalWidth;
		float _logicalHeight;
		float _adjustedScaleX;
		float _adjustedScaleY;
		bool _mirrorContentForRtl;

		public PlatformGraphicsView(Context context, IAttributeSet attrs, IDrawable drawable = null) : base(context, attrs)
		{
			_scale = Resources.DisplayMetrics.Density;
			_adjustedScaleX = _scale;
			_adjustedScaleY = _scale;
			_canvas = new PlatformCanvas(context);
			_scalingCanvas = new ScalingCanvas(_canvas);
			Drawable = drawable;
		}

		public PlatformGraphicsView(Context context, IDrawable drawable = null) : base(context)
		{
			_scale = Resources.DisplayMetrics.Density;
			_adjustedScaleX = _scale;
			_adjustedScaleY = _scale;
			_canvas = new PlatformCanvas(context);
			_scalingCanvas = new ScalingCanvas(_canvas);
			Drawable = drawable;
		}

		// Overridden by friend assemblies to supply the density source used for draw scaling.
		internal virtual float GetDisplayDensity() => Resources.DisplayMetrics.Density;

		public Color BackgroundColor
		{
			get => _backgroundColor;
			set
			{
				_backgroundColor = value;
				Invalidate();
			}
		}

		public IDrawable Drawable
		{
			get => _drawable;
			set
			{
				_drawable = value;
				Invalidate();
			}
		}

		/// <summary>
		/// Gets or sets whether the drawn content is mirrored horizontally when the view
		/// uses a right-to-left layout direction. Defaults to <c>false</c>, so text and
		/// other content are drawn in their normal orientation.
		/// </summary>
		public bool MirrorContentForRtl
		{
			get => _mirrorContentForRtl;
			set
			{
				if (_mirrorContentForRtl == value)
					return;

				_mirrorContentForRtl = value;
				Invalidate();
			}
		}

		public override void Draw(Canvas androidCanvas)
		{
			if (_drawable is not { } drawable)
				return;

			if (_mirrorContentForRtl && LayoutDirection == ALayoutDirection.Rtl)
			{
				int save = androidCanvas.Save();
				androidCanvas.Translate(Width, 0);
				androidCanvas.Scale(-1, 1);
				try
				{
					DrawContent(androidCanvas, drawable);
				}
				finally
				{
					androidCanvas.RestoreToCount(save);
				}
			}
			else
			{
				DrawContent(androidCanvas, drawable);
			}
		}

		void DrawContent(Canvas androidCanvas, IDrawable drawable)
		{
			var dirtyRect = new RectF(0, 0, _width, _height);

			// Save the canvas state and clip to view bounds to prevent drawing outside
			int save = androidCanvas.Save();
			androidCanvas.ClipRect(0, 0, _width, _height);

			try
			{
				if (drawable is IDirectDrawable { CanDrawDirectly: true })
					_canvas.BeginDirectDraw(androidCanvas);
				else
					_canvas.BeginDraw(androidCanvas, _width, _height);
				if (_backgroundColor != null)
				{
					_canvas.FillColor = _backgroundColor;
					_canvas.FillRectangle(dirtyRect);
					_canvas.FillColor = Colors.White;
				}

				_scalingCanvas.ResetState();
				// Use adjusted scale factors that map rounded logical dp dimensions
				// back to exact pixel dimensions, avoiding both fractional dp values
				// and sub-pixel gaps at view edges.
				_scalingCanvas.Scale(_adjustedScaleX, _adjustedScaleY);
				_canvas.CaptureBaseTransform();
				_scalingCanvas.CaptureBaseTransform();
				dirtyRect.Width = _logicalWidth;
				dirtyRect.Height = _logicalHeight;
				drawable.Draw(_scalingCanvas, dirtyRect);
			}
			finally
			{
				try
				{
					_canvas.Canvas = null;
				}
				finally
				{
					androidCanvas.RestoreToCount(save);
				}
			}
		}

		protected override void OnSizeChanged(int width, int height, int oldWidth, int oldHeight)
		{
			base.OnSizeChanged(width, height, oldWidth, oldHeight);
			_scale = GetDisplayDensity();
			_width = width;
			_height = height;
			UpdateLogicalDimensions();
		}

		/// <summary>
		/// Precomputes logical (dp) dimensions and adjusted scale factors.
		/// Rounding pixel÷density back to integer dp loses precision (e.g. 263/2.625 = 100.19).
		/// We round to the nearest integer dp, then derive an adjusted scale so that
		/// logicalDp × adjustedScale == exact pixel allocation — no fractional dp, no pixel gap.
		/// </summary>
		void UpdateLogicalDimensions()
		{
			_logicalWidth = MathF.Round(_width / _scale);
			_logicalHeight = MathF.Round(_height / _scale);

			if (_logicalWidth > 0 && _logicalHeight > 0)
			{
				_adjustedScaleX = _width / _logicalWidth;
				_adjustedScaleY = _height / _logicalHeight;
			}
			else
			{
				// Zero-size fallback: use device density as-is
				_adjustedScaleX = _scale;
				_adjustedScaleY = _scale;
				_logicalWidth = _width / _scale;
				_logicalHeight = _height / _scale;
			}
		}
	}
}
