using System;
using Android.Content;
using Android.Views;

namespace Microsoft.Maui.Platform
{
	/// <summary>
	/// The default platform view of <see cref="Handlers.LabelHandler"/>: a plain <c>android.widget.TextView</c> without AppCompat
	/// (no <c>AppCompatTextView</c> helpers and no EmojiCompat backport).
	/// <see cref="MauiTextView"/> is the AppCompat view that <see cref="Handlers.AppCompatLabelHandler"/> creates.
	/// </summary>
	public class MauiFrameworkTextView : PlatformTextView
	{
		public MauiFrameworkTextView(Context context) : base(context)
		{
		}

		protected override void OnFocusChanged(bool gainFocus, FocusSearchDirection direction, global::Android.Graphics.Rect? previouslyFocusedRect)
		{
			var notifyBeforeNative = PlatformFocusTracker.NotifyBeforeNativeFocusCallback(gainFocus);
			if (notifyBeforeNative)
				PlatformFocusTracker.OnFocusChanged(this, gainFocus);

			base.OnFocusChanged(gainFocus, direction, previouslyFocusedRect);

			if (!notifyBeforeNative && !PlatformFocusTracker.HasWindowFocusObserver(this))
				PlatformFocusTracker.OnFocusChanged(this, gainFocus);
		}

		internal event EventHandler<LayoutChangedEventArgs>? LayoutChanged;

		bool _layoutChangedEnabled;

		/// <summary>
		/// Sets whether <see cref="LayoutChanged"/> is raised for formatted text. It is off by default,
		/// so layouts don't call into .NET when nothing needs the span positions.
		/// </summary>
		internal void SetLayoutChangedEnabled(bool enabled)
		{
			if (_layoutChangedEnabled == enabled)
				return;

			_layoutChangedEnabled = enabled;
			SetLayoutFormattedEnabled(enabled);
		}

		internal override void OnLayoutFormatted(bool changed, int l, int t, int r, int b)
		{
			LayoutChanged?.Invoke(this, new LayoutChangedEventArgs(l, t, r, b));
		}
	}
}
