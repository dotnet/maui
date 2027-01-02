#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Xaml.Diagnostics;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	// A slim binding with an explicit source reads the source as a slim binding reads the binding context, and ignores the
	// binding context, as a TypedBinding with a Source does.
	public class SourcedBindingSlimTests : BaseTestFixture
	{
		static readonly BindableProperty<int> ValueProperty = BindableProperty<int>.Create("Value", typeof(Leaf));

		sealed class Leaf : View
		{
			public int Value => GetValue(ValueProperty);
		}

		sealed class Host : ContentView
		{
			public static readonly BindableProperty<int> NumberProperty = BindableProperty<int>.Create(nameof(Number), typeof(Host));

			public int Number
			{
				get => GetValue(NumberProperty);
				set => SetValue(NumberProperty, value);
			}
		}

		sealed class Model : INotifyPropertyChanged
		{
			PropertyChangedEventHandler? _changed;
			int _value;

			public int Value
			{
				get => _value;
				set { _value = value; _changed?.Invoke(this, new PropertyChangedEventArgs(nameof(Value))); }
			}

			public int SubscriberCount { get; private set; }

			public event PropertyChangedEventHandler? PropertyChanged
			{
				add { _changed += value; SubscriberCount++; }
				remove { _changed -= value; SubscriberCount--; }
			}
		}

		sealed class Recorder : Behavior<View>
		{
			public static readonly BindableProperty<string?> TextProperty = BindableProperty<string?>.Create(nameof(Text), typeof(Recorder));

			public string? Text => GetValue(TextProperty);
		}

		static IBinding ModelValue(BindingMode mode) => mode switch
		{
			BindingMode.OneWay => new OneWayBindingSlim<Model, int>(static model => model.Value, 1, ListenToValue),
			BindingMode.TwoWay => new TwoWayBindingSlim<Model, int>(static model => model.Value, static (model, value) => model.Value = value, 1, ListenToValue),
			BindingMode.OneTime => new OneTimeBindingSlim<Model, int>(static model => model.Value),
			BindingMode.OneWayToSource => new OneWayToSourceBindingSlim<Model, int>(static (model, value) => model.Value = value),
			_ => throw new ArgumentOutOfRangeException(nameof(mode)),
		};

		static void ListenToValue(Model model, ref TypedBindingListeners listeners) => listeners.Listen(model, nameof(Model.Value));

		static IBinding HostNumber(BindingMode mode = BindingMode.OneWay) => mode switch
		{
			BindingMode.OneWay => new OneWayBindingSlim<Host, int>(static host => host.Number, 1, ListenToNumber),
			BindingMode.TwoWay => new TwoWayBindingSlim<Host, int>(static host => host.Number, static (host, value) => host.Number = value, 1, ListenToNumber),
			_ => throw new ArgumentOutOfRangeException(nameof(mode)),
		};

		static void ListenToNumber(Host host, ref TypedBindingListeners listeners) => listeners.Listen(host, nameof(Host.Number));

		static RelativeBindingSource Ancestor(Type type, int level = 1) => new(RelativeBindingSourceMode.FindAncestor, type, level);

		static RelativeBindingSource AncestorContext(Type type) => new(RelativeBindingSourceMode.FindAncestorBindingContext, type);

		[Theory]
		[InlineData(BindingMode.OneWay)]
		[InlineData(BindingMode.TwoWay)]
		[InlineData(BindingMode.OneTime)]
		[InlineData(BindingMode.OneWayToSource)]
		public void FixedSourceIgnoresTheBindingContext(BindingMode mode)
		{
			var source = new Model { Value = 1 };
			var context = new Model { Value = 2 };
			var leaf = new Leaf { BindingContext = context };
			leaf.SetBinding(ValueProperty, new SourcedBindingSlim(ModelValue(mode), source));

			var reads = mode != BindingMode.OneWayToSource;
			Assert.Equal(reads ? 1 : 0, leaf.Value);
			Assert.Equal(mode == BindingMode.OneWayToSource ? 0 : 1, source.Value);

			leaf.BindingContext = new Model { Value = 3 };
			leaf.BindingContext = null;
			Assert.Equal(reads ? 1 : 0, leaf.Value);
			Assert.Equal(0, context.SubscriberCount);

			source.Value = 4;
			Assert.Equal(mode is BindingMode.OneWay or BindingMode.TwoWay ? 4 : reads ? 1 : 0, leaf.Value);

			leaf.SetValue(ValueProperty, 5);
			Assert.Equal(mode is BindingMode.TwoWay or BindingMode.OneWayToSource ? 5 : 4, source.Value);

			leaf.RemoveBinding(ValueProperty);
			Assert.Equal(0, source.SubscriberCount);
		}

		[Fact]
		public void FixedSourceOfTheBindingContextPropertyIgnoresTheInheritedContext()
		{
			var source = new Model { Value = 1 };
			var parent = new StackLayout { BindingContext = new Model { Value = 2 } };
			var label = new Label { Parent = parent };
			label.SetBinding(BindableObject.BindingContextProperty, new SourcedBindingSlim(new OneWayBindingSlim<Model, object?>(static model => model, 0, null), source));
			Assert.Same(source, label.BindingContext);

			parent.BindingContext = new Model();
			Assert.Same(source, label.BindingContext);
		}

		[Fact]
		public void SourceOfAnotherTypeGivesTheDefaultValueAndIsReported()
		{
			var diagnostics = RuntimeFeature.EnableMauiDiagnostics;
			AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics", true);
			var failures = new List<string>();
			void OnFailure(object? sender, BindingBaseErrorEventArgs e) => failures.Add(e.Message);
			BindingDiagnostics.BindingFailed += OnFailure;
			try
			{
				var leaf = new Leaf();
				leaf.SetBinding(ValueProperty, new SourcedBindingSlim(ModelValue(BindingMode.OneWay), new Host { Number = 1 }));
				Assert.Equal(0, leaf.Value);
			}
			finally
			{
				BindingDiagnostics.BindingFailed -= OnFailure;
				AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics", diagnostics);
			}

			Assert.Contains(failures, failure => failure.Contains("Mismatch", StringComparison.Ordinal));
		}

		[Fact]
		public void OnlyASlimBindingWithoutASourceCanBeWrapped()
		{
			Assert.Throws<ArgumentException>(() => new SourcedBindingSlim(new Binding("Value"), new Model()));
			Assert.Throws<ArgumentException>(() => new SourcedBindingSlim(new SourcedBindingSlim(ModelValue(BindingMode.OneWay), new Model()), new Model()));
			Assert.Throws<ArgumentNullException>(() => new SourcedBindingSlim(ModelValue(BindingMode.OneWay), null!));
		}

		[Fact]
		public void SelfReadsTheTarget()
		{
			var label = new Label { StyleId = "first", BindingContext = new Model() };
			label.SetBinding(Label.TextProperty, new SourcedBindingSlim(
				new OneWayBindingSlim<Label, string>(static label => label.StyleId, 1,
					static (Label label, ref TypedBindingListeners listeners) => listeners.Listen(label, nameof(Label.StyleId))),
				RelativeBindingSource.Self));
			Assert.Equal("first", label.Text);

			label.StyleId = "second";
			Assert.Equal("second", label.Text);

			label.BindingContext = new Model();
			Assert.Equal("second", label.Text);
		}

		[Fact]
		public void SelfOfABehaviorIsTheBehavior()
		{
			var behavior = new Recorder();
			behavior.SetBinding(Recorder.TextProperty, new SourcedBindingSlim(
				new OneTimeBindingSlim<Recorder, string?>(static recorder => recorder.GetType().Name), RelativeBindingSource.Self));

			Assert.Equal(nameof(Recorder), behavior.Text);
		}

		sealed class Plain : BindableObject { }

		[Fact]
		public void TargetThatIsNeitherAnElementNorABehaviorCantResolveARelativeSource()
		{
			var target = new Plain();
			Assert.Throws<InvalidOperationException>(() => target.SetBinding(ValueProperty, new SourcedBindingSlim(
				new OneTimeBindingSlim<Plain, int>(static plain => 1), RelativeBindingSource.Self)));
		}

		[Theory]
		[InlineData(BindingMode.OneWay)]
		[InlineData(BindingMode.TwoWay)]
		public void TemplatedParentIsTheSourceOnceTheTemplateIsApplied(BindingMode mode)
		{
			var leaf = new Leaf();
			var host = new Host
			{
				Number = 1,
				ControlTemplate = new ControlTemplate(() =>
				{
					leaf.SetBinding(ValueProperty, new SourcedBindingSlim(HostNumber(mode), RelativeBindingSource.TemplatedParent));
					return leaf;
				}),
			};
			Assert.Equal(1, leaf.Value);

			host.Number = 2;
			Assert.Equal(2, leaf.Value);

			host.BindingContext = new Model();
			host.Number = 3;
			Assert.Equal(3, leaf.Value);

			leaf.SetValue(ValueProperty, 4);
			Assert.Equal(mode == BindingMode.TwoWay ? 4 : 3, host.Number);
		}

		[Fact]
		public void FindAncestorFollowsTheAncestry()
		{
			var near = new Host { Number = 1 };
			var far = new Host { Number = 2, Content = new StackLayout { Children = { near } } };
			var leaf = new Leaf();
			leaf.SetBinding(ValueProperty, new SourcedBindingSlim(HostNumber(), Ancestor(typeof(Host), level: 2)));
			Assert.Equal(0, leaf.Value);

			// The tree is built bottom-up, after the binding is applied.
			near.Content = leaf;
			Assert.Equal(2, leaf.Value);

			far.Number = 3;
			Assert.Equal(3, leaf.Value);

			var other = new Host { Number = 4, Content = new Host { Number = 5 } };
			((Host)other.Content).Content = new StackLayout();
			near.Content = null;
			Assert.Equal(0, leaf.Value);
			((StackLayout)((Host)other.Content).Content).Children.Add(leaf);
			Assert.Equal(4, leaf.Value);

			far.Number = 6;
			other.Number = 7;
			Assert.Equal(7, leaf.Value);
			leaf.BindingContext = new Model();
			Assert.Equal(7, leaf.Value);
		}

		[Fact]
		public void TwoWayFindAncestorWritesToTheAncestor()
		{
			var host = new Host { Number = 1 };
			var leaf = new Leaf();
			host.Content = new StackLayout { Children = { leaf } };
			leaf.SetBinding(ValueProperty, new SourcedBindingSlim(HostNumber(BindingMode.TwoWay), Ancestor(typeof(Host))));
			Assert.Equal(1, leaf.Value);

			leaf.SetValue(ValueProperty, 2);
			Assert.Equal(2, host.Number);
		}

		[Theory]
		[InlineData(BindingMode.OneWay)]
		[InlineData(BindingMode.TwoWay)]
		[InlineData(BindingMode.OneWayToSource)]
		public void FindAncestorBindingContextFollowsTheContextOfTheAncestor(BindingMode mode)
		{
			var first = new Model { Value = 1 };
			var page = new ContentPage { BindingContext = first };
			var layout = new StackLayout { BindingContext = new Host() };
			page.Content = layout;
			var leaf = new Leaf();
			leaf.SetBinding(ValueProperty, new SourcedBindingSlim(ModelValue(mode), AncestorContext(typeof(Model))));
			layout.Children.Add(leaf);
			Assert.Equal(mode == BindingMode.OneWayToSource ? 0 : 1, leaf.Value);

			var second = new Model { Value = 2 };
			page.BindingContext = second;
			Assert.Equal(mode == BindingMode.OneWayToSource ? 0 : 2, leaf.Value);
			Assert.Equal(0, first.SubscriberCount);

			// The nearest ancestor whose binding context is a Model.
			var third = new Model { Value = 3 };
			layout.BindingContext = third;
			Assert.Equal(mode == BindingMode.OneWayToSource ? 0 : 3, leaf.Value);
			Assert.Equal(0, second.SubscriberCount);

			leaf.SetValue(ValueProperty, 4);
			Assert.Equal(mode == BindingMode.OneWay ? 3 : 4, third.Value);

			leaf.RemoveBinding(ValueProperty);
			Assert.Equal(0, third.SubscriberCount);
		}

		[Fact]
		public void RemovingTheBindingStopsFollowingTheAncestry()
		{
			var page = new ContentPage { BindingContext = new Model { Value = 1 } };
			var layout = new StackLayout();
			page.Content = layout;
			var leaf = new Leaf();
			layout.Children.Add(leaf);
			leaf.SetBinding(ValueProperty, new SourcedBindingSlim(ModelValue(BindingMode.OneWay), AncestorContext(typeof(Model))));
			Assert.Equal(1, leaf.Value);

			leaf.RemoveBinding(ValueProperty);
			page.BindingContext = new Model { Value = 2 };
			layout.Children.Remove(leaf);
			new StackLayout { BindingContext = new Model { Value = 3 } }.Children.Add(leaf);
			Assert.Equal(1, leaf.Value);
		}

		[Fact]
		public void BehaviorResolvesFromTheAttachedElement()
		{
			var model = new Model { Value = 1 };
			var page = new ContentPage { BindingContext = model };
			var behavior = new Recorder();
			behavior.SetBinding(Recorder.TextProperty, new SourcedBindingSlim(
				new OneWayBindingSlim<Model, string?>(static model => model.Value.ToString(), 1,
					static (Model model, ref TypedBindingListeners listeners) => listeners.Listen(model, nameof(Model.Value))),
				AncestorContext(typeof(Model))));
			var element = new Leaf();
			element.Behaviors.Add(behavior);
			Assert.Null(behavior.Text);

			page.Content = element;
			Assert.Equal("1", behavior.Text);

			model.Value = 2;
			Assert.Equal("2", behavior.Text);
		}
	}
}
