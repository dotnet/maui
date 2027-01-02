#nullable disable
using System;
using Foundation;
using Microsoft.Maui.Controls.Handlers.Items;
using ObjCRuntime;
using UIKit;

namespace Microsoft.Maui.Controls.Handlers.Items2
{
	public class ReorderableItemsViewDelegator2<TItemsView, TViewController> : GroupableItemsViewDelegator2<TItemsView, TViewController>
		where TItemsView : ReorderableItemsView
		where TViewController : ReorderableItemsViewController2<TItemsView>
	{
		internal override bool CanSkipVisibleItems => GetType() == typeof(ReorderableItemsViewDelegator2<TItemsView, TViewController>);

		public ReorderableItemsViewDelegator2(UICollectionViewLayout itemsViewLayout, TViewController ItemsViewController2)
			: base(itemsViewLayout, ItemsViewController2)
		{
		}

		public override void WillDisplayCell(UICollectionView collectionView, UICollectionViewCell cell, NSIndexPath indexPath)
		{
			if (cell is TemplatedCell2 { PlatformHandler.VirtualView: IVisualTreeElement root })
			{
				TemplateHelpers.ResumeActivityIndicators(root);
			}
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
