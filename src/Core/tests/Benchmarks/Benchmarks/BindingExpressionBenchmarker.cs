using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;

namespace Microsoft.Maui.Benchmarks
{
	[MemoryDiagnoser]
	public class BindingExpressionBenchmarker
	{
		const int Iterations = 100;
		Source _source;
		Source _indexedSource;
		Entry _writeTarget;
		Entry _indexedWriteTarget;
		Label _contextTarget;
		Label _indexTarget;
		Source _parentSource;
		Label _childTarget;
		Label _applyTarget;
		Label _contextChangeTarget;
		readonly Source[] _parents = { new() { Child = new() { Value = "value" } }, new() { Child = new() { Value = "value" } } };
		readonly Source[] _children = { new() { Value = "value" }, new() { Value = "value" } };
		readonly object[] _contexts = { new(), new() };

		[GlobalSetup]
		public void Setup()
		{
			SynchronousDispatcherProvider.Register();
			_source = new Source();
			_indexedSource = new Source();
			_contextTarget = new Label();
			_contextTarget.SetBinding(Label.TextProperty, new Binding(nameof(Source.Value), source: _source));
			_indexTarget = new Label();
			_indexTarget.SetBinding(Label.TextProperty, new Binding("[0]", source: _indexedSource));
			_writeTarget = new Entry();
			_writeTarget.SetBinding(Entry.TextProperty, new Binding(nameof(Source.Value), BindingMode.TwoWay, source: new Source()));
			_indexedWriteTarget = new Entry();
			_indexedWriteTarget.SetBinding(Entry.TextProperty, new Binding("[0]", BindingMode.TwoWay, source: new Source()));
			_parentSource = new Source { Child = _children[0] };
			_childTarget = new Label();
			_childTarget.SetBinding(Label.TextProperty, new Binding("Child.Value", source: _parentSource));
			_applyTarget = new Label();
			_contextChangeTarget = new Label();
			_contextChangeTarget.SetBinding(Label.TextProperty, new Binding("Child.Value"));
		}

		[GlobalCleanup]
		public void Cleanup() => SynchronousDispatcherProvider.Unregister();

		[Benchmark(OperationsPerInvoke = Iterations)]
		public void ChangeSourceBindingContext()
		{
			for (int i = 0; i < Iterations; i++)
				BindableObject.SetInheritedBindingContext(_source, _contexts[i & 1]);
		}

		[Benchmark(OperationsPerInvoke = Iterations)]
		public void SetAndRemoveBinding()
		{
			for (int i = 0; i < Iterations; i++)
			{
				_applyTarget.SetBinding(Label.TextProperty, new Binding(nameof(Source.Value), source: _source));
				_applyTarget.RemoveBinding(Label.TextProperty);
			}
		}

		[Benchmark(OperationsPerInvoke = Iterations)]
		public void SetAndRemoveNestedBinding()
		{
			for (int i = 0; i < Iterations; i++)
			{
				_applyTarget.SetBinding(Label.TextProperty, new Binding("Child.Value", source: _parentSource));
				_applyTarget.RemoveBinding(Label.TextProperty);
			}
		}

		[Benchmark(OperationsPerInvoke = Iterations)]
		public void ChangeTargetBindingContext()
		{
			for (int i = 0; i < Iterations; i++)
				_contextChangeTarget.BindingContext = _parents[i & 1];
		}

		[Benchmark(OperationsPerInvoke = Iterations)]
		public void ChangeIntermediateSource()
		{
			for (int i = 0; i < Iterations; i++)
			{
				_parentSource.Child = _children[i & 1];
				_parentSource.Raise(nameof(Source.Child));
			}
		}

		[Benchmark(OperationsPerInvoke = Iterations)]
		public void NotifyMatchingIndex()
		{
			for (int i = 0; i < Iterations; i++)
				_indexedSource.Raise("Item[0]");
		}

		[Benchmark(OperationsPerInvoke = Iterations)]
		public void NotifyUnrelatedIndex()
		{
			for (int i = 0; i < Iterations; i++)
				_indexedSource.Raise("Item[1]");
		}

		[Benchmark(OperationsPerInvoke = Iterations)]
		public void WriteBackEntryText()
		{
			for (int i = 0; i < Iterations; i++)
				_writeTarget.Text = (i & 1) == 0 ? "a" : "b";
		}

		[Benchmark(OperationsPerInvoke = Iterations)]
		public void WriteBackIndexedEntryText()
		{
			for (int i = 0; i < Iterations; i++)
				_indexedWriteTarget.Text = (i & 1) == 0 ? "a" : "b";
		}

		sealed class Source : BindableObject
		{
			readonly string[] _values = new string[2];

			public string Value { get; set; }

			public Source Child { get; set; }

			public string this[int index]
			{
				get => _values[index];
				set => _values[index] = value;
			}

			public void Raise(string propertyName) => OnPropertyChanged(propertyName);
		}
	}
}
