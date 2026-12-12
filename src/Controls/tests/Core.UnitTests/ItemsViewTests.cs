using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Microsoft.Maui.Devices;
using Microsoft.Maui.Handlers;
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
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public void DisconnectingItemsViewNotifiesOwnerBeforeLiveCell(bool disconnectThroughTree, bool orphanDuringTeardown)
		{
			var ownerHandler = new TrackingItemsViewHandler();
			var itemsView = new CollectionView { Handler = ownerHandler };
			var cell = new Button { Handler = new HandlerStub() };
			itemsView.AddLogicalChild(cell);
			itemsView.TrackTemplatedItemView(cell);
			if (orphanDuringTeardown)
				ownerHandler.NativeTeardown = () => itemsView.RemoveLogicalChild(cell);

			var notifications = new List<string>();
			itemsView.HandlerChanged += (_, _) => notifications.Add("owner");
			cell.HandlerChanged += (_, _) => notifications.Add("cell");

			if (disconnectThroughTree)
				itemsView.DisconnectHandlers();
			else
				itemsView.Handler.DisconnectHandler();

			Assert.Equal(new[] { "owner", "cell" }, notifications);
			Assert.Null(itemsView.Handler);
			Assert.Null(cell.Handler);
		}

		[Fact]
		public void DisconnectingItemsViewCleansUpDescendantOfUnboundTemplate()
		{
			var itemsView = new CollectionView { Handler = new TrackingItemsViewHandler() };
			var child = new Button { Handler = new HandlerStub() };
			UnbindTemplate(itemsView, child);
			var unusedRoot = UnbindTemplate(itemsView, null);

			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();

			Assert.False(IsAlive(unusedRoot));
			Assert.NotNull(child.Handler);

			itemsView.Handler.DisconnectHandler();

			Assert.Null(child.Handler);
			GC.KeepAlive(itemsView);

			[MethodImpl(MethodImplOptions.NoInlining)]
			static bool IsAlive(WeakReference<ContentView> reference) => reference.TryGetTarget(out _);

			[MethodImpl(MethodImplOptions.NoInlining)]
			static WeakReference<ContentView> UnbindTemplate(CollectionView owner, Button child)
			{
				child ??= new Button { Handler = new HandlerStub() };
				var root = new ContentView { Content = child, Handler = new TestContentViewHandler() };
				owner.AddLogicalChild(root);
				owner.TrackTemplatedItemView(root);
				owner.PreserveUnboundTemplateRoot(root);
				Assert.True(owner.RemoveLogicalChild(root));
				return new(root);
			}
		}

		[Fact]
		public void DisconnectTemplatedItemViewsDisconnectsNestedHandlersOfOrphanedCell()
		{
			var itemsView = new CollectionView { Handler = new TrackingItemsViewHandler() };
			var child = new Button { Handler = new HandlerStub() };
			var root = new ContentView { Content = child, Handler = new TestContentViewHandler() };
			itemsView.AddLogicalChild(root);
			itemsView.TrackTemplatedItemView(root);
			itemsView.RemoveLogicalChild(root);

			itemsView.DisconnectHandlers();

			Assert.Null(root.Handler);
			Assert.Null(child.Handler);
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void DisconnectingItemsViewPreservesRecycledCellOrder(bool disconnectThroughTree)
		{
			var ownerHandler = new TrackingItemsViewHandler();
			var itemsView = new CollectionView { Handler = ownerHandler };
			var page = new ContentPage { Content = itemsView };
			var first = new Button { Handler = new HandlerStub() };
			var second = new Button { Handler = new HandlerStub() };
			var orphan = new Button { Handler = new HandlerStub() };
			foreach (var cell in new[] { first, second, orphan })
			{
				itemsView.AddLogicalChild(cell);
				itemsView.TrackTemplatedItemView(cell);
			}

			itemsView.RemoveLogicalChild(orphan);
			itemsView.RemoveLogicalChild(first);
			itemsView.AddLogicalChild(first);
			ownerHandler.NativeTeardown = () =>
			{
				itemsView.RemoveLogicalChild(second);
				itemsView.RemoveLogicalChild(first);
			};

			var notifications = new List<string>();
			itemsView.HandlerChanged += (_, _) => notifications.Add("owner");
			second.HandlerChanged += (_, _) =>
			{
				Assert.Equal(disconnectThroughTree, first.Handler is not null);
				notifications.Add("second");
			};
			first.HandlerChanged += (_, _) => notifications.Add("first");
			orphan.HandlerChanged += (_, _) => Assert.Null(itemsView.Handler);

			if (disconnectThroughTree)
				page.DisconnectHandlers();
			else
				itemsView.Handler.DisconnectHandler();

			var expected = disconnectThroughTree
				? new[] { "owner", "second", "first" }
				: new[] { "owner", "first", "second" };
			Assert.Equal(expected, notifications);
			Assert.Null(first.Handler);
			Assert.Null(second.Handler);
			Assert.Null(orphan.Handler);
		}

		[Fact]
		public void DirectDisconnectFromAnotherOwnersCallbackDoesNotUseOuterTraversal()
		{
			var first = new CollectionView { Handler = new TrackingItemsViewHandler() };
			var second = new CollectionView { Handler = new TrackingItemsViewHandler() };
			var cell = new Button { Handler = new HandlerStub() };
			second.AddLogicalChild(cell);
			second.TrackTemplatedItemView(cell);
			var page = new ContentPage { Content = new VerticalStackLayout { first, second } };
			var disconnectedInCallback = false;

			first.HandlerChanged += (_, _) =>
			{
				Assert.NotNull(cell.Handler);
				second.Handler.DisconnectHandler();
				Assert.Null(second.Handler);
				Assert.Null(cell.Handler);
				disconnectedInCallback = true;
			};

			page.DisconnectHandlers();

			Assert.True(disconnectedInCallback);
		}

		[Fact]
		public void ReplacingItemsViewHandlerCleansUpOldCellsBeforeConnectingReplacement()
		{
			var itemsView = new CollectionView { Handler = new TrackingItemsViewHandler() };
			var oldCell = new Button { Handler = new HandlerStub() };
			itemsView.AddLogicalChild(oldCell);
			itemsView.TrackTemplatedItemView(oldCell);

			var newCell = new Button { Handler = new HandlerStub() };
			var newCellHandler = newCell.Handler;
			var replacement = new TrackingItemsViewHandler
			{
				NativeConnect = () =>
				{
					Assert.Null(oldCell.Handler);
					itemsView.AddLogicalChild(newCell);
					itemsView.TrackTemplatedItemView(newCell);
				}
			};

			itemsView.Handler = replacement;

			Assert.Same(replacement, itemsView.Handler);
			Assert.Same(newCellHandler, newCell.Handler);
		}

		[Fact]
		public void DisconnectSupersededTemplatedItemViewRetiresTrackingBeforeOwnerTeardown()
		{
			var itemsView = new CollectionView { Handler = new TrackingItemsViewHandler() };
			var child = new Button { Handler = new HandlerStub() };
			var root = new ContentView { Content = child, Handler = new TestContentViewHandler() };
			itemsView.AddLogicalChild(root);
			itemsView.TrackTemplatedItemView(root);
			itemsView.RemoveLogicalChild(root);

			itemsView.DisconnectSupersededTemplatedItemView(root);

			Assert.Null(root.Handler);
			Assert.Null(child.Handler);

			var reconnected = new HandlerStub();
			child.Handler = reconnected;
			itemsView.Handler.DisconnectHandler();
			Assert.Same(reconnected, child.Handler);
		}

		class TestContentViewHandler() : ViewHandler<ContentView, object>(new PropertyMapper<IView>())
		{
			protected override object CreatePlatformView() => new object();
		}

		class TrackingItemsViewHandler() : ViewHandler<ItemsView, object>(new PropertyMapper<IView>())
		{
			public Action NativeConnect { get; set; }
			public Action NativeTeardown { get; set; }

			protected override object CreatePlatformView() => new object();

			protected override void ConnectHandler(object platformView) => NativeConnect?.Invoke();

			protected override void DisconnectHandler(object platformView) => NativeTeardown?.Invoke();

			private protected override void OnDisconnected(IElement oldVirtualView, Maui.ViewExtensions.HandlerDisconnectTraversal traversal) =>
				((ItemsView)oldVirtualView).DisconnectTemplatedItemViews(traversal);
		}
	}
}