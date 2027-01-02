using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Devices;
using NSubstitute;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{

	public class ItemsViewTests : BaseTestFixture
	{
		public ItemsViewTests()
		{

			DeviceDisplay.SetCurrent(new MockDeviceDisplay());
		}

		[Fact]
		public void ScrollToGroupRoutesEmptyGroupWithoutChangingItemScroll()
		{
			var group = Array.Empty<string>();
			var handler = (IViewHandler)Substitute.For(
				new[] { typeof(IViewHandler), typeof(IGroupHeaderScrollHandler) }, Array.Empty<object>());
			var scrollHandler = (IGroupHeaderScrollHandler)handler;
			var view = new CollectionView
			{
				IsGrouped = true,
				ItemsSource = new[] { group },
				GroupHeaderTemplate = new DataTemplate(() => new Label()),
				Handler = handler
			};
			ScrollToRequestEventArgs itemRequest = null;
			view.ScrollToRequested += (_, args) => itemRequest = args;

			view.ScrollToGroup(0);
			view.ScrollToGroup(group, animate: false);

			scrollHandler.Received(1).TryScrollToGroupHeader(0, null, true);
			scrollHandler.Received(1).TryScrollToGroupHeader(null, group, false);
			Assert.Null(itemRequest);

			view.ScrollTo(0);

			Assert.NotNull(itemRequest);
			Assert.Equal(ScrollToMode.Position, itemRequest.Mode);
			Assert.Equal(0, itemRequest.Index);
			Assert.Equal(-1, itemRequest.GroupIndex);
			Assert.Equal(ScrollToPosition.MakeVisible, itemRequest.ScrollToPosition);
			Assert.True(itemRequest.IsAnimated);

			itemRequest = null;
			var item = new object();
			view.ScrollTo(item, group, ScrollToPosition.Center, animate: false);

			Assert.NotNull(itemRequest);
			Assert.Equal(ScrollToMode.Element, itemRequest.Mode);
			Assert.Same(item, itemRequest.Item);
			Assert.Same(group, itemRequest.Group);
			Assert.Equal(ScrollToPosition.Center, itemRequest.ScrollToPosition);
			Assert.False(itemRequest.IsAnimated);
		}

		[Fact]
		public void ScrollToGroupRejectsInvalidArguments()
		{
			var view = new CollectionView();

			Assert.Throws<ArgumentOutOfRangeException>("groupIndex", () => view.ScrollToGroup(-1));
			Assert.Throws<ArgumentNullException>("group", () => view.ScrollToGroup(null));
		}

		[Theory]
		[InlineData(false, true)]
		[InlineData(true, false)]
		public void ScrollToGroupDoesNotDispatchWithoutGroupingAndHeader(bool isGrouped, bool hasHeader)
		{
			var handler = (IViewHandler)Substitute.For(
				new[] { typeof(IViewHandler), typeof(IGroupHeaderScrollHandler) }, Array.Empty<object>());
			var view = new CollectionView
			{
				IsGrouped = isGrouped,
				ItemsSource = new[] { Array.Empty<string>() },
				GroupHeaderTemplate = hasHeader ? new DataTemplate(() => new Label()) : null,
				Handler = handler
			};

			view.ScrollToGroup(0);

			((IGroupHeaderScrollHandler)handler).DidNotReceiveWithAnyArgs().TryScrollToGroupHeader(default, default, default);
		}

		[Fact]
		public void VerticalListMeasurement()
		{
			var itemsView = new StructuredItemsView();

			var sizeRequest = itemsView.Measure(double.PositiveInfinity, double.PositiveInfinity, MeasureFlags.None);

			var scaled = DeviceDisplay.MainDisplayInfo.GetScaledScreenSize();
			Assert.Equal(sizeRequest.Request.Height, scaled.Height);
			Assert.Equal(sizeRequest.Request.Width, scaled.Width);
		}

		[Fact]
		public void HorizontalListMeasurement()
		{
			var itemsView = new StructuredItemsView();

			itemsView.ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Horizontal);

			var sizeRequest = itemsView.Measure(double.PositiveInfinity, double.PositiveInfinity, MeasureFlags.None);

			var scaled = DeviceDisplay.MainDisplayInfo.GetScaledScreenSize();
			Assert.Equal(sizeRequest.Request.Height, scaled.Height);
			Assert.Equal(sizeRequest.Request.Width, scaled.Width);
		}

		[Fact]
		public void BindingContextPropagatesLayouts()
		{
			var bindingContext = new object();
			var itemsView = new StructuredItemsView();
			itemsView.BindingContext = bindingContext;
			var linearItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Horizontal);
			itemsView.ItemsLayout = linearItemsLayout;

			// BindingContext is set when ItemsLayout is set
			Assert.Equal(itemsView.BindingContext, linearItemsLayout.BindingContext);

			// BindingContext is updated when BindingContext on ItemsView is changed
			bindingContext = new object();
			itemsView.BindingContext = bindingContext;
			Assert.Equal(itemsView.BindingContext, linearItemsLayout.BindingContext);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void HandlersOfScrolledObserveScrolled(bool carousel)
		{
			ItemsView collectionView = carousel ? new CarouselView() : new CollectionView();
			Assert.False(collectionView.HasScrolledObservers);

			EventHandler<ItemsViewScrolledEventArgs> handler = (_, _) => { };
			collectionView.Scrolled += handler;
			Assert.True(collectionView.HasScrolledObservers);

			collectionView.Scrolled -= handler;
			Assert.False(collectionView.HasScrolledObservers);
		}

		[Fact]
		public void CustomViewsAlwaysObserveScrolled()
		{
			Assert.True(new CollectionViewOverridingOnScrolled().HasScrolledObservers);
			Assert.True(new CollectionViewNotOverridingOnScrolled().HasScrolledObservers);
		}

		// The Windows handlers skip finding the visible items on scroll only while neither Scrolled nor the
		// remaining items threshold uses them.
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ScrollNeedsVisibleItemsOnlyWhenObservedOrThresholdSet(bool carousel)
		{
			ItemsView itemsView = carousel ? new CarouselView() : new CollectionView();
			Assert.False(itemsView.NeedsVisibleItemsOnScroll);

			itemsView.RemainingItemsThreshold = 0;
			Assert.True(itemsView.NeedsVisibleItemsOnScroll);
			itemsView.RemainingItemsThreshold = -1;
			Assert.False(itemsView.NeedsVisibleItemsOnScroll);

			EventHandler<ItemsViewScrolledEventArgs> handler = (_, _) => { };
			itemsView.Scrolled += handler;
			Assert.True(itemsView.NeedsVisibleItemsOnScroll);
			itemsView.Scrolled -= handler;
			Assert.False(itemsView.NeedsVisibleItemsOnScroll);

			Assert.True(new CollectionViewNotOverridingOnScrolled().NeedsVisibleItemsOnScroll);
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public void CustomOnScrolledRunsOnEveryNotification(bool inherited, bool callBase)
		{
			CountingScrolledCollectionView collectionView = inherited
				? new InheritedScrolledCollectionView(callBase)
				: new CountingScrolledCollectionView(callBase);

			for (int i = 1; i <= 3; i++)
			{
				Assert.True(collectionView.HasScrolledObservers);
				collectionView.SendScrolled(new ItemsViewScrolledEventArgs());
				Assert.Equal(i, collectionView.ScrolledCount);
			}
		}

		class CollectionViewOverridingOnScrolled : CollectionView
		{
			protected override void OnScrolled(ItemsViewScrolledEventArgs e) => base.OnScrolled(e);
		}

		class CollectionViewNotOverridingOnScrolled : CollectionView
		{
			protected override void OnRemainingItemsThresholdReached() { }
		}

		class CountingScrolledCollectionView : CollectionView
		{
			readonly bool _callBase;

			public CountingScrolledCollectionView(bool callBase) => _callBase = callBase;

			public int ScrolledCount { get; private set; }

			protected override void OnScrolled(ItemsViewScrolledEventArgs e)
			{
				ScrolledCount++;
				if (_callBase)
					base.OnScrolled(e);
			}
		}

		class InheritedScrolledCollectionView : CountingScrolledCollectionView
		{
			public InheritedScrolledCollectionView(bool callBase) : base(callBase)
			{
			}
		}
	}
}