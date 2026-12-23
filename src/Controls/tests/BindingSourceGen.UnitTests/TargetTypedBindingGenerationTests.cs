using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Maui.Controls.Internals;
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
			public NameList Names { get; } = new() { null };
			public System.Action<object> Callback { get; } = static _ => { };
		}

		public sealed class NameList : System.Collections.Generic.List<string?> { }

		public sealed class GenericTarget<T> where T : class
		{
			public static readonly BindableProperty CallbackProperty =
				BindableProperty.Create("Callback", typeof(System.Action<T>), typeof(GenericTarget<T>));
		}

		public sealed class Gauge : View
		{
			public static readonly BindableProperty NamesProperty =
				BindableProperty.Create("Names", typeof(System.Collections.Generic.IEnumerable<string>), typeof(Gauge));
			public static readonly BindableProperty LevelProperty = BindableProperty.Create(nameof(Level), typeof(double), typeof(Gauge), 0d);
			public static readonly BindableProperty TypedLevelProperty = BindableProperty<double>.Create(nameof(TypedLevel), typeof(Gauge), 0d);
			public static readonly BindableProperty ValueProperty = BindableProperty.Create(nameof(Value), typeof(double), typeof(Gauge), 0d, BindingMode.TwoWay);
			static readonly BindablePropertyKey MaximumPropertyKey = BindableProperty.CreateReadOnly(nameof(Maximum), typeof(double), typeof(Gauge), 0d, BindingMode.OneWay);
			public static readonly BindableProperty MaximumProperty = MaximumPropertyKey.BindableProperty;
			public static BindableProperty MutableProperty = BindableProperty.Create("Mutable", typeof(double), typeof(Gauge), 0d);
			public double Level { get => (double)GetValue(LevelProperty); set => SetValue(LevelProperty, value); }
			public double TypedLevel { get => (double)GetValue(TypedLevelProperty); set => SetValue(TypedLevelProperty, value); }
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

	static string Generate(string call, MetadataReference? reference = null)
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
		if (reference is not null)
			compilation = compilation.AddReferences(reference);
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
		var generated = Generate($"target.SetBinding({property}, static (Vm vm) => vm.Count, BindingMode.OneWay, converter: null)");

		Assert.Contains(TypedBindingOfDouble, generated, StringComparison.Ordinal);
		Assert.Contains("getter: source => ((double)getter(source), true),", generated, StringComparison.Ordinal);
		Assert.Contains("if (bindableProperty.ReturnType == typeof(double) &&", generated, StringComparison.Ordinal);
		Assert.Contains(TypedBindingOfInt, generated, StringComparison.Ordinal);
	}

	[Theory]
	// BindableProperty<double>.Create in this compilation
	[InlineData("Gauge.TypedLevelProperty")]
	// [BindableProperty<double>] in a referenced assembly
	[InlineData("VisualElement.RotationProperty")]
	public void PropertyThatStoresTheTypeUnboxedCreatesOnlyASlimBinding(string property)
	{
		var generated = Generate($"target.SetBinding({property}, static (Vm vm) => vm.Size, BindingMode.OneWay)");

		Assert.Contains("new global::Microsoft.Maui.Controls.Internals.OneWayBindingSlim<global::Vm, double>(", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("bindableProperty.ReturnType", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("TypedBinding<", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void NongenericPropertyIsNotBoundWithASlimBinding()
	{
		// BindableProperty.Create(..., typeof(double), ...) stores its values boxed, which a slim binding rejects.
		var generated = Generate("target.SetBinding(Gauge.LevelProperty, static (Vm vm) => vm.Size, BindingMode.OneWay)");

		Assert.DoesNotContain("BindingSlim<", generated, StringComparison.Ordinal);
		Assert.Contains(TypedBindingOfDouble, generated, StringComparison.Ordinal);
	}

	[Fact]
	public void InferredTypeIsNotConvertedToWithoutACheck()
	{
		var generated = Generate("target.SetBinding(Gauge.LevelProperty, static (Vm vm) => vm.Count, BindingMode.OneWay)");

		// An int converted to a wrongly inferred type couldn't be converted to the actual one.
		Assert.DoesNotContain("BindingSlim<", generated, StringComparison.Ordinal);
		Assert.Contains("bindableProperty.ReturnType == typeof(double)", generated, StringComparison.Ordinal);
		Assert.Contains(TypedBindingOfInt, generated, StringComparison.Ordinal);
	}

	[Fact]
	public void PropertyOfAReferencedAssemblyIsGuessedFromItsAccessor()
	{
		var library = SourceGenHelpers.CreateCompilation("""
			using Microsoft.Maui.Controls;

			public sealed class Dial : BindableObject
			{
				public static readonly BindableProperty LevelProperty = BindableProperty.Create(nameof(Level), typeof(double), typeof(Dial), 0d);
				public double Level => (double)GetValue(LevelProperty);
			}
			""").WithAssemblyName("DialFixture").WithOptions(
				new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

		var generated = Generate("target.SetBinding(Dial.LevelProperty, static (Vm vm) => vm.Count, BindingMode.OneWay, converter: null)",
			MetadataReference.CreateFromImage(Emit(library)));

		// The guess is checked at runtime, and the call falls back to the binding of the type of the getter. A guess can't
		// tell whether the property stores its values unboxed, so it doesn't create a slim binding.
		Assert.DoesNotContain("BindingSlim<", generated, StringComparison.Ordinal);
		Assert.Contains("if (bindableProperty.ReturnType == typeof(double) &&", generated, StringComparison.Ordinal);
		Assert.Contains(TypedBindingOfDouble, generated, StringComparison.Ordinal);
		Assert.Contains("getter: source => ((double)getter(source), true),", generated, StringComparison.Ordinal);
		Assert.Contains(TypedBindingOfInt, generated, StringComparison.Ordinal);
	}

	// The attribute declares the default mode of a property of a referenced assembly, whose initializer the generator can't
	// read, so a binding without a mode is created for the realized mode instead of resolving it at runtime.
	[Theory]
	[InlineData("[BindableProperty<double>(DefaultBindingMode = BindingMode.TwoWay)]", "TwoWayBindingSlim<global::Vm, double>(", "BindingMode.TwoWay")]
	[InlineData("[BindableProperty<double>]", "OneWayBindingSlim<global::Vm, double>(", "BindingMode.OneWay")]
	public void AttributeDeclaresTheDefaultModeOfAReferencedProperty(string attribute, string expected, string mode)
	{
		var library = SourceGenHelpers.CreateCompilation($$"""
			using Microsoft.Maui.Controls;

			public sealed class Knob : BindableObject
			{
				{{attribute}}
				public static readonly BindableProperty AngleProperty = BindableProperty<double>.Create(nameof(Angle), typeof(Knob), 0d, {{mode}});
				public double Angle { get => (double)GetValue(AngleProperty); set => SetValue(AngleProperty, value); }
			}
			""").WithAssemblyName("KnobFixture").WithOptions(
				new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

		var generated = Generate("new Knob().SetBinding(Knob.AngleProperty, static (Vm vm) => vm.Size)",
			MetadataReference.CreateFromImage(Emit(library)));

		Assert.Contains(expected, generated, StringComparison.Ordinal);
		Assert.DoesNotContain(".Create(", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void ReferencedGenericAccessorPreservesNullableTypeArguments()
	{
		var library = SourceGenHelpers.CreateCompilation("""
			using System.Collections.Generic;
			using Microsoft.Maui.Controls;

			public sealed class NamesTarget : BindableObject
			{
				public static readonly BindableProperty NamesProperty =
					BindableProperty.Create(nameof(Names), typeof(IEnumerable<string>), typeof(NamesTarget));
				public IEnumerable<string?>? Names => (IEnumerable<string?>?)GetValue(NamesProperty);
			}
			""").WithAssemblyName("NamesTargetFixture").WithOptions(
				new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

		var generated = Generate("target.SetBinding(NamesTarget.NamesProperty, static (Vm vm) => vm.Names, BindingMode.OneWay, converter: null)",
			MetadataReference.CreateFromImage(Emit(library)));

		Assert.Contains("TypedBinding<global::Vm, global::System.Collections.Generic.IEnumerable<string?>?>", generated, StringComparison.Ordinal);
		Assert.Contains("typeof(global::System.Collections.Generic.IEnumerable<string>)", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void InferredTypeDoesNotIntroduceNullableElementMismatch()
	{
		var generated = Generate("target.SetBinding(Gauge.NamesProperty, static (Vm vm) => vm.Names, BindingMode.OneWay)");

		Assert.Contains("TypedBinding<global::Vm, global::NameList>", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("targetTypedBinding", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void GenericInitializerDoesNotEmitOutOfScopeTypeParameters()
	{
		var generated = Generate("target.SetBinding(GenericTarget<string>.CallbackProperty, static (Vm vm) => vm.Callback, BindingMode.OneWay)");

		Assert.Contains("TypedBinding<global::Vm, global::System.Action<object>>", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("targetTypedBinding", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void MismatchedAccessorTypeUsesTheRuntimeBinding()
	{
		var library = ((CSharpCompilation)SourceGenHelpers.CreateCompilation("""
			using Microsoft.Maui.Controls;

			public sealed class MismatchedTarget : BindableObject
			{
				public static readonly BindableProperty TextProperty =
					BindableProperty.Create(nameof(Text), typeof(object), typeof(MismatchedTarget));
				public string? Text => GetValue(TextProperty) as string;
			}
			""")).WithAssemblyName("MismatchedTargetFixture").WithOptions(
				new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
		var libraryImage = Emit(library);
		var client = SourceGenHelpers.CreateCompilation("""
			using Microsoft.Maui.Controls;

			public static class Program
			{
				public static void Main() { }

				public static BindableObject Bind()
				{
					var target = new MismatchedTarget { BindingContext = new Vm() };
					target.SetBinding(MismatchedTarget.TextProperty, static (Vm vm) => vm.Count, BindingMode.OneWay);
					return target;
				}
			}

			public sealed class Vm
			{
				public int Count { get; } = 42;
			}
			""").AddReferences(MetadataReference.CreateFromImage(libraryImage))
				.WithAssemblyName("MismatchedTargetConsumer");
		var driver = SourceGenHelpers.CreateDriver([new BindingSourceGenerator().AsSourceGenerator()])
			.RunGeneratorsAndUpdateCompilation(client, out var generatedClient, out var diagnostics, TestContext.Current.CancellationToken);
		Assert.Empty(diagnostics);
		var loadContext = new AssemblyLoadContext("MismatchedTarget", isCollectible: true);
		try
		{
			var fixture = loadContext.LoadFromStream(new MemoryStream(libraryImage));
			var consumer = loadContext.LoadFromStream(new MemoryStream(Emit(generatedClient)));
			var property = Assert.IsType<BindableProperty>(fixture.GetType("MismatchedTarget")!.GetField("TextProperty")!.GetValue(null));
			var target = Assert.IsAssignableFrom<BindableObject>(consumer.GetType("Program")!.GetMethod("Bind")!.Invoke(null, null));
			Assert.Equal(42, Assert.IsType<int>(target.GetValue(property)));

			var context = typeof(BindableObject).GetMethod("GetContext", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(target, [property])!;
			var bindings = context.GetType().GetProperty("Bindings")!.GetValue(context)!;
			var bindingType = bindings.GetType().GetMethod("GetValue", Type.EmptyTypes)!.Invoke(bindings, null)!.GetType();
			Assert.Equal(typeof(TypedBinding<,>), bindingType.GetGenericTypeDefinition());
			Assert.Equal(typeof(int), bindingType.GenericTypeArguments[1]);
		}
		finally
		{
			loadContext.Unload();
		}

		Assert.Contains("if (bindableProperty.ReturnType == typeof(string) &&",
			driver.GetRunResult().GeneratedTrees.Single(tree => tree.FilePath.Contains("BindingSourceGen-", StringComparison.Ordinal)).ToString(),
			StringComparison.Ordinal);
	}

	static byte[] Emit(Compilation compilation)
	{
		using var stream = new MemoryStream();
		var result = compilation.Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
		Assert.True(result.Success, string.Join("\n", result.Diagnostics));
		return stream.ToArray();
	}

	[Theory]
	[InlineData("target.SetBinding(Gauge.LevelProperty, static (Vm vm) => vm.Count, BindingMode.TwoWay)")]
	[InlineData("target.SetBinding(Entry.TextProperty, static (Vm vm) => vm.Count, BindingMode.OneWayToSource)")]
	public void ExplicitWriteBackUsesTheRuntimeBinding(string call)
	{
		var generated = Generate(call);

		Assert.DoesNotContain("targetTypedBinding", generated, StringComparison.Ordinal);
		Assert.Contains(TypedBindingOfInt, generated, StringComparison.Ordinal);
		Assert.Contains("source.Count = value;", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void PrimitiveIsFormattedForAOneWayStringProperty()
	{
		var generated = Generate("target.SetBinding(Entry.TextProperty, static (Vm vm) => vm.Count, BindingMode.OneWay)");

		Assert.Contains("new global::Microsoft.Maui.Controls.Internals.TypedBinding<global::Vm, string?>(", generated, StringComparison.Ordinal);
		Assert.Contains("getter: source => (getter(source).ToString(), true),", generated, StringComparison.Ordinal);
		Assert.Contains("setter: null,", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void BindingThatCantConvertBackIsCreatedWhenItDoesntUpdateTheSource()
	{
		var generated = Generate("target.SetBinding(Label.TextProperty, static (Vm vm) => vm.Price)");

		// Label.TextProperty is a BindableProperty<string>, so the type of the property is known.
		Assert.Contains("if (global::Microsoft.Maui.Controls.Internals.TypedBindingBase.CanUseGeneratedConversion(bindableProperty) &&", generated, StringComparison.Ordinal);
		Assert.Contains("&& !ShouldUseSetter(mode, bindableProperty))", generated, StringComparison.Ordinal);
		Assert.Contains("setter: null,", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("targetTypedSetter", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void ColorIsConvertedToABrushAndNullStaysNull()
	{
		var generated = Generate("target.SetBinding(Border.StrokeProperty, static (Vm vm) => vm.Tint)");

		// The operator would turn null into the default brush, so the binding only converts a color with it.
		Assert.Contains("new global::Microsoft.Maui.Controls.Internals.OneWayBindingSlim<global::Vm, global::Microsoft.Maui.Controls.Brush?>(", generated, StringComparison.Ordinal);
		Assert.Contains(
			"getter: source => getter(source) is { } __value ? (global::Microsoft.Maui.Controls.Brush?)__value : default,",
			generated, StringComparison.Ordinal);
	}

	[Fact]
	public void StringIsReadIntoAnImageSourceAndNullStaysNull()
	{
		// ImageSourceConverter and the operator both read the string with ImageSource.FromFileOrUri; the runtime keeps null.
		var slim = Generate("target.SetBinding(Image.SourceProperty, static (Vm vm) => vm.Name)");
		Assert.Contains("new global::Microsoft.Maui.Controls.Internals.OneWayBindingSlim<global::Vm, global::Microsoft.Maui.Controls.ImageSource?>(", slim, StringComparison.Ordinal);
		Assert.Contains("getter: source => getter(source) is { } __value ? (global::Microsoft.Maui.Controls.ImageSource?)__value : default,", slim, StringComparison.Ordinal);

		// A mode that isn't a constant keeps a TypedBinding, of the type of the property when the runtime converts as it does.
		var typed = Generate("target.SetBinding(Image.SourceProperty, static (Vm vm) => vm.Name, (BindingMode)System.Environment.TickCount)");
		Assert.Contains("new global::Microsoft.Maui.Controls.Internals.TypedBinding<global::Vm, global::Microsoft.Maui.Controls.ImageSource?>(", typed, StringComparison.Ordinal);
		Assert.Contains("(getter(source) switch { string __value => (global::Microsoft.Maui.Controls.ImageSource)__value, _ => null })", typed, StringComparison.Ordinal);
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
	// An upcast from a nonsealed type cannot rule out a wrapper at runtime.
	[InlineData("target.SetBinding(Border.StrokeProperty, static (Vm vm) => vm.Fill)")]
	public void CallsThatNeedTheRuntimeKeepTheBindingOfTheTypeOfTheGetter(string call)
	{
		var generated = Generate(call);

		Assert.DoesNotContain("targetTypedBinding", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("bindableProperty.ReturnType", generated, StringComparison.Ordinal);
	}
}
