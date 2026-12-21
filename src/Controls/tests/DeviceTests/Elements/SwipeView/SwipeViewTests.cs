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

namespace Microsoft.Maui.DeviceTests
{
#if WINDOWS || ANDROID
	[CollectionDefinition(nameof(SwipeViewTests), DisableParallelization = true)]
	public class SwipeViewTestsCollection { }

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

#if ANDROID
		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task ReplacingMountedButtonContentHonorsCleanupSwitch(bool cleanupEnabled)
		{
			SetupBuilder();
			var outgoing = new Button { Text = "Outgoing" };
			var replacement = new Button { Text = "Replacement" };
			var swipeView = new SwipeView { Content = outgoing };

			await AttachAndRun<SwipeViewHandler>(swipeView, async _ =>
			{
				await AssertHelpers.AssertEventually(() => outgoing.IsLoaded);
				var outgoingHandler = Assert.IsAssignableFrom<ButtonHandler>(outgoing.Handler);
				var nativeButton = outgoingHandler.PlatformView;

				var switchName = TemplateUtilities.DisconnectRemovedViewsSwitch;
				AppContext.TryGetSwitch(switchName, out var previous);
				try
				{
					AppContext.SetSwitch(switchName, cleanupEnabled);
					swipeView.Content = replacement;
				}
				finally
				{
					AppContext.SetSwitch(switchName, previous);
				}

				Assert.Equal(!cleanupEnabled, nativeButton.IsDisposed());
				if (cleanupEnabled)
					await AssertHelpers.AssertEventually(() => outgoing.Handler is null);
				else
					Assert.Same(outgoingHandler, outgoing.Handler);

				await AssertHelpers.AssertEventually(() => replacement.IsLoaded);
			});
		}
#endif

#if WINDOWS
		[Fact]
		public async Task ClearingMountedTemplateWithoutContentDisconnectsTemplate()
		{
			SetupBuilder();
			var root = new Label { Text = "Swipe template content" };
			var swipeView = new SwipeView { ControlTemplate = new ControlTemplate(() => root) };
			var layout = new Grid { Children = { swipeView } };

			await AttachAndRun<LayoutHandler>(layout, async _ =>
			{
				await AssertHelpers.AssertEventually(() => root.IsLoaded);
				var handler = Assert.IsType<SwipeViewHandler>(swipeView.Handler);
				Assert.NotNull(root.Handler);
				Assert.Same(root.Handler.PlatformView, handler.PlatformView.Content);

				var switchName = TemplateUtilities.DisconnectRemovedViewsSwitch;
				AppContext.TryGetSwitch(switchName, out var previous);
				try
				{
					AppContext.SetSwitch(switchName, true);
					swipeView.ControlTemplate = null;
				}
				finally
				{
					AppContext.SetSwitch(switchName, previous);
				}

				Assert.Null(handler.PlatformView.Content);
				await AssertHelpers.AssertEventually(() => root.Handler is null);
			});
		}
#else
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