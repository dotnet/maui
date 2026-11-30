using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Platform;

namespace Microsoft.Maui.Controls
{
	public partial class VisualElement : IContentViewAccessibility
	{
		bool IContentViewAccessibility.HasAccessibleTap => this is View view && view.HasAccessibleTapGesture();
		bool? IContentViewAccessibility.IsInAccessibleTree => AutomationProperties.GetIsInAccessibleTree(this);
	}
}