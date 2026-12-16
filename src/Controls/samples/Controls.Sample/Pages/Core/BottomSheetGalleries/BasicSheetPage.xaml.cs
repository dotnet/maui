using System;
using Microsoft.Maui.Controls;

namespace Maui.Controls.Sample.Pages
{
	public partial class BasicSheetPage : ContentPage
	{
		readonly int _level;

		public BasicSheetPage(int level, bool canOpenAnother)
		{
			InitializeComponent();

			_level = level;
			TitleLabel.Text = canOpenAnother ? $"Sheet {level}" : "Basic sheet";
			OpenAnotherButton.IsVisible = canOpenAnother;
		}

		async void OnOpenAnotherClicked(object? sender, EventArgs e)
		{
			var sheet = new BasicSheetPage(_level + 1, canOpenAnother: true);
			BottomSheet.SetDetents(sheet, new[] { BottomSheetDetent.Medium });
			await Navigation.PushModalAsync(sheet);
		}

		async void OnCloseClicked(object? sender, EventArgs e) =>
			await Navigation.PopModalAsync();
	}
}
