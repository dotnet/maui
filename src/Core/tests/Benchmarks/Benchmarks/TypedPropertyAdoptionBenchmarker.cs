using System;
using System.ComponentModel;
using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Handlers.Benchmarks
{
	/// <summary>
	/// Built-in properties that move to typed storage when <see cref="BindableProperty{T}"/> is adopted across Controls,
	/// read and written the way existing code does: CLR accessors, the object API (compiled XAML, styles, toolkits),
	/// classic reflection bindings and PropertyChanged observers. Uses only APIs that exist before and after adoption.
	/// </summary>
	[MemoryDiagnoser]
	public class TypedPropertyAdoptionBenchmarker
	{
		const int Iterations = 1_000;

		static readonly object Half = 0.5, One = 1.0, Two = 2, Three = 3, Start = TextAlignment.Start, End = TextAlignment.End;

		public sealed class NumberSource : INotifyPropertyChanged
		{
			static readonly PropertyChangedEventArgs NumberChangedArgs = new(nameof(Number));
			double _number;

			public double Number
			{
				get => _number;
				set
				{
					if (_number == value)
						return;
					_number = value;
					PropertyChanged?.Invoke(this, NumberChangedArgs);
				}
			}

			public event PropertyChangedEventHandler PropertyChanged;
		}

		Label _label;
		Label _readLabel;
		Label _observedLabel;
		Slider _boundSlider;
		Slider _twoWaySlider;
		NumberSource _source;
		NumberSource _twoWaySource;
		Style _style;
		double _observed;

		[GlobalSetup]
		public void Setup()
		{
			DispatcherProvider.SetCurrent(new BindablePropertyLegacyBenchmarker.InlineDispatcherProvider());
			_label = new Label();
			_readLabel = new Label
			{
				LineHeight = 1.5,
				MaxLines = 4,
				HorizontalTextAlignment = TextAlignment.Center,
				CharacterSpacing = 0.5,
			};

			_observedLabel = new Label();
			_observedLabel.PropertyChanged += (sender, e) =>
			{
				// What a behavior or a toolkit handler does: react to the name, read through the object API.
				if (e.PropertyName == Label.LineHeightProperty.PropertyName)
					_observed += (double)((BindableObject)sender).GetValue(Label.LineHeightProperty);
				else if (e.PropertyName == Label.MaxLinesProperty.PropertyName)
					_observed += (int)((BindableObject)sender).GetValue(Label.MaxLinesProperty);
			};

			_source = new NumberSource();
			_boundSlider = new Slider { Maximum = 2 * Iterations, BindingContext = _source };
			_boundSlider.SetBinding(Slider.ValueProperty, new Binding(nameof(NumberSource.Number), BindingMode.OneWay));

			_twoWaySource = new NumberSource();
			_twoWaySlider = new Slider { Maximum = 2 * Iterations, BindingContext = _twoWaySource };
			_twoWaySlider.SetBinding(Slider.ValueProperty, new Binding(nameof(NumberSource.Number), BindingMode.TwoWay));

			_style = new Style(typeof(Label))
			{
				Setters =
				{
					new Setter { Property = Label.LineHeightProperty, Value = 1.5 },
					new Setter { Property = Label.CharacterSpacingProperty, Value = 0.5 },
					new Setter { Property = Label.MaxLinesProperty, Value = 2 },
					new Setter { Property = Label.HorizontalTextAlignmentProperty, Value = TextAlignment.Center },
					new Setter { Property = Label.TextColorProperty, Value = Colors.Red },
				}
			};
		}

		[Benchmark(Baseline = true)]
		public double ClrAccessors_SetGet()
		{
			double sum = 0;
			for (int i = 0; i < Iterations; i++)
			{
				bool even = (i & 1) == 0;
				_label.LineHeight = even ? 0.5 : 1.0;
				_label.MaxLines = even ? 2 : 3;
				_label.HorizontalTextAlignment = even ? TextAlignment.Start : TextAlignment.End;
				_label.TextColor = even ? Colors.Red : Colors.Blue;
				sum += _label.LineHeight + _label.MaxLines + (int)_label.HorizontalTextAlignment + _label.TextColor.Red;
			}
			return sum;
		}

		[Benchmark]
		public double ObjectApi_SetGet()
		{
			double sum = 0;
			for (int i = 0; i < Iterations; i++)
			{
				bool even = (i & 1) == 0;
				_label.SetValue(Label.LineHeightProperty, even ? Half : One);
				_label.SetValue(Label.MaxLinesProperty, even ? Two : Three);
				_label.SetValue(Label.HorizontalTextAlignmentProperty, even ? Start : End);
				_label.SetValue(Label.TextColorProperty, even ? Colors.Red : Colors.Blue);
				sum += (double)_label.GetValue(Label.LineHeightProperty) + (int)_label.GetValue(Label.MaxLinesProperty)
					+ (int)(TextAlignment)_label.GetValue(Label.HorizontalTextAlignmentProperty) + ((Color)_label.GetValue(Label.TextColorProperty)).Red;
			}
			return sum;
		}

		// Reads only: the value-type reads box on every call once the storage is typed.
		[Benchmark]
		public double ObjectApi_Get()
		{
			double sum = 0;
			for (int i = 0; i < Iterations; i++)
			{
				sum += (double)_readLabel.GetValue(Label.LineHeightProperty) + (int)_readLabel.GetValue(Label.MaxLinesProperty)
					+ (int)(TextAlignment)_readLabel.GetValue(Label.HorizontalTextAlignmentProperty) + (double)_readLabel.GetValue(Label.CharacterSpacingProperty);
			}
			return sum;
		}

		[Benchmark]
		public double ClassicBinding_SourceToTarget()
		{
			double sum = 0;
			for (int i = 0; i < Iterations; i++)
			{
				_source.Number = i + 1;
				sum += _boundSlider.Value;
			}
			_source.Number = 0;
			return sum;
		}

		[Benchmark]
		public double ClassicBinding_TwoWay_TargetToSource()
		{
			double sum = 0;
			for (int i = 0; i < Iterations; i++)
			{
				_twoWaySlider.Value = i + 1;
				sum += _twoWaySource.Number;
			}
			_twoWaySlider.Value = 0;
			return sum;
		}

		[Benchmark]
		public double PropertyChanged_ObjectApiObserver()
		{
			_observed = 0;
			for (int i = 0; i < Iterations; i++)
			{
				bool even = (i & 1) == 0;
				_observedLabel.LineHeight = even ? 0.5 : 1.0;
				_observedLabel.MaxLines = even ? 2 : 3;
			}
			return _observed;
		}

		[Benchmark(OperationsPerInvoke = 100)]
		public double Style_Apply()
		{
			double sum = 0;
			for (int i = 0; i < 100; i++)
			{
				var label = new Label { Style = _style };
				sum += label.LineHeight + label.MaxLines;
			}
			return sum;
		}
	}
}
