using System.Collections.Generic;
using AndroidX.CustomView.PoolingContainer;
using AndroidX.RecyclerView.Widget;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	sealed class ItemViewRecyclePool : RecyclerView.RecycledViewPool
	{
		public override void SetMaxRecycledViews(int viewType, int max)
		{
			List<RecyclerView.ViewHolder>? evicted = null;
			while (max >= 0 && GetRecycledViewCount(viewType) > max)
			{
				// AndroidX trims without notifying pooling listeners. Take the entries out first.
				var holder = GetRecycledView(viewType);
				if (holder is null)
				{
					// AndroidX skips entries still in a transition overlay when taking from the pool.
					Clear();
					break;
				}

				(evicted ??= new()).Add(holder);
			}

			base.SetMaxRecycledViews(viewType, max);
			if (evicted is not null)
			{
				foreach (var holder in evicted)
				{
					PoolingContainer.CallPoolingContainerOnRelease(holder.ItemView);
				}
			}
		}
	}
}
