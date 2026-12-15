using System;
using Maui.Controls.Sample.ViewModels;
using Microsoft.Maui.Controls;

namespace Maui.Controls.Sample.Pages
{
	public partial class DetentsSheetPage : ContentPage
	{
		readonly DetentsSheetViewModel _viewModel;

		public DetentsSheetPage(params BottomSheetDetent[] detents)
		{
			InitializeComponent();

			BindingContext = _viewModel = new DetentsSheetViewModel(detents);
		}

		void OnSelectClicked(object? sender, EventArgs e) =>
			_viewModel.SelectedDetent = (BottomSheetDetent)((Button)sender!).BindingContext;

		void OnSelectNullClicked(object? sender, EventArgs e) =>
			_viewModel.SelectedDetent = null;

		async void OnCloseClicked(object? sender, EventArgs e) =>
			await Navigation.PopModalAsync();
	}
}
