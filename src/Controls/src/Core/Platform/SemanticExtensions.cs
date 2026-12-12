using System.Diagnostics.CodeAnalysis;

namespace Microsoft.Maui.Controls.Platform
{
	public static partial class SemanticExtensions
	{
		internal static bool HasAccessibleTapGesture(this View virtualView, bool searchAll = false) =>
			HasAccessibleTapGesture(virtualView, out _, searchAll);

		internal static bool HasAccessibleTapGesture(
			this View virtualView,
			[NotNullWhen(true)] out TapGestureRecognizer? tapGestureRecognizer,
			bool searchAll = false)
		{
			var gestures = virtualView.GestureRecognizers;
			for (int i = 0; i < gestures.Count; i++)
			{
				if (gestures[i] is not TapGestureRecognizer { NumberOfTapsRequired: 1 } tap)
					continue;

				if (tap.IsAccessibleTapGesture())
				{
					tapGestureRecognizer = tap;
					return true;
				}

				// The legacy activation path leaves dispatch to the platform if the first single tap is not primary.
				if (!searchAll)
					break;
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
