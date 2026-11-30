#nullable enable
using System;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Benchmarks
{
	/// <summary>
	/// Simulates the recycled rows of a scrolling CollectionView, without platform views: every operation gives a row
	/// the next item as its binding context, which reapplies the row's 13 compiled bindings. The row is the item
	/// template of the CollectionView scroll benchmark (src/Controls/tests/CollectionViewScrollBenchmark), which
	/// measures the whole path, platform views included, on devices.
	/// </summary>
	[MemoryDiagnoser]
	public class CollectionViewRecyclingBenchmarker
	{
		const int Rows = 12;
		const int Items = 1000;
		const int RebindsPerInvoke = 100;

		static readonly IValueConverter StatusToText = new StatusToTextConverter();
		static readonly IValueConverter StatusToColor = new StatusToColorConverter();

		Grid[] _rows = null!;
		Item[] _items = null!;
		int _next;

		[GlobalSetup]
		public void Setup()
		{
			SynchronousDispatcherProvider.Register();
			_items = new Item[Items];
			for (int i = 0; i < Items; i++)
				_items[i] = new Item(i);
			_rows = new Grid[Rows];
			for (int i = 0; i < Rows; i++)
				_rows[i] = CreateRow(_items[i]);
			_next = Rows;
		}

		[GlobalCleanup]
		public void Cleanup() => SynchronousDispatcherProvider.Unregister();

		// A recycled row gets the next item, as when it scrolls into view.
		[Benchmark(OperationsPerInvoke = RebindsPerInvoke)]
		public void Rebind()
		{
			for (int i = 0; i < RebindsPerInvoke; i++, _next++)
				_rows[_next % Rows].BindingContext = _items[_next % Items];
		}

		// A new row view is created and gets its first item, as when the list needs one more view.
		[Benchmark]
		public Grid CreateAndBind() => CreateRow(_items[_next++ % Items]);

		static Grid CreateRow(Item item)
		{
			var row = new Grid
			{
				Padding = new Thickness(12, 8),
				ColumnSpacing = 8,
				RowSpacing = 2,
				ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
				RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto) },
			};
			row.SetBinding(VisualElement.OpacityProperty, static (Item i) => i.Opacity);

			var accent = new BoxView { WidthRequest = 6 };
			accent.SetBinding(BoxView.ColorProperty, static (Item i) => i.AccentColor);
			row.Add(accent, 0, 0);
			Grid.SetRowSpan(accent, 3);

			var title = new Label();
			title.SetBinding(Label.TextProperty, static (Item i) => i.Title);
			title.SetBinding(Label.FontAttributesProperty, static (Item i) => i.Emphasis);
			row.Add(title, 1, 0);

			var price = new Label();
			price.SetBinding(Label.TextProperty, static (Item i) => i.Price, stringFormat: "{0:F2}");
			row.Add(price, 2, 0);

			var owner = new Label();
			owner.SetBinding(Label.TextProperty, static (Item i) => i.Owner.Name);
			row.Add(owner, 1, 1);

			var count = new Label();
			count.SetBinding(Label.TextProperty, static (Item i) => i.Count, stringFormat: "{0} items");
			row.Add(count, 2, 1);

			var progress = new ProgressBar();
			progress.SetBinding(ProgressBar.ProgressProperty, static (Item i) => i.Progress);
			row.Add(progress, 1, 2);

			var created = new Label();
			created.SetBinding(Label.TextProperty, static (Item i) => i.Created, stringFormat: "{0:yyyy-MM-dd}");
			var status = new Label();
			status.SetBinding(Label.TextProperty, static (Item i) => i.Status, converter: StatusToText);
			status.SetBinding(Label.TextColorProperty, static (Item i) => i.Status, converter: StatusToColor);
			var favorite = new Label { Text = "*" };
			favorite.SetBinding(VisualElement.IsVisibleProperty, static (Item i) => i.IsFavorite);
			var available = new CheckBox();
			available.SetBinding(CheckBox.IsCheckedProperty, static (Item i) => i.IsAvailable);
			row.Add(new HorizontalStackLayout { Spacing = 4, Children = { created, status, favorite, available } }, 2, 2);

			row.BindingContext = item;
			return row;
		}

		public enum Status
		{
			Pending,
			Shipped,
			Delivered,
			Cancelled,
		}

		public abstract class Model : INotifyPropertyChanged
		{
			public event PropertyChangedEventHandler? PropertyChanged;

			protected void Set<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
			{
				field = value;
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
			}
		}

		public sealed class Owner : Model
		{
			string _name = "";

			public string Name { get => _name; set => Set(ref _name, value); }
		}

		public sealed class Item : Model
		{
			static readonly Color[] Palette = { Colors.Red, Colors.Orange, Colors.Gold, Colors.Green, Colors.Blue, Colors.Purple };
			static readonly Owner[] Owners = CreateOwners();

			string _title;
			Owner _owner;
			int _count;
			double _price;
			double _progress;
			double _opacity;
			bool _isFavorite;
			bool _isAvailable;
			DateTime _created;
			FontAttributes _emphasis;
			Color _accentColor;
			Status _status;

			public Item(int index)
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
				_status = (Status)(index % 4);
			}

			public string Title { get => _title; set => Set(ref _title, value); }
			public Owner Owner { get => _owner; set => Set(ref _owner, value); }
			public int Count { get => _count; set => Set(ref _count, value); }
			public double Price { get => _price; set => Set(ref _price, value); }
			public double Progress { get => _progress; set => Set(ref _progress, value); }
			public double Opacity { get => _opacity; set => Set(ref _opacity, value); }
			public bool IsFavorite { get => _isFavorite; set => Set(ref _isFavorite, value); }
			public bool IsAvailable { get => _isAvailable; set => Set(ref _isAvailable, value); }
			public DateTime Created { get => _created; set => Set(ref _created, value); }
			public FontAttributes Emphasis { get => _emphasis; set => Set(ref _emphasis, value); }
			public Color AccentColor { get => _accentColor; set => Set(ref _accentColor, value); }
			public Status Status { get => _status; set => Set(ref _status, value); }

			static Owner[] CreateOwners()
			{
				var owners = new Owner[37];
				for (int i = 0; i < owners.Length; i++)
					owners[i] = new Owner { Name = $"Owner {i}" };
				return owners;
			}
		}

		sealed class StatusToTextConverter : IValueConverter
		{
			public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
				value switch
				{
					Status.Pending => "Pending",
					Status.Shipped => "Shipped",
					Status.Delivered => "Delivered",
					Status.Cancelled => "Cancelled",
					_ => "",
				};

			public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
				throw new NotSupportedException();
		}

		sealed class StatusToColorConverter : IValueConverter
		{
			public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
				value switch
				{
					Status.Pending => Colors.DarkOrange,
					Status.Shipped => Colors.SteelBlue,
					Status.Delivered => Colors.SeaGreen,
					_ => Colors.Gray,
				};

			public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
				throw new NotSupportedException();
		}
	}
}
