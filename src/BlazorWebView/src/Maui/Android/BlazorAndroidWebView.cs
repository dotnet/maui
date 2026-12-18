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
			if (handled && e?.ActionMasked == MotionEventActions.Up)
			{
				UserActivationInput?.Invoke(this);
			}

			return handled;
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
