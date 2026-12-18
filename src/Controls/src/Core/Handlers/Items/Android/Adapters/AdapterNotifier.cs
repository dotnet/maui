#nullable disable
using AndroidX.RecyclerView.Widget;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	internal class AdapterNotifier : ICollectionChangedNotifier
	{
		readonly RecyclerView.Adapter _adapter;
		readonly ItemsViewCollectionChangedDispatcher _dispatcher;

		internal bool UsesCarouselAdapter => _adapter is CarouselViewAdapter<CarouselView, IItemsViewSource>;

		public AdapterNotifier(RecyclerView.Adapter adapter, ItemsViewCollectionChangedDispatcher dispatcher = null)
		{
			_adapter = adapter;
			_dispatcher = dispatcher;
		}

		public void NotifyDataSetChanged(bool itemsInserted = false)
		{
			if (IsValidAdapter())
			{
				if (itemsInserted && _dispatcher?.NotifyItemsInsertedWithReset is { } notify)
					notify(_adapter);
				else
					_adapter.NotifyDataSetChanged();
			}
		}

		public void NotifyItemChanged(IItemsViewSource source, int startIndex)
		{
			if (IsValidAdapter())
				_adapter.NotifyItemChanged(startIndex);
		}

		public void NotifyItemInserted(IItemsViewSource source, int startIndex)
		{
			if (IsValidAdapter())
			{
				_adapter.NotifyItemInserted(startIndex);
			}
		}

		public void NotifyItemMoved(IItemsViewSource source, int fromPosition, int toPosition)
		{
			if (IsValidAdapter())
			{
				_adapter.NotifyItemMoved(fromPosition, toPosition);
			}
		}

		public void NotifyItemRangeChanged(IItemsViewSource source, int start, int count)
		{
			if (IsValidAdapter())
				_adapter.NotifyItemRangeChanged(start, count);
		}

		public void NotifyItemRangeInserted(IItemsViewSource source, int startIndex, int count)
		{
			if (IsValidAdapter())
			{
				_adapter.NotifyItemRangeInserted(startIndex, count);
			}
		}

		public void NotifyItemRangeRemoved(IItemsViewSource source, int startIndex, int count)
		{
			if (IsValidAdapter())
			{
				_adapter.NotifyItemRangeRemoved(startIndex, count);
			}
		}

		public void NotifyItemRemoved(IItemsViewSource source, int startIndex)
		{
			if (IsValidAdapter())
			{
				_adapter.NotifyItemRemoved(startIndex);
			}
		}

		internal bool IsValidAdapter()
		{
			if (_adapter == null || _adapter.IsDisposed())
				return false;

			return true;
		}
	}
}
