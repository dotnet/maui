using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Internals;

namespace Microsoft.Maui.Benchmarks
{
	/// <summary>
	/// Measures the steady-state and creation costs of <see cref="TypedBinding{TSource, TProperty}"/>
	/// against INotifyPropertyChanged view models, which is what compiled bindings listen to in apps.
	/// </summary>
	[MemoryDiagnoser]
	public class TypedBindingScenarioBenchmarker
	{
		const int Iterations = 100;

		public class Vm : INotifyPropertyChanged
		{
			string _name = "name";
			Vm _child;

			public event PropertyChangedEventHandler PropertyChanged;

			public string Name
			{
				get => _name;
				set { _name = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name))); }
			}

			public Vm Child
			{
				get => _child;
				set { _child = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Child))); }
			}

			public ObservableCollection<Vm> Items { get; } = new ObservableCollection<Vm>();

			public void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
		}

		class Target : BindableObject
		{
			public static readonly BindableProperty TextProperty = BindableProperty.Create("Text", typeof(string), typeof(Target));
		}

		static Vm Chain(int depth)
		{
			var root = new Vm();
			var node = root;
			for (int i = 0; i < depth; i++)
				node = node.Child = new Vm { Name = "level" + (i + 1) };
			root.Items.Add(new Vm { Name = "item" });
			return root;
		}

		static TypedBinding<Vm, string> LeafBinding() => new(
			v => (v.Name, true),
			(v, s) => v.Name = s,
			new[] { Tuple.Create<Func<Vm, object>, string>(v => v, nameof(Vm.Name)) });

		static TypedBinding<Vm, string> ChildBinding() => new(
			v => (v.Child.Name, true),
			(v, s) => v.Child.Name = s,
			new[]
			{
				Tuple.Create<Func<Vm, object>, string>(v => v, nameof(Vm.Child)),
				Tuple.Create<Func<Vm, object>, string>(v => v.Child, nameof(Vm.Name)),
			});

		static TypedBinding<Vm, string> DeepBinding() => new(
			v => (v.Child.Child.Child.Child.Name, true),
			null,
			new[]
			{
				Tuple.Create<Func<Vm, object>, string>(v => v, nameof(Vm.Child)),
				Tuple.Create<Func<Vm, object>, string>(v => v.Child, nameof(Vm.Child)),
				Tuple.Create<Func<Vm, object>, string>(v => v.Child.Child, nameof(Vm.Child)),
				Tuple.Create<Func<Vm, object>, string>(v => v.Child.Child.Child, nameof(Vm.Child)),
				Tuple.Create<Func<Vm, object>, string>(v => v.Child.Child.Child.Child, nameof(Vm.Name)),
			});

		static TypedBinding<Vm, string> IndexerBinding() => new(
			v => (v.Items[0].Name, true),
			null,
			new[]
			{
				Tuple.Create<Func<Vm, object>, string>(v => v, nameof(Vm.Items)),
				Tuple.Create<Func<Vm, object>, string>(v => v.Items, "Item"),
				Tuple.Create<Func<Vm, object>, string>(v => v.Items, "Item[0]"),
				Tuple.Create<Func<Vm, object>, string>(v => v.Items[0], nameof(Vm.Name)),
			});

		Vm _source;
		Target _leafTarget, _childTarget, _deepTarget, _indexerTarget;
		Vm _otherChild;

		[GlobalSetup]
		public void Setup()
		{
			SynchronousDispatcherProvider.Register();
			_source = Chain(4);
			_otherChild = Chain(3);
			_leafTarget = Bind(LeafBinding(), BindingMode.OneWay);
			_childTarget = Bind(ChildBinding(), BindingMode.OneWay);
			_deepTarget = Bind(DeepBinding(), BindingMode.OneWay);
			_indexerTarget = Bind(IndexerBinding(), BindingMode.OneWay);
		}

		[GlobalCleanup]
		public void Cleanup() => SynchronousDispatcherProvider.Unregister();

		Target Bind(BindingBase binding, BindingMode mode)
		{
			binding.Mode = mode;
			var target = new Target { BindingContext = _source };
			target.SetBinding(Target.TextProperty, binding);
			return target;
		}

		[Benchmark]
		public void CreateApplyAndRemoveLeaf()
		{
			for (int i = 0; i < Iterations; i++)
				Bind(LeafBinding(), BindingMode.OneWay).RemoveBinding(Target.TextProperty);
		}

		[Benchmark]
		public void CreateApplyAndRemoveDeep()
		{
			for (int i = 0; i < Iterations; i++)
				Bind(DeepBinding(), BindingMode.OneWay).RemoveBinding(Target.TextProperty);
		}

		[Benchmark]
		public void CreateApplyAndRemoveTwoWayChild()
		{
			for (int i = 0; i < Iterations; i++)
				Bind(ChildBinding(), BindingMode.TwoWay).RemoveBinding(Target.TextProperty);
		}

		[Benchmark]
		public void CreateApplyAndRemoveOneTimeDeep()
		{
			for (int i = 0; i < Iterations; i++)
				Bind(DeepBinding(), BindingMode.OneTime).RemoveBinding(Target.TextProperty);
		}

		[Benchmark]
		public void LeafChange()
		{
			for (int i = 0; i < Iterations; i++)
				_source.Raise(nameof(Vm.Name));
		}

		[Benchmark]
		public void DeepLeafChange()
		{
			var leaf = _source.Child.Child.Child.Child;
			for (int i = 0; i < Iterations; i++)
				leaf.Raise(nameof(Vm.Name));
		}

		[Benchmark]
		public void IntermediateReplace()
		{
			var original = _source.Child;
			for (int i = 0; i < Iterations; i++)
				_source.Child = (i & 1) == 0 ? _otherChild : original;
			_source.Child = original;
		}

		[Benchmark]
		public void IndexerChange()
		{
			for (int i = 0; i < Iterations; i++)
				_source.Items[0] = new Vm { Name = "item" };
		}

		[Benchmark]
		public void ContextSwap()
		{
			var other = Chain(4);
			for (int i = 0; i < Iterations; i++)
				_deepTarget.BindingContext = (i & 1) == 0 ? other : _source;
			_deepTarget.BindingContext = _source;
		}
	}
}
