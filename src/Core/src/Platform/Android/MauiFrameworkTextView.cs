using System;
using Android.Content;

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

		internal event EventHandler<LayoutChangedEventArgs>? LayoutChanged;

		internal override void OnLayoutFormatted(bool changed, int l, int t, int r, int b)
		{
			LayoutChanged?.Invoke(this, new LayoutChangedEventArgs(l, t, r, b));
		}
	}
}
