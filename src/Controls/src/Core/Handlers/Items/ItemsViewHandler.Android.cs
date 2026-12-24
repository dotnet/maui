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
				LimitLayoutToFirstScreen((int)Context.ToPixels(frame.Y), (int)height);
			}

			base.PlatformArrange(frame);
		}

		const int FirstScreenNone = 0;
		const int FirstScreenPending = 1;
		const int FirstScreenDone = 2;

		int _firstScreenState;
		int _firstScreenPaddingBottom;
		bool _firstScreenClipToPadding;
		bool _firstScreenCompletionPosted;

		// A vertical list measured with an unbounded height (e.g. inside a ScrollView) would realize every item
		// before the first frame. Until the list has been laid out once, measure only one screen of items and
		// estimate the rest; the remaining items are realized right after the first frame, off screen.
		bool TryMeasureFirstScreen(double widthConstraint, double heightConstraint, out Size size)
		{
			size = default;
			var platformView = PlatformView;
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

			if (GetItemsLayout() is not ItemsLayout { Orientation: ItemsLayoutOrientation.Vertical }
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
			var measuredHeight = (int)(packed & 0xffffffffL);

			var realized = platformView.GetLayoutManager()?.ChildCount ?? 0;
			var itemCount = adapter.ItemCount;

			if (realized == 0 || realized >= itemCount)
			{
				// Everything fits in one screen: this is the exact size.
				if (_firstScreenState == FirstScreenPending)
				{
					CompleteFirstScreen();
				}

				_firstScreenState = FirstScreenDone;
				return false;
			}

			_firstScreenState = FirstScreenPending;
			var estimatedHeight = (int)Math.Ceiling((double)measuredHeight * itemCount / realized);
			size = Context.FromPixels(measuredWidth, estimatedHeight);
			return true;
		}

		void LimitLayoutToFirstScreen(int frameTop, int frameHeight)
		{
			var platformView = PlatformView;

			// Fill only the part of the list that can be on screen; parents are already positioned during layout.
			var windowHeight = platformView.RootView?.Height ?? 0;
			if (windowHeight <= 0)
			{
				windowHeight = Context.Resources?.DisplayMetrics?.HeightPixels ?? frameHeight;
			}

			var top = frameTop;
			if (platformView.Parent is global::Android.Views.View parent)
			{
				var location = new int[2];
				parent.GetLocationInWindow(location);
				top += location[1];
			}

			var visible = Math.Clamp(windowHeight - top, 0, frameHeight);

			if (!_firstScreenCompletionPosted)
			{
				_firstScreenCompletionPosted = true;
				_firstScreenPaddingBottom = platformView.PaddingBottom;
				_firstScreenClipToPadding = platformView.ClipToPadding;
				platformView.SetClipToPadding(false);
				platformView.Post(CompleteFirstScreen);
			}

			// The layout manager fills only the space inside the padding, so pad out the estimated remainder.
			var extra = frameHeight - visible;
			if (platformView.PaddingBottom != _firstScreenPaddingBottom + extra)
			{
				platformView.SetPadding(platformView.PaddingLeft, platformView.PaddingTop, platformView.PaddingRight, _firstScreenPaddingBottom + extra);
			}
		}

		void CompleteFirstScreen()
		{
			if (_firstScreenState == FirstScreenDone && !_firstScreenCompletionPosted)
			{
				return;
			}

			_firstScreenState = FirstScreenDone;

			if (_firstScreenCompletionPosted)
			{
				_firstScreenCompletionPosted = false;
				if (PlatformView is { } platformView)
				{
					platformView.SetClipToPadding(_firstScreenClipToPadding);
					platformView.SetPadding(platformView.PaddingLeft, platformView.PaddingTop, platformView.PaddingRight, _firstScreenPaddingBottom);
				}
			}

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