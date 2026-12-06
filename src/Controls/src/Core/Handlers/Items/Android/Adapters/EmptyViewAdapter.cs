#nullable disable
using System;
using System.Collections.Generic;
using Android.Content;
using Android.Views;
using Android.Widget;
using AndroidX.RecyclerView.Widget;
using Microsoft.Maui.Controls.Internals;
using AView = Android.Views.View;
using Object = Java.Lang.Object;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	public class EmptyViewAdapter : RecyclerView.Adapter
	{
		double? _headerHeight;
		int? _headerWidth;
		int _headerViewType;
		object _headerView;
		DataTemplate _headerViewTemplate;

		double? _footerHeight;
		int? _footerWidth;
		int _footerViewType;
		object _footerView;
		DataTemplate _footerViewTemplate;

		int _emptyItemViewType;
		object _emptyView;
		DataTemplate _emptyViewTemplate;
		bool _emptyViewLayoutPending;
		HashSet<AView> _customSideViews;

		// The view types are negative and never reused, so they can't match the view types of the items adapter,
		// whose view holders RecyclerView reuses from the same pool when it swaps between the two adapters
		int _lastViewType = -1;

		public object Header
		{
			get => _headerView;
			set
			{
				_headerView = value;
				_headerViewType = NextViewType();
				_headerHeight = null;
				_headerWidth = null;
			}
		}

		public DataTemplate HeaderTemplate
		{
			get => _headerViewTemplate;
			set
			{
				_headerViewTemplate = value;
				_headerViewType = NextViewType();
				_headerHeight = null;
				_headerWidth = null;
			}
		}

		public object Footer
		{
			get => _footerView;
			set
			{
				_footerView = value;
				_footerViewType = NextViewType();
				_footerHeight = null;
				_footerWidth = null;
			}
		}

		public DataTemplate FooterTemplate
		{
			get => _footerViewTemplate;
			set
			{
				_footerViewTemplate = value;
				_footerViewType = NextViewType();
				_footerHeight = null;
				_footerWidth = null;
			}
		}


		public object EmptyView
		{
			get => _emptyView;
			set
			{
				_emptyView = value;

				// Change _itemViewType to force OnCreateViewHolder to run again and use this new EmptyView
				_emptyItemViewType = NextViewType();
			}
		}

		public DataTemplate EmptyViewTemplate
		{
			get => _emptyViewTemplate;
			set
			{
				_emptyViewTemplate = value;

				// Change _itemViewType to force OnCreateViewHolder to run again and use this new template
				_emptyItemViewType = NextViewType();
			}
		}

		protected readonly ItemsView ItemsView;
		public override int ItemCount => 1 + ((Header != null || HeaderTemplate != null) ? 1 : 0) + ((Footer != null || FooterTemplate != null) ? 1 : 0);

		internal double RecyclerViewHeight { get; set; }

		internal double RecyclerViewWidth { get; set; }

		public EmptyViewAdapter(ItemsView itemsView)
		{
			ItemsView = itemsView;

			_headerViewType = NextViewType();
			_emptyItemViewType = NextViewType();
			_footerViewType = NextViewType();
		}

		// -1 is RecyclerView.InvalidType, so the first view type is -2
		int NextViewType() => --_lastViewType;

		public override void OnViewAttachedToWindow(Object holder)
		{
			base.OnViewAttachedToWindow(holder);

			if (holder is RecyclerView.ViewHolder viewHolder && UsesCustomSideView(viewHolder) &&
				(_customSideViews ??= new()).Add(viewHolder.ItemView))
			{
				viewHolder.ItemView.LayoutChange += OnCustomSideLayoutChanged;
				// Reused holders can otherwise skip layout when their previous bounds still fit.
				viewHolder.ItemView.ForceLayout();
			}
		}

		public override void OnViewDetachedFromWindow(Object holder)
		{
			StopObservingCustomSideView(holder);
			base.OnViewDetachedFromWindow(holder);
		}

		void StopObservingCustomSideView(Object holder)
		{
			if (_customSideViews is not null && holder is RecyclerView.ViewHolder viewHolder &&
				_customSideViews.Remove(viewHolder.ItemView))
			{
				viewHolder.ItemView.LayoutChange -= OnCustomSideLayoutChanged;
			}
		}

		bool UsesCustomSideView(RecyclerView.ViewHolder holder) =>
			holder.ItemView is not (SideItemContentView or SideTextView) &&
			(IsHeader(0) && holder.ItemViewType == GetItemViewType(0) ||
				IsFooter(ItemCount - 1) && holder.ItemViewType == GetItemViewType(ItemCount - 1));

		static void OnCustomSideLayoutChanged(object sender, AView.LayoutChangeEventArgs e) =>
			ReportAttachedSideWidth((AView)sender);

		public override void OnViewRecycled(Object holder)
		{
			StopObservingCustomSideView(holder);

			if (holder is TemplatedItemViewHolder templatedItemViewHolder)
			{
				templatedItemViewHolder.Recycle(ItemsView);
			}
			else if (holder is SimpleViewHolder emptyViewHolder)
			{
				if (emptyViewHolder.ItemView is SideItemContentView side)
				{
					side.Recycle();
				}

				emptyViewHolder.Recycle(ItemsView);
			}

			base.OnViewRecycled(holder);
		}

		public override void OnBindViewHolder(RecyclerView.ViewHolder holder, int position)
		{
			if (IsHeader(position))
			{
				BindSideHolder(holder, Header);
				return;
			}

			if (IsFooter(position))
			{
				BindSideHolder(holder, Footer);
				return;
			}

			if (IsEmpty(position))
			{
				if (holder is SimpleViewHolder emptyViewHolder && emptyViewHolder.View != null)
				{
					// For templated empty views, this will happen on bind. But if we just have a plain-old View,
					// we need to add it as a "child" of the ItemsView here so that stuff like Visual and FlowDirection
					// propagate to the controls in the EmptyView
					ItemsView.AddLogicalChild(emptyViewHolder.View);
				}
				else if (holder is TemplatedItemViewHolder templatedItemViewHolder && EmptyViewTemplate != null)
				{
					// Use EmptyView as the binding context for the template
					templatedItemViewHolder.Bind(EmptyView, ItemsView);
				}
			}
		}

		void BindSideHolder(RecyclerView.ViewHolder holder, object content)
		{
			if (holder is SimpleViewHolder simple && holder.ItemView is SideItemContentView { View: null } side)
			{
				side.RealizeContent(simple.View, ItemsView);
				ItemsView.AddLogicalChild(simple.View);
			}

			if (holder is TemplatedItemViewHolder templated)
			{
				BindTemplatedItemViewHolder(templated, content);
			}
		}

		public override RecyclerView.ViewHolder OnCreateViewHolder(ViewGroup parent, int viewType)
		{
			var context = parent.Context;

			if (viewType == _headerViewType)
			{
				return CreateHeaderFooterViewHolder(Header, HeaderTemplate, context);
			}

			if (viewType == _footerViewType)
			{
				return CreateHeaderFooterViewHolder(Footer, FooterTemplate, context);
			}

			if (viewType == _emptyItemViewType)
			{
				return CreateEmptyViewHolder(EmptyView, EmptyViewTemplate, parent);
			}

			return CreateEmptyViewHolder(EmptyView, EmptyViewTemplate, parent);
		}

		public override int GetItemViewType(int position)
		{
			if (IsHeader(position))
			{
				return _headerViewType;
			}

			if (IsFooter(position))
			{
				return _footerViewType;
			}

			if (IsEmpty(position))
			{
				return _emptyItemViewType;
			}

			return base.GetItemViewType(position);
		}

		protected RecyclerView.ViewHolder CreateHeaderFooterViewHolder(object content, DataTemplate template, Context context)
		{
			if (template != null)
			{
				var itemContentView = new SideItemContentView(context);
				return new TemplatedItemViewHolder(itemContentView, template, isSelectionEnabled: false);
			}

			if (content is View formsView)
			{
				// Propagate the binding context, visual, etc. from the ItemsView to the header/footer
				var itemContentView = new SideItemContentView(context);
				itemContentView.RealizeContent(formsView, ItemsView);
				ItemsView.AddLogicalChild(formsView);

				return new SimpleViewHolder(itemContentView, formsView);
			}

			// No template, Footer is not a Forms View, so just display Footer.ToString
			return new SimpleViewHolder(new SideTextView(context)
			{
				Text = content?.ToString(),
				Gravity = GravityFlags.Center
			}, null);
		}

		protected RecyclerView.ViewHolder CreateEmptyViewHolder(object content, DataTemplate template, ViewGroup parent)
		{
			var context = parent.Context;

			if (template == null)
			{
				if (content is not View formsView)
				{
					// No template, EmptyView is not a Forms View, so just display EmptyView.ToString
					return SimpleViewHolder.FromText(content?.ToString(), context, () => GetWidth(parent), () => GetHeight(parent), ItemsView, isEmptyView: true);
				}

				// EmptyView is a Forms View; display that
				return SimpleViewHolder.FromFormsView(formsView, context, () => GetWidth(parent), () => GetHeight(parent), ItemsView, isEmptyView: true);
			}

			var itemContentView = new EmptyViewContentView(parent.Context, () => GetWidth(parent), () => GetHeight(parent));
			return new TemplatedItemViewHolder(itemContentView, template, isSelectionEnabled: false);
		}

		protected void BindTemplatedItemViewHolder(TemplatedItemViewHolder templatedItemViewHolder, object context)
		{
			templatedItemViewHolder.Bind(context, ItemsView);
		}

		bool IsHeader(int position)
		{
			if (Header == null && HeaderTemplate == null)
				return false;

			return position == 0;
		}

		bool IsFooter(int position)
		{
			if (Footer == null && FooterTemplate == null)
				return false;

			return position == ItemCount - 1;
		}

		bool IsEmpty(int position)
		{
			if (EmptyView == null && EmptyViewTemplate == null)
				return false;

			return (Header == null && HeaderTemplate == null) ? position == 0 : position == 1;
		}

		int GetHeight(ViewGroup parent)
		{
			int height = (int)RecyclerViewHeight;

			if (height <= 0)
				height = parent.MeasuredHeight;

			// In a horizontal layout the header and footer sit beside the EmptyView, not above/below it,
			// so their heights must not reduce the EmptyView height.
			if (!IsVerticalItemsLayout())
			{
				return height;
			}

			var headerHeight = _headerHeight ??= MeasureHeight(Header, HeaderTemplate);
			var footerHeight = _footerHeight ??= MeasureHeight(Footer, FooterTemplate);
			var headerFooterHeight = parent.Context.ToPixels(headerHeight + footerHeight);
			return Math.Abs((int)(height - headerFooterHeight));
		}

		int GetWidth(ViewGroup parent)
		{
			int width = (int)RecyclerViewWidth;

			if (width <= 0)
				width = parent.MeasuredWidth;

			// In a vertical layout the header and footer stack above/below the EmptyView, so the full width is available.
			if (IsVerticalItemsLayout())
			{
				return width;
			}

			// Leave room for the layout manager to realize an unmeasured side item, even if it comes after the EmptyView.
			if ((IsHeader(0) && !_headerWidth.HasValue) || (IsFooter(ItemCount - 1) && !_footerWidth.HasValue))
			{
				return 0;
			}

			var consumed = _headerWidth.GetValueOrDefault() + _footerWidth.GetValueOrDefault() +
				GetTotalItemSpacing((RecyclerView)parent);
			return Math.Max(0, width - consumed);
		}

		int GetTotalItemSpacing(RecyclerView parent)
		{
			int halfGap = 0;
			int count = parent.ItemDecorationCount;
			for (int i = 0; i < count; i++)
			{
				if (parent.GetItemDecorationAt(i) is SpacingItemDecoration spacing)
				{
					halfGap += spacing.HorizontalOffset;
				}
			}

			return 2 * halfGap * (ItemCount - 1);
		}

		void ReportSideWidth(RecyclerView parent, int viewType, int width)
		{
			// Match the same view types RecyclerView uses, including overrides in derived adapters.
			if (IsHeader(0) && viewType == GetItemViewType(0) && _headerWidth != width)
			{
				_headerWidth = width;
			}
			else if ((Footer != null || FooterTemplate != null) &&
				viewType == GetItemViewType(ItemCount - 1) && _footerWidth != width)
			{
				_footerWidth = width;
			}
			else
			{
				return;
			}

			if (_emptyViewLayoutPending)
			{
				return;
			}

			// A footer can be measured after the EmptyView. Request its next measure outside the current pass.
			_emptyViewLayoutPending = true;
			PostEmptyViewLayout(parent);
		}

		void PostEmptyViewLayout(RecyclerView parent)
		{
			parent.Post(() =>
			{
				_emptyViewLayoutPending = false;
				InvalidateHorizontalEmptyView(parent);
			});
		}

		internal void InvalidateHorizontalEmptyView(RecyclerView parent)
		{
			if (parent.GetAdapter() == this && !IsVerticalItemsLayout())
			{
				parent.FindViewHolderForAdapterPosition(IsHeader(0) ? 1 : 0)?.ItemView.RequestLayout();
			}
		}

		double MeasureHeight(object item, DataTemplate template)
		{
			if (template is not null)
			{
				var view = (View)template.SelectDataTemplate(item, ItemsView).CreateContent();
				view.BindingContext = item;
				item = view;
			}

			if (item is IView viewToMeasure)
			{
				if (viewToMeasure.Handler is null)
				{
					TemplateHelpers.GetHandler(viewToMeasure as View, ItemsView.FindMauiContext());
				}

				return viewToMeasure.Measure(double.PositiveInfinity, double.PositiveInfinity).Height;
			}

			if (item is string text)
			{
				Label label = new Label { Text = text };
				TemplateHelpers.GetHandler(label, ItemsView.FindMauiContext());

				return label.Measure(double.PositiveInfinity, double.PositiveInfinity).Height;
			}

			return 0;
		}

		sealed class SideItemContentView(Context context) : ItemContentView(context)
		{
			protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec)
			{
				base.OnMeasure(widthMeasureSpec, heightMeasureSpec);
				ReportAttachedSideWidth(this);
			}
		}

		sealed class SideTextView(Context context) : TextView(context)
		{
			protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec)
			{
				base.OnMeasure(widthMeasureSpec, heightMeasureSpec);
				ReportAttachedSideWidth(this);
			}
		}

		static void ReportAttachedSideWidth(AView view)
		{
			if (view.Parent is RecyclerView parent && parent.GetAdapter() is EmptyViewAdapter adapter &&
				!adapter.IsVerticalItemsLayout() &&
				parent.GetChildViewHolder(view) is { } holder && holder.BindingAdapter == adapter)
			{
				adapter.ReportSideWidth(parent, holder.ItemViewType, view.MeasuredWidth);
			}
		}

		bool IsVerticalItemsLayout()
		{
			if (ItemsView is CollectionView collectionView)
			{
				switch (collectionView.ItemsLayout)
				{
					case LinearItemsLayout linearLayout:
						{
							return linearLayout.Orientation == ItemsLayoutOrientation.Vertical;
						}
					case GridItemsLayout gridItemsLayout:
						{
							return gridItemsLayout.Orientation == ItemsLayoutOrientation.Vertical;
						}
				}
			}
			// Default
			return true;
		}
	}
}
