using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Android.Runtime;
using AndroidX.Core.View;
using AndroidX.Fragment.App;
using Java.Lang;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;
using SoftInput = Android.Views.SoftInput;
using WindowSoftInputModeAdjust = Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific.WindowSoftInputModeAdjust;

namespace Microsoft.Maui.DeviceTests
{
	public partial class ModalTests : ControlsHandlerTestBase
	{
		[Fact]
		public async Task OpenModalFollowsWindowStatusBarThemeChanges()
		{
			Assert.True(RuntimeFeature.UseMauiAndroidSystemBarBackgrounds);
			SetupBuilder();
			var page = new ContentPage();
			var modal = new ContentPage();
			var window = new Window(page) { StatusBarTheme = StatusBarTheme.Light };
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(window, async handler =>
			{
				await page.Navigation.PushModalAsync(modal, false);
				try
				{
					var dialogWindow = GetModalDialogFragment(handler).Dialog.Window;
					var controller = WindowCompat.GetInsetsController(dialogWindow, dialogWindow.DecorView);
					var navigationBarAppearance = controller.AppearanceLightNavigationBars;
					window.StatusBarTheme = StatusBarTheme.Dark;
					await AssertEventually(() => !controller.AppearanceLightStatusBars);
					window.StatusBarTheme = StatusBarTheme.Light;
					await AssertEventually(() => controller.AppearanceLightStatusBars);
					Assert.Equal(navigationBarAppearance, controller.AppearanceLightNavigationBars);
				}
				finally
				{
					await page.Navigation.PopModalAsync(false);
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task OpenModalDefaultStatusBarThemeFollowsConfiguration(bool nightMode)
		{
			Assert.True(RuntimeFeature.UseMauiAndroidSystemBarBackgrounds);
			SetupBuilder();
			var page = new ContentPage();
			var modal = new ContentPage();
			var window = new Window(page);
			await CreateHandlerAndAddToWindow<WindowHandlerStub>(window, async handler =>
			{
				await page.Navigation.PushModalAsync(modal, false);
				try
				{
					var fragment = GetModalDialogFragment(handler);
					var dialogWindow = fragment.Dialog.Window;
					var controller = WindowCompat.GetInsetsController(dialogWindow, dialogWindow.DecorView);
					controller.AppearanceLightStatusBars = nightMode;
					var navigationBarAppearance = controller.AppearanceLightNavigationBars;
					using var configuration = new global::Android.Content.Res.Configuration(handler.PlatformView.Resources.Configuration);
					configuration.UiMode = (configuration.UiMode & ~global::Android.Content.Res.UiMode.NightMask) |
						(nightMode ? global::Android.Content.Res.UiMode.NightYes : global::Android.Content.Res.UiMode.NightNo);

					fragment.OnConfigurationChanged(configuration);

					await AssertEventually(() => controller.AppearanceLightStatusBars == !nightMode);
					Assert.Equal(navigationBarAppearance, controller.AppearanceLightNavigationBars);
				}
				finally
				{
					await page.Navigation.PopModalAsync(false);
				}
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task ImmediatePopAfterNonAnimatedPushDismissesDialog(bool useShell, bool animatedPop)
		{
			SetupBuilder();
			var page = new ContentPage();
			Page root = useShell ? new Shell { CurrentItem = page } : new NavigationPage(page);
			var window = new Window(root);

			await CreateHandlerAndAddToWindow<IWindowHandler>(window,
				async handler =>
				{
					var fragmentManager = handler.MauiContext.GetFragmentManager();

					for (int i = 0; i < 2; i++)
					{
						var modal = new ContentPage { BackgroundColor = Colors.Yellow };
						await page.Navigation.PushModalAsync(modal, animated: false);
						bool loadedAtPop = modal.IsLoaded;
						var popped = await page.Navigation.PopModalAsync(animatedPop);

						Assert.True(loadedAtPop);
						Assert.Same(modal, popped);
						Assert.Empty(page.Navigation.ModalStack);
						await AssertEventually(() => !fragmentManager.Fragments
							.OfType<ModalNavigationManager.ModalFragment>()
							.Any(fragment => fragment.Dialog?.IsShowing == true));
					}
				});
		}

		[Fact]
		public async Task AnimatedPopCompletesWhenModalFragmentIsDestroyedDuringExitAnimation()
		{
			SetupBuilder();
			var page = new ContentPage();
			var window = new Window(new NavigationPage(page));

			await CreateHandlerAndAddToWindow<IWindowHandler>(window,
				async handler =>
				{
					var fragmentManager = handler.MauiContext.GetFragmentManager();
					await page.Navigation.PushModalAsync(new ContentPage(), animated: false);
					var fragment = fragmentManager.Fragments.OfType<ModalNavigationManager.ModalFragment>().Single();

					var pop = page.Navigation.PopModalAsync(animated: true);
					await AssertEventually(() => fragment.View?.Animation is not null);

					// Tear down after the animation-end listener completes the task but before
					// PopModalPlatformCoreAsync resumes and attempts to dismiss the fragment.
					var exitAnimation = fragment.View!.Animation!;
					var fragmentRemovedDuringAnimationEnd = false;
					exitAnimation.AnimationEnd += (_, _) =>
					{
						if (fragment.IsAdded)
						{
							fragmentManager.BeginTransaction().Remove(fragment).CommitNow();
							fragmentRemovedDuringAnimationEnd = true;
						}
					};

					await pop.WaitAsync(System.TimeSpan.FromSeconds(5));
					Assert.True(fragmentRemovedDuringAnimationEnd);
					Assert.Empty(page.Navigation.ModalStack);

					var modal = new ContentPage();
					await page.Navigation.PushModalAsync(modal, animated: true).WaitAsync(System.TimeSpan.FromSeconds(5));
					Assert.Same(modal, await page.Navigation.PopModalAsync(animated: true).WaitAsync(System.TimeSpan.FromSeconds(5)));
					Assert.Empty(page.Navigation.ModalStack);
				});
		}

		[Fact]
		public async Task AnimatedPopDismissesModalWhenFragmentManagerStateIsSavedAtExitAnimationEnd()
		{
			SetupBuilder();
			var page = new ContentPage();
			var modal = new ContentPage();
			var window = new Window(new NavigationPage(page));

			await CreateHandlerAndAddToWindow<IWindowHandler>(window,
				async handler =>
				{
					var fragmentManager = handler.MauiContext.GetFragmentManager();
					await page.Navigation.PushModalAsync(modal, animated: false);
					var fragment = fragmentManager.Fragments.OfType<ModalNavigationManager.ModalFragment>().Single();
					var parent = fragment.RequireParentFragment();

					var pop = page.Navigation.PopModalAsync(animated: true);
					await AssertEventually(() => fragment.View?.Animation is not null);
					var exitAnimation = fragment.View!.Animation!;
					var stateSavedWhileAdded = false;
					exitAnimation.AnimationEnd += SaveFragmentManagerState;

					try
					{
						Assert.Same(modal, await pop.WaitAsync(System.TimeSpan.FromSeconds(5)));
						Assert.True(stateSavedWhileAdded);
						Assert.Empty(page.Navigation.ModalStack);
						await AssertEventually(() => !fragment.IsAdded);
					}
					finally
					{
						exitAnimation.AnimationEnd -= SaveFragmentManagerState;
					}

					void SaveFragmentManagerState(object sender, global::Android.Views.Animations.Animation.AnimationEndEventArgs e)
					{
						// Saving the test window fragment also saves its child manager without stopping the activity.
						using var state = parent.ParentFragmentManager.SaveFragmentInstanceState(parent);
						stateSavedWhileAdded = fragmentManager.IsStateSaved && fragment.IsAdded;
					}
				});
		}

		[Fact]
		public async Task AnimatedPopCompletesWhenFragmentIsDestroyedAfterEntranceAnimationEnds()
		{
			SetupBuilder();
			var page = new ContentPage();
			var modal = new ContentPage();
			var popStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
			modal.NavigatingFrom += (_, _) => popStarted.TrySetResult(true);
			var window = new Window(new NavigationPage(page));

			await CreateHandlerAndAddToWindow<IWindowHandler>(window,
				async handler =>
				{
					var fragmentManager = handler.MauiContext.GetFragmentManager();
					var push = page.Navigation.PushModalAsync(modal, animated: true);
					await AssertEventually(() => fragmentManager.Fragments
						.OfType<ModalNavigationManager.ModalFragment>()
						.Any(fragment => fragment.View?.Animation is not null));
					var fragment = fragmentManager.Fragments.OfType<ModalNavigationManager.ModalFragment>().Single();

					var fragmentRemovedDuringAnimationEnd = false;
					fragment.View!.Animation!.AnimationEnd += (_, _) =>
					{
						if (fragment.IsAdded)
						{
							fragmentManager.BeginTransaction().Remove(fragment).CommitNow();
							fragmentRemovedDuringAnimationEnd = true;
						}
					};

					var pop = page.Navigation.PopModalAsync(animated: true);
					await popStarted.Task.WaitAsync(System.TimeSpan.FromSeconds(5));
					Assert.False(fragment.AnimationTask.IsCompleted);

					await Task.WhenAll(push, pop).WaitAsync(System.TimeSpan.FromSeconds(5));
					Assert.True(fragmentRemovedDuringAnimationEnd);
					Assert.Empty(page.Navigation.ModalStack);
				});
		}

		[Fact]
		public async Task AnimatedPopCompletesWhenModalFragmentIsDestroyedBeforeExitAnimationEnds()
		{
			SetupBuilder();
			var page = new ContentPage();
			var window = new Window(new NavigationPage(page));

			await CreateHandlerAndAddToWindow<IWindowHandler>(window,
				async handler =>
				{
					var fragmentManager = handler.MauiContext.GetFragmentManager();
					await page.Navigation.PushModalAsync(new ContentPage(), animated: false);
					var fragment = fragmentManager.Fragments.OfType<ModalNavigationManager.ModalFragment>().Single();

					var pop = page.Navigation.PopModalAsync(animated: true);
					await AssertEventually(() => fragment.View?.Animation is not null);
					fragmentManager.BeginTransaction().Remove(fragment).CommitNow();

					await pop.WaitAsync(System.TimeSpan.FromSeconds(5));
					Assert.Empty(page.Navigation.ModalStack);
				});
		}

		[Fact]
		public async Task ChangeModalStackWhileDeactivated()
		{
			SetupBuilder();
			var page = new ContentPage();
			var modalPage = new ContentPage()
			{
				Content = new Label()
			};

			var window = new Window(page);

			await CreateHandlerAndAddToWindow<IWindowHandler>(window,
				async (_) =>
				{
					IWindow iWindow = window;
					await page.Navigation.PushModalAsync(new ContentPage());
					await page.Navigation.PushModalAsync(modalPage);
					await page.Navigation.PushModalAsync(new ContentPage());
					await page.Navigation.PushModalAsync(new ContentPage());
					iWindow.Deactivated();
					await page.Navigation.PopModalAsync();
					await page.Navigation.PopModalAsync();
					iWindow.Activated();
					await OnLoadedAsync(modalPage);
				});
		}

		[Fact]
		public async Task DontPushModalPagesWhenWindowIsDeactivated()
		{
			SetupBuilder();
			var page = new ContentPage();
			var modalPage = new ContentPage()
			{
				Content = new Label()
			};

			var window = new Window(page);

			await CreateHandlerAndAddToWindow<IWindowHandler>(window,
				async (_) =>
				{
					IWindow iWindow = window;
					iWindow.Deactivated();
					await page.Navigation.PushModalAsync(modalPage);
					Assert.False(modalPage.IsLoaded);
					iWindow.Activated();
					await OnLoadedAsync(modalPage);
				});
		}

		[Fact]
		public async Task DismissingModalNavigationPageDuringPushDoesntCrash()
		{
			SetupBuilder();
			var page = new ContentPage();
			var modalRootPage = new ContentPage()
			{
				Content = new Label()
			};

			var modalPage = new NavigationPage(modalRootPage);
			var window = new Window(page);

			await CreateHandlerAndAddToWindow<IWindowHandler>(window,
				async (_) =>
				{
					await page.Navigation.PushModalAsync(modalPage, false);
					await OnNavigatedToAsync(modalRootPage);

					var navHostFragmentManager = ((NavigationViewHandler)modalPage.Handler).StackNavigationManager.NavHost.ChildFragmentManager;

					// Android calls OnCreateView, so an exception thrown there would crash the app instead of failing the test
					System.Exception unhandledException = null;
					AndroidEnvironment.UnhandledExceptionRaiser += OnUnhandledException;

					try
					{
						// Dismissing the modal disconnects the NavigationPage before the fragment transaction of the push runs
						var pushTask = modalPage.PushAsync(new ContentPage(), false);
						var popTask = page.Navigation.PopModalAsync(false);
						navHostFragmentManager.ExecutePendingTransactions();
						await Task.WhenAll(pushTask, popTask);
					}
					finally
					{
						AndroidEnvironment.UnhandledExceptionRaiser -= OnUnhandledException;
					}

					Assert.Null(unhandledException);

					void OnUnhandledException(object sender, RaiseThrowableEventArgs e)
					{
						unhandledException ??= e.Exception;
						e.Handled = true;
					}
				});
		}

		[Fact]
		public async Task ModalWindowInheritsActivitySystemBarForegroundAppearance()
		{
			if (!RuntimeFeature.UseMauiAndroidSystemBarBackgrounds)
				return;

			SetupBuilder();
			var page = new ContentPage();
			var modalPage = new NavigationPage(new ContentPage())
			{
				BarBackgroundColor = Colors.LightGreen
			};
			var window = new Window(page);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(window,
				async handler =>
				{
					var activityWindow = handler.PlatformView.Window;
					var activityWindowInsetsController = WindowCompat.GetInsetsController(activityWindow, activityWindow.DecorView);
					Assert.NotNull(activityWindowInsetsController);

					var originalLightStatusBars = activityWindowInsetsController.AppearanceLightStatusBars;
					var originalLightNavigationBars = activityWindowInsetsController.AppearanceLightNavigationBars;
#pragma warning disable CA1422 // System bar color APIs still apply to older Android versions and are harmless on newer versions.
					var originalStatusBarColor = activityWindow.StatusBarColor;

					try
					{
						activityWindowInsetsController.AppearanceLightStatusBars = true;
						activityWindowInsetsController.AppearanceLightNavigationBars = true;
						activityWindow.SetStatusBarColor(Colors.Red.ToPlatform());

						await page.Navigation.PushModalAsync(modalPage, animated: false);
						await OnLoadedAsync(modalPage.CurrentPage);

						var dialogWindow = GetModalDialogFragment(handler).Dialog?.Window;
						Assert.NotNull(dialogWindow);

						var dialogWindowInsetsController = WindowCompat.GetInsetsController(dialogWindow, dialogWindow.DecorView);
						Assert.NotNull(dialogWindowInsetsController);
						Assert.True(dialogWindowInsetsController.AppearanceLightStatusBars);
						Assert.True(dialogWindowInsetsController.AppearanceLightNavigationBars);
						Assert.Equal(Colors.LightGreen.ToPlatform().ToArgb(), dialogWindow.StatusBarColor);
						Assert.Equal(Colors.Red.ToPlatform().ToArgb(), activityWindow.StatusBarColor);

						modalPage.BarBackgroundColor = Colors.Blue;

						await AssertEventually(() => dialogWindow.StatusBarColor == Colors.Blue.ToPlatform().ToArgb());
						Assert.Equal(Colors.Red.ToPlatform().ToArgb(), activityWindow.StatusBarColor);
					}
					finally
					{
						activityWindowInsetsController.AppearanceLightStatusBars = originalLightStatusBars;
						activityWindowInsetsController.AppearanceLightNavigationBars = originalLightNavigationBars;
						activityWindow.SetStatusBarColor(new global::Android.Graphics.Color(originalStatusBarColor));
					}
#pragma warning restore CA1422
				});
		}

		// A modal is hosted in its own dialog window, so its soft input mode can differ from the activity's
		// once either one changes after the modal opens. The keyboard padding must follow the dialog window.
		[Theory]
		[InlineData(SoftInput.AdjustResize, SoftInput.AdjustPan, false)]
		[InlineData(SoftInput.AdjustPan, SoftInput.AdjustResize, false)]
		[InlineData(SoftInput.AdjustNothing, SoftInput.AdjustPan, true)]
		[InlineData(SoftInput.AdjustPan, SoftInput.AdjustNothing, true)]
		public async Task ModalSoftInputPaddingFollowsDialogWindowAdjustMode(SoftInput dialogMode, SoftInput activityMode, bool imeAnimating)
		{
			SetupBuilder();
			var page = new ContentPage();
			var modalPage = new ContentPage
			{
				SafeAreaEdges = new SafeAreaEdges(SafeAreaRegions.None, SafeAreaRegions.None, SafeAreaRegions.None, SafeAreaRegions.SoftInput),
				Content = new Label()
			};
			var window = new Window(page);

			await CreateHandlerAndAddToWindow<WindowHandlerStub>(window,
				async handler =>
				{
					await page.Navigation.PushModalAsync(modalPage, animated: false);
					await OnLoadedAsync(modalPage);

					var activityWindow = handler.PlatformView.Window;
					var dialogWindow = GetModalDialogFragment(handler).Dialog?.Window;
					Assert.NotNull(dialogWindow);
					var originalActivityMode = activityWindow.Attributes.SoftInputMode;

					var pageView = (global::Android.Views.View)modalPage.Handler.PlatformView;
					var listener = MauiWindowInsetListener.FindListenerForView(pageView);
					Assert.NotNull(listener);

					const int imeBottom = 500;
					var insets = new WindowInsetsCompat.Builder()
						.SetInsets(WindowInsetsCompat.Type.Ime(), AndroidX.Core.Graphics.Insets.Of(0, 0, 0, imeBottom))
						.Build();
					var animation = new WindowInsetsAnimationCompat(WindowInsetsCompat.Type.Ime(), null, 250);

					try
					{
						dialogWindow.SetSoftInputMode(dialogMode);
						activityWindow.SetSoftInputMode(activityMode);

						if (imeAnimating)
						{
							// Gated during the animation, the view gets its padding from OnProgress
							listener.OnPrepare(animation);
							listener.OnApplyWindowInsets(pageView, insets);
							listener.OnProgress(insets, new List<WindowInsetsAnimationCompat> { animation });
						}
						else
						{
							listener.OnApplyWindowInsets(pageView, insets);
						}

						// Only a panning window leaves the content unpadded
						Assert.Equal(dialogMode == SoftInput.AdjustPan ? 0 : imeBottom, pageView.PaddingBottom);
					}
					finally
					{
						if (imeAnimating)
						{
							listener.OnEnd(animation);
						}

						activityWindow.SetSoftInputMode(originalActivityMode);
					}
				});
		}

		static DialogFragment GetModalDialogFragment(IElementHandler handler)
		{
			var fragmentManager = handler.MauiContext.GetFragmentManager();
			return fragmentManager.Fragments.OfType<DialogFragment>().Single(fragment => fragment.Dialog?.Window is not null);
		}
	}
}
