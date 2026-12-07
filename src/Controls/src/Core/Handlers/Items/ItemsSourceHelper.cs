using System;
using System.Collections;

namespace Microsoft.Maui.Controls.Handlers.Items;

internal static class ItemsSourceHelper
{
	public static int IndexOf(IEnumerable source, object? item)
	{
		if (source is IList list)
		{
			int count = list.Count;
			for (int index = 0; index < count; index++)
			{
				if (Equals(list[index], item))
					return index;
			}

			return -1;
		}

		return source.IndexOf(item!);
	}
}
