#nullable disable
using System;
using System.Collections.Generic;
using System.Text;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Handlers;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using WASDKListViewSelectionMode = Microsoft.UI.Xaml.Controls.ListViewSelectionMode;
using WASDKSelectionChangedEventArgs = Microsoft.UI.Xaml.Controls.SelectionChangedEventArgs;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	public partial class SelectableItemsViewHandler<TItemsView> : StructuredItemsViewHandler<TItemsView> where TItemsView : SelectableItemsView
	{
		bool _ignorePlatformSelectionChange;
		bool _ignoreVirtualSelectionChange;
		DependencyObject _previousFocusedElement;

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
				if (ItemsView is CollectionView)
				{
					newListViewBase.GettingFocus += OnPlatformGettingFocus;
					newListViewBase.GotFocus += OnPlatformGotFocus;
				}
			}

			UpdatePlatformSelection();
		}

		protected override void DisconnectHandler(ListViewBase platformView)
		{
			var oldListViewBase = platformView;

			if (oldListViewBase != null)
			{
				oldListViewBase.SelectionChanged -= PlatformSelectionChanged;
				oldListViewBase.GettingFocus -= OnPlatformGettingFocus;
				oldListViewBase.GotFocus -= OnPlatformGotFocus;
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

				bool isSelected = object.Equals(ItemsView.SelectedItem, formsItemContentControl.FormsDataContext) || ItemsView.SelectedItems.Contains(formsItemContentControl.FormsDataContext);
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
