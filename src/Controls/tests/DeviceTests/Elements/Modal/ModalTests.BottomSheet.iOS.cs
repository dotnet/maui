using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Foundation;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific;
using Microsoft.Maui.Handlers;
using UIKit;
using Xunit;
using NavigationPage = Microsoft.Maui.Controls.NavigationPage;
using Page = Microsoft.Maui.Controls.Page;
using UIModalPresentationStyle = UIKit.UIModalPresentationStyle;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests
{
	public partial class ModalTests
	{
		[Fact]
		public async Task OrdinaryPageSheetDismissalRaisesShellNavigatingBeforeModalPopping()
		{
			SetupBuilder();
			var page = new ContentPage();
			var shell = new Shell { CurrentItem = page };
			var window = new Window(shell);
			var detail = new ContentPage();
			var modal = new ContentPage { Content = new Label { Text = "Ordinary modal" } };
			modal.On<Controls.PlatformConfiguration.iOS>()
				.SetModalPresentationStyle(Controls.PlatformConfiguration.iOSSpecific.UIModalPresentationStyle.PageSheet);

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async _ =>
			{
				await shell.Navigation.PushAsync(detail, false);
				await shell.Navigation.PushModalAsync(modal, false);
				await OnLoadedAsync(modal.Content);
				Assert.Equal(UIModalPresentationStyle.PageSheet, GetSheetWrapper(modal).ModalPresentationStyle);

				var events = new List<string>();
				shell.Navigating += (_, _) => events.Add(nameof(Shell.Navigating));
				window.ModalPopping += (_, _) => events.Add(nameof(Window.ModalPopping));

				await DismissBottomSheetAsUser(modal);

				await AssertEventually(() => shell.Navigation.ModalStack.Count == 0);
				Assert.Equal(new[] { nameof(Shell.Navigating), nameof(Window.ModalPopping) }, events);
				Assert.Same(detail, shell.CurrentPage);
			});
		}

		[Fact]
		public async Task VetoedNativeDismissalRestoresBottomSheetWithItsDetail()
		{
			SetupBuilder();
			var shell = new Shell { CurrentItem = new ContentPage() };
			var window = new Window(shell);
			var root = new ContentPage();
			var content = new Label { Text = "Sheet detail" };
			var detail = new ContentPage { Content = content };
			var sheet = new NavigationPage(root);
			BottomSheet.SetIsEnabled(sheet, true);

			await CreateHandlerAndAddToWindow<IWindowHandler>(window, async _ =>
			{
				await shell.Navigation.PushModalAsync(sheet, false);
				await OnLoadedAsync(root);
				await sheet.PushAsync(detail, false);
				await OnLoadedAsync(content);

				var wrapper = GetSheetWrapper(sheet);
				var presenter = wrapper.PresentingViewController;
				Assert.NotNull(presenter);
				var detailHandler = content.Handler;
				Assert.NotNull(detailHandler);
				var location = shell.CurrentState.Location;
				int vetoes = 0;
				void VetoDismissal(object sender, ModalPoppingEventArgs e)
				{
					if (e.Modal == sheet)
					{
						vetoes++;
						e.Cancel = true;
					}
				}

				window.ModalPopping += VetoDismissal;
				try
				{
					await DismissBottomSheetAsUser(sheet);
					await AssertEventually(() =>
						presenter.PresentedViewController is ControlsModalWrapper replacement &&
						!ReferenceEquals(replacement, wrapper) && content.IsLoadedOnPlatform(), timeout: 5000);

					Assert.Same(presenter.PresentedViewController, GetSheetWrapper(sheet));
					AssertPresentedAsBottomSheet(sheet);
					Assert.NotSame(detailHandler, content.Handler);
					Assert.Equal(1, vetoes);
					Assert.Same(sheet, Assert.Single(shell.Navigation.ModalStack));
					Assert.Equal<Page>(new[] { root, detail }, sheet.Navigation.NavigationStack);
					Assert.Same(detail, sheet.CurrentPage);
					Assert.Equal(location, shell.CurrentState.Location);
				}
				finally
				{
					window.ModalPopping -= VetoDismissal;
				}

				// Dismiss the whole restored presentation without routing back through its detail.
				Assert.Same(sheet, await window.Navigation.PopModalAsync(false));
				await OnUnloadedAsync(content);
				Assert.Empty(shell.Navigation.ModalStack);
				await AssertEventually(() => presenter.PresentedViewController is null);
			});
		}

		static ControlsModalWrapper GetSheetWrapper(Page sheet) =>
			Assert.IsType<ControlsModalWrapper>((sheet.Handler as IPlatformViewHandler)?.ViewController?.ParentViewController);

		static void AssertPresentedAsBottomSheet(Page sheet)
		{
			Assert.True(BottomSheet.IsSupported);
			var wrapper = GetSheetWrapper(sheet);
			Assert.Equal(UIModalPresentationStyle.PageSheet, wrapper.ModalPresentationStyle);
			Assert.NotNull(wrapper.SheetPresentationController);
			Assert.NotNull(wrapper.PresentingViewController);
		}

		static bool IsBottomSheetOnScreen(Window window)
		{
			var controller = (window.Page?.Handler as IPlatformViewHandler)?.ViewController;
			var root = controller?.View?.Window?.RootViewController;
			return controller?.PresentedViewController is ControlsModalWrapper || root?.PresentedViewController is ControlsModalWrapper;
		}

		// UIKit doesn't notify its delegate about programmatic dismissals, so the user's swipe is simulated by dismissing natively and
		// sending the notification UIKit sends after a swipe.
		static async Task DismissBottomSheetAsUser(Page sheet)
		{
			var wrapper = GetSheetWrapper(sheet);
			var presentationController = wrapper.PresentationController!;
			await wrapper.PresentingViewController!.DismissViewControllerAsync(false);
			wrapper.DidDismiss(presentationController);
		}

		static async Task AssertNativeSheetState(Page sheet, int expectedStops, int expectedIndex, bool dismissible)
		{
			var wrapper = GetSheetWrapper(sheet);
			var sheetController = wrapper.SheetPresentationController!;

			await AssertEventually(() => sheetController.Detents.Length == expectedStops);

			var expectedIdentifier = (sheetController.Detents[expectedIndex].ValueForKey(new NSString("identifier")) as NSString)?.ToString();
			await AssertEventually(() =>
				(sheetController.ValueForKey(new NSString("selectedDetentIdentifier")) as NSString)?.ToString() == expectedIdentifier);

			Assert.Equal(!dismissible, wrapper.ModalInPresentation);
			Assert.Equal(!OperatingSystem.IsMacCatalyst() && BottomSheet.GetHasDragHandle(sheet), sheetController.PrefersGrabberVisible);
		}

		// The user dragging the sheet to another detent: UIKit changes the selection and notifies the delegate.
		static Task SelectDetentAsUser(Page sheet, int index)
		{
			var wrapper = GetSheetWrapper(sheet);
			var sheetController = wrapper.SheetPresentationController!;
			sheetController.SetValueForKey(sheetController.Detents[index].ValueForKey(new NSString("identifier")), new NSString("selectedDetentIdentifier"));
			wrapper.DidChangeSelectedDetentIdentifier(sheetController);
			return Task.CompletedTask;
		}

#if IOS
		[Fact]
		public async Task FitContentSheetResizesAfterCumulativeOnePointChanges()
		{
			if (!OperatingSystem.IsIOSVersionAtLeast(16))
				return;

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
				try
				{
					await OnLoadedAsync(content);
					await AssertEventually(() => GetNativeBottomSheetSize(sheet) is { Width: > 0, Height: >= 99 and < 160 });
					var initial = GetNativeBottomSheetSize(sheet);
					var wrapper = GetSheetWrapper(sheet);

					content.HeightRequest = 101;
					await DispatchAfterRemeasure();
					Assert.Equal(initial.Height, GetNativeBottomSheetSize(sheet).Height);

					for (int height = 102; height <= 120; height++)
					{
						content.HeightRequest = height;
						await DispatchAfterRemeasure();
					}

					await AssertEventually(() => Math.Abs(GetNativeBottomSheetSize(sheet).Height - initial.Height - 20) <= 2);
					Assert.Equal(initial.Width, GetNativeBottomSheetSize(sheet).Width);
					Assert.Equal(BottomSheetDetent.FitContent, BottomSheet.GetSelectedDetent(sheet));

					Task DispatchAfterRemeasure()
					{
						// Let the queued remeasure run before changing the request again.
						var measured = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
						wrapper.BeginInvokeOnMainThread(() => measured.SetResult());
						return measured.Task;
					}
				}
				finally
				{
					await page.Navigation.PopModalAsync(false);
				}
			});
		}

		// The height a detent sets: on iOS 26 and later a short sheet floats above the bottom edge, while a taller one is attached
		// to it and also covers the bottom safe area.
		static (double Width, double Height) GetNativeBottomSheetSize(Page sheet)
		{
			var view = GetSheetWrapper(sheet).View!;
			return (view.Frame.Width, view.Frame.Height - view.SafeAreaInsets.Bottom);
		}
#endif
	}
}
