#nullable disable
using System;
using Android.Animation;
using Android.Graphics;
using Android.Graphics.Drawables;
using AColor = Android.Graphics.Color;

namespace Microsoft.Maui.Controls.Platform
{
	public class ColorChangeRevealDrawable : AnimationDrawable
	{
		readonly Point _center;
		readonly AColor _endColor;
		readonly AColor _startColor;
		float _progress;
		bool _disposed;
		ValueAnimator _animator;
		Paint _paint;

		internal AColor StartColor => _startColor;
		internal AColor EndColor => _endColor;

		public ColorChangeRevealDrawable(AColor startColor, AColor endColor, Point center) : base()
		{
			_startColor = startColor;
			_endColor = endColor;

			if (_startColor != _endColor)
			{
				_animator = ValueAnimator.OfFloat(0, 1);
				_animator.SetInterpolator(new global::Android.Views.Animations.DecelerateInterpolator());
				_animator.SetDuration(500);
				_animator.Update += OnUpdate;
				_animator.Start();
				_center = center;
			}
			else
			{
				_progress = 1;
			}
		}

		public override void Draw(Canvas canvas)
		{
			if (_disposed)
				return;

			if (_progress == 1)
			{
				canvas.DrawColor(_endColor);
				return;
			}

			canvas.DrawColor(_startColor);
			var bounds = Bounds;
			float centerX = (float)_center.X;
			float centerY = (float)_center.Y;

			float width = bounds.Width();
			float distanceFromCenter = MathF.Abs(width / 2 - _center.X);
			float radius = (width / 2 + distanceFromCenter) * 1.1f;

			// Drawn on every animation frame: reuse one Paint rather than create a Java peer per frame
			_paint ??= new Paint
			{
#pragma warning disable CA1416 // https://github.com/xamarin/xamarin-android/issues/6962
				Color = _endColor
#pragma warning restore CA1416
			};

			canvas.DrawCircle(centerX, centerY, radius * _progress, _paint);
		}

		void OnUpdate(object sender, ValueAnimator.AnimatorUpdateEventArgs e)
		{
			// AnimatedValue would create a java.lang.Float peer per frame; for an animator from 0 to 1 the
			// (interpolated) AnimatedFraction is the same value as a primitive
			_progress = e.Animation.AnimatedFraction;

			InvalidateSelf();
		}

		protected override void Dispose(bool disposing)
		{
			if (_disposed)
				return;

			_disposed = true;

			if (disposing)
			{
				if (_animator != null)
				{
					_animator.Update -= OnUpdate;

					_animator.Cancel();

					_animator.Dispose();

					_animator = null;
				}

				_paint?.Dispose();
				_paint = null;
			}

			base.Dispose(disposing);
		}
	}
}