using System;
using System.ComponentModel;
using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Benchmarks
{
	// Intercepted SetBinding calls, whose getters return a value of the type of the target property or of another type.
	[MemoryDiagnoser]
	public class InterceptedSetBindingBenchmarker
	{
		public sealed class Vm : INotifyPropertyChanged
		{
			static readonly PropertyChangedEventArgs CountArgs = new(nameof(Count));
			static readonly PropertyChangedEventArgs NameArgs = new(nameof(Name));
			static readonly PropertyChangedEventArgs SwatchArgs = new(nameof(Swatch));
			int _count;
			string _name = "a";
			Color _swatch = Colors.Red;

			public int Count { get => _count; set { _count = value; PropertyChanged?.Invoke(this, CountArgs); } }
			public double Size { get; set; } = 1;
			public string Name { get => _name; set { _name = value; PropertyChanged?.Invoke(this, NameArgs); } }
			public Color Swatch { get => _swatch; set { _swatch = value; PropertyChanged?.Invoke(this, SwatchArgs); } }

			public event PropertyChangedEventHandler PropertyChanged;
		}

		// A property of this assembly: its initializer tells the type.
		public sealed class Gauge : View
		{
			public static readonly BindableProperty LevelProperty = BindableProperty.Create(nameof(Level), typeof(double), typeof(Gauge), 0d);
			public static readonly BindableProperty ValueProperty = BindableProperty.Create(nameof(Value), typeof(double), typeof(Gauge), 0d, BindingMode.TwoWay);
			public double Level { get => (double)GetValue(LevelProperty); set => SetValue(LevelProperty, value); }
			public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
		}

		sealed class BenchmarkDispatcher : IDispatcher
		{
			public bool IsDispatchRequired => false;
			public int ManagedThreadId => Environment.CurrentManagedThreadId;
			public bool Dispatch(Action action) { action(); return true; }
			public bool DispatchDelayed(TimeSpan delay, Action action) { action(); return true; }
			public IDispatcherTimer CreateTimer() => throw new NotImplementedException();
		}

		sealed class BenchmarkDispatcherProvider : IDispatcherProvider
		{
			readonly BenchmarkDispatcher _dispatcher = new();
			public IDispatcher GetForCurrentThread() => _dispatcher;
		}

		static readonly string[] Names = CreateNames();
		static readonly Color[] Swatches = { Colors.Red, Colors.Green, Colors.Blue, Colors.Yellow };
		int _counter;

		readonly Vm _applyVm = new();
		Label _label;
		Entry _entry;
		Border _border;
		Gauge _gauge;

		Vm _textVm, _countTextVm, _rotationVm, _strokeVm, _levelVm, _entryCountVm;
		Entry _countEntry;
		Gauge _valueGauge;

		// The bindings hold their targets weakly: the targets are kept here so that the updates reach them.
		readonly System.Collections.Generic.List<BindableObject> _boundTargets = new();

		T Keep<T>(T target) where T : BindableObject
		{
			_boundTargets.Add(target);
			return target;
		}

		static string[] CreateNames()
		{
			var names = new string[64];
			for (int i = 0; i < names.Length; i++)
				names[i] = i.ToString();
			return names;
		}

		[GlobalSetup]
		public void Setup()
		{
			DispatcherProvider.SetCurrent(new BenchmarkDispatcherProvider());
			_label = new Label { BindingContext = _applyVm };
			_entry = new Entry { BindingContext = _applyVm };
			_border = new Border { BindingContext = _applyVm };
			_gauge = new Gauge { BindingContext = _applyVm };

			_textVm = new Vm();
			Keep(new Label { BindingContext = _textVm }).SetBinding(Label.TextProperty, static (Vm vm) => vm.Name);
			_countTextVm = new Vm();
			Keep(new Label { BindingContext = _countTextVm }).SetBinding(Label.TextProperty, static (Vm vm) => vm.Count);
			_rotationVm = new Vm();
			Keep(new Label { BindingContext = _rotationVm }).SetBinding(VisualElement.RotationProperty, static (Vm vm) => vm.Count);
			_strokeVm = new Vm();
			Keep(new Border { BindingContext = _strokeVm }).SetBinding(Border.StrokeProperty, static (Vm vm) => vm.Swatch);
			_levelVm = new Vm();
			Keep(new Gauge { BindingContext = _levelVm }).SetBinding(Gauge.LevelProperty, static (Vm vm) => vm.Count);

			// TwoWay bindings that convert the value of the target back to the source.
			_entryCountVm = new Vm();
			_countEntry = Keep(new Entry { BindingContext = _entryCountVm });
			_countEntry.SetBinding(Entry.TextProperty, static (Vm vm) => vm.Count);
			_valueGauge = Keep(new Gauge { BindingContext = new Vm() });
			_valueGauge.SetBinding(Gauge.ValueProperty, static (Vm vm) => vm.Count);
		}

		[GlobalCleanup]
		public void Cleanup() => DispatcherProvider.SetCurrent(null);

		// Creating and applying a binding.
		[Benchmark]
		public void Apply_LabelText_String()
		{
			_label.SetBinding(Label.TextProperty, static (Vm vm) => vm.Name);
			_label.RemoveBinding(Label.TextProperty);
		}

		[Benchmark]
		public void Apply_LabelText_Int()
		{
			_label.SetBinding(Label.TextProperty, static (Vm vm) => vm.Count);
			_label.RemoveBinding(Label.TextProperty);
		}

		[Benchmark]
		public void Apply_Rotation_Int()
		{
			_label.SetBinding(VisualElement.RotationProperty, static (Vm vm) => vm.Count);
			_label.RemoveBinding(VisualElement.RotationProperty);
		}

		[Benchmark]
		public void Apply_BorderStroke_Color()
		{
			_border.SetBinding(Border.StrokeProperty, static (Vm vm) => vm.Swatch);
			_border.RemoveBinding(Border.StrokeProperty);
		}

		[Benchmark]
		public void Apply_EntryText_TwoWay()
		{
			_entry.SetBinding(Entry.TextProperty, static (Vm vm) => vm.Name);
			_entry.RemoveBinding(Entry.TextProperty);
		}

		[Benchmark]
		public void Apply_UserDouble_Int()
		{
			_gauge.SetBinding(Gauge.LevelProperty, static (Vm vm) => vm.Count);
			_gauge.RemoveBinding(Gauge.LevelProperty);
		}

		[Benchmark]
		public void Apply_UserDouble_Double()
		{
			_gauge.SetBinding(Gauge.LevelProperty, static (Vm vm) => vm.Size);
			_gauge.RemoveBinding(Gauge.LevelProperty);
		}

		// A change of the source updating the target.
		[Benchmark] public void Update_LabelText_String() => _textVm.Name = Names[++_counter & 63];
		[Benchmark] public void Update_LabelText_Int() => _countTextVm.Count = ++_counter;
		[Benchmark] public void Update_Rotation_Int() => _rotationVm.Count = ++_counter;
		[Benchmark] public void Update_BorderStroke_Color() => _strokeVm.Swatch = Swatches[++_counter & 3];
		[Benchmark] public void Update_UserDouble_Int() => _levelVm.Count = ++_counter;
		[Benchmark] public void Update_EntryText_Int_TwoWay() => _entryCountVm.Count = ++_counter;

		// A change of the target updating the source, which updates the target again.
		[Benchmark] public void WriteBack_EntryText_Int() => _countEntry.Text = Names[++_counter & 63];
		[Benchmark] public void WriteBack_UserDouble_Int() => _valueGauge.Value = ++_counter & 63;
	}
}
