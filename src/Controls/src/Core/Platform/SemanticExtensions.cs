using System.Diagnostics.CodeAnalysis;

namespace Microsoft.Maui.Controls.Platform
{
	public static partial class SemanticExtensions
	{
		internal static bool HasAccessibleTapGesture(this View virtualView) =>
			HasAccessibleTapGesture(virtualView, out _);

		internal static bool HasAccessibleTapGesture(
			this View virtualView,
			[NotNullWhen(true)] out TapGestureRecognizer? tapGestureRecognizer)
		{
			var gestures = virtualView.GestureRecognizers;
			for (int i = 0; i < gestures.Count; i++)
			{
				if (gestures[i] is TapGestureRecognizer tgr && tgr.IsAccessibleTapGesture())
				{
					tapGestureRecognizer = tgr;
					return true;
				}
			}
			tapGestureRecognizer = null;
			return false;
		}

		internal static bool IsAccessibleTapGesture(this TapGestureRecognizer tap) =>
			tap.NumberOfTapsRequired == 1 && (tap.Buttons & ButtonsMask.Primary) == ButtonsMask.Primary;

		internal static bool HasAccessibleLongPressGesture(this View virtualView) =>
			HasAccessibleLongPressGesture(virtualView, out _);

		internal static bool HasAccessibleLongPressGesture(
			this View virtualView,
			[NotNullWhen(true)] out LongPressGestureRecognizer? longPressGestureRecognizer)
		{
			var gestures = virtualView.GestureRecognizers;
			for (int i = 0; i < gestures.Count; i++)
			{
				if (gestures[i] is LongPressGestureRecognizer lpgr)
				{
					longPressGestureRecognizer = lpgr;
					return true;
				}
			}
			longPressGestureRecognizer = null;
			return false;
		}
	}
}
