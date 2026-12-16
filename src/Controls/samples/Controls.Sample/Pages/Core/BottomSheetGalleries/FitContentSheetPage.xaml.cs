using System;
using Microsoft.Maui.Controls;

namespace Maui.Controls.Sample.Pages
{
	public partial class FitContentSheetPage : ContentPage
	{
		public FitContentSheetPage()
		{
			InitializeComponent();
		}

		void OnAddClicked(object? sender, EventArgs e) =>
			Lines.Add(new Label { Text = $"Line {Lines.Count + 1}" });

		void OnRemoveClicked(object? sender, EventArgs e)
		{
			if (Lines.Count > 0)
				Lines.RemoveAt(Lines.Count - 1);
		}

		async void OnCloseClicked(object? sender, EventArgs e) =>
			await Navigation.PopModalAsync();
	}
}
