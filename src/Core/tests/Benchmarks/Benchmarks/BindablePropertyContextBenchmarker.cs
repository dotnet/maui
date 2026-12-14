using System.ComponentModel;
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

		class NotifyingSource : INotifyPropertyChanged
		{
			double _value = 1;

			public double Value
			{
				get => _value;
				set
				{
					_value = value;
					PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
				}
			}

			public event PropertyChangedEventHandler PropertyChanged;
		}

		VisualElement _element;
		Label _label;
		Label _busyLabel;
		Target _target;
		StackLayout _parent;
		Label _child;
		Binding _binding;
		Label _boundLabel;
		Label _busyBoundLabel;
		NotifyingSource _notifyingSource;
		Label _contextLabel;
		NotifyingSource _contextA;
		NotifyingSource _contextB;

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
			// An element holding a few dozen contexts; the measured reads hit early, late and absent properties.
			_busyLabel = new Label
			{
				Text = "Hello",
				FontSize = 14,
				TextColor = Colors.Red,
				BackgroundColor = Colors.Blue,
				Padding = new Thickness(1),
				Margin = new Thickness(2),
				LineHeight = 1.2,
				MaxLines = 2,
				HorizontalTextAlignment = TextAlignment.Center,
				VerticalTextAlignment = TextAlignment.Center,
				Opacity = 0.5,
				Rotation = 1,
				Scale = 2,
				TranslationX = 1,
				TranslationY = 1,
				AnchorX = 0.1,
				AnchorY = 0.1,
				MinimumWidthRequest = 1,
				MinimumHeightRequest = 1,
				WidthRequest = 100,
				HeightRequest = 20,
				IsVisible = true,
				InputTransparent = false,
				AutomationId = "a",
				ClassId = "c",
				StyleId = "s",
				FontFamily = "f",
				CharacterSpacing = 1,
				HorizontalOptions = LayoutOptions.Center,
			};
			_ = _busyLabel.LineBreakMode;
			_ = _busyLabel.TextDecorations;
			_ = _busyLabel.TextTransform;
			_ = _busyLabel.FlowDirection;
			_binding = new Binding(nameof(Source.Value), source: new Source());

			_notifyingSource = new NotifyingSource();
			_boundLabel = new Label();
			_boundLabel.SetBinding(Label.FontSizeProperty, new Binding(nameof(NotifyingSource.Value), source: _notifyingSource));
			_busyBoundLabel = new Label();
			CopyBusyValues(_busyBoundLabel);
			_busyBoundLabel.SetBinding(Label.CharacterSpacingProperty, new Binding(nameof(NotifyingSource.Value), source: _notifyingSource));

			// Context-relative bindings, re-applied whenever the BindingContext changes.
			_contextA = new NotifyingSource { Value = 1 };
			_contextB = new NotifyingSource { Value = 2 };
			_contextLabel = new Label();
			_contextLabel.SetBinding(Label.FontSizeProperty, nameof(NotifyingSource.Value));
			_contextLabel.SetBinding(Label.CharacterSpacingProperty, nameof(NotifyingSource.Value));
			_contextLabel.SetBinding(Label.LineHeightProperty, nameof(NotifyingSource.Value));
			_contextLabel.SetBinding(VisualElement.OpacityProperty, nameof(NotifyingSource.Value));
		}

		void CopyBusyValues(Label label)
		{
			foreach (var property in new BindableProperty[]
			{
				Label.TextProperty, Label.FontSizeProperty, Label.TextColorProperty, VisualElement.BackgroundColorProperty,
				Label.PaddingProperty, View.MarginProperty, Label.LineHeightProperty, Label.MaxLinesProperty,
				Label.HorizontalTextAlignmentProperty, Label.VerticalTextAlignmentProperty, VisualElement.OpacityProperty,
				VisualElement.RotationProperty, VisualElement.ScaleProperty, VisualElement.TranslationXProperty,
				VisualElement.TranslationYProperty, VisualElement.AnchorXProperty, VisualElement.AnchorYProperty,
				VisualElement.MinimumWidthRequestProperty, VisualElement.MinimumHeightRequestProperty,
				VisualElement.WidthRequestProperty, VisualElement.HeightRequestProperty, Element.AutomationIdProperty,
				Element.ClassIdProperty, Label.FontFamilyProperty, View.HorizontalOptionsProperty,
			})
			{
				label.SetValue(property, _busyLabel.GetValue(property));
			}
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

		/// <summary>Reads from an element holding a few dozen contexts.</summary>
		[Benchmark]
		public double ReadFromBusyElement()
		{
			double sum = 0;
			var label = _busyLabel;
			for (int i = 0; i < Iterations; i++)
				sum += label.FontSize + label.CharacterSpacing + label.Opacity + label.MaxLines + (int)label.FlowDirection + label.ScaleX;
			return sum;
		}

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

		/// <summary>Setting and removing a binding on an element whose store has spilled to the hash index.</summary>
		[Benchmark]
		public void SetAndRemoveBindingOnBusyElement()
		{
			_busyLabel.SetBinding(Label.FontSizeProperty, _binding);
			_busyLabel.RemoveBinding(Label.FontSizeProperty);
		}

		/// <summary>A source property change pushed through the binding: finds the target's context and writes the value.</summary>
		[Benchmark]
		public double BindingSourceUpdate()
		{
			double sum = 0;
			for (int i = 0; i < Iterations; i++)
			{
				_notifyingSource.Value = i;
				sum += _boundLabel.FontSize + _busyBoundLabel.CharacterSpacing;
			}
			return sum;
		}

		/// <summary>Reads of bound properties, which resolve the context that also holds the binding.</summary>
		[Benchmark]
		public double ReadBoundProperties()
		{
			double sum = 0;
			for (int i = 0; i < Iterations; i++)
				sum += _boundLabel.FontSize + _busyBoundLabel.CharacterSpacing;
			return sum;
		}

		/// <summary>A BindingContext change re-applies every stored binding.</summary>
		[Benchmark]
		public double ChangeBindingContext()
		{
			_contextLabel.BindingContext = _contextA;
			_contextLabel.BindingContext = _contextB;
			return _contextLabel.FontSize;
		}
	}
}
