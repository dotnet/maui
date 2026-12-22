using Xunit;

namespace BindingSourceGen.UnitTests;

// SetBinding calls to a bindable property whose value type is known (see SlimBinding.GetValueType) that need nothing but a getter, a setter and a mode create the
// slim binding of their realized mode. A call whose realized mode the generator can't tell creates a TypedBinding.
public class SlimBindingGenerationTests
{
	const string Declarations = """
		public sealed class Vm
		{
			public int Count { get; set; }
			public double Level { get; set; }
			public string Name { get; set; } = "";
			public string ReadOnlyName => Name;
			public Child Child { get; set; } = new();
			public SourceDefined Custom => new(42);
			public object Custom2 => Child;
			public Child? MaybeChild => null;
			public Child? Selected { get; set; }
			public Child Required { get; set; } = new();
			public System.Collections.Generic.IList<object> Tags { get; set; } = new System.Collections.Generic.List<object>();
		}

		public sealed class Child
		{
			public string Name { get; set; } = "";
		}

		public readonly record struct SourceDefined(int Value)
		{
			public static implicit operator double(SourceDefined value) => value.Value;
		}

		public readonly record struct TargetDefined(int Value)
		{
			public static implicit operator TargetDefined(int value) => new(value);
		}

		public sealed class Gauge : BindableObject
		{
			// The generator only reads the attributes: BindableProperty<T> isn't public, so the fields are nongeneric.
			[BindableProperty<double>]
			public static readonly BindableProperty LevelProperty = BindableProperty.Create("Level", typeof(double), typeof(Gauge), 0d);
			[BindableProperty<string>]
			public static readonly BindableProperty TextProperty = BindableProperty.Create("Text", typeof(string), typeof(Gauge), "");
			[BindableProperty<TargetDefined>]
			public static readonly BindableProperty ConvertedProperty = BindableProperty.Create("Converted", typeof(TargetDefined), typeof(Gauge), default(TargetDefined));
			[BindableProperty<object>]
			public static readonly BindableProperty BoxedProperty = BindableProperty.Create("Boxed", typeof(object), typeof(Gauge));
			[BindableProperty<double>(DefaultBindingMode = BindingMode.TwoWay)]
			public static readonly BindableProperty TwoWayProperty = BindableProperty.Create("TwoWay", typeof(double), typeof(Gauge), 0d, BindingMode.TwoWay);
			// Neither the type of these fields nor their initializers tell the type of their values; only the attribute does.
			[BindableProperty<double>]
			public static readonly BindableProperty DeclaredProperty = Opaque();
			[BindableProperty<double>(DefaultBindingMode = BindingMode.TwoWay)]
			public static readonly BindableProperty DeclaredTwoWayProperty = OpaqueTwoWay();
			public static readonly BindableProperty OpaqueProperty = Opaque();
			static BindableProperty Opaque() => BindableProperty.Create("Opaque", typeof(double), typeof(Gauge), 0d);
			static BindableProperty OpaqueTwoWay() => BindableProperty.Create("DeclaredTwoWay", typeof(double), typeof(Gauge), 0d, BindingMode.TwoWay);
		}
		""";

	const string Internals = "global::Microsoft.Maui.Controls.Internals.";

	static string Generate(string call)
	{
		var result = SourceGenHelpers.Run($$"""
			using Microsoft.Maui.Controls;

			var label = new Label();
			var target = new Gauge();
			var button = new Button();
			var collectionView = new CollectionView();
			var mode = System.Enum.Parse<BindingMode>("OneWay");
			{{call}};

			{{Declarations}}
			""");
		AssertExtensions.AssertNoDiagnostics(result);
		return SourceGenHelpers.GetGeneratedBindingSource(result);
	}

	[Theory]
	[InlineData(", BindingMode.OneWay", "OneWayBindingSlim", true, true, false)]
	[InlineData(", BindingMode.OneTime", "OneTimeBindingSlim", true, false, false)]
	[InlineData(", BindingMode.TwoWay", "TwoWayBindingSlim", true, true, true)]
	[InlineData(", BindingMode.OneWayToSource", "OneWayToSourceBindingSlim", false, false, true)]
	// The default mode of Label.TextProperty is OneWay.
	[InlineData("", "OneWayBindingSlim", true, true, false)]
	public void EmitsOnlyWhatTheModeNeeds(string mode, string type, bool reads, bool observes, bool writes)
	{
		var generated = Generate($"label.SetBinding(Label.TextProperty, static (Vm vm) => vm.Name{mode})");

		Assert.Contains($"new {Internals}{type}<global::Vm, string>(", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("TypedBinding<", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("Create(", generated, StringComparison.Ordinal);
		Assert.Equal(reads, generated.Contains("getter: getter", StringComparison.Ordinal));
		Assert.Equal(observes, generated.Contains("listeners.Listen(source, \"Name\");", StringComparison.Ordinal));
		Assert.Equal(observes, generated.Contains("listenerCount:", StringComparison.Ordinal));
		Assert.Equal(writes, generated.Contains("source.Name = value;", StringComparison.Ordinal));
		Assert.Equal(writes, generated.Contains("setter:", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("Gauge.TwoWayProperty", "TwoWayBindingSlim")]
	[InlineData("Gauge.LevelProperty", "OneWayBindingSlim")]
	// The attribute declares the default mode, OneWay unless it says otherwise.
	[InlineData("Gauge.DeclaredProperty", "OneWayBindingSlim")]
	[InlineData("Gauge.DeclaredTwoWayProperty", "TwoWayBindingSlim")]
	public void DefaultModeOfAPropertyInTheCompilationIsResolved(string property, string type)
	{
		var generated = Generate($"target.SetBinding({property}, static (Vm vm) => vm.Level)");

		Assert.Contains($"new {Internals}{type}<global::Vm, double>(", generated, StringComparison.Ordinal);
	}

	// A literal null is the default of these parameters.
	[Theory]
	[InlineData("label.SetBinding(Label.TextProperty, static (Vm vm) => vm.Name, BindingMode.OneWay, converter: null)")]
	[InlineData("label.SetBinding(Label.TextProperty, static (Vm vm) => vm.Name, source: null)")]
	[InlineData("label.SetBinding(Label.TextProperty, static (Vm vm) => vm.Name, stringFormat: null, fallbackValue: null, targetNullValue: null)")]
	[InlineData("label.SetBinding(Label.TextProperty, static (Vm vm) => vm.Name, converter: null, converterParameter: null, source: null)")]
	public void NullArgumentsCreateASlimBinding(string call)
	{
		var generated = Generate(call);

		Assert.Contains($"new {Internals}OneWayBindingSlim<global::Vm, string>(", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("TypedBinding<", generated, StringComparison.Ordinal);
	}

	// The binding reads a source that isn't null instead of the binding context, as a TypedBinding with a Source does.
	[Theory]
	[InlineData("label.SetBinding(Label.TextProperty, static (Vm vm) => vm.Name, source: new Vm())", "OneWayBindingSlim<global::Vm, string>")]
	[InlineData("label.SetBinding(Label.TextProperty, static (Label l) => l.StyleId, source: RelativeBindingSource.Self)", "OneWayBindingSlim<global::Microsoft.Maui.Controls.Label, string>")]
	[InlineData("target.SetBinding(Gauge.TwoWayProperty, static (Vm vm) => vm.Level, source: label.BindingContext)", "TwoWayBindingSlim<global::Vm, double>")]
	public void SourceWrapsTheSlimBinding(string call, string type)
	{
		var generated = Generate(call);

		Assert.Contains($"global::Microsoft.Maui.Controls.IBinding binding = new {Internals}{type}(", generated, StringComparison.Ordinal);
		Assert.Contains($"bindableObject.SetBinding(bindableProperty, source is {{ }} bindingSource ? new {Internals}SourcedBindingSlim(binding, bindingSource) : binding);", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("TypedBinding<", generated, StringComparison.Ordinal);
	}

	// The source doesn't notify changes, which a binding dispatches through the global dispatcher that other tests replace.
	[Fact]
	public void SourceIsReadInsteadOfTheBindingContext()
	{
		var values = MethodCallTests.RunScenario("""
			using Microsoft.Maui.Controls;

			public sealed class Counter
			{
				public double Count { get; set; }
			}

			public static class Scenario
			{
				public static string?[] Run()
				{
					var source = new Counter { Count = 1 };
					var context = new Counter { Count = 2 };
					var label = new Label { BindingContext = context };
					label.SetBinding(VisualElement.RotationProperty, static (Counter c) => c.Count, BindingMode.TwoWay, source: source);
					var nullSource = new Label { BindingContext = context };
					nullSource.SetBinding(VisualElement.RotationProperty, static (Counter c) => c.Count, BindingMode.OneWay, source: label.Parent);
					var first = label.Rotation;
					label.BindingContext = new Counter { Count = 3 };
					var second = label.Rotation;
					label.Rotation = 5;
					return [first.ToString(), second.ToString(), source.Count.ToString(), context.Count.ToString(), nullSource.Rotation.ToString()];
				}
			}
			""", generated =>
			{
				Assert.Contains("TwoWayBindingSlim<global::Counter, double>(", generated, StringComparison.Ordinal);
				Assert.Contains("SourcedBindingSlim(binding, bindingSource)", generated, StringComparison.Ordinal);
				Assert.DoesNotContain("TypedBinding<", generated, StringComparison.Ordinal);
			});

		Assert.Equal(["1", "1", "5", "2", "2"], values);
	}

	// The binding calls the getter of the call, which captures nothing, and observes its path.
	[Fact]
	public void GetterIsPassedAsIs()
	{
		var generated = Generate("label.SetBinding(Label.TextProperty, static (Vm vm) => vm.Child?.Name, BindingMode.OneWay)");

		Assert.Contains("getter: getter,", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("source =>", generated.Substring(0, generated.IndexOf("listenerCount:", StringComparison.Ordinal)), StringComparison.Ordinal);
		Assert.Contains("listenerCount: 2,", generated, StringComparison.Ordinal);
	}

	// A Func<Vm, string> is a Func<Vm, object>.
	[Fact]
	public void GetterOfADerivedTypeIsPassedAsIs()
	{
		var generated = Generate("target.SetBinding(Gauge.BoxedProperty, static (Vm vm) => vm.Name, BindingMode.OneWay)");

		Assert.Contains($"new {Internals}OneWayBindingSlim<global::Vm, object>(", generated, StringComparison.Ordinal);
		Assert.Contains("getter: getter,", generated, StringComparison.Ordinal);
	}

	// A binding of the binding context reads the context inherited from the parent.
	[Fact]
	public void BindingContextCreatesASlimBinding()
	{
		var generated = Generate("label.SetBinding(BindableObject.BindingContextProperty, static (Vm vm) => vm.Child)");

		Assert.Contains($"new {Internals}OneWayBindingSlim<global::Vm, object>(", generated, StringComparison.Ordinal);
		Assert.Contains("listeners.Listen(source, \"Child\");", generated, StringComparison.Ordinal);
	}

	// The getter is called as is, so it can replace a null value; the binding observes the path on the left.
	[Theory]
	[InlineData("static (Vm vm) => vm.Child?.Name ?? \"<missing>\"")]
	[InlineData("static (Vm vm) => (vm.Child?.Name ?? string.Empty)")]
	public void CoalescedPathIsObserved(string getter)
	{
		var generated = Generate($"label.SetBinding(Label.TextProperty, {getter})");

		Assert.Contains($"new {Internals}OneWayBindingSlim<global::Vm, string>(", generated, StringComparison.Ordinal);
		Assert.Contains("getter: getter,", generated, StringComparison.Ordinal);
		Assert.Contains("listeners.Listen(source, \"Child\");", generated, StringComparison.Ordinal);
		Assert.Contains("listenerCount: 2,", generated, StringComparison.Ordinal);
	}

	[Theory]
	// The value on the right reads the source, which the binding wouldn't observe.
	[InlineData("label.SetBinding(Label.TextProperty, static (Vm vm) => vm.Child?.Name ?? vm.Name)")]
	// Only a slim binding calls the getter as is, and the runtime catches the FormatException of this format.
	[InlineData("label.SetBinding(Label.TextProperty, static (Vm vm) => vm.Child?.Name ?? \"\", stringFormat: \"{0} {1}\")")]
	public void CoalescedPathThatOnlyASlimBindingCanObserveIsReported(string call)
	{
		var result = SourceGenHelpers.Run($$"""
			using Microsoft.Maui.Controls;

			var label = new Label();
			{{call}};

			{{Declarations}}
			""");

		Assert.Contains(result.SourceGeneratorDiagnostics, diagnostic => diagnostic.Id == "BSG0001");
	}

	// A lambda converts the value of the getter implicitly, in a mode that doesn't write it back.
	[Theory]
	[InlineData("target.SetBinding(Gauge.LevelProperty, static (Vm vm) => vm.Count)", "OneWayBindingSlim<global::Vm, double>")]
	[InlineData("target.SetBinding(Gauge.LevelProperty, static (Vm vm) => vm.Custom, BindingMode.OneWay)", "OneWayBindingSlim<global::Vm, double>")]
	[InlineData("target.SetBinding(Gauge.ConvertedProperty, static (Vm vm) => vm.Count, BindingMode.OneTime)", "OneTimeBindingSlim<global::Vm, global::TargetDefined>")]
	[InlineData("target.SetBinding(Gauge.DeclaredProperty, static (Vm vm) => vm.Count, BindingMode.OneWay)", "OneWayBindingSlim<global::Vm, double>")]
	[InlineData("target.SetBinding(Gauge.BoxedProperty, static (Vm vm) => vm.Count, BindingMode.OneWay)", "OneWayBindingSlim<global::Vm, object>")]
	public void GetterOfAnotherValueTypeIsWrapped(string call, string type)
	{
		var generated = Generate(call);

		Assert.Contains($"new {Internals}{type}(", generated, StringComparison.Ordinal);
		Assert.Contains("getter: source => getter(source)", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("TypedBinding<", generated, StringComparison.Ordinal);
	}

	// The binding reports every write to the source, as a TypedBinding does.
	[Theory]
	[InlineData("label.SetBinding(Label.TextProperty, static (Vm vm) => vm.ReadOnlyName, BindingMode.TwoWay)")]
	[InlineData("label.SetBinding(Label.TextProperty, static (Vm vm) => vm.Child?.Name ?? \"\", BindingMode.TwoWay)")]
	public void PathThatCantBeWrittenGivesATwoWayBindingWithoutASetter(string call)
	{
		var generated = Generate(call);

		Assert.Contains($"new {Internals}TwoWayBindingSlim<global::Vm, string>(", generated, StringComparison.Ordinal);
		Assert.Contains("setter: null,", generated, StringComparison.Ordinal);
	}

	// The object properties of Controls, such as CommandParameter, declare their value type.
	[Theory]
	[InlineData("button.SetBinding(Button.CommandParameterProperty, static (Vm vm) => vm.Child)", "OneWayBindingSlim<global::Vm, object>", "getter: getter,")]
	[InlineData("button.SetBinding(Button.CommandParameterProperty, static (Vm vm) => vm.MaybeChild)", "OneWayBindingSlim<global::Vm, object?>", "getter: getter,")]
	[InlineData("button.SetBinding(Button.CommandParameterProperty, static (Vm vm) => vm.Count)", "OneWayBindingSlim<global::Vm, object>", "getter: source => getter(source),")]
	[InlineData("collectionView.SetBinding(SelectableItemsView.SelectionChangedCommandParameterProperty, static (Vm vm) => vm.Selected)", "OneWayBindingSlim<global::Vm, object?>", "getter: getter,")]
	public void ObjectPropertyOfControlsCreatesASlimBinding(string call, string type, string getter)
	{
		var generated = Generate(call);

		Assert.Contains($"new {Internals}{type}(", generated, StringComparison.Ordinal);
		Assert.Contains(getter, generated, StringComparison.Ordinal);
		Assert.DoesNotContain("TypedBinding<", generated, StringComparison.Ordinal);
	}

	// The default mode of SelectedItem is TwoWay: the setter writes back only an instance of the source property's type, as a
	// TypedBinding does, and null when the property accepts it.
	[Theory]
	[InlineData("static (Vm vm) => vm.Selected", "object?", "if (value is not (null or global::Child))", "source.Selected = (global::Child?)value;")]
	[InlineData("static (Vm vm) => vm.Required", "object", "if (value is not global::Child __typedValue)", "source.Required = __typedValue;")]
	public void SelectedItemWritesBackAnInstanceOfTheSourceType(string getter, string valueType, string guard, string assignment)
	{
		var generated = Generate($"collectionView.SetBinding(SelectableItemsView.SelectedItemProperty, {getter})");

		Assert.Contains($"new {Internals}TwoWayBindingSlim<global::Vm, {valueType}>(", generated, StringComparison.Ordinal);
		Assert.Contains("getter: getter,", generated, StringComparison.Ordinal);
		Assert.Contains(guard, generated, StringComparison.Ordinal);
		Assert.Contains(assignment, generated, StringComparison.Ordinal);
		Assert.DoesNotContain("TypedBinding<", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void SelectedItemsBindsTwoWayWithoutConverting()
	{
		var generated = Generate("collectionView.SetBinding(SelectableItemsView.SelectedItemsProperty, static (Vm vm) => vm.Tags, BindingMode.TwoWay)");

		Assert.Contains($"new {Internals}TwoWayBindingSlim<global::Vm, global::System.Collections.Generic.IList<object>>(", generated, StringComparison.Ordinal);
		Assert.Contains("source.Tags = value;", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("TypedBinding<", generated, StringComparison.Ordinal);
	}

	[Theory]
	// The runtime converts a value of the property to a string or a value type, which a cast can't.
	[InlineData("target.SetBinding(Gauge.BoxedProperty, static (Vm vm) => vm.Name, BindingMode.TwoWay)")]
	[InlineData("collectionView.SetBinding(SelectableItemsView.SelectedItemProperty, static (Vm vm) => vm.Count)")]
	// The setter of the call takes only the getter's type.
	[InlineData("collectionView.SetBinding(SelectableItemsView.SelectedItemProperty, static (Vm vm) => vm.Selected, static (vm, value) => vm.Selected = value)")]
	[InlineData("target.SetBinding(Gauge.LevelProperty, static (Vm vm) => vm.Count, BindingMode.TwoWay)")]
	[InlineData("target.SetBinding(Gauge.LevelProperty, static (Vm vm) => vm.Count, mode)")]
	// A mode that isn't a constant, or the default mode of a property that nothing declares: the TypedBinding resolves it.
	[InlineData("label.SetBinding(Label.TextProperty, static (Vm vm) => vm.Name, mode)")]
	// The getter could throw for a null object of the path, which the path that a TypedBinding reads doesn't.
	[InlineData("#pragma warning disable CS8602\nlabel.SetBinding(Label.TextProperty, static (Vm vm) => vm.MaybeChild.Name, BindingMode.OneWay)")]
	[InlineData("#pragma warning disable CS8602\nlabel.SetBinding(Label.TextProperty, static (Vm vm) => (vm.Custom2 as Child).Name, BindingMode.OneWay)")]
	// A nongeneric field whose type nothing declares.
	[InlineData("target.SetBinding(Gauge.OpaqueProperty, static (Vm vm) => vm.Count, BindingMode.OneWay)")]
	// The arguments that only a TypedBinding supports, and a value that is null only at run time.
	// A parameter is only passed to a converter, and the runtime formats the value that the converter returns.
	[InlineData("label.SetBinding(Label.TextProperty, static (Vm vm) => vm.Name, converterParameter: 1)")]
	[InlineData("label.SetBinding(Label.TextProperty, static (Vm vm) => vm.Count, converter: label.BindingContext as IValueConverter, stringFormat: \"{0}\")")]
	[InlineData("label.SetBinding(Label.TextProperty, static (Vm vm) => vm.Name, stringFormat: label.StyleId)")]
	[InlineData("label.SetBinding(Label.TextProperty, static (Vm vm) => vm.Name, fallbackValue: \"none\")")]
	// A TwoWay binding would write the formatted value back, the runtime converts the formatted string to a property of
	// another type, and it catches the FormatException of an invalid format and shows the unformatted value.
	[InlineData("label.SetBinding(Label.TextProperty, static (Vm vm) => vm.Name, BindingMode.TwoWay, stringFormat: \"{0}\")")]
	[InlineData("target.SetBinding(Gauge.LevelProperty, static (Vm vm) => vm.Count, stringFormat: \"{0}\")")]
	[InlineData("label.SetBinding(Label.TextProperty, static (Vm vm) => vm.Count, stringFormat: \"{0:Q}\")")]
	public void OtherCallsCreateATypedBinding(string call)
	{
		var generated = Generate(call);

		Assert.DoesNotContain("BindingSlim", generated, StringComparison.Ordinal);
		Assert.Contains("new global::Microsoft.Maui.Controls.Internals.TypedBinding<", generated, StringComparison.Ordinal);
	}

	// A converter is applied between the getter, which reads the value unboxed, and the property, as a TypedBinding applies it.
	[Theory]
	[InlineData("label.SetBinding(Label.TextProperty, static (Vm vm) => vm.Count, converter: label.BindingContext as IValueConverter)", "OneWay", "global::Vm, int, string?", true, false)]
	[InlineData("label.SetBinding(Label.TextProperty, static (Vm vm) => vm.Count, BindingMode.OneTime, label.BindingContext as IValueConverter, 5)", "OneTime", "global::Vm, int, string?", true, false)]
	[InlineData("target.SetBinding(Gauge.LevelProperty, static (Vm vm) => vm.Name, BindingMode.TwoWay, converter: label.BindingContext as IValueConverter)", "TwoWay", "global::Vm, string, double", true, true)]
	[InlineData("target.SetBinding(Gauge.LevelProperty, static (Vm vm) => vm.Name, BindingMode.OneWayToSource, converter: label.BindingContext as IValueConverter, stringFormat: \"{0}\")", "OneWayToSource", "global::Vm, string, double", false, true)]
	public void ConverterIsAppliedByAConverterBinding(string call, string mode, string typeArguments, bool reads, bool writes)
	{
		var generated = Generate(call);

		Assert.Contains($"new {Internals}ConverterBindingSlim<{typeArguments}>(", generated, StringComparison.Ordinal);
		Assert.Contains($"mode: global::Microsoft.Maui.Controls.BindingMode.{mode},", generated, StringComparison.Ordinal);
		Assert.Contains("converter: converter,", generated, StringComparison.Ordinal);
		Assert.Contains("converterParameter: converterParameter,", generated, StringComparison.Ordinal);
		Assert.Equal(reads, generated.Contains("getter: getter", StringComparison.Ordinal));
		Assert.Equal(writes, generated.Contains("source.Name = value;", StringComparison.Ordinal));
		Assert.DoesNotContain("TypedBinding<", generated, StringComparison.Ordinal);
	}

	// The getter formats the value as string.Format would, without boxing it.
	[Theory]
	[InlineData("label.SetBinding(Label.TextProperty, static (Vm vm) => vm.Count, stringFormat: \"{0:N2} items\")", "OneWayBindingSlim<global::Vm, string>", "$\"{(getter(source)):N2} items\"")]
	[InlineData("label.SetBinding(Label.TextProperty, static (Vm vm) => vm.Name, BindingMode.OneTime, stringFormat: \"[{0,-5}]\")", "OneTimeBindingSlim<global::Vm, string>", "$\"[{(getter(source)),-5}]\"")]
	[InlineData("button.SetBinding(Button.CommandParameterProperty, static (Vm vm) => vm.Child, stringFormat: \"{{{0}}}\")", "OneWayBindingSlim<global::Vm, object>", "$\"{{{(getter(source))}}}\"")]
	public void StringFormatIsCompiledIntoTheGetter(string call, string type, string formatted)
	{
		var generated = Generate(call);

		Assert.Contains($"new {Internals}{type}(", generated, StringComparison.Ordinal);
		Assert.Contains($"getter: source => {formatted}", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("TypedBinding<", generated, StringComparison.Ordinal);
	}

	// A binding that only updates its source doesn't format.
	[Fact]
	public void OneWayToSourceIgnoresTheStringFormat()
	{
		var generated = Generate("label.SetBinding(Label.TextProperty, static (Vm vm) => vm.Name, BindingMode.OneWayToSource, stringFormat: \"{0:N2}\")");

		Assert.Contains($"new {Internals}OneWayToSourceBindingSlim<global::Vm, string>(", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("N2", generated, StringComparison.Ordinal);
	}

	// The formatted value is the one that the runtime formats for a Binding: with the current culture, and null as empty.
	[Fact]
	public void StringFormatFormatsAsTheRuntimeDoes()
	{
		var values = MethodCallTests.RunScenario("""
			using System.ComponentModel;
			using System.Globalization;
			using Microsoft.Maui.Controls;

			public sealed class Vm : INotifyPropertyChanged
			{
				double _level = 1234.5;
				public event PropertyChangedEventHandler? PropertyChanged;
				public double Level { get => _level; set { _level = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Level))); } }
				public string? Name { get; set; }
			}

			public static class Scenario
			{
				public static string?[] Run()
				{
					var culture = CultureInfo.CurrentCulture;
					CultureInfo.CurrentCulture = new CultureInfo("de-DE");
					try
					{
						var vm = new Vm();
						var label = new Label { BindingContext = vm };
						label.SetBinding(Label.TextProperty, static (Vm vm) => vm.Level, stringFormat: "{0,10:N2} m");
						var reference = new Label { BindingContext = vm };
						reference.SetBinding(Label.TextProperty, new Binding("Level", stringFormat: "{0,10:N2} m"));
						var name = new Label { BindingContext = vm };
						name.SetBinding(Label.TextProperty, static (Vm vm) => vm.Name, stringFormat: "[{0}]");
						var first = label.Text;
						var firstReference = reference.Text;
						vm.Level = 2;
						return [first, firstReference, label.Text, reference.Text, name.Text];
					}
					finally
					{
						CultureInfo.CurrentCulture = culture;
					}
				}
			}
			""", generated => Assert.Contains("OneWayBindingSlim<global::Vm, string>(", generated, StringComparison.Ordinal));

		Assert.Equal(["  1.234,50 m", "  1.234,50 m", "      2,00 m", "      2,00 m", "[]"], values);
	}

	[Fact]
	public void WrappedGetterConvertsEveryValue()
	{
		var values = MethodCallTests.RunScenario("""
			using System.ComponentModel;
			using Microsoft.Maui.Controls;

			public sealed class Counter : INotifyPropertyChanged
			{
				int _count = 1;
				public event PropertyChangedEventHandler? PropertyChanged;
				public int Count { get => _count; set { _count = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Count))); } }
			}

			public static class Scenario
			{
				public static string?[] Run()
				{
					var counter = new Counter();
					var label = new Label { BindingContext = counter };
					label.SetBinding(VisualElement.RotationProperty, static (Counter c) => c.Count, BindingMode.OneWay);
					var first = label.Rotation;
					counter.Count = 2;
					return [first.ToString(), label.Rotation.ToString()];
				}
			}
			""", generated => Assert.Contains("OneWayBindingSlim<global::Counter, double>(", generated, StringComparison.Ordinal));

		Assert.Equal(["1", "2"], values);
	}

	[Fact]
	public void SelectedItemRoundTrips()
	{
		var values = MethodCallTests.RunScenario("""
			using System.ComponentModel;
			using Microsoft.Maui.Controls;

			public sealed class Item
			{
				public string Name { get; set; } = "";
			}

			public sealed class Vm : INotifyPropertyChanged
			{
				Item? _selected;
				public event PropertyChangedEventHandler? PropertyChanged;
				public Item? Selected { get => _selected; set { _selected = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Selected))); } }
			}

			public static class Scenario
			{
				public static string?[] Run()
				{
					var vm = new Vm { Selected = new Item { Name = "a" } };
					var collectionView = new CollectionView { BindingContext = vm };
					collectionView.SetBinding(SelectableItemsView.SelectedItemProperty, static (Vm vm) => vm.Selected);
					var values = new string?[5];
					values[0] = (collectionView.SelectedItem as Item)?.Name;
					vm.Selected = new Item { Name = "b" };
					values[1] = (collectionView.SelectedItem as Item)?.Name;
					collectionView.SelectedItem = new Item { Name = "c" };
					values[2] = vm.Selected?.Name;
					// A value of another type isn't written back.
					collectionView.SelectedItem = "d";
					values[3] = vm.Selected?.Name;
					collectionView.SelectedItem = null;
					values[4] = vm.Selected?.Name ?? "null";
					return values;
				}
			}
			""", generated => Assert.Contains("TwoWayBindingSlim<global::Vm, object?>(", generated, StringComparison.Ordinal));

		Assert.Equal(["a", "b", "c", "c", "null"], values);
	}

	[Theory]
	[InlineData("TwoWay", "a|b|c|d|e|w")]
	[InlineData("OneWay", "a|b|c|d|e|e")]
	[InlineData("OneTime", "a|a|a|a|e|e")]
	[InlineData("OneWayToSource", "a|a|a|a|a|w")]
	public void ObservesTheWholePathAndWritesBack(string mode, string expected)
	{
		var values = MethodCallTests.RunScenario($$"""
			using System.ComponentModel;
			using Microsoft.Maui.Controls;

			public abstract class Observable : INotifyPropertyChanged
			{
				public event PropertyChangedEventHandler? PropertyChanged;
				protected void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
			}
			public sealed class Root : Observable { Mid _mid = new(); public Mid Mid { get => _mid; set { _mid = value; Raise(nameof(Mid)); } } }
			public sealed class Mid : Observable { Leaf _leaf = new(); public Leaf Leaf { get => _leaf; set { _leaf = value; Raise(nameof(Leaf)); } } }
			public sealed class Leaf : Observable { string _text = "a"; public string Text { get => _text; set { _text = value; Raise(nameof(Text)); } } }

			public static class Scenario
			{
				public static string?[] Run()
				{
					var root = new Root();
					var label = new Label { BindingContext = root, Text = "a" };
					label.SetBinding(Label.TextProperty, static (Root r) => r.Mid?.Leaf?.Text, BindingMode.{{mode}});
					var values = new string?[6];
					values[0] = label.Text;
					root.Mid.Leaf.Text = "b";
					values[1] = label.Text;
					root.Mid.Leaf = new Leaf { Text = "c" };
					values[2] = label.Text;
					root.Mid = new Mid { Leaf = new Leaf { Text = "d" } };
					values[3] = label.Text;
					label.BindingContext = new Root { Mid = new Mid { Leaf = new Leaf { Text = "e" } } };
					values[4] = label.Text;
					label.Text = "w";
					values[5] = ((Root)label.BindingContext).Mid.Leaf.Text;
					return values;
				}
			}
			""", generated => Assert.Contains($"{mode}BindingSlim<global::Root, string?>(", generated, StringComparison.Ordinal));

		Assert.Equal(expected.Split('|'), values);
	}
}
