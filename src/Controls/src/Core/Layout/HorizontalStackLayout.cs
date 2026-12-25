#nullable disable
using Microsoft.Maui.Layouts;

namespace Microsoft.Maui.Controls
{
	[ContentProperty(nameof(Children))]
	public class HorizontalStackLayout : StackBase, IStackLayoutOrientation
	{
		bool? IStackLayoutOrientation.IsHorizontal =>
			_layoutManager is HorizontalStackLayoutManager manager &&
			manager.GetType() == typeof(HorizontalStackLayoutManager) &&
			ReferenceEquals(manager.Stack, this) ? true : null;

		bool IStackLayoutOrientation.UsesStandardSlots => true;

		protected override ILayoutManager CreateLayoutManager() => new HorizontalStackLayoutManager(this);

		protected override LayoutConstraint ComputeConstraintForView(View view)
		{
			if ((Constraint & LayoutConstraint.VerticallyFixed) != 0 && view.VerticalOptions.Alignment == LayoutAlignment.Fill)
			{
				return LayoutConstraint.VerticallyFixed;
			}
			else
			{
				return LayoutConstraint.None;
			}
		}
	}
}
