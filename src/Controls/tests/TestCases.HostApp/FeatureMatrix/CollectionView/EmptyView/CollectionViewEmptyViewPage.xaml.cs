namespace Maui.Controls.Sample;

public partial class CollectionViewEmptyViewPage : ContentPage
{
	private readonly CollectionViewViewModel _viewModel;

	public CollectionViewEmptyViewPage()
	{
		InitializeComponent();
		_viewModel = new CollectionViewViewModel();
		BindingContext = _viewModel;
	}

	private async void NavigateToOptionsPage_Clicked(object sender, EventArgs e)
	{
		var previousState = GetLayoutState();
		_viewModel.ResetEmptyViewProperties();
		await Navigation.PushAsync(new EmptyViewOptionsPage(_viewModel, $"Before: {previousState}; After: {GetLayoutState()}"));
	}

	private string GetLayoutState() =>
		$"{(collectionView.ItemsLayout is LinearItemsLayout layout ? layout.Orientation.ToString() : "Nonlinear")}, {collectionView.IsGrouped}, {collectionView.FlowDirection}";
}
