using System;
using System.Diagnostics.CodeAnalysis;
using CoreGraphics;
using Foundation;
using ObjCRuntime;
using UIKit;

namespace Microsoft.Maui.Controls.Platform
{
	/// <summary>
	/// Follows the finger alongside a UISwipeGestureRecognizer, which recognizes long before
	/// <see cref="SwipeGestureRecognizer.Threshold"/> is reached. It never recognizes, so it
	/// doesn't compete with other gestures or scrolling.
	/// </summary>
	sealed class SwipeDistanceRecognizer : UIGestureRecognizer
	{
		NativeHandle? _touch;
		CGPoint _start;
		CGPoint _current;
		SwipeDirection _direction;
		uint _threshold;
		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The callback only holds weak references to MAUI objects.")]
		Action? _pending;

		public SwipeDistanceRecognizer()
		{
			CancelsTouchesInView = false;
			DelaysTouchesEnded = false;
		}

		public void InvokeWhenDistanceExceeds(SwipeDirection direction, uint threshold, Action action)
		{
			_direction = direction;
			_threshold = threshold;
			_pending = action;
			InvokeIfExceeded();

			if (_touch is null)
			{
				_pending = null;
			}
		}

		public override void TouchesBegan(NSSet touches, UIEvent evt)
		{
			base.TouchesBegan(touches, evt);

			if (_touch is null && touches.AnyObject is UITouch touch)
			{
				_touch = touch.Handle;
				_start = _current = touch.LocationInView(null);
				_pending = null;
			}
		}

		public override void TouchesMoved(NSSet touches, UIEvent evt)
		{
			base.TouchesMoved(touches, evt);
			Track(touches);
		}

		public override void TouchesEnded(NSSet touches, UIEvent evt)
		{
			base.TouchesEnded(touches, evt);

			if (Track(touches))
			{
				Finish();
			}
		}

		public override void TouchesCancelled(NSSet touches, UIEvent evt)
		{
			base.TouchesCancelled(touches, evt);

			if (FindTouch(touches) is not null)
			{
				_pending = null;
				Finish();
			}
		}

		public override void Reset()
		{
			base.Reset();
			_touch = null;
		}

		public override bool CanPreventGestureRecognizer(UIGestureRecognizer preventedGestureRecognizer) => false;

		public override bool CanBePreventedByGestureRecognizer(UIGestureRecognizer preventingGestureRecognizer) => false;

		bool Track(NSSet touches)
		{
			if (FindTouch(touches) is not UITouch touch)
			{
				return false;
			}

			_current = touch.LocationInView(null);
			InvokeIfExceeded();
			return true;
		}

		UITouch? FindTouch(NSSet touches)
		{
			foreach (var item in touches)
			{
				if (item is UITouch touch && touch.Handle == _touch)
				{
					return touch;
				}
			}

			return null;
		}

		void Finish()
		{
			_pending = null;
			_touch = null;
			State = UIGestureRecognizerState.Failed;
		}

		void InvokeIfExceeded()
		{
			if (_pending is null || View is not UIView view)
			{
				return;
			}

			// Measure in the view's coordinates, like the native swipe direction, so rotation is respected.
			var start = view.ConvertPointFromView(_start, null);
			var current = view.ConvertPointFromView(_current, null);
			var x = current.X - start.X;
			var y = current.Y - start.Y;

			if ((_direction.IsRight() && x > _threshold) ||
				(_direction.IsLeft() && -x > _threshold) ||
				(_direction.IsDown() && y > _threshold) ||
				(_direction.IsUp() && -y > _threshold))
			{
				var action = _pending;
				_pending = null;
				action();
			}
		}
	}
}
