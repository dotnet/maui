#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Xaml.Diagnostics;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.UnitTests;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	using StackLayout = Microsoft.Maui.Controls.Compatibility.StackLayout;

	[CollectionDefinition("Compiled binding compatibility switches", DisableParallelization = true)]
	public class CompiledBindingCompatibilitySwitchCollection;

	/// <summary>
	/// Behavioral contracts of <see cref="TypedBinding{TSource, TProperty}"/> subscriptions.
	/// Every scenario describes its path once and runs against each way of constructing a typed binding,
	/// so the constructors cannot drift apart.
	/// </summary>
	[Collection("Compiled binding compatibility switches")]
	public class TypedBindingCompatibilityTests : BaseTestFixture
	{
		const string DisableSharingSwitch = "Microsoft.Maui.Controls.DisableCompiledBindingPropertyChangedHandlerSharing";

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
			Subscriber,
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
				case Shape.Subscriber:
					var listenerCount = path.Sum(part => part.Name2 is null ? 1 : 2);
					TypedBindingSubscriber<TSource> subscriber = (TSource source, ref TypedBindingListeners listeners) =>
					{
						foreach (var part in path)
						{
							var value = part.Part(source);
							if (value is null)
								return;
							listeners.Listen(value, part.Name);
							if (part.Name2 is not null)
								listeners.Listen(value, part.Name2);
						}
					};
					// Like the generated getters, the getter of a subscriber binding checks the objects of the path, so that a
					// NullReferenceException comes from user code. A part that throws is left to the getter, which only reads
					// the parts it needs.
					Func<TSource, (TProperty value, bool success)> checkedGetter = source =>
						HasNullPart(source) ? (default!, false) : getter(source);
					Action<TSource, TProperty>? checkedSetter = setter is null ? null : (source, value) =>
					{
						if (!HasNullPart(source))
							setter(source, value);
					};
					return new TypedBinding<TSource, TProperty>(checkedGetter, checkedSetter, listenerCount, subscriber);
				default:
					throw new ArgumentOutOfRangeException(nameof(shape));
			}

			bool HasNullPart(TSource source)
			{
				foreach (var part in path)
				{
					try
					{
						if (part.Part(source) is null)
							return true;
					}
					catch (Exception)
					{
					}
				}
				return false;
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

		static TypedBinding<Node, string?> ValueName(Shape shape) =>
			Create<Node, string?>(shape,
				vm => ((vm.Value as Forwarder)?.Name, true),
				null,
				new(vm => vm, nameof(Node.Value)),
				new(vm => vm.Value, nameof(Forwarder.Name)));

		static readonly BindableProperty TextProperty =
			BindableProperty.Create("Text", typeof(string), typeof(MockBindable), "default", BindingMode.OneWay);

		static readonly BindableProperty OtherTextProperty =
			BindableProperty.Create("OtherText", typeof(string), typeof(MockBindable), "other default", BindingMode.OneWay);

		static readonly BindableProperty InputProperty =
			BindableProperty.Create("Input", typeof(string), typeof(MockBindable), null, BindingMode.OneWayToSource);

		static readonly BindableProperty ItemsProperty =
			BindableProperty.Create("Items", typeof(IList<string>), typeof(MockBindable), null, defaultValueCreator: _ => new List<string>());

		static MockBindable Bind(BindingBase binding, object? context, BindingMode mode = BindingMode.OneWay)
		{
			binding.Mode = mode;
			var bindable = new MockBindable();
			bindable.SetBinding(TextProperty, binding);
			bindable.BindingContext = context;
			return bindable;
		}

		[Fact]
		public void DefaultListenersAreNoOp()
		{
			var listeners = default(TypedBindingListeners);
			listeners.Listen(new Node(), nameof(Node.Name));
		}

		[Fact]
		public void GeneratedBindingsObserveNotifyingValueTypes()
		{
			var source = new Node { Name = "first" };
			var value = new NotifyingValue(source);
			var direct = Bind(BindingBase.Create(static (NotifyingValue vm) => vm.Name), value);
			var nested = Bind(BindingBase.Create(static (ValueHolder vm) => vm.Value.Name), new ValueHolder(value));

			source.Name = "changed";

			Assert.Equal("changed", direct.GetValue(TextProperty));
			Assert.Equal("changed", nested.GetValue(TextProperty));
		}

		[Fact]
		public void GeneratedBindingEvaluatesEachPathPrefixIndependently()
		{
			var generatedSource = new AlternatingRoot();
			var legacySource = new AlternatingRoot();
			var generated = Bind(BindingBase.Create(static (AlternatingRoot vm) => vm.Child.Child.Name), generatedSource);
			var legacy = Bind(new TypedBinding<AlternatingRoot, string?>(
				vm => (vm.Child.Child.Name, true),
				null,
				new Tuple<Func<AlternatingRoot, object>, string>[]
				{
					new(vm => vm, nameof(AlternatingRoot.Child)),
					new(vm => vm.Child, nameof(AlternateBranch.Child)),
					new(vm => vm.Child.Child, nameof(AlternateLeaf.Name)),
				}), legacySource);

			Assert.Equal(legacySource.ChildAccesses, generatedSource.ChildAccesses);
			Assert.Equal(legacy.GetValue(TextProperty), generated.GetValue(TextProperty));
			Assert.Equal("first", generated.GetValue(TextProperty));
			Assert.Equal(legacySource.First.ListenerCount, generatedSource.First.ListenerCount);
			Assert.Equal(legacySource.Second.Child.ListenerCount, generatedSource.Second.Child.ListenerCount);
			Assert.Equal(0, generatedSource.First.Child.ListenerCount);
			Assert.Equal(1, generatedSource.Second.Child.ListenerCount);

			generatedSource.Second.Child.Name = "changed";
			Assert.Equal("changed", generated.GetValue(TextProperty));
		}

		[Fact]
		public void GeneratedIndexerBindingEvaluatesEachParentIndependently()
		{
			var generatedSource = new AlternatingItemsRoot();
			var legacySource = new AlternatingItemsRoot();
			var generated = Bind(BindingBase.Create(static (AlternatingItemsRoot vm) => vm.Items[0].Name), generatedSource);
			var legacy = Bind(new TypedBinding<AlternatingItemsRoot, string>(
				vm => (vm.Items[0].Name, true),
				null,
				new Tuple<Func<AlternatingItemsRoot, object>, string>[]
				{
					new(vm => vm, nameof(AlternatingItemsRoot.Items)),
					new(vm => vm.Items, "Item"),
					new(vm => vm.Items, "Item[0]"),
					new(vm => vm.Items[0], nameof(AlternateLeaf.Name)),
				}), legacySource);

			Assert.Equal(legacySource.ItemsAccesses, generatedSource.ItemsAccesses);
			Assert.Equal(legacy.GetValue(TextProperty), generated.GetValue(TextProperty));
			Assert.Equal(legacySource.First.ListenerCount, generatedSource.First.ListenerCount);
			Assert.Equal(legacySource.Second.ListenerCount, generatedSource.Second.ListenerCount);
			Assert.Equal(legacySource.First.Leaf.ListenerCount, generatedSource.First.Leaf.ListenerCount);
			Assert.Equal(1, generatedSource.First.ListenerCount);
			Assert.Equal(1, generatedSource.Second.ListenerCount);
			Assert.Equal(1, generatedSource.First.Leaf.ListenerCount);
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void GeneratedIndexerBroadcastInvokesBothHandlers(bool nullName)
		{
			var source = new FixedItemsRoot();
			var target = Bind(BindingBase.Create(static (FixedItemsRoot vm) => vm.Items[0].Name), source);
			source.Items.Leaf.Reads = 0;

			source.Items.Raise(nullName ? null : "");

			Assert.Equal(2, source.Items.Leaf.Reads);
			GC.KeepAlive(target);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void GeneratedIndexerBindingsObserveAllIndicesNotification(bool setBinding)
		{
			var source = new Items("first");
			MockBindable target;
			if (setBinding)
			{
				target = new MockBindable();
				target.SetBinding(TextProperty, static (Items items) => items[0]);
				target.BindingContext = source;
			}
			else
			{
				target = Bind(BindingBase.Create(static (Items items) => items[0]), source);
			}
			Assert.Equal("first", target.GetValue(TextProperty));

			source.SetSilently(0, "changed");
			source.Raise("Item[]");

			Assert.Equal("changed", target.GetValue(TextProperty));
		}

		[Fact]
		public void LegacyConstructorPreservesItsHandlerArray()
		{
			var handlers = new Tuple<Func<Node, object>, string>[]
			{
				new(node => node, nameof(Node.Child)),
				new(node => node.Child!, nameof(Node.Name)),
			};
			var binding = new TypedBinding<Node, string?>(node => (node.Child!.Name, true), null, handlers);
			handlers[1] = new(node => node, nameof(Node.Name));
			var first = new Node { Child = new Node { Name = "first" } };
			var second = new Node { Child = new Node { Name = "second" } };
			var firstTarget = Bind(binding, first);
			var secondTarget = Bind(binding.Clone(), second);

			first.Child!.Name = "first changed";
			second.Child!.Name = "second changed";
			Assert.Equal("first changed", firstTarget.GetValue(TextProperty));
			Assert.Equal("second changed", secondTarget.GetValue(TextProperty));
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

		[Theory, MemberData(nameof(Shapes))]
		public void LeafNotificationRewalksSilentlyChangedIntermediate(Shape shape)
		{
			var first = new Node { Name = "first" };
			var second = new Node { Name = "second" };
			var vm = new Node { Child = first };
			var bindable = Bind(ChildName(shape), vm);
			first.Name = "first changed";
			Assert.Equal("first changed", bindable.GetValue(TextProperty));

			vm.SetChildSilently(second);
			first.Name = "stale";

			Assert.Equal("second", bindable.GetValue(TextProperty));
			Assert.Equal(0, first.ListenerCount);
			Assert.Equal(1, second.ListenerCount);

			second.Name = "changed";
			Assert.Equal("changed", bindable.GetValue(TextProperty));
		}

		[Theory, MemberData(nameof(Shapes))]
		public void NestedWalkDuringPathGetterKeepsCurrentSubscriptions(Shape shape)
		{
			var first = new Node { Name = "first" };
			var second = new Node { Name = "second" };
			var vm = new Node { Child = first };
			var replaceOnWalk = false;
			var binding = Create<Node, string?>(shape,
				source => (source.Child!.Name, true),
				null,
				new(source => source, nameof(Node.Child)),
				new(source =>
				{
					if (replaceOnWalk)
					{
						replaceOnWalk = false;
						source.Child = second;
					}
					return source.Child;
				}, nameof(Node.Name)));
			var bindable = Bind(binding, vm);

			replaceOnWalk = true;
			vm.Raise(nameof(Node.Child));

			Assert.Equal("second", bindable.GetValue(TextProperty));
			Assert.Equal(0, first.ListenerCount);
			Assert.Equal(1, second.ListenerCount);
			second.Name = "changed";
			Assert.Equal("changed", bindable.GetValue(TextProperty));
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
		[Theory, MemberData(nameof(Shapes))]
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

		[Theory, MemberData(nameof(Shapes))]
		public void DetachedIntermediateCanBeReattached(Shape shape)
		{
			var child = new Node { Name = "child" };
			var vm = new Node { Child = child };
			var bindable = Bind(ChildName(shape), vm);

			for (var i = 0; i < 2; i++)
			{
				vm.Child = null;
				Assert.Equal(0, child.ListenerCount);
				vm.Child = child;
				Assert.Equal(1, child.ListenerCount);
				child.Name = $"reattached {i}";
				Assert.Equal(child.Name, bindable.GetValue(TextProperty));
			}
		}

		[Theory, MemberData(nameof(Shapes))]
		public void ReattachingIntermediateHandlesSynchronousNotification(Shape shape)
		{
			var child = new Node { Name = "child" };
			var vm = new Node { Child = child };
			var bindable = Bind(ChildName(shape), vm);
			vm.Child = null;
			child.OnSubscribe = () =>
			{
				child.OnSubscribe = null;
				vm.Raise(nameof(Node.Child));
			};

			vm.Child = child;

			Assert.Equal(1, child.ListenerCount);
			child.Name = "changed";
			Assert.Equal("changed", bindable.GetValue(TextProperty));
		}

		[Theory, MemberData(nameof(Shapes))]
		public void ReentrantUnapplyDoesNotRemoveAListenerTwice(Shape shape)
		{
			var child = new Node { Name = "child" };
			var vm = new Node { Child = child };
			var bindable = Bind(ChildName(shape), vm);
			child.OnUnsubscribe = () =>
			{
				child.OnUnsubscribe = null;
				bindable.RemoveBinding(TextProperty);
			};

			vm.Child = null;

			Assert.Equal(1, child.Unsubscribes);
			Assert.Equal(0, child.ListenerCount);
			Assert.Equal(0, vm.ListenerCount);
		}

		[Theory, MemberData(nameof(Shapes))]
		public void ReattachingIntermediateAfterRemovalThrows(Shape shape)
		{
			var child = new Node { Name = "child" };
			var vm = new Node { Child = child };
			var bindable = Bind(ChildName(shape), vm);
			child.OnUnsubscribe = () =>
			{
				child.OnUnsubscribe = null;
				throw new InvalidOperationException("Event removal failed");
			};

			vm.Child = null;
			Assert.Equal(0, child.ListenerCount);
			vm.Child = child;

			Assert.Equal(1, child.ListenerCount);
			child.Name = "changed";
			Assert.Equal("changed", bindable.GetValue(TextProperty));
		}

		public static IEnumerable<object[]> ShapesAndThrowingAccessors =>
			from s in Shapes
			from beforeMutation in new[] { true, false }
			select new object[] { s[0], beforeMutation };

		// The next walk removes the handler, which the accessor may or may not have added, and adds it again.
		[Theory, MemberData(nameof(ShapesAndThrowingAccessors))]
		public void ThrowingSubscriptionIsRetriedWithoutDuplicates(Shape shape, bool beforeAdding)
		{
			var child = new Node { Name = "child" };
			var vm = new Node();
			var bindable = Bind(ChildName(shape), vm);
			if (beforeAdding)
				child.BeforeSubscribe = () =>
				{
					child.BeforeSubscribe = null;
					throw new InvalidOperationException("Event addition failed");
				};
			else
				child.OnSubscribe = () =>
				{
					child.OnSubscribe = null;
					throw new InvalidOperationException("Event addition failed");
				};

			vm.Child = child;
			Assert.Equal(beforeAdding ? 0 : 1, child.ListenerCount);

			vm.Raise(nameof(Node.Child));
			Assert.Equal(1, child.ListenerCount);
			child.Name = "changed";
			Assert.Equal("changed", bindable.GetValue(TextProperty));
		}

		// The source is kept until its handler is removed, and the handler doesn't apply the binding in the meantime.
		[Theory, MemberData(nameof(ShapesAndThrowingAccessors))]
		public void ThrowingRemovalIsRetried(Shape shape, bool beforeRemoving)
		{
			var child = new Node { Name = "child" };
			var vm = new Node { Child = child };
			var gets = 0;
			var bindable = Bind(ChildName(shape, () => gets++), vm);
			if (beforeRemoving)
				child.BeforeUnsubscribe = () =>
				{
					child.BeforeUnsubscribe = null;
					throw new InvalidOperationException("Event removal failed");
				};
			else
				child.OnUnsubscribe = () =>
				{
					child.OnUnsubscribe = null;
					throw new InvalidOperationException("Event removal failed");
				};

			vm.Child = null;
			Assert.Equal(beforeRemoving ? 1 : 0, child.ListenerCount);

			gets = 0;
			child.Name = "ignored";
			Assert.Equal(0, gets);

			vm.Raise(nameof(Node.Child));
			Assert.Equal(0, child.ListenerCount);

			vm.Child = child;
			Assert.Equal(1, child.ListenerCount);
			child.Name = "changed";
			Assert.Equal("changed", bindable.GetValue(TextProperty));
		}

		// main ignored the events that an accessor raised while it added the handler.
		[Theory, MemberData(nameof(Shapes))]
		public void NotificationRaisedWhileSubscribingIsIgnored(Shape shape)
		{
			var child = new Node { Name = "child" };
			var vm = new Node();
			var gets = 0;
			var bindable = Bind(ChildName(shape, () => gets++), vm);
			child.OnSubscribe = () => child.Raise(nameof(Node.Name));
			gets = 0;

			vm.Child = child;

			Assert.Equal(1, gets);
			Assert.Equal(1, child.ListenerCount);
			Assert.Equal("child", bindable.GetValue(TextProperty));
		}

		// Every walk boxes the value again, so the handler would be added again on every notification.
		[Fact]
		public void NotifyingValueTypeThatNotifiesWhileSubscribingDoesNotRecurse()
		{
			var source = new Node { Name = "first" };
			source.OnSubscribe = () => source.Raise(nameof(Node.Name));
			var target = Bind(BindingBase.Create(static (ValueHolder vm) => vm.Value.Name), new ValueHolder(new NotifyingValue(source)));
			Assert.Equal("first", target.GetValue(TextProperty));

			source.Name = "changed";
			Assert.Equal("changed", target.GetValue(TextProperty));
			Assert.Equal(1, source.ListenerCount);
		}

		// A box is only referenced by the binding, but its event accessor registers the handler on the boxed object's source.
		[Theory, MemberData(nameof(Shapes)), Category(TestCategory.Memory)]
		public void NotifyingValueTypeSubscriptionsDoNotAccumulate(Shape shape)
		{
			var source = new Node { Name = "first" };
			var binding = Create<ValueHolder, string?>(shape,
				h => (h.Value.Name, true),
				null,
				new(h => h, nameof(ValueHolder.Value)),
				new(h => h.Value, nameof(NotifyingValue.Name)));
			var target = Bind(binding, new ValueHolder(new NotifyingValue(source)));

			for (var i = 0; i < 3; i++)
			{
				GC.Collect();
				GC.WaitForPendingFinalizers();
				source.Name = $"name {i}";
				Assert.Equal($"name {i}", target.GetValue(TextProperty));
				Assert.Equal(1, source.ListenerCount);
			}

			target.RemoveBinding(TextProperty);
			Assert.Equal(0, source.ListenerCount);
		}

		// The getter of LazyChild creates the child and notifies, but returns the value it read before. The nested walk read
		// the path later, so the outer walk must not release the child that the nested walk subscribed to.
		[Theory, MemberData(nameof(Shapes))]
		public void WalkSupersededByNestedWalkKeepsItsSubscriptions(Shape shape)
		{
			var child = new Node { Name = "child" };
			var vm = new Node { CreateLazyChild = () => child };
			var binding = Create<Node, string?>(shape,
				n => (n.LazyChild?.Name, true),
				null,
				new(n => n, nameof(Node.LazyChild)),
				new(n => n.LazyChild, nameof(Node.Name)));

			var bindable = Bind(binding, vm);

			Assert.Equal("child", bindable.GetValue(TextProperty));
			Assert.Equal(1, child.ListenerCount);
			child.Name = "changed";
			Assert.Equal("changed", bindable.GetValue(TextProperty));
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

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void LegacyAliasedBroadcastInvokesEachHandler(bool nullName)
		{
			var vm = new Node { Name = "self" };
			vm.Other = vm;
			var gets = 0;
			var target = Bind(OtherName(Shape.Legacy, () => gets++), vm);

			gets = 0;
			vm.Raise(nullName ? null : "");

			Assert.Equal(2, gets);
			GC.KeepAlive(target);
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void GeneratedAliasedBroadcastPreservesEventOrdering(bool nullName)
		{
			var vm = new Node { Name = "self" };
			var other = new Node { Name = "other" };
			vm.Other = vm;
			vm.OnSubscribe = () =>
			{
				vm.OnSubscribe = null;
				vm.PropertyChanged += (_, _) => vm.SetOtherSilently(other);
			};
			var target = Bind(BindingBase.Create(static (Node source) => source.AliasedOther.Name), vm);

			vm.Raise(nullName ? null : "");

			Assert.Equal("other", target.GetValue(TextProperty));
		}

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

		[Theory, MemberData(nameof(Shapes))]
		public void SameObjectAtTwoSlotsUsesSeparateListeners(Shape shape)
		{
			var vm = new Node { Name = "self" };
			vm.Other = vm;
			var gets = 0;
			Bind(OtherName(shape, () => gets++), vm);
			Assert.Equal(2, vm.ListenerCount);

			gets = 0;
			vm.Raise(null);
			Assert.Equal(2, gets);
		}

		[Theory, MemberData(nameof(Shapes))]
		public void MovingEarlierSlotToSharedSourceKeepsBothListeners(Shape shape)
		{
			var oldMiddle = new Node { Name = "old" };
			var shared = new Node { Name = "before" };
			oldMiddle.Other = shared;
			shared.Other = shared;
			var vm = new Node { Child = oldMiddle };
			var gets = 0;
			var binding = Create<Node, string?>(shape,
				source =>
				{
					gets++;
					return (source.Child!.Other!.Name, true);
				},
				null,
				new(source => source, nameof(Node.Child)),
				new(source => source.Child, nameof(Node.Other)),
				new(source => source.Child?.Other, nameof(Node.Name)));
			var bindable = Bind(binding, vm);

			vm.Child = shared;

			Assert.Equal(0, oldMiddle.ListenerCount);
			Assert.Equal(1, vm.ListenerCount);
			Assert.Equal(2, shared.ListenerCount);

			gets = 0;
			shared.Name = "changed";
			Assert.Equal(1, gets);
			Assert.Equal("changed", bindable.GetValue(TextProperty));
		}

		[Theory, MemberData(nameof(Shapes))]
		public void SharedSourceTracksIdentityAndPropertyChanges(Shape shape)
		{
			var shared = new Node { Name = "shared" };
			shared.Other = shared;
			var middle = new Node { Other = shared };
			var vm = new Node { Child = middle };
			var gets = 0;
			var binding = Create<Node, string?>(shape,
				source =>
				{
					gets++;
					return (source.Child!.Other!.Name, true);
				},
				null,
				new(source => source, nameof(Node.Child)),
				new(source => source.Child, nameof(Node.Other)),
				new(source => source.Child?.Other, nameof(Node.Name)));
			var bindable = Bind(binding, vm);

			vm.Child = shared;
			Assert.Equal(0, middle.ListenerCount);
			Assert.Equal(2, shared.ListenerCount);

			gets = 0;
			shared.Name = "changed";
			Assert.Equal("changed", bindable.GetValue(TextProperty));
			Assert.Equal(1, gets);

			var other = new Node { Name = "other" };
			shared.Other = other;
			Assert.Equal("other", bindable.GetValue(TextProperty));
			Assert.Equal(1, shared.ListenerCount);
			Assert.Equal(1, other.ListenerCount);

			gets = 0;
			shared.Name = "ignored";
			Assert.Equal(0, gets);
			other.Name = "updated";
			Assert.Equal("updated", bindable.GetValue(TextProperty));
		}

		static TypedBinding<Node, string?> NodeName(Shape shape, Action? onGet = null) =>
			Create<Node, string?>(shape,
				n =>
				{
					onGet?.Invoke();
					return (n.Name, true);
				},
				(n, v) => n.Name = v,
				new PathPart<Node>(n => n, nameof(Node.Name)));

		// The bindings of a recycled row observe the same item. The first of them adds its own handler, as before, and the
		// second one a handler that the others share. From the next item on, the row moves one handler.
		[Theory, MemberData(nameof(Shapes))]
		public void BindingsOfAnObjectShareOneHandler(Shape shape)
		{
			var items = new[] { "first", "second", "third" }.Select(name => new Node { Name = name, Child = new Node { Name = $"{name} child" } }).ToArray();
			var labels = new[] { new Label(), new Label(), new Label(), new Label() };
			labels[0].SetBinding(Label.TextProperty, NodeName(shape));
			labels[1].SetBinding(Label.TextProperty, ChildName(shape));
			labels[2].SetBinding(Label.TextProperty, NodeName(shape));
			labels[3].SetBinding(Label.TextProperty, NodeName(shape));
			var row = new StackLayout();
			foreach (var label in labels)
				row.Children.Add(label);

			row.BindingContext = items[0];
			Assert.Equal((2, 2), (items[0].Subscribes, items[0].ListenerCount));
			Assert.Equal(1, items[0].Child!.ListenerCount);

			for (var i = 1; i < items.Length; i++)
			{
				row.BindingContext = items[i];
				Assert.Equal((0, items[i - 1].Subscribes), (items[i - 1].ListenerCount, items[i - 1].Unsubscribes));
				Assert.Equal((1, 1), (items[i].Subscribes, items[i].ListenerCount));
				Assert.Equal(0, items[i - 1].Child!.ListenerCount);
				Assert.Equal(1, items[i].Child!.ListenerCount);
			}

			var last = items[^1];
			last.Name = "changed";
			last.Child!.Name = "child changed";
			items[0].Name = "ignored";
			Assert.Equal(new[] { "changed", "child changed", "changed", "changed" }, labels.Select(l => l.Text));
		}

		// A view model that a thousand bindings observe has two handlers: the one of the first binding, and the shared one.
		[Fact]
		public void ManyBindingsOfAnObjectShareItsHandler()
		{
			var vm = new Node { Name = "first" };
			var targets = Enumerable.Range(0, 1000).Select(_ => Bind(NodeName(Shape.Subscriber), vm)).ToList();
			Assert.Equal((2, 2), (vm.Subscribes, vm.ListenerCount));

			for (var i = 0; i < targets.Count; i += 2)
				targets[i].RemoveBinding(TextProperty);
			vm.Name = "second";
			for (var i = 0; i < targets.Count; i += 2)
				targets[i].SetBinding(TextProperty, NodeName(Shape.Subscriber));
			vm.Name = "third";

			Assert.All(targets, target => Assert.Equal("third", target.GetValue(TextProperty)));
			Assert.Equal((2, 1), (vm.Subscribes, vm.ListenerCount));

			foreach (var target in targets)
				target.RemoveBinding(TextProperty);
			Assert.Equal((2, 0), (vm.Unsubscribes, vm.ListenerCount));
		}

		[Theory, MemberData(nameof(Shapes))]
		public void BindingsOfObjectsObservedInTurnsAreEachNotifiedOnce(Shape shape)
			=> VerifyBindingsObservedInTurns(shape, nodeCount: 6, expectedHandlerCount: 2);

		// 17 live publishers in round-robin order evict the previous handler for each from the 16-entry cache.
		[Theory, MemberData(nameof(Shapes))]
		public void BindingsStillReceiveNotificationsAfterRecentHandlerEviction(Shape shape)
			=> VerifyBindingsObservedInTurns(shape, nodeCount: 17, expectedHandlerCount: 3);

		static void VerifyBindingsObservedInTurns(Shape shape, int nodeCount, int expectedHandlerCount)
		{
			var nodes = Enumerable.Range(0, nodeCount).Select(i => new Node { Name = $"node {i}" }).ToArray();
			var gets = new int[3 * nodes.Length];
			var targets = new MockBindable[gets.Length];
			for (var i = 0; i < targets.Length; i++)
			{
				var index = i;
				targets[i] = Bind(NodeName(shape, () => gets[index]++), nodes[i % nodeCount]);
			}

			Assert.All(nodes, node => Assert.Equal((expectedHandlerCount, expectedHandlerCount), (node.Subscribes, node.ListenerCount)));

			for (var nodeIndex = 0; nodeIndex < nodeCount; nodeIndex++)
			{
				Array.Clear(gets);
				nodes[nodeIndex].Name += " changed";
				for (var i = 0; i < targets.Length; i++)
					Assert.Equal(i % nodeCount == nodeIndex ? 1 : 0, gets[i]);
			}

			for (var i = 0; i < targets.Length; i++)
				Assert.Equal(nodes[i % nodeCount].Name, targets[i].GetValue(TextProperty));

			foreach (var target in targets)
				target.RemoveBinding(TextProperty);
			Assert.All(nodes, node => Assert.Equal((expectedHandlerCount, 0), (node.Unsubscribes, node.ListenerCount)));
		}

		// Bindings that share a handler are notified in the order in which they started to observe the object, where the second
		// of them added the shared handler, so a handler that other code adds between the second and the third runs after them.
		[Theory, MemberData(nameof(Shapes))]
		public void BindingsThatShareAHandlerAreNotifiedInOrderAtItsPosition(Shape shape)
			=> VerifyNotificationOrder(shape, sharingDisabled: false);

		[Theory, MemberData(nameof(Shapes))]
		public void DisablingHandlerSharingRestoresEventRegistrationOrder(Shape shape)
		{
			using var _ = DisableHandlerSharing();
			VerifyNotificationOrder(shape, sharingDisabled: true);
		}

		static IDisposable DisableHandlerSharing()
		{
			AppContext.TryGetSwitch(DisableSharingSwitch, out var previous);
			AppContext.SetSwitch(DisableSharingSwitch, true);
			return new RestoreSharingSwitch(previous);
		}

		sealed class RestoreSharingSwitch(bool previous) : IDisposable
		{
			public void Dispose() => AppContext.SetSwitch(DisableSharingSwitch, previous);
		}

		static void VerifyNotificationOrder(Shape shape, bool sharingDisabled)
		{
			var vm = new Node { Name = "before" };
			var order = new List<string>();
			void AddHandler(string name) => vm.PropertyChanged += (_, _) => order.Add(name);
			MockBindable Named(string name) => Bind(NodeName(shape, () => order.Add(name)), vm);

			AddHandler("handler added before");
			var first = Named("first");
			AddHandler("handler added after the first binding");
			var second = Named("second");
			AddHandler("handler added after the second binding");
			var third = Named("third");

			order.Clear();
			vm.Name = "after";

			Assert.Equal(sharingDisabled
				? new[] { "handler added before", "first", "handler added after the first binding", "second", "handler added after the second binding", "third" }
				: new[] { "handler added before", "first", "handler added after the first binding", "second", "third", "handler added after the second binding" },
				order);
			Assert.All(new[] { first, second, third }, target => Assert.Equal("after", target.GetValue(TextProperty)));
		}

		// A binding that user code removes while the shared handler notifies the bindings of the object isn't notified.
		[Theory, MemberData(nameof(Shapes))]
		public void BindingRemovedDuringANotificationIsNotNotifiedByIt(Shape shape)
		{
			var vm = new Node { Name = "before" };
			MockBindable? removed = null;
			var removedGets = 0;
			var first = Bind(NodeName(shape), vm);
			var second = Bind(NodeName(shape, () => removed?.RemoveBinding(TextProperty)), vm);
			removed = Bind(NodeName(shape, () => removedGets++), vm);
			removedGets = 0;

			vm.Name = "after";

			Assert.Equal(0, removedGets);
			Assert.Equal(("after", "after"), (first.GetValue(TextProperty), second.GetValue(TextProperty)));
			Assert.Equal(2, vm.ListenerCount);

			first.RemoveBinding(TextProperty);
			second.RemoveBinding(TextProperty);
			Assert.Equal(0, vm.ListenerCount);
		}

		// A binding that user code adds while the shared handler notifies the bindings of the object is notified by the next
		// notification.
		[Theory, MemberData(nameof(Shapes))]
		public void BindingAddedDuringANotificationIsNotifiedByTheNextOne(Shape shape)
		{
			var vm = new Node { Name = "before" };
			var added = new MockBindable();
			var addedGets = 0;
			var add = false;
			var first = Bind(NodeName(shape), vm);
			var second = Bind(NodeName(shape, () =>
			{
				if (!add)
					return;
				add = false;
				added.SetBinding(TextProperty, NodeName(shape, () => addedGets++));
				added.BindingContext = vm;
			}), vm);

			add = true;
			vm.Name = "after";
			Assert.Equal((1, "after"), (addedGets, added.GetValue(TextProperty)));

			vm.Name = "again";
			Assert.Equal((2, "again"), (addedGets, added.GetValue(TextProperty)));
			Assert.Equal(2, vm.ListenerCount);
			Assert.All(new[] { first, second }, target => Assert.Equal("again", target.GetValue(TextProperty)));
		}

#if DEBUG
		[Theory, MemberData(nameof(Shapes))]
		public Task CompactionBetweenSnapshotReadsDoesNotNotifyNewBinding(Shape shape) => DispatcherTest.Run(() =>
		{
			// A fresh thread has no pooled list with a larger capacity. Fill the four shared slots and leave two holes.
			var vm = new ThreadSafeNode { Name = "before" };
			var survivingGets = 0;
			var addedGets = 0;
			var own = Bind(ThreadSafeNodeName(shape), vm);
			var first = Bind(ThreadSafeNodeName(shape), vm);
			var removed1 = Bind(ThreadSafeNodeName(shape), vm);
			var removed2 = Bind(ThreadSafeNodeName(shape), vm);
			var surviving = Bind(ThreadSafeNodeName(shape, () => survivingGets++), vm);
			removed1.RemoveBinding(TextProperty);
			removed2.RemoveBinding(TextProperty);

			MockBindable? added = null;
			TypedBindingSubscriptions.SharedDispatchBetweenSnapshotReads = () =>
			{
				TypedBindingSubscriptions.SharedDispatchBetweenSnapshotReads = null;
				// The join compacts the list and places the new binding below the original count.
				added = Bind(ThreadSafeNodeName(shape, () => addedGets++), vm);
			};
			try
			{
				vm.Name = "changed";
			}
			finally
			{
				TypedBindingSubscriptions.SharedDispatchBetweenSnapshotReads = null;
			}

			Assert.NotNull(added);
			Assert.Equal(2, vm.HandlerCount);
			Assert.Equal((1, "changed"), (addedGets, added.GetValue(TextProperty)));
			Assert.Equal((2, "changed"), (survivingGets, surviving.GetValue(TextProperty)));
			vm.Name = "next";
			Assert.Equal((2, "next"), (addedGets, added.GetValue(TextProperty)));
			Assert.Equal((3, "next"), (survivingGets, surviving.GetValue(TextProperty)));
			foreach (var target in new[] { own, first, surviving, added })
				target.RemoveBinding(TextProperty);
			Assert.Equal(0, vm.HandlerCount);
		});
#endif

		[Theory, MemberData(nameof(Shapes))]
		public Task CompactionDoesNotNotifyNewBindingDuringBackgroundDispatch(Shape shape) => DispatcherTest.Run(() =>
		{
			using var started = new ManualResetEventSlim();
			using var resume = new ManualResetEventSlim();
			var vm = new ThreadSafeNode { Name = "before" };
			var registeringThread = Environment.CurrentManagedThreadId;
			var survivingGets = 0;
			var addedGets = 0;

			// The fresh thread starts with an empty subscription pool. Leave holes in its full four-slot shared list.
			var own = Bind(ThreadSafeNodeName(shape), vm);
			var first = Bind(ThreadSafeNodeName(shape, () =>
			{
				if (Environment.CurrentManagedThreadId == registeringThread)
					return;

				started.Set();
				Assert.True(resume.Wait(TimeSpan.FromSeconds(10)));
			}), vm);
			var removed1 = Bind(ThreadSafeNodeName(shape), vm);
			var removed2 = Bind(ThreadSafeNodeName(shape), vm);
			var surviving = Bind(ThreadSafeNodeName(shape, () => survivingGets++), vm);
			removed1.RemoveBinding(TextProperty);
			removed2.RemoveBinding(TextProperty);
			Assert.Equal(2, vm.HandlerCount);

			var notification = Task.Run(() => vm.Name = "changed");
			MockBindable added;
			try
			{
				Assert.True(started.Wait(TimeSpan.FromSeconds(10)));
				added = Bind(ThreadSafeNodeName(shape, () => addedGets++), vm);
				Assert.Equal(2, vm.HandlerCount);
			}
			finally
			{
				resume.Set();
				notification.WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
			}

			Assert.Equal((1, "changed"), (addedGets, added.GetValue(TextProperty)));
			Assert.Equal((2, "changed"), (survivingGets, surviving.GetValue(TextProperty)));
			vm.Name = "next";
			Assert.Equal((2, "next"), (addedGets, added.GetValue(TextProperty)));
			Assert.Equal((3, "next"), (survivingGets, surviving.GetValue(TextProperty)));
			foreach (var target in new[] { own, first, surviving, added })
				target.RemoveBinding(TextProperty);
			Assert.Equal(0, vm.HandlerCount);
		});

		[Theory]
		[InlineData(Shape.Legacy, false)]
		[InlineData(Shape.Legacy, true)]
		[InlineData(Shape.Subscriber, false)]
		[InlineData(Shape.Subscriber, true)]
		public Task BindingMovedAfterCompactionDoesNotReceiveOldNotification(Shape shape, bool returnToSource) => DispatcherTest.Run(() =>
		{
			// A fresh thread fills the four-slot shared list before the next join compacts it.
			var source = new Node { Name = "before" };
			var destination = new Node { Name = "destination" };
			var movedGets = 0;
			var move = false;
			MockBindable moved = new();
			MockBindable? added = null;
			var own = Bind(NodeName(shape), source);
			var first = Bind(NodeName(shape, () =>
			{
				if (!move)
					return;

				move = false;
				added = Bind(NodeName(shape), source);
				moved.BindingContext = destination;
				if (returnToSource)
					moved.BindingContext = source;
			}), source);
			var removed1 = Bind(NodeName(shape), source);
			var removed2 = Bind(NodeName(shape), source);
			moved.SetBinding(TextProperty, NodeName(shape, () => movedGets++));
			moved.BindingContext = source;
			removed1.RemoveBinding(TextProperty);
			removed2.RemoveBinding(TextProperty);
			Assert.Equal(2, source.ListenerCount);
			Assert.Equal(1, movedGets);

			move = true;
			source.Name = "changed";

			Assert.NotNull(added);
			// Returning may install another handler; the first binding keeps the old shared handler attached.
			if (!returnToSource)
				Assert.Equal(2, source.ListenerCount);
			Assert.Equal((returnToSource ? 3 : 2, returnToSource ? "changed" : "destination"), (movedGets, moved.GetValue(TextProperty)));

			(returnToSource ? source : destination).Name = "next";
			Assert.Equal((returnToSource ? 4 : 3, "next"), (movedGets, moved.GetValue(TextProperty)));
			foreach (var target in new[] { own, first, moved, added })
				target.RemoveBinding(TextProperty);
			Assert.Equal((0, 0), (source.ListenerCount, destination.ListenerCount));
		});

		[Theory, MemberData(nameof(Shapes))]
		public void BindingAddedBeforeSharedHandlerStartsCanReceiveCurrentNotification(Shape shape)
		{
			VerifyBindingAddedByEarlierHandler(shape, expectedGets: 2);
			using var _ = DisableHandlerSharing();
			VerifyBindingAddedByEarlierHandler(shape, expectedGets: 1);
		}

		static void VerifyBindingAddedByEarlierHandler(Shape shape, int expectedGets)
		{
			var vm = new Node { Name = "before" };
			MockBindable? added = null;
			var addedGets = 0;
			var add = false;
			var first = Bind(NodeName(shape, () =>
			{
				if (!add)
					return;

				add = false;
				added = Bind(NodeName(shape, () => addedGets++), vm);
			}), vm);
			var second = Bind(NodeName(shape), vm);

			add = true;
			vm.Name = "after";
			Assert.NotNull(added);
			Assert.Equal((expectedGets, "after"), (addedGets, added.GetValue(TextProperty)));

			vm.Name = "again";
			Assert.Equal((expectedGets + 1, "again"), (addedGets, added.GetValue(TextProperty)));
			Assert.All(new[] { first, second }, target => Assert.Equal("again", target.GetValue(TextProperty)));
		}

		// A shared subscription adds the same handler to every object that it is registered on, so that moving a row to another
		// item doesn't allocate. An event that still holds a snapshot of the handler after the subscription was reused refreshes
		// the listeners of the subscription once more, as the own handler of a listener does, and they read the right value.
		[Theory, MemberData(nameof(Shapes))]
		public void SnapshotOfAReusedSharedHandlerRefreshesItsListenersOnceMore(Shape shape)
		{
			foreach (var reuseSameSource in new[] { false, true })
			{
				var source = new Node { Name = "before" };
				var next = reuseSameSource ? source : new Node { Name = "next" };
				MockBindable[] original = [];
				MockBindable[] replacements = [];
				var replacementGets = 0;
				void Replace(object? sender, PropertyChangedEventArgs args)
				{
					source.PropertyChanged -= Replace;
					foreach (var target in original)
						target.RemoveBinding(TextProperty);
					replacements = new[] { Bind(NodeName(shape), next), Bind(NodeName(shape, () => replacementGets++), next) };
				}

				source.PropertyChanged += Replace;
				original = new[] { Bind(NodeName(shape), source), Bind(NodeName(shape), source) };
				Assert.Equal(3, source.ListenerCount);

				source.Name = "changed";
				Assert.Equal(2, next.ListenerCount);
				Assert.Equal(2, replacementGets);
				Assert.All(replacements, target => Assert.Equal(next.Name, target.GetValue(TextProperty)));
				next.Name = "again";
				Assert.Equal(3, replacementGets);
				Assert.All(replacements, target => Assert.Equal("again", target.GetValue(TextProperty)));

				foreach (var target in replacements)
					target.RemoveBinding(TextProperty);
			}
		}

		// The last binding of a shared handler leaves and joins again during a notification, and reuses its slot. The running
		// notification doesn't reach it, and the next one does.
		[Theory, MemberData(nameof(Shapes))]
		public void BindingThatRejoinsDuringANotificationIsNotNotifiedByIt(Shape shape)
		{
			var vm = new Node { Name = "before" };
			var rejoin = false;
			MockBindable? last = null;
			var rejoinedGets = 0;
			// The first binding adds its own handler; the second and the last share one, which notifies the second first.
			var first = Bind(NodeName(shape), vm);
			var second = Bind(NodeName(shape, () =>
			{
				if (!rejoin)
					return;

				rejoin = false;
				last!.RemoveBinding(TextProperty);
				last.SetBinding(TextProperty, NodeName(shape, () => rejoinedGets++));
			}), vm);
			last = Bind(NodeName(shape), vm);

			rejoin = true;
			vm.Name = "after";
			Assert.Equal((1, "after"), (rejoinedGets, last.GetValue(TextProperty)));

			vm.Name = "again";
			Assert.Equal((2, "again"), (rejoinedGets, last.GetValue(TextProperty)));
			Assert.All(new[] { first, second }, target => Assert.Equal("again", target.GetValue(TextProperty)));
		}

		// User code moves a row to another item while the shared handler of the first item notifies its bindings, and the
		// handler is reused for the other item. The notification of the first item doesn't reach the bindings that it hasn't
		// notified yet, which now observe the other item.
		[Theory, MemberData(nameof(Shapes))]
		public void BindingsMovedToAnotherObjectDuringANotificationAreNotNotifiedByIt(Shape shape)
		{
			var first = new Node { Name = "first" };
			var second = new Node { Name = "second" };
			var row = new StackLayout();
			var moverGets = 0;
			var lastGets = 0;
			var labels = new[] { new Label(), new Label(), new Label() };
			labels[0].SetBinding(Label.TextProperty, NodeName(shape));
			labels[1].SetBinding(Label.TextProperty, NodeName(shape, () =>
			{
				if (moverGets++ != 1)
					return;
				row.BindingContext = null;
				row.BindingContext = second;
			}));
			labels[2].SetBinding(Label.TextProperty, NodeName(shape, () => lastGets++));
			foreach (var label in labels)
				row.Children.Add(label);
			row.BindingContext = first;

			first.Name = "changed";

			Assert.Equal(2, lastGets);
			Assert.Equal(new[] { "second", "second", "second" }, labels.Select(l => l.Text));
			Assert.Equal((0, 1), (first.ListenerCount, second.ListenerCount));
		}

		// Adding the shared handler threw, so it may or may not be registered. The next binding of the object doesn't join it,
		// but registers another one, which the failed binding joins when it observes the object again.
		[Theory, MemberData(nameof(Shapes))]
		public void BindingDoesNotJoinASharedHandlerThatFailedToRegister(Shape shape)
		{
			var vm = new Node { Name = "before" };
			var first = Bind(NodeName(shape), vm);
			vm.BeforeSubscribe = () =>
			{
				vm.BeforeSubscribe = null;
				throw new InvalidOperationException("Event addition failed");
			};
			var binding = NodeName(shape);
			var failed = new RefreshableBindable();

			var failures = CollectFailures(binding, () =>
			{
				failed.SetBinding(TextProperty, binding);
				failed.BindingContext = vm;
			});

			Assert.Equal("Exception thrown from getter: Event addition failed", Assert.Single(failures));
			Assert.Equal(1, vm.ListenerCount);

			var third = Bind(NodeName(shape), vm);
			Assert.Equal(2, vm.ListenerCount);

			failed.Refresh();
			Assert.Equal(2, vm.ListenerCount);

			vm.Name = "after";
			Assert.All(new MockBindable[] { first, failed, third }, target => Assert.Equal("after", target.GetValue(TextProperty)));
		}

		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
		static WeakReference[] BindAndForget(Shape shape, Node source, int count) =>
			Enumerable.Range(0, count).Select(_ => new WeakReference(Bind(NodeName(shape), source))).ToArray();

		// The finalizers of collected bindings remove their listeners from the shared handler on an object that outlives them,
		// which keeps notifying the other bindings, and from the handlers on an object that no binding observes after that.
		[Theory, MemberData(nameof(Shapes)), Category(TestCategory.Memory)]
		public async Task SharedHandlerIsRemovedAfterItsLastBindingIsCollected(Shape shape)
		{
			var vm = new Node { Name = "before" };
			var survivors = new[] { Bind(NodeName(shape), vm), Bind(NodeName(shape), vm) };
			var forgotten = new Node { Name = "forgotten" };
			var collected = BindAndForget(shape, vm, 3).Concat(BindAndForget(shape, forgotten, 3)).ToArray();
			Assert.Equal((2, 2), (vm.ListenerCount, forgotten.ListenerCount));

			foreach (var target in collected)
				Assert.False(await target.WaitForCollect(), "The targets should not be kept alive by the object they observe");
			await TestHelpers.Collect();
			Assert.Equal((2, 0), (vm.ListenerCount, forgotten.ListenerCount));

			vm.Name = "after";
			Assert.All(survivors, target => Assert.Equal("after", target.GetValue(TextProperty)));

			foreach (var survivor in survivors)
				survivor.RemoveBinding(TextProperty);
			Assert.Equal(0, vm.ListenerCount);
		}

		// The object notifies after the targets of the bindings that share its handler were collected, but before their
		// finalizers ran. Their listeners leave, and the last one removes the shared handler.
		[Theory, MemberData(nameof(Shapes)), Category(TestCategory.Memory)]
		public void NotificationRemovesTheListenersOfCollectedBindings(Shape shape)
		{
			var vm = new Node { Name = "before" };
			var survivor = Bind(NodeName(shape), vm);
			var started = new ManualResetEventSlim();
			var open = new ManualResetEventSlim();
			try
			{
				BlockFinalizers(started, open);
				GC.Collect();
				Assert.True(started.Wait(TimeSpan.FromSeconds(10)), "The finalizer thread should run the gate");

				var collected = BindAndForget(shape, vm, 2);
				Assert.Equal(2, vm.ListenerCount);
				GC.Collect();
				Assert.All(collected, target => Assert.False(target.IsAlive, "The targets should not be kept alive by the object they observe"));

				vm.Name = "after";
				Assert.Equal("after", survivor.GetValue(TextProperty));
				Assert.Equal(1, vm.ListenerCount);
			}
			finally
			{
				open.Set();
			}

			GC.WaitForPendingFinalizers();
			GC.Collect();
			GC.WaitForPendingFinalizers();
			Assert.Equal(1, vm.ListenerCount);

			survivor.RemoveBinding(TextProperty);
			Assert.Equal(0, vm.ListenerCount);
		}

		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
		static WeakReference BindAndRemove(Shape shape)
		{
			var vm = new Node { Name = "vm" };
			var targets = Enumerable.Range(0, 3).Select(_ => Bind(NodeName(shape), vm)).ToArray();
			Assert.Equal(2, vm.ListenerCount);
			foreach (var target in targets)
				target.RemoveBinding(TextProperty);
			Assert.Equal(0, vm.ListenerCount);
			return new WeakReference(vm);
		}

		// A thread keeps the handlers that it used last, so that the next bindings of their objects find them. They don't keep
		// the objects alive.
		[Theory, MemberData(nameof(Shapes)), Category(TestCategory.Memory)]
		public async Task ObjectIsCollectableAfterItsBindingsStopObservingIt(Shape shape)
		{
			var vm = BindAndRemove(shape);

			Assert.False(await vm.WaitForCollect(), "The object should not be kept alive after its bindings stopped observing it");
		}

		// Another thread notifies changes of a property that no binding observes, while this thread adds and removes bindings
		// that share the handler, and the finalizer thread removes the listeners of the bindings that were collected.
		[Fact]
		public void SharedHandlerWorksWithOtherThreads()
		{
			var vm = new ThreadSafeNode { Name = "first" };
			var kept = new List<MockBindable>();
			using var stop = new CancellationTokenSource();
			var notifier = Task.Run(() =>
			{
				var unrelated = new PropertyChangedEventArgs("Unrelated");
				while (!stop.IsCancellationRequested)
					vm.Raise(unrelated);
			});

			try
			{
				for (var i = 0; i < 2000; i++)
				{
					if (i % 3 == 0)
						kept.Add(Bind(ThreadSafeNodeName(), vm));
					else
						BindAndForget(vm);

					if (i % 7 == 0)
					{
						kept[0].RemoveBinding(TextProperty);
						kept.RemoveAt(0);
					}

					if (i % 100 == 0)
					{
						GC.Collect();
						vm.Name = $"name {i}";
						Assert.All(kept, target => Assert.Equal(vm.Name, target.GetValue(TextProperty)));
					}
				}
			}
			finally
			{
				stop.Cancel();
				notifier.Wait();
			}

			foreach (var target in kept)
				target.RemoveBinding(TextProperty);
			for (var i = 0; i < 2; i++)
			{
				GC.Collect();
				GC.WaitForPendingFinalizers();
			}

			Assert.Equal(0, vm.HandlerCount);
		}

		static TypedBinding<ThreadSafeNode, string?> ThreadSafeNodeName() =>
			new(n => (n.Name, true), null, 1, static (ThreadSafeNode source, ref TypedBindingListeners listeners) => listeners.Listen(source, nameof(ThreadSafeNode.Name)));

		static TypedBinding<ThreadSafeNode, string?> ThreadSafeNodeName(Shape shape, Action? onGet = null) =>
			Create<ThreadSafeNode, string?>(shape, vm =>
			{
				onGet?.Invoke();
				return (vm.Name, true);
			}, null, new PathPart<ThreadSafeNode>(static vm => vm, nameof(ThreadSafeNode.Name)));

		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
		static void BindAndForget(ThreadSafeNode source) => Bind(ThreadSafeNodeName(), source);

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

			items.SetSilently(3, "via Item[]");
			items.Raise("Item[]");
			Assert.Equal("via Item[]", bindable.GetValue(TextProperty));

			gets = 0;
			items[4] = "unrelated";
			items.Raise("Other[]");
			items.Raise("Items[]");
			Assert.Equal(0, gets);
		}

		[Theory]
		[InlineData("Entry[]", "Entry[key]", true)]
		[InlineData("Entry[]", "Entry[0]", true)]
		[InlineData("Entry[]", "Other[0]", false)]
		[InlineData("Entry[]", "Entry", false)]
		[InlineData("Entry[]", "EntrySuffix[0]", false)]
		[InlineData("Entry[1]", "Entry[0]", false)]
		public void GeneralIndexerNotificationMatchesOnlyItsIndexer(string notification, string observed, bool updates)
		{
			var source = new Items("initial");
			var binding = Create<Items, string>(Shape.Subscriber, items => (items[0], true), null, new PathPart<Items>(items => items, observed));
			var target = Bind(binding, source);

			source.SetSilently(0, "changed");
			source.Raise(notification);

			Assert.Equal(updates ? "changed" : "initial", target.GetValue(TextProperty));
		}

		[Theory, MemberData(nameof(Shapes))]
		public void IndexerBroadcastInvokesEachLogicalListener(Shape shape)
		{
			var items = new Items("a", "b", "c", "d");
			var vm = new Node { Items = items };
			var gets = 0;
			Bind(ItemsAt3(shape, () => gets++), vm);
			Assert.Equal(2, items.ListenerCount);

			gets = 0;
			items.Raise(null);
			Assert.Equal(2, gets);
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

		[Theory, MemberData(nameof(Shapes))]
		public void SynchronousNotificationDuringSubscribeDoesNotDuplicateListeners(Shape shape)
		{
			var child = new Node { Name = "child" };
			var vm = new Node { Child = child };
			child.OnSubscribe = () =>
			{
				child.OnSubscribe = null;
				vm.Raise(nameof(Node.Child));
			};

			var bindable = Bind(ChildName(shape), vm);

			Assert.Equal(1, vm.ListenerCount);
			Assert.Equal(1, child.ListenerCount);
			child.Name = "changed";
			Assert.Equal("changed", bindable.GetValue(TextProperty));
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
		[Theory, MemberData(nameof(Shapes))]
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
			Assert.Equal(2, items.ListenerCount);

			items.Add(new Node { Name = "zero" });
			var one = new Node { Name = "one" };
			items.Add(one);
			Assert.Equal("one", bindable.GetValue(TextProperty));
			Assert.Equal(1, one.ListenerCount);
		}

		// A property of the path that throws is user code: its exception is reported and thrown, as from a reflection
		// binding, and the parts before it stay observed.
		[Theory, MemberData(nameof(Shapes))]
		public void ThrowingPropertyInsidePathIsReportedAndThrown(Shape shape)
		{
			var child = new Node { Name = "child" };
			var vm = new Node { Child = child };
			var binding = Create<Node, string?>(shape,
				n => (n.ThrowingChild?.Name, true),
				null,
				new(n => n, nameof(Node.ThrowingChild)),
				new(n => n.ThrowingChild, nameof(Node.Name)));
			binding.Mode = BindingMode.OneWay;
			var bindable = new MockBindable();
			bindable.SetBinding(TextProperty, binding);

			vm.ThrowFromChild = true;
			var failures = CollectFailures(binding, () => Assert.Throws<NullReferenceException>(() => bindable.BindingContext = vm));
			Assert.Equal("Exception thrown from getter: Object reference not set to an instance of an object.", Assert.Single(failures));
			Assert.Equal(1, vm.ListenerCount);

			vm.ThrowFromChild = false;
			vm.Raise(nameof(Node.ThrowingChild));
			Assert.Equal("child", bindable.GetValue(TextProperty));
			Assert.Equal(1, child.ListenerCount);

			vm.ThrowFromChild = true;
			failures = CollectFailures(binding, () => Assert.Throws<NullReferenceException>(() => vm.Raise(nameof(Node.ThrowingChild))));
			Assert.Single(failures);
			Assert.Equal("child", bindable.GetValue(TextProperty));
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
		public void TwoWayTargetChangeRewalksSilentlyChangedIntermediate(Shape shape)
		{
			var first = new Node { Name = "first" };
			var second = new Node { Name = "second" };
			var vm = new Node { Child = first };
			var bindable = Bind(ChildName(shape), vm, BindingMode.TwoWay);

			vm.SetChildSilently(second);
			bindable.SetValue(TextProperty, "from target");

			Assert.Equal("from target", second.Name);
			Assert.Equal(0, first.ListenerCount);
			Assert.Equal(1, second.ListenerCount);
			second.Name = "from source";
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

		[Theory, MemberData(nameof(Shapes)), Category(TestCategory.Memory)]
		public async Task DetachedSourceIsCollectableWhileBindingRemainsAlive(Shape shape)
		{
			var vm = new Node();
			var bindable = Bind(ChildName(shape), vm);
			var weak = new Func<WeakReference>(() =>
			{
				var child = new Node { Name = "child" };
				vm.Child = child;
				Assert.Equal("child", bindable.GetValue(TextProperty));
				vm.Child = null;
				Assert.Equal(0, child.ListenerCount);
				return new WeakReference(child);
			})();

			Assert.False(await weak.WaitForCollect(), "A detached path segment should not be kept alive");
			GC.KeepAlive(bindable);
		}

		[Theory, MemberData(nameof(Shapes))]
		public void AliasedBroadcastQueuesEachNotification(Shape shape)
		{
			var pending = new Queue<Action>();
			DispatcherProviderStubOptions.IsInvokeRequired = () => true;
			DispatcherProviderStubOptions.InvokeOnMainThread = pending.Enqueue;
			var previous = DispatcherProvider.Current;
			using var provider = new DispatcherProviderStub();
			DispatcherProvider.SetCurrent(provider);

			try
			{
				var vm = new Node { Name = "self" };
				vm.Other = vm;
				var gets = 0;
				var bindable = Bind(OtherName(shape, () => gets++), vm);
				gets = 0;

				vm.Raise(null);
				Assert.Equal(2, pending.Count);
				pending.Dequeue()();
				pending.Dequeue()();

				Assert.Equal(2, gets);
				GC.KeepAlive(bindable);
			}
			finally
			{
				DispatcherProvider.SetCurrent(previous);
				DispatcherProviderStubOptions.IsInvokeRequired = null;
				DispatcherProviderStubOptions.InvokeOnMainThread = null;
			}
		}

		[Theory, MemberData(nameof(Shapes))]
		public void QueuedNotificationDoesNotApplyAfterUnapply(Shape shape)
		{
			var pending = new Queue<Action>();
			DispatcherProviderStubOptions.IsInvokeRequired = () => true;
			DispatcherProviderStubOptions.InvokeOnMainThread = pending.Enqueue;
			var previous = DispatcherProvider.Current;
			using var provider = new DispatcherProviderStub();
			DispatcherProvider.SetCurrent(provider);

			try
			{
				var child = new Node { Name = "child" };
				var vm = new Node { Child = child };
				var gets = 0;
				var bindable = Bind(ChildName(shape, () => gets++), vm);
				gets = 0;

				child.Name = "queued";
				Assert.Single(pending);
				bindable.RemoveBinding(TextProperty);
				pending.Dequeue()();

				Assert.Equal(0, gets);
			}
			finally
			{
				DispatcherProvider.SetCurrent(previous);
				DispatcherProviderStubOptions.IsInvokeRequired = null;
				DispatcherProviderStubOptions.InvokeOnMainThread = null;
			}
		}

		[Theory, MemberData(nameof(Shapes))]
		public void QueuedNotificationAfterContextSwapUsesNewSource(Shape shape)
		{
			var pending = new Queue<Action>();
			DispatcherProviderStubOptions.IsInvokeRequired = () => true;
			DispatcherProviderStubOptions.InvokeOnMainThread = pending.Enqueue;
			var previous = DispatcherProvider.Current;
			using var provider = new DispatcherProviderStub();
			DispatcherProvider.SetCurrent(provider);

			try
			{
				var first = new Node { Child = new Node { Name = "first" } };
				var second = new Node { Child = new Node { Name = "second" } };
				var gets = 0;
				var bindable = Bind(ChildName(shape, () => gets++), first);

				first.Child.Name = "queued";
				Assert.Single(pending);
				bindable.BindingContext = second;
				Assert.Equal("second", bindable.GetValue(TextProperty));

				gets = 0;
				pending.Dequeue()();
				Assert.Equal(1, gets);
				Assert.Equal("second", bindable.GetValue(TextProperty));
				Assert.Equal(0, first.Child.ListenerCount);
				Assert.Equal(1, second.Child.ListenerCount);
			}
			finally
			{
				DispatcherProvider.SetCurrent(previous);
				DispatcherProviderStubOptions.IsInvokeRequired = null;
				DispatcherProviderStubOptions.InvokeOnMainThread = null;
			}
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

		[Theory, MemberData(nameof(Shapes))]
		public void QueuedRootNotificationDoesNotResubscribeAfterUnapply(Shape shape)
		{
			var pending = new Queue<Action>();
			DispatcherProviderStubOptions.IsInvokeRequired = () => true;
			DispatcherProviderStubOptions.InvokeOnMainThread = pending.Enqueue;
			var previous = DispatcherProvider.Current;
			using var provider = new DispatcherProviderStub();
			DispatcherProvider.SetCurrent(provider);

			try
			{
				var gets = 0;
				var vm = new Node { Name = "first" };
				var binding = Create<Node, string?>(shape,
					node =>
					{
						gets++;
						return (node.Name, true);
					},
					null,
					new PathPart<Node>(node => node, nameof(Node.Name)));
				var target = Bind(binding, vm);
				gets = 0;

				vm.Name = "queued";
				Assert.Single(pending);
				target.RemoveBinding(TextProperty);
				pending.Dequeue()();

				Assert.Equal(0, gets);
				Assert.Equal(0, vm.ListenerCount);
			}
			finally
			{
				DispatcherProvider.SetCurrent(previous);
				DispatcherProviderStubOptions.IsInvokeRequired = null;
				DispatcherProviderStubOptions.InvokeOnMainThread = null;
			}
		}

		[Fact]
		public void RootOnlySubscriberSkipsWalkUntilSourceChanges()
		{
			var first = new Node { Name = "first" };
			var second = new Node { Name = "second" };
			var walks = 0;
			var binding = new TypedBinding<Node, string?>(
				static source => (source.Name, true),
				null,
				listenerCount: 1,
				(Node source, ref TypedBindingListeners listeners) =>
				{
					walks++;
					listeners.Listen(source, nameof(Node.Name));
				});
			var bindable = Bind(binding, first);
			Assert.Equal(1, walks);

			first.Name = "first changed";
			Assert.Equal("first changed", bindable.GetValue(TextProperty));
			Assert.Equal(1, walks);

			bindable.BindingContext = second;
			Assert.Equal("second", bindable.GetValue(TextProperty));
			Assert.Equal(2, walks);
			Assert.Equal(0, first.ListenerCount);
			Assert.Equal(1, second.ListenerCount);

			first.Name = "detached";
			Assert.Equal("second", bindable.GetValue(TextProperty));
			second.Name = "second changed";
			Assert.Equal("second changed", bindable.GetValue(TextProperty));
			Assert.Equal(2, walks);
		}

		[Fact]
		public void SingleListenerOnAnotherObjectStillRewalks()
		{
			var first = new Node { Name = "first" };
			var second = new Node { Name = "second" };
			var vm = new Node { Child = first };
			var binding = new TypedBinding<Node, string?>(
				static source => (source.Child?.Name, true),
				null,
				listenerCount: 1,
				static (Node source, ref TypedBindingListeners listeners) => listeners.Listen(source.Child, nameof(Node.Name)));
			var bindable = Bind(binding, vm);

			vm.SetChildSilently(second);
			first.Name = "stale";

			Assert.Equal("second", bindable.GetValue(TextProperty));
			Assert.Equal(0, first.ListenerCount);
			Assert.Equal(1, second.ListenerCount);
		}

		[Theory]
		[InlineData(0)]
		[InlineData(2)]
		[InlineData(5)]
		public void ListenerCountOnlyReservesSubscriptions(int listenerCount)
		{
			var child = new Node { Name = "child" };
			var vm = new Node { Child = child };
			var binding = new TypedBinding<Node, string?>(
				static source => (source.Child?.Name, true),
				null,
				listenerCount,
				static (Node source, ref TypedBindingListeners listeners) =>
				{
					listeners.Listen(source, nameof(Node.Child));
					var child = source.Child;
					if (child is null)
						return;
					listeners.Listen(child, nameof(Node.Name));
				});
			var bindable = Bind(binding, vm);
			Assert.Equal(1, vm.ListenerCount);
			Assert.Equal(1, child.ListenerCount);

			child.Name = "changed";
			Assert.Equal("changed", bindable.GetValue(TextProperty));

			vm.Child = null;
			Assert.Equal(0, child.ListenerCount);

			var other = new Node { Name = "other" };
			vm.Child = other;
			Assert.Equal("other", bindable.GetValue(TextProperty));
			Assert.Equal(1, vm.ListenerCount);
			Assert.Equal(1, other.ListenerCount);
		}

		[Fact]
		public void SubscriberCanChangeObservedNameOnSameObject()
		{
			var child = new Node { Name = "first" };
			var vm = new Node { Child = child };
			var observeName = true;
			var gets = 0;
			var binding = new TypedBinding<Node, string?>(
				source =>
				{
					gets++;
					return (source.Child?.Name, true);
				},
				null,
				listenerCount: 2,
				(Node source, ref TypedBindingListeners listeners) =>
				{
					listeners.Listen(source, nameof(Node.Child));
					if (source.Child is { } current)
						listeners.Listen(current, observeName ? nameof(Node.Name) : nameof(Node.Other));
				});
			var bindable = Bind(binding, vm);

			observeName = false;
			vm.Raise(nameof(Node.Child));
			Assert.Equal(1, child.ListenerCount);

			gets = 0;
			child.SetNameSilently("second");
			child.Raise(nameof(Node.Name));
			Assert.Equal(0, gets);
			Assert.Equal("first", bindable.GetValue(TextProperty));

			child.Raise(nameof(Node.Other));
			Assert.Equal(1, gets);
			Assert.Equal("second", bindable.GetValue(TextProperty));
		}

		[Fact]
		public void EqualPropertyNamesDoNotResubscribe()
		{
			var vm = new Node { Name = "first" };
			var binding = new TypedBinding<Node, string?>(
				static source => (source.Name, true),
				null,
				listenerCount: 2,
				static (Node source, ref TypedBindingListeners listeners) =>
				{
					listeners.Listen(source, new string(nameof(Node.Name).AsSpan()));
					listeners.Listen(source.Child, nameof(Node.Name));
				});
			var bindable = Bind(binding, vm);
			var subscribes = vm.Subscribes;

			for (var i = 0; i < 3; i++)
				vm.Name = $"name {i}";

			Assert.Equal("name 2", bindable.GetValue(TextProperty));
			Assert.Equal(subscribes, vm.Subscribes);
			Assert.Equal(1, vm.ListenerCount);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ValueThatCannotNotifyRemovesHandlerAtItsPosition(bool failFirstRemoval)
		{
			var child = new Node { Name = "child" };
			var vm = new Node { Child = child };
			var observeChild = true;
			var binding = new TypedBinding<Node, string?>(
				static source => (source.Child?.Name, true),
				null,
				listenerCount: 2,
				(Node source, ref TypedBindingListeners listeners) =>
				{
					listeners.Listen(source, nameof(Node.Child));
					if (observeChild)
						listeners.Listen(source.Child, nameof(Node.Name));
					else
						listeners.Listen(new Frame { Child = source.Child }, nameof(Frame.Child));
				});
			var bindable = Bind(binding, vm);
			Assert.Equal(1, child.ListenerCount);

			if (failFirstRemoval)
				child.BeforeUnsubscribe = () =>
				{
					child.BeforeUnsubscribe = null;
					throw new InvalidOperationException("Event removal failed");
				};

			observeChild = false;
			vm.Raise(nameof(Node.Child));

			if (failFirstRemoval)
			{
				Assert.Equal(1, child.Unsubscribes);
				Assert.Equal(1, child.ListenerCount);
				vm.Raise(nameof(Node.Child));
				Assert.Equal(2, child.Unsubscribes);
			}

			Assert.Equal(0, child.ListenerCount);
			Assert.Equal(1, vm.ListenerCount);
			GC.KeepAlive(bindable);
		}

		[Fact]
		public void LegacyNullHandlerKeepsTheFollowingPositions()
		{
			var child = new Node { Name = "child" };
			var vm = new Node { Child = child };
			var binding = new TypedBinding<Node, string?>(
				static source => (source.Child?.Name, true),
				null,
				new Tuple<Func<Node, object>, string>[]
				{
					new(static source => source, nameof(Node.Child)),
					null!,
					new(static source => source.Child!, nameof(Node.Name)),
				});
			var bindable = Bind(binding, vm);
			Assert.Equal(1, vm.ListenerCount);
			Assert.Equal(1, child.ListenerCount);

			child.Name = "changed";
			Assert.Equal("changed", bindable.GetValue(TextProperty));
			var other = new Node { Name = "other" };
			vm.Child = other;
			Assert.Equal("other", bindable.GetValue(TextProperty));
			Assert.Equal(0, child.ListenerCount);
			Assert.Equal(1, other.ListenerCount);
		}

		// main kept listening to the previous object when a position stopped reporting an object that can notify.
		[Theory, MemberData(nameof(Shapes))]
		public void NonNotifyingPartReleasesPreviousListener(Shape shape)
		{
			var notifying = new Node { Name = "notifying" };
			var vm = new Node { Value = notifying };
			var gets = 0;
			var binding = Create<Node, string?>(shape,
				n =>
				{
					gets++;
					return (n.Value is Node node ? node.Name : n.Value?.ToString(), true);
				},
				null,
				new(n => n, nameof(Node.Value)),
				new(n => n.Value, nameof(Node.Name)));
			var bindable = Bind(binding, vm);
			Assert.Equal("notifying", bindable.GetValue(TextProperty));
			Assert.Equal(1, notifying.ListenerCount);

			vm.Value = "plain";
			Assert.Equal("plain", bindable.GetValue(TextProperty));
			Assert.Equal(0, notifying.ListenerCount);

			gets = 0;
			notifying.Name = "ignored";
			Assert.Equal(0, gets);
		}

		// main kept the old listener when user code walked the path again while it was being removed.
		[Theory, MemberData(nameof(Shapes))]
		public void ReentrantWalkWhileMovingAListenerDoesNotDuplicateIt(Shape shape)
		{
			var first = new Node { Name = "first" };
			var second = new Node { Name = "second" };
			var vm = new Node { Child = first };
			var bindable = Bind(ChildName(shape), vm);
			first.OnUnsubscribe = () =>
			{
				first.OnUnsubscribe = null;
				vm.Raise(nameof(Node.Child));
			};

			vm.Child = second;

			Assert.Equal("second", bindable.GetValue(TextProperty));
			Assert.Equal(1, vm.ListenerCount);
			Assert.Equal(0, first.ListenerCount);
			Assert.Equal(1, second.ListenerCount);
			second.Name = "changed";
			Assert.Equal("changed", bindable.GetValue(TextProperty));
		}

		// User code in the add accessor moves the path to another object that forwards its subscriptions to the same
		// publisher. Removing the handler from the first object must not remove the registration of the second one.
		[Theory, MemberData(nameof(Shapes))]
		public void MovingThePathWhileAddingKeepsOneRegistrationOnASharedPublisher(Shape shape)
		{
			var publisher = new CountingNotifier();
			var first = new Forwarder(publisher, "first");
			var second = new Forwarder(publisher, "second");
			var vm = new Node();
			var bindable = Bind(ValueName(shape), vm);
			first.OnSubscribe = () =>
			{
				first.OnSubscribe = null;
				vm.Value = second;
			};

			vm.Value = first;

			Assert.Equal("second", bindable.GetValue(TextProperty));
			Assert.Equal(1, publisher.ListenerCount);
			second.Name = "changed";
			Assert.Equal("changed", bindable.GetValue(TextProperty));
		}

		// User code in the remove accessor moves the path twice. Only the latest object keeps a handler.
		[Theory, MemberData(nameof(Shapes))]
		public void MovingThePathWhileRemovingKeepsOnlyTheLatestSubscription(Shape shape)
		{
			var first = new Node { Name = "first" };
			var second = new Node { Name = "second" };
			var third = new Node { Name = "third" };
			var vm = new Node { Child = first };
			var bindable = Bind(ChildName(shape), vm);
			first.OnUnsubscribe = () =>
			{
				first.OnUnsubscribe = null;
				vm.Child = second;
				vm.Child = third;
			};

			vm.Child = null;

			Assert.Equal("third", bindable.GetValue(TextProperty));
			Assert.Equal(0, first.ListenerCount);
			Assert.Equal(0, second.ListenerCount);
			Assert.Equal(1, third.ListenerCount);
			third.Name = "changed";
			Assert.Equal("changed", bindable.GetValue(TextProperty));
		}

		// User code in the remove accessor moves the path and then throws: the removal is retried.
		[Theory, MemberData(nameof(Shapes))]
		public void ThrowingRemovalThatMovesThePathIsRetried(Shape shape)
		{
			var first = new Node { Name = "first" };
			var second = new Node { Name = "second" };
			var vm = new Node { Child = first };
			var bindable = Bind(ChildName(shape), vm);
			first.BeforeUnsubscribe = () =>
			{
				first.BeforeUnsubscribe = null;
				vm.Child = second;
				throw new InvalidOperationException("Event removal failed");
			};

			vm.Child = null;

			Assert.Equal("second", bindable.GetValue(TextProperty));
			Assert.Equal(0, first.ListenerCount);
			Assert.Equal(1, second.ListenerCount);
		}

		// The remove accessor of the source throws once while the binding context changes. The failure is reported instead
		// of escaping, and the apply of the new context retries the removal.
		[Theory, MemberData(nameof(Shapes))]
		public void ThrowingRemovalDuringUnapplyIsReportedAndRetried(Shape shape)
		{
			var vm = new Node { Child = new Node { Name = "child" } };
			var binding = ChildName(shape);
			var bindable = Bind(binding, vm);
			vm.BeforeUnsubscribe = () =>
			{
				vm.BeforeUnsubscribe = null;
				throw new InvalidOperationException("Event removal failed");
			};

			var failures = CollectFailures(binding, () => bindable.BindingContext = null);

			Assert.Equal("Exception thrown while removing a property change handler: Event removal failed", Assert.Single(failures));
			Assert.Equal(0, vm.ListenerCount);
			Assert.Equal(0, vm.Child!.ListenerCount);
		}

		// The remove accessor of the source throws once while the binding is removed. The removal of the binding completes,
		// and the handler, which doesn't apply the binding anymore, is removed when the source notifies.
		[Theory, MemberData(nameof(Shapes))]
		public void FailedRemovalOfAHandlerStillRemovesTheBinding(Shape shape)
		{
			var vm = new Node { Name = "name" };
			var gets = 0;
			var binding = Create<Node, string?>(shape,
				n =>
				{
					gets++;
					return (n.Name, true);
				},
				null,
				new PathPart<Node>(n => n, nameof(Node.Name)));
			var bindable = Bind(binding, vm);
			vm.BeforeUnsubscribe = () =>
			{
				vm.BeforeUnsubscribe = null;
				throw new InvalidOperationException("Event removal failed");
			};

			var failures = CollectFailures(binding, () => bindable.RemoveBinding(TextProperty));

			Assert.Equal("Exception thrown while removing a property change handler: Event removal failed", Assert.Single(failures));
			Assert.Equal(1, vm.ListenerCount);
			gets = 0;
			vm.Name = "changed";
			Assert.Equal(0, gets);

			// The next walk of the binding retries the removal.
			bindable.SetBinding(TextProperty, binding);
			Assert.Equal(1, vm.ListenerCount);
			vm.Name = "again";
			Assert.Equal("again", bindable.GetValue(TextProperty));
		}

		// The remove accessor of the child throws once while the binding is removed. The handler of the root is still
		// removed, and the next walk retries the removal from the child.
		[Theory, MemberData(nameof(Shapes))]
		public void FailedRemovalOfOneHandlerStillRemovesTheOthers(Shape shape)
		{
			var child = new Node { Name = "child" };
			var vm = new Node { Child = child };
			var binding = ChildName(shape);
			var bindable = Bind(binding, vm);
			child.BeforeUnsubscribe = () =>
			{
				child.BeforeUnsubscribe = null;
				throw new InvalidOperationException("Event removal failed");
			};

			var failures = CollectFailures(binding, () => bindable.RemoveBinding(TextProperty));

			Assert.Single(failures);
			Assert.Equal(0, vm.ListenerCount);
			Assert.Equal(1, child.ListenerCount);

			bindable.SetBinding(TextProperty, binding);
			Assert.Equal(1, vm.ListenerCount);
			Assert.Equal(1, child.ListenerCount);
			child.Name = "changed";
			Assert.Equal("changed", bindable.GetValue(TextProperty));
		}

		// A handler of the diagnostic that the failed removal reports changes the binding context while the binding is
		// removed. The removed binding doesn't observe the new context, and the handler that it couldn't remove is inert.
		[Theory, MemberData(nameof(Shapes))]
		public void DiagnosticHandlerThatChangesTheContextDuringRemovalDoesNotReactivateTheBinding(Shape shape)
		{
			var first = new Node { Child = new Node { Name = "first" } };
			var second = new Node { Child = new Node { Name = "second" } };
			var gets = 0;
			var binding = ChildName(shape, () => gets++);
			var bindable = Bind(binding, first);
			first.BeforeUnsubscribe = () =>
			{
				first.BeforeUnsubscribe = null;
				throw new InvalidOperationException("Event removal failed");
			};

			var failures = CollectFailures(binding, () => bindable.RemoveBinding(TextProperty), () => bindable.BindingContext = second);

			Assert.Single(failures);
			Assert.Equal(0, second.ListenerCount);
			Assert.Equal(0, second.Child!.ListenerCount);
			gets = 0;
			second.Child.Name = "changed";
			second.Raise(nameof(Node.Child));
			first.Raise(nameof(Node.Child));
			Assert.Equal(0, gets);
		}

		// The event accessor of one object throws while the binding observes it. The walk continues, so that the rest of the
		// path stays observed, the failure is reported once, and the next walk adds the handler again.
		[Theory, MemberData(nameof(Shapes))]
		public void ThrowingSubscriptionDoesNotStopTheWalk(Shape shape)
		{
			var child = new Node { Name = "child" };
			var other = new Node { Name = "other" };
			var vm = new Node { Child = child, Other = other };
			var binding = Create<Node, string?>(shape,
				n => ($"{n.Child?.Name} {n.Other?.Name}", true),
				null,
				new(n => n, nameof(Node.Child)),
				new(n => n.Child, nameof(Node.Name)),
				new(n => n, nameof(Node.Other)),
				new(n => n.Other, nameof(Node.Name)));
			child.BeforeSubscribe = () =>
			{
				child.BeforeSubscribe = null;
				throw new InvalidOperationException("Event addition failed");
			};
			MockBindable? bindable = null;

			var failures = CollectFailures(binding, () => bindable = Bind(binding, vm));

			Assert.Equal("Exception thrown from getter: Event addition failed", Assert.Single(failures));
			Assert.Equal("child other", bindable!.GetValue(TextProperty));
			Assert.Equal(2, vm.ListenerCount);
			Assert.Equal(1, other.ListenerCount);
			other.Name = "changed";
			Assert.Equal("child changed", bindable.GetValue(TextProperty));
			Assert.Equal(1, child.ListenerCount);
			child.Name = "updated";
			Assert.Equal("updated changed", bindable.GetValue(TextProperty));
		}

		// A handler of the diagnostic that the failed removal reports removes the binding again. The removal completes and is
		// reported once, although the event accessor keeps throwing.
		[Theory, MemberData(nameof(Shapes))]
		public void DiagnosticHandlerThatRemovesTheBindingDuringItsRemovalDoesNotRecurse(Shape shape)
		{
			var vm = new Node { Child = new Node { Name = "child" } };
			var binding = ChildName(shape);
			var bindable = Bind(binding, vm);
			vm.BeforeUnsubscribe = () => throw new InvalidOperationException("Event removal failed");

			var failures = CollectFailures(binding, () => bindable.RemoveBinding(TextProperty), () => bindable.RemoveBinding(TextProperty));

			Assert.Equal("Exception thrown while removing a property change handler: Event removal failed", Assert.Single(failures));
			Assert.Equal(0, vm.Child.ListenerCount);
			vm.Child.Name = "changed";
			Assert.Equal("child", bindable.GetValue(TextProperty));
		}

		// A handler of the diagnostic that the failed removal reports applies the bindings of the target again. The removed
		// relative-source binding doesn't observe the ancestors again, so a later change of their context doesn't apply it.
		[Theory, MemberData(nameof(Shapes))]
		public void DiagnosticHandlerThatAppliesTheBindingsDuringRemovalDoesNotObserveTheAncestors(Shape shape)
		{
			var vm = new Node { Name = "ancestor" };
			var stack = new StackLayout { BindingContext = vm };
			var label = new RefreshableLabel();
			stack.Children.Add(label);
			var binding = Create<Node, string?>(shape, n => (n.Name, true), null, new PathPart<Node>(n => n, nameof(Node.Name)));
			binding.Source = new RelativeBindingSource(RelativeBindingSourceMode.FindAncestorBindingContext, typeof(Node), 1);
			label.SetBinding(Label.TextProperty, binding);
			Assert.Equal("ancestor", label.Text);
			vm.BeforeUnsubscribe = () =>
			{
				vm.BeforeUnsubscribe = null;
				throw new InvalidOperationException("Event removal failed");
			};

			var failures = CollectFailures(binding, () => label.RemoveBinding(Label.TextProperty), label.Refresh);

			Assert.Single(failures);
			stack.BindingContext = new Node { Name = "other" };
			vm.Name = "changed";
			Assert.Equal("ancestor", label.Text);
		}

		// The event accessor of one object throws while the binding observes it, and a later part of the path is no longer an
		// object that notifies. The binding still releases the object that was there.
		[Theory, MemberData(nameof(Shapes))]
		public void ThrowingSubscriptionDoesNotSkipReleasingALaterPart(Shape shape)
		{
			var other = new Node { Name = "other" };
			var vm = new Node { Child = new Node { Name = "child" }, Value = other };
			var binding = Create<Node, string?>(shape,
				n => (n.Child?.Name, true),
				null,
				new(n => n, nameof(Node.Child)),
				new(n => n.Child, nameof(Node.Name)),
				new(n => n, nameof(Node.Value)),
				new(n => n.Value, nameof(Node.Name)));
			Bind(binding, vm);
			Assert.Equal(1, other.ListenerCount);
			vm.SetChildSilently(new Node { Name = "throwing", BeforeSubscribe = () => throw new InvalidOperationException("Event addition failed") });

			var failures = CollectFailures(binding, () => vm.Value = "plain");

			Assert.Equal("Exception thrown from getter: Event addition failed", Assert.Single(failures));
			Assert.Equal(0, other.ListenerCount);
		}

		// User code in the remove accessor of the old source removes the binding again and sets the same binding on another
		// target. The binding is applied to the new target, whose edits reach its own source.
		[Theory, MemberData(nameof(Shapes))]
		public void BindingSetOnAnotherTargetDuringItsRemovalIsApplied(Shape shape)
		{
			var first = new Node { Child = new Node { Name = "first" } };
			var second = new Node { Child = new Node { Name = "second" } };
			var binding = ChildName(shape);
			var firstTarget = Bind(binding, first, BindingMode.TwoWay);
			var secondTarget = new MockBindable { BindingContext = second };
			first.OnUnsubscribe = () =>
			{
				first.OnUnsubscribe = null;
				firstTarget.RemoveBinding(TextProperty);
				secondTarget.SetBinding(TextProperty, binding);
			};

			firstTarget.RemoveBinding(TextProperty);

			Assert.Equal("second", secondTarget.GetValue(TextProperty));
			secondTarget.SetValue(TextProperty, "edited");
			Assert.Equal("edited", second.Child!.Name);
			Assert.Equal("first", first.Child!.Name);
			second.Child.Name = "changed";
			Assert.Equal("changed", secondTarget.GetValue(TextProperty));
			Assert.Equal(0, first.ListenerCount);
			Assert.Equal(0, first.Child.ListenerCount);
			Assert.Equal(1, second.ListenerCount);
			Assert.Equal(1, second.Child.ListenerCount);
		}

		// A binding with an explicit source ignores a change of the binding context of its target, and keeps the default value
		// that it created for its target.
		[Theory, MemberData(nameof(Shapes))]
		public void ContextChangeKeepsTheDefaultValueOfABindingWithAnExplicitSource(Shape shape)
		{
			var source = new Node { Name = "source" };
			var binding = Create<Node, IList<string>?>(shape, n => (null, false), null, new PathPart<Node>(n => n, nameof(Node.Name)));
			binding.Source = source;
			var bindable = new MockBindable();
			bindable.SetBinding(ItemsProperty, binding);
			var items = (IList<string>)bindable.GetValue(ItemsProperty);
			items.Add("item");

			bindable.BindingContext = new Node();
			source.Name = "changed";

			Assert.Same(items, bindable.GetValue(ItemsProperty));
			Assert.Equal(new[] { "item" }, items);
		}

		// User code in the remove accessor of the source removes the binding again and sets it on another property of the same
		// target. The binding is applied to the new property, whose edits reach the source.
		[Theory, MemberData(nameof(Shapes))]
		public void BindingMovedToAnotherPropertyDuringItsRemovalIsApplied(Shape shape)
		{
			var vm = new Node { Child = new Node { Name = "child" } };
			var binding = ChildName(shape);
			var bindable = Bind(binding, vm, BindingMode.TwoWay);
			vm.OnUnsubscribe = () =>
			{
				vm.OnUnsubscribe = null;
				bindable.RemoveBinding(TextProperty);
				bindable.SetBinding(OtherTextProperty, binding);
			};

			bindable.RemoveBinding(TextProperty);

			Assert.Equal("child", bindable.GetValue(OtherTextProperty));
			bindable.SetValue(OtherTextProperty, "edited");
			Assert.Equal("edited", vm.Child!.Name);
			vm.Child.Name = "changed";
			Assert.Equal("changed", bindable.GetValue(OtherTextProperty));
			Assert.Equal(1, vm.ListenerCount);
			Assert.Equal(1, vm.Child.ListenerCount);
		}

		// User code in the remove accessor of the old source sets the binding, whose mode is the default one, on a property of
		// another target that updates the source. The binding uses the mode of the new property, so the value of the new
		// target reaches its source.
		[Theory, MemberData(nameof(Shapes))]
		public void BindingMovedToAPropertyWithAnotherDefaultModeUsesThatMode(Shape shape)
		{
			var first = new Node { Child = new Node { Name = "first" } };
			var second = new Node { Child = new Node { Name = "second" } };
			var binding = ChildName(shape);
			var firstTarget = Bind(binding, first, BindingMode.Default);
			var secondTarget = new MockBindable { BindingContext = second };
			secondTarget.SetValue(InputProperty, "input");
			first.OnUnsubscribe = () =>
			{
				first.OnUnsubscribe = null;
				firstTarget.RemoveBinding(TextProperty);
				secondTarget.SetBinding(InputProperty, binding);
			};

			firstTarget.RemoveBinding(TextProperty);

			Assert.Equal("input", second.Child!.Name);
			Assert.Equal("input", secondTarget.GetValue(InputProperty));
			Assert.Equal("first", first.Child!.Name);
		}

		// A converter writes a temporary value to the target through the renderer. The OneWay binding ignores that change of
		// its target, and the value that the converter returns still updates the target.
		[Theory, MemberData(nameof(Shapes))]
		public void TargetChangeThatAOneWayBindingIgnoresDoesNotCancelItsUpdate(Shape shape)
		{
			var vm = new Node { Child = new Node { Name = "child" } };
			var label = new Label();
			var armed = false;
			var binding = ChildName(shape);
			binding.Mode = BindingMode.OneWay;
			binding.Converter = new DelegateConverter(value =>
			{
				if (armed)
					((IElementController)label).SetValueFromRenderer(Label.TextProperty, "temporary");
				return $"converted {value}";
			});
			label.SetBinding(Label.TextProperty, binding);
			label.BindingContext = vm;
			armed = true;

			vm.Child.Name = "changed";

			Assert.Equal("converted changed", label.Text);
		}

		// User code in an add accessor removes the binding, and the deferred removal of a handler throws. The exception
		// doesn't escape the apply, and the binding doesn't apply anymore.
		[Theory, MemberData(nameof(Shapes))]
		public void ThrowingRemovalAfterUnapplyFromAnAddAccessorDoesNotEscape(Shape shape)
		{
			var child = new Node { Name = "child" };
			var vm = new Node();
			var gets = 0;
			var bindable = Bind(ChildName(shape, () => gets++), vm);
			child.OnSubscribe = () =>
			{
				child.OnSubscribe = null;
				vm.BeforeUnsubscribe = () =>
				{
					vm.BeforeUnsubscribe = null;
					throw new InvalidOperationException("Event removal failed");
				};
				bindable.RemoveBinding(TextProperty);
			};

			vm.Child = child;

			Assert.Equal(0, child.ListenerCount);
			gets = 0;
			vm.Raise(nameof(Node.Child));
			Assert.Equal(0, gets);
		}

		// User code in the remove accessor changes the binding context while the binding is removed. The removed binding
		// doesn't observe the new context.
		[Theory, MemberData(nameof(Shapes))]
		public void ContextChangedByARemoveAccessorDoesNotReactivateARemovedBinding(Shape shape)
		{
			var first = new Node { Child = new Node { Name = "first" } };
			var second = new Node { Child = new Node { Name = "second" } };
			var gets = 0;
			var bindable = Bind(ChildName(shape, () => gets++), first);
			first.OnUnsubscribe = () =>
			{
				first.OnUnsubscribe = null;
				bindable.BindingContext = second;
			};

			bindable.RemoveBinding(TextProperty);

			Assert.Equal(0, first.ListenerCount);
			Assert.Equal(0, second.ListenerCount);
			Assert.Equal(0, second.Child!.ListenerCount);
			gets = 0;
			second.Child.Name = "changed";
			second.Raise(nameof(Node.Child));
			Assert.Equal(0, gets);
		}

		// A remove accessor raises a change of the path while a TwoWay edit walks it. The refresh that the notification
		// starts doesn't discard the edit, which reaches the new object.
		[Theory, MemberData(nameof(Shapes))]
		public void NotificationFromARemoveAccessorDoesNotDiscardATwoWayEdit(Shape shape)
		{
			var first = new Node { Name = "first" };
			var second = new Node { Name = "second" };
			var vm = new Node { Child = first };
			var bindable = Bind(ChildName(shape), vm, BindingMode.TwoWay);
			first.OnUnsubscribe = () =>
			{
				first.OnUnsubscribe = null;
				vm.Raise(nameof(Node.Child));
			};

			vm.SetChildSilently(second);
			bindable.SetValue(TextProperty, "from target");

			Assert.Equal("from target", second.Name);
			Assert.Equal("first", first.Name);
			Assert.Equal(0, first.ListenerCount);
			Assert.Equal(1, second.ListenerCount);
		}

		// Observing the path throws during a TwoWay edit, and a handler of the diagnostic removes the binding. The edit
		// doesn't reach the source.
		[Theory, MemberData(nameof(Shapes))]
		public void DiagnosticHandlerThatRemovesTheBindingStopsATwoWayEdit(Shape shape)
		{
			var first = new Node { Name = "first" };
			var second = new Node { Name = "second" };
			var vm = new Node { Child = first };
			var binding = ChildName(shape);
			var bindable = Bind(binding, vm, BindingMode.TwoWay);
			second.BeforeSubscribe = () => throw new InvalidOperationException("Event addition failed");
			EventHandler<BindingBaseErrorEventArgs> onFailure = (_, e) =>
			{
				if (ReferenceEquals(e.Binding, binding))
					bindable.RemoveBinding(TextProperty);
			};
			var diagnostics = RuntimeFeature.EnableMauiDiagnostics;
			AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics", true);
			BindingDiagnostics.BindingFailed += onFailure;

			try
			{
				vm.SetChildSilently(second);
				bindable.SetValue(TextProperty, "from target");

				Assert.Equal("second", second.Name);
				Assert.Equal(0, vm.ListenerCount);
			}
			finally
			{
				BindingDiagnostics.BindingFailed -= onFailure;
				AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics", diagnostics);
			}
		}

		static readonly BindableProperty<string?> TypedTextProperty =
			BindableProperty<string?>.Create("TypedText", typeof(MockBindable), "default");

		// Same as above with a BindableProperty<T> target, which writes to the source without boxing.
		[Theory, MemberData(nameof(Shapes))]
		public void DiagnosticHandlerThatRemovesTheBindingStopsATwoWayEditOfATypedTarget(Shape shape)
		{
			var first = new Node { Name = "first" };
			var second = new Node { Name = "second" };
			var vm = new Node { Child = first };
			var binding = ChildName(shape);
			binding.Mode = BindingMode.TwoWay;
			var bindable = new MockBindable();
			bindable.SetBinding(TypedTextProperty, binding);
			bindable.BindingContext = vm;
			second.BeforeSubscribe = () => throw new InvalidOperationException("Event addition failed");
			EventHandler<BindingBaseErrorEventArgs> onFailure = (_, e) =>
			{
				if (ReferenceEquals(e.Binding, binding))
					bindable.RemoveBinding(TypedTextProperty);
			};
			var diagnostics = RuntimeFeature.EnableMauiDiagnostics;
			AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics", true);
			BindingDiagnostics.BindingFailed += onFailure;

			try
			{
				vm.SetChildSilently(second);
				bindable.SetValue(TypedTextProperty, "from target");

				Assert.Equal("second", second.Name);
				Assert.Equal(0, vm.ListenerCount);
			}
			finally
			{
				BindingDiagnostics.BindingFailed -= onFailure;
				AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics", diagnostics);
			}
		}

		// The remove accessor of the previous object selects another object and disposes the one that replaced it, whose
		// accessors throw from then on. The binding observes the object that the accessor selected.
		[Theory, MemberData(nameof(Shapes))]
		public void ObjectSelectedByARemoveAccessorReplacesTheObsoleteOne(Shape shape)
		{
			var first = new Node { Name = "first" };
			var second = new Node { Name = "second" };
			var third = new Node { Name = "third" };
			var vm = new Node { Child = first };
			var bindable = Bind(ChildName(shape), vm);
			first.OnUnsubscribe = () =>
			{
				first.OnUnsubscribe = null;
				vm.Child = third;
				second.BeforeSubscribe = () => throw new ObjectDisposedException(nameof(second));
				second.BeforeUnsubscribe = () => throw new ObjectDisposedException(nameof(second));
			};

			vm.Child = second;

			Assert.Equal("third", bindable.GetValue(TextProperty));
			Assert.Equal(0, first.ListenerCount);
			Assert.Equal(0, second.ListenerCount);
			Assert.Equal(1, third.ListenerCount);
			third.Name = "changed";
			Assert.Equal("changed", bindable.GetValue(TextProperty));
		}

		public static IEnumerable<object[]> ShapesAndChainLengths =>
			from s in Shapes
			from length in new[] { 12, 2000 }
			select new object[] { s[0], length };

		// Every event addition selects the next object of a chain. The binding observes the last one, as it did before, also
		// when the chain is too long for the nested walks that it took before.
		[Theory, MemberData(nameof(ShapesAndChainLengths))]
		public void LongChainOfObjectsSelectedByAddAccessorsIsFollowedToTheEnd(Shape shape, int length)
		{
			var vm = new Node();
			var nodes = Enumerable.Range(0, length).Select(i => new Node { Name = $"node {i}" }).ToArray();
			for (var i = 0; i < nodes.Length - 1; i++)
			{
				var node = nodes[i];
				var next = nodes[i + 1];
				node.OnSubscribe = () =>
				{
					node.OnSubscribe = null;
					vm.Child = next;
				};
			}

			var bindable = Bind(ChildName(shape), vm);
			vm.Child = nodes[0];

			Assert.Equal($"node {length - 1}", bindable.GetValue(TextProperty));
			Assert.Equal(1, nodes[length - 1].ListenerCount);
			Assert.All(nodes.Take(length - 1), node => Assert.Equal(0, node.ListenerCount));
		}

		const string NotSettledMessage = "The event accessors of the objects in the binding path changed it 100000 times in a row, so the binding stopped following it.";

		// The add accessors of two objects set the binding context to each other, which never settles. The binding stops and
		// reports it, although user code superseded the apply that observed the path last.
		[Theory, MemberData(nameof(Shapes))]
		public void CycleOfContextsSetByAddAccessorsIsReported(Shape shape)
		{
			var first = new Node { Child = new Node { Name = "first" } };
			var second = new Node { Child = new Node { Name = "second" } };
			var binding = ChildName(shape);
			var bindable = new MockBindable { BindingContext = first };
			first.OnSubscribe = () => bindable.BindingContext = second;
			second.OnSubscribe = () => bindable.BindingContext = first;

			var failures = CollectFailures(binding, () => bindable.SetBinding(TextProperty, binding));

			Assert.Equal(NotSettledMessage, Assert.Single(failures));
			Assert.Equal(1, first.ListenerCount + second.ListenerCount);
		}

		// A handler of the diagnostic applies the bindings of the target again, which starts the same cycle. It waits for the
		// next change, so the binding stops and reports once.
		[Theory, MemberData(nameof(Shapes))]
		public void CycleOfContextsIsReportedOnceWhenTheDiagnosticAppliesTheBindingAgain(Shape shape)
		{
			var first = new Node { Child = new Node { Name = "first" } };
			var second = new Node { Child = new Node { Name = "second" } };
			var binding = ChildName(shape);
			var bindable = new RefreshableBindable { BindingContext = first };
			first.OnSubscribe = () => bindable.BindingContext = second;
			second.OnSubscribe = () => bindable.BindingContext = first;

			var failures = CollectFailures(binding, () => bindable.SetBinding(TextProperty, binding), bindable.Refresh);

			Assert.Equal(NotSettledMessage, Assert.Single(failures));
		}

		// A handler of the diagnostic replaces the binding context with an object that doesn't select another one. The binding
		// observes it.
		[Theory, MemberData(nameof(Shapes))]
		public void ContextThatADiagnosticHandlerSelectsAfterACycleIsObserved(Shape shape)
		{
			var first = new Node { Child = new Node { Name = "first" } };
			var second = new Node { Child = new Node { Name = "second" } };
			var third = new Node { Child = new Node { Name = "third" } };
			var binding = ChildName(shape);
			var bindable = new MockBindable { BindingContext = first };
			first.OnSubscribe = () => bindable.BindingContext = second;
			second.OnSubscribe = () => bindable.BindingContext = first;

			var failures = CollectFailures(binding, () => bindable.SetBinding(TextProperty, binding), () => bindable.BindingContext = third);

			Assert.Equal(NotSettledMessage, Assert.Single(failures));
			Assert.Equal("third", bindable.GetValue(TextProperty));
			third.Child!.Name = "changed";
			Assert.Equal("changed", bindable.GetValue(TextProperty));
			Assert.Equal(0, first.ListenerCount + second.ListenerCount);
		}

		// The add accessors of two objects select each other, which never settles. The binding stops following the path
		// after a bounded number of rounds and reports it, without recursing or leaving work for the dispatcher.
		[Theory, MemberData(nameof(Shapes))]
		public void CycleOfObjectsSelectedByAddAccessorsStops(Shape shape)
		{
			var vm = new Node();
			var first = new Node { Name = "first" };
			var second = new Node { Name = "second" };
			first.OnSubscribe = () => vm.Child = second;
			second.OnSubscribe = () => vm.Child = first;
			var binding = ChildName(shape);
			var bindable = Bind(binding, vm);
			var dispatcher = new QueuedDispatcher();
			DispatcherProvider.SetCurrent(new QueuedDispatcherProvider(dispatcher));
			List<string> failures;
			try
			{
				failures = CollectFailures(binding, () => vm.Child = first);
			}
			finally
			{
				DispatcherProvider.SetCurrent(new DispatcherProviderStub());
			}

			Assert.Equal(
				NotSettledMessage,
				Assert.Single(failures));
			Assert.Equal(0, dispatcher.Count);
			Assert.Contains(bindable.GetValue(TextProperty), new object[] { "first", "second" });
			Assert.Equal(1, first.ListenerCount + second.ListenerCount);
		}

		[Theory, MemberData(nameof(Shapes))]
		public void RefreshFromADiagnosticHandlerIsNotOverwritten(Shape shape) =>
			AssertDiagnosticRefreshIsNotOverwritten(shape, TextProperty);

		[Theory, MemberData(nameof(Shapes))]
		public void RefreshFromADiagnosticHandlerIsNotOverwrittenOnATypedTarget(Shape shape) =>
			AssertDiagnosticRefreshIsNotOverwritten(shape, TypedTextProperty);

		// Observing the new object throws, and a handler of the diagnostic replaces it, which refreshes the binding. The
		// apply that reported the diagnostic doesn't overwrite the refreshed value.
		static void AssertDiagnosticRefreshIsNotOverwritten(Shape shape, BindableProperty property)
		{
			var first = new Node { Name = "first" };
			var second = new Node { Name = "second" };
			var third = new Node { Name = "third" };
			var vm = new Node { Child = first };
			var binding = ChildName(shape);
			var bindable = new MockBindable();
			binding.Mode = BindingMode.OneWay;
			bindable.SetBinding(property, binding);
			bindable.BindingContext = vm;
			Assert.Equal("first", bindable.GetValue(property));
			second.BeforeSubscribe = () =>
			{
				second.BeforeSubscribe = null;
				throw new InvalidOperationException("Event addition failed");
			};

			var failures = CollectFailures(binding, () => vm.Child = second, onFailure: () =>
			{
				if (vm.Child == second)
					vm.Child = third;
			});

			Assert.Single(failures);
			Assert.Equal("third", bindable.GetValue(property));
			Assert.Equal(0, second.ListenerCount);
			Assert.Equal(1, third.ListenerCount);
			third.Name = "changed";
			Assert.Equal("changed", bindable.GetValue(property));
		}

		// Releasing the end of a shorter path invokes a remove accessor that restores the original child with a new leaf.
		// The release stops there, so the restored child keeps its handler, which its remove accessor would now refuse to
		// remove, and the binding observes the new leaf.
		[Theory, MemberData(nameof(Shapes))]
		public void OwnerRestoredByARemoveAccessorIsNotReleased(Shape shape)
		{
			var leaf = new Node { Name = "leaf" };
			var newLeaf = new Node { Name = "new leaf" };
			var child = new Node { Child = leaf };
			var vm = new Node { Child = child };
			var binding = Create<Node, string?>(shape,
				n => (n.Child?.Child?.Name, true),
				null,
				new(n => n, nameof(Node.Child)),
				new(n => n.Child, nameof(Node.Child)),
				new(n => n.Child?.Child, nameof(Node.Name)));
			var bindable = Bind(binding, vm);
			leaf.OnUnsubscribe = () =>
			{
				leaf.OnUnsubscribe = null;
				child.Child = newLeaf;
				vm.Child = child;
				child.BeforeUnsubscribe = () => throw new InvalidOperationException("Event removal failed");
			};

			vm.Child = null;

			Assert.Equal("new leaf", bindable.GetValue(TextProperty));
			Assert.Equal(0, leaf.ListenerCount);
			Assert.Equal(1, child.ListenerCount);
			Assert.Equal(1, newLeaf.ListenerCount);
			newLeaf.Name = "changed";
			Assert.Equal("changed", bindable.GetValue(TextProperty));
		}

		static List<string> CollectFailures(BindingBase binding, Action action, Action? onFailure = null)
		{
			var failures = new List<string>();
			EventHandler<BindingBaseErrorEventArgs> handler = (_, e) =>
			{
				if (ReferenceEquals(e.Binding, binding))
				{
					failures.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, e.Message, e.MessageArgs));
					onFailure?.Invoke();
				}
			};
			var diagnostics = RuntimeFeature.EnableMauiDiagnostics;
			AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics", true);
			BindingDiagnostics.BindingFailed += handler;
			try
			{
				action();
			}
			finally
			{
				BindingDiagnostics.BindingFailed -= handler;
				AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics", diagnostics);
			}

			return failures;
		}

		// A notifying value type references the object that owns the binding and forwards its subscriptions to a
		// long-lived object, which must not keep the binding alive. The finalizer of the binding removes the handler.
		[Theory, MemberData(nameof(Shapes)), Category(TestCategory.Memory)]
		public async Task NotifyingValueTypeDoesNotKeepItsBindingAlive(Shape shape)
		{
			var store = new Node { Name = "store" };

			var target = BindThroughOwnedValue(shape, store);

			Assert.False(await target.WaitForCollect(), "The target of the binding should not be alive");
			await TestHelpers.Collect();
			Assert.Equal(0, store.ListenerCount);
		}

		// A removed binding doesn't need its finalizer. When it is applied again and its target is collected without removing
		// it, the finalizer still removes the handler from the long-lived object.
		[Theory, MemberData(nameof(Shapes)), Category(TestCategory.Memory)]
		public async Task RemovedBindingThatIsAppliedAgainIsFinalized(Shape shape)
		{
			var store = new Node { Name = "store" };

			var target = BindRemoveAndBindAgain(shape, store);

			Assert.False(await target.WaitForCollect(), "The target of the binding should not be alive");
			await TestHelpers.Collect();
			Assert.Equal(0, store.ListenerCount);
		}

		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
		static WeakReference BindRemoveAndBindAgain(Shape shape, Node store)
		{
			var binding = Create<Node, string?>(shape, n => (n.Name, true), null, new PathPart<Node>(n => n, nameof(Node.Name)));
			var target = Bind(binding, store);
			target.RemoveBinding(TextProperty);
			Assert.Equal(0, store.ListenerCount);

			target.SetBinding(TextProperty, binding);
			Assert.Equal(1, store.ListenerCount);
			return new WeakReference(target);
		}

		// The long-lived object raises the property after the binding became unreachable, but before its finalizer ran. The
		// finalizer still removes the handler through the box, which the notification can't reach.
		[Theory, MemberData(nameof(Shapes)), Category(TestCategory.Memory)]
		public void NotificationBeforeFinalizationDoesNotKeepTheHandlerOfANotifyingValueType(Shape shape)
		{
			var store = new Node { Name = "store" };
			var started = new ManualResetEventSlim();
			var open = new ManualResetEventSlim();
			try
			{
				BlockFinalizers(started, open);
				GC.Collect();
				Assert.True(started.Wait(TimeSpan.FromSeconds(10)), "The finalizer thread should run the gate");

				var target = BindThroughOwnedValue(shape, store);
				GC.Collect();
				Assert.False(target.IsAlive, "The target of the binding should not be alive");

				store.Raise(nameof(Node.Name));
			}
			finally
			{
				open.Set();
			}

			GC.WaitForPendingFinalizers();
			GC.Collect();
			GC.WaitForPendingFinalizers();
			Assert.Equal(0, store.ListenerCount);
		}

		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
		static void BlockFinalizers(ManualResetEventSlim started, ManualResetEventSlim open) => _ = new FinalizerGate(started, open);

		// Keeps the finalizer thread from running other finalizers until the test opens it.
		sealed class FinalizerGate
		{
			readonly ManualResetEventSlim _started;
			readonly ManualResetEventSlim _open;

			public FinalizerGate(ManualResetEventSlim started, ManualResetEventSlim open)
			{
				_started = started;
				_open = open;
			}

			~FinalizerGate()
			{
				_started.Set();
				_open.Wait(TimeSpan.FromSeconds(10));
			}
		}

		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
		static WeakReference BindThroughOwnedValue(Shape shape, Node store)
		{
			var target = new MockBindable();
			var binding = Create<OwnedValueHolder, string?>(shape,
				h => (h.Value.Name, true),
				null,
				new(h => h, nameof(OwnedValueHolder.Value)),
				new(h => h.Value, nameof(OwnedValue.Name)));
			target.SetBinding(TextProperty, binding);
			target.BindingContext = new OwnedValueHolder(new OwnedValue(store, target));

			Assert.Equal("store", target.GetValue(TextProperty));
			Assert.Equal(1, store.ListenerCount);
			return new WeakReference(target);
		}

		// A handler of the mismatch diagnostic sets a valid binding context, which applies the binding again. The original
		// apply must not release the subscriptions of the new context or overwrite its value.
		[Theory, MemberData(nameof(Shapes))]
		public void DiagnosticHandlerThatSetsAValidContextKeepsItsSubscriptions(Shape shape)
		{
			var vm = new Node { Child = new Node { Name = "child" } };
			var bindable = new MockBindable { BindingContext = "not a node" };
			var binding = ChildName(shape);
			EventHandler<BindingBaseErrorEventArgs> onFailure = (_, e) =>
			{
				if (ReferenceEquals(e.Binding, binding) && bindable.BindingContext is not Node)
					bindable.BindingContext = vm;
			};
			var diagnostics = RuntimeFeature.EnableMauiDiagnostics;
			AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics", true);
			BindingDiagnostics.BindingFailed += onFailure;

			try
			{
				bindable.SetBinding(TextProperty, binding);

				Assert.Equal("child", bindable.GetValue(TextProperty));
				vm.Child.Name = "changed";
				Assert.Equal("changed", bindable.GetValue(TextProperty));
			}
			finally
			{
				BindingDiagnostics.BindingFailed -= onFailure;
				AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics", diagnostics);
			}
		}

		// A part of the path that the getter doesn't need throws while the binding observes it. The getter still provides
		// the value, the failure is reported once, and the parts before it stay observed.
		[Theory, MemberData(nameof(Shapes))]
		public void GetterRunsWhenObservingThePathThrows(Shape shape)
		{
			var vm = new Node { Name = "offline" };
			var binding = Create<Node, string?>(shape,
				n => (n.Name, true),
				null,
				new(n => n, nameof(Node.Name)),
				new(n => throw new InvalidOperationException("disconnected"), nameof(Node.Name)));
			binding.FallbackValue = "fallback";
			var failures = new List<string>();
			EventHandler<BindingBaseErrorEventArgs> onFailure = (_, e) =>
			{
				if (ReferenceEquals(e.Binding, binding))
					failures.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, e.Message, e.MessageArgs));
			};
			var diagnostics = RuntimeFeature.EnableMauiDiagnostics;
			AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics", true);
			BindingDiagnostics.BindingFailed += onFailure;

			try
			{
				var bindable = Bind(binding, vm);
				Assert.Equal("offline", bindable.GetValue(TextProperty));
				Assert.Equal("Exception thrown from getter: disconnected", Assert.Single(failures));

				vm.Name = "online";
				Assert.Equal("online", bindable.GetValue(TextProperty));
			}
			finally
			{
				BindingDiagnostics.BindingFailed -= onFailure;
				AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics", diagnostics);
			}
		}

		[Theory, MemberData(nameof(Shapes))]
		public void BindingContextListenerMovesWithItsObject(Shape shape)
		{
			var first = new Label { BindingContext = "first" };
			var second = new Label { BindingContext = "second" };
			var vm = new Node { Value = first };
			var gets = 0;
			var binding = Create<Node, string?>(shape,
				n =>
				{
					gets++;
					return ((n.Value as BindableObject)?.BindingContext as string, true);
				},
				null,
				new(n => n, nameof(Node.Value)),
				new(n => n.Value, nameof(BindableObject.BindingContext)));
			var bindable = Bind(binding, vm);
			Assert.Equal("first", bindable.GetValue(TextProperty));

			vm.Value = second;
			Assert.Equal("second", bindable.GetValue(TextProperty));

			gets = 0;
			first.BindingContext = "ignored";
			Assert.Equal(0, gets);

			second.BindingContext = "changed";
			Assert.Equal("changed", bindable.GetValue(TextProperty));

			bindable.RemoveBinding(TextProperty);
			gets = 0;
			second.BindingContext = "removed";
			Assert.Equal(0, gets);
		}

		[Theory]
		[MemberData(nameof(ShapesAndFallbacks))]
		public void FailedGetterAfterSuccessfulUpdateUsesFallback(Shape shape, string? fallback, string expected)
		{
			var root = new Node { Name = "first" };
			var binding = Create<Node, string?>(shape,
				static node => (node.Name, node.Name is not null),
				null,
				new PathPart<Node>(static node => node, nameof(Node.Name)));
			binding.FallbackValue = fallback;
			var target = Bind(binding, root);

			root.Name = "changed";
			Assert.Equal("changed", target.GetValue(TextProperty));

			root.Name = null;
			Assert.Equal(expected, target.GetValue(TextProperty));
		}

		public static IEnumerable<object?[]> ShapesAndFallbacks =>
			from s in Shapes
			from f in new[] { new object?[] { null, "default" }, new object?[] { "fallback", "fallback" } }
			select new object?[] { s[0], f[0], f[1] };

		[Theory, MemberData(nameof(Shapes))]
		public void UnexpectedExceptionInsidePathIsReportedOnceAndThrown(Shape shape)
		{
			var vm = new Node { Child = new Node { Name = "child" } };
			var throwing = false;
			var binding = Create<Node, string?>(shape,
				n => (Read(n).Name, true),
				null,
				new(n => n, nameof(Node.Child)),
				new(n => Read(n), nameof(Node.Name)));
			binding.FallbackValue = "fallback";
			var failures = new List<string>();
			EventHandler<BindingBaseErrorEventArgs> onFailure = (_, e) =>
			{
				if (ReferenceEquals(e.Binding, binding))
					failures.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, e.Message, e.MessageArgs));
			};
			var diagnostics = RuntimeFeature.EnableMauiDiagnostics;
			AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics", true);
			BindingDiagnostics.BindingFailed += onFailure;

			try
			{
				var bindable = Bind(binding, vm);
				Assert.Equal("child", bindable.GetValue(TextProperty));

				throwing = true;
				Assert.Throws<InvalidOperationException>(() => vm.Raise(nameof(Node.Child)));

				Assert.Equal("child", bindable.GetValue(TextProperty));
				Assert.Equal("Exception thrown from getter: path failed", Assert.Single(failures));
				Assert.Equal(0, vm.Child!.ListenerCount);
			}
			finally
			{
				BindingDiagnostics.BindingFailed -= onFailure;
				AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics", diagnostics);
			}

			Node Read(Node node) => throwing ? throw new InvalidOperationException("path failed") : node.Child!;
		}

		[Theory, MemberData(nameof(Shapes))]
		public void CloneOfAppliedBindingListensIndependently(Shape shape)
		{
			var firstChild = new Node { Name = "first" };
			var secondChild = new Node { Name = "second" };
			var first = new Node { Child = firstChild };
			var second = new Node { Child = secondChild };
			var binding = ChildName(shape);
			var firstTarget = Bind(binding, first);
			var secondTarget = Bind(binding.Clone(), second);

			first.Child = null;
			secondChild.Name = "changed";

			Assert.Equal(0, firstChild.ListenerCount);
			Assert.Equal(1, secondChild.ListenerCount);
			Assert.Equal("changed", secondTarget.GetValue(TextProperty));

			first.Child = firstChild;
			firstChild.Name = "reattached";
			Assert.Equal(1, firstChild.ListenerCount);
			Assert.Equal("reattached", firstTarget.GetValue(TextProperty));
		}

		[Theory, MemberData(nameof(Shapes))]
		public void ReapplyingAnUnchangedPathDoesNotAllocate(Shape shape)
		{
			var vm = new Node { Child = new Node { Name = "child" } };
			var binding = ChildName(shape);
			var bindable = Bind(binding, vm);
			binding.Apply(false);

			var before = GC.GetAllocatedBytesForCurrentThread();
			for (var i = 0; i < 100; i++)
				binding.Apply(false);
			var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

			Assert.Equal(0, allocated);
			GC.KeepAlive(bindable);
		}

		[Theory, MemberData(nameof(Shapes))]
		public void NotificationWithUnchangedValueDoesNotAllocate(Shape shape)
		{
			var child = new Node { Name = "child" };
			var vm = new Node { Child = child };
			var bindable = Bind(ChildName(shape), vm);
			var args = new PropertyChangedEventArgs(nameof(Node.Name));
			child.RaiseWith(args);

			var before = GC.GetAllocatedBytesForCurrentThread();
			for (var i = 0; i < 100; i++)
				child.RaiseWith(args);
			var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

			Assert.Equal(0, allocated);
			GC.KeepAlive(bindable);
		}

		[Fact]
		public void ListenerStaysInThe64ByteSizeClass()
		{
			// Every compiled binding allocates a listener per notifying part of its path. Sharing PropertyChanged handlers
			// (#40903) added fields that pushed it from 64 to 80 bytes on 64-bit runtimes.
			if (!Environment.Is64BitProcess)
				return;

			var type = typeof(TypedBindingSubscriptions).GetNestedType("Listener", System.Reflection.BindingFlags.NonPublic)!;
			var listener = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type);

			var allocated = long.MaxValue;
			for (var attempt = 0; attempt < 3; attempt++)
			{
				var before = GC.GetAllocatedBytesForCurrentThread();
				listener = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type);
				allocated = Math.Min(allocated, GC.GetAllocatedBytesForCurrentThread() - before);
			}

			Assert.Equal(64, allocated);
			Assert.IsType(type, listener);
		}

		sealed class RefreshableLabel : Label
		{
			public void Refresh() => ApplyBindings();
		}

		sealed class RefreshableBindable : MockBindable
		{
			public void Refresh() => ApplyBindings();
		}

		sealed class DelegateConverter : IValueConverter
		{
			readonly Func<object?, object?> _convert;

			public DelegateConverter(Func<object?, object?> convert) => _convert = convert;

			public object? Convert(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) => _convert(value);

			public object? ConvertBack(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) => throw new NotSupportedException();
		}

		// Keeps dispatched actions, like the dispatcher of a platform, which runs them later.
		sealed class QueuedDispatcher : IDispatcher
		{
			readonly Queue<Action> _actions = new();

			public bool IsDispatchRequired => false;

			public bool Dispatch(Action action)
			{
				_actions.Enqueue(action);
				return true;
			}

			public bool DispatchDelayed(TimeSpan delay, Action action) => Dispatch(action);

			public IDispatcherTimer CreateTimer() => throw new NotSupportedException();

			public int Count => _actions.Count;
		}

		sealed class QueuedDispatcherProvider : IDispatcherProvider
		{
			readonly IDispatcher _dispatcher;

			public QueuedDispatcherProvider(IDispatcher dispatcher) => _dispatcher = dispatcher;

			public IDispatcher? GetForCurrentThread() => _dispatcher;
		}

		public class CountingNotifier : INotifyPropertyChanged
		{
			PropertyChangedEventHandler? _propertyChanged;

			public Action? BeforeSubscribe { get; set; }
			public Action? OnSubscribe { get; set; }
			public Action? BeforeUnsubscribe { get; set; }
			public Action? OnUnsubscribe { get; set; }
			public int Subscribes { get; private set; }
			public int Unsubscribes { get; private set; }
			public int ListenerCount => _propertyChanged?.GetInvocationList().Length ?? 0;

			public event PropertyChangedEventHandler? PropertyChanged
			{
				add
				{
					Subscribes++;
					BeforeSubscribe?.Invoke();
					_propertyChanged += value;
					OnSubscribe?.Invoke();
				}
				remove
				{
					Unsubscribes++;
					BeforeUnsubscribe?.Invoke();
					_propertyChanged -= value;
					OnUnsubscribe?.Invoke();
				}
			}

			public void Raise(string? propertyName) => _propertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

			public void RaiseWith(PropertyChangedEventArgs args) => _propertyChanged?.Invoke(this, args);
		}

		public record struct Frame
		{
			public Node? Child { get; set; }
		}

		public readonly record struct NotifyingValue : INotifyPropertyChanged
		{
			readonly Node _source;

			public NotifyingValue(Node source) => _source = source;

			public string? Name => _source.Name;

			public event PropertyChangedEventHandler? PropertyChanged
			{
				add => _source.PropertyChanged += value;
				remove => _source.PropertyChanged -= value;
			}
		}

		public class ValueHolder
		{
			public ValueHolder(NotifyingValue value) => Value = value;
			public NotifyingValue Value { get; }
		}

		// Forwards the subscriptions of its PropertyChanged event to a shared publisher.
		public class Forwarder : INotifyPropertyChanged
		{
			readonly CountingNotifier _publisher;
			string _name;

			public Forwarder(CountingNotifier publisher, string name)
			{
				_publisher = publisher;
				_name = name;
			}

			public Action? OnSubscribe { get; set; }

			public string Name
			{
				get => _name;
				set { _name = value; _publisher.Raise(nameof(Name)); }
			}

			public event PropertyChangedEventHandler? PropertyChanged
			{
				add
				{
					_publisher.PropertyChanged += value;
					OnSubscribe?.Invoke();
				}
				remove => _publisher.PropertyChanged -= value;
			}
		}

		// Forwards its subscriptions to a store, and references the object that owns the binding.
		public readonly record struct OwnedValue(Node Store, object Owner) : INotifyPropertyChanged
		{
			public string? Name => Store.Name;

			public event PropertyChangedEventHandler? PropertyChanged
			{
				add => Store.PropertyChanged += value;
				remove => Store.PropertyChanged -= value;
			}
		}

		public class OwnedValueHolder
		{
			public OwnedValueHolder(OwnedValue value) => Value = value;
			public OwnedValue Value { get; }
		}

		public class AlternatingRoot : CountingNotifier
		{
			public AlternateBranch First { get; } = new("first");
			public AlternateBranch Second { get; } = new("second");
			public int ChildAccesses { get; private set; }
			public AlternateBranch Child => ChildAccesses++ % 2 == 0 ? First : Second;
		}

		public class AlternateBranch : CountingNotifier
		{
			public AlternateBranch(string name) => Child = new AlternateLeaf { Name = name };
			public AlternateLeaf Child { get; }
		}

		public class AlternatingItemsRoot : CountingNotifier
		{
			public AlternateItems First { get; } = new("first");
			public AlternateItems Second { get; } = new("second");
			public int ItemsAccesses { get; private set; }
			public AlternateItems Items => ItemsAccesses++ % 2 == 0 ? First : Second;
		}

		public class AlternateItems : CountingNotifier
		{
			public AlternateItems(string name) => Leaf = new AlternateLeaf { Name = name };
			public AlternateLeaf Leaf { get; }
			public AlternateLeaf this[int index] => Leaf;
		}

		public class FixedItemsRoot
		{
			public AlternateItems Items { get; } = new("value");
		}

		public class AlternateLeaf : CountingNotifier
		{
			string _name = "";

			public int Reads { get; set; }

			public string Name
			{
				get { Reads++; return _name; }
				set { _name = value; Raise(nameof(Name)); }
			}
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
			object? _value;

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

			public Node AliasedOther => _other!;

			public Func<Node>? CreateLazyChild { get; set; }

			public Node? LazyChild
			{
				get
				{
					var child = _child;
					if (child is null && CreateLazyChild is { } create)
					{
						CreateLazyChild = null;
						_child = create();
						Raise(nameof(LazyChild));
					}
					return child;
				}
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

			public object? Value
			{
				get => _value;
				set { _value = value; Raise(nameof(Value)); }
			}

			public void SetChildSilently(Node? child) => _child = child;

			public void SetOtherSilently(Node? other) => _other = other;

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

		// Adds and removes its handlers atomically, as field-like events do.
		public class ThreadSafeNode : INotifyPropertyChanged
		{
			string? _name;

			public event PropertyChangedEventHandler? PropertyChanged;

			public string? Name
			{
				get => _name;
				set
				{
					_name = value;
					Raise(new PropertyChangedEventArgs(nameof(Name)));
				}
			}

			public int HandlerCount => PropertyChanged?.GetInvocationList().Length ?? 0;

			public void Raise(PropertyChangedEventArgs args) => PropertyChanged?.Invoke(this, args);
		}
	}
}
