#nullable enable
using System;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	/// <summary>
	/// Prefix-sum table of group start offsets for a grouped items source, so that the total count is O(1)
	/// and mapping a flat position to its group is O(log groups) instead of a linear walk over the groups.
	/// </summary>
	/// <remarks>
	/// The owner fills the table with <see cref="Reset"/> and one <see cref="Append"/> per group, and must call
	/// <see cref="Invalidate"/> whenever a group is added, removed, moved or replaced, or the item count of any
	/// group changes (including changes made while change observation is disabled, as reordering does).
	/// </remarks>
	internal sealed class GroupOffsetTable
	{
		// _offsets[g] is the number of items in the groups before g; _offsets[_groupCount] is the total.
		int[] _offsets = new int[1];
		int _groupCount;
		uint _version;
		uint _buildVersion;

		public bool IsValid { get; private set; }

		public int GroupCount => _groupCount;

		public int TotalCount => _offsets[_groupCount];

		public void Invalidate()
		{
			_version++;
			IsValid = false;
		}

		public void Reset(int groupCount)
		{
			if (_offsets.Length < groupCount + 1)
			{
				// Grow geometrically so that adding groups one at a time doesn't reallocate on every rebuild.
				_offsets = new int[Math.Max(groupCount + 1, _offsets.Length * 2)];
			}

			_offsets[0] = 0;
			_groupCount = 0;
			_buildVersion = _version;
			IsValid = false;
		}

		public void Append(int groupItemCount)
		{
			_offsets[_groupCount + 1] = _offsets[_groupCount] + groupItemCount;
			_groupCount++;
		}

		public void Complete() => IsValid = _buildVersion == _version;

		public int GetGroupStart(int group) => _offsets[group];

		/// <summary>
		/// Maps a position (already adjusted for the ItemsView header, and not negative) to its group and the
		/// index within that group. Empty groups are skipped, and positions past the end resolve into the last group.
		/// </summary>
		public (int group, int index) GetGroupAndIndex(int position)
		{
			var lastGroup = _groupCount - 1;

			if (lastGroup <= 0)
			{
				return (0, position);
			}

			// Find the first group (before the last one) whose end lies after the position.
			int low = 0;
			int high = lastGroup;

			while (low < high)
			{
				int mid = low + ((high - low) >> 1);

				if (_offsets[mid + 1] > position)
				{
					high = mid;
				}
				else
				{
					low = mid + 1;
				}
			}

			return (low, position - _offsets[low]);
		}
	}
}
