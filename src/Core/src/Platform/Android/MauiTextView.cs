using System;
using Android.Content;
using Android.Views;
using AndroidX.AppCompat.Widget;

namespace Microsoft.Maui.Platform
{
	/// <summary>
	/// The AppCompat platform view of a label: an <c>AppCompatTextView</c>, created by <see cref="Handlers.AppCompatLabelHandler"/>
	/// (or by <see cref="Handlers.LabelHandler"/> when the <c>UseAppCompatLabel</c> MSBuild property is <c>true</c>).
	/// <see cref="MauiFrameworkTextView"/> is the plain <c>TextView</c> that <see cref="Handlers.LabelHandler"/> uses by default.
	/// </summary>
	public class MauiTextView : PlatformAppCompatTextView
	{
		public MauiTextView(Context context) : base(context)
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

	public class LayoutChangedEventArgs : EventArgs
	{
		public LayoutChangedEventArgs()
		{

		}

		public LayoutChangedEventArgs(int l, int t, int r, int b)
		{
			Left = l;
			Top = t;
			Right = r;
			Bottom = b;
		}

		public int Left { get; set; }
		public int Top { get; set; }
		public int Right { get; set; }
		public int Bottom { get; set; }
	}
}
