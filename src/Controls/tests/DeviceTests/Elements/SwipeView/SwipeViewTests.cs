using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Xunit;
#if IOS || MACCATALYST
using CollectionViewHandler = Microsoft.Maui.Controls.Handlers.Items2.CollectionViewHandler2;
#else
using Microsoft.Maui.Controls.Handlers.Items;
#endif

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.SwipeView)]
	public partial class SwipeViewTests : ControlsHandlerTestBase
	{
		void SetupBuilder()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler(typeof(VerticalStackLayout), typeof(LayoutHandler));
					handlers.AddHandler(typeof(Grid), typeof(LayoutHandler));
					handlers.AddHandler(typeof(Button), typeof(ButtonHandler));
					handlers.AddHandler(typeof(Label), typeof(LabelHandler));
					handlers.AddHandler<CollectionView, CollectionViewHandler>();
					handlers.AddHandler<SwipeView, SwipeViewHandler>();
					handlers.AddHandler<SwipeItem, SwipeItemMenuItemHandler>();
					handlers.AddHandler<SwipeItemView, SwipeItemViewHandler>();
				});
			});
		}

#if WINDOWS
		[Fact]
		public async Task RightRevealActionsAreOrderedFromTheOuterEdge()
		{
			SetupBuilder();
			var swipeView = new SwipeView
			{
				Content = new Label { Text = "Row" },
				LeftItems = new SwipeItems { new SwipeItem { Text = "Left first" }, new SwipeItem { Text = "Left second" } },
				RightItems = new SwipeItems { new SwipeItem { Text = "Favorite" }, new SwipeItem { Text = "Delete" } }
			};

			await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<SwipeViewHandler>(swipeView);
				Assert.Equal(new[] { "Left first", "Left second" }, handler.PlatformView.LeftItems.Select(item => item.Text));
				Assert.Equal(new[] { "Delete", "Favorite" }, handler.PlatformView.RightItems.Select(item => item.Text));
			});
		}
#endif

#if !WINDOWS
		[Fact(DisplayName = "SwipeView LogicalChildren Works Correctly")]
		public async Task SwipeViewLogicalChildren()
		{
			SetupBuilder();

			var content = new Grid
			{
				HeightRequest = 60,
				Background = new SolidPaint(Colors.White)
			};

			var swipeItem = new SwipeItem
			{
				BackgroundColor = Colors.Red,
			};

			var swipeItems = new SwipeItems
				{
					swipeItem
				};

			var swipeView = new SwipeView()
			{
				LeftItems = swipeItems,
				Content = content
			};

			await InvokeOnMainThreadAsync(async () =>
			{
				var swipeViewHandler = CreateHandler<SwipeViewHandler>(swipeView);
				await swipeViewHandler.PlatformView.AttachAndRun(async () =>
				{
					bool hasChildren = await HasChildren(swipeViewHandler);
					Assert.True(hasChildren);

					swipeView.Open(OpenSwipeItem.LeftItems, false);
#pragma warning disable CS0618 // Type or member is obsolete
					var logicalChildrenCount = swipeView.LogicalChildren.Count;
#pragma warning restore CS0618 // Type or member is obsolete

					// Verify SwipeView maintains Content and all four SwipeItems as logical children
					Assert.Equal(5, logicalChildrenCount);
				});
			});
		}

		[Fact("Items Do Not Leak")]
		public async Task ItemsDoNotLeak()
		{
			SetupBuilder();

			WeakReference viewReference = null;
			WeakReference platformViewReference = null;
			WeakReference handlerReference = null;

			await InvokeOnMainThreadAsync(async () =>
			{
				var item = new SwipeItem();
				var swipeView = new SwipeView()
				{
					LeftItems = { item },
					Content = new Grid(),
				};
				var handler = CreateHandler<SwipeViewHandler>(swipeView);
				await handler.PlatformView.AttachAndRun(() =>
				{
					swipeView.Open(OpenSwipeItem.LeftItems, false);
					viewReference = new WeakReference(item);
					handlerReference = new WeakReference(item.Handler);
					platformViewReference = new WeakReference(item.Handler.PlatformView);
				});
			});

			await AssertionExtensions.WaitForGC(viewReference, handlerReference, platformViewReference);
		}
#endif
	}
}
