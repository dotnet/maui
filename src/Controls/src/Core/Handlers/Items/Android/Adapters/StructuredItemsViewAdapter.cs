#nullable disable
using System;
using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;
using Android.Content;
using AndroidX.RecyclerView.Widget;
using Microsoft.Maui.Graphics;
using ViewGroup = Android.Views.ViewGroup;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	internal interface IItemsViewFooterUpdater
	{
		bool TryUpdateFooterInPlace();
	}

	public class StructuredItemsViewAdapter<TItemsView, TItemsViewSource> : ItemsViewAdapter<TItemsView, TItemsViewSource>, IItemsViewFooterUpdater
		where TItemsView : StructuredItemsView
		where TItemsViewSource : IItemsViewSource
	{
		Size? _size;
		readonly int? _unobservedListItemCount;

		// I'm storing this here because in the children I'm using a weakreference and
		// I don't want this action to get GC'd
		Action<Size> _reportMeasure;
		Func<Size?> _retrieveStaticSize;

		protected internal StructuredItemsViewAdapter(TItemsView itemsView,
			Func<View, Context, ItemContentView> createItemContentView = null) : base(itemsView, createItemContentView)
		{
			_reportMeasure = SetStaticSize;
			_retrieveStaticSize = () => _size ?? null;

			UpdateHasHeader();
			UpdateHasFooter();

			if (itemsView.ItemsSource is IList list and not INotifyCollectionChanged)
				_unobservedListItemCount = list.Count;
		}

		protected override void ItemsViewPropertyChanged(object sender, PropertyChangedEventArgs property)
		{
			base.ItemsViewPropertyChanged(sender, property);

			if (property.Is(Microsoft.Maui.Controls.StructuredItemsView.HeaderProperty))
			{
				bool hadHeader = ItemsSource.HasHeader;
				UpdateHasHeader();

				// If the header was already present with a template and still is, only that position
				// needs to be rebound instead of invalidating every attached item cell.
				if (hadHeader && ItemsSource.HasHeader && ItemsView.HeaderTemplate is not null)
				{
					NotifyItemChanged(0);
				}
				else
				{
					NotifyDataSetChanged();
				}
			}
			else if (property.Is(Microsoft.Maui.Controls.StructuredItemsView.HeaderTemplateProperty))
			{
				UpdateHasHeader();
				NotifyDataSetChanged();
			}
			else if (property.Is(Microsoft.Maui.Controls.StructuredItemsView.FooterProperty))
			{
				bool hadFooter = ItemsSource.HasFooter;
				if (hadFooter != (ItemsView.Footer is not null) && GetRecyclerViewForFooterUpdate() is not null)
				{
					// Leave the previous footer state for the mapper to publish or rebuild.
					return;
				}

				UpdateHasFooter();

				if (hadFooter && ItemsSource.HasFooter && ItemsView.FooterTemplate is not null)
				{
					NotifyItemChanged(ItemCount - 1);
				}
				else
				{
					NotifyDataSetChanged();
				}
			}
			else if (property.Is(Microsoft.Maui.Controls.StructuredItemsView.FooterTemplateProperty))
			{
				UpdateHasFooter();
				NotifyDataSetChanged();
			}
		}

		RecyclerView GetRecyclerViewForFooterUpdate() =>
			ItemsView is CollectionView { IsGrouped: false, FooterTemplate: null, ItemsUpdatingScrollMode: ItemsUpdatingScrollMode.KeepScrollOffset }
			&& ItemsView.Handler?.PlatformView is RecyclerView recyclerView
			&& ReferenceEquals(recyclerView.GetAdapter(), this)
				? recyclerView
				: null;

		bool IItemsViewFooterUpdater.TryUpdateFooterInPlace()
		{
			if (ItemsSource.HasFooter == (ItemsView.Footer is not null) || GetRecyclerViewForFooterUpdate() is null)
				return false;

			// Observable non-list sources are read live and may have changed before notifying the adapter.
			if (ItemsView.ItemsSource is INotifyCollectionChanged and not IList)
				return false;

			// A live non-observable list can change without publishing new row positions.
			if (_unobservedListItemCount is int publishedCount && ItemsView.ItemsSource is IList list && list.Count != publishedCount)
				return false;

			UpdateHasFooter();
			if (ItemsSource.HasFooter)
			{
				NotifyItemInserted(ItemCount - 1);
			}
			else
			{
				NotifyItemRemoved(ItemCount);
			}

			return true;
		}

		public override int GetItemViewType(int position)
		{
			if (IsHeader(position))
			{
				return ItemViewType.Header;
			}

			if (IsFooter(position))
			{
				return ItemsView is CollectionView { IsGrouped: false, FooterTemplate: null }
					? ItemViewType.RebindableFooter
					: ItemViewType.Footer;
			}

			return base.GetItemViewType(position);
		}

		public override RecyclerView.ViewHolder OnCreateViewHolder(ViewGroup parent, int viewType)
		{
			var context = parent.Context;

			if (viewType == ItemViewType.Header)
			{
				return CreateHeaderFooterViewHolder(ItemsView.Header, ItemsView.HeaderTemplate, context);
			}

			if (viewType == ItemViewType.RebindableFooter)
			{
				return new RebindableFooterViewHolder(context);
			}

			if (viewType == ItemViewType.Footer)
			{
				return CreateHeaderFooterViewHolder(ItemsView.Footer, ItemsView.FooterTemplate, context);
			}

			return base.OnCreateViewHolder(parent, viewType);
		}

		public override void OnBindViewHolder(RecyclerView.ViewHolder holder, int position)
		{
			if (IsHeader(position))
			{
				if (holder is TemplatedItemViewHolder templatedItemViewHolder)
				{
					BindTemplatedItemViewHolder(templatedItemViewHolder, ItemsView.Header);
				}

				return;
			}

			if (IsFooter(position))
			{
				if (holder is TemplatedItemViewHolder templatedItemViewHolder)
				{
					BindTemplatedItemViewHolder(templatedItemViewHolder, ItemsView.Footer);
				}
				else if (holder is RebindableFooterViewHolder footerViewHolder)
				{
					footerViewHolder.Bind(ItemsView);
				}

				return;
			}

			base.OnBindViewHolder(holder, position);
		}

		protected override void BindTemplatedItemViewHolder(TemplatedItemViewHolder templatedItemViewHolder, object context)
		{
			var itemViewType = templatedItemViewHolder.ItemViewType;
			if (ItemsView.ItemSizingStrategy == ItemSizingStrategy.MeasureFirstItem && itemViewType != ItemViewType.Header && !ItemViewType.IsFooter(itemViewType) && itemViewType != ItemViewType.GroupHeader && itemViewType != ItemViewType.GroupFooter)
 			{
 				templatedItemViewHolder.Bind(context, ItemsView, _reportMeasure, _size);

 				if (templatedItemViewHolder.ItemView is ItemContentView itemContentView)
 				{
 					itemContentView.RetrieveStaticSize = _retrieveStaticSize;
				}
 			}
			else
			{
				base.BindTemplatedItemViewHolder(templatedItemViewHolder, context);
			}
		}

		void UpdateHasHeader()
		{
			ItemsSource.HasHeader = (ItemsView.Header ?? ItemsView.HeaderTemplate) is not null;
		}

		void UpdateHasFooter()
		{
			ItemsSource.HasFooter = (ItemsView.Footer ?? ItemsView.FooterTemplate) is not null;
		}

		bool IsHeader(int position)
		{
			return ItemsSource.IsHeader(position);
		}

		bool IsFooter(int position)
		{
			return ItemsSource.IsFooter(position);
		}

		protected RecyclerView.ViewHolder CreateHeaderFooterViewHolder(object content, DataTemplate template, Context context)
		{
			if (template != null)
			{
				var footerContentView = new ItemContentView(context);
				return new TemplatedItemViewHolder(footerContentView, template, isSelectionEnabled: false);
			}

			if (content is View formsView)
			{
				var viewHolder = SimpleViewHolder.FromFormsView(formsView, context, ItemsView);

				// Propagate the binding context, visual, etc. from the ItemsView to the header/footer
				if (viewHolder.View.Parent != ItemsView)
				{
					ItemsView.AddLogicalChild(viewHolder.View);
				}

				return viewHolder;
			}

			// No template, Footer is not a Forms View, so just display Footer.ToString
			return SimpleViewHolder.FromText(content?.ToString(), context, fill: false);
		}

		void SetStaticSize(Size size)
		{
			_size = size;
		}

		internal override void ClearMeasureCache()
		{
			_size = null;
		}
	}
}
