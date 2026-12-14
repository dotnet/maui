using System;
using System.Collections;

namespace Microsoft.Maui.Controls.Handlers.Items;

internal static class ItemsSourceHelper
{
	public static int IndexOf(IEnumerable source, object? item, int count)
	{
		if (source is IList list)
		{
			for (int index = 0; index < count; index++)
			{
				if (Equals(index < list.Count ? list[index] : null, item))
					return index;
			}

			return -1;
		}

		if (count <= 0)
			return -1;

		var enumerator = source.GetEnumerator();
		try
		{
			for (int index = 0; index < count; index++)
			{
				if (!enumerator.MoveNext())
					return item is null ? index : -1;
				if (Equals(enumerator.Current, item))
					return index;
			}
			return -1;
		}
		finally
		{
			(enumerator as IDisposable)?.Dispose();
		}
	}
}
