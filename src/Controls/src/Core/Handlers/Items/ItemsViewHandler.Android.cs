#nullable disable
using System;
using System.Collections.Generic;
using System.Text;
using AndroidX.RecyclerView.Widget;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	public abstract partial class ItemsViewHandler<TItemsView> : ViewHandler<TItemsView, RecyclerView> where TItemsView : ItemsView
	{
		protected ItemsViewHandler(PropertyMapper mapper, CommandMapper commandMapper = null) : base(mapper, commandMapper)
		{
		}

		protected abstract IItemsLayout GetItemsLayout();

		protected virtual ItemsViewAdapter<TItemsView, IItemsViewSource> CreateAdapter() => new(VirtualView);

		protected override void ConnectHandler(RecyclerView platformView)
		{
			base.ConnectHandler(platformView);
			(platformView as IMauiRecyclerView<TItemsView>)?.SetUpNewElement(VirtualView);
		}

		protected override void DisconnectHandler(RecyclerView platformView)
		{
			base.DisconnectHandler(platformView);
			(platformView as IMauiRecyclerView<TItemsView>)?.TearDownOldElement(VirtualView);
		}

		private protected override void OnDisconnected(IElement oldVirtualView, Maui.ViewExtensions.HandlerDisconnectTraversal traversal)
		{
			((TItemsView)oldVirtualView).DisconnectTemplatedItemViews(traversal);
		}

		protected override RecyclerView CreatePlatformView() =>
			new MauiRecyclerView<TItemsView, ItemsViewAdapter<TItemsView, IItemsViewSource>, IItemsViewSource>(Context, GetItemsLayout, CreateAdapter);

		public override Size GetDesiredSize(double widthConstraint, double heightConstraint)
		{
			var width = widthConstraint;
			var height = heightConstraint;

			if (!double.IsInfinity(width))
				width = Context.ToPixels(width);

			if (!double.IsInfinity(height))
				height = Context.ToPixels(height);

			UpdateEmptyViewSize(width, height);

			return base.GetDesiredSize(widthConstraint, heightConstraint);
		}

		public override void PlatformArrange(Rect frame)
		{
			var width = Context.ToPixels(frame.Width);
			var height = Context.ToPixels(frame.Height);

			UpdateEmptyViewSize(width, height);

			base.PlatformArrange(frame);
		}

		public static void MapItemsSource(ItemsViewHandler<TItemsView> handler, ItemsView itemsView)
		{
			(handler.PlatformView as IMauiRecyclerView<TItemsView>)?.UpdateItemsSource();
		}

		public static void MapHorizontalScrollBarVisibility(ItemsViewHandler<TItemsView> handler, ItemsView itemsView)
		{
			(handler.PlatformView as IMauiRecyclerView<TItemsView>)?.UpdateHorizontalScrollBarVisibility();
		}

		public static void MapVerticalScrollBarVisibility(ItemsViewHandler<TItemsView> handler, ItemsView itemsView)
		{
			(handler.PlatformView as IMauiRecyclerView<TItemsView>)?.UpdateVerticalScrollBarVisibility();
		}

		public static void MapItemTemplate(ItemsViewHandler<TItemsView> handler, ItemsView itemsView)
		{
			(handler.PlatformView as IMauiRecyclerView<TItemsView>)?.UpdateItemTemplate();
		}

		public static void MapEmptyView(ItemsViewHandler<TItemsView> handler, ItemsView itemsView)
		{
			(handler.PlatformView as IMauiRecyclerView<TItemsView>)?.UpdateEmptyView();
		}

		public static void MapEmptyViewTemplate(ItemsViewHandler<TItemsView> handler, ItemsView itemsView)
		{
			(handler.PlatformView as IMauiRecyclerView<TItemsView>)?.UpdateEmptyView();
		}

		public static void MapFlowDirection(ItemsViewHandler<TItemsView> handler, ItemsView itemsView)
		{
			(handler.PlatformView as IMauiRecyclerView<TItemsView>)?.UpdateFlowDirection();
		}

		public static void MapIsVisible(ItemsViewHandler<TItemsView> handler, ItemsView itemsView)
		{
		}

		public static void MapItemsUpdatingScrollMode(ItemsViewHandler<TItemsView> handler, ItemsView itemsView)
		{
			(handler.PlatformView as IMauiRecyclerView<TItemsView>)?.UpdateScrollingMode();
		}

		void UpdateEmptyViewSize(double width, double height)
		{
			var platformView = PlatformView;
			var adapter = platformView.GetAdapter();

			if (adapter is EmptyViewAdapter emptyViewAdapter)
			{
				double tolerance = 0.001;
				var widthChanged = Math.Abs(emptyViewAdapter.RecyclerViewWidth - width) > tolerance;
				var heightChanged = Math.Abs(emptyViewAdapter.RecyclerViewHeight - height) > tolerance;

				emptyViewAdapter.RecyclerViewWidth = width;
				emptyViewAdapter.RecyclerViewHeight = height;

				if (widthChanged || heightChanged)
				{
					// EmptyView position depends on whether the CollectionView has a header
					var structuredItemsView = VirtualView as StructuredItemsView;
					var hasHeader = (structuredItemsView?.Header ?? structuredItemsView?.HeaderTemplate) is not null;
					var emptyViewPosition = hasHeader ? 1 : 0;

					// Check if ViewHolder exists and is ready for immediate layout request
					var viewHolder = platformView.FindViewHolderForAdapterPosition(emptyViewPosition);
					if (viewHolder is not null)
					{
						// Defer the request if Android is already laying out the view.
						PlatformInterop.RequestLayoutIfNeeded(viewHolder.ItemView);
					}
					else
					{
						// ViewHolder not created yet, defer layout request to next UI loop iteration
						platformView.Post(() =>
						{
							if (!ReferenceEquals(((IElementHandler)this).PlatformView, platformView))
							{
								return;
							}
							var vh = platformView.FindViewHolderForAdapterPosition(emptyViewPosition);
							if (vh is not null)
								PlatformInterop.RequestLayoutIfNeeded(vh.ItemView);
						});
					}
				}
			}
		}
	}
}