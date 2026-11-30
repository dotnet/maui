#nullable enable
using System;
using System.ComponentModel;
using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Dispatching;

namespace Microsoft.Maui.Benchmarks
{
	/// <summary>
	/// Measures typed bindings by the depth of their path, for the bindings that the binding source generator creates
	/// (<see cref="BindingBase.Create{TSource, TProperty}"/>, which compiled bindings in C# and XAML use) and for the legacy
	/// handler-array constructor, which XamlC and earlier versions of both source generators emit and which already
	/// compiled libraries call.
	/// </summary>
	[MemoryDiagnoser]
	public class TypedBindingDepthBenchmarker
	{
		const int Iterations = 100;

		public enum BindingKind
		{
			Generated,
			Legacy,
		}

		[Params(1, 2, 3, 4, 5, 7)]
		public int Depth { get; set; }

		[Params(BindingKind.Generated, BindingKind.Legacy)]
		public BindingKind Kind { get; set; }

		TypedBindingDepthFixture _fixture = null!;

		[GlobalSetup]
		public void Setup()
		{
			SynchronousDispatcherProvider.Register();
			_fixture = new TypedBindingDepthFixture(Depth, Kind);
		}

		[GlobalCleanup]
		public void Cleanup() => SynchronousDispatcherProvider.Unregister();

		// A property at the end of the path changes.
		[Benchmark]
		public void LeafUpdate()
		{
			var owner = _fixture.Owner;
			for (int i = 0; i < Iterations; i++)
				owner.Name = (i & 1) == 0 ? "a" : "b";
		}

		// The whole path changes, as when a recycled cell gets a new item.
		[Benchmark]
		public void ContextSwap()
		{
			var target = _fixture.Target;
			var first = _fixture.Root;
			var second = _fixture.OtherRoot;
			for (int i = 0; i < Iterations; i++)
				target.BindingContext = (i & 1) == 0 ? second : first;
			target.BindingContext = first;
		}

		// A binding is created, applied to a target with a binding context, and removed.
		[Benchmark]
		public void CreateApplyAndRemove()
		{
			var target = _fixture.UnboundTarget;
			for (int i = 0; i < Iterations; i++)
			{
				target.SetBinding(TypedBindingDepthFixture.BindingTarget.TextProperty, _fixture.CreateBinding());
				target.RemoveBinding(TypedBindingDepthFixture.BindingTarget.TextProperty);
			}
		}
	}

	/// <summary>
	/// Measures typed bindings when an intermediate object of their path is replaced.
	/// </summary>
	[MemoryDiagnoser]
	public class TypedBindingIntermediateBenchmarker
	{
		const int Iterations = 100;

		[Params(2, 3, 5, 7)]
		public int Depth { get; set; }

		[Params(TypedBindingDepthBenchmarker.BindingKind.Generated, TypedBindingDepthBenchmarker.BindingKind.Legacy)]
		public TypedBindingDepthBenchmarker.BindingKind Kind { get; set; }

		TypedBindingDepthFixture _fixture = null!;

		[GlobalSetup]
		public void Setup()
		{
			SynchronousDispatcherProvider.Register();
			_fixture = new TypedBindingDepthFixture(Depth, Kind);
		}

		[GlobalCleanup]
		public void Cleanup() => SynchronousDispatcherProvider.Unregister();

		// The first object after the source is replaced, so every following object of the path changes.
		[Benchmark]
		public void IntermediateReplace()
		{
			var root = _fixture.Root;
			var first = root.Child;
			var second = _fixture.OtherRoot.Child;
			for (int i = 0; i < Iterations; i++)
				root.Child = (i & 1) == 0 ? second : first;
			root.Child = first;
		}
	}

	/// <summary>
	/// Bindings dispatch property changes through the dispatcher of the current thread, which benchmarks don't have.
	/// </summary>
	sealed class SynchronousDispatcherProvider : IDispatcherProvider
	{
		readonly SynchronousDispatcher _dispatcher = new();

		public static void Register() => DispatcherProvider.SetCurrent(new SynchronousDispatcherProvider());

		public static void Unregister() => DispatcherProvider.SetCurrent(null);

		public IDispatcher GetForCurrentThread() => _dispatcher;

		sealed class SynchronousDispatcher : IDispatcher
		{
			public bool IsDispatchRequired => false;

			public int ManagedThreadId => Environment.CurrentManagedThreadId;

			public bool Dispatch(Action action)
			{
				action();
				return true;
			}

			public bool DispatchDelayed(TimeSpan delay, Action action)
			{
				action();
				return true;
			}

			public IDispatcherTimer CreateTimer() => throw new NotSupportedException();
		}
	}

	sealed class TypedBindingDepthFixture
	{
		readonly int _depth;
		readonly TypedBindingDepthBenchmarker.BindingKind _kind;

		public TypedBindingDepthFixture(int depth, TypedBindingDepthBenchmarker.BindingKind kind)
		{
			_depth = depth;
			_kind = kind;
			Root = CreatePath(depth, "first");
			OtherRoot = CreatePath(depth, "second");
			Owner = Root;
			for (int i = 1; i < depth; i++)
				Owner = Owner.Child!;

			Target = new BindingTarget { BindingContext = Root };
			Target.SetBinding(BindingTarget.TextProperty, CreateBinding());
			UnboundTarget = new BindingTarget { BindingContext = Root };
		}

		public Node Root { get; }

		public Node OtherRoot { get; }

		// The object that owns the bound property.
		public Node Owner { get; }

		public BindingTarget Target { get; }

		public BindingTarget UnboundTarget { get; }

		public class Node : INotifyPropertyChanged
		{
			static readonly PropertyChangedEventArgs NameChanged = new(nameof(Name));
			static readonly PropertyChangedEventArgs ChildChanged = new(nameof(Child));
			string _name = "";
			Node? _child;

			public event PropertyChangedEventHandler? PropertyChanged;

			public string Name
			{
				get => _name;
				set
				{
					_name = value;
					PropertyChanged?.Invoke(this, NameChanged);
				}
			}

			public Node? Child
			{
				get => _child;
				set
				{
					_child = value;
					PropertyChanged?.Invoke(this, ChildChanged);
				}
			}
		}

		public class BindingTarget : BindableObject
		{
			public static readonly BindableProperty TextProperty = BindableProperty.Create("Text", typeof(string), typeof(BindingTarget), null, BindingMode.OneWay);
		}

		static Node CreatePath(int depth, string name)
		{
			var root = new Node { Name = name };
			var node = root;
			for (int i = 1; i < depth; i++)
				node = node.Child = new Node { Name = $"{name} {i}" };
			return root;
		}

		public BindingBase CreateBinding() => _kind == TypedBindingDepthBenchmarker.BindingKind.Generated
			? CreateGeneratedBinding(_depth)
			: CreateLegacyBinding(_depth);

		static BindingBase CreateGeneratedBinding(int depth) => depth switch
		{
			1 => BindingBase.Create(static (Node n) => n.Name),
			2 => BindingBase.Create(static (Node n) => n.Child?.Name),
			3 => BindingBase.Create(static (Node n) => n.Child?.Child?.Name),
			4 => BindingBase.Create(static (Node n) => n.Child?.Child?.Child?.Name),
			5 => BindingBase.Create(static (Node n) => n.Child?.Child?.Child?.Child?.Name),
			7 => BindingBase.Create(static (Node n) => n.Child?.Child?.Child?.Child?.Child?.Child?.Name),
			_ => throw new ArgumentOutOfRangeException(nameof(depth)),
		};

		// The handler-array shape that XamlC and earlier versions of the source generators emit: every handler reads its
		// object from the source.
		static BindingBase CreateLegacyBinding(int depth) => depth switch
		{
			1 => new TypedBinding<Node, string?>(static n => (n.Name, true), null, new Tuple<Func<Node, object?>, string>[]
			{
				new(static n => n, nameof(Node.Name)),
			}),
			2 => new TypedBinding<Node, string?>(static n => (n.Child?.Name, true), null, new Tuple<Func<Node, object?>, string>[]
			{
				new(static n => n, nameof(Node.Child)),
				new(static n => n.Child, nameof(Node.Name)),
			}),
			3 => new TypedBinding<Node, string?>(static n => (n.Child?.Child?.Name, true), null, new Tuple<Func<Node, object?>, string>[]
			{
				new(static n => n, nameof(Node.Child)),
				new(static n => n.Child, nameof(Node.Child)),
				new(static n => n.Child?.Child, nameof(Node.Name)),
			}),
			4 => new TypedBinding<Node, string?>(static n => (n.Child?.Child?.Child?.Name, true), null, new Tuple<Func<Node, object?>, string>[]
			{
				new(static n => n, nameof(Node.Child)),
				new(static n => n.Child, nameof(Node.Child)),
				new(static n => n.Child?.Child, nameof(Node.Child)),
				new(static n => n.Child?.Child?.Child, nameof(Node.Name)),
			}),
			5 => new TypedBinding<Node, string?>(static n => (n.Child?.Child?.Child?.Child?.Name, true), null, new Tuple<Func<Node, object?>, string>[]
			{
				new(static n => n, nameof(Node.Child)),
				new(static n => n.Child, nameof(Node.Child)),
				new(static n => n.Child?.Child, nameof(Node.Child)),
				new(static n => n.Child?.Child?.Child, nameof(Node.Child)),
				new(static n => n.Child?.Child?.Child?.Child, nameof(Node.Name)),
			}),
			7 => new TypedBinding<Node, string?>(static n => (n.Child?.Child?.Child?.Child?.Child?.Child?.Name, true), null, new Tuple<Func<Node, object?>, string>[]
			{
				new(static n => n, nameof(Node.Child)),
				new(static n => n.Child, nameof(Node.Child)),
				new(static n => n.Child?.Child, nameof(Node.Child)),
				new(static n => n.Child?.Child?.Child, nameof(Node.Child)),
				new(static n => n.Child?.Child?.Child?.Child, nameof(Node.Child)),
				new(static n => n.Child?.Child?.Child?.Child?.Child, nameof(Node.Child)),
				new(static n => n.Child?.Child?.Child?.Child?.Child?.Child, nameof(Node.Name)),
			}),
			_ => throw new ArgumentOutOfRangeException(nameof(depth)),
		};
	}
}
