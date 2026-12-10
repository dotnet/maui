using System.Collections.ObjectModel;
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
			AutomationId = "IssueCarousel",
			Loop = true,
			MaximumHeightRequest = 200,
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

		var selectTwice = new Button { Text = "Select twice", AutomationId = "SelectTwiceButton" };
		selectTwice.Clicked += (_, _) =>
		{
			carousel.ItemsSource = new[] { "Latest 1", "Latest 2", "Latest 3", "Latest 4", "Latest 5" };
			carousel.Position = 4;
			carousel.Position = 2;
		};

		var selectDuringReset = new Button { Text = "Select on reset", AutomationId = "SelectDuringResetButton" };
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

		var statusLabel = new Label { AutomationId = "StatusLabel" };
		void UpdateStatus() => statusLabel.Text = $"Position:{carousel.Position} CurrentItem:{carousel.CurrentItem}";
		carousel.PositionChanged += (_, _) => UpdateStatus();
		carousel.CurrentItemChanged += (_, _) => UpdateStatus();

		var selectPositionThenItem = new Button { Text = "Position then item", AutomationId = "SelectPositionThenItemButton" };
		selectPositionThenItem.Clicked += (_, _) =>
		{
			var items = new[] { "Item 1", "Item 2", "Item 3", "Item 4", "Item 5" };
			carousel.ItemsSource = items;
			carousel.Position = 4;
			carousel.CurrentItem = items[2];
		};

		var reloadAtZero = new Button { Text = "Reload at zero", AutomationId = "ReloadAtZeroButton" };
		reloadAtZero.Clicked += (_, _) => carousel.ItemsSource = new[] { "Wrap 1", "Wrap 2", "Wrap 3", "Wrap 4", "Wrap 5" };

		var directionLabel = new Label { AutomationId = "DirectionLabel" };
		var trackScroll = false;
		double scrolledDelta = 0;
		carousel.Scrolled += (_, args) =>
		{
			if (!trackScroll)
				return;
			scrolledDelta += args.HorizontalDelta;
			directionLabel.Text = scrolledDelta < 0 ? "Backward" : "Forward";
		};

		var scrollToLast = new Button { Text = "Animate to last", AutomationId = "ScrollToLastButton" };
		scrollToLast.Clicked += (_, _) =>
		{
			scrolledDelta = 0;
			trackScroll = true;
			carousel.ScrollTo(4, position: ScrollToPosition.Center, animate: true);
		};

		var reloadAndJump = new Button { Text = "Jump to item", AutomationId = "ReloadAndJumpButton" };
		reloadAndJump.Clicked += (_, _) =>
		{
			var items = new[] { "Jump 1", "Jump 2", "Jump 3", "Jump 4", "Jump 5" };
			carousel.ItemsSource = items;
			carousel.Position = 4;
			carousel.ScrollTo(items[2], animate: false);
		};

		var reloadAndJumpToIndex = new Button { Text = "Jump to index", AutomationId = "ReloadAndJumpToIndexButton" };
		reloadAndJumpToIndex.Clicked += (_, _) =>
		{
			carousel.ItemsSource = new[] { "Index 1", "Index 2", "Index 3", "Index 4", "Index 5" };
			carousel.Position = 4;
			carousel.ScrollTo(2, position: ScrollToPosition.Center, animate: false);
		};

		var selectDuringLayout = new Button { Text = "Select on layout", AutomationId = "SelectDuringLayoutButton" };
		selectDuringLayout.Clicked += (_, _) =>
		{
			carousel.ItemsSource = new[] { "Native 1", "Native 2", "Native 3", "Native 4", "Native 5" };
			carousel.Position = 4;
			carousel.ScrollTo(2, position: ScrollToPosition.Center, animate: false);
			carousel.PositionChanged += SelectOnNativePosition;
		};

		void SelectOnNativePosition(object sender, PositionChangedEventArgs args)
		{
			if (args.CurrentPosition == 0)
			{
				carousel.PositionChanged -= SelectOnNativePosition;
				carousel.Position = 1;
			}
		}

		var observableItems = new ObservableCollection<string>(["A", "B", "C", "D", "E"]);
		var selectMiddleItem = new Button { Text = "Select middle item", AutomationId = "SelectMiddleItemButton" };
		selectMiddleItem.Clicked += (_, _) =>
		{
			carousel.ItemsSource = observableItems;
			carousel.Position = 2;
		};

		var removeAndSelect = new Button { Text = "Remove and select", AutomationId = "RemoveAndSelectButton" };
		removeAndSelect.Clicked += (_, _) => RemoveCurrentItem(selectByPosition: false);

		var removeAndSetPosition = new Button { Text = "Remove and set position", AutomationId = "RemoveAndSetPositionButton" };
		removeAndSetPosition.Clicked += (_, _) => RemoveCurrentItem(selectByPosition: true);

		void RemoveCurrentItem(bool selectByPosition)
		{
			if (carousel.ItemsSource != observableItems || !observableItems.Contains("C"))
				return;

			if (selectByPosition)
				carousel.PositionChanged += SetPositionOnRemoval;
			else
				carousel.CurrentItemChanged += SelectOnRemoval;

			observableItems.Remove("C");
			// Signal after the carousel's deferred collection update has run.
			Dispatcher.Dispatch(() => directionLabel.Text = "Removal processed");
		}

		void SetPositionOnRemoval(object sender, PositionChangedEventArgs args)
		{
			if (args.CurrentPosition == 0)
			{
				carousel.PositionChanged -= SetPositionOnRemoval;
				carousel.Position = 3;
			}
		}

		void SelectOnRemoval(object sender, CurrentItemChangedEventArgs args)
		{
			if (args.CurrentItem is null)
			{
				carousel.CurrentItemChanged -= SelectOnRemoval;
				carousel.CurrentItem = "E";
			}
		}

		var actionGrid = new Grid
		{
			ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star) }
		};

		Button[] actions = [goToLastItem, reloadItems, selectTwice, selectDuringReset, selectPositionThenItem, reloadAtZero,
			scrollToLast, reloadAndJump, reloadAndJumpToIndex, selectDuringLayout, selectMiddleItem, removeAndSelect, removeAndSetPosition];
		for (int i = 0; i < actions.Length; i++)
		{
			if (i % 2 == 0)
				actionGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
			actionGrid.Add(actions[i], i % 2, i / 2);
		}

		var layout = new Grid
		{
			RowDefinitions = { new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star) }
		};
		layout.Add(carousel, row: 0);
		layout.Add(statusLabel, row: 1);
		layout.Add(directionLabel, row: 2);
		layout.Add(new ScrollView { AutomationId = "Issue24499Actions", Content = actionGrid }, row: 3);

		Content = layout;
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
