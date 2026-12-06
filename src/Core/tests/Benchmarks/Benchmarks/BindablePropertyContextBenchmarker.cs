using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Handlers.Benchmarks
{
	/// <summary>
	/// The per-property storage of a <see cref="BindableObject"/>: creating contexts, the rare paths that moved to a side
	/// object (bindings), and the framework's own writes that no longer store one (frame, IsEnabled refresh, navigation).
	/// </summary>
	[MemoryDiagnoser]
	public class BindablePropertyContextBenchmarker
	{
		const int Iterations = 1000;

		static readonly BindableProperty<double> DoubleProperty = BindableProperty<double>.Create("Double", typeof(BindablePropertyContextBenchmarker));
		static readonly BindableProperty ObjectProperty = BindableProperty.Create("Object", typeof(object), typeof(BindablePropertyContextBenchmarker));

		class Target : BindableObject
		{
		}

		class Source
		{
			public double Value { get; set; } = 1;
		}

		VisualElement _element;
		Label _label;
		Target _target;
		StackLayout _parent;
		Label _child;
		Binding _binding;

		[GlobalSetup]
		public void Setup()
		{
			Microsoft.Maui.Dispatching.DispatcherProvider.SetCurrent(new BindablePropertyLegacyBenchmarker.InlineDispatcherProvider());
			_element = new VisualElement { Frame = new Rect(0, 0, 10, 10) };
			_label = new Label();
			_target = new Target();
			_target.SetValue(DoubleProperty, 1d);
			_target.SetValue(ObjectProperty, "x");
			_parent = new StackLayout();
			_child = new Label();
			_binding = new Binding(nameof(Source.Value), source: new Source());
		}

		/// <summary>A new object, two properties set: the cost of creating contexts.</summary>
		[Benchmark]
		public object CreateObjectAndSetTwoProperties()
		{
			var target = new Target();
			target.SetValue(DoubleProperty, 2d);
			target.SetValue(ObjectProperty, "y");
			return target;
		}

		[Benchmark]
		public Label CreateLabel() => new Label { Text = "Hello", FontSize = 14 };

		/// <summary>Layout moving an element: X and Width change every time.</summary>
		[Benchmark]
		public double FrameUpdate()
		{
			double sum = 0;
			for (int i = 0; i < Iterations; i++)
			{
				_element.Frame = new Rect(i & 1, 0, 10 + (i & 1), 10);
				sum += _element.Width + _element.X;
			}
			return sum;
		}

		[Benchmark]
		public double FrameRead()
		{
			double sum = 0;
			for (int i = 0; i < Iterations; i++)
				sum += _element.X + _element.Y + _element.Width + _element.Height;
			return sum;
		}

		[Benchmark]
		public object FrameReadThroughObjectApi() => _element.GetValue(VisualElement.WidthProperty);

		/// <summary>Reparenting: refreshes IsEnabled and InputTransparent and the navigation proxy.</summary>
		[Benchmark]
		public void AddAndRemoveChild()
		{
			_parent.Add(_child);
			_parent.Remove(_child);
		}

		[Benchmark]
		public double TypedGetSet()
		{
			double sum = 0;
			for (int i = 0; i < Iterations; i++)
			{
				_target.SetValue(DoubleProperty, i);
				sum += _target.GetValue(DoubleProperty);
			}
			return sum;
		}

		[Benchmark]
		public int ObjectGetSet()
		{
			int count = 0;
			for (int i = 0; i < Iterations; i++)
			{
				_target.SetValue(ObjectProperty, (i & 1) == 0 ? "a" : "b");
				if (ReferenceEquals(_target.GetValue(ObjectProperty), "a"))
					count++;
			}
			return count;
		}

		/// <summary>Bindings live in the side object now.</summary>
		[Benchmark]
		public void SetAndRemoveBinding()
		{
			_label.SetBinding(Label.FontSizeProperty, _binding);
			_label.RemoveBinding(Label.FontSizeProperty);
		}
	}
}
