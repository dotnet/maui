namespace Microsoft.Maui
{
	/// <summary>
	/// Implemented by layouts that track their children's <see cref="IView.ZIndex"/> values, so that
	/// layout handlers can skip z-index ordering work when it cannot change the result.
	/// </summary>
	internal interface IZIndexTrackingLayout
	{
		/// <summary>
		/// Gets a value indicating whether every child currently has a <see cref="IView.ZIndex"/> of 0.
		/// When <see langword="true"/>, a child's z-ordered handler index equals its index in the layout.
		/// </summary>
		bool AllChildrenHaveDefaultZIndex { get; }
	}
}
