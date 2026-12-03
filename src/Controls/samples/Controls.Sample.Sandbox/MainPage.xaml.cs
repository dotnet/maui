using System.Collections.ObjectModel;

namespace Maui.Controls.Sample;

public partial class MainPage : ContentPage
{
	int _nextProductNumber = Store.Products.Count + 1;

	public MainPage()
	{
		InitializeComponent();
		BindingContext = this;
		UpdateStatus();
		Console.WriteLine("SANDBOX: Products page ready");
	}

	public ObservableCollection<Product> VisibleProducts { get; } = new(Store.Products);

	void OnSearchTextChanged(object? sender, TextChangedEventArgs e) => ApplyFilter();

	void OnAddProductClicked(object? sender, EventArgs e)
	{
		var product = new Product($"Product {_nextProductNumber++}", "Added at runtime", 9.99m, "dotnet_bot.png");
		Store.Products.Add(product);
		ApplyFilter();
		Console.WriteLine($"SANDBOX: Added {product.Name}");
	}

	void OnRemoveProductClicked(object? sender, EventArgs e)
	{
		if (Store.Products.Count == 0)
			return;

		var product = Store.Products[^1];
		Store.Products.RemoveAt(Store.Products.Count - 1);
		ApplyFilter();
		Console.WriteLine($"SANDBOX: Removed {product.Name}");
	}

	async void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
	{
		if (e.CurrentSelection.FirstOrDefault() is not Product product)
			return;

		ProductsCollectionView.SelectedItem = null;
		Console.WriteLine($"SANDBOX: Navigating to {product.Name}");
		await Shell.Current.GoToAsync(ProductDetailsPage.Route, new ShellNavigationQueryParameters
		{
			[ProductDetailsPage.ProductQueryKey] = product
		});
	}

	void ApplyFilter()
	{
		var filter = ProductSearchBar.Text?.Trim();
		VisibleProducts.Clear();
		foreach (var product in Store.Products)
		{
			if (string.IsNullOrEmpty(filter)
				|| product.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)
				|| product.Category.Contains(filter, StringComparison.OrdinalIgnoreCase))
			{
				VisibleProducts.Add(product);
			}
		}

		UpdateStatus();
	}

	void UpdateStatus() => StatusLabel.Text = $"{VisibleProducts.Count} of {Store.Products.Count} products";
}
