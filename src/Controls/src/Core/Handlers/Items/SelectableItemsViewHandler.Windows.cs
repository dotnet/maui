#nullable disable
using System;
using System.Collections.Generic;
using System.Text;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Handlers;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using WASDKListViewSelectionMode = Microsoft.UI.Xaml.Controls.ListViewSelectionMode;
using WASDKSelectionChangedEventArgs = Microsoft.UI.Xaml.Controls.SelectionChangedEventArgs;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	public partial class SelectableItemsViewHandler<TItemsView> : StructuredItemsViewHandler<TItemsView> where TItemsView : SelectableItemsView
	{
		bool _ignorePlatformSelectionChange;
		bool _ignoreVirtualSelectionChange;
		ItemActivationOverride _itemClickOverride;
		int _itemTapConnection;
		PointerEventHandler _itemPointerPressed;
		PointerEventHandler _itemPointerEnded;
		DispatcherQueueHandler _clearEndedItemPointer;
		(SelectorItem Row, uint PointerId)? _pressedItem;
		bool _itemPointerEndedPending;

		protected override void ConnectHandler(ListViewBase platformView)
		{
			base.ConnectHandler(platformView);

			if (ItemsView != null)
			{
				ItemsView.SelectionChanged += VirtualSelectionChanged;
			}

			var newListViewBase = ListViewBase;

			if (newListViewBase != null)
			{
				newListViewBase.SetBinding(ListViewBase.SelectionModeProperty,
						new Microsoft.UI.Xaml.Data.Binding
						{
							Source = ItemsView,
							Path = new Microsoft.UI.Xaml.PropertyPath("SelectionMode"),
							Converter = new SelectionModeConvert(),
							Mode = Microsoft.UI.Xaml.Data.BindingMode.TwoWay
						});

				newListViewBase.SelectionChanged += PlatformSelectionChanged;
				newListViewBase.ItemClick += PlatformItemClick;
				_itemPointerPressed ??= OnItemPointerPressed;
				_itemPointerEnded ??= OnItemPointerEnded;
				_clearEndedItemPointer ??= ClearEndedItemPointer;
				newListViewBase.AddHandler(UIElement.PointerPressedEvent, _itemPointerPressed, true);
				newListViewBase.AddHandler(UIElement.PointerReleasedEvent, _itemPointerEnded, true);
				newListViewBase.AddHandler(UIElement.PointerCanceledEvent, _itemPointerEnded, true);
				newListViewBase.AddHandler(UIElement.PointerCaptureLostEvent, _itemPointerEnded, true);
				newListViewBase.PreviewKeyDown += OnItemPreviewKeyDown;
			}

			UpdatePlatformSelection();
		}

		protected override void DisconnectHandler(ListViewBase platformView)
		{
			_itemTapConnection++;
			var oldListViewBase = platformView;

			if (oldListViewBase != null)
			{
				oldListViewBase.SelectionChanged -= PlatformSelectionChanged;
				oldListViewBase.ItemClick -= PlatformItemClick;
				if (_itemPointerPressed is not null)
					oldListViewBase.RemoveHandler(UIElement.PointerPressedEvent, _itemPointerPressed);
				if (_itemPointerEnded is not null)
				{
					oldListViewBase.RemoveHandler(UIElement.PointerReleasedEvent, _itemPointerEnded);
					oldListViewBase.RemoveHandler(UIElement.PointerCanceledEvent, _itemPointerEnded);
					oldListViewBase.RemoveHandler(UIElement.PointerCaptureLostEvent, _itemPointerEnded);
				}
				oldListViewBase.PreviewKeyDown -= OnItemPreviewKeyDown;
				ClearItemPointer();
				_itemClickOverride.Update(oldListViewBase, ListViewBase.IsItemClickEnabledProperty, false);
				oldListViewBase.ClearValue(ListViewBase.SelectionModeProperty);
			}

			_previousFocusedElement = null;

			if (ItemsView != null)
			{
				ItemsView.SelectionChanged -= VirtualSelectionChanged;
			}

			base.DisconnectHandler(platformView);
		}

		public static void MapSelectedItem(SelectableItemsViewHandler<TItemsView> handler, SelectableItemsView itemsView)
		{
		}

		public static void MapSelectedItems(SelectableItemsViewHandler<TItemsView> handler, SelectableItemsView itemsView)
		{
		}

		public static void MapSelectionMode(SelectableItemsViewHandler<TItemsView> handler, SelectableItemsView itemsView)
		{
		}

		partial void UpdateIsItemTapEnabled(SelectableItemsView itemsView)
		{
			if (((IElementHandler)this).PlatformView is ListViewBase listViewBase)
			{
				if (!itemsView.IsItemTapEnabled)
					ClearItemPointer();
				_itemClickOverride.Update(listViewBase, ListViewBase.IsItemClickEnabledProperty, itemsView.IsItemTapEnabled);
			}
		}

		void PlatformItemClick(object sender, ItemClickEventArgs args)
		{
			if (ItemsView is not SelectableItemsView itemsView || !itemsView.IsItemTapEnabled || sender is not ListViewBase listViewBase)
			{
				return;
			}

			var connection = _itemTapConnection;
			var tap = CaptureItemClick(listViewBase, args.ClickedItem);
			if (tap is null)
				return;

			// ItemClick is raised before the platform selection changes; report the tap after the selection is updated
			if (!listViewBase.DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, SendIfConnected))
			{
				SendIfConnected();
			}

			void SendIfConnected()
			{
				if (_itemTapConnection == connection && ReferenceEquals(itemsView.Handler, this) && ReferenceEquals(PlatformView, listViewBase))
					itemsView.SendItemTapped(tap);
			}
		}

		void OnItemPointerPressed(object sender, PointerRoutedEventArgs args)
		{
			if (sender is ListViewBase list)
				CaptureItemPointerPress(list, args.OriginalSource as DependencyObject, args.Pointer.PointerId);
		}

		internal void CaptureItemPointerPress(ListViewBase list, DependencyObject originalSource, uint pointerId)
		{
			ClearItemPointer();
			if (ItemsView is not { IsItemTapEnabled: true, ItemTemplate: null })
				return;

			for (var current = originalSource; current is not null && !ReferenceEquals(current, list);
				current = VisualTreeHelper.GetParent(current))
			{
				if (current is SelectorItem container && ItemsControl.ItemsControlFromItemContainer(container) == list)
				{
					_pressedItem = (container, pointerId);
					break;
				}
			}
		}

		void OnItemPointerEnded(object sender, PointerRoutedEventArgs args)
		{
			if (_itemPointerEndedPending || _pressedItem is not { } press ||
				press.PointerId != args.Pointer.PointerId || sender is not ListViewBase list)
				return;

			// ItemClick can follow release in the same input turn, after the release has bubbled.
			_itemPointerEndedPending = true;
			if (!list.DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, _clearEndedItemPointer))
				ClearItemPointer();
		}

		void ClearEndedItemPointer()
		{
			if (_itemPointerEndedPending)
				ClearItemPointer();
		}

		void ClearItemPointer()
		{
			_itemPointerEndedPending = false;
			_pressedItem = null;
		}

		void OnItemPreviewKeyDown(object sender, KeyRoutedEventArgs args) => ClearItemPointer();

		internal ItemTappedEventArgs CaptureItemClick(ListViewBase listViewBase, object clickedItem)
		{
			var pressedRow = _pressedItem?.Row;
			ClearItemPointer();
			if (clickedItem is GroupFooterItemTemplateContext)
				return null;

			var item = clickedItem is ItemTemplateContext itemPair ? itemPair.Item : clickedItem;
			var pressedIndex = pressedRow is not null && ItemsControl.ItemsControlFromItemContainer(pressedRow) == listViewBase
				? listViewBase.IndexFromContainer(pressedRow) : -1;
			var row = (uint)pressedIndex < (uint)listViewBase.Items.Count && Equals(listViewBase.Items[pressedIndex], clickedItem)
				? pressedIndex
				: ResolveItemRow(listViewBase.Items, clickedItem, GetFocusedIndex(listViewBase));

			if (row < 0)
				return ItemsView.CreateItemTappedEventArgs(item, null, -1, -1);

			if (CollectionViewSource?.IsSourceGrouped != true)
				return ItemsView.CreateItemTappedEventArgs(item, null, -1, row);

			// The rows of a grouped source are the items of each group in turn, followed by the group's footer if any.
			if (CollectionViewSource.Source is not GroupedItemTemplateCollection groupedRows)
				return ItemsView.CreateItemTappedEventArgs(item, null, -1, -1);

			var position = 0;
			var listViewOffset = 0;

			foreach (var entry in groupedRows)
			{
				var count = entry.Items is System.Collections.IEnumerable groupItems ? Count(groupItems) : 0;

				if (row < position + count)
					return new ItemTappedEventArgs(entry.Group, item, listViewOffset + 1 + row - position);

				position += count;
				if (entry.Group is System.Collections.IEnumerable and not string)
					listViewOffset += 1 + count - (entry.FooterItemTemplateContext is null ? 0 : 1);
			}

			return ItemsView.CreateItemTappedEventArgs(item, null, -1, -1);
		}

		static int GetFocusedIndex(ListViewBase listViewBase)
		{
			if (listViewBase.XamlRoot is not null &&
				Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(listViewBase.XamlRoot) is Microsoft.UI.Xaml.Controls.Primitives.SelectorItem container &&
				ItemsControl.ItemsControlFromItemContainer(container) == listViewBase)
			{
				return listViewBase.IndexFromContainer(container);
			}

			return -1;
		}

		internal static int ResolveItemRow(System.Collections.Generic.IList<object> items, object clickedItem, int focusedIndex)
		{
			var templated = clickedItem is ItemTemplateContext;
			if ((uint)focusedIndex < (uint)items.Count &&
				(templated ? ReferenceEquals(items[focusedIndex], clickedItem) : Equals(items[focusedIndex], clickedItem)))
			{
				return focusedIndex;
			}

			// A pointer activation can come from a different row than the focused one.
			return templated ? IndexOfReference(items, clickedItem) : -1;
		}

		static int Count(System.Collections.IEnumerable items)
		{
			if (items is System.Collections.ICollection collection)
			{
				return collection.Count;
			}

			if (items is IReadOnlyCollection<ItemTemplateContext> templatedItems)
			{
				return templatedItems.Count;
			}

			var count = 0;

			foreach (var _ in items)
			{
				count++;
			}

			return count;
		}

		static int IndexOfReference(System.Collections.IEnumerable items, object item)
		{
			var index = 0;

			foreach (var candidate in items)
			{
				if (ReferenceEquals(candidate, item))
				{
					return index;
				}

				index++;
			}

			return -1;
		}

		void UpdatePlatformSelection()
		{
			_ignorePlatformSelectionChange = true;
			var useLegacyGroupFooterBehavior = GroupFooterItemTemplateContext.UsesLegacyBehavior(ListViewBase);

			switch (ListViewBase.SelectionMode)
			{
				case WASDKListViewSelectionMode.None:
					break;
				case WASDKListViewSelectionMode.Single:
					if (ItemsView != null)
					{
						var selectedItem = ItemsView.SelectedItem;
						object nativeSelection = null;
						if (selectedItem != null)
						{
							var items = ListViewBase.Items;
							for (int i = 0; i < items.Count; i++)
							{
								var item = items[i];
								if (!useLegacyGroupFooterBehavior && item is GroupFooterItemTemplateContext)
									continue;

								if (object.Equals(item is ItemTemplateContext itemPair ? itemPair.Item : item, selectedItem))
								{
									nativeSelection = item;
									break;
								}
							}
						}
						ListViewBase.SelectedItem = nativeSelection;
					}

					break;
				case WASDKListViewSelectionMode.Multiple:
					ListViewBase.SelectedItems.Clear();
					var nativeItems = ListViewBase.Items;
					for (int i = 0; i < nativeItems.Count; i++)
					{
						var nativeItem = nativeItems[i];
						if (!useLegacyGroupFooterBehavior && nativeItem is GroupFooterItemTemplateContext)
						{
							continue;
						}

						if (nativeItem is ItemTemplateContext itemPair && ItemsView.SelectedItems.Contains(itemPair.Item))
						{
							ListViewBase.SelectedItems.Add(nativeItem);
						}
						else if (ItemsView.SelectedItems.Contains(nativeItem))
						{
							ListViewBase.SelectedItems.Add(nativeItem);
						}
					}
					break;
				case WASDKListViewSelectionMode.Extended:
					break;
				default:
					break;
			}

			UpdateItemContentControlSelection(ListViewBase, useLegacyGroupFooterBehavior);
			_ignorePlatformSelectionChange = false;
		}

		void VirtualSelectionChanged(object sender, SelectionChangedEventArgs e)
		{
			// When the selection changes within the SelectionChanged event, the new selection isn't immediately reflected in the view.
			// After the virtual selection is correctly updated, the flag is reset to enable future updates
			if (_ignoreVirtualSelectionChange)
			{
				_ignoreVirtualSelectionChange = false;
				return;
			}
			UpdatePlatformSelection();
		}

		void OnPlatformGettingFocus(UIElement sender, GettingFocusEventArgs args)
		{
			_previousFocusedElement = args.OldFocusedElement;
		}

		void OnPlatformGotFocus(object sender, RoutedEventArgs args)
		{
			_previousFocusedElement = null;
		}

		void PlatformSelectionChanged(object sender, WASDKSelectionChangedEventArgs args)
		{
			if (sender is not ListViewBase platformView ||
				_ignorePlatformSelectionChange ||
				!ReferenceEquals(((IElementHandler)this).PlatformView, platformView) ||
				((IElementHandler)this).VirtualView is null)
			{
				return;
			}

			if (_previousFocusedElement is { } previousFocusedElement)
			{
				// ListViewBase changes focus before selection, but WinUI reports LostFocus asynchronously.
				_previousFocusedElement = null;
				UpdateIsFocusedIfFocusMoved(previousFocusedElement);
				if (!ReferenceEquals(((IElementHandler)this).PlatformView, platformView) ||
					((IElementHandler)this).VirtualView is null)
				{
					return;
				}
			}

			var useLegacyGroupFooterBehavior = GroupFooterItemTemplateContext.UsesLegacyBehavior(platformView);
			switch (platformView.SelectionMode)
			{
				case WASDKListViewSelectionMode.None:
					break;
				case WASDKListViewSelectionMode.Single:
					if (!useLegacyGroupFooterBehavior && platformView.SelectedItem is GroupFooterItemTemplateContext)
					{
						// Restore the exact native row; equal data items can belong to different groups.
						var removedRow = args.RemovedItems.Count > 0 ? args.RemovedItems[0] as ItemTemplateContext : null;
						ItemTemplateContext previousRow = null;
						if (removedRow is not null and not GroupFooterItemTemplateContext)
						{
							var items = platformView.Items;
							for (int i = 0; i < items.Count; i++)
							{
								if (ReferenceEquals(items[i], removedRow))
								{
									previousRow = removedRow;
									break;
								}
							}
						}

						_ignorePlatformSelectionChange = true;
						try
						{
							platformView.SelectedItem = previousRow;
						}
						finally
						{
							_ignorePlatformSelectionChange = false;
						}

						// Footer interaction must not overwrite a pending MAUI selection.
						return;
					}

					UpdateVirtualSingleSelection(platformView);
					break;
				case WASDKListViewSelectionMode.Multiple:
					if (!useLegacyGroupFooterBehavior)
					{
						var footerAdded = false;
						var itemChanged = args.RemovedItems.Count > 0;
						var addedItems = args.AddedItems;
						for (int i = 0; i < addedItems.Count; i++)
						{
							var item = addedItems[i];
							if (item is GroupFooterItemTemplateContext)
							{
								footerAdded = true;
								_ignorePlatformSelectionChange = true;
								try
								{
									platformView.SelectedItems.Remove(item);
								}
								finally
								{
									_ignorePlatformSelectionChange = false;
								}
							}
							else
							{
								itemChanged = true;
							}
						}

						if (footerAdded && !itemChanged)
							return;
					}
					UpdateVirtualMultipleSelection(platformView);
					break;
				default:
					break;
			}

			if (!ReferenceEquals(((IElementHandler)this).PlatformView, platformView))
			{
				return;
			}

			UpdateItemContentControlSelection(platformView, useLegacyGroupFooterBehavior);
		}

		void UpdateVirtualSingleSelection(ListViewBase platformView)
		{
			var selectedItem = platformView.SelectedItem is ItemTemplateContext itemPair
				? itemPair.Item
				: platformView.SelectedItem;

			if (ItemsView != null)
			{
				_ignoreVirtualSelectionChange = true;
				ItemsView.SelectedItem = selectedItem;

				_ignoreVirtualSelectionChange = false;
			}
		}

		void UpdateVirtualMultipleSelection(ListViewBase platformView)
		{
			ItemsView.SelectionChanged -= VirtualSelectionChanged;

			var selection = new List<object>();
			for (int n = 0; n < platformView.SelectedItems.Count; n++)
			{
				var item = platformView.SelectedItems[n];
				selection.Add(item is ItemTemplateContext itc ? itc.Item : item);
			}

			ItemsView.UpdateSelectedItems(selection);

			ItemsView.SelectionChanged += VirtualSelectionChanged;
		}

		void UpdateItemContentControlSelection(ListViewBase platformView, bool useLegacyGroupFooterBehavior)
		{
			var formsItemContentControls = platformView.GetChildren<ItemContentControl>();

			foreach (var formsItemContentControl in formsItemContentControls)
			{
				if (formsItemContentControl.IsSelectionExcluded(useLegacyGroupFooterBehavior))
				{
					continue;
				}

				var item = formsItemContentControl.ItemDataContext;
				bool isSelected = object.Equals(ItemsView.SelectedItem, item) || ItemsView.SelectedItems.Contains(item);
				formsItemContentControl.UpdateIsSelected(isSelected);
			}
		}

		protected override void UpdateItemsLayout()
		{
			_ignorePlatformSelectionChange = true;

			base.UpdateItemsLayout();
			_ignorePlatformSelectionChange = false;
		}

		protected override void UpdateItemsSource()
		{
			_ignorePlatformSelectionChange = true;

			base.UpdateItemsSource();
			UpdatePlatformSelection();

			_ignorePlatformSelectionChange = false;
		}

		partial class SelectionModeConvert : Microsoft.UI.Xaml.Data.IValueConverter
		{
			public object Convert(object value, Type targetType, object parameter, string language)
			{
				var formSelectionMode = (SelectionMode)value;
				switch (formSelectionMode)
				{
					case SelectionMode.None:
						return WASDKListViewSelectionMode.None;
					case SelectionMode.Single:
						return WASDKListViewSelectionMode.Single;
					case SelectionMode.Multiple:
						return WASDKListViewSelectionMode.Multiple;
					default:
						return WASDKListViewSelectionMode.None;
				}
			}

			public object ConvertBack(object value, Type targetType, object parameter, string language)
			{
				var uwpListViewSelectionMode = (WASDKListViewSelectionMode)value;
				switch (uwpListViewSelectionMode)
				{
					case WASDKListViewSelectionMode.None:
						return SelectionMode.None;
					case WASDKListViewSelectionMode.Single:
						return SelectionMode.Single;
					case WASDKListViewSelectionMode.Multiple:
						return SelectionMode.Multiple;
					case WASDKListViewSelectionMode.Extended:
						return SelectionMode.None;
					default:
						return SelectionMode.None;
				}
			}
		}
	}
}
