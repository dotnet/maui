using System;
using System.ComponentModel;
using System.Reflection;
using System.Threading.Tasks;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{

	public class ToolbarTests : BaseTestFixture
	{
		[Fact]
		public void SolidBrushChangesNotifyToolbarHandler()
		{
			var brush = new SolidColorBrush(Colors.Red);
			var toolbar = new Toolbar(new ContentPage()) { BarBackground = brush };
			var handler = new BackgroundTrackingHandler();
			handler.SetVirtualView(toolbar);
			var updateCount = handler.UpdateCount;

			brush.Color = Colors.Blue;

			Assert.Equal(updateCount + 1, handler.UpdateCount);
			Assert.Equal(Colors.Blue, handler.LastColor);

			var replacement = new SolidColorBrush(Colors.Green);
			toolbar.BarBackground = replacement;
			updateCount = handler.UpdateCount;
			brush.Color = Colors.Purple;
			Assert.Equal(updateCount, handler.UpdateCount);

			replacement.Color = null;
			Assert.Equal(updateCount + 1, handler.UpdateCount);
			Assert.Null(handler.LastColor);
			replacement.Color = Colors.Yellow;
			Assert.Equal(updateCount + 2, handler.UpdateCount);
			Assert.Equal(Colors.Yellow, handler.LastColor);

			toolbar.BarBackground = null;
			updateCount = handler.UpdateCount;
			replacement.Color = Colors.Red;
			Assert.Equal(updateCount, handler.UpdateCount);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void EqualColorBrushReplacementDetachesTheOldInstance(bool replaceWithImmutableBrush)
		{
			var original = new SolidColorBrush(Colors.Red);
			Brush replacement = replaceWithImmutableBrush ? new ImmutableBrush(Colors.Red) : new SolidColorBrush(Colors.Red);
			var toolbar = new Toolbar(new ContentPage()) { BarBackground = original };
			var handler = new BackgroundTrackingHandler();
			handler.SetVirtualView(toolbar);

			toolbar.BarBackground = replacement;

			Assert.Same(replacement, toolbar.BarBackground);
			var updateCount = handler.UpdateCount;
			original.Color = Colors.Blue;
			Assert.Equal(updateCount, handler.UpdateCount);

			if (!replaceWithImmutableBrush)
			{
				((SolidColorBrush)replacement).Color = Colors.Green;
				Assert.Equal(updateCount + 1, handler.UpdateCount);
				Assert.Equal(Colors.Green, handler.LastColor);
			}
		}

		[Fact]
		public async Task SharedSolidBrushDoesNotRetainToolbar()
		{
			var brush = new SolidColorBrush(Colors.Red);
			var reference = CreateToolbarReference(brush);

			Assert.False(await reference.WaitForCollect());
			brush.Color = Colors.Blue;
			GC.KeepAlive(brush);
		}

		[Fact]
		public async Task SharedSolidBrushDropsCollectedToolbarSubscriptionWithoutBrushChanges()
		{
			var brush = new SolidColorBrush(Colors.Red);
			var liveToolbar = new Toolbar(new ContentPage()) { BarBackground = brush };
			var eventField = typeof(BindableObject).GetField(nameof(BindableObject.PropertyChanged), BindingFlags.Instance | BindingFlags.NonPublic);
			Assert.NotNull(eventField);
			var liveSubscription = Assert.IsType<PropertyChangedEventHandler>(eventField.GetValue(brush));
			var discardedToolbar = CreateToolbarReference(brush);

			await TestHelpers.Collect();

			Assert.False(discardedToolbar.IsAlive);
			Assert.Equal(liveSubscription, Assert.IsType<PropertyChangedEventHandler>(eventField.GetValue(brush)));
			GC.KeepAlive(liveToolbar);
		}

		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
		static WeakReference CreateToolbarReference(SolidColorBrush brush) =>
			new WeakReference(new Toolbar(new ContentPage()) { BarBackground = brush });

		[Fact]
		public void RemapsControlsBeforeAttachingNonElementHandler()
		{
			var toolbar = new RemapCountingToolbar(new ContentPage());
			var handler = new NonElementToolbarHandler(toolbar);

			toolbar.Handler = handler;
			handler.SetVirtualView(toolbar);

			Assert.Equal(1, handler.RemapCountWhenAttached);
		}

		sealed class RemapCountingToolbar : Toolbar
		{
			public RemapCountingToolbar(Maui.IElement parent) : base(parent)
			{
			}

			public int RemapForControlsCount { get; private set; }

			internal override void RemapForControls()
			{
				RemapForControlsCount++;
				base.RemapForControls();
			}
		}

		sealed class NonElementToolbarHandler : IElementHandler
		{
			readonly RemapCountingToolbar _toolbar;

			public NonElementToolbarHandler(RemapCountingToolbar toolbar) => _toolbar = toolbar;

			public int RemapCountWhenAttached { get; private set; }
			public object PlatformView => null;
			public IElement VirtualView { get; private set; }
			public IMauiContext MauiContext { get; private set; }

			public void SetMauiContext(IMauiContext mauiContext) => MauiContext = mauiContext;

			public void SetVirtualView(IElement view)
			{
				RemapCountWhenAttached = _toolbar.RemapForControlsCount;
				VirtualView = view;
			}

			public void UpdateValue(string property)
			{
			}

			public void Invoke(string command, object args = null)
			{
			}

			public void DisconnectHandler()
			{
			}
		}

		sealed class BackgroundTrackingHandler : ElementHandler<Toolbar, object>
		{
			static readonly IPropertyMapper<Toolbar, BackgroundTrackingHandler> BackgroundMapper =
				new PropertyMapper<Toolbar, BackgroundTrackingHandler>(ElementMapper)
				{
					[nameof(Toolbar.BarBackground)] = (handler, toolbar) =>
					{
						handler.UpdateCount++;
						handler.LastColor = (toolbar.BarBackground as SolidColorBrush)?.Color;
					},
					[nameof(IToolbar.BackButtonVisible)] = (handler, _) => handler.BackButtonUpdated?.Invoke(),
				};

			public BackgroundTrackingHandler() : base(BackgroundMapper)
			{
			}

			public int UpdateCount { get; private set; }
			public Color LastColor { get; private set; }
			public Action BackButtonUpdated { get; set; }

			protected override object CreatePlatformElement() => new object();
		}

		[Fact]
		public void ToolbarExistsForNavigationPage()
		{
			var window = new TestWindow();
			IToolbarElement toolbarElement = window;
			var startingPage = new NavigationPage(new ContentPage());
			window.Page = startingPage;
			Assert.NotNull(toolbarElement.Toolbar);
		}

		[Fact]
		public void ToolbarEmptyForContentPage()
		{
			Window window = new Window();
			IToolbarElement toolbarElement = window;
			var startingPage = new ContentPage();
			window.Page = startingPage;
			Assert.Null(toolbarElement.Toolbar);
		}

		[Fact]
		public void ToolbarClearsWhenNavigationPageRemoved()
		{
			var window = new Window();
			IToolbarElement toolbarElement = window;
			var startingPage = new NavigationPage(new ContentPage());
			window.Page = startingPage;
			window.Page = new ContentPage();
			Assert.Null(toolbarElement.Toolbar);
		}

		[Fact]
		public async Task TitleAndTitleViewAreMutuallyExclusive()
		{
			var window = new TestWindow();
			IToolbarElement toolbarElement = window;
			var contentPage = new ContentPage() { Title = "Test Title" };
			var navigationPage = new NavigationPage(contentPage);
			window.Page = navigationPage;

			var titleView = new VerticalStackLayout();
			var toolbar = (Toolbar)toolbarElement.Toolbar;
			Assert.Equal("Test Title", toolbar.Title);
			NavigationPage.SetTitleView(contentPage, titleView);
			Assert.Empty(toolbar.Title);
			Assert.Equal(titleView, toolbar.TitleView);
			NavigationPage.SetTitleView(contentPage, null);
			Assert.Equal("Test Title", toolbar.Title);
		}

		[Fact]
		public void ToolbarTitle_UsesTabbedPageTitleWhenSet()
		{
			var window = new TestWindow();
			IToolbarElement toolbarElement = window;
			var tabbedPage = new TabbedPage
			{
				Title = "Test Title",
				Children = { new ContentPage { Title = "Child Test Title" } },
			};
			window.Page = new NavigationPage(tabbedPage);

			var toolbar = (Toolbar)toolbarElement.Toolbar;
			Assert.Equal(tabbedPage.Title, toolbar.Title);
		}

		[Fact]
		public async Task InitialNavigationWaitStaysPendingDuringToolbarUpdate()
		{
			var startingPage = new TestNavigationPage(true, new ContentPage(), setHandler: false);
			IToolbarElement window = new TestWindow(startingPage);
			var toolbar = (Toolbar)window.Toolbar;
			var waitWasPending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
			var toolbarHandler = new BackgroundTrackingHandler();
			toolbar.Handler = toolbarHandler;
			toolbarHandler.SetVirtualView(toolbar);
			toolbarHandler.BackButtonUpdated = () =>
				waitWasPending.TrySetResult(!startingPage.NavigatingTask.IsCompleted);

			((IView)startingPage).Handler = new TestNavigationHandler();

			Assert.True(await waitWasPending.Task.WaitAsync(TimeSpan.FromSeconds(5)));
			await startingPage.NavigatingTask.WaitAsync(TimeSpan.FromSeconds(5));
			GC.KeepAlive(window);
		}

		[Fact]
		public async Task InsertPageBeforeRootPageShowsBackButton()
		{
			var window = new TestWindow();
			IToolbarElement toolbarElement = window;
			var startingPage = new TestNavigationPage(true, new ContentPage());
			window.Page = startingPage;
			await startingPage.NavigatingTask;
			var previousNavigation = startingPage.NavigatingTask;
			startingPage.Navigation.InsertPageBefore(new ContentPage(), startingPage.RootPage);
			await WaitForNewNavigationAsync(startingPage, previousNavigation);
			Assert.True(toolbarElement.Toolbar.BackButtonVisible);
		}

		[Fact]
		public async Task RemoveRootPageHidesBackButton()
		{
			var window = new TestWindow();
			IToolbarElement toolbarElement = window;
			var startingPage = new TestNavigationPage(true, new ContentPage());
			window.Page = startingPage;
			// The test handler completes the initial navigation on a thread-pool thread; wait for it so its
			// stack sync can't drop the page pushed below.
			await startingPage.NavigatingTask;
			await startingPage.Navigation.PushAsync(new ContentPage());
			var previousNavigation = startingPage.NavigatingTask;
			startingPage.Navigation.RemovePage(startingPage.RootPage);
			await WaitForNewNavigationAsync(startingPage, previousNavigation);
			Assert.False(toolbarElement.Toolbar.BackButtonVisible);
		}

		// InsertPageBefore and RemovePage are fire-and-forget; they send a new request to the handler
		// synchronously. Wait for that request (not an earlier one) to finish, which happens after
		// NavigationFinished syncs the stack and updates the toolbar.
		static async Task WaitForNewNavigationAsync(TestNavigationPage navigationPage, Task previousNavigation)
		{
			var navigation = navigationPage.NavigatingTask;
			// The handler completes requests on a timer, so the new request may already be done here;
			// only its identity proves that an earlier, completed request isn't being awaited.
			Assert.NotSame(previousNavigation, navigation);
			await navigation.WaitAsync(TimeSpan.FromSeconds(5));
		}

		[Fact]
		public void BackButtonNotVisibleForInitialPage()
		{
			var window = new TestWindow();
			IToolbarElement toolbarElement = window;
			var startingPage = new NavigationPage(new ContentPage());
			window.Page = startingPage;
			Assert.False(toolbarElement.Toolbar.BackButtonVisible);
		}


		[Fact]
		public void NestedNavigation_AppliesFromMostInnerNavigationPage()
		{
			var window = new TestWindow();
			IToolbarElement toolbarElement = window;
			var visibleInnerNavigationPage = new NavigationPage(new ContentPage()) { Title = "visibleInnerNavigationPage" };
			var nonVisibleNavigationPage = new NavigationPage(new ContentPage()) { Title = "nonVisibleNavigationPage" };
			var tabbedPage = new TabbedPage()
			{
				Children =
				{
					visibleInnerNavigationPage,
					nonVisibleNavigationPage
				}
			};

			var outerNavigationPage = new NavigationPage(tabbedPage) { Title = "outerNavigationPage" };
			window.Page = outerNavigationPage;

			var toolbar = (Toolbar)toolbarElement.Toolbar;

			NavigationPage.SetHasNavigationBar(tabbedPage, false);
			NavigationPage.SetHasNavigationBar(nonVisibleNavigationPage.CurrentPage, false);

			Assert.True(toolbar.IsVisible);

			NavigationPage.SetHasNavigationBar(visibleInnerNavigationPage.CurrentPage, false);

			Assert.False(toolbar.IsVisible);

			NavigationPage.SetHasNavigationBar(visibleInnerNavigationPage.CurrentPage, true);

			Assert.True(toolbar.IsVisible);
		}

		[Fact]
		public void NestedNavigation_ChangingToTabWithNoNavigationPage()
		{
			var window = new TestWindow();
			IToolbarElement toolbarElement = window;
			var innerNavigationPage =
				new NavigationPage(new ContentPage() { Content = new Label() }) { Title = "innerNavigationPage" };

			var contentPage = new ContentPage() { Title = "contentPage" };
			var tabbedPage = new TabbedPage()
			{
				Children =
				{
					innerNavigationPage,
					contentPage
				}
			};

			var outerNavigationPage = new NavigationPage(tabbedPage) { Title = "outerNavigationPage" };
			window.Page = outerNavigationPage;

			var toolbar = (Toolbar)toolbarElement.Toolbar;
			Assert.True(toolbar.IsVisible);

			tabbedPage.CurrentPage = contentPage;

			Assert.True(toolbar.IsVisible);

			// Validate that changes to non visible navigation page don't propagate to titlebar
			NavigationPage.SetHasNavigationBar(innerNavigationPage.CurrentPage, false);
			Assert.True(toolbar.IsVisible);

			NavigationPage.SetHasNavigationBar(contentPage, false);
			Assert.False(toolbar.IsVisible);
		}

		[Fact]
		public void NestedNavigation_NestedNavigationPage()
		{
			var window = new TestWindow();
			IToolbarElement toolbarElement = window;
			var innerNavigationPage =
				new NavigationPage(new ContentPage() { Content = new Label() }) { Title = "innerNavigationPage" };

			var contentPage = new ContentPage() { Title = "contentPage" };
			var tabbedPage = new TabbedPage()
			{
				Children =
				{
					innerNavigationPage,
					contentPage
				}
			};

			var outerNavigationPage = new NavigationPage(tabbedPage) { Title = "outerNavigationPage" };
			window.Page = outerNavigationPage;

			var toolbar = (Toolbar)toolbarElement.Toolbar;
			Assert.True(toolbar.IsVisible);

			tabbedPage.CurrentPage = contentPage;

			Assert.True(toolbar.IsVisible);

			// Validate that changes to non visible navigation page don't propagate to titlebar
			NavigationPage.SetHasNavigationBar(innerNavigationPage.CurrentPage, false);
			Assert.True(toolbar.IsVisible);

			NavigationPage.SetHasNavigationBar(contentPage, false);
			Assert.False(toolbar.IsVisible);
		}

		[Fact]
		public async Task NestedNavigation_BackButtonVisibleIfAnyoneHasPages()
		{
			var window = new TestWindow();
			IToolbarElement toolbarElement = window;
			var innerNavigationPage =
				new NavigationPage(new ContentPage() { Content = new Label() }) { Title = "innerNavigationPage" };

			var contentPage = new ContentPage() { Title = "contentPage" };
			var tabbedPage = new TabbedPage()
			{
				Children =
				{
					contentPage,
					innerNavigationPage,
				}
			};

			var outerNavigationPage = new NavigationPage(new ContentPage()) { Title = "outerNavigationPage" };
			window.Page = outerNavigationPage;
			var toolbar = (Toolbar)toolbarElement.Toolbar;

			// push Tabbed Page on to the stack of the out nagivation page
			await outerNavigationPage.PushAsync(tabbedPage);
			Assert.True(toolbar.BackButtonVisible);

			tabbedPage.CurrentPage = innerNavigationPage;

			// even though the inner navigation page has no stack the outer one does
			// so we want to still display the navigation page
			Assert.True(toolbar.BackButtonVisible);

			await outerNavigationPage.PopAsync();
			Assert.False(toolbar.BackButtonVisible);
		}

		[Fact]
		public async Task ToolbarDoesntSetOnWindowWhenSwappingBackToSameFlyoutPage()
		{
			var window = new TestWindow();
			var navPage = new NavigationPage(new ContentPage()) { Title = "Detail" };
			var flyoutPage = new FlyoutPage()
			{
				Detail = navPage,
				Flyout = new ContentPage() { Title = "Flyout" }
			};

			IToolbarElement windowToolbarElement = window;

			window.Page = flyoutPage;
			window.Page = new ContentPage();
			window.Page = flyoutPage;

			Assert.Null(windowToolbarElement.Toolbar);
			Assert.NotNull((flyoutPage as IToolbarElement).Toolbar);
		}

		[Fact]
		public async Task ToolbarSetsToCorrectPageWithModal()
		{
			var window = new TestWindow();
			IToolbarElement toolbarElement = window;
			var startingPage = new TestNavigationPage(true, new ContentPage());
			window.Page = startingPage;

			await startingPage.NavigatingTask;

			var rootPageToolbar = toolbarElement.Toolbar;

			var modalPage = new TestNavigationPage(true, new ContentPage());
			await startingPage.Navigation.PushModalAsync(modalPage);

			Assert.Equal(rootPageToolbar, toolbarElement.Toolbar);

			var modalPageToolBar = (modalPage as IToolbarElement).Toolbar;

			Assert.NotNull(modalPageToolBar);
			Assert.NotEqual(modalPageToolBar, rootPageToolbar);

		}

		[Fact]
		public async Task ToolbarRecreatedWhenNavigationPageInsideModalPageIsReplaced()
		{
			var window = new TestWindow();
			var startingPage = new TestNavigationPage(true, new ContentPage());
			window.Page = startingPage;
			await startingPage.NavigatingTask;

			var tabbedPage = new TabbedPage
			{
				Children = { new NavigationPage(new ContentPage()) }
			};

			await startingPage.Navigation.PushModalAsync(tabbedPage);

			IToolbarElement modalToolbarElement = tabbedPage;
			var originalToolbar = modalToolbarElement.Toolbar;
			Assert.IsType<NavigationPageToolbar>(originalToolbar);

			tabbedPage.Children.RemoveAt(0);
			tabbedPage.Children.Add(new NavigationPage(new ContentPage()));

			// Replacing the NavigationPage should recreate the modal root's toolbar,
			// not leave the disconnected one from the removed NavigationPage behind
			var replacementToolbar = modalToolbarElement.Toolbar;
			Assert.IsType<NavigationPageToolbar>(replacementToolbar);
			Assert.NotSame(originalToolbar, replacementToolbar);
		}

		[Fact]
		public async Task DetachingNavigationPageLeavesReplacedModalRootToolbarAlone()
		{
			var window = new TestWindow();
			var startingPage = new TestNavigationPage(true, new ContentPage());
			window.Page = startingPage;
			await startingPage.NavigatingTask;

			var tabbedPage = new TabbedPage
			{
				Children = { new NavigationPage(new ContentPage()) }
			};

			await startingPage.Navigation.PushModalAsync(tabbedPage);

			// The modal root no longer holds the NavigationPage-created toolbar
			var replacement = new Toolbar(tabbedPage);
			tabbedPage.Toolbar = replacement;

			// Detaching the owner must not tear down a toolbar it no longer owns
			tabbedPage.Children.RemoveAt(0);

			Assert.Same(replacement, ((IToolbarElement)tabbedPage).Toolbar);
		}

		[Fact]
		public void NavigationPageSetBackButtonAccessibilityLabel()
		{
			var page = new ContentPage();
			NavigationPage.SetBackButtonAccessibilityLabel(page, "Go Back");
			Assert.Equal("Go Back", NavigationPage.GetBackButtonAccessibilityLabel(page));
		}

		[Fact]
		public void NavigationPageBackButtonAccessibilityLabelDefaultIsNull()
		{
			var page = new ContentPage();
			Assert.Null(NavigationPage.GetBackButtonAccessibilityLabel(page));
		}

		[Fact]
		public async Task NavigationPageBackButtonAccessibilityLabelPropagatesToToolbar()
		{
			var window = new TestWindow();
			IToolbarElement toolbarElement = window;
			var navPage = new NavigationPage(new ContentPage());
			window.Page = navPage;

			var page = new ContentPage();
			NavigationPage.SetBackButtonAccessibilityLabel(page, "Return");
			await navPage.PushAsync(page);

			var toolbar = (Toolbar)toolbarElement.Toolbar;
			Assert.Equal("Return", toolbar.BackButtonAccessibilityLabel);
		}
	}
}