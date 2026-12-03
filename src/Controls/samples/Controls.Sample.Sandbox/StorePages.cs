using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Maui.Controls.Sample;

public record Product(string Name, string Category, decimal Price, string Icon);

public class CartItem : INotifyPropertyChanged
{
	int _quantity = 1;

	public CartItem(Product product) => Product = product;

	public Product Product { get; }

	public string Name => Product.Name;

	public int Quantity
	{
		get => _quantity;
		set
		{
			if (_quantity == value)
				return;

			_quantity = value;
			OnPropertyChanged();
			OnPropertyChanged(nameof(Summary));
		}
	}

	public string Summary => $"{Quantity} x {Product.Price:C} = {Quantity * Product.Price:C}";

	public event PropertyChangedEventHandler? PropertyChanged;

	void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

public static class Store
{
	public static List<Product> Products { get; } =
	[
		new("Apples", "Fruit", 2.49m, "groceries.png"),
		new("Bananas", "Fruit", 1.19m, "groceries.png"),
		new("Bread", "Bakery", 3.50m, "groceries.png"),
		new("Coffee", "Drinks", 8.75m, "shopping_cart.png"),
		new("Milk", "Dairy", 1.89m, "groceries.png"),
		new("Cheese", "Dairy", 5.20m, "groceries.png"),
		new("Orange juice", "Drinks", 3.10m, "shopping_cart.png"),
		new("Pasta", "Pantry", 1.60m, "groceries.png"),
		new("Rice", "Pantry", 2.30m, "groceries.png"),
		new("Tea", "Drinks", 4.40m, "shopping_cart.png"),
		new("Tomatoes", "Vegetables", 2.99m, "groceries.png"),
		new("dotnet bot", "Toys", 19.99m, "dotnet_bot.png"),
	];

	public static ObservableCollection<CartItem> Cart { get; } = new();

	public static void AddToCart(Product product)
	{
		var existing = Cart.FirstOrDefault(item => item.Product == product);
		if (existing is null)
			Cart.Add(new CartItem(product));
		else
			existing.Quantity++;
	}
}

public class ProductDetailsPage : ContentPage, IQueryAttributable
{
	public const string Route = "productdetails";
	public const string ProductQueryKey = "Product";

	readonly Image _image = new() { HeightRequest = 120, WidthRequest = 120 };
	readonly Label _nameLabel = new() { AutomationId = "DetailsNameLabel", FontSize = 24, FontAttributes = FontAttributes.Bold };
	readonly Label _categoryLabel = new() { AutomationId = "DetailsCategoryLabel" };
	readonly Label _priceLabel = new() { AutomationId = "DetailsPriceLabel", FontSize = 18 };
	readonly Label _statusLabel = new() { AutomationId = "DetailsStatusLabel" };
	Product? _product;

	public ProductDetailsPage()
	{
		Title = "Details";

		var addButton = new Button { Text = "Add to cart", AutomationId = "AddToCartButton" };
		addButton.Clicked += OnAddToCartClicked;

		var backButton = new Button { Text = "Back to products", AutomationId = "BackButton" };
		backButton.Clicked += async (_, _) => await Shell.Current.GoToAsync("..");

		Content = new VerticalStackLayout
		{
			Padding = 24,
			Spacing = 12,
			Children = { _image, _nameLabel, _categoryLabel, _priceLabel, addButton, backButton, _statusLabel }
		};
	}

	// IQueryAttributable is used instead of [QueryProperty], which relies on reflection and is not trim-safe.
	public void ApplyQueryAttributes(IDictionary<string, object> query)
	{
		if (!query.TryGetValue(ProductQueryKey, out var value) || value is not Product product)
			return;

		_product = product;
		Title = product.Name;
		_image.Source = product.Icon;
		_nameLabel.Text = product.Name;
		_categoryLabel.Text = $"Category: {product.Category}";
		_priceLabel.Text = $"Price: {product.Price:C}";
		_statusLabel.Text = string.Empty;
		Console.WriteLine($"SANDBOX: Details page received {product.Name}");
	}

	void OnAddToCartClicked(object? sender, EventArgs e)
	{
		if (_product is null)
			return;

		Store.AddToCart(_product);
		_statusLabel.Text = $"{_product.Name} added to cart.";
		Console.WriteLine($"SANDBOX: Added {_product.Name} to cart");
	}
}

public class CartPage : ContentPage
{
	readonly Label _totalLabel = new() { AutomationId = "CartTotalLabel", FontAttributes = FontAttributes.Bold };

	public CartPage()
	{
		Title = "Cart";

		var collectionView = new CollectionView
		{
			AutomationId = "CartCollectionView",
			ItemsSource = Store.Cart,
			EmptyView = new Label
			{
				AutomationId = "CartEmptyLabel",
				Text = "Your cart is empty. Select a product and choose Add to cart.",
				HorizontalTextAlignment = TextAlignment.Center,
				Margin = new Thickness(0, 24)
			},
			ItemTemplate = new DataTemplate(CreateCartItemView)
		};

		var clearButton = new Button { Text = "Clear cart", AutomationId = "ClearCartButton" };
		clearButton.Clicked += (_, _) => Store.Cart.Clear();

		var grid = new Grid
		{
			Padding = 16,
			RowSpacing = 12,
			RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) }
		};
		grid.Add(new HorizontalStackLayout { Spacing = 12, Children = { clearButton, _totalLabel } }, 0, 0);
		grid.Add(collectionView, 0, 1);
		Content = grid;
	}

	protected override void OnAppearing()
	{
		base.OnAppearing();
		Store.Cart.CollectionChanged += OnCartChanged;
		foreach (var item in Store.Cart)
			item.PropertyChanged += OnCartItemChanged;
		UpdateTotal();
	}

	protected override void OnDisappearing()
	{
		base.OnDisappearing();
		Store.Cart.CollectionChanged -= OnCartChanged;
		foreach (var item in Store.Cart)
			item.PropertyChanged -= OnCartItemChanged;
	}

	static View CreateCartItemView()
	{
		var name = new Label { FontAttributes = FontAttributes.Bold };
		name.SetBinding(Label.TextProperty, static (CartItem item) => item.Name);

		var summary = new Label();
		summary.SetBinding(Label.TextProperty, static (CartItem item) => item.Summary);

		var increase = new Button { Text = "+" };
		increase.Clicked += (sender, _) =>
		{
			if ((sender as BindableObject)?.BindingContext is CartItem item)
				item.Quantity++;
		};

		var decrease = new Button { Text = "-" };
		decrease.Clicked += (sender, _) =>
		{
			if ((sender as BindableObject)?.BindingContext is not CartItem item)
				return;

			if (item.Quantity > 1)
				item.Quantity--;
			else
				Store.Cart.Remove(item);
		};

		var layout = new Grid
		{
			Padding = 8,
			ColumnSpacing = 8,
			ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Auto) }
		};
		layout.Add(new VerticalStackLayout { Children = { name, summary } }, 0, 0);
		layout.Add(decrease, 1, 0);
		layout.Add(increase, 2, 0);
		return layout;
	}

	void OnCartChanged(object? sender, NotifyCollectionChangedEventArgs e)
	{
		if (e.OldItems is not null)
			foreach (CartItem item in e.OldItems)
				item.PropertyChanged -= OnCartItemChanged;

		if (e.NewItems is not null)
			foreach (CartItem item in e.NewItems)
				item.PropertyChanged += OnCartItemChanged;

		UpdateTotal();
	}

	void OnCartItemChanged(object? sender, PropertyChangedEventArgs e) => UpdateTotal();

	void UpdateTotal()
	{
		var total = Store.Cart.Sum(item => item.Quantity * item.Product.Price);
		_totalLabel.Text = $"{Store.Cart.Sum(item => item.Quantity)} item(s), total {total:C}";
	}
}

public class AboutPage : ContentPage
{
	public AboutPage()
	{
		Title = "About";
		Content = new VerticalStackLayout
		{
			Padding = 24,
			Spacing = 12,
			Children =
			{
				new Image { Source = "dotnet_bot.png", HeightRequest = 160 },
				new Label { Text = "NativeAOT Shell and CollectionView sample", FontSize = 20, FontAttributes = FontAttributes.Bold },
				new Label { Text = "Use the flyout to switch between Store and About. In Store, use the Products and Cart tabs." }
			}
		};
	}
}
