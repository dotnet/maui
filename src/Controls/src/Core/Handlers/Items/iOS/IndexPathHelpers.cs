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

	internal struct VisibleItemIndexPaths
	{
		nint _firstSection, _firstRow, _lastSection, _lastRow, _minRow;

		public NSIndexPath First { get; private set; }
		public NSIndexPath Last { get; private set; }
		public NSIndexPath FirstByRow { get; private set; }

		public void Track(NSIndexPath path)
		{
			var section = path.Section;
			var row = path.Row;

			// Match a stable section/row sort for the bounds and a stable row-only sort for the center fallback.
			if (First is null || section < _firstSection || (section == _firstSection && row < _firstRow))
			{
				First = path;
				_firstSection = section;
				_firstRow = row;
			}

			if (Last is null || section > _lastSection || (section == _lastSection && row >= _lastRow))
			{
				Last = path;
				_lastSection = section;
				_lastRow = row;
			}

			if (FirstByRow is null || row < _minRow)
			{
				FirstByRow = path;
				_minRow = row;
			}
		}
	}
}
