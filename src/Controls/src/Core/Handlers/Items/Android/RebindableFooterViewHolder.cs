#nullable disable
using Android.Content;
using Android.Views;
using Android.Widget;
using AndroidX.RecyclerView.Widget;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	sealed class RebindableFooterViewHolder(Context context) : RecyclerView.ViewHolder(new FrameLayout(context))
	{
		ItemContentView _viewHost;
		TextView _textHost;
		View _realizedView;

		public void Bind(StructuredItemsView itemsView)
		{
			var host = (FrameLayout)ItemView;
			if (itemsView.Footer is View view)
			{
				if (ReferenceEquals(_realizedView, view))
				{
					var nativeContent = _viewHost.NativeContent;
					if (ReferenceEquals((nativeContent.Container ?? nativeContent.Platform)?.Parent, _viewHost))
						return;
				}

				Recycle(itemsView);
				_viewHost ??= new ItemContentView(host.Context);
				_viewHost.RealizeContent(view, itemsView);
				_realizedView = view;
				host.AddView(_viewHost);

				if (view.Parent != itemsView)
					itemsView.AddLogicalChild(view);
			}
			else
			{
				if (_realizedView is not null)
					Recycle(itemsView);

				_textHost ??= new TextView(host.Context) { Gravity = GravityFlags.Center };
				_textHost.Text = itemsView.Footer?.ToString();
				if (_textHost.Parent is null)
					host.AddView(_textHost);
			}
		}

		public void Recycle(ItemsView itemsView)
		{
			var host = (FrameLayout)ItemView;
			if (_realizedView is { } view)
			{
				var nativeContent = _viewHost.NativeContent;
				var parent = (nativeContent.Container ?? nativeContent.Platform)?.Parent;
				_realizedView = null;
				_viewHost.Recycle(view, nativeContent);
				host.RemoveView(_viewHost);

				// The same footer may already have moved to a different holder.
				if ((parent is null || ReferenceEquals(parent, _viewHost)) && view.Parent == itemsView)
				{
					if (itemsView is CollectionView collectionView && ReferenceEquals(collectionView.Footer, view))
					{
						if (collectionView.RecycledFooterView is { } recycledFooter)
							recycledFooter.SetTarget(view);
						else
							collectionView.RecycledFooterView = new(view);
					}

					itemsView.RemoveLogicalChild(view);
				}
			}
			else if (_textHost?.Parent == host)
			{
				_textHost.Text = null;
				host.RemoveView(_textHost);
			}
		}
	}
}
