using System;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Handlers;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests
{
	public partial class ModalTests : ControlsHandlerTestBase
	{
		static ContentPage CreateBottomSheet(params BottomSheetDetent[] detents)
		{
			var sheet = new ContentPage { Content = new Label { Text = "Bottom sheet" } };
			BottomSheet.SetIsEnabled(sheet, true);
			if (detents.Length > 0)
				BottomSheet.SetDetents(sheet, detents);
			return sheet;
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task BottomSheetPushAndPopKeepsModalStackInSync(bool useShell)
		{
			SetupBuilder();
			var page = new ContentPage();
			var window = new Window(useShell ? new Shell { CurrentItem = page } : page);
			var sheet = CreateBottomSheet(BottomSheetDetent.Medium, BottomSheetDetent.Large);

			await CreateHandlerAndAddToWindow<IWindowHandler>(window,
				async _ =>
				{
					await page.Navigation.PushModalAsync(sheet);
					await OnLoadedAsync(sheet.Content);

					Assert.Same(sheet, Assert.Single(page.Navigation.ModalStack));
					AssertPresentedAsBottomSheet(sheet);

					await page.Navigation.PopModalAsync();
					await OnUnloadedAsync(sheet.Content);

					Assert.Empty(page.Navigation.ModalStack);
				});
		}

		[Fact]
		public async Task RapidBottomSheetPushAndPopLeavesNoSheetBehind()
		{
			SetupBuilder();
			var page = new ContentPage();
			var window = new Window(page);

			await CreateHandlerAndAddToWindow<IWindowHandler>(window,
				async _ =>
				{
					for (int i = 0; i < 3; i++)
					{
						var sheet = CreateBottomSheet(BottomSheetDetent.Medium);
						await page.Navigation.PushModalAsync(sheet, animated: i % 2 == 0);
						await page.Navigation.PopModalAsync(animated: i % 2 == 1);
					}

					Assert.Empty(page.Navigation.ModalStack);
					await AssertEventually(() => !IsBottomSheetOnScreen(window));

					// A sheet still presents after the rapid sequence.
					var last = CreateBottomSheet(BottomSheetDetent.Medium);
					await page.Navigation.PushModalAsync(last);
					await OnLoadedAsync(last.Content);
					AssertPresentedAsBottomSheet(last);
					await page.Navigation.PopModalAsync();
				});
		}

#if ANDROID || IOS || MACCATALYST
#if ANDROID || IOS
		[Fact]
		public async Task FitContentSheetResizesWhenContentHeightChanges()
		{
#if IOS
			if (!OperatingSystem.IsIOSVersionAtLeast(16))
				return;
#endif
			SetupBuilder();
			var page = new ContentPage();
			var window = new Window(page);
			var sheet = CreateBottomSheet(BottomSheetDetent.FitContent);
			var content = new BoxView { HeightRequest = 100 };
			sheet.Content = content;
			BottomSheet.SetHasDragHandle(sheet, false);
			BottomSheet.SetSelectedDetent(sheet, BottomSheetDetent.FitContent);

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async _ =>
			{
				await page.Navigation.PushModalAsync(sheet, false);
				await OnLoadedAsync(content);
				await AssertEventually(() =>
				{
					var size = GetNativeBottomSheetSize(sheet);
					return size.Width > 0 && size.Height >= 99 && size.Height < 160;
				}, message: "The native sheet did not settle at the initial FitContent height.");
				var initial = GetNativeBottomSheetSize(sheet);

				content.HeightRequest = 180;
				await AssertEventually(() => Math.Abs(GetNativeBottomSheetSize(sheet).Height - initial.Height - 80) <= 2,
					message: "The native sheet did not resize after the content grew.");
				Assert.Equal(initial.Width, GetNativeBottomSheetSize(sheet).Width);
				Assert.Equal(BottomSheetDetent.FitContent, BottomSheet.GetSelectedDetent(sheet));

				content.HeightRequest = 100;
				await AssertEventually(() => Math.Abs(GetNativeBottomSheetSize(sheet).Height - initial.Height) <= 2,
					message: "The native sheet did not return to its initial height after the content shrank.");
				Assert.Equal(initial.Width, GetNativeBottomSheetSize(sheet).Width);
				Assert.Equal(BottomSheetDetent.FitContent, BottomSheet.GetSelectedDetent(sheet));

				await page.Navigation.PopModalAsync(false);
			});
		}

		[Fact]
		public async Task FitContentSheetResizesWhenChildIsRemovedAndAddedAgain()
		{
#if IOS
			if (!OperatingSystem.IsIOSVersionAtLeast(16))
				return;
#endif
			SetupBuilder();
			var page = new ContentPage();
			var window = new Window(page);
			var sheet = CreateBottomSheet(BottomSheetDetent.FitContent);
			// Both heights keep the sheet attached to the bottom edge, so they are measured the same way on iOS 26 and later.
			var removed = new BoxView { HeightRequest = 100 };
			var content = new VerticalStackLayout { new BoxView { HeightRequest = 200 }, removed };
			sheet.Content = content;
			BottomSheet.SetHasDragHandle(sheet, false);
			BottomSheet.SetSelectedDetent(sheet, BottomSheetDetent.FitContent);

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async _ =>
			{
				await page.Navigation.PushModalAsync(sheet, false);
				await OnLoadedAsync(removed);
				await AssertEventually(() => GetNativeBottomSheetSize(sheet) is { Width: > 0, Height: >= 299 and < 360 },
					message: "The native sheet did not settle at the initial FitContent height.");
				var initial = GetNativeBottomSheetSize(sheet);

				// Removing a child, or adding one that already has a handler, raises no MeasureInvalidated on the page.
				content.Remove(removed);
				await AssertEventually(() => Math.Abs(initial.Height - GetNativeBottomSheetSize(sheet).Height - 100) <= 2,
					message: "The native sheet did not shrink after a child was removed.");
				Assert.Equal(BottomSheetDetent.FitContent, BottomSheet.GetSelectedDetent(sheet));

				content.Add(removed);
				await AssertEventually(() => Math.Abs(GetNativeBottomSheetSize(sheet).Height - initial.Height) <= 2,
					message: "The native sheet did not grow after the child was added again.");
				Assert.Equal(BottomSheetDetent.FitContent, BottomSheet.GetSelectedDetent(sheet));

				await page.Navigation.PopModalAsync(false);
			});
		}
#endif

		[Fact]
		public async Task UserDismissalOfBottomSheetPopsItAndNextSheetPresents()
		{
			SetupBuilder();
			var page = new ContentPage();
			var window = new Window(page);
			var sheet = CreateBottomSheet(BottomSheetDetent.Medium, BottomSheetDetent.Large);
			int popped = 0;
			window.ModalPopped += (_, e) => { if (e.Modal == sheet) popped++; };

			await CreateHandlerAndAddToWindow<IWindowHandler>(window,
				async _ =>
				{
					await page.Navigation.PushModalAsync(sheet);
					await OnLoadedAsync(sheet.Content);

					await DismissBottomSheetAsUser(sheet);

					await AssertEventually(() => page.Navigation.ModalStack.Count == 0);
					Assert.Equal(1, popped);

					// The platform modal stack is in sync: the next modal presents.
					var next = CreateBottomSheet(BottomSheetDetent.Large);
					await page.Navigation.PushModalAsync(next);
					await OnLoadedAsync(next.Content);
					AssertPresentedAsBottomSheet(next);
					await page.Navigation.PopModalAsync();
				});
		}

		[Fact]
		public async Task BottomSheetPropertiesMapToTheNativeSheet()
		{
			SetupBuilder();
			var page = new ContentPage();
			var window = new Window(page);
			var sheet = CreateBottomSheet(BottomSheetDetent.Fraction(0.25), BottomSheetDetent.Medium, BottomSheetDetent.Large);
			BottomSheet.SetIsDismissible(sheet, false);
			BottomSheet.SetHasDragHandle(sheet, false);

			await CreateHandlerAndAddToWindow<IWindowHandler>(window,
				async _ =>
				{
					await page.Navigation.PushModalAsync(sheet);
					await OnLoadedAsync(sheet.Content);

					int stops = 3;
#if IOS || MACCATALYST
					if (!OperatingSystem.IsIOSVersionAtLeast(16) && !OperatingSystem.IsMacCatalystVersionAtLeast(16))
						stops = 2;
#endif
					await AssertNativeSheetState(sheet, expectedStops: stops, expectedIndex: 0, dismissible: false);

					BottomSheet.SetSelectedDetent(sheet, BottomSheetDetent.Large);
					await AssertNativeSheetState(sheet, expectedStops: stops, expectedIndex: stops - 1, dismissible: false);

					// A programmatic selection is not echoed back as a different value.
					Assert.Equal(BottomSheetDetent.Large, BottomSheet.GetSelectedDetent(sheet));

					BottomSheet.SetIsDismissible(sheet, true);
					BottomSheet.SetHasDragHandle(sheet, true);
					BottomSheet.SetDetents(sheet, new[] { BottomSheetDetent.Medium, BottomSheetDetent.Large });
					await AssertNativeSheetState(sheet, expectedStops: 2, expectedIndex: 1, dismissible: true);

					await page.Navigation.PopModalAsync();
					Assert.Empty(page.Navigation.ModalStack);
				});
		}

#if ANDROID || IOS
		[Fact]
		public async Task UndeclaredSelectedDetentKeepsNativeSheetAtLarge()
		{
			SetupBuilder();
			var page = new ContentPage();
			var window = new Window(page);
			var sheet = CreateBottomSheet(BottomSheetDetent.Medium, BottomSheetDetent.Large);

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async _ =>
			{
				await page.Navigation.PushModalAsync(sheet, false);
				try
				{
					await OnLoadedAsync(sheet.Content);
					await AssertNativeSheetState(sheet, expectedStops: 2, expectedIndex: 0, dismissible: true);

					BottomSheet.SetSelectedDetent(sheet, BottomSheetDetent.Large);
					await AssertNativeSheetState(sheet, expectedStops: 2, expectedIndex: 1, dismissible: true);

					BottomSheet.SetSelectedDetent(sheet, BottomSheetDetent.Fraction(0.25));
#if ANDROID
					// Material can post the state change when a layout is pending.
					var surface = RequireSheetDialog(sheet).FindViewById(Controls.Resource.Id.design_bottom_sheet);
					Assert.NotNull(surface);
					var stateChangeProcessed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
					Assert.True(surface.Post(() => stateChangeProcessed.SetResult()));
					await stateChangeProcessed.Task.WaitAsync(TimeSpan.FromSeconds(5));
#endif
					await AssertNativeSheetState(sheet, expectedStops: 2, expectedIndex: 1, dismissible: true);
				}
				finally
				{
					await page.Navigation.PopModalAsync(false);
				}
			});
		}
#endif

		[Fact]
		public async Task UserDetentChangeUpdatesSelectedDetent()
		{
			SetupBuilder();
			var page = new ContentPage();
			var window = new Window(page);
			var sheet = CreateBottomSheet(BottomSheetDetent.Medium, BottomSheetDetent.Large);

			await CreateHandlerAndAddToWindow<IWindowHandler>(window,
				async _ =>
				{
					await page.Navigation.PushModalAsync(sheet);
					await OnLoadedAsync(sheet.Content);
					Assert.Null(BottomSheet.GetSelectedDetent(sheet));

					await SelectDetentAsUser(sheet, index: 1);
					await AssertEventually(() => BottomSheet.GetSelectedDetent(sheet) == BottomSheetDetent.Large);

					await SelectDetentAsUser(sheet, index: 0);
					await AssertEventually(() => BottomSheet.GetSelectedDetent(sheet) == BottomSheetDetent.Medium);

					await page.Navigation.PopModalAsync();
				});
		}

#if !ANDROID
		[Fact]
		public async Task BackButtonOnlyDismissesDismissibleSheet()
		{
			SetupBuilder();
			var page = new ContentPage();
			var window = new Window(page);
			var sheet = CreateBottomSheet(BottomSheetDetent.Medium);
			BottomSheet.SetIsDismissible(sheet, false);

			await CreateHandlerAndAddToWindow<IWindowHandler>(window,
				async _ =>
				{
					await page.Navigation.PushModalAsync(sheet);
					await OnLoadedAsync(sheet.Content);

					Assert.True(((IWindow)window).BackButtonClicked());
					await Task.Delay(100);
					Assert.Same(sheet, Assert.Single(page.Navigation.ModalStack));

					BottomSheet.SetIsDismissible(sheet, true);
					Assert.True(((IWindow)window).BackButtonClicked());
					await AssertEventually(() => page.Navigation.ModalStack.Count == 0);
				});
		}
#endif
#endif

#if WINDOWS
		[Fact]
		public async Task BackDismissesBottomSheetFallbackEvenWhenMarkedNonDismissible()
		{
			SetupBuilder();
			var page = new ContentPage();
			var window = new Window(page);
			var modal = CreateBottomSheet();
			BottomSheet.SetIsDismissible(modal, false);

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async _ =>
			{
				try
				{
					await page.Navigation.PushModalAsync(modal, false);
					await OnLoadedAsync(modal.Content);
					Assert.Same(modal, Assert.Single(page.Navigation.ModalStack));

					Assert.True(((IWindow)window).BackButtonClicked());
					await AssertEventually(() => page.Navigation.ModalStack.Count == 0);
					await OnUnloadedAsync(modal.Content);
				}
				finally
				{
					if (page.Navigation.ModalStack.Count > 0 && page.Navigation.ModalStack[^1] == modal)
						await page.Navigation.PopModalAsync(false);
				}
			});
		}

		// Windows has no native sheet, so the page is presented as a regular modal page.
		static void AssertPresentedAsBottomSheet(Page sheet)
		{
			Assert.False(BottomSheet.IsSupported);
			Assert.NotNull(sheet.Handler);
		}

		static bool IsBottomSheetOnScreen(Window window) => false;
#endif
	}
}
