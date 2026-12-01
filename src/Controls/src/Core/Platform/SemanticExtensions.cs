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
			foreach (var gesture in virtualView.GestureRecognizers)
			{
				if (gesture is TapGestureRecognizer tgr && tgr.IsAccessibleTapGesture())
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
			foreach (var gesture in virtualView.GestureRecognizers)
			{
				if (gesture is LongPressGestureRecognizer lpgr)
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
