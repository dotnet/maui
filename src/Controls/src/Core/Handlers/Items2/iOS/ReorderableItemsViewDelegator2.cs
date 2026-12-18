#nullable disable
using System;
using Foundation;
using Microsoft.Maui.Controls.Handlers.Items;
using Microsoft.Maui.Platform;
using ObjCRuntime;
using UIKit;

namespace Microsoft.Maui.Controls.Handlers.Items2
{
	public class ReorderableItemsViewDelegator2<TItemsView, TViewController> : GroupableItemsViewDelegator2<TItemsView, TViewController>
		where TItemsView : ReorderableItemsView
		where TViewController : ReorderableItemsViewController2<TItemsView>
	{
		public ReorderableItemsViewDelegator2(UICollectionViewLayout itemsViewLayout, TViewController ItemsViewController2)
			: base(itemsViewLayout, ItemsViewController2)
		{
		}

		public override void WillDisplayCell(UICollectionView collectionView, UICollectionViewCell cell, NSIndexPath indexPath)
		{
			if (cell is TemplatedCell2 { PlatformHandler: { } handler } &&
				handler.VirtualView is IActivityIndicator { IsRunning: true, Visibility: Visibility.Visible } &&
				handler.PlatformView is MauiActivityIndicator indicator)
			{
				// Recycled cells can become visible without a layout pass or an IsRunning change.
				indicator.StopAnimating();
				handler.UpdateValue(nameof(IActivityIndicator.IsRunning));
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
