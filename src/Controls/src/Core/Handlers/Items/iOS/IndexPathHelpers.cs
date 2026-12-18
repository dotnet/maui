#nullable disable
using Foundation;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	public static class IndexPathHelpers
	{
		public static NSIndexPath[] GenerateIndexPathRange(int section, int startIndex, int count)
		{
			var result = new NSIndexPath[count];

			for (int n = 0; n < count; n++)
			{
				result[n] = NSIndexPath.Create(section, startIndex + n);
			}

			return result;
		}

		public static NSIndexPath[] GenerateLoopedIndexPathRange(int section, int sectionCount, int iterations, int startIndex, int count)
		{
			var result = new NSIndexPath[iterations * count];
			var step = sectionCount / iterations;

			for (int r = 0; r < iterations; r++)
			{
				for (int n = 0; n < count; n++)
				{
					var index = startIndex + (r * step) + n;
					result[(r * count) + n] = NSIndexPath.Create(section, index);
				}
			}

			return result;
		}

		internal static int GetGroupedTapIndex(this IItemsViewSource source, NSIndexPath indexPath)
		{
			var group = (int)indexPath.Section;
			var index = group + 1 + (int)indexPath.Item;
			for (int section = 0; section < group; section++)
				index += source.ItemCountInGroup(section);

			return index;
		}

		public static bool IsIndexPathValid(this IItemsViewSource source, NSIndexPath indexPath)
		{
			if (indexPath.Section >= source.GroupCount)
			{
				return false;
			}

			if (indexPath.Item >= source.ItemCountInGroup(indexPath.Section))
			{
				return false;
			}

			return true;
		}
	}
}
