namespace Microsoft.Maui.Controls.Handlers.Items;

/// <summary>
/// Implemented by a collection view controller that needs to know of every invalidation of its
/// <see cref="MauiCollectionView"/>'s layout. UIKit applies self-sizing and the content offset adjustments that come
/// with it there, including ones it makes outside a layout pass of the view, as when the Mac Catalyst focus system
/// realizes cells around the viewport.
/// </summary>
internal interface ILayoutInvalidationListener
{
	/// <summary>Called before the layout applies an invalidation.</summary>
	void LayoutInvalidating();

	/// <summary>Called after the layout applied an invalidation.</summary>
	void LayoutInvalidated();
}
