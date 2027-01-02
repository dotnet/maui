using System;
using Microsoft.Maui.Controls;

namespace Maui.Controls.Sample.Pages
{
	public partial class FormSheetPage : ContentPage
	{
		readonly bool _confirmDiscard;
		Window? _window;
		bool _allowClose;

		public FormSheetPage(bool confirmDiscard)
		{
			InitializeComponent();

			_confirmDiscard = confirmDiscard;
			TitleLabel.Text = confirmDiscard ? "Confirm before dismissing" : "Form with keyboard and list";
			DescriptionLabel.Text = confirmDiscard
				? "Type a name, then swipe the sheet down. Window.ModalPopping cancels the dismissal and asks for confirmation."
				: "Type in the entries with the keyboard open. The list scrolls inside the Large sheet.";

			var fruits = new string[30];
			for (int i = 0; i < fruits.Length; i++)
				fruits[i] = $"Fruit {i + 1}";
			FruitList.ItemsSource = fruits;
		}

		bool HasChanges => !string.IsNullOrEmpty(NameEntry.Text) || !string.IsNullOrEmpty(EmailEntry.Text);

		protected override void OnNavigatedTo(NavigatedToEventArgs args)
		{
			base.OnNavigatedTo(args);

			if (_confirmDiscard && _window is null && Window is not null)
			{
				_window = Window;
				_window.ModalPopping += OnModalPopping;
			}
		}

		void OnModalPopping(object? sender, ModalPoppingEventArgs e)
		{
			if (e.Modal != this)
				return;

			if (_allowClose || !HasChanges)
			{
				_window!.ModalPopping -= OnModalPopping;
				return;
			}

			e.Cancel = true;
			Dispatcher.Dispatch(ConfirmDiscard);
		}

		async void ConfirmDiscard()
		{
			if (await DisplayAlertAsync("Discard changes?", "You have unsaved changes.", "Discard", "Keep editing"))
			{
				_allowClose = true;
				await Navigation.PopModalAsync();
			}
		}

		async void OnCancelClicked(object? sender, EventArgs e) =>
			await Navigation.PopModalAsync();

		async void OnSaveClicked(object? sender, EventArgs e)
		{
			_allowClose = true;
			await Navigation.PopModalAsync();
		}
	}
}
