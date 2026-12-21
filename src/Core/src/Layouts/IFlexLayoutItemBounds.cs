#nullable enable
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Layouts
{
	/// <summary>
	/// Implemented by an <see cref="IFlexLayout"/> whose flex frames do not always include the
	/// child's margins, so <see cref="FlexLayoutManager"/> can measure and arrange the child with
	/// the bounds <see cref="IView.Arrange(Rect)"/> expects.
	/// </summary>
	internal interface IFlexLayoutItemBounds
	{
		/// <summary>
		/// Returns the bounds to arrange <paramref name="view"/> in, including its margins.
		/// </summary>
		Rect GetFlexItemBounds(IView view);
	}
}
