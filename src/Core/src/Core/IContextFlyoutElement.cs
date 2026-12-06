namespace Microsoft.Maui
{
	/// <summary>
	/// Represents a view that can contain a context flyout menu, which is usually represented as a right-click menu.
	/// </summary>
	public interface IContextFlyoutElement
	{
		/// <summary>
		/// Gets the <see cref="ContextFlyout"/> for the view. Menu flyouts, menu flyout subitems, and menu flyout separators can be added to the context flyout.
		/// </summary>
		/// <remarks>
		/// <b>Breaking change:</b> On Android, iOS, Mac Catalyst, and Windows, compatibility renderers that auto-package child views
		/// now skip the context flyout when it is also a logical child that implements <see cref="IView"/>.
		/// If your app relied on the flyout's native view being included, call
		/// <c>System.AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.UseLegacyContextFlyoutViewPackaging", true)</c>
		/// at app startup to restore the previous behavior. Standard menu flyouts are not views and are unaffected.
		/// </remarks>
		IFlyout? ContextFlyout { get; }
	}
}
