using Android.Content;

namespace Microsoft.Maui.Platform
{
	// Cast to a managed interface so Android's type map does not make an unused MauiSwipeView constructible.
	internal interface IMauiSwipeView
	{
		Context? Context { get; }
		int MeasuredHeight { get; }
		void UpdateIsVisibleSwipeItem(ISwipeItem item);
	}
}
