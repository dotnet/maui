#nullable disable
using Android.Graphics.Drawables;
using Android.Views;
using AndroidX.RecyclerView.Widget;
using AndroidX.ViewPager2.Widget;
using AView = Android.Views.View;

namespace Microsoft.Maui.Controls.Platform
{
	public static class ViewExtensions
	{
		public static void SetBackground(this AView view, Drawable drawable)
		{
			view.Background = drawable;
		}

		public static void EnsureId(this AView view)
		{
			if (!view.IsAlive())
			{
				return;
			}

			if (view.Id == AView.NoId)
			{
				view.Id = AView.GenerateViewId();
			}
		}

		public static bool SetElevation(this AView view, float value)
		{
			if (!view.IsAlive())
				return false;

			view.Elevation = value;
			return true;
		}

		internal static void MaybeRequestLayout(this AView view)
		{
			if (!view.IsInLayout && !view.IsLayoutRequested)
				view.RequestLayout();
		}

		internal static void FocusDescendantsOnly(this ViewPager2 pager)
		{
			// ViewPager2's internal RecyclerView is focusable and page-sized; keep it out of
			// keyboard navigation (even when the page has no focusable controls) while
			// still letting the page's controls receive focus.
			if (pager.GetChildAt(0) is RecyclerView recyclerView)
			{
				recyclerView.DescendantFocusability = DescendantFocusability.AfterDescendants;
				recyclerView.Focusable = false;
				recyclerView.FocusableInTouchMode = false;
			}
		}
	}
}
