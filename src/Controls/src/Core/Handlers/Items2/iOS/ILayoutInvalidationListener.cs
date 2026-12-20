namespace Microsoft.Maui.Controls.Handlers.Items2;

/// <summary>
/// Implemented by the data source of a collection view whose layout reports its invalidations. UIKit applies
/// self-sizing and the content offset adjustments that come with it there, including ones it makes outside a
/// layout pass of the view, as when the Mac Catalyst focus system realizes cells around the viewport.
/// </summary>
internal interface ILayoutInvalidationListener
{
	/// <summary>Called before the layout applies an invalidation.</summary>
	void LayoutInvalidating();

	/// <summary>Called after the layout applied an invalidation.</summary>
	void LayoutInvalidated();
}
