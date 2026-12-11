using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Platform;

namespace Microsoft.Maui.Controls
{
	public partial class VisualElement : IContentViewAccessibility
	{
		bool IContentViewAccessibility.HasAccessibleGesture =>
			this is View view && (view.HasAccessibleTapGesture(searchAll: true) || view.HasAccessibleLongPressGesture());
		bool? IContentViewAccessibility.IsInAccessibleTree => AutomationProperties.GetIsInAccessibleTree(this);
	}
}