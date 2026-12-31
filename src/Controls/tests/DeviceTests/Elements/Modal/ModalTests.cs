using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

#if ANDROID || IOS || MACCATALYST
using ShellHandler = Microsoft.Maui.Controls.Handlers.Compatibility.ShellRenderer;
#endif

#if IOS || MACCATALYST
using TabbedViewHandler = Microsoft.Maui.Controls.Handlers.Compatibility.TabbedRenderer;
using FlyoutViewHandler = Microsoft.Maui.Controls.Handlers.Compatibility.PhoneFlyoutPageRenderer;
using NavigationCompatRenderer = Microsoft.Maui.Controls.Handlers.Compatibility.NavigationRenderer;
#endif

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.Modal)]
#if ANDROID || IOS || MACCATALYST
	[Collection(ControlsHandlerTestBase.RunInNewWindowCollection)]
#endif
	[Trait(RendererHandlerVariant.TraitName, RendererHandlerVariant.AndroidShellRenderer)] // See RendererHandlerVariant.cs
#if IOS || MACCATALYST
	[Trait(RendererHandlerVariant.NavigationViewVariantTraitName, RendererHandlerVariant.NavigationRenderer)] // See RendererHandlerVariant.cs
	// This base class exercises PhoneFlyoutPageRenderer on iOS/MacCatalyst; the
	// ModalTests_FlyoutViewHandler subclass overrides registration to exercise FlyoutViewHandler
	// instead, so every test below runs against both variants.
	[Trait(RendererHandlerVariant.FlyoutViewVariantTraitName, RendererHandlerVariant.PhoneFlyoutPageRenderer)] // See RendererHandlerVariant.cs
#endif
	// This base class exercises TabbedRenderer on iOS/MacCatalyst; the
	// ModalTests_TabbedViewHandler subclass overrides registration to exercise TabbedViewHandler
	// instead, so every test below runs against both variants.
	[Trait(RendererHandlerVariant.TabbedViewVariantTraitName, RendererHandlerVariant.TabbedRenderer)] // See RendererHandlerVariant.cs
	public partial class ModalTests : ControlsHandlerTestBase
	{
		protected virtual void SetupBuilder()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					RegisterNavigationPageHandler(handlers);
					RegisterFlyoutPageHandler(handlers);
					RegisterTabbedPageHandler(handlers);
					handlers.AddHandler<Window, WindowHandlerStub>();
					handlers.AddHandler<Entry, EntryHandler>();
					SetupShellHandlers(handlers);
				});
			});
		}

		// Extracted so an iOS/MacCatalyst-only subclass can swap in NavigationViewHandler,
		// letting every ModalTests test run against both the NavigationPage renderer and
		// handler. See ModalNavigationHandlerTests.iOS.cs and RendererHandlerVariant.cs.
		protected virtual void RegisterNavigationPageHandler(IMauiHandlersCollection handlers)
		{
#if IOS || MACCATALYST
			handlers.AddHandler(typeof(NavigationPage), typeof(NavigationCompatRenderer));
#else
			handlers.AddHandler(typeof(NavigationPage), typeof(NavigationViewHandler));
#endif
		}

		// The base class exercises PhoneFlyoutPageRenderer on iOS/MacCatalyst;
		// ModalTests_FlyoutViewHandler overrides this to exercise FlyoutViewHandler instead.
		protected virtual void RegisterFlyoutPageHandler(IMauiHandlersCollection handlers)
		{
#if IOS || MACCATALYST
			handlers.AddHandler(typeof(FlyoutPage), typeof(Microsoft.Maui.Controls.Handlers.Compatibility.PhoneFlyoutPageRenderer));
#else
			handlers.AddHandler(typeof(FlyoutPage), typeof(FlyoutViewHandler));
#endif
		}

		// The base class exercises TabbedRenderer on iOS/MacCatalyst; ModalTests_TabbedViewHandler
		// overrides this to exercise TabbedViewHandler instead.
		protected virtual void RegisterTabbedPageHandler(IMauiHandlersCollection handlers)
		{
#if ANDROID || WINDOWS
			handlers.AddHandler(typeof(TabbedPage), typeof(TabbedViewHandler));
#else
			handlers.AddHandler(typeof(TabbedPage), typeof(Microsoft.Maui.Controls.Handlers.Compatibility.TabbedRenderer));
#endif
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task AppearingAndDisappearingFireOnWindowAndModal(bool useShell)
		{
			SetupBuilder();
			var windowPage = new ContentPage()
			{
				Content = new Label() { Text = "AppearingAndDisappearingFireOnWindowAndModal.Window" }
			};

			var modalPage = new ContentPage()
			{
				Content = new Label() { Text = "AppearingAndDisappearingFireOnWindowAndModal.Modal" }
			};

			Window window;

			if (useShell)
				window = new Window(new Shell() { CurrentItem = windowPage });
			else
				window = new Window(windowPage);

			int modalAppearing = 0;
			int modalDisappearing = 0;
			int windowAppearing = 0;
			int windowDisappearing = 0;

			modalPage.Appearing += (_, _) => modalAppearing++;
			modalPage.Disappearing += (_, _) => modalDisappearing++;

			windowPage.Appearing += (_, _) => windowAppearing++;
			windowPage.Disappearing += (_, _) => windowDisappearing++;

			await CreateHandlerAndAddToWindow<IWindowHandler>(window,
				async (_) =>
				{
					await windowPage.Navigation.PushModalAsync(modalPage);
					await OnLoadedAsync(modalPage.Content);
					await windowPage.Navigation.PopModalAsync();
				});

			Assert.Equal(1, modalAppearing);
			Assert.Equal(1, modalDisappearing);
			Assert.Equal(2, windowAppearing);
			Assert.Equal(2, windowDisappearing);
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task PushModalFromDisappearingOfPoppedModal(bool useShell, bool animated)
		{
			SetupBuilder();
			var root = new ContentPage();
			var first = new ContentPage { Content = new Label { Text = "First modal" } };
			var second = new ContentPage { Content = new Label { Text = "Second modal" } };
			var window = new Window(useShell ? new Shell { CurrentItem = root } : new NavigationPage(root));
			Task push = null;
			int secondDisappearing = 0;
			var events = new List<(string, Page)>();
			first.Disappearing += (_, _) => push = root.Navigation.PushModalAsync(second, animated);
			second.Disappearing += (_, _) => secondDisappearing++;
			window.ModalPushed += (_, e) => events.Add(("Pushed", e.Modal));
			window.ModalPopped += (_, e) => events.Add(("Popped", e.Modal));

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async _ =>
			{
				await root.Navigation.PushModalAsync(first, animated);
				await OnLoadedAsync(first);
				await first.Navigation.PopModalAsync(animated);

				Assert.NotNull(push);
				await push.WaitAsync(TimeSpan.FromSeconds(10));
				await OnUnloadedAsync(first);
				await OnLoadedAsync(second);
				Assert.Same(second, Assert.Single(window.Navigation.ModalStack));
				Assert.True(second.IsLoaded);
				Assert.Equal(0, secondDisappearing);
				Assert.Equal(new (string, Page)[] { ("Pushed", first), ("Popped", first), ("Pushed", second) }, events);

				await root.Navigation.PopModalAsync(false);
			});
		}

		[Theory]
		// Currently broken on Shell
		// Shane will fix on a separate PR
		//[InlineData(true)]
		[InlineData(false)]
		public async Task AppearingAndDisappearingFireOnMultipleModals(bool useShell)
		{
			SetupBuilder();
			var windowPage = new ContentPage()
			{
				Content = new Label() { Text = "AppearingAndDisappearingFireOnWindowAndModal.Window" }
			};

			var modalPage1 = new ContentPage()
			{
				Content = new Label() { Text = "AppearingAndDisappearingFireOnWindowAndModal.Modal1" }
			};

			var modalPage2 = new ContentPage()
			{
				Content = new Label() { Text = "AppearingAndDisappearingFireOnWindowAndModal.Modal2" }
			};

			Window window;

			if (useShell)
				window = new Window(new Shell() { CurrentItem = windowPage });
			else
				window = new Window(windowPage);

			int modal1Appearing = 0;
			int modal1Disappearing = 0;
			int modal2Appearing = 0;
			int modal2Disappearing = 0;
			int windowAppearing = 0;
			int windowDisappearing = 0;

			modalPage1.Appearing += (_, _) => modal1Appearing++;
			modalPage1.Disappearing += (_, _) => modal1Disappearing++;

			modalPage2.Appearing += (_, _) => modal2Appearing++;
			modalPage2.Disappearing += (_, _) => modal2Disappearing++;

			windowPage.Appearing += (_, _) => windowAppearing++;
			windowPage.Disappearing += (_, _) => windowDisappearing++;

			await CreateHandlerAndAddToWindow<IWindowHandler>(window,
				async (_) =>
				{
					await windowPage.Navigation.PushModalAsync(modalPage1);
					await windowPage.Navigation.PushModalAsync(modalPage2);
					await windowPage.Navigation.PopModalAsync();
					await windowPage.Navigation.PopModalAsync();
				});

			Assert.Equal(2, modal1Appearing);
			Assert.Equal(2, modal1Disappearing);

			Assert.Equal(1, modal2Appearing);
			Assert.Equal(1, modal2Disappearing);

			Assert.Equal(2, windowAppearing);
			Assert.Equal(2, windowDisappearing);
		}

		[Fact(
#if WINDOWS
		Skip = "Fails on Windows"
#endif
		)]
		public async Task PushingNavigationPageModallyWithShellShowsToolbarCorrectly()
		{
			SetupBuilder();
			var windowPage = new LifeCycleTrackingPage()
			{
				Title = "Window Page Title"
			};

			var modalPage = new NavigationPage(new LifeCycleTrackingPage()
			{
				Content = new Label() { Text = "Modal page with navigation" }
			})
			{ Title = "modal page" };

			Window window = new Window(new Shell() { CurrentItem = windowPage })
			{
				Title = "PushingNavigationPageModallyWithShellShowsToolbarCorrectly Window Title"
			};

			await CreateHandlerAndAddToWindow<IWindowHandler>(window,
				async (_) =>
				{
					var secondPage = new ContentPage() { Title = "Second Page on PushingNavigationPageModallyWithShellShowsToolbarCorrectly" };
					await windowPage.Navigation.PushAsync(secondPage);
					await windowPage.Navigation.PushModalAsync(modalPage);

					// Navigation Bar is visible
					await AssertEventually(() => IsNavigationBarVisible(modalPage.Handler));
					Assert.False(IsBackButtonVisible(modalPage.Handler));

					// Verify that new navigation bar can gain a back button
					var secondModalPage = new ContentPage();
					await modalPage.Navigation.PushAsync(secondModalPage);
					await AssertEventually(() => IsBackButtonVisible(secondModalPage.Handler));
					await secondModalPage.Navigation.PopAsync();

					// Remove the modal page and validate the root window pages toolbar is still setup correctly
					await modalPage.Navigation.PopModalAsync();

					await AssertEventually(() => IsNavigationBarVisible(secondPage.Handler));
					await AssertEventually(() => IsBackButtonVisible(secondPage.Handler));
				});
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task LifeCycleEventsFireOnModalPagesPushedBeforeWindowHasLoaded(bool useShell)
		{
			SetupBuilder();
			var windowPage = new LifeCycleTrackingPage();
			var modalPage = new LifeCycleTrackingPage()
			{
				Content = new Label()
			};

			Window window;

			if (useShell)
				window = new Window(new Shell() { CurrentItem = windowPage });
			else
				window = new Window(windowPage);

			await windowPage.Navigation.PushModalAsync(modalPage);

			await CreateHandlerAndAddToWindow<IWindowHandler>(window,
				async (_) =>
				{
					await OnNavigatedToAsync(modalPage);
					await OnLoadedAsync(modalPage.Content);

					Assert.Equal(0, windowPage.AppearingCount);

					Assert.Equal(1, modalPage.AppearingCount);
					Assert.Equal(1, modalPage.OnNavigatedToCount);
				});
		}

		[Theory(
#if WINDOWS
		Skip = "Fails on Windows"
#endif
		)]
		[InlineData(true)]
		[InlineData(false)]
		public async Task PushModalFromAppearing(bool useShell)
		{
			// Renderer-only: pushing two nested modals back-to-back from Appearing
			// hangs under NavigationViewHandler for useShell:false. Register
			// NavigationRenderer directly (not via SetupBuilder) so this stays
			// Renderer-only even when inherited by ModalNavigationHandlerTests.
			// See Handler_PushModalFromAppearing_DoesNotCrash and
			// Handler_PushModalFromNavigatedTo for the Handler-equivalent tests.
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
#if IOS || MACCATALYST
					handlers.AddHandler(typeof(NavigationPage), typeof(NavigationCompatRenderer));
#else
					handlers.AddHandler(typeof(NavigationPage), typeof(NavigationViewHandler));
#endif
					handlers.AddHandler(typeof(FlyoutPage), typeof(FlyoutViewHandler));
					handlers.AddHandler(typeof(TabbedPage), typeof(TabbedViewHandler));
					handlers.AddHandler<Window, WindowHandlerStub>();
					handlers.AddHandler<Entry, EntryHandler>();
					SetupShellHandlers(handlers);
				});
			});
			var windowPage = new ContentPage()
			{
				Content = new Label()
				{
					Text = "Root Page"
				}
			};

			var modalPage = new ContentPage()
			{
				Content = new Label()
				{
					Text = "last modal page"
				}
			};

			Window window;

			if (useShell)
			{
				window = new Window(new Shell() { CurrentItem = windowPage });
			}
			else
			{
#if IOS || MACCATALYST
				// Use setForMaui:false to force the old event-based navigation path.
				// NavigationRenderer doesn't implement RequestNavigation,
				// causing PushAsync to hang.
				window = new Window(new NavigationPage(false, windowPage));
#else
				window = new Window(new NavigationPage(windowPage));
#endif
			}

			bool appearingFired = false;
			await CreateHandlerAndAddToWindow<IWindowHandler>(window,
				async (handler) =>
				{
					ContentPage contentPage = new ContentPage()
					{
						Content = new Label()
						{
							Text = "Second Page"
						}
					};

					contentPage.Appearing += async (_, _) =>
					{
						if (appearingFired)
							return;

						appearingFired = true;

						await windowPage.Navigation.PushModalAsync(new ContentPage()
						{
							Content = new Label()
							{
								Text = "First modal page"
							}
						});

						await windowPage.Navigation.PushModalAsync(modalPage);
					};

					await window.Page.Navigation.PushAsync(contentPage);
					await OnLoadedAsync(modalPage);
					await window.Navigation.PopModalAsync();
					await window.Navigation.PopModalAsync();
					await OnUnloadedAsync(modalPage);
					await OnLoadedAsync(contentPage);
				});

			Assert.True(appearingFired);
		}

		// NavigationView Handler test: Handler fires Appearing before UIKit push
		// (SendHandlerUpdateAsync ordering), so PushModalAsync from Appearing conflicts
		// with the push animation. The correct handler pattern is to use NavigatedTo,
		// which fires after NavigationFinished (push complete).
#if IOS || MACCATALYST
		[Fact]
		public async Task Handler_PushModalFromNavigatedTo()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler(typeof(NavigationPage), typeof(Microsoft.Maui.Handlers.NavigationViewHandler));
					RegisterFlyoutPageHandler(handlers);
					RegisterTabbedPageHandler(handlers);
					handlers.AddHandler<Window, WindowHandlerStub>();
					handlers.AddHandler<Entry, EntryHandler>();
					SetupShellHandlers(handlers);
				});
			});
			var windowPage = new ContentPage()
			{
				Content = new Label()
				{
					Text = "Root Page"
				}
			};

			var modalPage = new ContentPage()
			{
				Content = new Label()
				{
					Text = "last modal page"
				}
			};

			Window window = new Window(new NavigationPage(windowPage));

			bool navigatedToFired = false;
			await CreateHandlerAndAddToWindow<IWindowHandler>(window,
				async (handler) =>
				{
					ContentPage contentPage = new ContentPage()
					{
						Content = new Label()
						{
							Text = "Second Page"
						}
					};

					contentPage.NavigatedTo += async (_, _) =>
					{
						if (navigatedToFired)
							return;

						navigatedToFired = true;

						await windowPage.Navigation.PushModalAsync(new ContentPage()
						{
							Content = new Label()
							{
								Text = "First modal page"
							}
						});

						await windowPage.Navigation.PushModalAsync(modalPage);
					};

					await window.Page.Navigation.PushAsync(contentPage);
					await OnLoadedAsync(modalPage);
					await window.Navigation.PopModalAsync();
					await window.Navigation.PopModalAsync();
					await OnUnloadedAsync(modalPage);
					await OnLoadedAsync(contentPage);
				});

			Assert.True(navigatedToFired);
		}

		[Fact]
		public async Task Handler_PushModalFromAppearing_DoesNotCrash()
		{
			// Handler-only: always exercises NavigationViewHandler, bypassing
			// SetupBuilder/RegisterNavigationPageHandler so the subclass's default (Renderer or
			// Handler) can't affect it. See PushModalFromAppearing above for the Renderer-only
			// equivalent.
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					handlers.AddHandler(typeof(NavigationPage), typeof(NavigationViewHandler));
					handlers.AddHandler(typeof(FlyoutPage), typeof(FlyoutViewHandler));
					handlers.AddHandler(typeof(TabbedPage), typeof(TabbedViewHandler));
					handlers.AddHandler<Window, WindowHandlerStub>();
					handlers.AddHandler<Entry, EntryHandler>();
					SetupShellHandlers(handlers);
				});
			});

			var modalPage = new ContentPage()
			{
				Content = new Label() { Text = "Modal from Appearing" }
			};

			var windowPage = new ContentPage()
			{
				Content = new Label() { Text = "Root Page" }
			};

			bool appearingFired = false;
			windowPage.Appearing += (_, _) =>
			{
				if (appearingFired)
					return;

				appearingFired = true;

				// Fire-and-forget — under the handler, Appearing fires early.
				// This verifies PushModalAsync from Appearing doesn't crash the app.
				_ = windowPage.Navigation.PushModalAsync(modalPage);
			};

			Window window = new Window(new NavigationPage(windowPage));

			await CreateHandlerAndAddToWindow<IWindowHandler>(window,
				async (handler) =>
				{
					await OnLoadedAsync(modalPage);

					// If we got here, the modal was pushed successfully — no crash.
					await window.Navigation.PopModalAsync();
				});

			Assert.True(appearingFired, "Appearing should have fired");
		}
#endif

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task PushModalModalWithoutAwaiting(bool useShell)
		{
			SetupBuilder();
			var windowPage = new LifeCycleTrackingPage();
			var modalPage = new LifeCycleTrackingPage()
			{
				Content = new Label()
				{
					Text = "last page"
				}
			};

			Window window;

			if (useShell)
				window = new Window(new Shell() { CurrentItem = windowPage });
			else
				window = new Window(windowPage);


			await CreateHandlerAndAddToWindow<IWindowHandler>(window,
				async (handler) =>
				{
					_ = windowPage.Navigation.PushModalAsync(new ContentPage()
					{
						Content = new Label()
						{
							Text = "First page"
						}
					});

					_ = windowPage.Navigation.PushModalAsync(new ContentPage()
					{
						Content = new Label()
						{
							Text = "Second page"
						}
					});

					_ = windowPage.Navigation.PushModalAsync(modalPage);
					await OnLoadedAsync(modalPage);
				});
		}

		[Fact]
		public async Task LoadModalPagesBeforeWindowHasLoaded()
		{
			SetupBuilder();
			var page = new ContentPage();
			var modalPage = new ContentPage()
			{
				Content = new Label()
				{
					Text = "Modal Page"
				}
			};

			var window = new Window(page);
			await page.Navigation.PushModalAsync(modalPage);

			await CreateHandlerAndAddToWindow<IWindowHandler>(window,
				async (_) =>
				{
					await OnNavigatedToAsync(modalPage);
					await OnLoadedAsync(modalPage.Content);
				});
		}

		[Fact]
		public async Task SwapWindowPageDuringModalAppearing()
		{
			SetupBuilder();
			var page = new ContentPage();
			var newRootPage = new ContentPage()
			{
				Content = new Label() { Text = "New Root Page" }
			};

			var modalPage = new ContentPage()
			{
				Content = new Label() { Text = "SwapWindowPageDuringModalAppearing" }
			};

			var window = new Window(page);

			modalPage.Appearing += (_, _) =>
			{
				window.Page = newRootPage;
			};
			await CreateHandlerAndAddToWindow<IWindowHandler>(window,
				async (_) =>
				{
					await page.Navigation.PushModalAsync(modalPage);
					await OnLoadedAsync(newRootPage.Content);
				});
		}

		[Fact]
		public async Task ChangePageOnWindowRemovesModalStack()
		{
			SetupBuilder();
			var page = new ContentPage()
			{
				Content = new Label()
				{
					Background = SolidColorBrush.Purple,
					Text = "Initial Page"
				}
			};

			var modalPage = new ContentPage()
			{
				Content = new Label() { Text = "Modal Page" }
			};

			var window = new Window(page);
			await page.Navigation.PushModalAsync(modalPage);

			await CreateHandlerAndAddToWindow<IWindowHandler>(window,
				async (_) =>
				{
					await OnLoadedAsync(modalPage.Content);
					var nextPage = new ContentPage()
					{
						Content = new Label() { Text = "Next Page" }
					};

					window.Page = nextPage;
					await OnUnloadedAsync(modalPage.Content);
					await OnLoadedAsync(nextPage.Content);
					Assert.Empty(window.Navigation.ModalStack);
				});
		}

		[Fact]
		public async Task RecreatingStackCorrectlyRecreatesModalStack()
		{
			SetupBuilder();

			var page = new ContentPage();
			var modalPage = new ContentPage()
			{
				Content = new Label()
				{
					Text = "Hello from the modal page"
				}
			};

			var window = new Window(page);
			await page.Navigation.PushModalAsync(modalPage);

			var mauiContextStub1 = ContextStub.CreateNew(MauiContext);

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async (handler) =>
			{
				await OnNavigatedToAsync(modalPage);
				await OnLoadedAsync(modalPage.Content);

			}, mauiContextStub1);

			var mauiContextStub2 = ContextStub.CreateNew(MauiContext);
			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async (handler) =>
			{
				await OnNavigatedToAsync(modalPage);
				await OnLoadedAsync(modalPage.Content);
			}, mauiContextStub2);

		}

		[Theory(
#if WINDOWS
		Skip = "Fails on Windows (Packaged)"
#endif
		)]
		[ClassData(typeof(PageTypes))]
		public async Task SwappingRootPageWhileModalPageIsOpenDoesntCrash(Page rootPage, Page newRootPage)
		{
			SetupBuilder();

			await CreateHandlerAndAddToWindow<IWindowHandler>(rootPage,
				async (_) =>
				{
					var modalPage = new NavigationPage(new ContentPage());
					await rootPage.Navigation.PushModalAsync(modalPage);
					await OnLoadedAsync(modalPage);
					rootPage.Window.Page = newRootPage;
					await OnLoadedAsync(newRootPage);
				});
		}

		[Theory]
		[ClassData(typeof(PageTypes))]
		public async Task BasicPushAndPop(Page rootPage, Page modalPage)
		{
			SetupBuilder();

			await CreateHandlerAndAddToWindow<IWindowHandler>(rootPage,
				async (_) =>
				{
					var currentPage = rootPage.GetCurrentPage();

					await currentPage.Navigation.PushModalAsync(modalPage);
					await OnLoadedAsync(modalPage);
					Assert.Single(currentPage.Navigation.ModalStack);
					await currentPage.Navigation.PopModalAsync();
					await OnUnloadedAsync(modalPage);
				});


			Assert.Empty(rootPage.GetCurrentPage().Navigation.ModalStack);
		}

		[Fact]
		public async Task DismissModalIfNotAnimated()
		{
			SetupBuilder();
			var page = new ContentPage();

			var modalPage = new ContentPage()
			{
				Content = new Label() { Text = "Page with no animation" }
			};

			var window = new Window(page);

			await CreateHandlerAndAddToWindow(window, async () =>
			{
				await page.Navigation.PushModalAsync(modalPage, false);
				await OnLoadedAsync(modalPage);
				await modalPage.Navigation.PopModalAsync(false);
				await OnUnloadedAsync(modalPage);

			});
		}

#if WINDOWS || MACCATALYST
		[Fact]
		public async Task DisappearingEventFiresWhenWindowClosedWithModal()
		{
			SetupBuilder();
			var rootPage = new ContentPage();
			var modalPage = new ContentPage();
			bool disappearingTriggered = false;
			modalPage.Disappearing += (_, _) => disappearingTriggered = true;
			var window = new Window(rootPage);
			await rootPage.Navigation.PushModalAsync(modalPage);

			await InvokeOnMainThreadAsync(async () =>
			{
				var application = Application.Current;
				Assert.NotNull(application);
#if MACCATALYST
				var nativeApplication = UIKit.UIApplication.SharedApplication;
				var hostWindow = (UIKit.UIWindow)MauiContext.Services.GetService(typeof(UIKit.UIWindow));
				Assert.NotNull(hostWindow?.RootViewController);

				void LogWindowState(string stage)
				{
					var keyWindow = nativeApplication.GetKeyWindow();
					Console.WriteLine($"WINDOW {stage}: host={hostWindow.Handle}, hostRoot={hostWindow.RootViewController?.Handle}, hostScene={hostWindow.WindowScene?.ActivationState}, hostIsKey={hostWindow.IsKeyWindow}, key={keyWindow?.Handle}, keyRoot={keyWindow?.RootViewController?.Handle}");
				}

				LogWindowState("before OpenWindow");
#endif
				var destroyed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				window.Destroying += (_, _) => destroyed.TrySetResult();

				// Closing a window must not close the native window borrowed by the fixture.
				application.OpenWindow(window);
				try
				{
					await OnLoadedAsync(modalPage);
#if MACCATALYST
					LogWindowState("modal loaded");
#endif
				}
				finally
				{
					application.CloseWindow(window);
					await destroyed.Task.WaitAsync(TimeSpan.FromSeconds(15));
#if MACCATALYST
					LogWindowState("window destroyed");
					// Destroying does not guarantee that UIKit has restored the runner's key window.
					hostWindow.MakeKeyAndVisible();
					await AssertEventually(
						() => hostWindow.IsKeyWindow &&
							MauiContext.Services.GetService(typeof(UIKit.UIWindow)) == hostWindow &&
							hostWindow.RootViewController is not null &&
							hostWindow.WindowScene?.ActivationState == UIKit.UISceneActivationState.ForegroundActive,
						timeout: 15000,
						message: "Closing the modal window did not restore the device-test host window.");
					LogWindowState("host restored");
#endif
				}
			});

			Assert.True(disappearingTriggered);
		}
#endif

#if ANDROID
		[Fact("Dont leak with Animation")]
		public async Task ModalPageDontLeakWithAnimation()
		{
			SetupBuilder();
			var references = new List<WeakReference>();


			var page = new ContentPage();
			var window = new Window(page);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(window, async handler =>
			{
				var modalPage = new ContentPage
				{
					Content = new Label { Text = "Modal Content" }
				};
				await page.Navigation.PushModalAsync(modalPage, true);
				await OnLoadedAsync(modalPage);

				references.Add(new WeakReference(modalPage));
				references.Add(new WeakReference(modalPage.Handler));
				references.Add(new WeakReference(modalPage.Handler.PlatformView));

				await page.Navigation.PopModalAsync();
				await OnUnloadedAsync(modalPage);
			});

			await AssertionExtensions.WaitForGC(references.ToArray());
		}
#endif

		class PageTypes : IEnumerable<object[]>
		{
			public IEnumerator<object[]> GetEnumerator()
			{
				for (int i = 0; i < 3; i++)
				{
					Func<Page> rootPage;

					if (i == 0)
						rootPage = () => new NavigationPage(new ContentPage());
					else if (i == 1)
						rootPage = () => new Shell() { CurrentItem = new ContentPage() };
					else
						rootPage = () => new FlyoutPage()
						{
							Flyout = new ContentPage() { Title = "Flyout" },
							Detail = new NavigationPage(new ContentPage()) { Title = "Detail" },
						};

					yield return new object[] {
						rootPage(), new NavigationPage(new ContentPage())
					};

					yield return new object[] {
						rootPage(), new ContentPage()
					};

					yield return new object[] {
						rootPage(), new TabbedPage()
						{
							Children =
							{
								new ContentPage(),
								new NavigationPage(new ContentPage())
							}
						}
					};

					yield return new object[] {
						rootPage(), new FlyoutPage()
						{
							Flyout = new ContentPage() { Title = "Flyout" },
							Detail = new ContentPage() { Title = "Detail" },
						}
					};

				}
			}

			System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
		}
	}
}
