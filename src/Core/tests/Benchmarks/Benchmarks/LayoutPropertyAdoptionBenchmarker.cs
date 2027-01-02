using System;
using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Handlers.Benchmarks
{
	/// <summary>
	/// Measures real Controls layout and Frame updates with deterministic leaf measurement, without native text/rendering cost.
	/// Uses only existing public APIs so the same benchmark binary can run against the original product assemblies.
	/// </summary>
	[MemoryDiagnoser]
	public class LayoutPropertyAdoptionBenchmarker
	{
		const int ChildCount = 100;
		VerticalStackLayout _stack;
		Grid _grid;
		View[] _views;
		RowDefinition _definition;
		bool _alternate;

		sealed class Leaf : Label
		{
			protected override Size MeasureOverride(double widthConstraint, double heightConstraint)
			{
				var margin = Margin;
				return new Size(Math.Min(widthConstraint, 120 + margin.HorizontalThickness),
					Math.Min(heightConstraint, HeightRequest + margin.VerticalThickness));
			}
		}

		static Leaf CreateLeaf() => new Leaf
		{
			Text = "Layout benchmark",
			HeightRequest = 24,
			MinimumWidthRequest = 20,
			MaximumWidthRequest = 600,
			Margin = new Thickness(2, 1),
			HorizontalOptions = LayoutOptions.Fill,
			VerticalOptions = LayoutOptions.Center,
			FontSize = 14,
			FontAutoScalingEnabled = false,
		};

		static Grid CreateGrid()
		{
			var grid = new Grid { Padding = new Thickness(8), RowSpacing = 2, ColumnSpacing = 3 };
			for (int i = 0; i < 10; i++)
			{
				grid.RowDefinitions.Add(new RowDefinition(i % 3 == 0 ? GridLength.Auto : i % 3 == 1 ? GridLength.Star : new GridLength(40)));
				grid.ColumnDefinitions.Add(new ColumnDefinition(i % 3 == 0 ? GridLength.Auto : i % 3 == 1 ? GridLength.Star : new GridLength(70)));
			}
			for (int i = 0; i < ChildCount; i++)
			{
				var child = CreateLeaf();
				Grid.SetRow(child, i / 10);
				Grid.SetColumn(child, i % 10);
				grid.Add(child);
			}
			return grid;
		}

		[GlobalSetup]
		public void Setup()
		{
			DispatcherProvider.SetCurrent(new BindablePropertyLegacyBenchmarker.InlineDispatcherProvider());
			_stack = new VerticalStackLayout { Padding = new Thickness(8), Spacing = 2 };
			_views = new View[ChildCount];
			for (int i = 0; i < ChildCount; i++)
			{
				_stack.Add(CreateLeaf());
				_views[i] = new View();
			}
			_grid = CreateGrid();
			_definition = new RowDefinition();
			StackLayout_Stable();
			GridLayout_Stable();
			if (((View)_stack[0]).Width <= 0 || ((View)_grid[0]).Width <= 0)
				throw new InvalidOperationException("The layout benchmark must measure and arrange nonzero child frames.");
		}

		[Benchmark]
		public double Frame_ChangingBounds()
		{
			_alternate = !_alternate;
			var offset = _alternate ? 1 : 0;
			for (int i = 0; i < ChildCount; i++)
				_views[i].Frame = new Rect(i + offset, i + offset, 100 + offset, 24 + offset);
			return _views[ChildCount - 1].Width;
		}

		[Benchmark]
		public Thickness Margin_Changing()
		{
			_alternate = !_alternate;
			var margin = new Thickness(_alternate ? 1 : 2);
			for (int i = 0; i < ChildCount; i++)
				_views[i].Margin = margin;
			return _views[ChildCount - 1].Margin;
		}

		[Benchmark]
		public GridLength GridLength_Changing()
		{
			for (int i = 0; i < ChildCount; i++)
				_definition.Height = new GridLength(i % 2 + 1);
			return _definition.Height;
		}

		[Benchmark]
		public Size StackLayout_Stable()
		{
			var desired = _stack.CrossPlatformMeasure(400, 10000);
			return _stack.CrossPlatformArrange(new Rect(0, 0, 400, desired.Height));
		}

		[Benchmark]
		public Size StackLayout_Resizing()
		{
			_alternate = !_alternate;
			var width = _alternate ? 400 : 450;
			var desired = _stack.CrossPlatformMeasure(width, 10000);
			return _stack.CrossPlatformArrange(new Rect(_alternate ? 0 : 1, 0, width, desired.Height));
		}

		[Benchmark]
		public Size GridLayout_Stable()
		{
			var desired = _grid.CrossPlatformMeasure(800, 800);
			return _grid.CrossPlatformArrange(new Rect(0, 0, desired.Width, desired.Height));
		}

		[Benchmark]
		public Size GridLayout_Resizing()
		{
			_alternate = !_alternate;
			var constraint = _alternate ? 800 : 900;
			var desired = _grid.CrossPlatformMeasure(constraint, constraint);
			return _grid.CrossPlatformArrange(new Rect(_alternate ? 0 : 1, 0, desired.Width, desired.Height));
		}

		[Benchmark]
		public Size GridLayout_UpdatingProperties()
		{
			_alternate = !_alternate;
			_grid.RowDefinitions[0].Height = new GridLength(_alternate ? 30 : 40);
			((View)_grid[0]).Margin = new Thickness(_alternate ? 2 : 3);
			var desired = _grid.CrossPlatformMeasure(800, 800);
			return _grid.CrossPlatformArrange(new Rect(0, 0, desired.Width, desired.Height));
		}

		[Benchmark]
		public Grid ConstructGridTree() => CreateGrid();
	}
}
