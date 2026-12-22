// The C# generator creates a slim binding for a path like r.Mid.Leaf.Text only when the nullable analysis knows the
// intermediate objects aren't null.
#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;

namespace Microsoft.Maui.Benchmarks
{
	/// <summary>
	/// Compares the slim typed binding with the legacy compiled binding on Label.Text.
	/// "Slim" calls SetBinding without a converter; "Legacy" passes a converter that is null only at run time, which keeps the
	/// TypedBinding path (a literal null is the same as no converter).
	/// </summary>
	public static class BindingScenarios
	{
		public static readonly IValueConverter? NoConverter = null;

		public static void InstallDispatcher() => DispatcherProvider.SetCurrent(new SyncDispatcherProvider());

		public static void Bind(Label label, bool legacy, int depth, BindingMode mode)
		{
			if (depth == 1)
			{
				if (legacy)
				{
					switch (mode)
					{
						case BindingMode.OneWay: label.SetBinding(Label.TextProperty, static (Root r) => r.Text, BindingMode.OneWay, converter: BindingScenarios.NoConverter); break;
						case BindingMode.OneTime: label.SetBinding(Label.TextProperty, static (Root r) => r.Text, BindingMode.OneTime, converter: BindingScenarios.NoConverter); break;
						case BindingMode.TwoWay: label.SetBinding(Label.TextProperty, static (Root r) => r.Text, BindingMode.TwoWay, converter: BindingScenarios.NoConverter); break;
						case BindingMode.OneWayToSource: label.SetBinding(Label.TextProperty, static (Root r) => r.Text, BindingMode.OneWayToSource, converter: BindingScenarios.NoConverter); break;
						default: throw new ArgumentOutOfRangeException(nameof(mode));
					}
				}
				else
				{
					switch (mode)
					{
						case BindingMode.OneWay: label.SetBinding(Label.TextProperty, static (Root r) => r.Text, BindingMode.OneWay); break;
						case BindingMode.OneTime: label.SetBinding(Label.TextProperty, static (Root r) => r.Text, BindingMode.OneTime); break;
						case BindingMode.TwoWay: label.SetBinding(Label.TextProperty, static (Root r) => r.Text, BindingMode.TwoWay); break;
						case BindingMode.OneWayToSource: label.SetBinding(Label.TextProperty, static (Root r) => r.Text, BindingMode.OneWayToSource); break;
						default: throw new ArgumentOutOfRangeException(nameof(mode));
					}
				}
			}
			else
			{
				if (legacy)
				{
					switch (mode)
					{
						case BindingMode.OneWay: label.SetBinding(Label.TextProperty, static (Root r) => r.Mid.Leaf.Text, BindingMode.OneWay, converter: BindingScenarios.NoConverter); break;
						case BindingMode.OneTime: label.SetBinding(Label.TextProperty, static (Root r) => r.Mid.Leaf.Text, BindingMode.OneTime, converter: BindingScenarios.NoConverter); break;
						case BindingMode.TwoWay: label.SetBinding(Label.TextProperty, static (Root r) => r.Mid.Leaf.Text, BindingMode.TwoWay, converter: BindingScenarios.NoConverter); break;
						case BindingMode.OneWayToSource: label.SetBinding(Label.TextProperty, static (Root r) => r.Mid.Leaf.Text, BindingMode.OneWayToSource, converter: BindingScenarios.NoConverter); break;
						default: throw new ArgumentOutOfRangeException(nameof(mode));
					}
				}
				else
				{
					switch (mode)
					{
						case BindingMode.OneWay: label.SetBinding(Label.TextProperty, static (Root r) => r.Mid.Leaf.Text, BindingMode.OneWay); break;
						case BindingMode.OneTime: label.SetBinding(Label.TextProperty, static (Root r) => r.Mid.Leaf.Text, BindingMode.OneTime); break;
						case BindingMode.TwoWay: label.SetBinding(Label.TextProperty, static (Root r) => r.Mid.Leaf.Text, BindingMode.TwoWay); break;
						case BindingMode.OneWayToSource: label.SetBinding(Label.TextProperty, static (Root r) => r.Mid.Leaf.Text, BindingMode.OneWayToSource); break;
						default: throw new ArgumentOutOfRangeException(nameof(mode));
					}
				}
			}
		}

		public static string Read(Root root, int depth) => depth == 1 ? root.Text : root.Mid.Leaf.Text;

		public static void Check(bool condition, string message)
		{
			if (!condition)
				throw new InvalidOperationException(message);
		}

		public abstract class Observable : INotifyPropertyChanged
		{
			public event PropertyChangedEventHandler? PropertyChanged;

			protected void Set<T>(ref T field, T value, PropertyChangedEventArgs args)
			{
				if (EqualityComparer<T>.Default.Equals(field, value))
					return;
				field = value;
				PropertyChanged?.Invoke(this, args);
			}
		}

		public sealed class Root : Observable
		{
			static readonly PropertyChangedEventArgs TextChanged = new(nameof(Text));
			static readonly PropertyChangedEventArgs MidChanged = new(nameof(Mid));
			string _text;
			Mid _mid;

			public Root(string text)
			{
				_text = text;
				_mid = new Mid(new Leaf(text));
			}

			public string Text { get => _text; set => Set(ref _text, value, TextChanged); }
			public Mid Mid { get => _mid; set => Set(ref _mid, value, MidChanged); }

			static readonly PropertyChangedEventArgs NumberChanged = new(nameof(Number));
			double _number;
			public double Number { get => _number; set => Set(ref _number, value, NumberChanged); }
		}

		public sealed class Mid : Observable
		{
			static readonly PropertyChangedEventArgs LeafChanged = new(nameof(Leaf));
			Leaf _leaf;
			public Mid(Leaf leaf) => _leaf = leaf;
			public Leaf Leaf { get => _leaf; set => Set(ref _leaf, value, LeafChanged); }
		}

		public sealed class Leaf : Observable
		{
			static readonly PropertyChangedEventArgs TextChanged = new(nameof(Text));
			string _text;
			public Leaf(string text) => _text = text;
			public string Text { get => _text; set => Set(ref _text, value, TextChanged); }
		}

		sealed class SyncDispatcherProvider : IDispatcherProvider
		{
			readonly SyncDispatcher _dispatcher = new();
			public IDispatcher GetForCurrentThread() => _dispatcher;
		}

		sealed class SyncDispatcher : IDispatcher
		{
			public bool IsDispatchRequired => false;
			public int ManagedThreadId => Environment.CurrentManagedThreadId;
			public bool Dispatch(Action action) { action(); return true; }
			public bool DispatchDelayed(TimeSpan delay, Action action) => throw new NotSupportedException();
			public IDispatcherTimer CreateTimer() => throw new NotSupportedException();
		}
	}

	/// <summary>Creating, attaching and re-targeting bindings.</summary>
	[MemoryDiagnoser]
	public class BindingLifecycleBenchmarks
	{
		BindingScenarios.Root _rootA = null!, _rootB = null!;
		Label _attachLabel = null!, _contextLabel = null!, _parentLabel = null!;
		VerticalStackLayout _parentA = null!, _parentB = null!;
		bool _toggle;

		[Params("Slim", "Legacy")]
		public string Impl { get; set; } = "";

		[Params(1, 3)]
		public int Depth { get; set; }

		[Params(BindingMode.OneWay, BindingMode.OneTime, BindingMode.TwoWay, BindingMode.OneWayToSource)]
		public BindingMode Mode { get; set; }

		bool Legacy => Impl == "Legacy";

		[GlobalSetup]
		public void Setup()
		{
			BindingScenarios.InstallDispatcher();
			_rootA = new BindingScenarios.Root("a");
			_rootB = new BindingScenarios.Root("b");

			_attachLabel = new Label { BindingContext = _rootA };

			_contextLabel = new Label { BindingContext = _rootA };
			BindingScenarios.Bind(_contextLabel, Legacy, Depth, Mode);

			_parentA = new VerticalStackLayout { BindingContext = _rootA };
			_parentB = new VerticalStackLayout { BindingContext = _rootB };
			_parentLabel = new Label { Parent = _parentA };
			BindingScenarios.Bind(_parentLabel, Legacy, Depth, Mode);

			if (Mode is BindingMode.OneWay or BindingMode.TwoWay or BindingMode.OneTime)
			{
				BindingScenarios.Check(_contextLabel.Text == "a", "The binding did not apply.");
				_contextLabel.BindingContext = _rootB;
				BindingScenarios.Check(_contextLabel.Text == "b", "The binding did not follow the context.");
				_parentLabel.Parent = _parentB;
				BindingScenarios.Check(_parentLabel.Text == "b", "The binding did not follow the inherited context.");
				_contextLabel.BindingContext = _rootA;
				_parentLabel.Parent = _parentA;
			}
		}

		[GlobalCleanup]
		public void Cleanup() => DispatcherProvider.SetCurrent(null);

		[Benchmark]
		public Label Create()
		{
			var label = new Label { BindingContext = new BindingScenarios.Root("c") };
			BindingScenarios.Bind(label, Legacy, Depth, Mode);
			return label;
		}

		[Benchmark]
		public void AttachDetach()
		{
			BindingScenarios.Bind(_attachLabel, Legacy, Depth, Mode);
			_attachLabel.RemoveBinding(Label.TextProperty);
		}

		[Benchmark]
		public void ChangeBindingContext()
		{
			_toggle = !_toggle;
			_contextLabel.BindingContext = _toggle ? _rootB : _rootA;
		}

		[Benchmark]
		public void ChangeParent()
		{
			_toggle = !_toggle;
			_parentLabel.Parent = _toggle ? _parentB : _parentA;
		}
	}

	/// <summary>Source changes at every position of the path, and target writes.</summary>
	[MemoryDiagnoser]
	public class BindingUpdateBenchmarks
	{
		BindingScenarios.Root _root1 = null!, _root3 = null!;
		Label _label1 = null!, _label3 = null!;
		BindingScenarios.Mid _midA = null!, _midB = null!;
		BindingScenarios.Leaf _leafA = null!, _leafB = null!;
		bool _toggle;

		[Params("Slim", "Legacy")]
		public string Impl { get; set; } = "";

		[Params(BindingMode.OneWay, BindingMode.OneTime, BindingMode.TwoWay, BindingMode.OneWayToSource)]
		public BindingMode Mode { get; set; }

		bool Legacy => Impl == "Legacy";

		[GlobalSetup]
		public void Setup()
		{
			BindingScenarios.InstallDispatcher();
			_root1 = new BindingScenarios.Root("a");
			_root3 = new BindingScenarios.Root("a");
			_leafA = _root3.Mid.Leaf;
			_leafB = new BindingScenarios.Leaf("b");
			_midA = _root3.Mid;
			_midB = new BindingScenarios.Mid(new BindingScenarios.Leaf("c"));

			_label1 = new Label { BindingContext = _root1 };
			BindingScenarios.Bind(_label1, Legacy, 1, Mode);
			_label3 = new Label { BindingContext = _root3 };
			BindingScenarios.Bind(_label3, Legacy, 3, Mode);

			if (Mode is BindingMode.OneWay or BindingMode.TwoWay)
			{
				_root1.Text = "z";
				BindingScenarios.Check(_label1.Text == "z", "Depth 1 did not observe the source.");
				_root3.Mid.Leaf.Text = "z";
				BindingScenarios.Check(_label3.Text == "z", "Depth 3 did not observe the leaf.");
				_root3.Mid.Leaf = _leafB;
				BindingScenarios.Check(_label3.Text == "b", "Depth 3 did not observe the middle.");
				_root3.Mid = _midB;
				BindingScenarios.Check(_label3.Text == "c", "Depth 3 did not observe the root.");
				_root3.Mid = _midA;
				_midA.Leaf = _leafA;
			}

			if (Mode is BindingMode.TwoWay or BindingMode.OneWayToSource)
			{
				_label3.Text = "w";
				BindingScenarios.Check(_root3.Mid.Leaf.Text == "w", "Depth 3 did not write back.");
				_label1.Text = "w";
				BindingScenarios.Check(_root1.Text == "w", "Depth 1 did not write back.");
			}
		}

		[GlobalCleanup]
		public void Cleanup() => DispatcherProvider.SetCurrent(null);

		[Benchmark]
		public string UpdateSource_Depth1()
		{
			_toggle = !_toggle;
			_root1.Text = _toggle ? "x" : "y";
			return _label1.Text;
		}

		[Benchmark]
		public string UpdateLeaf_Depth3()
		{
			_toggle = !_toggle;
			_leafA.Text = _toggle ? "x" : "y";
			return _label3.Text;
		}

		[Benchmark]
		public string ReplaceMiddle_Depth3()
		{
			_toggle = !_toggle;
			_midA.Leaf = _toggle ? _leafB : _leafA;
			return _label3.Text;
		}

		[Benchmark]
		public string ReplaceFirst_Depth3()
		{
			_toggle = !_toggle;
			_root3.Mid = _toggle ? _midB : _midA;
			return _label3.Text;
		}

		[Benchmark]
		public string? WriteTarget_Depth1()
		{
			if (Mode is not (BindingMode.TwoWay or BindingMode.OneWayToSource))
				return null;
			_toggle = !_toggle;
			_label1.Text = _toggle ? "x" : "y";
			return _root1.Text;
		}

		[Benchmark]
		public string? WriteTarget_Depth3()
		{
			if (Mode is not (BindingMode.TwoWay or BindingMode.OneWayToSource))
				return null;
			_toggle = !_toggle;
			_label3.Text = _toggle ? "x" : "y";
			return _root3.Mid.Leaf.Text;
		}
	}

	/// <summary>A reference-type property (Label.Text, string) against a value-type one (Label.Rotation, double).</summary>
	[MemoryDiagnoser]
	public class BindingPropertyTypeBenchmarks
	{
		BindingScenarios.Root _root = null!;
		Label _attachLabel = null!, _label = null!;
		bool _toggle;

		[Params("Slim", "Legacy")]
		public string Impl { get; set; } = "";

		[Params("string", "double")]
		public string Type { get; set; } = "";

		[Params(BindingMode.OneWay, BindingMode.TwoWay)]
		public BindingMode Mode { get; set; }

		bool Legacy => Impl == "Legacy";
		bool IsDouble => Type == "double";
		BindableProperty Property => IsDouble ? VisualElement.RotationProperty : Label.TextProperty;

		void Bind(Label label)
		{
			switch (Legacy, IsDouble, Mode)
			{
				case (false, false, BindingMode.OneWay): label.SetBinding(Label.TextProperty, static (BindingScenarios.Root r) => r.Text, BindingMode.OneWay); break;
				case (false, false, BindingMode.TwoWay): label.SetBinding(Label.TextProperty, static (BindingScenarios.Root r) => r.Text, BindingMode.TwoWay); break;
				case (false, true, BindingMode.OneWay): label.SetBinding(VisualElement.RotationProperty, static (BindingScenarios.Root r) => r.Number, BindingMode.OneWay); break;
				case (false, true, BindingMode.TwoWay): label.SetBinding(VisualElement.RotationProperty, static (BindingScenarios.Root r) => r.Number, BindingMode.TwoWay); break;
				case (true, false, BindingMode.OneWay): label.SetBinding(Label.TextProperty, static (BindingScenarios.Root r) => r.Text, BindingMode.OneWay, converter: BindingScenarios.NoConverter); break;
				case (true, false, BindingMode.TwoWay): label.SetBinding(Label.TextProperty, static (BindingScenarios.Root r) => r.Text, BindingMode.TwoWay, converter: BindingScenarios.NoConverter); break;
				case (true, true, BindingMode.OneWay): label.SetBinding(VisualElement.RotationProperty, static (BindingScenarios.Root r) => r.Number, BindingMode.OneWay, converter: BindingScenarios.NoConverter); break;
				case (true, true, BindingMode.TwoWay): label.SetBinding(VisualElement.RotationProperty, static (BindingScenarios.Root r) => r.Number, BindingMode.TwoWay, converter: BindingScenarios.NoConverter); break;
				default: throw new ArgumentOutOfRangeException(nameof(Mode));
			}
		}

		[GlobalSetup]
		public void Setup()
		{
			BindingScenarios.InstallDispatcher();
			_root = new BindingScenarios.Root("a");
			_attachLabel = new Label { BindingContext = _root };
			_label = new Label { BindingContext = _root };
			Bind(_label);

			var binding = _label.GetContext(Property)?.Bindings.GetValue();
			var isSlim = binding is not null && binding.GetType().Name.Contains("BindingSlim", StringComparison.Ordinal);
			BindingScenarios.Check(isSlim == !Legacy, $"Expected {(Legacy ? "a TypedBinding" : "a slim binding")}, got {binding?.GetType().Name}.");

			UpdateSource();
			BindingScenarios.Check(IsDouble ? _label.Rotation == _root.Number : _label.Text == _root.Text, "The binding did not observe the source.");
			if (Mode == BindingMode.TwoWay)
			{
				WriteTarget();
				BindingScenarios.Check(IsDouble ? _root.Number == _label.Rotation : _root.Text == _label.Text, "The binding did not write back.");
			}
		}

		[GlobalCleanup]
		public void Cleanup() => DispatcherProvider.SetCurrent(null);

		[Benchmark]
		public void AttachDetach()
		{
			Bind(_attachLabel);
			_attachLabel.RemoveBinding(Property);
		}

		[Benchmark]
		public void UpdateSource()
		{
			_toggle = !_toggle;
			if (IsDouble)
				_root.Number = _toggle ? 1.0 : 2.0;
			else
				_root.Text = _toggle ? "x" : "y";
		}

		[Benchmark]
		public void WriteTarget()
		{
			if (Mode != BindingMode.TwoWay)
				return;
			_toggle = !_toggle;
			if (IsDouble)
				_label.Rotation = _toggle ? 3.0 : 4.0;
			else
				_label.Text = _toggle ? "v" : "w";
		}
	}
}
