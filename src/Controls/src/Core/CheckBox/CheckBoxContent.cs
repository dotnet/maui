#nullable enable

namespace Microsoft.Maui.Controls
{
	static class CheckBoxContent
	{
		internal static bool IsValid(View owner, object? content)
		{
			if (content is null or string)
			{
				return true;
			}

			if (content is not View view ||
				(view.Parent is { } parent && !ReferenceEquals(parent, owner)) ||
				(view.RealParent is { } realParent && !ReferenceEquals(realParent, owner)))
			{
				return false;
			}

			for (Element? ancestor = owner; ancestor is not null; ancestor = ancestor.RealParent)
			{
				if (ReferenceEquals(ancestor, view))
				{
					return false;
				}
			}

			return true;
		}

		internal static void UpdateLogicalChildren(View owner, object? previous, object? next)
		{
			if (previous is View oldView)
			{
				owner.RemoveLogicalChild(oldView);
				if (oldView.RealParent is null)
				{
					oldView.DisconnectHandlers();
				}
			}

			if (next is View newView)
			{
				owner.AddLogicalChild(newView);
			}
		}
	}
}
