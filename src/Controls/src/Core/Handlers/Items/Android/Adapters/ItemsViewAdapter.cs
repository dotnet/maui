#nullable disable
using System;
using Android.Content;
using Android.Widget;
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
		RecyclerView.AdapterDataObserver _groupCountObserver;
		int _attachedRecyclerViews;
		protected internal TItemsViewSource ItemsSource;

		IItemsViewSource IItemsViewAdapter.ItemsSource => ItemsSource;

		bool _disposed;
		bool _usingItemTemplate = false;
		DataTemplateSelector _itemTemplateSelector = null;

		protected internal ItemsViewAdapter(TItemsView itemsView, Func<View, Context, ItemContentView> createItemContentView = null)
		{
			ItemsView = itemsView ?? throw new ArgumentNullException(nameof(itemsView));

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
			return (TItemsViewSource)ItemsSourceFactory.Create(ItemsView, this);
		}

		public override void OnAttachedToRecyclerView(RecyclerView recyclerView)
		{
			base.OnAttachedToRecyclerView(recyclerView);

			if (ItemsSource is ObservableGroupedSource groupedSource && _attachedRecyclerViews++ == 0)
			{
				groupedSource.UpdateGroupCounts();
				if (_groupCountObserver == null)
				{
					_groupCountObserver = new GroupCountObserver(this);
					RegisterAdapterDataObserver(_groupCountObserver);
				}
			}
		}

		public override void OnDetachedFromRecyclerView(RecyclerView recyclerView)
		{
			if (_groupCountObserver != null && --_attachedRecyclerViews == 0)
			{
				// Detachment can be called from an observer while AndroidX is walking its
				// observer list by index. Don't remove a second observer from that dispatch.
				ItemsView.Dispatcher.Dispatch(StopObservingDetachedGroupCounts);
			}

			base.OnDetachedFromRecyclerView(recyclerView);
		}

		void StopObservingDetachedGroupCounts()
		{
			if (_attachedRecyclerViews == 0)
				StopObservingGroupCounts();
		}

		void StopObservingGroupCounts()
		{
			if (_groupCountObserver != null)
			{
				UnregisterAdapterDataObserver(_groupCountObserver);
				_groupCountObserver.Dispose();
				_groupCountObserver = null;
			}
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
			if (holder is TemplatedItemViewHolder templatedItemViewHolder)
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
					textViewHolder.TextView.Text = ItemsSource.GetItem(position).ToString();
					break;
				case TemplatedItemViewHolder templatedItemViewHolder:
					BindTemplatedItemViewHolder(templatedItemViewHolder, ItemsSource.GetItem(position));
					break;
			}
		}

		protected virtual bool IsSelectionEnabled(ViewGroup parent, int viewType) => true;

		public override RecyclerView.ViewHolder OnCreateViewHolder(ViewGroup parent, int viewType)
		{
			var context = parent.Context;

			if (viewType == ItemViewType.TextItem)
			{
				var view = new TextView(context);
				return new TextViewHolder(view, IsSelectionEnabled(parent, viewType));
			}

			var itemContentView = _createItemContentView.Invoke(ItemsView, context);

			// See if our cached templates have a match
			if (_viewTypeDataTemplates.TryGetValue(viewType, out var dataTemplate))
			{
				return new TemplatedItemViewHolder(itemContentView, dataTemplate, IsSelectionEnabled(parent, viewType));
			}

			return new TemplatedItemViewHolder(itemContentView, ItemsView.ItemTemplate, IsSelectionEnabled(parent, viewType));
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
				_disposed = true;
				if (disposing)
				{
					ItemsSource?.Dispose();
					ItemsView.PropertyChanged -= ItemsViewPropertyChanged;

					// Keep the Java peer alive until we can unregister outside any
					// in-progress reverse-index dispatch.
					if (_groupCountObserver != null && ItemsView.Dispatcher.Dispatch(FinishDisposingGroupCounts))
						return;
				}

				base.Dispose(disposing);
			}
		}

		void FinishDisposingGroupCounts()
		{
			StopObservingGroupCounts();
			base.Dispose(true);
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

		sealed class GroupCountObserver : RecyclerView.AdapterDataObserver
		{
			readonly ItemsViewAdapter<TItemsView, TItemsViewSource> _adapter;

			public GroupCountObserver(ItemsViewAdapter<TItemsView, TItemsViewSource> adapter) => _adapter = adapter;

			ObservableGroupedSource ActiveSource => !_adapter._disposed && _adapter._attachedRecyclerViews != 0
				&& _adapter.ItemsSource is ObservableGroupedSource source ? source : null;

			public override void OnChanged() => ActiveSource?.UpdateGroupCounts();

			public override void OnItemRangeInserted(int positionStart, int itemCount) =>
				ActiveSource?.ReconcileNativeGroupCount(positionStart, itemCount);

			public override void OnItemRangeRemoved(int positionStart, int itemCount) =>
				ActiveSource?.ReconcileNativeGroupCount(positionStart, -itemCount);

			public override void OnItemRangeMoved(int fromPosition, int toPosition, int itemCount) =>
				ActiveSource?.ReconcileNativeGroupMove(fromPosition, toPosition, itemCount);

			public override void OnItemRangeChanged(int positionStart, int itemCount) =>
				ActiveSource?.ReconcileNativeGroupChange(positionStart, itemCount);

			public override void OnItemRangeChanged(int positionStart, int itemCount, Object payload) =>
				ActiveSource?.ReconcileNativeGroupChange(positionStart, itemCount);
		}
	}
}
