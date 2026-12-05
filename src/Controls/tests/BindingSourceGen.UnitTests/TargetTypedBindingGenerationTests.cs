using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Microsoft.Maui.Controls.BindingSourceGen.UnitTests;

// Whether an intercepted SetBinding call creates a TypedBinding of the type of the target property, depending on what the
// generator knows about that type.
public class TargetTypedBindingGenerationTests
{
	const string Declarations = """
		public sealed class Vm
		{
			public int Count { get; set; }
			public int? MaybeCount { get; set; }
			public double Size { get; set; }
			public string Name { get; set; } = "";
			public Microsoft.Maui.Graphics.Color? Tint { get; set; }
			public SolidColorBrush? Fill { get; set; }
			public decimal Price { get; set; }
		}

		public sealed class Gauge : View
		{
			public static readonly BindableProperty LevelProperty = BindableProperty.Create(nameof(Level), typeof(double), typeof(Gauge), 0d);
			public static readonly BindableProperty ValueProperty = BindableProperty.Create(nameof(Value), typeof(double), typeof(Gauge), 0d, BindingMode.TwoWay);
			static readonly BindablePropertyKey MaximumPropertyKey = BindableProperty.CreateReadOnly(nameof(Maximum), typeof(double), typeof(Gauge), 0d, BindingMode.OneWay);
			public static readonly BindableProperty MaximumProperty = MaximumPropertyKey.BindableProperty;
			public static BindableProperty MutableProperty = BindableProperty.Create("Mutable", typeof(double), typeof(Gauge), 0d);
			public double Level { get => (double)GetValue(LevelProperty); set => SetValue(LevelProperty, value); }
			public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
			public double Maximum => (double)GetValue(MaximumProperty);
		}

		public sealed class Conv : IValueConverter
		{
			public object? Convert(object? value, System.Type targetType, object? parameter, System.Globalization.CultureInfo culture) => value;
			public object? ConvertBack(object? value, System.Type targetType, object? parameter, System.Globalization.CultureInfo culture) => value;
		}
		""";

	const string TypedBindingOfDouble = "new global::Microsoft.Maui.Controls.Internals.TypedBinding<global::Vm, double>(";
	const string TypedBindingOfInt = "new global::Microsoft.Maui.Controls.Internals.TypedBinding<global::Vm, int>(";

	static string Generate(string call)
	{
		var compilation = SourceGenHelpers.CreateCompilation($$"""
			using Microsoft.Maui.Controls;

			public static class Program
			{
				public static void Main()
				{
					var target = new Gauge();
					var property = Gauge.LevelProperty;
					{{call}};
				}
			}

			{{Declarations}}
			""").AddReferences(
				MetadataReference.CreateFromFile(typeof(Microsoft.Maui.Graphics.Color).Assembly.Location),
				MetadataReference.CreateFromFile(typeof(Microsoft.Maui.Thickness).Assembly.Location));
		GeneratorDriver driver = CSharpGeneratorDriver.Create(
			[new BindingSourceGenerator().AsSourceGenerator()],
			parseOptions: (CSharpParseOptions)compilation.SyntaxTrees.First().Options);
		driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var updatedCompilation, out _, cancellationToken: TestContext.Current.CancellationToken);

		Assert.Empty(driver.GetRunResult().Diagnostics);
		Assert.Empty(updatedCompilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(d => d.Severity >= DiagnosticSeverity.Warning));
		return driver.GetRunResult().GeneratedTrees.Single(tree => tree.FilePath.Contains("BindingSourceGen-", StringComparison.Ordinal)).ToString();
	}

	[Theory]
	// BindableProperty.Create(..., typeof(double), ...) in this compilation
	[InlineData("Gauge.LevelProperty")]
	// XPropertyKey.BindableProperty of BindableProperty.CreateReadOnly(..., typeof(double), ...)
	[InlineData("Gauge.MaximumProperty")]
	public void PropertyCreatedInThisCompilationChecksTheInferredType(string property)
	{
		var generated = Generate($"target.SetBinding({property}, static (Vm vm) => vm.Count, BindingMode.OneWay)");

		Assert.Contains(TypedBindingOfDouble, generated, StringComparison.Ordinal);
		Assert.Contains("getter: source => ((double)getter(source), true),", generated, StringComparison.Ordinal);
		Assert.Contains("if (bindableProperty.ReturnType == typeof(double))", generated, StringComparison.Ordinal);
		Assert.Contains(TypedBindingOfInt, generated, StringComparison.Ordinal);
	}

	[Fact]
	public void PropertyOfAReferencedAssemblyIsGuessedFromItsAccessor()
	{
		var generated = Generate("target.SetBinding(VisualElement.RotationProperty, static (Vm vm) => vm.Count)");

		// The guess is checked at runtime, and the call falls back to the binding of the type of the getter.
		Assert.Contains("if (bindableProperty.ReturnType == typeof(double))", generated, StringComparison.Ordinal);
		Assert.Contains(TypedBindingOfDouble, generated, StringComparison.Ordinal);
		Assert.Contains("getter: source => ((double)getter(source), true),", generated, StringComparison.Ordinal);
		Assert.Contains(TypedBindingOfInt, generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("target.SetBinding(Gauge.ValueProperty, static (Vm vm) => vm.Count)")]
	[InlineData("target.SetBinding(Gauge.LevelProperty, static (Vm vm) => vm.Count, BindingMode.TwoWay)")]
	public void NumberOfTheTargetIsConvertedBackToTheSource(string call)
	{
		var generated = Generate(call);

		Assert.Contains(TypedBindingOfDouble, generated, StringComparison.Ordinal);
		Assert.Contains(TypedBindingOfInt, generated, StringComparison.Ordinal);
		Assert.Contains("setter: targetTypedSetter,", generated, StringComparison.Ordinal);
		Assert.Contains("value = global::System.Convert.ToInt32(targetValue);", generated, StringComparison.Ordinal);
		Assert.Contains("source.Count = value;", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void PrimitiveIsFormattedForAStringPropertyAndParsedBack()
	{
		var generated = Generate("target.SetBinding(Entry.TextProperty, static (Vm vm) => vm.Count)");

		Assert.Contains("new global::Microsoft.Maui.Controls.Internals.TypedBinding<global::Vm, string?>(", generated, StringComparison.Ordinal);
		Assert.Contains("getter: source => (getter(source).ToString(), true),", generated, StringComparison.Ordinal);
		Assert.Contains("value = global::System.Convert.ToInt32(targetValue, global::System.Globalization.CultureInfo.CurrentCulture);", generated, StringComparison.Ordinal);
		Assert.Contains("source.Count = value;", generated, StringComparison.Ordinal);
	}

	[Theory]
	// An upcast: the runtime converts any value of the target back with Convert.ChangeType.
	[InlineData("target.SetBinding(Border.StrokeProperty, static (Vm vm) => vm.Fill)", "global::Microsoft.Maui.Controls.Brush")]
	// The runtime parses text to a decimal with rules of its own.
	[InlineData("target.SetBinding(Label.TextProperty, static (Vm vm) => vm.Price)", "string")]
	public void BindingThatCantConvertBackIsCreatedWhenItDoesntUpdateTheSource(string call, string targetType)
	{
		var generated = Generate(call);

		Assert.Contains($"if (bindableProperty.ReturnType == typeof({targetType}) && !ShouldUseSetter(mode, bindableProperty))", generated, StringComparison.Ordinal);
		Assert.Contains("setter: null,", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("targetTypedSetter", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void ColorIsConvertedToABrushAndNullStaysNull()
	{
		var generated = Generate("target.SetBinding(Border.StrokeProperty, static (Vm vm) => vm.Tint)");

		Assert.Contains("new global::Microsoft.Maui.Controls.Internals.TypedBinding<global::Vm, global::Microsoft.Maui.Controls.Brush?>(", generated, StringComparison.Ordinal);
		Assert.Contains(
			"getter: source => ((getter(source) switch { global::Microsoft.Maui.Graphics.Color __value => (global::Microsoft.Maui.Controls.Brush)(global::Microsoft.Maui.Graphics.Color)__value, _ => null }), true),",
			generated, StringComparison.Ordinal);
	}

	[Theory]
	// The getter already has the type of the property.
	[InlineData("target.SetBinding(Gauge.LevelProperty, static (Vm vm) => vm.Size)")]
	// The value of the target can't be converted back to the source, which the binding updates.
	[InlineData("target.SetBinding(Border.StrokeProperty, static (Vm vm) => vm.Fill, BindingMode.TwoWay)")]
	// These see or replace the value of the source.
	[InlineData("target.SetBinding(Gauge.LevelProperty, static (Vm vm) => vm.Count, converter: new Conv())")]
	[InlineData("target.SetBinding(Gauge.LevelProperty, static (Vm vm) => vm.Count, fallbackValue: 1d)")]
	[InlineData("target.SetBinding(Label.TextProperty, static (Vm vm) => vm.Count, stringFormat: \"{0}\")")]
	// The property is only known at runtime.
	[InlineData("target.SetBinding(property, static (Vm vm) => vm.Count)")]
	// The field can be assigned another property at runtime.
	[InlineData("target.SetBinding(Gauge.MutableProperty, static (Vm vm) => vm.Count)")]
	// The runtime doesn't convert a nullable value to double.
	[InlineData("target.SetBinding(Gauge.LevelProperty, static (Vm vm) => vm.MaybeCount)")]
	// An implicit operator other than Color to Brush: a trimmed app uses type converters instead.
	[InlineData("target.SetBinding(View.MarginProperty, static (Vm vm) => vm.Size)")]
	public void CallsThatNeedTheRuntimeKeepTheBindingOfTheTypeOfTheGetter(string call)
	{
		var generated = Generate(call);

		Assert.DoesNotContain("targetTypedBinding", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("bindableProperty.ReturnType", generated, StringComparison.Ordinal);
	}
}
