using System;
using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Handlers.Benchmarks
{
	[MemoryDiagnoser]
	public class ResourcePropagationBenchmarker
	{
		[Params(1, 10, 50)]
		public int DynamicResourceCount { get; set; }

		[Params(100, 1000, 5000)]
		public int AppResourceCount { get; set; }

		[Params(5, 20)]
		public int Depth { get; set; }

		public string ImplementationAssemblyPath => typeof(Element).Assembly.Location;

		Application _previousApplication;
		BindableProperty[] _properties;
		ContentView[] _leaves;
		VerticalStackLayout _subtree;
		ContentView _firstHost;
		ContentView _secondHost;
		ContentView _backgroundHost;
		VerticalStackLayout _container;
		SolidColorBrush _firstBrush;
		SolidColorBrush _secondBrush;
		readonly object _firstValue = new();
		readonly object _secondValue = new();
		bool _secondParent;
		bool _secondBackground;
		bool _secondContainerBackground;

		[GlobalSetup]
		public void Setup()
		{
			_previousApplication = Application.Current;
			var application = new Application();
			for (var i = 0; i < AppResourceCount; i++)
				application.Resources.Add("resource-" + i, _firstValue);

			Element ancestor = application;
			for (var i = 0; i < Depth; i++)
				ancestor = new ContentView { Parent = ancestor };
			_firstHost = new ContentView { Parent = ancestor };
			_secondHost = new ContentView
			{
				Resources = new ResourceDictionary { { ResourceKey(0), _secondValue } },
				Parent = ancestor
			};

			_properties = new BindableProperty[DynamicResourceCount];
			for (var i = 0; i < _properties.Length; i++)
				_properties[i] = BindableProperty.Create("Resource" + i, typeof(object), typeof(ContentView));

			_subtree = new VerticalStackLayout();
			_leaves = new ContentView[10];
			for (var i = 0; i < _leaves.Length; i++)
			{
				var leaf = CreateView();
				leaf.Background = new SolidColorBrush(Colors.Transparent);
				_subtree.Children.Add(leaf);
				_leaves[i] = leaf;
			}
			_subtree.Parent = _firstHost;

			_backgroundHost = CreateView();
			_backgroundHost.Parent = _firstHost;
			_firstBrush = new SolidColorBrush(Colors.Red);
			_secondBrush = new SolidColorBrush(Colors.Blue);
			_backgroundHost.Background = _firstBrush;

			_container = new VerticalStackLayout();
			for (var i = 0; i < 10; i++)
				_container.Children.Add(CreateView());
			_container.Parent = _firstHost;
			_container.Background = _firstBrush;

			ParentSubtree();
			SetBackground();
			SetContainerBackground();
			if (!ValuesMatch())
				throw new InvalidOperationException("Resource propagation did not refresh the benchmark values.");
			ParentSubtree();
			SetBackground();
			SetContainerBackground();
		}

		string ResourceKey(int index) => "resource-" + (AppResourceCount - DynamicResourceCount + index);

		ContentView CreateView()
		{
			var view = new ContentView();
			for (var i = 0; i < _properties.Length; i++)
				view.SetDynamicResource(_properties[i], ResourceKey(i));
			return view;
		}

		[Benchmark]
		public void ParentSubtree()
		{
			_secondParent = !_secondParent;
			_subtree.Parent = _secondParent ? _secondHost : _firstHost;
		}

		[Benchmark]
		public void SetBackground()
		{
			_secondBackground = !_secondBackground;
			_backgroundHost.Background = _secondBackground ? _secondBrush : _firstBrush;
		}

		[Benchmark]
		public void SetContainerBackground()
		{
			_secondContainerBackground = !_secondContainerBackground;
			_container.Background = _secondContainerBackground ? _secondBrush : _firstBrush;
		}

		public bool ValuesMatch()
		{
			for (var i = 0; i < _properties.Length; i++)
			{
				foreach (var leaf in _leaves)
					if (!ReferenceEquals(leaf.GetValue(_properties[i]), i == 0 && _secondParent ? _secondValue : _firstValue))
						return false;
				if (!ReferenceEquals(_backgroundHost.GetValue(_properties[i]), _firstValue))
					return false;
				foreach (var child in _container.Children)
					if (!ReferenceEquals(((BindableObject)child).GetValue(_properties[i]), _firstValue))
						return false;
			}
			return ReferenceEquals(_backgroundHost.Background, _secondBackground ? _secondBrush : _firstBrush);
		}

		[GlobalCleanup]
		public void Cleanup() => Application.Current = _previousApplication;
	}
}
