using System.Collections.Generic;
using Android.Views;

namespace Microsoft.Maui.Platform
{
	/// <summary>
	/// Tracks nested scrolling that starts in a CollectionView or CarouselView with its own vertical scroll range.
	/// Such a list keeps a drag or fling to itself, as it does on iOS, so an enclosing <see cref="MauiScrollView"/>
	/// must not scroll by the distance the list leaves unconsumed at its edge.
	/// </summary>
	/// <remarks>
	/// When a nested scrolling parent such as <see cref="MauiSwipeRefreshLayout"/> or an inner <see cref="MauiScrollView"/>
	/// passes that distance on, it becomes the target its own parent sees. Nested scrolling is dispatched synchronously
	/// on the UI thread, so each intermediate registers itself while it forwards the distance, and only a dispatch whose
	/// target is one of those intermediates is treated as coming from the list.
	/// Apps can restore the previous chaining with the "Microsoft.Maui.RuntimeFeature.IsAndroidScrollableListNestedScrollIsolationEnabled"
	/// AppContext switch set to false (see <see cref="RuntimeFeature.IsAndroidScrollableListNestedScrollIsolationEnabled"/>).
	/// </remarks>
	internal static class ScrollableListNestedScroll
	{
		static readonly List<View> s_forwardingViews = new();

		internal static bool IsFromScrollableList(View? target)
		{
			if (target is null || !RuntimeFeature.IsAndroidScrollableListNestedScrollIsolationEnabled)
			{
				return false;
			}

			if (target is IMauiRecyclerView)
			{
				return target.CanScrollVertically(-1) || target.CanScrollVertically(1);
			}

			foreach (var forwardingView in s_forwardingViews)
			{
				if (forwardingView == target)
				{
					return true;
				}
			}

			return false;
		}

		internal static void BeginForwarding(View forwardingView) => s_forwardingViews.Add(forwardingView);

		internal static void EndForwarding() => s_forwardingViews.RemoveAt(s_forwardingViews.Count - 1);
	}
}
