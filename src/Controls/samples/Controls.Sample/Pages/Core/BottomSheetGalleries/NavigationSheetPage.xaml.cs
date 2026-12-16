using System;
using Microsoft.Maui.Controls;

namespace Maui.Controls.Sample.Pages
{
	public partial class NavigationSheetPage : ContentPage
	{
		readonly int _level;

		public NavigationSheetPage(int level)
		{
			InitializeComponent();

			_level = level;
			Title = $"Page {level}";
			PopButton.IsVisible = level > 1;
		}

		async void OnPushClicked(object? sender, EventArgs e) =>
			await Navigation.PushAsync(new NavigationSheetPage(_level + 1));

		async void OnPopClicked(object? sender, EventArgs e) =>
			await Navigation.PopAsync();

		async void OnCloseClicked(object? sender, EventArgs e) =>
			await Navigation.PopModalAsync();
	}
}
