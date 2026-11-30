using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace Maui.Controls.CollectionViewScrollBenchmark;

public sealed class FeedViewModel
{
	public FeedViewModel(int count)
	{
		var items = new List<FeedItem>(count);
		for (var i = 0; i < count; i++)
			items.Add(new FeedItem(i));
		Items = items;
	}

	public IReadOnlyList<FeedItem> Items { get; }
}

public enum FeedItemStatus
{
	Pending,
	Shipped,
	Delivered,
	Cancelled,
}

public abstract class ObservableModel : INotifyPropertyChanged
{
	public event PropertyChangedEventHandler? PropertyChanged;

	protected void Set<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
	{
		if (EqualityComparer<T>.Default.Equals(field, value))
			return;
		field = value;
		PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
	}
}

public sealed class FeedOwner : ObservableModel
{
	string _name = "";

	public string Name { get => _name; set => Set(ref _name, value); }
}

/// <summary>
/// One row of the feed. The values vary from item to item, so that every rebind changes every bound property, as it
/// would for real data.
/// </summary>
public sealed class FeedItem : ObservableModel
{
	static readonly Color[] Palette = { Colors.Red, Colors.Orange, Colors.Gold, Colors.Green, Colors.Blue, Colors.Purple };
	static readonly FeedOwner[] Owners = Enumerable.Range(0, 37).Select(i => new FeedOwner { Name = $"Owner {i}" }).ToArray();

	string _title;
	FeedOwner _owner;
	int _count;
	double _price;
	double _progress;
	double _opacity;
	bool _isFavorite;
	bool _isAvailable;
	DateTime _created;
	FontAttributes _emphasis;
	Color _accentColor;
	FeedItemStatus _status;

	public FeedItem(int index)
	{
		_title = $"Item {index}";
		_owner = Owners[index % Owners.Length];
		_count = index % 50;
		_price = 9.99 + index;
		_progress = index % 100 / 100.0;
		_opacity = index % 7 == 0 ? 0.6 : 1.0;
		_isFavorite = index % 3 == 0;
		_isAvailable = index % 2 == 0;
		_created = new DateTime(2026, 1, 1).AddDays(index);
		_emphasis = index % 5 == 0 ? FontAttributes.Bold : FontAttributes.None;
		_accentColor = Palette[index % Palette.Length];
		_status = (FeedItemStatus)(index % 4);
	}

	public string Title { get => _title; set => Set(ref _title, value); }
	public FeedOwner Owner { get => _owner; set => Set(ref _owner, value); }
	public int Count { get => _count; set => Set(ref _count, value); }
	public double Price { get => _price; set => Set(ref _price, value); }
	public double Progress { get => _progress; set => Set(ref _progress, value); }
	public double Opacity { get => _opacity; set => Set(ref _opacity, value); }
	public bool IsFavorite { get => _isFavorite; set => Set(ref _isFavorite, value); }
	public bool IsAvailable { get => _isAvailable; set => Set(ref _isAvailable, value); }
	public DateTime Created { get => _created; set => Set(ref _created, value); }
	public FontAttributes Emphasis { get => _emphasis; set => Set(ref _emphasis, value); }
	public Color AccentColor { get => _accentColor; set => Set(ref _accentColor, value); }
	public FeedItemStatus Status { get => _status; set => Set(ref _status, value); }
}

public sealed class StatusToTextConverter : IValueConverter
{
	public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
		value switch
		{
			FeedItemStatus.Pending => "Pending",
			FeedItemStatus.Shipped => "Shipped",
			FeedItemStatus.Delivered => "Delivered",
			FeedItemStatus.Cancelled => "Cancelled",
			_ => "",
		};

	public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
		throw new NotSupportedException();
}

public sealed class StatusToColorConverter : IValueConverter
{
	public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
		value switch
		{
			FeedItemStatus.Pending => Colors.DarkOrange,
			FeedItemStatus.Shipped => Colors.SteelBlue,
			FeedItemStatus.Delivered => Colors.SeaGreen,
			_ => Colors.Gray,
		};

	public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
		throw new NotSupportedException();
}
