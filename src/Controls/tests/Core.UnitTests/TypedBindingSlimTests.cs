#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Microsoft.Maui.Controls.Animations;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Xaml.Diagnostics;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.UnitTests;
using Xunit;
using static Microsoft.Maui.Controls.Core.UnitTests.TypedBindingCompatibilityTests;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class TypedBindingSlimTests : BaseTestFixture
	{
		static readonly BindableProperty<int> ValueProperty = BindableProperty<int>.Create("Value", typeof(Target));
		static readonly BindableProperty<int> TwoWayProperty = BindableProperty<int>.Create("TwoWay", typeof(Target), defaultBindingMode: BindingMode.TwoWay);
		static readonly BindableProperty<int?> NullableProperty = BindableProperty<int?>.Create("Nullable", typeof(Target), 1);

		sealed class Target : BindableObject { }

		// Creates the binding of the mode that the generators realize for the property.
		static IBinding Slim<T>(BindableProperty property, Func<Source, T> getter, Action<Source, T>? setter = null, BindingMode mode = BindingMode.Default)
		{
			TypedBindingSubscriber<Source> subscriber = static (Source source, ref TypedBindingListeners listeners) => listeners.Listen(source, nameof(Source.Value));
			return BindingBaseExtensions.GetRealizedMode(mode, property) switch
			{
				BindingMode.OneWay => new OneWayBindingSlim<Source, T>(getter, 1, subscriber),
				BindingMode.TwoWay => new TwoWayBindingSlim<Source, T>(getter, setter, 1, subscriber),
				BindingMode.OneTime => new OneTimeBindingSlim<Source, T>(getter),
				BindingMode.OneWayToSource => new OneWayToSourceBindingSlim<Source, T>(setter),
				var realized => throw new ArgumentOutOfRangeException(nameof(mode), realized, null),
			};
		}

		static OneWayBindingSlim<Parent, int?> ChildValue() => new(
			static parent => parent.Child?.Value, listenerCount: 2,
			static (Parent parent, ref TypedBindingListeners listeners) =>
			{
				listeners.Listen(parent, nameof(Parent.Child));
				if (parent.Child is { } child)
					listeners.Listen(child, nameof(Source.Value));
			});

		[Fact]
		public void OneWayFollowsTheSourceAndTheBindingContextAndDetaches()
		{
			var first = new Source { Value = 1 };
			var second = new Source { Value = 2 };
			var target = new Target { BindingContext = first };
			target.SetBinding(ValueProperty, Slim(ValueProperty, static source => source.Value));
			Assert.Equal(1, target.GetValue(ValueProperty));

			first.Update(3);
			Assert.Equal(3, target.GetValue(ValueProperty));
			target.SetValue(ValueProperty, 10);
			Assert.Equal(3, first.Value);

			target.ClearValue(ValueProperty);
			target.BindingContext = second;
			Assert.Equal(2, target.GetValue(ValueProperty));
			Assert.Equal(0, first.SubscriberCount);

			target.RemoveBinding(ValueProperty);
			second.Update(4);
			Assert.Equal(0, second.SubscriberCount);
			Assert.Equal(2, target.GetValue(ValueProperty));
		}

		[Fact]
		public void FollowsTheInheritedBindingContext()
		{
			var parentA = new StackLayout { BindingContext = new Source { Value = 1 } };
			var parentB = new StackLayout { BindingContext = new Source { Value = 2 } };
			var label = new Label { Parent = parentA };
			label.SetBinding(Label.TextProperty, new OneWayBindingSlim<Source, string>(static source => source.Value.ToString(), 0, null));
			Assert.Equal("1", label.Text);

			label.Parent = parentB;
			Assert.Equal("2", label.Text);
		}

		[Fact]
		public void OneTimeReadsEachBindingContextWithoutObservingIt()
		{
			var source = new Source { Value = 1 };
			var target = new Target { BindingContext = source };
			target.SetBinding(ValueProperty, Slim(ValueProperty, static source => source.Value, mode: BindingMode.OneTime));
			Assert.Equal(1, target.GetValue(ValueProperty));
			source.Update(2);
			Assert.Equal(1, target.GetValue(ValueProperty));
			Assert.Equal(0, source.SubscriberCount);

			target.BindingContext = new Source { Value = 3 };
			Assert.Equal(3, target.GetValue(ValueProperty));
		}

		[Fact]
		public void TwoWayWritesBackAndReadsTheNormalizedSourceValue()
		{
			var source = new Source { Value = 3 };
			var target = new Target { BindingContext = source };
			target.SetValue(TwoWayProperty, 99);
			target.SetBinding(TwoWayProperty, Slim(TwoWayProperty, static source => source.Value, static (source, value) => source.Update(Math.Max(0, value))));
			Assert.Equal(3, target.GetValue(TwoWayProperty));

			target.SetValue(TwoWayProperty, -1);
			Assert.Equal(0, source.Value);
			Assert.Equal(0, target.GetValue(TwoWayProperty));
			target.SetValue((BindableProperty)TwoWayProperty, -2);
			Assert.Equal(0, target.GetValue(TwoWayProperty));
			source.Update(5);
			Assert.Equal(5, target.GetValue(TwoWayProperty));
		}

		static readonly BindableProperty<int> ClampedProperty = BindableProperty<int>.Create("Clamped", typeof(Target), defaultBindingMode: BindingMode.TwoWay,
			propertyChanged: static (bindable, _, value) =>
			{
				if (value > 10)
					bindable.SetValue(ClampedProperty, 10);
			});

		[Fact]
		public void TwoWayWritesBackOnlyWhatDiffersFromTheSource()
		{
			var source = new Source { Value = 1 };
			var target = new Target { BindingContext = source };
			int writes = 0;
			target.SetBinding(ClampedProperty, Slim(ClampedProperty, static source => source.Value, (source, value) =>
			{
				writes++;
				source.Value = value;
			}));

			source.Update(5);
			Assert.Equal(5, target.GetValue(ClampedProperty));
			Assert.Equal(0, writes);

			source.Update(20);
			Assert.Equal(10, target.GetValue(ClampedProperty));
			Assert.Equal(10, source.Value);
			Assert.Equal(1, writes);
		}

		[Theory]
		[InlineData(false, BindingMode.TwoWay)]
		[InlineData(true, BindingMode.TwoWay)]
		[InlineData(false, BindingMode.Default)]
		[InlineData(true, BindingMode.Default)]
		public void TwoWayWithoutASetterStaysTwoWayAndReportsWrites(bool slim, BindingMode mode)
		{
			var diagnostics = RuntimeFeature.EnableMauiDiagnostics;
			AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics", true);
			var failures = new List<string>();
			EventHandler<BindingBaseErrorEventArgs> onFailure = (_, e) => failures.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, e.Message, e.MessageArgs));
			BindingDiagnostics.BindingFailed += onFailure;
			try
			{
				var source = new Source { Value = 1 };
				var target = new Target { BindingContext = source };
				IBinding binding = slim
					? Slim(TwoWayProperty, static source => source.Value, mode: mode)
					: new TypedBinding<Source, int>(static source => (source.Value, true), TypedBinding<Source, int>.ReadOnlySetter,
						new[] { Tuple.Create<Func<Source, object>, string>(static source => source, nameof(Source.Value)) })
					{ Mode = mode };
				target.SetBinding(TwoWayProperty, binding);
				Assert.Equal(BindingMode.TwoWay, binding.GetRealizedMode(TwoWayProperty));
				// TypedBinding writes the value it just applied back to the source (https://github.com/dotnet/maui/issues/42156).
				Assert.Equal(slim ? 0 : 1, failures.Count);

				// The write isn't applied to the source: it is reported once, and the binding keeps updating the target.
				failures.Clear();
				target.SetValue(TwoWayProperty, 5);
				Assert.Equal(1, source.Value);
				Assert.Equal(5, target.GetValue(TwoWayProperty));
				var failure = Assert.Single(failures);
				Assert.Equal("Exception thrown from setter: Cannot set value on the source object.", failure);

				failures.Clear();
				source.Update(2);
				Assert.Equal(2, target.GetValue(TwoWayProperty));
				Assert.Equal(slim ? 0 : 1, failures.Count);
			}
			finally
			{
				BindingDiagnostics.BindingFailed -= onFailure;
				AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics", diagnostics);
			}
		}

		[Fact]
		public void OneWayToSourcePushesOnAttachAndContextChangeWithoutObserving()
		{
			var source = new Source { Value = 1 };
			var target = new Target { BindingContext = source };
			target.SetValue(ValueProperty, 2);
			target.SetBinding(ValueProperty, new OneWayToSourceBindingSlim<Source, int>(static (source, value) => source.Update(value)));
			Assert.Equal(2, source.Value);
			Assert.Equal(0, source.SubscriberCount);
			source.Update(3);
			Assert.Equal(2, target.GetValue(ValueProperty));

			var replacement = new Source();
			target.BindingContext = replacement;
			Assert.Equal(2, replacement.Value);
			target.SetValue(ValueProperty, 4);
			Assert.Equal(4, replacement.Value);
			Assert.Equal(3, source.Value);
		}

		// The getter is called as is: it decides what a null object of the path gives.
		[Fact]
		public void GetterIsCalledAsIs()
		{
			var parent = new Parent { Child = new Source { Value = 2 } };
			var target = new Target { BindingContext = parent };
			target.SetBinding(NullableProperty, new OneWayBindingSlim<Parent, int?>(
				static parent => parent.Child?.Value ?? -1, 2,
				static (Parent parent, ref TypedBindingListeners listeners) =>
				{
					listeners.Listen(parent, nameof(Parent.Child));
					if (parent.Child is { } child)
						listeners.Listen(child, nameof(Source.Value));
				}));
			Assert.Equal(2, target.GetValue(NullableProperty));

			parent.Child = null;
			Assert.Equal(-1, target.GetValue(NullableProperty));
		}

		[Fact]
		public void NestedPathFollowsAReplacedObject()
		{
			var first = new Source { Value = 1 };
			var second = new Source { Value = 2 };
			var parent = new Parent { Child = first };
			var target = new Target { BindingContext = parent };
			target.SetBinding(NullableProperty, ChildValue());
			Assert.Equal(1, target.GetValue(NullableProperty));

			first.Update(3);
			Assert.Equal(3, target.GetValue(NullableProperty));

			parent.Child = second;
			Assert.Equal(2, target.GetValue(NullableProperty));
			Assert.Equal(0, first.SubscriberCount);
			second.Update(5);
			Assert.Equal(5, target.GetValue(NullableProperty));

			parent.Child = null;
			Assert.Null(target.GetValue(NullableProperty));
			Assert.Equal(0, second.SubscriberCount);

			target.RemoveBinding(NullableProperty);
			Assert.Equal(0, parent.SubscriberCount);
		}

		[Fact]
		public void AppliesTheDefaultValueWithoutAMatchingBindingContext()
		{
			var target = new Target();
			target.SetBinding(NullableProperty, Slim(NullableProperty, static source => source.Value == 0 ? (int?)null : source.Value));
			Assert.Equal(1, target.GetValue(NullableProperty));

			var source = new Source();
			target.BindingContext = source;
			Assert.Null(target.GetValue(NullableProperty));
			source.Update(2);
			Assert.Equal(2, target.GetValue(NullableProperty));

			target.BindingContext = new object();
			Assert.Equal(1, target.GetValue(NullableProperty));
			Assert.Equal(0, source.SubscriberCount);
		}

		[Fact]
		public void IsAssignedToOneTarget()
		{
			var binding = Slim(ValueProperty, static source => source.Value);
			new Target().SetBinding(ValueProperty, binding);
			Assert.Throws<InvalidOperationException>(() => new Target().SetBinding(ValueProperty, binding));
		}

		static readonly BindablePropertyKey ReadOnlyPropertyKey = BindableProperty<int>.CreateReadOnlyCompatible("ReadOnly", typeof(Target), 5, BindingMode.TwoWay);

		// A TwoWay binding that a generator created without knowing that the property is read-only.
		[Fact]
		public void TwoWayBindingOfAReadOnlyPropertyOnlyWritesToTheSource()
		{
			var source = new Source { Value = 1 };
			var target = new Target { BindingContext = source };
			target.SetBinding(ReadOnlyPropertyKey.BindableProperty, new TwoWayBindingSlim<Source, int>(static source => source.Value,
				static (source, value) => source.Value = value, 1, static (Source source, ref TypedBindingListeners listeners) => listeners.Listen(source, nameof(Source.Value))));
			Assert.Equal(5, source.Value);
			Assert.Equal(0, source.SubscriberCount);

			source.Update(2);
			Assert.Equal(5, target.GetValue(ReadOnlyPropertyKey.BindableProperty));
			target.SetValue(ReadOnlyPropertyKey, 6);
			Assert.Equal(6, source.Value);
		}

		// A binding of the Default mode, created for a property whose default mode differs, keeps the mode that it resolved, as a
		// binding of that explicit mode would.
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void BindingCreatedForAnotherPropertyKeepsItsMode(bool twoWay)
		{
			var source = new Source { Value = 1 };
			var target = new Target { BindingContext = source };
			var binding = Slim(twoWay ? TwoWayProperty : ValueProperty, static source => source.Value, static (source, value) => source.Value = value);
			var property = twoWay ? ValueProperty : TwoWayProperty;

			target.SetBinding(property, binding);
			Assert.Equal(1, target.GetValue(property));
			target.SetValue(property, 2);
			Assert.Equal(twoWay ? 2 : 1, source.Value);
		}

		// SelectedItem is TwoWay by default, and its change callback runs for values from either side.
		[Fact]
		public void SelectedItemRoundTrips()
		{
			var holder = new Holder { Child = "a" };
			var collectionView = new CollectionView { BindingContext = holder };
			var selections = 0;
			collectionView.SelectionChanged += (_, _) => selections++;
			collectionView.SetBinding(SelectableItemsView.SelectedItemProperty, new TwoWayBindingSlim<Holder, object?>(
				static holder => holder.Child, static (holder, value) => holder.Child = value, 1,
				static (Holder holder, ref TypedBindingListeners listeners) => listeners.Listen(holder, nameof(Holder.Child))));
			Assert.Equal("a", collectionView.SelectedItem);

			holder.Child = "b";
			Assert.Equal("b", collectionView.SelectedItem);
			collectionView.SelectedItem = "c";
			Assert.Equal("c", holder.Child);
			Assert.Equal(3, selections);
		}

		// A binding of CommandParameter evaluates CanExecute again when its source changes.
		[Fact]
		public void CommandParameterUpdatesCanExecute()
		{
			var source = new Source { Value = 1 };
			var button = new Button { BindingContext = source, Command = new Command(static _ => { }, static parameter => parameter is 2) };
			button.SetBinding(Button.CommandParameterProperty, new OneWayBindingSlim<Source, object?>(static source => source.Value, 1,
				static (Source source, ref TypedBindingListeners listeners) => listeners.Listen(source, nameof(Source.Value))));
			Assert.False(button.IsEnabled);

			source.Update(2);
			Assert.True(button.IsEnabled);
		}

		static OneWayBindingSlim<Holder, object?> HolderChild() => new(static holder => holder.Child, 1,
			static (Holder holder, ref TypedBindingListeners listeners) => listeners.Listen(holder, nameof(Holder.Child)));

		// A binding of the binding context reads the context inherited from the parent, not the value that it sets.
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void BindingContextBindingReadsTheInheritedContext(bool inheritedFirst)
		{
			var first = new Holder { Child = "a" };
			var target = new Target();
			if (inheritedFirst)
				BindableObject.SetInheritedBindingContext(target, first);
			target.SetBinding(BindableObject.BindingContextProperty, HolderChild());
			if (!inheritedFirst)
			{
				Assert.Null(target.BindingContext);
				BindableObject.SetInheritedBindingContext(target, first);
			}
			Assert.Equal("a", target.BindingContext);

			first.Child = "b";
			Assert.Equal("b", target.BindingContext);

			var second = new Holder { Child = "c" };
			BindableObject.SetInheritedBindingContext(target, second);
			Assert.Equal("c", target.BindingContext);
			first.Child = "d";
			Assert.Equal("c", target.BindingContext);
		}

		[Fact]
		public void ReplacedBindingContextBindingKeepsTheInheritedContext()
		{
			var target = new Target();
			BindableObject.SetInheritedBindingContext(target, new Holder { Child = "a" });
			target.SetBinding(BindableObject.BindingContextProperty, HolderChild());
			target.SetBinding(BindableObject.BindingContextProperty, new OneWayBindingSlim<Holder, object?>(static holder => holder.Child + "!", 0, null));

			Assert.Equal("a!", target.BindingContext);
		}

		[Fact]
		public void BindingsOfTheTargetReadTheBoundBindingContext()
		{
			var target = new Target();
			target.SetBinding(ValueProperty, Slim(ValueProperty, static source => source.Value));
			target.SetBinding(BindableObject.BindingContextProperty, HolderChild());
			var holder = new Holder { Child = new Source { Value = 1 } };
			BindableObject.SetInheritedBindingContext(target, holder);
			Assert.Equal(1, target.GetValue(ValueProperty));

			holder.Child = new Source { Value = 2 };
			Assert.Equal(2, target.GetValue(ValueProperty));
		}

		[Theory]
		[InlineData(-1)]
		[InlineData(256)]
		public void ListenerCountMustFitTheBinding(int listenerCount)
		{
			Assert.Throws<ArgumentOutOfRangeException>(() => new OneWayBindingSlim<Source, int>(static source => source.Value, listenerCount, null));
			Assert.Throws<ArgumentOutOfRangeException>(() => new TwoWayBindingSlim<Source, int>(static source => source.Value, null, listenerCount, null));
		}

		// The generators only create a slim binding for a property whose values they know are stored unboxed.
		[Theory]
		[InlineData(typeof(int))]
		[InlineData(typeof(double))]
		public void PropertyThatDoesNotStoreTheValueTypeUnboxedCannotBeBound(Type returnType)
		{
			var property = BindableProperty.Create("Boxed", returnType, typeof(Target), Activator.CreateInstance(returnType));
			var target = new Target { BindingContext = new Source { Value = 1 } };

			Assert.Throws<ArgumentException>(() => target.SetBinding(property, Slim(property, static source => source.Value)));
		}

		[Fact]
		public void BindingBaseIsAssignedThroughTheSameMethod()
		{
			IBinding binding = new Binding(nameof(Source.Value));
			var target = new Target { BindingContext = new Source { Value = 4 } };
			target.SetBinding(ValueProperty, binding);
			Assert.Equal(4, target.GetValue(ValueProperty));
			Assert.Same(binding, target.GetContext(ValueProperty).Bindings.GetValue());
		}

		[Fact]
		public void ALegacyBindingReplacesIt()
		{
			var source = new Source { Value = 1 };
			var target = new Target { BindingContext = source };
			target.SetBinding(ValueProperty, Slim(ValueProperty, static source => source.Value));
			target.SetBinding(ValueProperty, new TypedBinding<Source, int>(static s => (s.Value + 1, true), null, null) { Mode = BindingMode.OneWay });
			Assert.Equal(0, source.SubscriberCount);
			Assert.Equal(2, target.GetValue(ValueProperty));
		}

		[Fact]
		public void DefaultValueCreatorThatAppliesTheBindingDoesNotOverwriteTheNewerValue()
		{
			var created = 0;
			var property = BindableProperty<int>.Create("Created", typeof(Target), defaultValueCreator: bindable =>
			{
				// The first default replaces the binding context, which applies the binding again.
				if (created++ == 1)
					bindable.BindingContext = new Source { Value = 7 };
				return -1;
			});
			var target = new Target { BindingContext = "not a Source" };
			_ = target.GetValue(property);

			target.SetBinding(property, Slim(property, static source => source.Value));

			Assert.Equal(7, target.GetValue(property));
		}

		[Fact]
		public void MissingKeyOrIndexAppliesTheDefaultValue()
		{
			var source = new Source { Value = 1 };
			var target = new Target { BindingContext = source };
			target.SetBinding(NullableProperty, Slim(NullableProperty, static source => source.Value switch
			{
				< 0 => throw new KeyNotFoundException(),
				> 9 => (int?)new[] { 0 }[source.Value],
				_ => source.Value,
			}));

			source.Update(2);
			source.Update(-1);
			Assert.Equal(1, target.GetValue(NullableProperty));
			source.Update(3);
			source.Update(10);
			Assert.Equal(1, target.GetValue(NullableProperty));
		}

		[Fact]
		public void GetterExceptionPropagatesWithoutDetaching()
		{
			var source = new Source { Value = 1 };
			var target = new Target { BindingContext = source };
			target.SetBinding(ValueProperty, Slim(ValueProperty, static source => source.Value < 0 ? throw new InvalidOperationException("getter failed") : source.Value));

			Assert.Equal("getter failed", Assert.Throws<InvalidOperationException>(() => source.Update(-1)).Message);
			Assert.Equal(1, target.GetValue(ValueProperty));
			source.Update(2);
			Assert.Equal(2, target.GetValue(ValueProperty));
		}

		[Fact]
		public void ConvertedGetterExceptionAppliesDefaultWhenCompatibilitySwitchIsEnabled()
		{
			const string switchName = "Microsoft.Maui.Controls.SwallowCompiledBindingExceptions";
			AppContext.TryGetSwitch(switchName, out var previous);
			AppContext.SetSwitch(switchName, true);
			try
			{
				var label = new Label();
				label.SetBinding(Label.TextProperty, new OneWayBindingSlim<Source, string>(
					static source => (source.Value < 0 ? throw new NullReferenceException("getter failed") : source.Value).ToString(),
					0, null));
				label.BindingContext = new Source { Value = 3 };
				Assert.Equal("3", label.Text);

				label.BindingContext = new Source { Value = -1 };
				Assert.Equal(Label.TextProperty.DefaultValue, label.Text);
			}
			finally
			{
				AppContext.SetSwitch(switchName, previous);
			}
		}

		[Fact]
		public void CoercedPropertyIsCoerced()
		{
			var property = BindableProperty<int>.Create("Coerced", typeof(Target), coerceValue: static (_, value) => Math.Min(value, 10));
			var source = new Source { Value = 20 };
			var target = new Target { BindingContext = source };
			target.SetBinding(property, Slim(property, static source => source.Value, mode: BindingMode.OneWay));
			Assert.Equal(10, target.GetValue(property));
			source.Update(5);
			Assert.Equal(5, target.GetValue(property));
		}

		[Fact]
		public void UpdatesUnderAHigherValueResurfaceWhenItIsCleared()
		{
			var source = new Source();
			var target = new Target { BindingContext = source };
			target.SetBinding(ValueProperty, Slim(ValueProperty, static source => source.Value));
			target.SetValue(ValueProperty, 10);
			target.SetValue(ValueProperty, 20, SetterSpecificity.Trigger);

			source.Update(3);
			Assert.Equal(20, target.GetValue(ValueProperty));
			target.ClearValue(ValueProperty, SetterSpecificity.Trigger);
			Assert.Equal(10, target.GetValue(ValueProperty));
			target.ClearValue(ValueProperty);
			Assert.Equal(3, target.GetValue(ValueProperty));
			source.Update(4);
			Assert.Equal(4, target.GetValue(ValueProperty));
		}

		[Theory]
		[InlineData(BindingMode.OneWay)]
		[InlineData(BindingMode.TwoWay)]
		public void UpdateUnderAnAnimationAppliesOnceItEnds(BindingMode mode)
		{
			var source = new Source { Value = 1 };
			var target = new Target { BindingContext = source };
			target.SetBinding(ValueProperty, Slim(ValueProperty, static source => source.Value, static (source, value) => source.Value = value, mode));
			var owner = new AnimationOwner();
			target.SetAnimationValue(ValueProperty, 50, owner);

			source.Update(2);
			target.ClearAnimationValue(ValueProperty, owner);
			Assert.Equal(2, target.GetValue(ValueProperty));
			Assert.Equal(2, source.Value);
		}

		[Fact]
		public void UpdateAfterADynamicResourceReplacesIt()
		{
			var source = new Source { Value = 1 };
			var target = new Target { BindingContext = source };
			target.SetBinding(ValueProperty, Slim(ValueProperty, static source => source.Value));
			target.SetDynamicResource(ValueProperty, "missing");

			source.Update(2);
			Assert.Equal(2, target.GetValue(ValueProperty));
		}

		[Fact]
		public void NotificationsAreDispatchedAndIgnoredOnceUnapplied()
		{
			var pending = new Queue<Action>();
			DispatcherProviderStubOptions.IsInvokeRequired = () => true;
			DispatcherProviderStubOptions.InvokeOnMainThread = pending.Enqueue;
			var previous = DispatcherProvider.Current;
			using var provider = new DispatcherProviderStub();
			DispatcherProvider.SetCurrent(provider);
			try
			{
				var source = new Source { Value = 1 };
				var target = new Target { BindingContext = source };
				target.SetBinding(ValueProperty, Slim(ValueProperty, static source => source.Value));

				source.Update(2);
				Assert.Equal(1, target.GetValue(ValueProperty));
				pending.Dequeue()();
				Assert.Equal(2, target.GetValue(ValueProperty));

				source.Update(3);
				target.RemoveBinding(ValueProperty);
				pending.Dequeue()();
				Assert.Equal(2, target.GetValue(ValueProperty));
			}
			finally
			{
				DispatcherProvider.SetCurrent(previous);
				DispatcherProviderStubOptions.IsInvokeRequired = null;
				DispatcherProviderStubOptions.InvokeOnMainThread = null;
			}
		}

		[Theory]
		[InlineData(BindingMode.TwoWay)]
		[InlineData(BindingMode.OneWayToSource)]
		public void WritesBackWithANotifyingSource(BindingMode mode)
		{
			var source = new Source();
			var target = new Target { BindingContext = source };
			// The source rounds to even values, and notifies.
			target.SetBinding(ValueProperty, Slim(ValueProperty, static source => source.Value, static (source, value) => source.Update(value & ~1), mode));
			for (int i = 0; i < 512; i++)
				target.SetValue(ValueProperty, 2 * i + 1);

			Assert.Equal(1022, source.Value);
			Assert.Equal(mode == BindingMode.TwoWay ? 1022 : 1023, target.GetValue(ValueProperty));
		}

		sealed class AnimationOwner : IAnimationHoldOwner
		{
			public void OnHoldLost(BindableObject target, BindableProperty property, AnimationHoldLossReason reason) { }
			public void OnBaseValueChanged(BindableObject target, BindableProperty property) { }
		}

		sealed class Parent : INotifyPropertyChanged
		{
			static readonly PropertyChangedEventArgs ChildChanged = new(nameof(Child));
			PropertyChangedEventHandler? _changed;
			Source? _child;

			public Source? Child
			{
				get => _child;
				set { _child = value; _changed?.Invoke(this, ChildChanged); }
			}

			public int SubscriberCount { get; private set; }

			public event PropertyChangedEventHandler? PropertyChanged
			{
				add { _changed += value; SubscriberCount++; }
				remove { _changed -= value; SubscriberCount--; }
			}
		}

		sealed class Holder : INotifyPropertyChanged
		{
			object? _child;

			public object? Child
			{
				get => _child;
				set
				{
					_child = value;
					PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Child)));
				}
			}

			public event PropertyChangedEventHandler? PropertyChanged;
		}

		sealed class Source : INotifyPropertyChanged
		{
			static readonly PropertyChangedEventArgs ValueChanged = new(nameof(Value));
			PropertyChangedEventHandler? _changed;

			public int Value { get; set; }
			public int SubscriberCount { get; private set; }

			public event PropertyChangedEventHandler? PropertyChanged
			{
				add { _changed += value; SubscriberCount++; }
				remove { _changed -= value; SubscriberCount--; }
			}

			public void Update(int value)
			{
				Value = value;
				_changed?.Invoke(this, ValueChanged);
			}
		}
	}

	/// <summary>The subscriptions of the slim bindings, which keep less state than those of a <see cref="TypedBinding{TSource, TProperty}"/>.</summary>
	[Collection("Compiled binding compatibility switches")]
	public class TypedBindingSlimSubscriptionTests : BaseTestFixture
	{
		static readonly BindableProperty<string?> TextProperty = BindableProperty<string?>.Create("Text", typeof(Target));

		sealed class Target : BindableObject { }

		static OneWayBindingSlim<Node, string?> NodeName() => new(
			static node => node.Name, 1,
			static (Node node, ref TypedBindingListeners listeners) => listeners.Listen(node, nameof(Node.Name)));

		static OneWayBindingSlim<Node, string?> ChildName() => new(
			static node => node.Child?.Name, 2,
			static (Node node, ref TypedBindingListeners listeners) =>
			{
				listeners.Listen(node, nameof(Node.Child));
				if (node.Child is { } child)
					listeners.Listen(child, nameof(Node.Name));
			});

		static Target Bind(IBinding binding, object? context)
		{
			var target = new Target();
			target.SetBinding(TextProperty, binding);
			target.BindingContext = context;
			return target;
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference[] BindAndForget(Node source, int count) =>
			Enumerable.Range(0, count).Select(_ => new WeakReference(Bind(NodeName(), source))).ToArray();

		[Fact]
		public void BindingsOfAnObjectShareOneHandler()
		{
			var vm = new Node { Name = "before" };
			var targets = Enumerable.Range(0, 3).Select(_ => Bind(NodeName(), vm)).ToArray();
			// The first binding adds its own handler, and the others share one.
			Assert.Equal(2, vm.ListenerCount);

			vm.Name = "after";
			Assert.All(targets, target => Assert.Equal("after", target.GetValue(TextProperty)));

			foreach (var target in targets)
				target.RemoveBinding(TextProperty);
			Assert.Equal(0, vm.ListenerCount);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference BindToChild(Node vm)
		{
			var target = Bind(ChildName(), vm);
			Assert.Equal("child", target.GetValue(TextProperty));
			Assert.Equal((1, 1), (vm.ListenerCount, vm.Child!.ListenerCount));
			return new WeakReference(target);
		}

		// The objects of the path outlive the target and never notify: the finalizer of the subscriptions removes the handlers.
		[Fact, Category(TestCategory.Memory)]
		public async Task TargetIsCollectableAndItsHandlersAreRemovedFromSilentSources()
		{
			var vm = new Node { Child = new Node { Name = "child" } };

			var target = BindToChild(vm);

			Assert.False(await target.WaitForCollect(), "The target should not be kept alive by the objects it observes");
			await TestHelpers.Collect();
			Assert.Equal((0, 0), (vm.ListenerCount, vm.Child!.ListenerCount));
		}

		[Fact, Category(TestCategory.Memory)]
		public async Task SharedHandlerIsRemovedAfterItsLastBindingIsCollected()
		{
			var vm = new Node { Name = "before" };
			var survivors = new[] { Bind(NodeName(), vm), Bind(NodeName(), vm) };
			var forgotten = new Node { Name = "forgotten" };
			var collected = BindAndForget(vm, 3).Concat(BindAndForget(forgotten, 3)).ToArray();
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

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference BindAndRemove()
		{
			var vm = new Node { Name = "vm" };
			var targets = Enumerable.Range(0, 3).Select(_ => Bind(NodeName(), vm)).ToArray();
			foreach (var target in targets)
				target.RemoveBinding(TextProperty);
			Assert.Equal(0, vm.ListenerCount);
			return new WeakReference(vm);
		}

		// The thread records the objects of the listeners that it used last, which the next listeners of those objects find.
		// The record doesn't keep the objects alive.
		[Fact, Category(TestCategory.Memory)]
		public async Task ObjectIsCollectableAfterItsBindingsStopObservingIt()
		{
			var vm = BindAndRemove();

			Assert.False(await vm.WaitForCollect(), "The object should not be kept alive after its bindings stopped observing it");
		}

		// The subscriptions reference the objects of the path, until the path no longer reaches them.
		[Fact, Category(TestCategory.Memory)]
		public async Task DetachedSourceIsCollectableWhileBindingRemainsAlive()
		{
			var vm = new Node();
			var target = Bind(ChildName(), vm);
			var weak = new Func<WeakReference>(() =>
			{
				var child = new Node { Name = "child" };
				vm.Child = child;
				Assert.Equal("child", target.GetValue(TextProperty));
				vm.Child = null;
				Assert.Equal(0, child.ListenerCount);
				return new WeakReference(child);
			})();

			Assert.False(await weak.WaitForCollect(), "A detached path segment should not be kept alive");
			GC.KeepAlive(target);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference BindThroughOwnedValue(Node store)
		{
			var target = new Target();
			target.SetBinding(TextProperty, new OneWayBindingSlim<OwnedValueHolder, string?>(
				static holder => holder.Value.Name, 2,
				static (OwnedValueHolder holder, ref TypedBindingListeners listeners) =>
				{
					listeners.Listen(holder, nameof(OwnedValueHolder.Value));
					listeners.Listen(holder.Value, nameof(OwnedValue.Name));
				}));
			target.BindingContext = new OwnedValueHolder(new OwnedValue(store, target));

			Assert.Equal("store", target.GetValue(TextProperty));
			Assert.Equal(1, store.ListenerCount);
			return new WeakReference(target);
		}

		// A notifying value type references the target and forwards its subscriptions to a long-lived object. The listener on
		// the long-lived object doesn't reference the box, so it doesn't keep the target alive.
		[Fact, Category(TestCategory.Memory)]
		public async Task ForwardingValueTypeDoesNotKeepItsBindingAlive()
		{
			var store = new Node { Name = "store" };

			var target = BindThroughOwnedValue(store);

			Assert.False(await target.WaitForCollect(), "The target of the binding should not be alive");
			await TestHelpers.Collect();
			Assert.Equal(0, store.ListenerCount);
		}

		[Fact, Category(TestCategory.Memory)]
		public void NotifyingValueTypeSubscriptionsDoNotAccumulate()
		{
			var source = new Node { Name = "first" };
			var target = Bind(new OneWayBindingSlim<ValueHolder, string?>(
				static holder => holder.Value.Name, 2,
				static (ValueHolder holder, ref TypedBindingListeners listeners) =>
				{
					listeners.Listen(holder, nameof(ValueHolder.Value));
					listeners.Listen(holder.Value, nameof(NotifyingValue.Name));
				}), new ValueHolder(new NotifyingValue(source)));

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

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference BindRemoveAndBindAgain(Node store)
		{
			var binding = NodeName();
			var target = Bind(binding, store);
			target.RemoveBinding(TextProperty);
			Assert.Equal(0, store.ListenerCount);

			target.SetBinding(TextProperty, binding);
			Assert.Equal(1, store.ListenerCount);
			return new WeakReference(target);
		}

		// A removed binding skips its finalizer, which it needs again once it observes an object again.
		[Fact, Category(TestCategory.Memory)]
		public async Task RemovedBindingThatIsAppliedAgainIsFinalized()
		{
			var store = new Node { Name = "store" };

			var target = BindRemoveAndBindAgain(store);

			Assert.False(await target.WaitForCollect(), "The target of the binding should not be alive");
			await TestHelpers.Collect();
			Assert.Equal(0, store.ListenerCount);
		}

		// An inherited binding context doesn't raise PropertyChanged.
		[Fact]
		public void ObservedElementAnswersToItsInheritedBindingContext()
		{
			var element = new Label();
			var parent = new ContentView { Content = element, BindingContext = "first" };
			var target = Bind(new OneWayBindingSlim<Label, string?>(
				static label => label.BindingContext as string, 1,
				static (Label label, ref TypedBindingListeners listeners) => listeners.Listen(label, nameof(BindableObject.BindingContext))), element);
			Assert.Equal("first", target.GetValue(TextProperty));

			parent.BindingContext = "second";
			Assert.Equal("second", target.GetValue(TextProperty));

			target.RemoveBinding(TextProperty);
			parent.BindingContext = "third";
			Assert.Equal("second", target.GetValue(TextProperty));
		}

		// The exception of an event accessor is reported once, the walk observes the rest of the path, and the next walk adds
		// the handler again.
		[Fact]
		public void ThrowingSubscriptionIsReportedAndDoesNotStopTheWalk()
		{
			var child = new Node { Name = "child" };
			var other = new Node { Name = "other" };
			var vm = new Node { Child = child, Other = other };
			var binding = new OneWayBindingSlim<Node, string?>(
				static node => $"{node.Child?.Name} {node.Other?.Name}", 4,
				static (Node node, ref TypedBindingListeners listeners) =>
				{
					listeners.Listen(node, nameof(Node.Child));
					if (node.Child is { } child)
						listeners.Listen(child, nameof(Node.Name));
					listeners.Listen(node, nameof(Node.Other));
					if (node.Other is { } other)
						listeners.Listen(other, nameof(Node.Name));
				});
			child.BeforeSubscribe = () =>
			{
				child.BeforeSubscribe = null;
				throw new InvalidOperationException("Event addition failed");
			};
			Target? target = null;

			var failures = CollectFailures(() => target = Bind(binding, vm));

			Assert.Single(failures, failure => failure == "Event addition failed");
			Assert.Equal("child other", target!.GetValue(TextProperty));
			Assert.Equal(1, other.ListenerCount);
			other.Name = "changed";
			Assert.Equal("child changed", target.GetValue(TextProperty));
			Assert.Equal(1, child.ListenerCount);
			child.Name = "updated";
			Assert.Equal("updated changed", target.GetValue(TextProperty));
		}

		// The add accessors of two objects select each other, which never settles. The binding stops following the path after
		// a bounded number of rounds and reports it.
		[Fact]
		public void CycleOfObjectsSelectedByAddAccessorsStops()
		{
			var vm = new Node();
			var first = new Node { Name = "first" };
			var second = new Node { Name = "second" };
			first.OnSubscribe = () => vm.Child = second;
			second.OnSubscribe = () => vm.Child = first;
			var target = Bind(ChildName(), vm);

			var failures = CollectFailures(() => vm.Child = first);

			Assert.Single(failures, failure => failure.StartsWith("The event accessors of the objects in the binding path changed it", StringComparison.Ordinal));
			Assert.Contains(target.GetValue(TextProperty), new[] { "first", "second" });
			Assert.Equal(1, first.ListenerCount + second.ListenerCount);
		}

		static List<string> CollectFailures(Action action)
		{
			var failures = new List<string>();
			EventHandler<BindingBaseErrorEventArgs> handler = (_, e) =>
			{
				if (e.Binding is null)
					failures.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, e.Message, e.MessageArgs));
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
	}
}
