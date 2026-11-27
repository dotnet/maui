#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Maui.Controls.Internals;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	using StackLayout = Microsoft.Maui.Controls.Compatibility.StackLayout;

	/// <summary>
	/// Behavioral contracts of <see cref="TypedBinding{TSource, TProperty}"/> subscriptions.
	/// Every scenario describes its path once and runs against each way of constructing a typed binding,
	/// so the constructors cannot drift apart.
	/// </summary>
	public class TypedBindingCompatibilityTests : BaseTestFixture
	{
		const string FixedByEngine = "Fixed by the TypedBinding subscription engine";

		public TypedBindingCompatibilityTests()
		{
			ApplicationExtensions.CreateAndSetMockApplication();
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
				Application.ClearCurrent();

			base.Dispose(disposing);
		}

		public enum Shape
		{
			Legacy,
		}

		public static IEnumerable<object[]> Shapes => Enum.GetValues(typeof(Shape)).Cast<Shape>().Select(s => new object[] { s });

		/// <summary>
		/// One INPC hop of a binding path: <paramref name="Part"/> returns the object to listen to, relative to the root.
		/// <paramref name="Name2"/> is the second name an indexer answers to (<c>Item</c> and <c>Item[n]</c>).
		/// </summary>
		public record PathPart<TSource>(Func<TSource, object?> Part, string Name, string? Name2 = null);

		static TypedBinding<TSource, TProperty> Create<TSource, TProperty>(
			Shape shape,
			Func<TSource, (TProperty value, bool success)> getter,
			Action<TSource, TProperty>? setter,
			params PathPart<TSource>[] path)
		{
			switch (shape)
			{
				case Shape.Legacy:
					var handlers = new List<Tuple<Func<TSource, object?>, string>>();
					foreach (var part in path)
					{
						handlers.Add(new(part.Part, part.Name));
						if (part.Name2 is not null)
							handlers.Add(new(part.Part, part.Name2));
					}
					return new TypedBinding<TSource, TProperty>(getter, setter, handlers.ToArray()!);
				default:
					throw new ArgumentOutOfRangeException(nameof(shape));
			}
		}

		static TypedBinding<Node, string?> ChildName(Shape shape, Func<int>? onGet = null) =>
			Create<Node, string?>(shape,
				vm =>
				{
					onGet?.Invoke();
					return (vm.Child!.Name, true);
				},
				(vm, v) => vm.Child!.Name = v,
				new(vm => vm, nameof(Node.Child)),
				new(vm => vm.Child, nameof(Node.Name)));

		static readonly BindableProperty TextProperty =
			BindableProperty.Create("Text", typeof(string), typeof(MockBindable), "default", BindingMode.OneWay);

		static MockBindable Bind(BindingBase binding, object? context, BindingMode mode = BindingMode.OneWay)
		{
			binding.Mode = mode;
			var bindable = new MockBindable();
			bindable.SetBinding(TextProperty, binding);
			bindable.BindingContext = context;
			return bindable;
		}

		// https://github.com/dotnet/maui/issues/34428
		[Theory, MemberData(nameof(Shapes))]
		public void ReplacingIntermediateMovesSubscription(Shape shape)
		{
			var oldChild = new Node { Name = "old" };
			var newChild = new Node { Name = "new" };
			var vm = new Node { Child = oldChild };
			var gets = 0;

			var bindable = Bind(ChildName(shape, () => gets++), vm);
			Assert.Equal("old", bindable.GetValue(TextProperty));
			Assert.Equal(1, oldChild.ListenerCount);

			vm.Child = newChild;
			Assert.Equal("new", bindable.GetValue(TextProperty));
			Assert.Equal(1, vm.ListenerCount);
			Assert.Equal(0, oldChild.ListenerCount);
			Assert.Equal(1, newChild.ListenerCount);

			gets = 0;
			oldChild.Name = "old changed";
			Assert.Equal(0, gets);
			Assert.Equal("new", bindable.GetValue(TextProperty));

			newChild.Name = "new changed";
			Assert.Equal("new changed", bindable.GetValue(TextProperty));
		}

		// https://github.com/dotnet/maui/issues/34428
		[Theory, MemberData(nameof(Shapes))]
		public void NullIntermediateBecomingNonNullSubscribesNewSubtree(Shape shape)
		{
			var vm = new Node();
			var bindable = Bind(ChildName(shape), vm);
			Assert.Equal("default", bindable.GetValue(TextProperty));
			Assert.Equal(1, vm.ListenerCount);

			var child = new Node { Name = "child" };
			vm.Child = child;
			Assert.Equal("child", bindable.GetValue(TextProperty));
			Assert.Equal(1, child.ListenerCount);

			child.Name = "changed";
			Assert.Equal("changed", bindable.GetValue(TextProperty));
		}

		// https://github.com/dotnet/maui/issues/34496
		[Theory, MemberData(nameof(Shapes))]
		public void SelfBindingOnPageFollowsSwappedViewModel(Shape shape)
		{
			var first = new Node { Name = "first" };
			var second = new Node { Name = "second" };
			var page = new SelfPage { Vm = first };

			var binding = Create<SelfPage, string?>(shape,
				p => (p.Vm!.Name, true),
				null,
				new(p => p, nameof(SelfPage.Vm)),
				new(p => p.Vm, nameof(Node.Name)));
			binding.Source = RelativeBindingSource.Self;
			binding.Mode = BindingMode.OneWay;
			page.SetBinding(Page.TitleProperty, binding);
			Assert.Equal("first", page.Title);

			page.Vm = second;
			Assert.Equal("second", page.Title);
			Assert.Equal(0, first.ListenerCount);

			second.Name = "second changed";
			Assert.Equal("second changed", page.Title);

			first.Name = "first changed";
			Assert.Equal("second changed", page.Title);
		}

		// The walk stops at a null intermediate, so the listeners further down the old path must go away.
		[Theory(Skip = FixedByEngine), MemberData(nameof(Shapes))]
		public void IntermediateBecomingNullReleasesTrailingListeners(Shape shape)
		{
			var child = new Node { Name = "child" };
			var vm = new Node { Child = child };
			var gets = 0;
			var bindable = Bind(ChildName(shape, () => gets++), vm);
			Assert.Equal(1, child.ListenerCount);

			vm.Child = null;
			Assert.Equal("default", bindable.GetValue(TextProperty));
			Assert.Equal(1, vm.ListenerCount);
			Assert.Equal(0, child.ListenerCount);

			gets = 0;
			child.Name = "changed";
			Assert.Equal(0, gets);
		}

		[Theory, MemberData(nameof(Shapes))]
		public void IntermediateBecomingNullStillAppliesDefault(Shape shape)
		{
			var vm = new Node { Child = new Node { Name = "child" } };
			var bindable = Bind(ChildName(shape), vm);
			Assert.Equal("child", bindable.GetValue(TextProperty));

			vm.Child = null;
			Assert.Equal("default", bindable.GetValue(TextProperty));

			vm.Child = new Node { Name = "again" };
			Assert.Equal("again", bindable.GetValue(TextProperty));
		}

		public static IEnumerable<object?[]> ShapesAndEmptyNames =>
			from s in Shapes
			from n in new[] { null, "" }
			select new object?[] { s[0], n };

		[Theory, MemberData(nameof(ShapesAndEmptyNames))]
		public void EmptyNameOnIntermediateRewalksPath(Shape shape, string? name)
		{
			var oldChild = new Node { Name = "old" };
			var newChild = new Node { Name = "new" };
			var vm = new Node { Child = oldChild };
			var bindable = Bind(ChildName(shape), vm);

			vm.SetChildSilently(newChild);
			vm.Raise(name);

			Assert.Equal("new", bindable.GetValue(TextProperty));
			Assert.Equal(1, newChild.ListenerCount);

			newChild.Name = "new changed";
			Assert.Equal("new changed", bindable.GetValue(TextProperty));
		}

		[Theory, MemberData(nameof(ShapesAndEmptyNames))]
		public void EmptyNameOnLeafUpdatesTarget(Shape shape, string? name)
		{
			var child = new Node { Name = "before" };
			var vm = new Node { Child = child };
			var bindable = Bind(ChildName(shape), vm);

			child.SetNameSilently("after");
			child.Raise(name);

			Assert.Equal("after", bindable.GetValue(TextProperty));
		}

		[Theory, MemberData(nameof(Shapes))]
		public void UnrelatedNameDoesNotApply(Shape shape)
		{
			var vm = new Node { Child = new Node { Name = "child" } };
			var gets = 0;
			Bind(ChildName(shape, () => gets++), vm);

			gets = 0;
			vm.Raise("Unrelated");
			vm.Child!.Raise("Unrelated");
			Assert.Equal(0, gets);
		}

		static TypedBinding<Node, string?> OtherName(Shape shape, Func<int>? onGet = null) =>
			Create<Node, string?>(shape,
				vm =>
				{
					onGet?.Invoke();
					return (vm.Other!.Name, true);
				},
				null,
				new(vm => vm, nameof(Node.Other)),
				new(vm => vm.Other, nameof(Node.Name)));

		[Theory, MemberData(nameof(Shapes))]
		public void SameObjectAtTwoSlotsFollowsChanges(Shape shape)
		{
			var vm = new Node { Name = "self" };
			vm.Other = vm;
			var bindable = Bind(OtherName(shape), vm);
			Assert.Equal("self", bindable.GetValue(TextProperty));

			vm.Name = "self changed";
			Assert.Equal("self changed", bindable.GetValue(TextProperty));

			var other = new Node { Name = "other" };
			vm.Other = other;
			Assert.Equal("other", bindable.GetValue(TextProperty));
			Assert.Equal(1, vm.ListenerCount);
			Assert.Equal(1, other.ListenerCount);

			vm.Name = "ignored";
			Assert.Equal("other", bindable.GetValue(TextProperty));

			vm.Other = vm;
			Assert.Equal("ignored", bindable.GetValue(TextProperty));
			Assert.Equal(0, other.ListenerCount);
		}

		[Theory(Skip = FixedByEngine), MemberData(nameof(Shapes))]
		public void SameObjectAtTwoSlotsUsesOneListener(Shape shape)
		{
			var vm = new Node { Name = "self" };
			vm.Other = vm;
			var gets = 0;
			Bind(OtherName(shape, () => gets++), vm);
			Assert.Equal(1, vm.ListenerCount);

			gets = 0;
			vm.Raise(null);
			Assert.Equal(1, gets);
		}

		static TypedBinding<Node, string?> ItemsAt3(Shape shape, Func<int>? onGet = null) =>
			Create<Node, string?>(shape,
				vm =>
				{
					onGet?.Invoke();
					return (vm.Items![3], true);
				},
				null,
				new(vm => vm, nameof(Node.Items)),
				new(vm => vm.Items, "Item", "Item[3]"));

		[Theory, MemberData(nameof(Shapes))]
		public void IndexerAnswersToItemAndItsOwnIndex(Shape shape)
		{
			var items = new Items("a", "b", "c", "d", "e");
			var vm = new Node { Items = items };
			var gets = 0;
			var bindable = Bind(ItemsAt3(shape, () => gets++), vm);
			Assert.Equal("d", bindable.GetValue(TextProperty));

			items.SetSilently(3, "via Item");
			items.Raise("Item");
			Assert.Equal("via Item", bindable.GetValue(TextProperty));

			items[3] = "via Item[3]";
			Assert.Equal("via Item[3]", bindable.GetValue(TextProperty));

			gets = 0;
			items[4] = "unrelated";
			Assert.Equal(0, gets);
		}

		[Theory(Skip = FixedByEngine), MemberData(nameof(Shapes))]
		public void IndexerUsesOneListener(Shape shape)
		{
			var items = new Items("a", "b", "c", "d");
			var vm = new Node { Items = items };
			var gets = 0;
			Bind(ItemsAt3(shape, () => gets++), vm);
			Assert.Equal(1, items.ListenerCount);

			gets = 0;
			items.Raise(null);
			Assert.Equal(1, gets);
		}

		[Theory, MemberData(nameof(Shapes))]
		public void LeafChangeDoesNotResubscribe(Shape shape)
		{
			var child = new Node { Name = "child" };
			var vm = new Node { Child = child };
			var bindable = Bind(ChildName(shape), vm);
			var vmCounts = (vm.Subscribes, vm.Unsubscribes);
			var childCounts = (child.Subscribes, child.Unsubscribes);

			for (var i = 0; i < 3; i++)
			{
				child.Name = $"name {i}";
				Assert.Equal($"name {i}", bindable.GetValue(TextProperty));
			}

			vm.Raise(nameof(Node.Child));

			Assert.Equal(vmCounts, (vm.Subscribes, vm.Unsubscribes));
			Assert.Equal(childCounts, (child.Subscribes, child.Unsubscribes));
		}

		// https://github.com/dotnet/maui/issues/37095, https://github.com/dotnet/maui/issues/39470
		public static IEnumerable<object?[]> ShapesAndBadContexts =>
			from s in Shapes
			from c in new object?[] { null, "wrong type" }
			select new object?[] { s[0], c };

		[Theory, MemberData(nameof(ShapesAndBadContexts))]
		public void NullOrMismatchedContextReleasesListenersAndSkipsGetter(Shape shape, object? badContext)
		{
			var child = new Node { Name = "child" };
			var vm = new Node { Child = child };
			var calls = 0;
			var binding = Create<Node, string?>(shape,
				n =>
				{
					calls++;
					if (n is null)
						throw new InvalidOperationException("getter called with null");
					return (n.Child!.Name, true);
				},
				null,
				new(n => n ?? throw new InvalidOperationException("walk called with null"), nameof(Node.Child)),
				new(n => n.Child, nameof(Node.Name)));
			binding.FallbackValue = "fallback";

			var bindable = Bind(binding, vm);
			Assert.Equal("child", bindable.GetValue(TextProperty));

			calls = 0;
			bindable.BindingContext = badContext;
			Assert.Equal(0, calls);
			Assert.Equal("fallback", bindable.GetValue(TextProperty));
			Assert.Equal(0, vm.ListenerCount);
			Assert.Equal(0, child.ListenerCount);

			child.Name = "ignored";
			vm.Raise(null);
			Assert.Equal(0, calls);

			bindable.BindingContext = vm;
			Assert.Equal("ignored", bindable.GetValue(TextProperty));
			Assert.Equal(1, vm.ListenerCount);
			Assert.Equal(1, child.ListenerCount);
		}

		// https://github.com/dotnet/maui/issues/38056
		[Theory, MemberData(nameof(Shapes))]
		public void DetachedAncestorReleasesListenersWithoutNullGetterCall(Shape shape)
		{
			var vm = new Node { Name = "ancestor" };
			var stack = new StackLayout { BindingContext = vm };
			var label = new Label();
			stack.Children.Add(label);
			var nullCalls = 0;

			var binding = Create<Node, string?>(shape,
				n =>
				{
					if (n is null)
						nullCalls++;
					return (n!.Name, true);
				},
				null,
				new PathPart<Node>(n =>
				{
					if (n is null)
						nullCalls++;
					return n;
				}, nameof(Node.Name)));
			binding.Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(Node), 1);
			label.SetBinding(Label.TextProperty, binding);
			Assert.Equal("ancestor", label.Text);
			Assert.Equal(1, vm.ListenerCount);

			stack.Children.Clear();
			Assert.Equal(0, nullCalls);
			Assert.Null(label.Text);

			vm.Name = "changed";
			Assert.Equal(0, nullCalls);
			Assert.Null(label.Text);
		}

		[Theory, MemberData(nameof(Shapes))]
		public void OldContextDoesNotApplyAfterSwap(Shape shape)
		{
			var first = new Node { Child = new Node { Name = "first" } };
			var second = new Node { Child = new Node { Name = "second" } };
			var gets = 0;
			var bindable = Bind(ChildName(shape, () => gets++), first);

			bindable.BindingContext = second;
			Assert.Equal("second", bindable.GetValue(TextProperty));
			Assert.Equal(0, first.ListenerCount);
			Assert.Equal(0, first.Child!.ListenerCount);

			gets = 0;
			first.Raise(null);
			first.Child.Name = "first changed";
			Assert.Equal(0, gets);
			Assert.Equal("second", bindable.GetValue(TextProperty));
		}

		// https://github.com/dotnet/maui/issues/36444, https://github.com/dotnet/maui/issues/40157
		[Theory, MemberData(nameof(Shapes))]
		public void NonNullableIntermediateThatIsNullUsesFallbackAndRecovers(Shape shape)
		{
			var vm = new Node();
			var binding = ChildName(shape);
			binding.FallbackValue = "fallback";
			var bindable = Bind(binding, vm);
			Assert.Equal("fallback", bindable.GetValue(TextProperty));

			vm.Child = new Node { Name = "recovered" };
			Assert.Equal("recovered", bindable.GetValue(TextProperty));
		}

		[Theory, MemberData(nameof(Shapes))]
		public void StructIntermediatesFollowChanges(Shape shape)
		{
			var child = new Node { Name = "child" };
			var vm = new Node { Frame = new Frame { Child = child } };
			var binding = Create<Node, string?>(shape,
				n => (n.Frame.Child!.Name, true),
				null,
				new(n => n, nameof(Node.Frame)),
				new(n => n.Frame, nameof(Frame.Child)),
				new(n => n.Frame.Child, nameof(Node.Name)));
			var bindable = Bind(binding, vm);
			Assert.Equal("child", bindable.GetValue(TextProperty));

			child.Name = "changed";
			Assert.Equal("changed", bindable.GetValue(TextProperty));

			vm.Frame = new Frame { Child = new Node { Name = "new frame" } };
			Assert.Equal("new frame", bindable.GetValue(TextProperty));
			Assert.Equal(0, child.ListenerCount);
		}

		[Theory, MemberData(nameof(Shapes))]
		public void NullableStructIntermediatesFollowChanges(Shape shape)
		{
			var vm = new Node();
			var binding = Create<Node, string?>(shape,
				n => n.MaybeFrame?.Child?.Name is { } name ? (name, true) : (null, false),
				null,
				new(n => n, nameof(Node.MaybeFrame)),
				new(n => n.MaybeFrame?.Child, nameof(Node.Name)));
			binding.FallbackValue = "fallback";
			var bindable = Bind(binding, vm);
			Assert.Equal("fallback", bindable.GetValue(TextProperty));

			var child = new Node { Name = "child" };
			vm.MaybeFrame = new Frame { Child = child };
			Assert.Equal("child", bindable.GetValue(TextProperty));

			child.Name = "changed";
			Assert.Equal("changed", bindable.GetValue(TextProperty));

			vm.MaybeFrame = null;
			Assert.Equal("fallback", bindable.GetValue(TextProperty));
		}

		[Theory, MemberData(nameof(Shapes))]
		public void OutOfRangeIndexerKeepsCollectionListener(Shape shape)
		{
			var items = new Items("a", "b", "c");
			var vm = new Node { Items = items };
			var binding = ItemsAt3(shape);
			binding.FallbackValue = "fallback";
			var bindable = Bind(binding, vm);
			Assert.Equal("fallback", bindable.GetValue(TextProperty));
			Assert.Equal(1, vm.ListenerCount);
			Assert.NotEqual(0, items.ListenerCount);

			items.Add("d");
			Assert.Equal("d", bindable.GetValue(TextProperty));
		}

		// The legacy part getters run outside the getter's exception filter on main.
		[Theory(Skip = FixedByEngine), MemberData(nameof(Shapes))]
		public void OutOfRangeIndexerInsidePathKeepsCollectionListener(Shape shape)
		{
			var items = new Nodes();
			var vm = new Node { Nodes = items };
			var binding = Create<Node, string?>(shape,
				n => (n.Nodes![1].Name, true),
				null,
				new(n => n, nameof(Node.Nodes)),
				new(n => n.Nodes, "Item", "Item[1]"),
				new(n => n.Nodes![1], nameof(Node.Name)));
			binding.FallbackValue = "fallback";

			var bindable = Bind(binding, vm);
			Assert.Equal("fallback", bindable.GetValue(TextProperty));
			Assert.Equal(1, vm.ListenerCount);
			Assert.Equal(1, items.ListenerCount);

			items.Add(new Node { Name = "zero" });
			var one = new Node { Name = "one" };
			items.Add(one);
			Assert.Equal("one", bindable.GetValue(TextProperty));
			Assert.Equal(1, one.ListenerCount);
		}

		[Theory(Skip = FixedByEngine), MemberData(nameof(Shapes))]
		public void ThrowingPropertyInsidePathIsFilteredLikeTheGetter(Shape shape)
		{
			var child = new Node { Name = "child" };
			var vm = new Node { Child = child };
			var binding = Create<Node, string?>(shape,
				n => (n.ThrowingChild!.Name, true),
				null,
				new(n => n, nameof(Node.ThrowingChild)),
				new(n => n.ThrowingChild, nameof(Node.Name)));
			binding.FallbackValue = "fallback";

			vm.ThrowFromChild = true;
			var bindable = Bind(binding, vm);
			Assert.Equal("fallback", bindable.GetValue(TextProperty));
			Assert.Equal(1, vm.ListenerCount);

			vm.ThrowFromChild = false;
			vm.Raise(nameof(Node.ThrowingChild));
			Assert.Equal("child", bindable.GetValue(TextProperty));
			Assert.Equal(1, child.ListenerCount);

			vm.ThrowFromChild = true;
			vm.Raise(nameof(Node.ThrowingChild));
			Assert.Equal("fallback", bindable.GetValue(TextProperty));
			Assert.Equal(0, child.ListenerCount);
		}

		[Theory, MemberData(nameof(Shapes))]
		public void OneTimeBindingDoesNotListen(Shape shape)
		{
			var vm = new Node { Child = new Node { Name = "child" } };
			var bindable = Bind(ChildName(shape), vm, BindingMode.OneTime);
			Assert.Equal("child", bindable.GetValue(TextProperty));
			Assert.Equal(0, vm.Subscribes);
			Assert.Equal(0, vm.Child!.Subscribes);
		}

		[Theory, MemberData(nameof(Shapes))]
		public void OneWayToSourceBindingDoesNotListen(Shape shape)
		{
			var vm = new Node { Child = new Node { Name = "child" } };
			var bindable = Bind(ChildName(shape), vm, BindingMode.OneWayToSource);
			bindable.SetValue(TextProperty, "from target");
			Assert.Equal("from target", vm.Child!.Name);
			Assert.Equal(0, vm.Subscribes);
			Assert.Equal(0, vm.Child.Subscribes);
		}

		[Theory, MemberData(nameof(Shapes))]
		public void TwoWayBindingWritesBackAndKeepsListening(Shape shape)
		{
			var child = new Node { Name = "child" };
			var vm = new Node { Child = child };
			var bindable = Bind(ChildName(shape), vm, BindingMode.TwoWay);

			bindable.SetValue(TextProperty, "from target");
			Assert.Equal("from target", child.Name);
			Assert.Equal(1, child.ListenerCount);

			child.Name = "from source";
			Assert.Equal("from source", bindable.GetValue(TextProperty));
		}

		[Theory, MemberData(nameof(Shapes))]
		public void UnapplyReleasesAllListeners(Shape shape)
		{
			var vm = new Node { Child = new Node { Name = "child" } };
			var bindable = Bind(ChildName(shape), vm);
			bindable.RemoveBinding(TextProperty);
			Assert.Equal(0, vm.ListenerCount);
			Assert.Equal(0, vm.Child!.ListenerCount);
		}

		[Theory, MemberData(nameof(Shapes))]
		public void ClonedBindingListensIndependently(Shape shape)
		{
			var first = new Node { Child = new Node { Name = "first" } };
			var second = new Node { Child = new Node { Name = "second" } };
			var binding = ChildName(shape);
			binding.Mode = BindingMode.OneWay;

			var a = new MockBindable();
			a.SetBinding(TextProperty, binding);
			a.BindingContext = first;
			var b = new MockBindable();
			b.SetBinding(TextProperty, binding.Clone());
			b.BindingContext = second;

			first.Child!.Name = "first changed";
			second.Child!.Name = "second changed";
			Assert.Equal("first changed", a.GetValue(TextProperty));
			Assert.Equal("second changed", b.GetValue(TextProperty));
		}

		[Theory, MemberData(nameof(Shapes))]
		public void BindableObjectPartAnswersToBindingContextChanges(Shape shape)
		{
			var source = new Label { BindingContext = "first" };
			var binding = Create<Label, string?>(shape,
				l => ((string?)l.BindingContext, true),
				null,
				new PathPart<Label>(l => l, nameof(BindableObject.BindingContext)));
			binding.Source = source;

			var bindable = Bind(binding, null);
			Assert.Equal("first", bindable.GetValue(TextProperty));

			source.BindingContext = "second";
			Assert.Equal("second", bindable.GetValue(TextProperty));
		}

		[Theory, MemberData(nameof(Shapes)), Category(TestCategory.Memory)]
		public async Task TargetIsCollectableWhileSourceIsAlive(Shape shape)
		{
			var vm = new Node { Child = new Node { Name = "child" } };
			var weak = new Func<WeakReference>(() =>
			{
				var bindable = Bind(ChildName(shape), vm);
				Assert.Equal("child", bindable.GetValue(TextProperty));
				return new WeakReference(bindable);
			})();

			Assert.False(await weak.WaitForCollect(), "Target should not be kept alive by the source");

			vm.Raise(null);
			vm.Child!.Raise(null);
			Assert.Equal(0, vm.ListenerCount);
			Assert.Equal(0, vm.Child.ListenerCount);
		}

		[Theory, MemberData(nameof(Shapes))]
		public void BindingKeepsListeningAcrossCollections(Shape shape)
		{
			var vm = new Node { Child = new Node { Name = "child" } };
			var bindable = Bind(ChildName(shape), vm);

			for (var i = 0; i < 3; i++)
			{
				GC.Collect();
				GC.WaitForPendingFinalizers();
			}

			vm.Child!.Name = "changed";
			Assert.Equal("changed", bindable.GetValue(TextProperty));
			GC.KeepAlive(bindable);
		}

		public class CountingNotifier : INotifyPropertyChanged
		{
			PropertyChangedEventHandler? _propertyChanged;

			public int Subscribes { get; private set; }
			public int Unsubscribes { get; private set; }
			public int ListenerCount => _propertyChanged?.GetInvocationList().Length ?? 0;

			public event PropertyChangedEventHandler? PropertyChanged
			{
				add
				{
					Subscribes++;
					_propertyChanged += value;
				}
				remove
				{
					Unsubscribes++;
					_propertyChanged -= value;
				}
			}

			public void Raise(string? propertyName) => _propertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
		}

		public record struct Frame
		{
			public Node? Child { get; set; }
		}

		public class Node : CountingNotifier
		{
			string? _name;
			Node? _child;
			Node? _other;
			Items? _items;
			Nodes? _nodes;
			Frame _frame;
			Frame? _maybeFrame;

			public string? Name
			{
				get => _name;
				set { _name = value; Raise(nameof(Name)); }
			}

			public Node? Child
			{
				get => _child;
				set { _child = value; Raise(nameof(Child)); }
			}

			public Node? Other
			{
				get => _other;
				set { _other = value; Raise(nameof(Other)); }
			}

			public bool ThrowFromChild { get; set; }

			public Node? ThrowingChild => ThrowFromChild ? throw new NullReferenceException() : _child;

			public Items? Items
			{
				get => _items;
				set { _items = value; Raise(nameof(Items)); }
			}

			public Nodes? Nodes
			{
				get => _nodes;
				set { _nodes = value; Raise(nameof(Nodes)); }
			}

			public Frame Frame
			{
				get => _frame;
				set { _frame = value; Raise(nameof(Frame)); }
			}

			public Frame? MaybeFrame
			{
				get => _maybeFrame;
				set { _maybeFrame = value; Raise(nameof(MaybeFrame)); }
			}

			public void SetChildSilently(Node? child) => _child = child;

			public void SetNameSilently(string? name) => _name = name;
		}

		public class Items : CountingNotifier
		{
			readonly List<string> _items;

			public Items(params string[] items) => _items = new List<string>(items);

			public string this[int index]
			{
				get => _items[index];
				set { _items[index] = value; Raise($"Item[{index}]"); }
			}

			public void SetSilently(int index, string value) => _items[index] = value;

			public void Add(string item)
			{
				_items.Add(item);
				Raise("Item");
			}
		}

		public class Nodes : CountingNotifier
		{
			readonly List<Node> _items = new();

			public Node this[int index] => _items[index];

			public void Add(Node item)
			{
				_items.Add(item);
				Raise("Item");
			}
		}

		public class SelfPage : ContentPage
		{
			Node? _vm;

			public Node? Vm
			{
				get => _vm;
				set { _vm = value; OnPropertyChanged(); }
			}
		}
	}
}
