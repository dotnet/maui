using System;

namespace Microsoft.Maui.Controls;

internal struct ToolbarItemGroupTracker
{
	bool _hasItem;
	string? _previousGroup;

	public bool StartsNewGroup(string? group)
	{
		bool startsNewGroup = _hasItem && !string.Equals(_previousGroup, group, StringComparison.Ordinal);
		_hasItem = true;
		_previousGroup = group;
		return startsNewGroup;
	}
}
