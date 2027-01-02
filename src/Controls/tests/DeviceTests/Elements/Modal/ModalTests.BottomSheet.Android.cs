#nullable enable
using System;
using System.Linq;
using System.Threading.Tasks;
using Android.OS;
using Android.Views;
using AndroidX.Activity;
using Google.Android.Material.BottomSheet;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;
using AView = Android.Views.View;
using Window = Microsoft.Maui.Controls.Window;

namespace Microsoft.Maui.DeviceTests
{
	public partial class ModalTests
	{
		static BottomSheetDialog? GetShowingSheetDialog(Window window) =>
			window.Handler?.MauiContext?.GetFragmentManager().Fragments
				.OfType<ModalNavigationManager.BottomSheetModalFragment>()
				.Select(fragment => fragment.Dialog)
				.OfType<BottomSheetDialog>()
				.LastOrDefault(dialog => dialog.IsShowing);

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task BottomSheetPrimaryTapHonorsHideSoftInputOnTapped(bool hideSoftInputOnTapped)
		{
			SetupBuilder();
			var page = new ContentPage();
			var window = new Window(page);
			var sheet = CreateBottomSheet(BottomSheetDetent.Large);
			var entry = new Entry { Placeholder = "Enter text" };
			var target = new BoxView { HeightRequest = 48 };
			var tapped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			var tap = new TapGestureRecognizer();
			tap.Tapped += (_, _) => tapped.TrySetResult();
			target.GestureRecognizers.Add(tap);
			sheet.HideSoftInputOnTapped = hideSoftInputOnTapped;
			sheet.Content = new VerticalStackLayout { Children = { entry, target } };

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async _ =>
			{
				try
				{
					await page.Navigation.PushModalAsync(sheet, false);
					await OnLoadedAsync(target);
					var dialog = RequireSheetDialog(sheet);
					var entryView = Assert.IsAssignableFrom<AView>(entry.Handler?.PlatformView);
					var targetView = Assert.IsAssignableFrom<AView>(target.Handler?.PlatformView);
					await AssertEventually(() => entryView.HasWindowFocus && targetView.Width > 0 && targetView.Height > 0);
					await entryView.ShowKeyboardForView(timeout: 3000);
					await entryView.WaitForKeyboardToShow();
					Assert.True(entryView.HasFocus);

					// The dialog finds its MAUI window through the platform application's window list.
					var originalApplication = IPlatformApplication.Current;
					var testApplication = MauiContext.Services.GetRequiredService<IApplication>();
					IPlatformApplication.Current = new SheetTestPlatformApplication(originalApplication?.Services ?? MauiContext.Services, testApplication);
					try
					{
						Assert.Same(window, dialog.Context.GetWindow());
						DispatchPrimaryTap(dialog, targetView);
					}
					finally
					{
						IPlatformApplication.Current = originalApplication;
					}
					await tapped.Task.WaitAsync(TimeSpan.FromSeconds(2));

					if (hideSoftInputOnTapped)
						await entryView.WaitForKeyboardToHide(timeout: 2000);
					else
						Assert.False(await Wait(() => !entryView.IsSoftInputShowing(), timeout: 1000),
							"A tap must not hide the keyboard when HideSoftInputOnTapped is disabled.");

					Assert.True(dialog.IsShowing);
					Assert.Same(sheet, Assert.Single(page.Navigation.ModalStack));
				}
				finally
				{
					if (page.Navigation.ModalStack.LastOrDefault() == sheet)
						await page.Navigation.PopModalAsync(false);
				}
			});
		}

		static void DispatchPrimaryTap(BottomSheetDialog dialog, AView target)
		{
			var screen = new int[2];
			var window = new int[2];
			target.GetLocationOnScreen(screen);
			target.GetLocationInWindow(window);
			var properties = new[] { new MotionEvent.PointerProperties { Id = 0, ToolType = MotionEventToolType.Finger } };
			var coords = new[] { new MotionEvent.PointerCoords { X = screen[0] + target.Width / 2f, Y = screen[1] + target.Height / 2f, Pressure = 1, Size = 1 } };
			var downTime = SystemClock.UptimeMillis();
			using var down = MotionEvent.Obtain(downTime, downTime, MotionEventActions.Down, 1, properties, coords, 0, 0, 1, 1, 0, 0, InputSourceType.Touchscreen, 0)!;
			using var up = MotionEvent.Obtain(downTime, SystemClock.UptimeMillis(), MotionEventActions.Up, 1, properties, coords, 0, 0, 1, 1, 0, 0, InputSourceType.Touchscreen, 0)!;
			// Native hit testing uses window coordinates; the keyboard tracker uses RawX/RawY.
			down.OffsetLocation(window[0] - screen[0], window[1] - screen[1]);
			up.OffsetLocation(window[0] - screen[0], window[1] - screen[1]);
			dialog.DispatchTouchEvent(down);
			dialog.DispatchTouchEvent(up);
		}

		sealed class SheetTestPlatformApplication(IServiceProvider services, IApplication application) : IPlatformApplication
		{
			public IServiceProvider Services { get; } = services;
			public IApplication Application { get; } = application;
		}

		[Fact]
		public async Task BottomSheetDispatchesContextFlyoutSecondaryClick()
		{
			SetupBuilder();
			var page = new ContentPage();
			var window = new Window(page);
			var sheet = CreateBottomSheet(BottomSheetDetent.Medium);
			var label = Assert.IsType<Label>(sheet.Content);
			label.HorizontalOptions = LayoutOptions.Center;
			label.VerticalOptions = LayoutOptions.Center;
			FlyoutBase.SetContextFlyout(label, new MenuFlyout { new MenuFlyoutItem { Text = "Sheet action" } });

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async _ =>
			{
				var useTouchTracker = ContextFlyoutManager.UseTouchTrackerOverride;
				ContextFlyoutManager.UseTouchTrackerOverride = true;
				try
				{
					await page.Navigation.PushModalAsync(sheet, false);
					await OnLoadedAsync(label);
					var dialog = RequireSheetDialog(sheet);
					var view = Assert.IsAssignableFrom<AView>(label.Handler?.PlatformView);
					await AssertEventually(() => view.Width > 0 && view.Height > 0);
					var manager = ContextFlyoutManager.Get(view);
					Assert.NotNull(manager);
					Assert.False(manager.UsesLongClickFallback);

					var location = new int[2];
					view.GetLocationInWindow(location);
					var properties = new[] { new MotionEvent.PointerProperties { Id = 0, ToolType = MotionEventToolType.Mouse } };
					var coords = new[] { new MotionEvent.PointerCoords { X = location[0] + view.Width / 2f, Y = location[1] + view.Height / 2f, Pressure = 1, Size = 1 } };
					var downTime = SystemClock.UptimeMillis();
					using var down = MotionEvent.Obtain(downTime, downTime, MotionEventActions.Down, 1, properties, coords, 0,
						MotionEventButtonState.Secondary, 1, 1, 0, 0, InputSourceType.Mouse, 0)!;
					using var up = MotionEvent.Obtain(downTime, SystemClock.UptimeMillis(), MotionEventActions.Up, 1, properties, coords, 0,
						0, 1, 1, 0, 0, InputSourceType.Mouse, 0)!;

					try
					{
						dialog.DispatchTouchEvent(down);
						Assert.NotNull(manager.Menu);
					}
					finally
					{
						dialog.DispatchTouchEvent(up);
						manager.Dismiss();
					}
				}
				finally
				{
					ContextFlyoutManager.UseTouchTrackerOverride = useTouchTracker;
					if (page.Navigation.ModalStack.LastOrDefault() == sheet)
						await page.Navigation.PopModalAsync(false);
				}
			});
		}

		[Fact]
		public async Task BottomSheetOpensContextFlyoutOnKeyHoldAfterFocusChanges()
		{
			SetupBuilder();
			var page = new ContentPage();
			var window = new Window(page);
			var sheet = CreateBottomSheet(BottomSheetDetent.Medium);
			var first = new Button { Text = "First" };
			var target = new Button { Text = "Target" };
			sheet.Content = new VerticalStackLayout { Children = { first, target } };

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async _ =>
			{
				var useTouchTracker = ContextFlyoutManager.UseTouchTrackerOverride;
				ContextFlyoutManager.UseTouchTrackerOverride = true;
				try
				{
					await page.Navigation.PushModalAsync(sheet, false);
					await OnLoadedAsync(target);
					var dialog = RequireSheetDialog(sheet);
					var firstView = Assert.IsAssignableFrom<AView>(first.Handler?.PlatformView);
					var targetView = Assert.IsAssignableFrom<AView>(target.Handler?.PlatformView);
					await AssertEventually(() => targetView.HasWindowFocus && targetView.Width > 0 && targetView.Height > 0);

					firstView.FocusableInTouchMode = true;
					targetView.FocusableInTouchMode = true;
					Assert.True(firstView.RequestFocus());
					Assert.True(firstView.HasFocus);
					// A flyout added to an already focused view is handled without observing focus changes.
					FlyoutBase.SetContextFlyout(target, new MenuFlyout { new MenuFlyoutItem { Text = "Sheet action" } });
					var manager = ContextFlyoutManager.Get(targetView);
					Assert.NotNull(manager);
					Assert.False(manager.UsesLongClickFallback);
					Assert.True(targetView.RequestFocus());
					Assert.True(targetView.HasFocus);

					var downTime = SystemClock.UptimeMillis();
					using var down = new KeyEvent(downTime, downTime, KeyEventActions.Down, Keycode.Enter, 0);
					bool releaseHandled;
					try
					{
						dialog.DispatchKeyEvent(down);
						await AssertEventually(() => manager.Menu is not null, timeout: ViewConfiguration.LongPressTimeout + 1000);
					}
					finally
					{
						using var up = new KeyEvent(downTime, SystemClock.UptimeMillis(), KeyEventActions.Up, Keycode.Enter, 0);
						releaseHandled = dialog.DispatchKeyEvent(up);
						manager.Dismiss();
					}

					Assert.True(releaseHandled);
				}
				finally
				{
					ContextFlyoutManager.UseTouchTrackerOverride = useTouchTracker;
					if (page.Navigation.ModalStack.LastOrDefault() == sheet)
						await page.Navigation.PopModalAsync(false);
				}
			});
		}

		[Fact]
		public async Task PredictiveBackDoesNotPreviewDismissalWhenPageOverridesBack()
		{
			if (!OperatingSystem.IsAndroidVersionAtLeast(34))
				return;

			SetupBuilder();
			var page = new ContentPage();
			var window = new Window(page);
			var sheet = new BackHandlingSheetPage { Content = new Label { Text = "Handles Back" } };
			BottomSheet.SetIsEnabled(sheet, true);

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async _ =>
			{
				try
				{
					await page.Navigation.PushModalAsync(sheet, false);
					await OnLoadedAsync(sheet.Content);
					var dialog = RequireSheetDialog(sheet);
					var dispatcher = dialog.OnBackPressedDispatcher;
					var surface = dialog.FindViewById(Controls.Resource.Id.design_bottom_sheet);
					Assert.NotNull(surface);
					await AssertEventually(() => surface.Width > 0 && surface.Height > 0);
					using var started = new BackEventCompat(0, 100, 0, BackEventCompat.EdgeLeft);
					using var progressed = new BackEventCompat(25, 100, 0.6f, BackEventCompat.EdgeLeft);

					var baseline = (surface.ScaleX, surface.ScaleY, surface.TranslationY);
					dispatcher.DispatchOnBackStarted(started);
					dispatcher.DispatchOnBackProgressed(progressed);
					var preview = (surface.ScaleX, surface.ScaleY, surface.TranslationY);
					dispatcher.DispatchOnBackCancelled();
					Assert.Equal(baseline, preview);
					Assert.Equal(0, sheet.BackPressCount);

					// Committed Back normally routes through the activity's actual window.
					Assert.True(((IWindow)window).BackButtonClicked());
					Assert.Equal(1, sheet.BackPressCount);
					Assert.Same(sheet, Assert.Single(page.Navigation.ModalStack));
					Assert.True(dialog.IsShowing);
				}
				finally
				{
					if (page.Navigation.ModalStack.LastOrDefault() == sheet)
						await page.Navigation.PopModalAsync(false);
				}
			});
		}

		sealed class BackHandlingSheetPage : ContentPage
		{
			public int BackPressCount { get; private set; }

			protected override bool OnBackButtonPressed()
			{
				BackPressCount++;
				return true;
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task PredictiveBackDoesNotPreviewDismissalForContainerWithDetail(bool useFlyout)
		{
			if (!OperatingSystem.IsAndroidVersionAtLeast(34))
				return;

			SetupBuilder();
			var page = new ContentPage();
			var window = new Window(page);
			var otherPage = new ContentPage { Title = "Other page" };
			var root = new ContentPage();
			var detail = new ContentPage();
			var navigation = new NavigationPage(root) { Title = "Navigation" };
			Page sheet = useFlyout
				? new FlyoutPage { Flyout = otherPage, Detail = navigation, FlyoutLayoutBehavior = FlyoutLayoutBehavior.Popover }
				: new TabbedPage { Children = { otherPage, navigation }, CurrentPage = navigation };
			BottomSheet.SetIsEnabled(sheet, true);
			BottomSheet.SetIsDismissible(sheet, true);

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async _ =>
			{
				await page.Navigation.PushModalAsync(sheet, false);
				try
				{
					await OnLoadedAsync(root);
					await navigation.PushAsync(detail, false);
					await OnLoadedAsync(detail);
					if (sheet is FlyoutPage flyout)
						Assert.False(flyout.IsPresented);
					else
						Assert.Same(navigation, Assert.IsType<TabbedPage>(sheet).CurrentPage);

					var dialog = RequireSheetDialog(sheet);
					var dispatcher = dialog.OnBackPressedDispatcher;
					var surface = dialog.FindViewById(Controls.Resource.Id.design_bottom_sheet);
					Assert.NotNull(surface);
					await AssertEventually(() => surface.Width > 0 && surface.Height > 0);

					using var started = new BackEventCompat(0, 100, 0, BackEventCompat.EdgeLeft);
					using var progressed = new BackEventCompat(25, 100, 0.6f, BackEventCompat.EdgeLeft);

					var baseline = GetTransform();
					Assert.Equal(baseline, PreviewBack());

					// The native dialog forwards committed Back to the activity window, not this test window.
					Assert.True(((IWindow)window).BackButtonClicked());
					await AssertEventually(() => navigation.Navigation.NavigationStack.Count == 1);
					await OnLoadedAsync(root);
					Assert.Same(sheet, Assert.Single(page.Navigation.ModalStack));

					baseline = GetTransform();
					Assert.NotEqual(baseline, PreviewBack());
					await AssertEventually(() => GetTransform() == baseline);

					(float ScaleX, float ScaleY, float TranslationY) GetTransform() =>
						(surface.ScaleX, surface.ScaleY, surface.TranslationY);

					(float ScaleX, float ScaleY, float TranslationY) PreviewBack()
					{
						dispatcher.DispatchOnBackStarted(started);
						dispatcher.DispatchOnBackProgressed(progressed);
						var transform = GetTransform();
						dispatcher.DispatchOnBackCancelled();
						return transform;
					}
				}
				finally
				{
					if (page.Navigation.ModalStack.LastOrDefault() == sheet)
						await page.Navigation.PopModalAsync(false);
				}
			});
		}

		[Fact]
		public async Task ReplacingWindowPageReleasesSheetHandler()
		{
			SetupBuilder();
			var page = new ContentPage();
			var window = new Window(page);
			var sheet = CreateBottomSheet(BottomSheetDetent.Medium);

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async _ =>
			{
				await page.Navigation.PushModalAsync(sheet, false);
				await OnLoadedAsync(sheet.Content);
				Assert.NotNull(sheet.Handler);

				window.Page = new ContentPage();

				await AssertEventually(() => sheet.Handler is null && !IsBottomSheetOnScreen(window));
			});
		}

		[Fact]
		public async Task DialogBackPopsDetailsBeforeDismissingSheet()
		{
			var sheet = new NavigationPage(new ContentPage());
			BottomSheet.SetIsEnabled(sheet, true);
			BottomSheet.SetIsDismissible(sheet, false);

			await InvokeOnMainThreadAsync(async () =>
			{
				// Lifecycle back events look up the activity's actual window, not the handler stub.
				var window = Assert.IsType<Window>(MauiProgram.CurrentContext.GetWindow());
				var navigation = window.Navigation;
				try
				{
					await navigation.PushModalAsync(sheet, false);
					await OnLoadedAsync(sheet.CurrentPage);
					var dispatcher = RequireSheetDialog(sheet).OnBackPressedDispatcher;
					await sheet.PushAsync(new ContentPage(), false);

					dispatcher.OnBackPressed();
					await AssertEventually(() => sheet.Navigation.NavigationStack.Count == 1);
					Assert.Same(sheet, navigation.ModalStack.Last());

					dispatcher.OnBackPressed();
					Assert.Same(sheet, navigation.ModalStack.Last());
					Assert.True(RequireSheetDialog(sheet).IsShowing);

					BottomSheet.SetIsDismissible(sheet, true);
					dispatcher.OnBackPressed();
					await AssertEventually(() => !navigation.ModalStack.Contains(sheet) && !IsBottomSheetOnScreen(window));
				}
				finally
				{
					if (navigation.ModalStack.LastOrDefault() == sheet)
						await navigation.PopModalAsync(false);
				}
			});
		}

		[Fact]
		public async Task CommittingPredictiveBackDismissesSheetAtItsRoot()
		{
			if (!OperatingSystem.IsAndroidVersionAtLeast(34))
				return;

			var content = new Label { Text = "Sheet content" };
			var root = new ContentPage { Content = content };
			var sheet = new NavigationPage(root);
			BottomSheet.SetIsEnabled(sheet, true);
			BottomSheet.SetIsDismissible(sheet, true);

			await InvokeOnMainThreadAsync(async () =>
			{
				// Dialog Back routes through the activity's actual window.
				var window = Assert.IsType<Window>(MauiProgram.CurrentContext.GetWindow());
				var navigation = window.Navigation;
				BottomSheetDialog? dialog = null;
				try
				{
					await navigation.PushModalAsync(sheet, false);
					await OnLoadedAsync(content);
					dialog = RequireSheetDialog(sheet);
					var surface = Assert.IsAssignableFrom<AView>(dialog.FindViewById(Controls.Resource.Id.design_bottom_sheet));
					var nativeContent = Assert.IsAssignableFrom<AView>(content.Handler?.PlatformView);
					await AssertEventually(() => surface.Width > 0 && surface.Height > 0 && nativeContent.IsAttachedToWindow);
					Assert.NotNull(sheet.Handler);
					Assert.Same(sheet, navigation.ModalStack.Last());
					Assert.Same(root, Assert.Single(sheet.Navigation.NavigationStack));

					var dispatcher = dialog.OnBackPressedDispatcher;
					var baseline = (surface.ScaleX, surface.ScaleY, surface.TranslationY);
					using var started = new BackEventCompat(0, 100, 0, BackEventCompat.EdgeLeft);
					using var progressed = new BackEventCompat(25, 100, 0.6f, BackEventCompat.EdgeLeft);
					dispatcher.DispatchOnBackStarted(started);
					dispatcher.DispatchOnBackProgressed(progressed);
					Assert.NotEqual(baseline, (surface.ScaleX, surface.ScaleY, surface.TranslationY));
					dispatcher.OnBackPressed();

					await AssertEventually(() => !navigation.ModalStack.Contains(sheet) && !dialog.IsShowing
						&& sheet.Handler is null && !nativeContent.IsAttachedToWindow);
				}
				finally
				{
					if (navigation.ModalStack.LastOrDefault() == sheet)
					{
						dialog?.OnBackPressedDispatcher.DispatchOnBackCancelled();
						await navigation.PopModalAsync(false);
					}
					else if (dialog?.IsShowing == true)
					{
						dialog.Dismiss();
					}
				}
			});
		}

		[Fact]
		public async Task PredictiveBackOnlyPreviewsDismissibleSheetAtItsRoot()
		{
			if (!OperatingSystem.IsAndroidVersionAtLeast(34))
				return;

			SetupBuilder();
			var page = new ContentPage();
			var window = new Window(page);
			var root = new ContentPage();
			var detail = new ContentPage();
			var sheet = new NavigationPage(root);
			BottomSheet.SetIsEnabled(sheet, true);
			BottomSheet.SetIsDismissible(sheet, true);

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async _ =>
			{
				await page.Navigation.PushModalAsync(sheet, false);
				await OnLoadedAsync(root);
				var dialog = RequireSheetDialog(sheet);
				var dispatcher = dialog.OnBackPressedDispatcher;
				var surface = dialog.FindViewById(Controls.Resource.Id.design_bottom_sheet);
				Assert.NotNull(surface);
				await AssertEventually(() => surface.Width > 0 && surface.Height > 0);

				(float ScaleX, float ScaleY, float TranslationY) GetTransform() =>
					(surface.ScaleX, surface.ScaleY, surface.TranslationY);

				using var started = new BackEventCompat(0, 100, 0, BackEventCompat.EdgeLeft);
				using var progressed = new BackEventCompat(25, 100, 0.6f, BackEventCompat.EdgeLeft);

				await sheet.PushAsync(detail, false);
				await OnLoadedAsync(detail);
				var detailBaseline = GetTransform();
				dispatcher.DispatchOnBackStarted(started);
				dispatcher.DispatchOnBackProgressed(progressed);
				var detailTransform = GetTransform();
				dispatcher.DispatchOnBackCancelled();
				Assert.Equal(detailBaseline, detailTransform);
				Assert.Same(sheet, Assert.Single(page.Navigation.ModalStack));
				Assert.Equal<Page>(new[] { root, detail }, sheet.Navigation.NavigationStack);

				Assert.Same(detail, await sheet.PopAsync(false));
				await OnLoadedAsync(root);
				BottomSheet.SetIsDismissible(sheet, false);
				// Keep Material able to preview so this checks MAUI's dismissibility guard.
				dialog.Behavior.Hideable = true;
				var nonDismissibleBaseline = GetTransform();
				dispatcher.DispatchOnBackStarted(started);
				dispatcher.DispatchOnBackProgressed(progressed);
				var nonDismissibleTransform = GetTransform();
				dispatcher.DispatchOnBackCancelled();
				var nonDismissibleCancelledTransform = GetTransform();
				BottomSheet.SetIsDismissible(sheet, true);

				Assert.Equal(nonDismissibleBaseline, nonDismissibleTransform);
				Assert.Equal(nonDismissibleBaseline, nonDismissibleCancelledTransform);
				Assert.True(dialog.IsShowing);
				Assert.Same(sheet, Assert.Single(page.Navigation.ModalStack));
				Assert.Same(root, Assert.Single(sheet.Navigation.NavigationStack));

				var rootBaseline = GetTransform();
				dispatcher.DispatchOnBackStarted(started);
				dispatcher.DispatchOnBackProgressed(progressed);
				var previewTransform = GetTransform();
				dispatcher.DispatchOnBackCancelled();
				Assert.NotEqual(rootBaseline, previewTransform);
				await AssertEventually(() => GetTransform() == rootBaseline);

				Assert.True(dialog.IsShowing);
				Assert.Same(sheet, Assert.Single(page.Navigation.ModalStack));
				Assert.Same(root, Assert.Single(sheet.Navigation.NavigationStack));
				await page.Navigation.PopModalAsync(false);
			});
		}

		[Fact]
		public async Task OutsideTapOnlyDismissesDismissibleSheet()
		{
			SetupBuilder();
			var page = new ContentPage();
			var window = new Window(page);
			var sheet = CreateBottomSheet(BottomSheetDetent.Medium);
			BottomSheet.SetIsDismissible(sheet, false);

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async _ =>
			{
				await page.Navigation.PushModalAsync(sheet, false);
				await OnLoadedAsync(sheet.Content);
				var dialog = RequireSheetDialog(sheet);
				var outside = dialog.FindViewById(Controls.Resource.Id.touch_outside);
				Assert.NotNull(outside);

				Assert.True(outside.PerformClick());
				Assert.True(dialog.IsShowing);
				Assert.Same(sheet, Assert.Single(page.Navigation.ModalStack));

				BottomSheet.SetIsDismissible(sheet, true);
				Assert.True(outside.PerformClick());
				await AssertEventually(() => !dialog.IsShowing && page.Navigation.ModalStack.Count == 0);
			});
		}

		[Fact]
		public async Task DetentChangeDoesNotInterruptAnimatedNativeCancellation()
		{
			SetupBuilder();
			var page = new ContentPage();
			var window = new Window(page);
			var sheet = CreateBottomSheet(BottomSheetDetent.Medium, BottomSheetDetent.Large);
			BottomSheet.SetSelectedDetent(sheet, BottomSheetDetent.Medium);
			int popped = 0;
			window.ModalPopped += (_, e) => { if (e.Modal == sheet) popped++; };

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async _ =>
			{
				await page.Navigation.PushModalAsync(sheet, animated: true);
				try
				{
					await OnLoadedAsync(sheet.Content);
					await AssertNativeSheetState(sheet, expectedStops: 2, expectedIndex: 0, dismissible: true);
					var dialog = RequireSheetDialog(sheet);
					Assert.True(dialog.DismissWithAnimation);

					// Change the selected detent in the same UI turn, before Material can finish hiding.
					dialog.Cancel();
					Assert.True(dialog.IsShowing);
					Assert.NotEqual(BottomSheetBehavior.StateHidden, dialog.Behavior.State);
					BottomSheet.SetSelectedDetent(sheet, BottomSheetDetent.Large);
					Assert.Equal(BottomSheetDetent.Large, BottomSheet.GetSelectedDetent(sheet));

					await AssertEventually(() => !dialog.IsShowing && page.Navigation.ModalStack.Count == 0 && popped > 0,
						timeout: 5000, message: "Selecting Large interrupted the animated bottom sheet dismissal.");
					Assert.Equal(1, popped);
					Assert.Empty(page.Navigation.ModalStack);
				}
				finally
				{
					if (page.Navigation.ModalStack.LastOrDefault() == sheet)
						await page.Navigation.PopModalAsync(false);
				}
			});
		}

		[Fact]
		public async Task SolidBackgroundBrushColorsSheetSurfaceBeforeBackgroundColor()
		{
			SetupBuilder();
			var page = new ContentPage();
			var window = new Window(page);
			var sheet = CreateBottomSheet(BottomSheetDetent.Medium);
			sheet.BackgroundColor = Graphics.Colors.Red;

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async _ =>
			{
				await page.Navigation.PushModalAsync(sheet, false);
				var dialog = RequireSheetDialog(sheet);
				var surface = dialog.FindViewById(Controls.Resource.Id.design_bottom_sheet);
				var shape = Assert.IsType<Google.Android.Material.Shape.MaterialShapeDrawable>(surface?.Background);
				int red = Graphics.Colors.Red.ToPlatform().ToArgb();
				int blue = Graphics.Colors.Blue.ToPlatform().ToArgb();
				await AssertEventually(() => shape.FillColor?.DefaultColor == red);

				sheet.Background = new SolidColorBrush(Graphics.Colors.Blue);
				await AssertEventually(() => shape.FillColor?.DefaultColor == blue);

				await page.Navigation.PopModalAsync(false);
			});
		}

		[Fact]
		public async Task NearFullHeightMiddleDetentKeepsItsNativeOffset()
		{
			SetupBuilder();
			var page = new ContentPage();
			var window = new Window(page);
			var sheet = CreateBottomSheet(BottomSheetDetent.Medium);

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async _ =>
			{
				await page.Navigation.PushModalAsync(sheet, false);
				var dialog = RequireSheetDialog(sheet);
				var surface = dialog.FindViewById(Controls.Resource.Id.design_bottom_sheet);
				var parent = Assert.IsAssignableFrom<global::Android.Views.View>(surface?.Parent);
				parent.SetFitsSystemWindows(true);

				var middle = BottomSheetDetent.Fraction(0.995);
				BottomSheet.SetDetents(sheet, new[] { BottomSheetDetent.Fraction(0.99), middle, BottomSheetDetent.Large });
				BottomSheet.SetSelectedDetent(sheet, middle);
				await AssertNativeSheetState(sheet, expectedStops: 3, expectedIndex: 1, dismissible: true);

				var expectedTop = parent.Height - (int)Math.Round(parent.Height * 0.995);
				await AssertEventually(() => surface!.Top >= expectedTop - 1 && surface.Top <= expectedTop + 1);
				await page.Navigation.PopModalAsync(false);
			});
		}

		[Fact]
		public async Task DismissingCoveredSheetRemovesItWithoutPoppingUpperModal()
		{
			SetupBuilder();
			var page = new ContentPage();
			var window = new Window(page);
			var sheet = CreateBottomSheet(BottomSheetDetent.Medium);
			var upper = new ContentPage { Content = new Label { Text = "Upper modal" } };

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async _ =>
			{
				await page.Navigation.PushModalAsync(sheet, false);
				await OnLoadedAsync(sheet.Content);
				var dialog = RequireSheetDialog(sheet);

				await page.Navigation.PushModalAsync(upper, false);
				await OnLoadedAsync(upper.Content);
				Assert.NotNull(sheet.Handler);
				Assert.Collection(page.Navigation.ModalStack,
					modal => Assert.Same(sheet, modal),
					modal => Assert.Same(upper, modal));
				Assert.True(dialog.IsShowing);

				// Deliver the lower dialog's native cancellation with the upper modal already in place.
				dialog.Cancel();
				await AssertEventually(() => !dialog.IsShowing && page.Navigation.ModalStack.Count == 1);

				Assert.Same(upper, Assert.Single(page.Navigation.ModalStack));
				Assert.Null(sheet.Handler);
				Assert.Null(sheet.Parent);
				Assert.Same(upper, await page.Navigation.PopModalAsync(false));
				Assert.Empty(page.Navigation.ModalStack);
				Assert.False(IsBottomSheetOnScreen(window));
			});
		}

		[Fact]
		public async Task SheetRestoredWhileItsDismissalIsDeferredIsPresentedOnce()
		{
			SetupBuilder();
			var page = new ContentPage();
			var shell = new Shell
			{
				Items =
				{
					new TabBar
					{
						Route = "SheetTabs",
						Items = { new Tab { Route = "SheetTab", Items = { new ShellContent { Route = "Root", Content = page } } } }
					}
				}
			};
			var window = new Window(shell);
			var sheet = CreateBottomSheet(BottomSheetDetent.Medium);

			await CreateHandlerAndAddToWindow<IWindowHandler>(window,
				async _ =>
				{
					var destination = shell.CurrentState.Location;
					await shell.Navigation.PushModalAsync(sheet);
					await OnLoadedAsync(sheet.Content);

					ShellNavigatingEventArgs? navigating = null;
					ShellNavigatingDeferral? deferral = null;
					shell.Navigating += (_, e) =>
					{
						if (deferral is null)
						{
							navigating = e;
							deferral = e.GetDeferral();
						}
					};

					await DismissBottomSheetAsUser(sheet);
					await AssertEventually(() => deferral is not null, message: "Dismissing the native sheet did not start Shell navigation.");
					Assert.Equal(destination, navigating!.Target.Location);

					// Resuming the app reconciles the stacks, which presents the sheet again while its dismissal waits.
					((IWindow)window).Deactivated();
					((IWindow)window).Activated();
					await AssertEventually(() => IsBottomSheetOnScreen(window), message: "Activation did not restore the sheet during the deferral.");

					navigating!.Cancel();
					deferral!.Complete();
					await Task.Delay(500);

					Assert.Same(sheet, Assert.Single(page.Navigation.ModalStack));
					Assert.Equal(1, CountShowingSheetDialogs(window));

					await page.Navigation.PopModalAsync();
					await AssertEventually(() => CountShowingSheetDialogs(window) == 0);
				});
		}

		static int CountShowingSheetDialogs(Window window) =>
			window.Handler?.MauiContext?.GetFragmentManager().Fragments
				.OfType<ModalNavigationManager.BottomSheetModalFragment>()
				.Select(fragment => fragment.Dialog)
				.OfType<BottomSheetDialog>()
				.Count(dialog => dialog.IsShowing) ?? 0;

		static BottomSheetDialog RequireSheetDialog(Page sheet)
		{
			var dialog = GetShowingSheetDialog(sheet.Window);
			Assert.NotNull(dialog);
			return dialog!;
		}

		static void AssertPresentedAsBottomSheet(Page sheet)
		{
			Assert.True(BottomSheet.IsSupported);
			RequireSheetDialog(sheet);
		}

		static bool IsBottomSheetOnScreen(Window window) =>
			GetShowingSheetDialog(window) is not null;

		static (double Width, double Height) GetNativeBottomSheetSize(Page sheet)
		{
			var surface = RequireSheetDialog(sheet).FindViewById(Controls.Resource.Id.design_bottom_sheet);
			var parent = Assert.IsAssignableFrom<global::Android.Views.View>(surface?.Parent);
			return (parent.Context.FromPixels(parent.Width), parent.Context.FromPixels(parent.Height - surface!.Top));
		}

		// Cancelling the dialog is what Material does when the user swipes the sheet away or taps outside it.
		static Task DismissBottomSheetAsUser(Page sheet)
		{
			RequireSheetDialog(sheet).Cancel();
			return Task.CompletedTask;
		}

		static async Task AssertNativeSheetState(Page sheet, int expectedStops, int expectedIndex, bool dismissible)
		{
			var behavior = RequireSheetDialog(sheet).Behavior;

			int expectedState = expectedStops switch
			{
				1 => BottomSheetBehavior.StateExpanded,
				2 => expectedIndex == 0 ? BottomSheetBehavior.StateCollapsed : BottomSheetBehavior.StateExpanded,
				_ => expectedIndex switch
				{
					0 => BottomSheetBehavior.StateCollapsed,
					1 => BottomSheetBehavior.StateHalfExpanded,
					_ => BottomSheetBehavior.StateExpanded,
				},
			};

			// Three resting positions need the half-expanded state, which Material only has when it doesn't fit to contents.
			await AssertEventually(() => behavior.FitToContents == (expectedStops < 3) && behavior.State == expectedState);
			Assert.Equal(expectedStops == 1, behavior.SkipCollapsed);
			Assert.Equal(dismissible, behavior.Hideable);

			var dialog = RequireSheetDialog(sheet);
			var handle = FindDescendant<BottomSheetDragHandleView>(dialog.Window?.DecorView);
			Assert.Equal(BottomSheet.GetHasDragHandle(sheet), handle?.Visibility == global::Android.Views.ViewStates.Visible);
		}

		// The user dragging the sheet to another detent: the behavior settles in another state without MAUI asking for it.
		static Task SelectDetentAsUser(Page sheet, int index)
		{
			var behavior = RequireSheetDialog(sheet).Behavior;
			behavior.State = index == 0 ? BottomSheetBehavior.StateCollapsed : BottomSheetBehavior.StateExpanded;
			return Task.CompletedTask;
		}

		static T? FindDescendant<T>(global::Android.Views.View? view) where T : global::Android.Views.View
		{
			if (view is T match)
				return match;

			if (view is global::Android.Views.ViewGroup group)
			{
				for (int i = 0; i < group.ChildCount; i++)
				{
					if (FindDescendant<T>(group.GetChildAt(i)) is T found)
						return found;
				}
			}

			return null;
		}
	}
}
