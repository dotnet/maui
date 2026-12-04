#nullable disable
using System;
using Android.Content;
using Android.Views;
using AndroidX.RecyclerView.Widget;
using Microsoft.Maui.Graphics;
using Object = Java.Lang.Object;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	public class EmptyViewAdapter : RecyclerView.Adapter
	{
		Size _headerSize;
		int _headerViewType;
		object _headerView;
		DataTemplate _headerViewTemplate;

		Size _footerSize;
		int _footerViewType;
		object _footerView;
		DataTemplate _footerViewTemplate;

		int _emptyItemViewType;
		object _emptyView;
		DataTemplate _emptyViewTemplate;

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
				UpdateHeaderFooterSize(true);
			}
		}

		public DataTemplate HeaderTemplate
		{
			get => _headerViewTemplate;
			set
			{
				_headerViewTemplate = value;
				_headerViewType = NextViewType();
				UpdateHeaderFooterSize(true);
			}
		}

		public object Footer
		{
			get => _footerView;
			set
			{
				_footerView = value;
				_footerViewType = NextViewType();
				UpdateHeaderFooterSize(false);
			}
		}

		public DataTemplate FooterTemplate
		{
			get => _footerViewTemplate;
			set
			{
				_footerViewTemplate = value;
				_footerViewType = NextViewType();
				UpdateHeaderFooterSize(false);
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

		public override void OnViewRecycled(Object holder)
		{
			if (holder is TemplatedItemViewHolder templatedItemViewHolder)
			{
				templatedItemViewHolder.Recycle(ItemsView);
			}
			else if (holder is SimpleViewHolder emptyViewHolder)
			{
				emptyViewHolder.Recycle(ItemsView);
			}

			base.OnViewRecycled(holder);
		}

		public override void OnBindViewHolder(RecyclerView.ViewHolder holder, int position)
		{
			if (IsHeader(position))
			{
				if (holder is TemplatedItemViewHolder templatedItemViewHolder)
				{
					BindTemplatedItemViewHolder(templatedItemViewHolder, Header);
				}

				return;
			}

			if (IsFooter(position))
			{
				if (holder is TemplatedItemViewHolder templatedItemViewHolder)
				{
					BindTemplatedItemViewHolder(templatedItemViewHolder, Footer);
				}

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
				var itemContentView = new ItemContentView(context);
				return new TemplatedItemViewHolder(itemContentView, template, isSelectionEnabled: false);
			}

			if (content is View formsView)
			{
				var viewHolder = SimpleViewHolder.FromFormsView(formsView, context, ItemsView);

				// Propagate the binding context, visual, etc. from the ItemsView to the header/footer
				ItemsView.AddLogicalChild(viewHolder.View);

				return viewHolder;
			}

			// No template, Footer is not a Forms View, so just display Footer.ToString
			return SimpleViewHolder.FromText(content?.ToString(), context, fill: false);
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

			var headerFooterHeight = parent.Context.ToPixels(_headerSize.Height + _footerSize.Height);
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

			// In a horizontal layout the header, EmptyView and footer are laid out side by side,
			// so the EmptyView only gets the width that remains. Otherwise the footer is pushed off-screen.
			var consumed = parent.Context.ToPixels(_headerSize.Width + _footerSize.Width + GetTotalItemSpacing());
			return Math.Max(0, (int)(width - consumed));
		}

		// Spacing between the header, EmptyView and footer along the scroll axis.
		// Remove this (and its use in GetWidth) if the item spacing decoration is not applied to this adapter's items.
		double GetTotalItemSpacing()
		{
			if (ItemsView is not CollectionView collectionView)
				return 0;

			double spacing = collectionView.ItemsLayout switch
			{
				LinearItemsLayout linearLayout => linearLayout.ItemSpacing,
				GridItemsLayout gridItemsLayout => gridItemsLayout.HorizontalItemSpacing,
				_ => 0
			};

			int gaps = Math.Max(0, ItemCount - 1);
			return spacing * gaps;
		}

		void UpdateHeaderFooterSize(bool isHeader)
		{
			var item = isHeader
				? (object)_headerViewTemplate ?? _headerView
				: (object)_footerViewTemplate ?? _footerView;

			var size = MeasureContent(item);

			// Always store the measured size; the axis that matters is chosen when the size is used
			// (GetHeight / GetWidth), so changing the ItemsLayout orientation later doesn't leave stale values.
			if (isHeader)
			{
				_headerSize = size;
			}
			else
			{
				_footerSize = size;
			}
		}

		Size MeasureContent(object item)
		{
			var size = Size.Zero;

			if (item == null)
				return size;

			if (item is IView view)
			{
				if (view.Handler == null)
				{
					TemplateHelpers.GetHandler(view as View, ItemsView.FindMauiContext());
				}

				size = view.Measure(double.PositiveInfinity, double.PositiveInfinity);
			}

			if (item is DataTemplate dataTemplate)
			{
				var content = dataTemplate.CreateContent() as IView;

				if (content?.Handler is null)
				{
					TemplateHelpers.GetHandler(content as View, ItemsView.FindMauiContext());
				}
				size = content.Measure(double.PositiveInfinity, double.PositiveInfinity);
			}

			if (item is string text)
			{
				Label label = new Label { Text = text };
				TemplateHelpers.GetHandler(label, ItemsView.FindMauiContext());

				size = label.Measure(double.PositiveInfinity, double.PositiveInfinity);
			}

			return size;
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
