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

		var selectTwice = new Button { Text = "Reload and select twice", AutomationId = "SelectTwiceButton" };
		selectTwice.Clicked += (_, _) =>
		{
			carousel.ItemsSource = new[] { "Latest 1", "Latest 2", "Latest 3", "Latest 4", "Latest 5" };
			carousel.Position = 4;
			carousel.Position = 2;
		};

		var selectDuringReset = new Button { Text = "Reload and select during reset", AutomationId = "SelectDuringResetButton" };
		selectDuringReset.Clicked += (_, _) =>
		{
			carousel.PositionChanged += SelectOnReset;
			carousel.ItemsSource = new[] { "Reset 1", "Reset 2", "Reset 3", "Reset 4", "Reset 5" };
		};

		void SelectOnReset(object sender, PositionChangedEventArgs args)
		{
			if (args.CurrentPosition == 0)
			{
				carousel.PositionChanged -= SelectOnReset;
				carousel.Position = 2;
			}
		}

		Content = new VerticalStackLayout { Children = { carousel, goToLastItem, reloadItems, selectTwice, selectDuringReset } };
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
