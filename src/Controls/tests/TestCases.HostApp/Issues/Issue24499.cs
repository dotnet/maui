using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Maui.Controls.Sample.Issues;

[Issue(IssueTracker.Github, 24499, "CarouselView loses its position after replacing ItemsSource", PlatformAffected.Android)]
public class Issue24499 : ContentPage
{
	public Issue24499()
	{
		var viewModel = new CarouselViewModel();
		BindingContext = viewModel;

		var carousel = new CarouselView
		{
			Loop = true,
			HeightRequest = 200,
			ItemTemplate = new DataTemplate(() =>
			{
				var label = new Label { HorizontalTextAlignment = TextAlignment.Center };
				label.SetBinding(Label.TextProperty, ".");
				return label;
			})
		};
		carousel.SetBinding(ItemsView.ItemsSourceProperty, nameof(CarouselViewModel.Items));
		carousel.SetBinding(CarouselView.PositionProperty, nameof(CarouselViewModel.Position), BindingMode.TwoWay);

		var goToLastItem = new Button { Text = "Go to last item", AutomationId = "GoToLastItemButton" };
		goToLastItem.Clicked += (_, _) => viewModel.Position = viewModel.Items.Length - 1;

		var reloadItems = new Button { Text = "Reload items", AutomationId = "ReloadItemsButton" };
		reloadItems.Clicked += (_, _) => viewModel.ReloadItems();

		Content = new VerticalStackLayout { Children = { carousel, goToLastItem, reloadItems } };
	}

	sealed class CarouselViewModel : INotifyPropertyChanged
	{
		int _position;

		public string[] Items { get; private set; } = ["1", "2", "3", "4", "5"];

		public int Position
		{
			get => _position;
			set
			{
				_position = value;
				OnPropertyChanged();
			}
		}

		public void ReloadItems()
		{
			var position = Position;
			Items = ["1", "2", "3", "4", "5last"];
			OnPropertyChanged(nameof(Items));
			Position = position;
		}

		public event PropertyChangedEventHandler PropertyChanged;

		void OnPropertyChanged([CallerMemberName] string propertyName = "") =>
			PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
	}
}
