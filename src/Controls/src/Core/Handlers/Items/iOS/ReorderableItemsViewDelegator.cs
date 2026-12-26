#nullable disable
using System;
using Foundation;
using ObjCRuntime;
using UIKit;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	[Obsolete("This type is obsolete on iOS and Mac Catalyst. Use Microsoft.Maui.Controls.Handlers.Items2.ReorderableItemsViewDelegator2<TItemsView, TViewController> instead.")]
	public class ReorderableItemsViewDelegator<TItemsView, TViewController> : GroupableItemsViewDelegator<TItemsView, TViewController>
		where TItemsView : ReorderableItemsView
		where TViewController : ReorderableItemsViewController<TItemsView>
	{
		internal override bool CanSkipVisibleItems => GetType() == typeof(ReorderableItemsViewDelegator<TItemsView, TViewController>);

		public ReorderableItemsViewDelegator(ItemsViewLayout itemsViewLayout, TViewController itemsViewController)
			: base(itemsViewLayout, itemsViewController)
		{
		}

		public override NSIndexPath GetTargetIndexPathForMove(UICollectionView collectionView, NSIndexPath originalIndexPath, NSIndexPath proposedIndexPath)
		{
			var itemsView = ViewController?.ItemsView;

			if (itemsView?.IsGrouped != true)
			{
				return proposedIndexPath;
			}

			var itemsSource = ViewController?.ItemsSource;
			if (itemsSource == null)
			{
				return proposedIndexPath;
			}

			return ReorderableItemsViewExtensions.GetTargetIndexPathForGroupedMove(
				originalIndexPath,
				proposedIndexPath,
				itemsView,
				itemsSource,
				ViewController.HasInteractivelyMoved);
		}
	}
}
