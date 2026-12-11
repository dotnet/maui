namespace Maui.Controls.Sample;

public partial class CollectionViewEmptyViewPage : ContentPage
{
	private readonly CollectionViewViewModel _viewModel;
	private readonly ToolbarItem _clearItemsSource = new() { Text = "Clear Items", AutomationId = "ClearItemsSource" };

	public CollectionViewEmptyViewPage()
	{
		InitializeComponent();
		_viewModel = new CollectionViewViewModel();
		BindingContext = _viewModel;
		_clearItemsSource.Clicked += (_, _) => _viewModel.ClearItemsSource();
	}

	protected override void OnAppearing()
	{
		base.OnAppearing();

		if (_viewModel.ItemsSourceType == ItemsSourceType.ObservableCollection5T)
		{
			if (!ToolbarItems.Contains(_clearItemsSource))
				ToolbarItems.Add(_clearItemsSource);
		}
		else
		{
			ToolbarItems.Remove(_clearItemsSource);
		}
	}

	private async void NavigateToOptionsPage_Clicked(object sender, EventArgs e)
	{
		var previousState = GetLayoutState();
		_viewModel.ResetEmptyViewProperties();
		// Capture the reset before the options page's default radio buttons can change the view model.
		var resetState = $"Before: {previousState}; After: {GetLayoutState()}; " +
			$"Cleared: EmptyView={collectionView.EmptyView is null}, Header={collectionView.Header is null}, Footer={collectionView.Footer is null}";
		await Navigation.PushAsync(new EmptyViewOptionsPage(_viewModel, resetState));
	}

	private string GetLayoutState() =>
		$"{(collectionView.ItemsLayout is LinearItemsLayout layout ? layout.Orientation.ToString() : "Nonlinear")}, {collectionView.IsGrouped}, {collectionView.FlowDirection}";
}
