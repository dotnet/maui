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
			_firstScreenLimitedView = null;
			_firstScreenState = FirstScreenNone;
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

			if (TryMeasureFirstScreen(widthConstraint, heightConstraint, out var firstScreenSize))
			{
				return firstScreenSize;
			}

			return base.GetDesiredSize(widthConstraint, heightConstraint);
		}

		public override void PlatformArrange(Rect frame)
		{
			var width = Context.ToPixels(frame.Width);
			var height = Context.ToPixels(frame.Height);

			UpdateEmptyViewSize(width, height);

			if (_firstScreenState == FirstScreenPending)
			{
				frame = LimitFrameToFirstScreen(frame);
			}

			base.PlatformArrange(frame);
		}

		const int FirstScreenNone = 0;
		const int FirstScreenPending = 1;
		const int FirstScreenDone = 2;

		int _firstScreenState;
		RecyclerView _firstScreenLimitedView;
		Size _firstScreenSize;
		double _firstScreenWidthConstraint;

		// A vertical list measured with an unbounded height (e.g. inside a ScrollView) would realize every item
		// before the first frame. Until the list has been laid out once, measure only a few items and estimate
		// the total height; the items below the visible part of the window are realized right after the first frame.
		bool TryMeasureFirstScreen(double widthConstraint, double heightConstraint, out Size size)
		{
			size = default;
			var platformView = (RecyclerView)((IElementHandler)this).PlatformView;
			IView virtualView = VirtualView;

			if (_firstScreenState == FirstScreenDone || !double.IsInfinity(heightConstraint) || platformView is null || virtualView is null)
			{
				return false;
			}

			if (_firstScreenState == FirstScreenNone && platformView.IsLaidOut)
			{
				_firstScreenState = FirstScreenDone;
				return false;
			}

			if (_firstScreenLimitedView is not null)
			{
				// Keep the estimate while the first screen is pending, unless the width changed.
				if (widthConstraint == _firstScreenWidthConstraint)
				{
					size = _firstScreenSize;
					return true;
				}

				_firstScreenLimitedView = null;
				_firstScreenState = FirstScreenDone;
				return false;
			}

			if (virtualView is CarouselView
				|| GetItemsLayout() is not LinearItemsLayout { Orientation: ItemsLayoutOrientation.Vertical }
				|| platformView.GetLayoutManager() is not LinearLayoutManager layoutManager
				|| platformView is not IFirstLayoutDeferralTarget { PositionsFirstLayout: false }
				|| platformView.GetAdapter() is not { } adapter || adapter is EmptyViewAdapter || adapter.ItemCount < 2)
			{
				return false;
			}

			var heightSpec = Context.CreateMeasureSpec(heightConstraint, virtualView.Height, virtualView.MinimumHeight, virtualView.MaximumHeight);
			var screenHeight = Context.Resources?.DisplayMetrics?.HeightPixels ?? 0;
			if (heightSpec.GetMode() != global::Android.Views.MeasureSpecMode.Unspecified || screenHeight <= 0)
			{
				return false;
			}

			var widthSpec = Context.CreateMeasureSpec(widthConstraint, virtualView.Width, virtualView.MinimumWidth, virtualView.MaximumWidth);
			var packed = PlatformInterop.MeasureAndGetWidthAndHeight(platformView,
				widthSpec, global::Android.Views.MeasureSpecMode.AtMost.MakeMeasureSpec(Math.Max(1, screenHeight / 4)));
			var measuredWidth = (int)(packed >> 32);

			var realized = layoutManager.ChildCount;
			var itemCount = adapter.ItemCount;

			if (realized == 0 || realized >= itemCount)
			{
				// Everything fits in the sampled height, so the regular measure is exact and cheap.
				_firstScreenState = FirstScreenDone;
				return false;
			}

			// The measured height is clamped to the sampled height while the last realized item usually extends
			// past it, so estimate from the realized items' own bounds (including item spacing decorations).
			var first = layoutManager.GetChildAt(0);
			var last = layoutManager.GetChildAt(realized - 1);
			var realizedHeight = layoutManager.GetDecoratedBottom(last) - layoutManager.GetDecoratedTop(first);
			if (realizedHeight <= 0)
			{
				_firstScreenState = FirstScreenDone;
				return false;
			}

			_firstScreenState = FirstScreenPending;
			var estimatedHeight = platformView.PaddingTop + platformView.PaddingBottom
				+ (int)Math.Ceiling((double)realizedHeight * itemCount / realized);
			size = Context.FromPixels(measuredWidth, estimatedHeight);
			_firstScreenSize = size;
			_firstScreenWidthConstraint = widthConstraint;
			return true;
		}

		// The layout manager realizes items for the whole height it is laid out with, so lay the platform view out
		// with only the part of the estimated frame that can be on screen. Layouts keep the estimated frame.
		Rect LimitFrameToFirstScreen(Rect frame)
		{
			var platformView = PlatformView;

			if (platformView is IFirstLayoutDeferralTarget { PositionsFirstLayout: true })
			{
				// A scroll requested after the measure needs the whole list; measure it for real instead.
				_firstScreenLimitedView = null;
				_firstScreenState = FirstScreenDone;
				(VirtualView as IView)?.InvalidateMeasure();
				return frame;
			}

			var windowHeight = platformView.RootView?.Height ?? 0;
			if (windowHeight <= 0)
			{
				windowHeight = Context.Resources?.DisplayMetrics?.HeightPixels ?? 0;
			}

			// The frame is relative to the parent of the outermost platform view (a wrapper view when one exists).
			var top = (int)Context.ToPixels(frame.Y);
			var outermostView = (((IViewHandler)this).ContainerView as global::Android.Views.View) ?? platformView;
			if (outermostView.Parent is global::Android.Views.View parent)
			{
				var location = new int[2];
				parent.GetLocationInWindow(location);
				top += location[1];
			}

			if (_firstScreenLimitedView is null)
			{
				_firstScreenLimitedView = platformView;
				platformView.Post(() =>
				{
					if (ReferenceEquals(_firstScreenLimitedView, platformView) && ReferenceEquals(((IElementHandler)this).PlatformView, platformView))
					{
						CompleteFirstScreen();
					}
				});
			}

			var visibleHeight = Context.FromPixels(Math.Max(0, windowHeight - top));
			return visibleHeight < frame.Height ? new Rect(frame.X, frame.Y, frame.Width, visibleHeight) : frame;
		}

		void CompleteFirstScreen()
		{
			_firstScreenState = FirstScreenDone;
			if (_firstScreenLimitedView is IFirstLayoutDeferralTarget recyclerView)
			{
				// Only the height changes from the limited to the real size; the realized items' measures stay valid.
				recyclerView.KeepItemMeasuresOnNextHeightChange();
				recyclerView.CompleteDeferredFirstLayoutOnNextLayout();
			}

			_firstScreenLimitedView = null;
			(VirtualView as IView)?.InvalidateMeasure();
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