using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;
using static Microsoft.Maui.Handlers.Benchmarks.BindablePropertyLegacyBenchmarker;

namespace Microsoft.Maui.Handlers.Benchmarks
{
	/// <summary>
	/// Properties created with <see cref="BindableProperty{T}"/>: the typed API, and the object API that existing
	/// (precompiled) callers keep using against the same properties.
	/// </summary>
	[MemoryDiagnoser]
	public class TypedBindablePropertyBenchmarker
	{
		class Target : BindableObject
		{
			public static readonly BindableProperty<double> DoubleProperty = BindableProperty<double>.Create(nameof(Double), typeof(Target));
			public static readonly BindableProperty<bool> BoolProperty = BindableProperty<bool>.Create(nameof(Bool), typeof(Target));
			public static readonly BindableProperty<string> StringProperty = BindableProperty<string>.Create(nameof(String), typeof(Target));
			public static readonly BindableProperty<Animal> AnimalProperty = BindableProperty<Animal>.Create(nameof(Animal), typeof(Target));

			public double Double { get => GetValue(DoubleProperty); set => SetValue(DoubleProperty, value); }
			public bool Bool { get => GetValue(BoolProperty); set => SetValue(BoolProperty, value); }
			public string String { get => GetValue(StringProperty); set => SetValue(StringProperty, value); }
			public Animal Animal { get => GetValue(AnimalProperty); set => SetValue(AnimalProperty, value); }

			// What a binary compiled against the object API does with the same property.
			public double ObjDouble { get => (double)GetValue((BindableProperty)DoubleProperty); set => SetValue((BindableProperty)DoubleProperty, (object)value); }
			public bool ObjBool { get => (bool)GetValue((BindableProperty)BoolProperty); set => SetValue((BindableProperty)BoolProperty, (object)value); }
			public string ObjString { get => (string)GetValue((BindableProperty)StringProperty); set => SetValue((BindableProperty)StringProperty, (object)value); }
			public Animal ObjAnimal { get => (Animal)GetValue((BindableProperty)AnimalProperty); set => SetValue((BindableProperty)AnimalProperty, (object)value); }
		}

		Target _target;
		Target _boundTarget;
		NumberSource _source;

		[GlobalSetup]
		public void Setup()
		{
			Microsoft.Maui.Dispatching.DispatcherProvider.SetCurrent(new BindablePropertyLegacyBenchmarker.InlineDispatcherProvider());
			_target = new Target { Double = 1, Bool = true, String = "x", Animal = Animals[0] };
			_source = new NumberSource();
			_boundTarget = new Target { BindingContext = _source };
			_boundTarget.SetBinding(Target.DoubleProperty, CompiledNumberBinding());
		}

		[Benchmark]
		public double Double_CompiledBinding_SourceToTarget()
		{
			double sum = 0;
			for (int i = 0; i < Iterations; i++) { _source.Number = i; sum += _boundTarget.Double; }
			return sum;
		}

		[Benchmark]
		public double Double_SetGet()
		{
			double sum = 0;
			for (int i = 0; i < Iterations; i++) { _target.Double = i; sum += _target.Double; }
			return sum;
		}

		[Benchmark]
		public int Bool_SetGet()
		{
			int count = 0;
			for (int i = 0; i < Iterations; i++) { _target.Bool = (i & 1) == 0; if (_target.Bool) count++; }
			return count;
		}

		[Benchmark]
		public int String_SetGet()
		{
			int length = 0;
			for (int i = 0; i < Iterations; i++) { _target.String = Strings[i & 1]; length += _target.String.Length; }
			return length;
		}

		[Benchmark]
		public int DerivedReference_SetGet()
		{
			int length = 0;
			for (int i = 0; i < Iterations; i++) { _target.Animal = Animals[i & 1]; length += _target.Animal.Name.Length; }
			return length;
		}

		[Benchmark]
		public double Double_Get()
		{
			double sum = 0;
			for (int i = 0; i < Iterations; i++) sum += _target.Double;
			return sum;
		}

		[Benchmark]
		public int Bool_Get()
		{
			int count = 0;
			for (int i = 0; i < Iterations; i++) if (_target.Bool) count++;
			return count;
		}

		[Benchmark]
		public double ObjectApi_Double_SetGet()
		{
			double sum = 0;
			for (int i = 0; i < Iterations; i++) { _target.ObjDouble = i; sum += _target.ObjDouble; }
			return sum;
		}

		[Benchmark]
		public int ObjectApi_Bool_SetGet()
		{
			int count = 0;
			for (int i = 0; i < Iterations; i++) { _target.ObjBool = (i & 1) == 0; if (_target.ObjBool) count++; }
			return count;
		}

		[Benchmark]
		public int ObjectApi_DerivedReference_SetGet()
		{
			int length = 0;
			for (int i = 0; i < Iterations; i++) { _target.ObjAnimal = Animals[i & 1]; length += _target.ObjAnimal.Name.Length; }
			return length;
		}

		[Benchmark]
		public double ObjectApi_Double_Get()
		{
			double sum = 0;
			for (int i = 0; i < Iterations; i++) sum += _target.ObjDouble;
			return sum;
		}
	}
}
