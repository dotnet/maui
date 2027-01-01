using CoreGraphics;

namespace Microsoft.Maui.Graphics.Platform
{
	public class PlatformCanvasState : CanvasState
	{
		private bool _shadowed;
		private bool _ownsGradient;

		internal Color FontColor { get; set; } = Colors.Black;
		internal CGGradient Gradient { get; private set; }
		internal Paint GradientPaint { get; private set; }
		internal RectF GradientRectangle { get; private set; }
		internal IPattern FillPattern { get; set; }
		internal IImage FillImage { get; set; }

		public PlatformCanvasState() : base()
		{
		}

		public PlatformCanvasState(PlatformCanvasState prototype) : base(prototype)
		{
			_shadowed = prototype._shadowed;
			FontColor = prototype.FontColor;
			// A saved state outlives its active copies and keeps its gradient alive.
			Gradient = prototype.Gradient;
			GradientPaint = prototype.GradientPaint;
			GradientRectangle = prototype.GradientRectangle;
			FillPattern = prototype.FillPattern;
			FillImage = prototype.FillImage;
		}

		internal void SetGradient(CGGradient gradient, Paint paint, RectF rectangle)
		{
			Gradient = gradient;
			GradientPaint = paint;
			GradientRectangle = rectangle;
			_ownsGradient = true;
		}

		internal void ClearGradient()
		{
			if (_ownsGradient)
				Gradient.Dispose();

			Gradient = null;
			GradientPaint = null;
			_ownsGradient = false;
		}

		internal void ClearFillPaint()
		{
			ClearGradient();
			FillPattern = null;
			FillImage = null;
		}

		/// <inheritdoc />
		public override void Dispose()
		{
			ClearFillPaint();
			base.Dispose();
		}

		public bool Shadowed
		{
			get => _shadowed;
			set => _shadowed = value;
		}
	}
}
