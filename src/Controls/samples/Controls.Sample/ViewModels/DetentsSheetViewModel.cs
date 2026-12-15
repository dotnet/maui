using System.Collections.Generic;
using Maui.Controls.Sample.ViewModels.Base;
using Microsoft.Maui.Controls;

namespace Maui.Controls.Sample.ViewModels
{
	public class DetentsSheetViewModel : BaseViewModel
	{
		BottomSheetDetent? _selectedDetent;

		public DetentsSheetViewModel(IReadOnlyList<BottomSheetDetent> detents)
		{
			Detents = detents;
		}

		public IReadOnlyList<BottomSheetDetent> Detents { get; }

		public string DetentsText => $"Detents: {string.Join(", ", Detents)}";

		public BottomSheetDetent? SelectedDetent
		{
			get => _selectedDetent;
			set => SetProperty(ref _selectedDetent, value, onChanged: () => OnPropertyChanged(nameof(SelectedDetentText)));
		}

		public string SelectedDetentText => $"SelectedDetent: {SelectedDetent?.ToString() ?? "null (smallest)"}";
	}
}
