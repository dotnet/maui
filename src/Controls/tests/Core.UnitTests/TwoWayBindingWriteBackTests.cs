#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Xaml.Diagnostics;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	// https://github.com/dotnet/maui/issues/42156
	[Collection("Compiled binding compatibility switches")]
	public class TwoWayBindingWriteBackTests : BaseTestFixture
	{
		public enum Kind
		{
			Reflection,
			CompiledHandlers,
			CompiledSubscriber,
		}

		static readonly BindableProperty CoercedProperty = BindableProperty.Create(
			"Coerced", typeof(string), typeof(TwoWayBindingWriteBackTests), null,
			coerceValue: (_, value) => (value as string)?.ToUpperInvariant());

		static readonly BindableProperty CoercedTypedProperty = BindableProperty<string?>.Create(
			"CoercedTyped", typeof(MockBindable), coerceValue: (_, value) => value?.ToUpperInvariant());

		static BindingBase CreateNameBinding(Kind kind, BindingMode mode = BindingMode.TwoWay, IValueConverter? converter = null, object? targetNullValue = null, ViewModel? source = null) => kind switch
		{
			Kind.Reflection => new Binding(nameof(ViewModel.Name), mode, converter, source: source) { TargetNullValue = targetNullValue },
			Kind.CompiledHandlers => new TypedBinding<ViewModel, string?>(
				vm => (vm.Name, true),
				(vm, value) => vm.Name = value,
				new[] { Tuple.Create<Func<ViewModel, object?>, string>(vm => vm, nameof(ViewModel.Name)) }!)
			{ Mode = mode, Converter = converter, TargetNullValue = targetNullValue, Source = source },
			_ => new TypedBinding<ViewModel, string?>(
				vm => (vm.Name, true),
				(vm, value) => vm.Name = value,
				1,
				(ViewModel vm, ref TypedBindingListeners listeners) => listeners.Listen(vm, nameof(ViewModel.Name)))
			{ Mode = mode, Converter = converter, TargetNullValue = targetNullValue, Source = source },
		};

		static BindingBase CreateAmountBinding(Kind kind) => kind switch
		{
			Kind.Reflection => new Binding(nameof(ViewModel.Amount), BindingMode.TwoWay),
			Kind.CompiledHandlers => new TypedBinding<ViewModel, double>(
				vm => (vm.Amount, true),
				(vm, value) => vm.Amount = value,
				new[] { Tuple.Create<Func<ViewModel, object?>, string>(vm => vm, nameof(ViewModel.Amount)) }!)
			{ Mode = BindingMode.TwoWay },
			_ => new TypedBinding<ViewModel, double>(
				vm => (vm.Amount, true),
				(vm, value) => vm.Amount = value,
				1,
				(ViewModel vm, ref TypedBindingListeners listeners) => listeners.Listen(vm, nameof(ViewModel.Amount)))
			{ Mode = BindingMode.TwoWay },
		};

		[Theory]
		[InlineData(Kind.Reflection)]
		[InlineData(Kind.CompiledHandlers)]
		[InlineData(Kind.CompiledSubscriber)]
		public void SourceValueIsNotWrittenBack(Kind kind)
		{
			var vm = new ViewModel("a");
			var entry = new Entry { BindingContext = vm };

			entry.SetBinding(Entry.TextProperty, CreateNameBinding(kind));
			Assert.Equal("a", entry.Text);
			Assert.Empty(vm.NameWrites);

			vm.UpdateName("b");
			Assert.Equal("b", entry.Text);
			Assert.Empty(vm.NameWrites);

			entry.Text = "c";
			Assert.Equal(new[] { "c" }, vm.NameWrites);

			entry.Text = "b";
			Assert.Equal(new[] { "c", "b" }, vm.NameWrites);
		}

		[Theory]
		[InlineData(Kind.Reflection)]
		[InlineData(Kind.CompiledHandlers)]
		[InlineData(Kind.CompiledSubscriber)]
		public void ValueTypeSourceValueIsNotWrittenBack(Kind kind)
		{
			var vm = new ViewModel("a") { Amount = 0.25 };
			vm.AmountWrites.Clear();
			var slider = new Slider { BindingContext = vm };

			slider.SetBinding(Slider.ValueProperty, CreateAmountBinding(kind));
			vm.UpdateAmount(0.5);
			Assert.Equal(0.5, slider.Value);
			Assert.Empty(vm.AmountWrites);

			slider.Value = 0.75;
			Assert.Equal(new[] { 0.75 }, vm.AmountWrites);
		}

		[Theory]
		[InlineData(Kind.Reflection)]
		[InlineData(Kind.CompiledHandlers)]
		[InlineData(Kind.CompiledSubscriber)]
		public void CoercedValueIsWrittenBack(Kind kind)
		{
			var vm = new ViewModel("a");
			var bindable = new MockBindable { BindingContext = vm };

			bindable.SetBinding(CoercedProperty, CreateNameBinding(kind));
			Assert.Equal(new[] { "A" }, vm.NameWrites);

			vm.UpdateName("b");
			Assert.Equal("B", bindable.GetValue(CoercedProperty));
			Assert.Equal(new[] { "A", "B" }, vm.NameWrites);
		}

		[Theory]
		[InlineData(Kind.Reflection)]
		[InlineData(Kind.CompiledHandlers)]
		[InlineData(Kind.CompiledSubscriber)]
		public void ValueClampedByTheTargetIsWrittenBack(Kind kind)
		{
			var vm = new ViewModel("a");
			var stepper = new Stepper { Maximum = 10, BindingContext = vm };

			stepper.SetBinding(Stepper.ValueProperty, CreateAmountBinding(kind));
			vm.UpdateAmount(20);

			Assert.Equal(10, stepper.Value);
			Assert.Equal(10, vm.Amount);
		}

		[Theory]
		[InlineData(Kind.Reflection)]
		[InlineData(Kind.CompiledHandlers)]
		[InlineData(Kind.CompiledSubscriber)]
		public void EditMadeWhileTheTargetIsUpdatedIsWrittenBack(Kind kind)
		{
			var vm = new ViewModel("a");
			var entry = new Entry { BindingContext = vm };
			entry.SetBinding(Entry.TextProperty, CreateNameBinding(kind));

			var edits = new Queue<string>(new[] { "c", "b" });
			entry.TextChanged += (_, _) =>
			{
				if (edits.TryDequeue(out var edit))
					entry.Text = edit;
			};

			vm.UpdateName("b");

			Assert.Equal("b", entry.Text);
			Assert.Equal("b", vm.Name);
			Assert.Equal(new[] { "c", "b" }, vm.NameWrites);
		}

		[Theory]
		[InlineData(Kind.Reflection, BindingMode.TwoWay)]
		[InlineData(Kind.Reflection, BindingMode.OneWay)]
		[InlineData(Kind.CompiledHandlers, BindingMode.TwoWay)]
		[InlineData(Kind.CompiledHandlers, BindingMode.OneWay)]
		[InlineData(Kind.CompiledSubscriber, BindingMode.TwoWay)]
		[InlineData(Kind.CompiledSubscriber, BindingMode.OneWay)]
		public void SourceUpdateDoesNotWriteToBindingReplacedDuringPropertyChanging(Kind kind, BindingMode originalMode)
		{
			var original = new ViewModel("initial");
			var replacement = new ViewModel("new");
			var entry = new Entry();
			entry.SetBinding(Entry.TextProperty, CreateNameBinding(kind, originalMode, targetNullValue: "none", source: original));

			void ReplaceBinding(object? sender, PropertyChangingEventArgs args)
			{
				if (args.PropertyName != nameof(Entry.Text))
					return;

				entry.PropertyChanging -= ReplaceBinding;
				entry.SetBinding(Entry.TextProperty, CreateNameBinding(kind, source: replacement));
			}

			entry.PropertyChanging += ReplaceBinding;
			original.UpdateName("old");

			Assert.Equal("new", entry.Text);
			Assert.Equal("new", replacement.Name);
			Assert.Empty(replacement.NameWrites);

			entry.Text = "edit";
			Assert.Equal(new[] { "edit" }, replacement.NameWrites);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void MultiBindingUpdateDoesNotWriteToReplacementBinding(bool replaceOnInitialApply)
		{
			var original = new ViewModel("initial");
			var replacement = new ViewModel("new");
			var entry = new Entry();
			var binding = new MultiBinding
			{
				Mode = BindingMode.OneWay,
				StringFormat = "{0}",
				Bindings = new[] { new Binding(nameof(ViewModel.Name), source: original) }
			};
			if (!replaceOnInitialApply)
				entry.SetBinding(Entry.TextProperty, binding);

			void ReplaceBinding(object? sender, PropertyChangingEventArgs args)
			{
				if (args.PropertyName != nameof(Entry.Text))
					return;

				entry.PropertyChanging -= ReplaceBinding;
				entry.SetBinding(Entry.TextProperty, CreateNameBinding(Kind.Reflection, source: replacement));
			}

			entry.PropertyChanging += ReplaceBinding;
			if (replaceOnInitialApply)
				entry.SetBinding(Entry.TextProperty, binding);
			else
				original.UpdateName("old");

			Assert.Equal("new", entry.Text);
			Assert.Equal("new", replacement.Name);
			Assert.Empty(replacement.NameWrites);
		}

		[Theory]
		[InlineData(Kind.Reflection, BindingMode.TwoWay)]
		[InlineData(Kind.Reflection, BindingMode.OneWay)]
		[InlineData(Kind.CompiledHandlers, BindingMode.TwoWay)]
		[InlineData(Kind.CompiledHandlers, BindingMode.OneWay)]
		[InlineData(Kind.CompiledSubscriber, BindingMode.TwoWay)]
		[InlineData(Kind.CompiledSubscriber, BindingMode.OneWay)]
		public void CoercedSourceUpdateDoesNotWriteToBindingReplacedDuringPropertyChanging(Kind kind, BindingMode originalMode)
		{
			var original = new ViewModel("INITIAL");
			var replacement = new ViewModel("NEW");
			var target = new MockBindable();
			target.SetBinding(CoercedTypedProperty, CreateNameBinding(kind, originalMode, source: original), SetterSpecificity.FromBinding);

			void ReplaceBinding(object? sender, PropertyChangingEventArgs args)
			{
				if (args.PropertyName != CoercedTypedProperty.PropertyName)
					return;

				target.PropertyChanging -= ReplaceBinding;
				target.SetBinding(CoercedTypedProperty, CreateNameBinding(kind, source: replacement), SetterSpecificity.FromBinding);
			}

			target.PropertyChanging += ReplaceBinding;
			original.UpdateName("old");

			Assert.Equal("NEW", target.GetValue(CoercedTypedProperty));
			Assert.Equal("NEW", replacement.Name);
			Assert.Empty(replacement.NameWrites);

			replacement.UpdateName("next");
			Assert.Equal("NEXT", target.GetValue(CoercedTypedProperty));
			Assert.Equal(new[] { "NEXT" }, replacement.NameWrites);
		}

		[Theory]
		[InlineData(Kind.Reflection, false, 5)]
		[InlineData(Kind.CompiledHandlers, false, 5)]
		[InlineData(Kind.CompiledSubscriber, false, 5)]
		[InlineData(Kind.Reflection, true, 5)]
		[InlineData(Kind.CompiledHandlers, true, 5)]
		[InlineData(Kind.CompiledSubscriber, true, 5)]
		[InlineData(Kind.Reflection, false, 30)]
		[InlineData(Kind.CompiledHandlers, false, 30)]
		[InlineData(Kind.CompiledSubscriber, false, 30)]
		[InlineData(Kind.Reflection, true, 30)]
		[InlineData(Kind.CompiledHandlers, true, 30)]
		[InlineData(Kind.CompiledSubscriber, true, 30)]
		public void CoercedSourceUpdateDoesNotWriteToNewBindingContext(Kind kind, bool useStyleSpecificity, double replacementAmount)
		{
			var original = new ViewModel("original");
			var replacement = new ViewModel("replacement", notifyOnAmountWrite: false);
			replacement.UpdateAmount(replacementAmount);
			var stepper = new Stepper { Maximum = 10, BindingContext = original };
			var binding = CreateAmountBinding(kind);
			if (useStyleSpecificity)
				stepper.SetBinding(Stepper.ValueProperty, binding, SetterSpecificity.FromBinding);
			else
				stepper.SetBinding(Stepper.ValueProperty, binding);

			void SwitchContext(object? sender, PropertyChangingEventArgs args)
			{
				if (args.PropertyName != nameof(Stepper.Value))
					return;

				stepper.PropertyChanging -= SwitchContext;
				stepper.BindingContext = replacement;
			}

			stepper.PropertyChanging += SwitchContext;
			original.UpdateAmount(20);

			Assert.Empty(original.AmountWrites);
			if (replacementAmount > stepper.Maximum)
			{
				Assert.Equal(10, stepper.Value);
				Assert.Equal(10, replacement.Amount);
				Assert.Equal(new[] { 10d }, replacement.AmountWrites);
			}
			else
			{
				Assert.Equal(5, stepper.Value);
				Assert.Equal(5, replacement.Amount);
				Assert.Empty(replacement.AmountWrites);

				replacement.UpdateAmount(30);
				Assert.Equal(10, stepper.Value);
				Assert.Equal(new[] { 10d }, replacement.AmountWrites);
			}
		}

		[Theory]
		[InlineData(Kind.Reflection, false)]
		[InlineData(Kind.CompiledHandlers, false)]
		[InlineData(Kind.CompiledSubscriber, false)]
		[InlineData(Kind.Reflection, true)]
		[InlineData(Kind.CompiledHandlers, true)]
		[InlineData(Kind.CompiledSubscriber, true)]
		public void CoercedSourceUpdateDoesNotWriteToReplacementPathReceiver(Kind kind, bool useStyleSpecificity)
		{
			var original = new ViewModel("original");
			var replacement = new ViewModel("replacement", notifyOnAmountWrite: false);
			replacement.UpdateAmount(5);
			var root = new Selection(original);
			var stepper = new Stepper { Maximum = 10, BindingContext = root };
			BindingBase binding = kind switch
			{
				Kind.Reflection => new Binding("Item.Amount", BindingMode.TwoWay),
				Kind.CompiledHandlers => new TypedBinding<Selection, double>(
					vm => (vm.Item.Amount, true), (vm, value) => vm.Item.Amount = value,
					new[]
					{
						Tuple.Create<Func<Selection, object>, string>(vm => vm, nameof(Selection.Item)),
						Tuple.Create<Func<Selection, object>, string>(vm => vm.Item, nameof(ViewModel.Amount))
					})
				{ Mode = BindingMode.TwoWay },
				_ => new TypedBinding<Selection, double>(
					vm => (vm.Item.Amount, true), (vm, value) => vm.Item.Amount = value, 2,
					(Selection vm, ref TypedBindingListeners listeners) =>
					{
						listeners.Listen(vm, nameof(Selection.Item));
						listeners.Listen(vm.Item, nameof(ViewModel.Amount));
					})
				{ Mode = BindingMode.TwoWay }
			};
			if (useStyleSpecificity)
				stepper.SetBinding(Stepper.ValueProperty, binding, SetterSpecificity.FromBinding);
			else
				stepper.SetBinding(Stepper.ValueProperty, binding);

			void SwitchItem(object? sender, PropertyChangingEventArgs args)
			{
				if (args.PropertyName != nameof(Stepper.Value))
					return;

				stepper.PropertyChanging -= SwitchItem;
				root.Select(replacement);
			}

			stepper.PropertyChanging += SwitchItem;
			original.UpdateAmount(20);

			Assert.Equal(5, stepper.Value);
			Assert.Equal(5, replacement.Amount);
			Assert.Empty(original.AmountWrites);
			Assert.Empty(replacement.AmountWrites);
		}

		sealed class Selection(ViewModel item) : INotifyPropertyChanged
		{
			public ViewModel Item { get; private set; } = item;
			public event PropertyChangedEventHandler? PropertyChanged;

			public void Select(ViewModel replacement)
			{
				Item = replacement;
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Item)));
			}
		}

		[Theory]
		[InlineData(Kind.Reflection, false)]
		[InlineData(Kind.Reflection, true)]
		[InlineData(Kind.CompiledHandlers, false)]
		[InlineData(Kind.CompiledHandlers, true)]
		[InlineData(Kind.CompiledSubscriber, false)]
		[InlineData(Kind.CompiledSubscriber, true)]
		public void SourceUpdateQueuedByTextChangedIsNotWrittenBack(Kind kind, bool useConverter)
		{
			var converter = useConverter ? new SuffixConverter() : null;
			var vm = new ViewModel("initial");
			var entry = new Entry { BindingContext = vm };
			entry.SetBinding(Entry.TextProperty, CreateNameBinding(kind, converter: converter));

			entry.TextChanged += (_, args) =>
			{
				if (args.NewTextValue == (useConverter ? "first!" : "first"))
					vm.UpdateName("Second");
			};

			vm.UpdateName("first");

			Assert.Equal(useConverter ? "Second!" : "Second", entry.Text);
			Assert.Equal("Second", vm.Name);
			Assert.Empty(vm.NameWrites);
			if (converter is not null)
				Assert.Equal(0, converter.ConvertBackCount);
		}

		[Theory]
		[InlineData(Kind.Reflection)]
		[InlineData(Kind.CompiledHandlers)]
		[InlineData(Kind.CompiledSubscriber)]
		public void CoercedSourceUpdateQueuedByPropertyChangedIsWrittenBack(Kind kind)
		{
			var vm = new ViewModel("INITIAL");
			var bindable = new MockBindable { BindingContext = vm };
			bindable.SetBinding(CoercedTypedProperty, CreateNameBinding(kind));

			bindable.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == CoercedTypedProperty.PropertyName && (string?)bindable.GetValue(CoercedTypedProperty) == "FIRST")
					vm.UpdateName("second");
			};

			vm.UpdateName("FIRST");

			Assert.Equal("SECOND", bindable.GetValue(CoercedTypedProperty));
			Assert.Equal("SECOND", vm.Name);
			Assert.Equal(new[] { "SECOND" }, vm.NameWrites);
		}

		[Theory]
		[InlineData(Kind.Reflection)]
		[InlineData(Kind.CompiledHandlers)]
		[InlineData(Kind.CompiledSubscriber)]
		public void ConvertedValueIsNotConvertedBack(Kind kind)
		{
			var converter = new SuffixConverter();
			var vm = new ViewModel("a");
			var entry = new Entry { BindingContext = vm };

			entry.SetBinding(Entry.TextProperty, CreateNameBinding(kind, converter: converter));
			Assert.Equal("a!", entry.Text);
			Assert.Equal(0, converter.ConvertBackCount);
			Assert.Empty(vm.NameWrites);

			entry.Text = "b!";
			Assert.Equal(new[] { "b" }, vm.NameWrites);
		}

		[Theory]
		[InlineData(Kind.Reflection)]
		[InlineData(Kind.CompiledHandlers)]
		[InlineData(Kind.CompiledSubscriber)]
		public void TargetNullValueIsNotWrittenToTheSource(Kind kind)
		{
			var vm = new ViewModel(null);
			var entry = new Entry { BindingContext = vm };

			entry.SetBinding(Entry.TextProperty, CreateNameBinding(kind, targetNullValue: "none"));

			Assert.Equal("none", entry.Text);
			Assert.Null(vm.Name);
			Assert.Empty(vm.NameWrites);
		}

		[Theory]
		[InlineData(Kind.Reflection)]
		[InlineData(Kind.CompiledHandlers)]
		[InlineData(Kind.CompiledSubscriber)]
		public void OneWayToSourceStillWritesTheSource(Kind kind)
		{
			var vm = new ViewModel("a");
			var entry = new Entry { Text = "target", BindingContext = vm };

			entry.SetBinding(Entry.TextProperty, CreateNameBinding(kind, BindingMode.OneWayToSource));
			entry.Text = "edit";

			Assert.Equal(new[] { "target", "edit" }, vm.NameWrites);
		}

		[Fact]
		public void ReadOnlySourceIsReportedOnlyWhenTheTargetIsEdited()
		{
			var failures = new List<string>();
			void OnBindingFailed(object? sender, BindingBaseErrorEventArgs args) => failures.Add(args.Message);

			var vm = new ViewModel("a");
			var entry = new Entry { BindingContext = vm };
			var diagnostics = RuntimeFeature.EnableMauiDiagnostics;
			AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics", true);
			BindingDiagnostics.BindingFailed += OnBindingFailed;
			try
			{
				entry.SetBinding(Entry.TextProperty, new TypedBinding<ViewModel, string?>(
					vm => (vm.Name, true),
					TypedBinding<ViewModel, string?>.ReadOnlySetter,
					1,
					(ViewModel vm, ref TypedBindingListeners listeners) => listeners.Listen(vm, nameof(ViewModel.Name)))
				{ Mode = BindingMode.TwoWay });
				vm.UpdateName("b");
				Assert.Empty(failures);

				entry.Text = "c";
				Assert.Single(failures);
			}
			finally
			{
				BindingDiagnostics.BindingFailed -= OnBindingFailed;
				AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.EnableMauiDiagnostics", diagnostics);
			}
		}

		sealed class SuffixConverter : IValueConverter
		{
			public int ConvertBackCount { get; private set; }

			public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value + "!";

			public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
			{
				ConvertBackCount++;
				return ((string?)value)?.TrimEnd('!');
			}
		}

		sealed class ViewModel(string? name, bool notifyOnAmountWrite = true) : INotifyPropertyChanged
		{
			string? _name = name;
			double _amount;

			public event PropertyChangedEventHandler? PropertyChanged;

			public List<string?> NameWrites { get; } = new();

			public List<double> AmountWrites { get; } = new();

			public string? Name
			{
				get => _name;
				set
				{
					NameWrites.Add(value);
					if (_name != value)
						UpdateName(value);
				}
			}

			public double Amount
			{
				get => _amount;
				set
				{
					AmountWrites.Add(value);
					if (!notifyOnAmountWrite)
						_amount = value;
					else if (_amount != value)
						UpdateAmount(value);
				}
			}

			public void UpdateName(string? value)
			{
				_name = value;
				Raise(nameof(Name));
			}

			public void UpdateAmount(double value)
			{
				_amount = value;
				Raise(nameof(Amount));
			}

			void Raise(string propertyName) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
		}
	}
}
