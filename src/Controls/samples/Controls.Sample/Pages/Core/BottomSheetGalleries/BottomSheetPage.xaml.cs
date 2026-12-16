using System;
using Microsoft.Maui.Controls;

namespace Maui.Controls.Sample.Pages
{
	public partial class BottomSheetPage
	{
		public BottomSheetPage()
		{
			InitializeComponent();

			SupportLabel.Text = $"BottomSheet.IsSupported: {BottomSheet.IsSupported}";
			FallbackLabel.IsVisible = !BottomSheet.IsSupported;
		}

		async void OnBasicClicked(object? sender, EventArgs e) =>
			await Navigation.PushModalAsync(new BasicSheetPage(level: 1, canOpenAnother: false));

		async void OnMediumLargeClicked(object? sender, EventArgs e) =>
			await Navigation.PushModalAsync(new DetentsSheetPage(BottomSheetDetent.Medium, BottomSheetDetent.Large));

		async void OnCustomDetentsClicked(object? sender, EventArgs e) =>
			await Navigation.PushModalAsync(new DetentsSheetPage(BottomSheetDetent.Fraction(0.25), BottomSheetDetent.Height(400), BottomSheetDetent.Large));

		async void OnFitContentClicked(object? sender, EventArgs e) =>
			await Navigation.PushModalAsync(new FitContentSheetPage());

		async void OnOptionsClicked(object? sender, EventArgs e) =>
			await Navigation.PushModalAsync(new OptionsSheetPage());

		async void OnConfirmDismissClicked(object? sender, EventArgs e) =>
			await Navigation.PushModalAsync(new FormSheetPage(confirmDiscard: true));

		async void OnNavigationClicked(object? sender, EventArgs e)
		{
			var navigationPage = new NavigationPage(new NavigationSheetPage(1));
			BottomSheet.SetIsEnabled(navigationPage, true);
			await Navigation.PushModalAsync(navigationPage);
		}

		async void OnFormClicked(object? sender, EventArgs e) =>
			await Navigation.PushModalAsync(new FormSheetPage(confirmDiscard: false));

		async void OnSheetOverSheetClicked(object? sender, EventArgs e) =>
			await Navigation.PushModalAsync(new BasicSheetPage(level: 1, canOpenAnother: true));
	}
}
