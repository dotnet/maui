using System;
using System.ComponentModel;
using Microsoft.Maui.Controls.Internals;
using System.Globalization;
using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;

namespace Microsoft.Maui.Handlers.Benchmarks
{
	/// <summary>
	/// Object-based SetValue/GetValue on properties created with the non-generic <see cref="BindableProperty.Create"/>.
	/// Compiles against any MAUI version, so it measures the legacy path before and after typed storage.
	/// </summary>
	[MemoryDiagnoser]
	public class BindablePropertyLegacyBenchmarker
	{
		internal const int Iterations = 1_000;

		internal static readonly string[] Strings = { "alpha", "beta" };
		internal static readonly Animal[] Animals = { new Dog("Rex"), new Dog("Fido") };

		[TypeConverter(typeof(AnimalTypeConverter))]
		public class Animal
		{
			public Animal(string name) => Name = name;
			public string Name { get; }
		}

		public sealed class Dog : Animal
		{
			public Dog(string name) : base(name) { }
		}

		public sealed class AnimalTypeConverter : TypeConverter
		{
			public override bool CanConvertFrom(ITypeDescriptorContext context, Type sourceType) => sourceType == typeof(string);
			public override object ConvertFrom(ITypeDescriptorContext context, CultureInfo culture, object value) => new Dog((string)value);
		}

		class Target : BindableObject
		{
			public static readonly BindableProperty DoubleProperty = BindableProperty.Create(nameof(Double), typeof(double), typeof(Target), 0d);
			public static readonly BindableProperty BoolProperty = BindableProperty.Create(nameof(Bool), typeof(bool), typeof(Target), false);
			public static readonly BindableProperty StringProperty = BindableProperty.Create(nameof(String), typeof(string), typeof(Target), null);
			public static readonly BindableProperty AnimalProperty = BindableProperty.Create(nameof(Animal), typeof(Animal), typeof(Target), null);

			public double Double { get => (double)GetValue(DoubleProperty); set => SetValue(DoubleProperty, value); }
			public bool Bool { get => (bool)GetValue(BoolProperty); set => SetValue(BoolProperty, value); }
			public string String { get => (string)GetValue(StringProperty); set => SetValue(StringProperty, value); }
			public Animal Animal { get => (Animal)GetValue(AnimalProperty); set => SetValue(AnimalProperty, value); }
		}

		public sealed class NumberSource : INotifyPropertyChanged
		{
			double _number;
			public double Number
			{
				get => _number;
				set { _number = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Number))); }
			}

			public event PropertyChangedEventHandler PropertyChanged;
		}

		// What XamlC/SourceGen emit for {Binding Number} with x:DataType.
		internal static TypedBinding<NumberSource, double> CompiledNumberBinding() =>
			new(s => (s.Number, true), (s, v) => s.Number = v, new[] { new Tuple<Func<NumberSource, object>, string>(s => s, nameof(NumberSource.Number)) });

		Target _target;
		Target _boundTarget;
		NumberSource _source;
		Label _label;

		[GlobalSetup]
		public void Setup()
		{
			_target = new Target { Double = 1, Bool = true, String = "x", Animal = Animals[0] };
			_label = new Label();
			_source = new NumberSource();
			_boundTarget = new Target { BindingContext = _source };
			_boundTarget.SetBinding(Target.DoubleProperty, CompiledNumberBinding());
		}

		[Benchmark]
		public double Double_CompiledBinding_SourceToTarget()
		{
			double sum = 0;
			for (int i = 0; i < Iterations; i++)
			{
				_source.Number = i;
				sum += _boundTarget.Double;
			}
			return sum;
		}

		[Benchmark]
		public double Label_Opacity_IsVisible_SetGet()
		{
			double sum = 0;
			for (int i = 0; i < Iterations; i++)
			{
				_label.Opacity = (i & 1) == 0 ? 0.5 : 1.0;
				_label.IsVisible = (i & 1) == 0;
				sum += _label.Opacity + (_label.IsVisible ? 1 : 0);
			}
			return sum;
		}

		[Benchmark]
		public double Double_SetGet()
		{
			double sum = 0;
			for (int i = 0; i < Iterations; i++)
			{
				_target.Double = i;
				sum += _target.Double;
			}
			return sum;
		}

		[Benchmark]
		public int Bool_SetGet()
		{
			int count = 0;
			for (int i = 0; i < Iterations; i++)
			{
				_target.Bool = (i & 1) == 0;
				if (_target.Bool)
					count++;
			}
			return count;
		}

		[Benchmark]
		public int String_SetGet()
		{
			int length = 0;
			for (int i = 0; i < Iterations; i++)
			{
				_target.String = Strings[i & 1];
				length += _target.String.Length;
			}
			return length;
		}

		[Benchmark]
		public int DerivedReference_SetGet()
		{
			int length = 0;
			for (int i = 0; i < Iterations; i++)
			{
				_target.Animal = Animals[i & 1];
				length += _target.Animal.Name.Length;
			}
			return length;
		}

		[Benchmark]
		public double Double_Get()
		{
			double sum = 0;
			for (int i = 0; i < Iterations; i++)
				sum += _target.Double;
			return sum;
		}

		[Benchmark]
		public int Bool_Get()
		{
			int count = 0;
			for (int i = 0; i < Iterations; i++)
				if (_target.Bool)
					count++;
			return count;
		}
	}
}
