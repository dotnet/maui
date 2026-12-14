#nullable enable
using System.ComponentModel;
using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Benchmarks
{
	/// <summary>
	/// Measures source-generated bindings whose path goes through a struct, as <c>Bounds.Width</c> goes through
	/// <see cref="Rect"/>. The generators observe a struct that another assembly or the app defines, because a version of
	/// it could implement <see cref="INotifyPropertyChanged"/>.
	/// </summary>
	[MemoryDiagnoser]
	public class TypedBindingStructPathBenchmarker
	{
		const int Iterations = 100;

		static readonly Rect Small = new(0, 0, 10, 10);
		static readonly Rect Large = new(0, 0, 20, 20);

		readonly Item _first = new() { Bounds = Small };
		readonly Item _second = new() { Bounds = Large };
		readonly Target _target = new();
		readonly Target _unboundTarget = new();

		[GlobalSetup]
		public void Setup()
		{
			SynchronousDispatcherProvider.Register();
			_target.BindingContext = _first;
			_target.SetBinding(Target.WidthProperty, CreateBinding());
			_unboundTarget.BindingContext = _first;
		}

		[GlobalCleanup]
		public void Cleanup() => SynchronousDispatcherProvider.Unregister();

		static BindingBase CreateBinding() => BindingBase.Create(static (Item item) => item.Bounds.Width);

		// The struct is replaced, so the binding reads the path again.
		[Benchmark]
		public void StructUpdate()
		{
			for (int i = 0; i < Iterations; i++)
				_first.Bounds = (i & 1) == 0 ? Large : Small;
		}

		// The whole path changes, as when a recycled cell gets a new item.
		[Benchmark]
		public void ContextSwap()
		{
			for (int i = 0; i < Iterations; i++)
				_target.BindingContext = (i & 1) == 0 ? _second : _first;
		}

		// A binding is created, applied to a target with a binding context, and removed.
		[Benchmark]
		public void CreateApplyAndRemove()
		{
			for (int i = 0; i < Iterations; i++)
			{
				_unboundTarget.SetBinding(Target.WidthProperty, CreateBinding());
				_unboundTarget.RemoveBinding(Target.WidthProperty);
			}
		}

		public sealed class Item : INotifyPropertyChanged
		{
			static readonly PropertyChangedEventArgs BoundsChanged = new(nameof(Bounds));
			Rect _bounds;

			public event PropertyChangedEventHandler? PropertyChanged;

			public Rect Bounds
			{
				get => _bounds;
				set
				{
					_bounds = value;
					PropertyChanged?.Invoke(this, BoundsChanged);
				}
			}
		}

		sealed class Target : BindableObject
		{
			public static readonly BindableProperty WidthProperty = BindableProperty.Create("Width", typeof(double), typeof(Target), 0d);
		}
	}
}
