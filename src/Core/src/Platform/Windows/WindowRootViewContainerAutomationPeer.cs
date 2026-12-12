using System.Collections.Generic;
using Microsoft.UI.Xaml.Automation.Peers;

namespace Microsoft.Maui.Platform;
internal partial class WindowRootViewContainerAutomationPeer : FrameworkElementAutomationPeer
{
	internal WindowRootViewContainerAutomationPeer(WindowRootViewContainer owner) : base(owner) { }

	protected override bool IsControlElementCore() => false;

	protected override bool IsContentElementCore() => false;

	protected override IList<AutomationPeer>? GetChildrenCore()
	{
		var children = base.GetChildrenCore();
		if (children is null || Owner is not WindowRootViewContainer container)
		{
			return children;
		}

		var visibleChildren = new List<AutomationPeer>(children.Count);
		for (int i = 0; i < children.Count; i++)
		{
			var child = children[i];
			if (!container.IsInsideCoveredPage(child))
			{
				visibleChildren.Add(child);
			}
		}

		return visibleChildren;
	}
}
