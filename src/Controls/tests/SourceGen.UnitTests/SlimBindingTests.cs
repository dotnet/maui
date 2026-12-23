using System;
using System.Linq;
using Microsoft.Maui.Controls.Xaml.UnitTests.SourceGen;
using Xunit;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests;

// A {Binding} with nothing but a path and a mode, assigned to a BindableProperty<T>, becomes the slim binding of its
// realized mode. A binding whose realized mode the generator can't tell creates a TypedBinding.
public class SlimBindingTests : SourceGenXamlInitializeComponentTestBase
{
	const string Code = """
		using Microsoft.Maui.Controls;
		using Microsoft.Maui.Controls.Xaml;

		namespace TestApp;

		public sealed class Model
		{
			public bool Enabled { get; set; }
			public string Name { get; set; } = "";
			public string ReadOnlyName => Name;
			public int Count { get; set; }
			public Reading Reading { get; set; }
			public Model? Child { get; set; }
			public static Model Shared { get; } = new();
			public Item Item { get; set; } = new();
			public Microsoft.Maui.Graphics.Color Accent { get; set; }
			public System.Uri Link { get; set; }
		#nullable enable
			// Nullable, as in an app, while the type argument of the property's attribute, read from metadata, is oblivious.
			public System.Collections.Generic.IList<object> Tags { get; set; } = new System.Collections.Generic.List<object>();
		#nullable restore
			public string Format(string prefix) => prefix + Name;
			public void SetName(string value) => Name = value;
		}

		public sealed class Item
		{
		}

		public sealed class Doubler : IValueConverter
		{
			public static Doubler Instance { get; } = new();
			public object? Convert(object? value, System.Type targetType, object? parameter, System.Globalization.CultureInfo culture) => value;
			public object? ConvertBack(object? value, System.Type targetType, object? parameter, System.Globalization.CultureInfo culture) => value;
		}

		public sealed class Scaler : IValueConverter
		{
			public double Factor { get; set; }
			public object? Convert(object? value, System.Type targetType, object? parameter, System.Globalization.CultureInfo culture) => value;
			public object? ConvertBack(object? value, System.Type targetType, object? parameter, System.Globalization.CultureInfo culture) => value;
		}

		public readonly record struct Reading(int Value)
		{
			public static implicit operator double(Reading value) => value.Value;
		}

		public sealed class Gauge : View
		{
			public static readonly BindableProperty<double> LevelProperty = BindableProperty<double>.Create(nameof(Level), typeof(Gauge));
			[BindableProperty<double>]
			public static readonly BindableProperty DeclaredProperty = BindableProperty<double>.Create("Declared", typeof(Gauge));
			public static readonly BindableProperty<string> CaptionProperty = BindableProperty<string>.Create(nameof(Caption), typeof(Gauge), defaultBindingMode: BindingMode.TwoWay);
			public static readonly BindableProperty<string> OpaqueModeProperty = Opaque();
			static BindableProperty<string> Opaque() => BindableProperty<string>.Create(nameof(OpaqueMode), typeof(Gauge));
			public double Level => GetValue(LevelProperty);
			public string OpaqueMode => GetValue(OpaqueModeProperty);
			public string Caption => GetValue(CaptionProperty);
			public static readonly BindableProperty<ImageSource> IconProperty = BindableProperty<ImageSource>.Create(nameof(Icon), typeof(Gauge));
			public static readonly BindableProperty<string> UnitProperty = BindableProperty<string>.Create(nameof(Unit), typeof(Gauge));
			public ImageSource Icon => GetValue(IconProperty);
			public string Unit => GetValue(UnitProperty);
		}

		[XamlProcessing(XamlInflator.SourceGen)]
		public partial class Page : ContentPage
		{
			public Page() => InitializeComponent();
			public string Prefix => "> ";
		}
		""";

	const string Internals = "global::Microsoft.Maui.Controls.Internals.";

	static string Slim(string type) => $"new {Internals}{type}<global::TestApp.Model, ";

	[Theory]
	// The default mode of Label.TextProperty is OneWay.
	[InlineData("", "OneWayBindingSlim", true, true, false)]
	[InlineData(", Mode=OneWay", "OneWayBindingSlim", true, true, false)]
	[InlineData(", Mode=OneTime", "OneTimeBindingSlim", true, false, false)]
	[InlineData(", Mode=TwoWay", "TwoWayBindingSlim", true, true, true)]
	[InlineData(", Mode=OneWayToSource", "OneWayToSourceBindingSlim", false, false, true)]
	public void EmitsOnlyWhatTheModeNeeds(string mode, string type, bool reads, bool observes, bool writes)
	{
		var generated = Generate($"<Label Text=\"{{Binding Name{mode}}}\" />");

		Assert.Contains($"global::Microsoft.Maui.Controls.Label.TextProperty, {Slim(type)}string>(", generated, StringComparison.Ordinal);
		Assert.DoesNotContain(".Create(", generated, StringComparison.Ordinal);
		Assert.Equal(reads, generated.Contains("getter: static source => source.Name", StringComparison.Ordinal));
		Assert.Equal(observes, generated.Contains("listeners.Listen(source, \"Name\");", StringComparison.Ordinal));
		Assert.Equal(observes, generated.Contains("listenerCount:", StringComparison.Ordinal));
		Assert.Equal(writes, generated.Contains("source.Name = value", StringComparison.Ordinal));
		Assert.Equal(writes, generated.Contains("setter:", StringComparison.Ordinal));
	}

	[Fact]
	public void DefaultModeOfThePropertyDecidesWhetherTheSourceIsWritten()
	{
		var generated = Generate("<local:Gauge Caption=\"{Binding Name}\" />");

		Assert.Contains($"{Slim("TwoWayBindingSlim")}string>(", generated, StringComparison.Ordinal);
		Assert.Contains("source.Name = value", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("Count")]
	[InlineData("Reading")]
	public void ImplicitConversionToThePropertyTypeIsCompiled(string path)
	{
		var generated = Generate($"<local:Gauge Level=\"{{Binding {path}}}\" />");

		Assert.Contains($"{Slim("OneWayBindingSlim")}double>(", generated, StringComparison.Ordinal);
		Assert.Contains($"getter: static source => source.{path},", generated, StringComparison.Ordinal);
	}

	// The runtime converts these with the property's type converter or the operator, and keeps null: the getter converts
	// as the runtime would.
	[Theory]
	[InlineData("<Image Source=\"{Binding Name}\" />", "global::Microsoft.Maui.Controls.Image.SourceProperty", "global::Microsoft.Maui.Controls.ImageSource?",
		"(source.Name switch { string __value => (global::Microsoft.Maui.Controls.ImageSource)__value, _ => null })")]
	[InlineData("<Label Background=\"{Binding Accent}\" />", "global::Microsoft.Maui.Controls.VisualElement.BackgroundProperty", "global::Microsoft.Maui.Controls.Brush?",
		"(source.Accent switch { global::Microsoft.Maui.Graphics.Color __value => (global::Microsoft.Maui.Controls.Brush)(global::Microsoft.Maui.Graphics.Color)__value, _ => null })")]
	[InlineData("<Label Text=\"{Binding Count}\" />", "global::Microsoft.Maui.Controls.Label.TextProperty", "string?", "((int)(source.Count)).ToString()")]
	public void RuntimeConversionIsCompiledIntoTheGetter(string control, string property, string type, string getter)
	{
		var generated = Generate(control);

		Assert.Contains($"{property}, {Slim("OneWayBindingSlim")}{type}>(", generated, StringComparison.Ordinal);
		Assert.Contains($"getter: static source => {getter},", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void NestedPathObservesEveryObject()
	{
		var generated = Generate("<Label Text=\"{Binding Child.Name}\" />");

		Assert.Contains($"{Slim("OneWayBindingSlim")}string?>(", generated, StringComparison.Ordinal);
		Assert.Contains("listenerCount: 2,", generated, StringComparison.Ordinal);
		Assert.Contains("listeners.Listen(source, \"Child\");", generated, StringComparison.Ordinal);
	}

	// The object properties of Controls, such as CommandParameter, declare their value type. A value type is boxed, as a
	// TypedBinding would box it.
	[Theory]
	[InlineData("<Button CommandParameter=\"{Binding Child}\" />", "getter: static source => source.Child,")]
	[InlineData("<Button CommandParameter=\"{Binding Count}\" />", "getter: static source => source.Count,")]
	[InlineData("<CollectionView SelectionChangedCommandParameter=\"{Binding Item}\" />", "getter: static source => source.Item,")]
	public void ObjectPropertyOfControlsCreatesASlimBinding(string control, string getter)
	{
		var generated = Generate(control);

		Assert.Contains($"{Slim("OneWayBindingSlim")}object?>(", generated, StringComparison.Ordinal);
		Assert.Contains(getter, generated, StringComparison.Ordinal);
		Assert.DoesNotContain("CreateTypedBindingFrom_", generated, StringComparison.Ordinal);
	}

	// The default mode of SelectedItem is TwoWay: the setter writes back only an instance of the source property's type, or
	// null, as a TypedBinding does.
	[Theory]
	[InlineData("<CollectionView SelectedItem=\"{Binding Child}\" />", "TwoWayBindingSlim", "global::TestApp.Model", "source.Child = (global::TestApp.Model?)value;")]
	[InlineData("<Picker SelectedItem=\"{Binding Item}\" />", "TwoWayBindingSlim", "global::TestApp.Item", "source.Item = (global::TestApp.Item)value!;")]
	[InlineData("<ListView SelectedItem=\"{Binding Item}\" />", "OneWayToSourceBindingSlim", "global::TestApp.Item", "source.Item = (global::TestApp.Item)value!;")]
	public void SelectedItemWritesBackAnInstanceOfTheSourceType(string control, string slim, string type, string assignment)
	{
		var generated = Generate(control);

		Assert.Contains($"{Slim(slim)}object?>(", generated, StringComparison.Ordinal);
		Assert.Contains($"if (value is not (null or {type}))", generated, StringComparison.Ordinal);
		Assert.Contains(assignment, generated, StringComparison.Ordinal);
		Assert.DoesNotContain("CreateTypedBindingFrom_", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void SelectedItemsBindsTwoWayWithoutConverting()
	{
		var generated = Generate("<CollectionView SelectedItems=\"{Binding Tags, Mode=TwoWay}\" />");

		Assert.Contains($"{Slim("TwoWayBindingSlim")}global::System.Collections.Generic.IList<object>>(", generated, StringComparison.Ordinal);
		Assert.Contains("source.Tags = value;", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("CreateTypedBindingFrom_", generated, StringComparison.Ordinal);
	}

	// "." binds the source itself, which no change of the source replaces.
	[Fact]
	public void SelfPathReadsTheSource()
	{
		var generated = Generate("<Button CommandParameter=\"{Binding .}\" />");

		Assert.Contains($"{Slim("OneWayBindingSlim")}object?>(", generated, StringComparison.Ordinal);
		Assert.Contains("getter: static source => source,", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("CreateTypedBindingFrom_", generated, StringComparison.Ordinal);
	}

	[Theory]
	// The runtime converts a value of the property to a string or a value type, which a cast can't.
	[InlineData("<CollectionView SelectedItem=\"{Binding Count}\" />")]
	[InlineData("<CollectionView SelectedItem=\"{Binding Name}\" />")]
	// A value converted to an inferred type couldn't be converted to the actual one.
	[InlineData("<Slider Value=\"{Binding Count}\" />")]
	[InlineData("<Label Text=\"{Binding Name, FallbackValue=None}\" />")]
	// The runtime formats the value that the converter returns, and a parameter is only passed to a converter.
	[InlineData("<Label Text=\"{Binding Count, Converter={x:Static local:Doubler.Instance}, StringFormat='{0}'}\" />")]
	[InlineData("<Label Text=\"{Binding Count, ConverterParameter=1}\" />")]
	[InlineData("<Label Text=\"{Binding Count, Converter={x:Static local:Doubler.Instance}, ConverterCulture=de-DE}\" />")]
	[InlineData("<Label Text=\"{Binding Name, StringFormat='{0}', TargetNullValue=None}\" />")]
	// A TwoWay binding would write the formatted value back, and a property of another type converts the formatted string.
	[InlineData("<Entry Text=\"{Binding Name, StringFormat='{0}'}\" />")]
	[InlineData("<local:Gauge Level=\"{Binding Count, StringFormat='{0}'}\" />")]
	// The runtime catches the FormatException of these formats, and shows the unformatted value.
	[InlineData("<Label Text=\"{Binding Count, StringFormat='{0:Q}'}\" />")]
	[InlineData("<Label Text=\"{Binding Count, StringFormat='{0} {1}'}\" />")]
	[InlineData("<Label Text=\"{Binding Count, StringFormat='{0'}\" />")]
	[InlineData("<Label Text=\"{Binding Tags, StringFormat='{0:N2}'}\" />")]
	[InlineData("<Label Text=\"{Binding ReadOnlyName, Mode=TwoWay}\" />")]
	[InlineData("<local:Gauge Level=\"{Binding Count, Mode=TwoWay}\" />")]
	// The type converter of ImageSource reads a Uri as a string, which the operator doesn't.
	[InlineData("<Image Source=\"{Binding Link}\" />")]
	// A TwoWay binding would convert the value of the property back.
	[InlineData("<Image Source=\"{Binding Name, Mode=TwoWay}\" />")]
	// A strict property of another assembly takes values of its type only, so the runtime doesn't convert to it.
	[InlineData("<local:Gauge Icon=\"{Binding Name}\" />")]
	[InlineData("<local:Gauge Unit=\"{Binding Count}\" />")]
	[InlineData("<local:Gauge><local:Gauge.Style><Style TargetType=\"local:Gauge\"><Setter Property=\"Unit\" Value=\"{Binding Count}\" /></Style></local:Gauge.Style></local:Gauge>")]
	// The initializer of OpaqueModeProperty doesn't tell its default mode, which the TypedBinding resolves.
	[InlineData("<local:Gauge OpaqueMode=\"{Binding Name}\" />")]
	public void OtherBindingsCreateATypedBinding(string control)
	{
		// The TypedBinding reports a path that a TwoWay binding can't write to.
		var generated = Generate(control, allowWarnings: true);

		Assert.DoesNotContain("BindingSlim<", generated, StringComparison.Ordinal);
		Assert.Contains("CreateTypedBindingFrom_", generated, StringComparison.Ordinal);
	}

	// The getter formats the value as string.Format would, with the current culture: an interpolated string boxes no value.
	[Theory]
		[InlineData("<Label Text=\"{Binding Count, StringFormat='{0:N2} items'}\" />", "string", "$\"{source.Count:N2} items\"")]
	[InlineData("<Label Text=\"{Binding Count, StringFormat='{0,-5:X}'}\" />", "string", "$\"{source.Count,-5:X}\"")]
	[InlineData("<Label Text=\"{Binding Name, StringFormat='{{{0}}}&quot;'}\" />", "string", "$\"{{{source.Name}}}\\\"\"")]
	[InlineData("<Label Text=\"{Binding Child.Count, StringFormat='Count: {0}'}\" />", "string", "$\"Count: {(source.Child?.Count ?? default)}\"")]
	[InlineData("<Label Text=\"{Binding Item, StringFormat='{0:N2}', Mode=OneTime}\" />", "string", "$\"{source.Item:N2}\"")]
	[InlineData("<Button CommandParameter=\"{Binding Name, StringFormat='Hello {0}'}\" />", "object", "$\"Hello {source.Name}\"")]
	// A format that starts with a placeholder escapes it with "{}".
	[InlineData("<Label Text=\"{Binding Name, StringFormat='{}{0} Color'}\" />", "string", "$\"{source.Name} Color\"")]
	public void StringFormatIsCompiledIntoTheGetter(string control, string type, string getter)
	{
		var generated = Generate(control);

		Assert.Contains($"{Slim(control.Contains("OneTime", StringComparison.Ordinal) ? "OneTimeBindingSlim" : "OneWayBindingSlim")}{type}>(", generated, StringComparison.Ordinal);
		Assert.Contains($"getter: static source => {getter}", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("CreateTypedBindingFrom_", generated, StringComparison.Ordinal);
	}

	// A converter is applied between the getter, which reads the value unboxed, and the property, as a TypedBinding applies it.
	[Theory]
	[InlineData("<Label Text=\"{Binding Count, Converter={StaticResource doubler}, ConverterParameter=5}\" />", "OneWay", "int, string?", "\"5\"")]
	[InlineData("<Label Text=\"{Binding Count, Converter={StaticResource doubler}, Mode=OneTime}\" />", "OneTime", "int, string?", "null")]
	[InlineData("<Label Text=\"{Binding Count, Converter={x:Static local:Doubler.Instance}}\" />", "OneWay", "int, string?", "null")]
	[InlineData("<local:Gauge Caption=\"{Binding Count, Converter={StaticResource doubler}}\" />", "TwoWay", "int, string?", "null")]
	[InlineData("<local:Gauge Level=\"{Binding Name, Converter={StaticResource doubler}, Mode=OneWayToSource}\" />", "OneWayToSource", "string, double", "null")]
	public void ConverterIsAppliedByAConverterBinding(string control, string mode, string typeArguments, string parameter)
	{
		var generated = Generate($"<ContentView><ContentView.Resources><local:Doubler x:Key=\"doubler\" /></ContentView.Resources>{control}</ContentView>");

		Assert.Contains($"new {Internals}ConverterBindingSlim<global::TestApp.Model, {typeArguments}>(", generated, StringComparison.Ordinal);
		Assert.Contains($"mode: global::Microsoft.Maui.Controls.BindingMode.{mode},", generated, StringComparison.Ordinal);
		Assert.Contains($"converterParameter: {parameter},", generated, StringComparison.Ordinal);
		Assert.Equal(mode != "OneWayToSource", generated.Contains("getter: static source => source.", StringComparison.Ordinal));
		Assert.Equal(mode is "TwoWay" or "OneWayToSource", generated.Contains("setter:", StringComparison.Ordinal));
		Assert.DoesNotContain("CreateTypedBindingFrom_", generated, StringComparison.Ordinal);
	}

	// A converter element that sets nothing is shared by every binding, since such a converter has no state of its own.
	[Theory]
	[InlineData("<Label><Label.Text><Binding Path=\"Count\"><Binding.Converter><local:Doubler /></Binding.Converter></Binding></Label.Text></Label>", true)]
	[InlineData("<Label Text=\"{Binding Count, Converter={local:Doubler}}\" />", true)]
	[InlineData("<Label><Label.Text><Binding Path=\"Count\"><Binding.Converter><local:Scaler Factor=\"2\" /></Binding.Converter></Binding></Label.Text></Label>", false)]
	public void ConverterElementWithoutPropertiesIsShared(string control, bool shared)
	{
		var generated = Generate(control);

		Assert.Contains($"new {Internals}ConverterBindingSlim<global::TestApp.Model, int, string?>(", generated, StringComparison.Ordinal);
		Assert.Equal(shared, generated.Contains($"{Internals}ConverterHelper.GetInstance<global::TestApp.Doubler>()", StringComparison.Ordinal));
		Assert.Equal(shared, !generated.Contains("new global::TestApp.", StringComparison.Ordinal));
	}

	// A binding that only updates its source doesn't format.
	[Fact]
	public void OneWayToSourceIgnoresTheStringFormat()
	{
		var generated = Generate("<Label Text=\"{Binding Name, StringFormat='Hello {0}', Mode=OneWayToSource}\" />");

		Assert.Contains($"{Slim("OneWayToSourceBindingSlim")}string>(", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("Hello", generated, StringComparison.Ordinal);
	}

	[Theory]
	// Declared by the attribute, and inferred from the CLR property.
	[InlineData("<local:Gauge Declared=\"{Binding Count}\" />", "OneWayBindingSlim", "double")]
	[InlineData("<Switch IsToggled=\"{Binding Enabled}\" />", "TwoWayBindingSlim", "bool")]
	public void NongenericFieldOfAKnownTypeCreatesASlimBinding(string control, string slim, string type)
	{
		var generated = Generate(control);

		Assert.Contains($"{Slim(slim)}{type}>(", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("CreateTypedBindingFrom_", generated, StringComparison.Ordinal);
	}

	// A binding of the binding context reads the context of the parent, whose x:DataType is in scope even when the
	// element declares its own.
	[Theory]
	[InlineData("<Label BindingContext=\"{Binding Child}\" />")]
	[InlineData("<Label BindingContext=\"{Binding Child}\" x:DataType=\"local:Model\" Text=\"{Binding Name}\" />")]
	public void BindingContextCreatesASlimBinding(string control)
	{
		var generated = Generate(control);

		Assert.Contains($"global::Microsoft.Maui.Controls.BindableObject.BindingContextProperty, {Slim("OneWayBindingSlim")}object?>(", generated, StringComparison.Ordinal);
		Assert.Contains("getter: static source => source.Child", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("CreateTypedBindingFrom_", generated, StringComparison.Ordinal);
	}

	// A source that is null at runtime is the binding context, as it is for a TypedBinding.
	const string Sourced = $" is {{ }} object0 ? new {Internals}SourcedBindingSlim(sourcedBindingSlim, object0) : sourcedBindingSlim);";

	// A binding with a source reads the type that a TypedBinding would, and is applied to the source instead of the binding
	// context.
	[Theory]
	[InlineData("<Label x:Name=\"other\" /><Label Text=\"{Binding Text, Source={x:Reference other}}\" />",
		"OneWayBindingSlim<global::Microsoft.Maui.Controls.Label, string>", "getter: static source => source.Text")]
	[InlineData("<Label Text=\"{Binding StyleId, Source={RelativeSource Self}}\" />",
		"OneWayBindingSlim<global::Microsoft.Maui.Controls.Label, string>", "getter: static source => source.StyleId")]
	[InlineData("<Label Text=\"{Binding Title, Source={RelativeSource AncestorType={x:Type ContentPage}}}\" />",
		"OneWayBindingSlim<global::Microsoft.Maui.Controls.ContentPage, string>", "getter: static source => source.Title")]
	[InlineData("<local:Gauge Caption=\"{Binding Title, Source={RelativeSource AncestorType={x:Type ContentPage}, AncestorLevel=2}}\" />",
		"TwoWayBindingSlim<global::Microsoft.Maui.Controls.ContentPage, string>", "source.Title = value")]
	[InlineData("<Label Text=\"{Binding Name, Source={RelativeSource AncestorType={x:Type local:Model}}}\" />",
		"OneWayBindingSlim<global::TestApp.Model, string>", "getter: static source => source.Name")]
	[InlineData("<Label Text=\"{Binding Name, Source={x:Static local:Model.Shared}}\" />",
		"OneWayBindingSlim<global::TestApp.Model, string>", "getter: static source => source.Name")]
	[InlineData("<Label x:Name=\"other\" /><Label Text=\"{Binding BindingContext.Name, Source={x:Reference other}}\" />",
		"OneWayBindingSlim<global::Microsoft.Maui.Controls.Label, string?>", "listeners.Listen(source, \"BindingContext\");")]
	public void BindingWithASourceCreatesASourcedSlimBinding(string controls, string slim, string expected)
	{
		var generated = Generate($"<VerticalStackLayout>{controls}</VerticalStackLayout>");

		Assert.Contains($"global::Microsoft.Maui.Controls.IBinding sourcedBindingSlim = new {Internals}{slim}(", generated, StringComparison.Ordinal);
		Assert.Contains(Sourced, generated, StringComparison.Ordinal);
		Assert.Contains(expected, generated, StringComparison.Ordinal);
		Assert.DoesNotContain("CreateTypedBindingFrom_", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void TemplatedParentIsTheTargetTypeOfTheTemplate()
	{
		var generated = Generate("""
			<ContentView>
				<ContentView.ControlTemplate>
					<ControlTemplate TargetType="local:Gauge">
						<Label Text="{Binding Caption, Source={RelativeSource TemplatedParent}}" />
					</ControlTemplate>
				</ContentView.ControlTemplate>
			</ContentView>
			""");

		Assert.Contains($"new {Internals}OneWayBindingSlim<global::TestApp.Gauge, string>(", generated, StringComparison.Ordinal);
		Assert.Contains("global::Microsoft.Maui.Controls.RelativeBindingSource.TemplatedParent", generated, StringComparison.Ordinal);
		Assert.Contains(Sourced, generated, StringComparison.Ordinal);
		Assert.DoesNotContain("CreateTypedBindingFrom_", generated, StringComparison.Ordinal);
	}

	[Theory]
	// Only a TypedBinding converts the value.
	[InlineData("<Label x:Name=\"other\" /><Label Text=\"{Binding Text, Source={x:Reference other}, FallbackValue=None}\" />", "CreateTypedBindingFrom_")]
	// The source of a relative source in a style is unknown, so a Binding reads it.
	[InlineData("<Label><Label.Style><Style TargetType=\"Label\"><Setter Property=\"Text\" Value=\"{Binding StyleId, Source={RelativeSource Self}}\" /></Style></Label.Style></Label>", "new global::Microsoft.Maui.Controls.Binding(")]
	public void BindingWithASourceThatOnlyAnotherBindingSupports(string controls, string expected)
	{
		var generated = Generate($"<VerticalStackLayout>{controls}</VerticalStackLayout>", allowWarnings: true);

		Assert.DoesNotContain("SourcedBindingSlim", generated, StringComparison.Ordinal);
		Assert.Contains(expected, generated, StringComparison.Ordinal);
	}

	// A C# expression is the getter of a slim binding, which observes the members that it reads.
	[Theory]
	[InlineData("<Label Text=\"{Name}\" />", "OneWayBindingSlim", "string?", "getter: static __source => __source.Name,")]
	[InlineData("<Label Text=\"{$'{Count} items'}\" />", "OneWayBindingSlim", "string?", "getter: static __source => $\"{__source.Count} items\",")]
	[InlineData("<Label Text=\"{Format('a')}\" />", "OneWayBindingSlim", "string?", "getter: static __source => __source.Format(\"a\"),")]
	[InlineData("<Label Text=\"{Child?.Name}\" />", "OneWayBindingSlim", "string?", "getter: static __source => __source.Child?.Name,")]
	[InlineData("<local:Gauge Level=\"{Count * 2}\" />", "OneWayBindingSlim", "double", "getter: static __source => __source.Count * 2,")]
	[InlineData("<Button CommandParameter=\"{Count}\" />", "OneWayBindingSlim", "object?", "getter: static __source => __source.Count,")]
	// The getter captures the members of the page.
	[InlineData("<Label Text=\"{Prefix + Name}\" />", "OneWayBindingSlim", "string?", "getter: __source => Prefix + __source.Name,")]
	// The default mode of Caption is TwoWay: the member or the BindBack method is the setter.
	[InlineData("<local:Gauge Caption=\"{Name}\" />", "TwoWayBindingSlim", "string", "setter: (__source, __value) => __source.Name = __value")]
	[InlineData("<local:Gauge Caption=\"{Format('a'), BindBack=SetName}\" />", "TwoWayBindingSlim", "string", "setter: (__source, __value) => __source.SetName(__value)")]
	// An expression that can't be written keeps the mode of the property, without a setter.
	[InlineData("<local:Gauge Caption=\"{Name + '!'}\" />", "TwoWayBindingSlim", "string?", "setter: null,")]
	public void ExpressionCreatesASlimBinding(string control, string slim, string type, string expected)
	{
		var generated = Generate(control);

		Assert.Contains($"{Slim(slim)}{type}>(", generated, StringComparison.Ordinal);
		Assert.Contains(expected, generated, StringComparison.Ordinal);
		Assert.DoesNotContain("TypedBinding<", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void ExpressionOfANamedElementIsAppliedToTheElement()
	{
		var generated = Generate("<VerticalStackLayout><Label x:Name=\"other\" /><Label Text=\"{other.Text}\" /></VerticalStackLayout>");

		Assert.Contains($"global::Microsoft.Maui.Controls.IBinding sourcedBindingSlim = new {Internals}OneWayBindingSlim<global::Microsoft.Maui.Controls.Label, string?>(", generated, StringComparison.Ordinal);
		Assert.Contains($"new {Internals}SourcedBindingSlim(sourcedBindingSlim, ", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("TypedBinding<", generated, StringComparison.Ordinal);
	}

	[Theory]
	// A TypedBinding converts the value that it writes back.
	[InlineData("<Slider Value=\"{Count}\" />")]
	// A TypedBinding gives a missing object of the path the default value of the property, which a getter can't.
	[InlineData("<local:Gauge Level=\"{Child?.Count}\" />")]
	[InlineData("<Label Text=\"{Child.Name}\" />")]
	// The initializer of OpaqueModeProperty doesn't tell its default mode.
	[InlineData("<local:Gauge OpaqueMode=\"{Name}\" />")]
	public void OtherExpressionsCreateATypedBinding(string control)
	{
		var generated = Generate(control, allowWarnings: true);

		Assert.DoesNotContain("BindingSlim<", generated, StringComparison.Ordinal);
		Assert.Contains("TypedBinding<", generated, StringComparison.Ordinal);
	}

	// The value of a setter is a slim binding of its property, of which the setter applies a copy to each target.
	[Theory]
	[InlineData("<Label><Label.Style><Style TargetType=\"Label\"><Setter Property=\"Text\" Value=\"{Binding Name}\" /></Style></Label.Style></Label>",
		"OneWayBindingSlim", "string", "getter: static source => source.Name,")]
	[InlineData("<Label><Label.Triggers><Trigger TargetType=\"Label\" Property=\"IsEnabled\" Value=\"False\"><Setter Property=\"Text\" Value=\"{Binding Name}\" /></Trigger></Label.Triggers></Label>",
		"OneWayBindingSlim", "string", "getter: static source => source.Name,")]
	[InlineData("<Label><VisualStateManager.VisualStateGroups><VisualStateGroup><VisualState x:Name=\"Selected\"><VisualState.Setters><Setter Property=\"SemanticProperties.Description\" Value=\"{Binding Name, StringFormat='{0}, Selected'}\" /></VisualState.Setters></VisualState></VisualStateGroup></VisualStateManager.VisualStateGroups></Label>",
		"OneWayBindingSlim", "string", "getter: static source => $\"{source.Name}, Selected\"")]
	[InlineData("<Label><Label.Style><Style TargetType=\"Label\"><Setter Property=\"Text\"><Binding Path=\"Name\" Mode=\"OneTime\" /></Setter></Style></Label.Style></Label>",
		"OneTimeBindingSlim", "string", "getter: static source => source.Name")]
	// The default mode of the setter's property, TwoWay for Entry.Text.
	[InlineData("<Entry><Entry.Style><Style TargetType=\"Entry\"><Setter Property=\"Text\" Value=\"{Binding Name}\" /></Style></Entry.Style></Entry>",
		"TwoWayBindingSlim", "string", "source.Name = value")]
	public void SetterValueIsASlimBindingOfItsProperty(string control, string slim, string type, string expected)
	{
		var generated = Generate(control);

		Assert.Contains($"global::Microsoft.Maui.Controls.IBinding iBinding = {Slim(slim)}{type}>(", generated, StringComparison.Ordinal);
		Assert.Contains(expected, generated, StringComparison.Ordinal);
		Assert.Contains(".Value = (object)iBinding1;", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("CreateTypedBindingFrom_", generated, StringComparison.Ordinal);
	}

	// A converter of a setter's binding is applied by the copy of the binding for each target.
	[Fact]
	public void SetterValueWithAConverterIsAConverterBinding()
	{
		var generated = Generate("<Label><Label.Style><Style TargetType=\"Label\"><Setter Property=\"Text\" Value=\"{Binding Count, Converter={x:Static local:Doubler.Instance}}\" /></Style></Label.Style></Label>");

		Assert.Contains($"global::Microsoft.Maui.Controls.IBinding iBinding = new {Internals}ConverterBindingSlim<global::TestApp.Model, int, string?>(", generated, StringComparison.Ordinal);
		Assert.Contains(".Value = (object)iBinding1;", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("CreateTypedBindingFrom_", generated, StringComparison.Ordinal);
	}

	// The binding that OnPlatform selects at compile time, as the sample-content template's visual states do.
	[Theory]
	[InlineData("net10.0-android", "getter: static source => source.Name,")]
	[InlineData("net10.0-ios", "getter: static source => $\"{source.Name}, Selected\"")]
	public void SetterValueSelectedByOnPlatformIsASlimBinding(string targetFramework, string expected)
	{
		var (result, generated) = RunGenerator(Page("<Label><VisualStateManager.VisualStateGroups><VisualStateGroup><VisualState x:Name=\"Selected\"><VisualState.Setters><Setter Property=\"SemanticProperties.Description\" Value=\"{OnPlatform Default={Binding Name}, iOS={Binding Name, StringFormat='{0}, Selected'}}\" /></VisualState.Setters></VisualState></VisualStateGroup></VisualStateManager.VisualStateGroups></Label>"),
			Code, targetFramework: targetFramework);

		Assert.Empty(result.Diagnostics);
		Assert.NotNull(generated);
		Assert.Contains($"{Slim("OneWayBindingSlim")}string>(", generated, StringComparison.Ordinal);
		Assert.Contains(expected, generated, StringComparison.Ordinal);
		Assert.DoesNotContain("CreateTypedBindingFrom_", generated, StringComparison.Ordinal);
	}

	// A binding of a MultiBinding updates a property of type object of the multi-binding, in the mode of the multi-binding, or
	// the default mode of its property.
	[Theory]
	[InlineData("<Label><Label.Text><MultiBinding StringFormat=\"{}{0} {1}\"><Binding Path=\"Name\" /><Binding Path=\"Count\" /></MultiBinding></Label.Text></Label>",
		"OneWayBindingSlim", "getter: static source => source.Count,")]
	[InlineData("<Label><Label.Text><MultiBinding StringFormat=\"{}{0} {1}\" Mode=\"OneTime\"><Binding Path=\"Name\" /><Binding Path=\"Count\" /></MultiBinding></Label.Text></Label>",
		"OneTimeBindingSlim", "getter: static source => source.Count")]
	[InlineData("<Entry><Entry.Text><MultiBinding StringFormat=\"{}{0} {1}\"><Binding Path=\"Child\" /><Binding Path=\"Item\" /></MultiBinding></Entry.Text></Entry>",
		"TwoWayBindingSlim", "if (value is not (null or global::TestApp.Item))")]
	[InlineData("<Label><Label.Style><Style TargetType=\"Label\"><Setter Property=\"Text\"><MultiBinding StringFormat=\"{}{0} {1}\"><Binding Path=\"Name\" /><Binding Path=\"Count\" /></MultiBinding></Setter></Style></Label.Style></Label>",
		"OneWayBindingSlim", "getter: static source => source.Name,")]
	[InlineData("<Border><SemanticProperties.Description><MultiBinding StringFormat=\"{}{0}, {1}\"><MultiBinding.Bindings><Binding Path=\"Name\" /><Binding Path=\"Count\" /></MultiBinding.Bindings></MultiBinding></SemanticProperties.Description></Border>",
		"OneWayBindingSlim", "getter: static source => source.Count,")]
	public void BindingOfAMultiBindingIsASlimBindingOfAnObject(string control, string slim, string expected)
	{
		var generated = Generate(control);

		Assert.Equal(2, generated.Split($"{Slim(slim)}object?>(").Length - 1);
		Assert.Contains(expected, generated, StringComparison.Ordinal);
		Assert.Contains($"new {Internals}BindingSlimAdapter(iBinding", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("CreateTypedBindingFrom_", generated, StringComparison.Ordinal);
	}

	// The picker reads each item, of the x:DataType of its binding, once.
	[Theory]
	[InlineData("<Picker ItemDisplayBinding=\"{Binding Name, x:DataType=local:Model}\" />", "getter: static source => source.Name")]
	[InlineData("<Picker ItemDisplayBinding=\"{Binding Child.Name, Mode=OneWay, x:DataType=local:Model}\" />", "getter: static source => source.Child?.Name")]
	[InlineData("<Picker ItemDisplayBinding=\"{Binding Count, StringFormat='#{0}', x:DataType=local:Model}\" />", "getter: static source => $\"#{source.Count}\"")]
	// The getter converts the value to a string as the runtime would.
	[InlineData("<Picker ItemDisplayBinding=\"{Binding Count, x:DataType=local:Model}\" />", "getter: static source => ((int)(source.Count)).ToString()")]
	public void ItemDisplayBindingIsAOneTimeSlimBindingOfAString(string control, string expected)
	{
		var generated = Generate(control);

		Assert.Contains($"global::Microsoft.Maui.Controls.IBinding iBinding = {Slim("OneTimeBindingSlim")}string", generated, StringComparison.Ordinal);
		Assert.Contains(expected, generated, StringComparison.Ordinal);
		Assert.Contains($"picker.ItemDisplayBinding = (global::Microsoft.Maui.Controls.BindingBase)bindingSlimAdapter;", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("CreateTypedBindingFrom_", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("<Picker ItemDisplayBinding=\"{Binding Name, Mode=TwoWay, x:DataType=local:Model}\" />")]
	// The runtime converts the value of the multi-binding back to a string or a value type.
	[InlineData("<Entry><Entry.Text><MultiBinding StringFormat=\"{}{0}\"><Binding Path=\"Name\" /></MultiBinding></Entry.Text></Entry>")]
	// A relative source of a multi-binding's binding resolves from the multi-binding's target.
	[InlineData("<Label><Label.Text><MultiBinding StringFormat=\"{}{0}\"><Binding Path=\"Title\" Source=\"{RelativeSource AncestorType={x:Type ContentPage}}\" /></MultiBinding></Label.Text></Label>")]
	// The initializer of OpaqueModeProperty doesn't tell its default mode.
	[InlineData("<local:Gauge><local:Gauge.Style><Style TargetType=\"local:Gauge\"><Setter Property=\"OpaqueMode\" Value=\"{Binding Name}\" /></Style></local:Gauge.Style></local:Gauge>")]
	public void OtherBindingsThatAreNotSetCreateATypedBinding(string control)
	{
		var generated = Generate(control, allowWarnings: true);

		Assert.DoesNotContain("BindingSlim", generated, StringComparison.Ordinal);
		Assert.Contains("CreateTypedBindingFrom_", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void IncrementalHotReloadCreatesATypedBinding()
	{
		var (_, generated) = RunGenerator(Page("<VerticalStackLayout><Label Text=\"{Binding Name}\" /><Label Text=\"{Name}\" /></VerticalStackLayout>"), Code, enableIncrementalHotReload: true);

		Assert.NotNull(generated);
		Assert.DoesNotContain("BindingSlim<", generated, StringComparison.Ordinal);
	}

	// MauiXamlSlimBindings=false keeps the TypedBinding of every compiled binding.
	[Theory]
	[InlineData(null, true)]
	[InlineData(true, true)]
	[InlineData(false, false)]
	public void OptOutCreatesATypedBinding(bool? slimBindings, bool slim)
	{
		var compilation = SourceGeneratorDriver.CreateMauiCompilation().AddSyntaxTrees(Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(Code, cancellationToken: TestContext.Current.CancellationToken));
		var file = new SourceGeneratorDriver.AdditionalFile(SourceGeneratorDriver.ToAdditionalText("Test.xaml", Page("<Label Text=\"{Binding Name}\" />")), "Xaml", "Test.xaml",
			TargetPath: null, ManifestResourceName: $"{compilation.AssemblyName}.Test.xaml", TargetFramework: null, NoWarn: "", SlimBindings: slimBindings);
		var result = SourceGeneratorDriver.RunGenerator<XamlGenerator>(compilation, file);
		var generated = result.Results.Single().GeneratedSources.Single(s => s.HintName.EndsWith(".xsg.cs", StringComparison.Ordinal)).SourceText.ToString();

		Assert.Empty(result.Diagnostics);
		Assert.Equal(slim, generated.Contains($"{Slim("OneWayBindingSlim")}string>(", StringComparison.Ordinal));
		Assert.Equal(!slim, generated.Contains("TypedBinding<global::TestApp.Model, string>", StringComparison.Ordinal));
	}

	string Generate(string control, bool allowWarnings = false)
	{
		var (result, generated) = RunGenerator(Page(control), Code);
		if (!allowWarnings)
			Assert.Empty(result.Diagnostics);
		Assert.NotNull(generated);
		return generated;
	}

	static string Page(string control) => $$"""
		<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
		             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
		             xmlns:local="clr-namespace:TestApp"
		             x:Class="TestApp.Page"
		             x:DataType="local:Model">
		    {{control}}
		</ContentPage>
		""";
}
