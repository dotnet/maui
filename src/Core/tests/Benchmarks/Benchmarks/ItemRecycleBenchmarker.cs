using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Handlers.Benchmarks
{
	/// <summary>
	/// Models the cross-platform work of recycling a CollectionView cell while scrolling: the templated
	/// view leaves the ItemsView's logical children, gets the next item as its BindingContext, rejoins
	/// the logical tree and is measured, as TemplatedItemViewHolder.Recycle and Bind do on Android.
	/// </summary>
	[MemoryDiagnoser]
	public class ItemRecycleBenchmarker
	{
		const int Cells = 16;
		const int Items = 1000;

		Application _previousApplication;
		CollectionView _itemsView;
		Grid[] _cells;
		Item[] _items;
		int _next;

		public record Item(string Title, string Subtitle, string Detail, Color Accent);

		[GlobalSetup]
		public void Setup()
		{
			_previousApplication = Application.Current;
			var application = new Application();
			Application.Current = application;

			var colors = new[] { Colors.Red, Colors.Green, Colors.Blue, Colors.Orange, Colors.Purple };
			_items = new Item[Items];
			for (int i = 0; i < Items; i++)
				_items[i] = new Item($"Item {i}", $"Subtitle for item {i}", $"Detail text {i}", colors[i % colors.Length]);

			_itemsView = new CollectionView();
			var page = new ContentPage { Content = _itemsView };
			page.Parent = application;

			_cells = new Grid[Cells];
			for (int i = 0; i < Cells; i++)
			{
				_cells[i] = CreateCell();
				_cells[i].BindingContext = _items[i];
				_itemsView.AddLogicalChild(_cells[i]);
			}
		}

		[GlobalCleanup]
		public void Cleanup()
		{
			Application.Current = _previousApplication;
		}

		[Benchmark(OperationsPerInvoke = Cells)]
		public void RecycleAndRebind()
		{
			for (int i = 0; i < _cells.Length; i++)
			{
				var cell = _cells[i];
				_itemsView.RemoveLogicalChild(cell);
				cell.BindingContext = _items[_next];
				_next = (_next + 1) % _items.Length;
				_itemsView.AddLogicalChild(cell);
				((ILayout)cell).CrossPlatformMeasure(400, double.PositiveInfinity);
			}
		}

		static Grid CreateCell()
		{
			var box = new BoxView { WidthRequest = 40, HeightRequest = 40, CornerRadius = 20 };
			box.SetBinding(BoxView.ColorProperty, static (Item i) => i.Accent);
			var title = new Label { FontSize = 18, FontAttributes = FontAttributes.Bold };
			title.SetBinding(Label.TextProperty, static (Item i) => i.Title);
			var subtitle = new Label { FontSize = 14 };
			subtitle.SetBinding(Label.TextProperty, static (Item i) => i.Subtitle);
			var detail = new Label { FontSize = 12, TextColor = Colors.Gray };
			detail.SetBinding(Label.TextProperty, static (Item i) => i.Detail);

			var grid = new Grid
			{
				Padding = new Thickness(12, 8),
				ColumnSpacing = 12,
				ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) },
				RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto) },
			};
			grid.Add(box, 0, 0);
			Grid.SetRowSpan(box, 3);
			grid.Add(title, 1, 0);
			grid.Add(subtitle, 1, 1);
			grid.Add(detail, 1, 2);
			return grid;
		}
	}
}
