#nullable disable
using AndroidX.RecyclerView.Widget;
using AView = Android.Views.View;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	internal class CarouselViewOnScrollListener : RecyclerViewScrollListener<CarouselView, IItemsViewSource>
	{
		readonly CarouselView _carouselView;
		readonly CarouselViewLoopManager _carouselViewLoopManager;

		public CarouselViewOnScrollListener(ItemsView itemsView, ItemsViewAdapter<CarouselView, IItemsViewSource> itemsViewAdapter, CarouselViewLoopManager carouselViewLoopManager) : base((CarouselView)itemsView, itemsViewAdapter, true)
		{
			_carouselView = itemsView as CarouselView;
			_carouselViewLoopManager = carouselViewLoopManager;
		}

		public override void OnScrollStateChanged(RecyclerView recyclerView, int state)
		{
			base.OnScrollStateChanged(recyclerView, state);

			if (_carouselView.IsSwipeEnabled)
			{
				if (state == RecyclerView.ScrollStateDragging)
					_carouselView.SetIsDragging(true);
				else
					_carouselView.SetIsDragging(false);
			}

			_carouselView.IsScrolling = state != RecyclerView.ScrollStateIdle;
		}

		public override void OnScrolled(RecyclerView recyclerView, int dx, int dy)
		{
			base.OnScrolled(recyclerView, dx, dy);

			if (_carouselView.Loop)
			{
				//We could have a race condition where we are scrolling our collection to center the first item
				//We save that ScrollToEventARgs and call it again
				_carouselViewLoopManager.CheckPendingScrollToEvents(recyclerView);
			}
		}

		protected override (int First, int Center, int Last) GetVisibleItemsIndex(RecyclerView recyclerView)
		{
			var firstVisibleItemIndex = -1;
			var lastVisibleItemIndex = -1;
			var centerItemIndex = -1;

			if (ItemsViewAdapter is { } adapter && recyclerView.GetAdapter() == adapter &&
				recyclerView.GetLayoutManager() is LinearLayoutManager linearLayoutManager)
			{
				var firstView = recyclerView.FindViewHolderForAdapterPosition(linearLayoutManager.FindFirstVisibleItemPosition());
				var lastView = recyclerView.FindViewHolderForAdapterPosition(linearLayoutManager.FindLastVisibleItemPosition());
				var centerView = recyclerView.GetCenteredView();
				var count = adapter.ItemsSource.Count;
				firstVisibleItemIndex = GetItemIndex(recyclerView, firstView?.ItemView, count, _carouselView.Loop);
				lastVisibleItemIndex = GetItemIndex(recyclerView, lastView?.ItemView, count, _carouselView.Loop);
				centerItemIndex = GetItemIndex(recyclerView, centerView, count, _carouselView.Loop);
			}

			return (firstVisibleItemIndex, centerItemIndex, lastVisibleItemIndex);
		}

		internal static int GetItemIndex(RecyclerView recyclerView, AView view, int count, bool loop)
		{
			if (view is not ItemContentView || count == 0)
				return RecyclerView.NoPosition;

			// Looking up the binding context would report the first equal item, not this occurrence.
			var position = recyclerView.GetChildAdapterPosition(view);
			if (position < 0 || (!loop && position >= count))
				return RecyclerView.NoPosition;

			return loop ? position % count : position;
		}
	}
}
