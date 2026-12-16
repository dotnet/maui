using System;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.PlatformConfiguration;
using Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific;

namespace Maui.Controls.Sample.Pages
{
	public partial class OptionsSheetPage : ContentPage
	{
		public OptionsSheetPage()
		{
			InitializeComponent();

			for (int i = 1; i <= 20; i++)
				Filler.Add(new Label { Text = $"Item {i}" });
		}

		void OnDragHandleToggled(object? sender, ToggledEventArgs e) =>
			BottomSheet.SetHasDragHandle(this, e.Value);

		void OnDismissibleToggled(object? sender, ToggledEventArgs e) =>
			BottomSheet.SetIsDismissible(this, e.Value);

		void OnCornerRadiusChanged(object? sender, ValueChangedEventArgs e) =>
			SetCornerRadius(Math.Round(e.NewValue));

		void OnDefaultCornerRadiusClicked(object? sender, EventArgs e) =>
			SetCornerRadius(-1);

		void SetCornerRadius(double radius)
		{
			BottomSheet.SetCornerRadius(this, radius);
			CornerRadiusLabel.Text = radius < 0 ? "CornerRadius: -1 (platform default)" : $"CornerRadius: {radius}";
		}

		void OnEdgeAttachedToggled(object? sender, ToggledEventArgs e) =>
			On<iOS>().SetBottomSheetPrefersEdgeAttachedInCompactHeight(e.Value);

		void OnScrollingExpandsToggled(object? sender, ToggledEventArgs e) =>
			On<iOS>().SetBottomSheetPrefersScrollingExpandsWhenScrolledToEdge(e.Value);

		async void OnCloseClicked(object? sender, EventArgs e) =>
			await Navigation.PopModalAsync();
	}
}
