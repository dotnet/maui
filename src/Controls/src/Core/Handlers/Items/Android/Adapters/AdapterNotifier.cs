#nullable disable
using AndroidX.RecyclerView.Widget;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	internal class AdapterNotifier : ICollectionChangedNotifier
	{
		readonly RecyclerView.Adapter _adapter;
		(int Start, int Change)? _pendingItemCountChange;
		(int From, int To)? _pendingItemMove;
		(int Start, int Count)? _pendingRangeChange;

		public AdapterNotifier(RecyclerView.Adapter adapter)
		{
			_adapter = adapter;
		}

		public void NotifyDataSetChanged()
		{
			if (IsValidAdapter())
				_adapter.NotifyDataSetChanged();
		}

		public void NotifyItemChanged(IItemsViewSource source, int startIndex)
		{
			PublishRangeChange(startIndex, 1, singleItem: true);
		}

		public void NotifyItemInserted(IItemsViewSource source, int startIndex)
		{
			NotifyItemRangeInserted(source, startIndex, 1);
		}

		public void NotifyItemMoved(IItemsViewSource source, int fromPosition, int toPosition)
		{
			if (IsValidAdapter())
			{
				var previousMove = _pendingItemMove;
				_pendingItemMove = (fromPosition, toPosition);
				try
				{
					_adapter.NotifyItemMoved(fromPosition, toPosition);
				}
				finally
				{
					_pendingItemMove = previousMove;
				}
			}
		}

		internal bool TryConsumeItemMove(int fromPosition, int toPosition)
		{
			if (_pendingItemMove != (fromPosition, toPosition))
				return false;

			_pendingItemMove = null;
			return true;
		}

		public void NotifyItemRangeChanged(IItemsViewSource source, int start, int end) =>
			NotifyItemRangeChanged(start, end, reconcileGroupBoundaries: false);

		internal void NotifyItemRangeChanged(int start, int count, bool reconcileGroupBoundaries) =>
			PublishRangeChange(start, count, singleItem: false, reconcileGroupBoundaries);

		void PublishRangeChange(int start, int count, bool singleItem, bool reconcileGroupBoundaries = false)
		{
			if (IsValidAdapter())
			{
				var previousChange = _pendingRangeChange;
				_pendingRangeChange = reconcileGroupBoundaries ? null : (start, count);
				try
				{
					if (singleItem)
						_adapter.NotifyItemChanged(start);
					else
						_adapter.NotifyItemRangeChanged(start, count);
				}
				finally
				{
					_pendingRangeChange = previousChange;
				}
			}
		}

		internal bool TryConsumeRangeChange(int start, int count)
		{
			if (_pendingRangeChange != (start, count))
				return false;

			_pendingRangeChange = null;
			return true;
		}

		public void NotifyItemRangeInserted(IItemsViewSource source, int startIndex, int count)
		{
			PublishItemCountChange(startIndex, count, inserting: true);
		}

		public void NotifyItemRangeRemoved(IItemsViewSource source, int startIndex, int count)
		{
			PublishItemCountChange(startIndex, count, inserting: false);
		}

		public void NotifyItemRemoved(IItemsViewSource source, int startIndex)
		{
			NotifyItemRangeRemoved(source, startIndex, 1);
		}

		void PublishItemCountChange(int start, int count, bool inserting)
		{
			if (!IsValidAdapter())
				return;

			// Adapter observers run synchronously and can publish a different native update.
			var previousChange = _pendingItemCountChange;
			_pendingItemCountChange = (start, inserting ? count : -count);
			try
			{
				if (inserting)
					_adapter.NotifyItemRangeInserted(start, count);
				else
					_adapter.NotifyItemRangeRemoved(start, count);
			}
			finally
			{
				_pendingItemCountChange = previousChange;
			}
		}

		internal bool TryConsumeItemCountChange(int start, int change)
		{
			if (_pendingItemCountChange != (start, change))
				return false;

			_pendingItemCountChange = null;
			return true;
		}

		internal bool IsValidAdapter()
		{
			if (_adapter == null || _adapter.IsDisposed())
				return false;

			return true;
		}
	}
}
