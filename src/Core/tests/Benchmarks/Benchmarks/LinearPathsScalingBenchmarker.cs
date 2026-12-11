using System.Collections.Generic;
using System.Collections.ObjectModel;
using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Handlers.Benchmarks
{
	/// <summary>
	/// Measures how resource propagation on brush attachment and on parenting scales with the number of
	/// app resources and with the number of children of the element.
	/// </summary>
	[MemoryDiagnoser]
	public class ResourceScopeScalingBenchmarker
	{
		[Params(100, 1000, 10000)]
		public int AppResourceCount { get; set; }

		[Params(10, 100, 1000)]
		public int ChildCount { get; set; }

		Application _previousApplication;
		VerticalStackLayout _container;
		ContentView _firstHost;
		ContentView _secondHost;
		SolidColorBrush _firstBrush;
		SolidColorBrush _secondBrush;
		bool _second;
		bool _secondParent;

		[GlobalSetup]
		public void Setup()
		{
			_previousApplication = Application.Current;
			var application = new Application();
			for (var i = 0; i < AppResourceCount; i++)
				application.Resources.Add("resource-" + i, Colors.Red);
			Application.Current = application;

			var page = new ContentPage { Parent = application };
			_firstHost = new ContentView { Parent = page };
			_secondHost = new ContentView { Parent = page };

			_container = new VerticalStackLayout();
			for (var i = 0; i < ChildCount; i++)
				_container.Children.Add(new Label { Text = "item" });
			_container.Parent = _firstHost;

			_firstBrush = new SolidColorBrush(Colors.Red);
			_secondBrush = new SolidColorBrush(Colors.Blue);
			_container.Background = _firstBrush;
		}

		[GlobalCleanup]
		public void Cleanup() => Application.Current = _previousApplication;

		[Benchmark]
		public void SetContainerBackground()
		{
			_second = !_second;
			_container.Background = _second ? _secondBrush : _firstBrush;
		}

		[Benchmark]
		public void ReparentContainer()
		{
			_secondParent = !_secondParent;
			_container.Parent = _secondParent ? _secondHost : _firstHost;
		}
	}

	/// <summary>
	/// Measures whether BindableLayout population and incremental collection changes are linear in the item count.
	/// </summary>
	[MemoryDiagnoser]
	public class BindableLayoutScalingBenchmarker
	{
		[Params(100, 1000, 10000)]
		public int ItemCount { get; set; }

		readonly DataTemplate _template = new DataTemplate(() => new Label());
		VerticalStackLayout _populateLayout;
		List<string> _items;
		VerticalStackLayout _boundLayout;
		ObservableCollection<string> _collection;

		[GlobalSetup]
		public void Setup()
		{
			_items = new List<string>(ItemCount);
			for (var i = 0; i < ItemCount; i++)
				_items.Add("item-" + i);

			_populateLayout = new VerticalStackLayout();
			BindableLayout.SetItemTemplate(_populateLayout, _template);

			_collection = new ObservableCollection<string>(_items);
			_boundLayout = new VerticalStackLayout();
			BindableLayout.SetItemTemplate(_boundLayout, _template);
			BindableLayout.SetItemsSource(_boundLayout, _collection);
		}

		/// <summary>Creates and then removes one view per item.</summary>
		[Benchmark]
		public void PopulateAndClear()
		{
			BindableLayout.SetItemsSource(_populateLayout, _items);
			BindableLayout.SetItemsSource(_populateLayout, null);
		}

		[Benchmark]
		public void AddAndRemoveAtEnd()
		{
			_collection.Add("new");
			_collection.RemoveAt(_collection.Count - 1);
		}

		[Benchmark]
		public void InsertAndRemoveAtStart()
		{
			_collection.Insert(0, "new");
			_collection.RemoveAt(0);
		}
	}
}
