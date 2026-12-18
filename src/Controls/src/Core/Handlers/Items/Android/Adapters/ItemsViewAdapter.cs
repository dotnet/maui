#nullable disable
using System;
using Android.Content;
using AndroidX.RecyclerView.Widget;
using Object = Java.Lang.Object;
using ViewGroup = Android.Views.ViewGroup;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	// Lets Android layout helpers reach the items source without knowing the adapter's generic arguments.
	internal interface IItemsViewAdapter
	{
		IItemsViewSource ItemsSource { get; }
	}

	public class ItemsViewAdapter<TItemsView, TItemsViewSource> : RecyclerView.Adapter, IItemsViewAdapter
		where TItemsView : ItemsView
		where TItemsViewSource : IItemsViewSource
	{
		protected readonly TItemsView ItemsView;
		readonly Func<View, Context, ItemContentView> _createItemContentView;
		protected internal TItemsViewSource ItemsSource;
		internal ItemsViewCollectionChangedDispatcher CollectionChangedDispatcher { get; }

		IItemsViewSource IItemsViewAdapter.ItemsSource => ItemsSource;

		bool _disposed;
		bool _usingItemTemplate = false;
		DataTemplateSelector _itemTemplateSelector = null;

		protected internal ItemsViewAdapter(TItemsView itemsView, Func<View, Context, ItemContentView> createItemContentView = null)
		{
			ItemsView = itemsView ?? throw new ArgumentNullException(nameof(itemsView));
			CollectionChangedDispatcher = new ItemsViewCollectionChangedDispatcher(itemsView.Dispatcher, itemsView);

			UpdateUsingItemTemplate();

			ItemsView.PropertyChanged += ItemsViewPropertyChanged;

			_createItemContentView = createItemContentView;
			ItemsSource = CreateItemsSource();

			if (_createItemContentView == null)
			{
				_createItemContentView = (view, context) => new ItemContentView(context);
			}
		}

		protected virtual TItemsViewSource CreateItemsSource()
		{
			return (TItemsViewSource)ItemsSourceFactory.Create(ItemsView.ItemsSource, ItemsView, new AdapterNotifier(this, CollectionChangedDispatcher), CollectionChangedDispatcher);
		}

		protected virtual void ItemsViewPropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs property)
		{
			if (property.Is(Microsoft.Maui.Controls.ItemsView.ItemTemplateProperty))
			{
				UpdateUsingItemTemplate();
			}
		}

		public override void OnViewRecycled(Object holder)
		{
			// A holder that still has an adapter position was scrolled out of view. Its view stays a
			// logical child of the ItemsView while the holder is pooled, so binding it again only
			// changes its BindingContext; the holder removes it when RecyclerView releases it from
			// the pool. The views of removed items, or of a data set that changed, leave now.
			if (holder is TemplatedItemViewHolder templatedItemViewHolder
				&& (ItemsView.Handler?.PlatformView is not IItemViewRecycling { KeepItemViewsParented: true }
					|| templatedItemViewHolder.AbsoluteAdapterPosition == RecyclerView.NoPosition))
			{
				templatedItemViewHolder.Recycle(ItemsView);
			}

			base.OnViewRecycled(holder);
		}

		public override void OnBindViewHolder(RecyclerView.ViewHolder holder, int position)
		{
			switch (holder)
			{
				case TextViewHolder textViewHolder:
					var textItem = GetItemForBinding(position, out var textItemIsDeferred);
					textViewHolder.TextView.Text = textItem.ToString();
					OnItemBound(holder, textItem, textItemIsDeferred);
					break;
				case TemplatedItemViewHolder templatedItemViewHolder:
					var item = GetItemForBinding(position, out var itemIsDeferred);
					BindTemplatedItemViewHolder(templatedItemViewHolder, item);
					OnItemBound(holder, item, itemIsDeferred);
					break;
			}
		}

		private protected virtual object GetItemForBinding(int position, out bool isDeferred)
		{
			isDeferred = false;
			return ItemsSource.GetItem(position);
		}

		private protected virtual void OnItemBound(RecyclerView.ViewHolder holder, object item, bool isDeferred)
		{
		}

		protected virtual bool IsSelectionEnabled(ViewGroup parent, int viewType) => true;

		public override RecyclerView.ViewHolder OnCreateViewHolder(ViewGroup parent, int viewType)
		{
			var context = parent.Context;

			if (viewType == ItemViewType.TextItem)
			{
				return new TextViewHolder(context, IsSelectionEnabled(parent, viewType)) { UsesAdapterClickPolicy = true };
			}

			var itemContentView = _createItemContentView.Invoke(ItemsView, context);
			var tapOnly = ItemsView is SelectableItemsView { SelectionMode: SelectionMode.None, IsItemTapEnabled: true };

			// See if our cached templates have a match
			var template = _viewTypeDataTemplates.TryGetValue(viewType, out var dataTemplate) ? dataTemplate : ItemsView.ItemTemplate;
			return new TemplatedItemViewHolder(itemContentView, template, IsSelectionEnabled(parent, viewType), tapOnly) { UsesAdapterClickPolicy = true };
		}

		public override int ItemCount => ItemsSource.Count;

		System.Collections.Generic.Dictionary<int, DataTemplate> _viewTypeDataTemplates = new();

		public override int GetItemViewType(int position)
		{
			if (_usingItemTemplate)
			{
				if (_itemTemplateSelector is null)
					return ItemViewType.TemplatedItem;

				var item = ItemsSource?.GetItem(position);

				var template = _itemTemplateSelector?.SelectTemplate(item, ItemsView);
				var id = template?.Id ?? ItemViewType.TemplatedItem;

				// Cache the data template for future use
				_viewTypeDataTemplates.TryAdd(id, template);
				return id;
			}

			// No template, just use the Text view
			return ItemViewType.TextItem;
		}

		protected override void Dispose(bool disposing)
		{
			if (!_disposed)
			{
				if (disposing)
				{
					CollectionChangedDispatcher.Dispose();
					ItemsSource?.Dispose();
					ItemsView.PropertyChanged -= ItemsViewPropertyChanged;
				}

				_disposed = true;

				base.Dispose(disposing);
			}
		}

		public override long GetItemId(int position)
		{
			return position;
		}

		public virtual int GetPositionForItem(object item)
		{
			return ItemsSource.GetPosition(item);
		}

		protected virtual void BindTemplatedItemViewHolder(TemplatedItemViewHolder templatedItemViewHolder, object context)
		{
			templatedItemViewHolder.Bind(context, ItemsView);
		}

		/// <summary>
		/// Clears any cached item size used by the MeasureFirstItem sizing strategy.
		/// Called when the RecyclerView's size changes (e.g., after an orientation change).
		/// </summary>
		internal virtual void ClearMeasureCache()
		{
		}

		void UpdateUsingItemTemplate()
		{
			_usingItemTemplate = ItemsView.ItemTemplate != null;
			_itemTemplateSelector = ItemsView.ItemTemplate as DataTemplateSelector;
		}
	}
}
