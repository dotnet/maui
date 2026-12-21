using System;
using Android.Content;
using Android.Views;
using AWebView = Android.Webkit.WebView;

namespace Microsoft.AspNetCore.Components.WebView.Maui
{
	/// <summary>
	/// A Blazor Web View implemented using <see cref="AWebView"/>.
	/// </summary>
	internal class BlazorAndroidWebView : AWebView
	{
		int? _touchSlopSquared;
		float _touchDownX;
		float _touchDownY;
		bool _isTapCandidate;

		internal event Action<AWebView>? UserActivationInput;

		/// <summary>
		/// Initializes a new instance of <see cref="BlazorAndroidWebView"/>
		/// </summary>
		/// <param name="context">The <see cref="Context"/>.</param>
		public BlazorAndroidWebView(Context context) : base(context)
		{
		}

		public override bool OnTouchEvent(MotionEvent? e)
		{
			var handled = base.OnTouchEvent(e);
			if (UserActivationInput is { } onActivation && IsHandledTap(e, handled))
			{
				onActivation(this);
			}

			return handled;
		}

		bool IsHandledTap(MotionEvent? e, bool handled)
		{
			switch (e?.ActionMasked)
			{
				case MotionEventActions.Down when handled:
					if (_touchSlopSquared is null)
					{
						var touchSlop = Context is { } context ? ViewConfiguration.Get(context)?.ScaledTouchSlop ?? 0 : 0;
						_touchSlopSquared = touchSlop * touchSlop;
					}

					_touchDownX = e.GetX();
					_touchDownY = e.GetY();
					_isTapCandidate = true;
					break;
				case MotionEventActions.Move when _isTapCandidate:
					// A batched move can cross touch slop and return before the latest sample.
					for (int i = 0, count = e.HistorySize; i < count && _isTapCandidate; i++)
					{
						_isTapCandidate = IsWithinTouchSlop(e.GetHistoricalX(i), e.GetHistoricalY(i));
					}
					_isTapCandidate = _isTapCandidate && IsWithinTouchSlop(e.GetX(), e.GetY());
					break;
				case MotionEventActions.Up:
					var isTap = handled && _isTapCandidate && IsWithinTouchSlop(e.GetX(), e.GetY());
					_isTapCandidate = false;
					return isTap;
				default:
					_isTapCandidate = false;
					break;
			}

			return false;
		}

		bool IsWithinTouchSlop(float x, float y)
		{
			var dx = x - _touchDownX;
			var dy = y - _touchDownY;
			return dx * dx + dy * dy <= _touchSlopSquared;
		}

		public override bool DispatchKeyEvent(KeyEvent? e)
		{
			var handled = base.DispatchKeyEvent(e);
			if (handled && e is { Action: KeyEventActions.Down, RepeatCount: 0 } &&
				e.KeyCode is not (Keycode.Back or Keycode.Escape) && !KeyEvent.IsModifierKey(e.KeyCode))
			{
				UserActivationInput?.Invoke(this);
			}

			return handled;
		}
	}
}
