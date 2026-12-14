#nullable disable
using System;
using Foundation;
using Microsoft.Maui.Controls.Handlers.Items;
using Microsoft.Maui.Graphics;
using UIKit;

namespace Microsoft.Maui.Controls.Handlers.Items2
{
	public partial class CarouselViewHandler2
	{

		public CarouselViewHandler2() : base(Mapper)
		{


		}
		public CarouselViewHandler2(PropertyMapper mapper = null) : base(mapper ?? Mapper)
		{

		}

		public static PropertyMapper<CarouselView, CarouselViewHandler2> Mapper = new(ItemsViewMapper)
		{
			[Controls.VisualElement.IsEnabledProperty.PropertyName] = MapIsEnabled,
			[Controls.CarouselView.IsSwipeEnabledProperty.PropertyName] = MapIsSwipeEnabled,
			[Controls.CarouselView.PeekAreaInsetsProperty.PropertyName] = MapPeekAreaInsets,
			[Controls.CarouselView.IsBounceEnabledProperty.PropertyName] = MapIsBounceEnabled,
			[Controls.CarouselView.PositionProperty.PropertyName] = MapPosition,
			[Controls.CarouselView.CurrentItemProperty.PropertyName] = MapCurrentItem,
			[Controls.CarouselView.ItemsLayoutProperty.PropertyName] = MapItemsLayout,
			[Controls.CarouselView.LoopProperty.PropertyName] = MapLoop,
		};
	}

	public partial class CarouselViewHandler2 : ItemsViewHandler2<CarouselView>
	{
		protected override CarouselViewController2 CreateController(CarouselView newElement, UICollectionViewLayout layout)
				=> new(newElement, layout);

		protected override UICollectionViewLayout SelectLayout()
		{
			var weakItemsView = new WeakReference<CarouselView>(ItemsView);
			var weakController = new WeakReference<CarouselViewController2>((CarouselViewController2)Controller);

			return LayoutFactory2.CreateCarouselLayout(weakItemsView, weakController);
		}

		protected override void ScrollToRequested(object sender, ScrollToRequestEventArgs args)
		{
			if (Controller is not CarouselViewController2 carouselViewController2)
			{
				return;
			}

			if (carouselViewController2.ShouldDeferBoundsRestorationScroll(args))
			{
				return;
			}

			// Only explicit requests cancel restoration; its own request must retain the layout gate.
			if (!carouselViewController2.IsBoundsRestorationRequest(args))
			{
				carouselViewController2.CancelPendingBoundsChangeRestoration();
				carouselViewController2.CancelAnimatedSourceResetScroll();
			}

			if (VirtualView?.Loop == true)
			{
				var target = args.Index;
				if (!args.IsAnimated && carouselViewController2.IsCapturingSourceResetScroll)
				{
					if (args.Mode == ScrollToMode.Element)
					{
						target = carouselViewController2.GetIndexForItem(args.Item).Row;
					}
					else if (args.GroupIndex is not (-1 or 0))
					{
						return;
					}

					if (target < 0 || target >= carouselViewController2.ItemsSource.ItemCount)
					{
						return;
					}
				}

				// A reentrant scroll can share this wrapper with the enclosing selection scroll.
				var goToIndexPath = carouselViewController2.GetScrollToIndexPath(target);

				if (!IsIndexPathValid(goToIndexPath))
				{
					return;
				}

				bool IsHorizontal = VirtualView.ItemsLayout.Orientation == ItemsLayoutOrientation.Horizontal;
				UICollectionViewScrollDirection scrollDirection = IsHorizontal ? UICollectionViewScrollDirection.Horizontal : UICollectionViewScrollDirection.Vertical;
				var loopScrollPosition = args.ScrollToPosition.ToCollectionViewScrollPosition(scrollDirection);

				var source = carouselViewController2.ItemsSource;
				bool completeAtDestination = carouselViewController2.PrepareLoopScrollTo(args, target, loopScrollPosition);

				// This looping path bypasses the base ScrollToRequested, so it must clear/arm
				// the MacCatalyst pending restore itself; otherwise this scroll is not protected from
				// the silent contentOffset clamp.
#if MACCATALYST
				if (Controller?.CollectionView is MauiCollectionView mauiCV)
				{
					mauiCV.ClearPendingScrollRestore();
				}
#endif

				Controller.CollectionView.ScrollToItem(goToIndexPath,
					loopScrollPosition,
					args.IsAnimated);

				bool sourceAndViewUnchanged = ReferenceEquals(carouselViewController2.ItemsSource, source) &&
					ReferenceEquals(carouselViewController2.ItemsView, sender);
#if MACCATALYST
				if (sourceAndViewUnchanged && !args.IsAnimated && Controller?.CollectionView is MauiCollectionView mauiCVAfter)
				{
					mauiCVAfter.SetPendingScrollRestore((int)goToIndexPath.Section, (int)goToIndexPath.Item, loopScrollPosition);
				}
#endif
				if (completeAtDestination && sourceAndViewUnchanged)
				{
					carouselViewController2.CompleteScrollToAtCurrentDestination(target, loopScrollPosition);
				}
			}
			else
			{
				var source = carouselViewController2.ItemsSource;
				var target = carouselViewController2.PrepareScrollTo(args);
				base.ScrollToRequested(sender, args);
				if (target >= 0 && ReferenceEquals(carouselViewController2.ItemsSource, source) &&
					ReferenceEquals(carouselViewController2.ItemsView, sender))
				{
					carouselViewController2.CompleteScrollToAtCurrentDestination(target, args.ScrollToPosition);
				}
			}
		}

		public static void MapIsEnabled(CarouselViewHandler2 handler, CarouselView carouselView)
		{
			handler.Controller?.CollectionView?.UpdateIsEnabled(carouselView);

			// Also updates the outer Controller.View, which gates touch delivery
			// but is otherwise left stale by the CollectionView-only update above.
			ViewHandler.MapIsEnabled(handler, carouselView);
		}

		public static void MapIsSwipeEnabled(CarouselViewHandler2 handler, CarouselView carouselView)
		{
			if (handler.Controller.CollectionView is MauiCollectionView mauiCV)
			{
				mauiCV.SetSwipeEnabled(carouselView.IsSwipeEnabled);
			}
		}

		public static void MapIsBounceEnabled(CarouselViewHandler2 handler, CarouselView carouselView)
		{
			if (handler.Controller.CollectionView is MauiCollectionView mauiCV)
			{
				mauiCV.SetBounceEnabled(carouselView.IsBounceEnabled);
			}
		}

		public static void MapItemsLayout(CarouselViewHandler2 handler, CarouselView carouselView)
		{
			handler.UpdateLayout();
			(handler.Controller as CarouselViewController2)?.UpdateScrollingConstraints();
		}

		public static void MapPeekAreaInsets(CarouselViewHandler2 handler, CarouselView carouselView)
		{
			handler.UpdateLayout();
		}

		public static void MapCurrentItem(CarouselViewHandler2 handler, CarouselView carouselView)
		{
			(handler.Controller as CarouselViewController2)?.UpdateFromCurrentItem();
		}

		public static void MapPosition(CarouselViewHandler2 handler, CarouselView carouselView)
		{
			// If the initial position hasn't been set, we have a UpdateInitialPosition call on CarouselViewController2
			// that will handle this so we want to skip this mapper call. We need to wait for the CollectionView to be ready
			if (handler.Controller is CarouselViewController2 CarouselViewController2 && CarouselViewController2.InitialPositionSet)
			{
				CarouselViewController2.UpdateFromPosition();
			}
		}

		public static void MapLoop(CarouselViewHandler2 handler, CarouselView carouselView)
		{
			(handler.Controller as CarouselViewController2)?.UpdateLoop();
		}

	}
}