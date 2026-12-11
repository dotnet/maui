using System;
using System.Collections.Generic;
using Microsoft.Maui.Devices;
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