using System;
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
#if WINDOWS
using WSwipeItems = Microsoft.UI.Xaml.Controls.SwipeItems;
#endif

namespace Microsoft.Maui.DeviceTests
{
#if WINDOWS
	[CollectionDefinition(nameof(SwipeViewTests), DisableParallelization = true)]
	public sealed class SwipeViewTestsCollection
	{
	}

	[Collection(nameof(SwipeViewTests))]
#endif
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

			await CreateHandlerAndAddToWindow<SwipeViewHandler>(swipeView, handler =>
			{
				AssertSwipeItemTexts(handler.PlatformView.LeftItems, "Left first", "Left second");
				AssertSwipeItemTexts(handler.PlatformView.RightItems, "Delete", "Favorite");
			});
		}

		[Fact]
		public async Task RightRevealActionsKeepDeclarationOrderWithLegacySwitch()
		{
			SetupBuilder();
			const string switchName = SwipeViewHandler.UseLegacyRightSwipeRevealOrderSwitch;
			AppContext.TryGetSwitch(switchName, out var originalValue);

			try
			{
				AppContext.SetSwitch(switchName, true);
				var swipeView = new SwipeView
				{
					Content = new Label { Text = "Row" },
					RightItems = new SwipeItems { new SwipeItem { Text = "Favorite" }, new SwipeItem { Text = "Delete" } }
				};

				await CreateHandlerAndAddToWindow<SwipeViewHandler>(swipeView, handler =>
				{
					AssertSwipeItemTexts(handler.PlatformView.RightItems, "Favorite", "Delete");
				});
			}
			finally
			{
				AppContext.SetSwitch(switchName, originalValue);
			}
		}

		[Fact]
		public async Task RightExecuteActionsUseOnlyTheFirstDeclaredAction()
		{
			SetupBuilder();
			var rightItems = new SwipeItems
			{
				new SwipeItem { Text = "Favorite" },
				new SwipeItem { Text = "Delete" }
			};
			rightItems.Mode = SwipeMode.Execute;

			var swipeView = new SwipeView
			{
				Content = new Label { Text = "Row" },
				RightItems = rightItems
			};

			await CreateHandlerAndAddToWindow<SwipeViewHandler>(swipeView, handler =>
			{
				AssertSwipeItemTexts(handler.PlatformView.RightItems, "Favorite");
			});
		}

		static void AssertSwipeItemTexts(WSwipeItems swipeItems, params string[] expectedTexts)
		{
			// WinUI SwipeItems supports indexing, but its iterator throws NotImplementedException.
			Assert.Equal(expectedTexts.Length, swipeItems.Count);
			for (var index = 0; index < expectedTexts.Length; index++)
				Assert.Equal(expectedTexts[index], swipeItems[index].Text);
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
