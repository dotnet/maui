using System;
using Xunit;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests;

public class ExplicitSourceRegressionTests : SourceGenXamlInitializeComponentTestBase
{
	const string StandardNamespace = "http://schemas.microsoft.com/dotnet/2021/maui";
	const string GlobalNamespace = "http://schemas.microsoft.com/dotnet/maui/global";

	[Theory]
	[InlineData("a&quot;b", """a\"b""")]
	[InlineData(@"a\b", """a\\b""")]
	[InlineData("00123", "00123")]
	[InlineData("a]b", "a]b")]
	[InlineData(" key ", " key ")]
	public void PropertyElementReferenceEscapesStringIndexerKey(string pathKey, string escapedKey)
	{
		var generated = Generate($"""
<Entry>
	<Entry.Text>
		<Binding Path="[{pathKey}]" Mode="TwoWay">
			<Binding.Source><x:Reference Name="page" /></Binding.Source>
		</Binding>
	</Entry.Text>
</Entry>
""");
		var access = $"source[\"{escapedKey}\"]";
		Assert.Contains("TypedBinding<global::Test.TestPage, string>", generated, StringComparison.Ordinal);
		Assert.Contains($"({access}, true)", generated, StringComparison.Ordinal);
		Assert.Contains($"{access} = value;", generated, StringComparison.Ordinal);
		Assert.Contains($"\"Item[{escapedKey}]\"", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void PropertyElementReferenceEscapesKeywordMember()
	{
		var generated = Generate("""
<Entry>
	<Entry.Text>
		<Binding Path="class" Mode="TwoWay">
			<Binding.Source><x:Reference Name="page" /></Binding.Source>
		</Binding>
	</Entry.Text>
</Entry>
""");
		Assert.Contains("(source.@class, true)", generated, StringComparison.Ordinal);
		Assert.Contains("source.@class = value;", generated, StringComparison.Ordinal);
		Assert.Contains("""new(static source => source, "class")""", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("ObjectKeys")]
	[InlineData("OverloadedKeys")]
	[InlineData("NumericKeys")]
	[InlineData("NumericAndObjectKeys")]
	[InlineData("ByteAndObjectKeys")]
	public void NumericPathKeepsLegacyIntegerLiteralOverload(string type)
	{
		var generated = Generate($$"""
<Entry x:DataType="local:{{type}}" Text="{Binding Path=[123], Mode=TwoWay}">
	<Entry.BindingContext><local:{{type}} /></Entry.BindingContext>
</Entry>
""");
		Assert.Contains($"TypedBinding<global::Test.{type}, string>", generated, StringComparison.Ordinal);
		Assert.Contains("(source[123], true)", generated, StringComparison.Ordinal);
		Assert.Contains("source[123] = value;", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void NumericPathDoesNotUseExplicitInterfaceIndexer()
	{
		var generated = Generate("""
<Entry x:DataType="local:StringKeys" Text="{Binding Path=[123], Mode=TwoWay}">
	<Entry.BindingContext><local:StringKeys /></Entry.BindingContext>
</Entry>
""");
		Assert.Contains("TypedBinding<global::Test.StringKeys, string>", generated, StringComparison.Ordinal);
		Assert.Contains("""(source["123"], true)""", generated, StringComparison.Ordinal);
		Assert.Contains("""source["123"] = value;""", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("source[123]", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(null, "ObjectKeys", "\"123\"")]
	[InlineData("local:ObjectKeys", "ObjectKeys", "123")]
	[InlineData("local:ObjectKeysBase", "ObjectKeysBase", "123")]
	[InlineData("Label", "ObjectKeys", "\"123\"")]
	[InlineData("local:OverloadedKeys", "ObjectKeys", "\"123\"")]
	public void PropertyElementReferencePreservesObjectIndexerKey(string? inheritedType, string expectedType, string expectedKey)
	{
		var generated = Generate("""
<VerticalStackLayout>
	<local:ObjectKeys x:Name="keys" />
	<Entry>
		<Entry.Text>
			<Binding Path="[123]" Mode="TwoWay">
				<Binding.Source><x:Reference Name="keys" /></Binding.Source>
			</Binding>
		</Entry.Text>
	</Entry>
</VerticalStackLayout>
""", inheritedType);
		Assert.Contains($"TypedBinding<global::Test.{expectedType}, string>", generated, StringComparison.Ordinal);
		Assert.Contains($"(source[{expectedKey}], true)", generated, StringComparison.Ordinal);
		Assert.Contains($"source[{expectedKey}] = value;", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void PropertyElementReferenceKeepsInheritedMemberSelection()
	{
		var generated = Generate("""
<VerticalStackLayout>
	<local:HiddenControl x:Name="keys" />
	<Label>
		<Label.Text>
			<Binding Path="Name">
				<Binding.Source><x:Reference Name="keys" /></Binding.Source>
			</Binding>
		</Label.Text>
	</Label>
</VerticalStackLayout>
""", "local:BaseControl");
		Assert.Contains("TypedBinding<global::Test.BaseControl, string>", generated, StringComparison.Ordinal);
		Assert.Contains("(source.Name, true)", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("Child.Name", "Name")]
	[InlineData("Child.Count", "Count")]
	public void PropertyElementReferenceUsesFallbackWhenTraversalFails(string path, string member)
	{
		var generated = Generate($"""
<Label>
	<Label.Text>
		<Binding Path="{path}" FallbackValue="Loading" TargetNullValue="None">
			<Binding.Source><x:Reference Name="page" /></Binding.Source>
		</Binding>
	</Label.Text>
</Label>
""");
		Assert.Contains("TypedBinding<global::Test.TestPage,", generated, StringComparison.Ordinal);
		Assert.Contains("if (source.Child is not { } receiver0)", generated, StringComparison.Ordinal);
		Assert.Contains("return (default!, false);", generated, StringComparison.Ordinal);
		Assert.Contains($"return (receiver0.{member}, true);", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("PolymorphicChild.Name")]
	[InlineData("Items[0].Name")]
	[InlineData("Map[missing].Name")]
	[InlineData("InterfaceCaption")]
	public void PropertyElementReferenceRetainsRuntimeLookupForUnsafePaths(string path)
	{
		var generated = Generate($"""
<Label>
	<Label.Text>
		<Binding Path="{path}" FallbackValue="Loading">
			<Binding.Source><x:Reference Name="page" /></Binding.Source>
		</Binding>
	</Label.Text>
</Label>
""");
		Assert.Contains("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("TypedBinding<", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void PropertyElementReferenceDoesNotGenerateAccessToPrivateGetter()
	{
		var generated = Generate("""
<VerticalStackLayout>
	<local:HiddenControl x:Name="control" />
	<Label>
		<Label.Text>
			<Binding Path="WriteOnlyCaption">
				<Binding.Source><x:Reference Name="control" /></Binding.Source>
			</Binding>
		</Label.Text>
	</Label>
</VerticalStackLayout>
""");
		Assert.Contains("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("TypedBinding<", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(null, "ObjectKeys", "\"123\"")]
	[InlineData("local:ObjectKeysBase", "ObjectKeysBase", "123")]
	[InlineData("local:OverloadedKeys", "ObjectKeys", "\"123\"")]
	public void PropertyElementAncestorPreservesObjectIndexerKey(string? inheritedType, string expectedType, string expectedKey)
	{
		var generated = Generate("""
<Entry>
	<Entry.Text>
		<Binding Path="[123]" Mode="TwoWay">
			<Binding.Source><RelativeSource AncestorType="{x:Type local:SealedObjectKeys}" /></Binding.Source>
		</Binding>
	</Entry.Text>
</Entry>
""", inheritedType);
		var sourceType = expectedType == "ObjectKeys" ? "SealedObjectKeys" : expectedType;
		Assert.Contains($"TypedBinding<global::Test.{sourceType}, string>", generated, StringComparison.Ordinal);
		Assert.Contains($"(source[{expectedKey}], true)", generated, StringComparison.Ordinal);
		Assert.Contains($"source[{expectedKey}] = value;", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void PropertyElementAncestorKeepsRuntimeDispatchForUnsealedRoot()
	{
		var generated = Generate("""
<local:HiddenControl>
	<local:HiddenControl.Text>
		<Binding Path="Name">
			<Binding.Source><RelativeSource AncestorType="{x:Type local:BaseControl}" /></Binding.Source>
		</Binding>
	</local:HiddenControl.Text>
</local:HiddenControl>
""");
		Assert.Contains("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("TypedBinding<", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void PropertyElementTemplatedParentKeepsInheritedCompiledType()
	{
		var generated = Generate("""
<local:HiddenPanel>
	<local:HiddenPanel.ControlTemplate>
		<ControlTemplate>
			<Label x:DataType="local:BasePanel">
				<Label.Text>
					<Binding Path="Caption">
						<Binding.Source><RelativeSource Mode="TemplatedParent" /></Binding.Source>
					</Binding>
				</Label.Text>
			</Label>
		</ControlTemplate>
	</local:HiddenPanel.ControlTemplate>
</local:HiddenPanel>
""");
		Assert.Contains("TypedBinding<global::Test.BasePanel, string>", generated, StringComparison.Ordinal);
		Assert.Contains("(source.Caption, true)", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void PropertyElementObjectStaticKeepsInheritedCompiledType()
	{
		var generated = Generate("""
<Label>
	<Label.Text>
		<Binding Path="Name">
			<Binding.Source><x:Static Member="local:Settings.ObjectCurrent" /></Binding.Source>
		</Binding>
	</Label.Text>
</Label>
""", "local:Settings");
		Assert.Contains("TypedBinding<global::Test.Settings, string>", generated, StringComparison.Ordinal);
		Assert.Contains("(source.Name, true)", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void PropertyElementReferenceDoesNotCopyBackReadOnlyStruct()
	{
		var generated = Generate("""
<Label>
	<Label.Text>
		<Binding Path="Position.X">
			<Binding.Source><x:Reference Name="page" /></Binding.Source>
		</Binding>
	</Label.Text>
</Label>
""");
		Assert.Contains("TypedBinding<global::Test.TestPage, double>", generated, StringComparison.Ordinal);
		Assert.DoesNotContain(".Position =", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void PropertyElementReferencePreservesDerivedIndexerPriority()
	{
		var generated = Generate("""
<VerticalStackLayout>
	<local:DerivedKeys x:Name="keys" />
	<Entry>
		<Entry.Text>
			<Binding Path="[123]" Mode="TwoWay">
				<Binding.Source><x:Reference Name="keys" /></Binding.Source>
			</Binding>
		</Entry.Text>
	</Entry>
</VerticalStackLayout>
""");
		Assert.Contains("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("TypedBinding<", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(StandardNamespace)]
	[InlineData(GlobalNamespace)]
	public void PropertyElementReferenceUsesPropertyElementPath(string mauiNamespace)
	{
		var generated = Generate("""
<Label>
	<Label.Text>
		<Binding>
			<Binding.Path>Text</Binding.Path>
			<Binding.Source><x:Reference Name="page" /></Binding.Source>
		</Binding>
	</Label.Text>
</Label>
""", mauiNamespace: mauiNamespace);
		Assert.Contains("TypedBinding<global::Test.TestPage, string>", generated, StringComparison.Ordinal);
		Assert.Contains("(source.Text, true)", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void PropertyElementReferenceEscapesKeywordEnumKey()
	{
		var generated = Generate("""
<VerticalStackLayout>
	<local:EnumKeys x:Name="keys" />
	<Entry>
		<Entry.Text>
			<Binding Path="[class]" Mode="TwoWay">
				<Binding.Source><x:Reference Name="keys" /></Binding.Source>
			</Binding>
		</Entry.Text>
	</Entry>
</VerticalStackLayout>
""");
		Assert.Contains("TypedBinding<global::Test.EnumKeys, string>", generated, StringComparison.Ordinal);
		Assert.Contains("(source[global::Test.Key.@class], true)", generated, StringComparison.Ordinal);
		Assert.Contains("source[global::Test.Key.@class] = value;", generated, StringComparison.Ordinal);
		Assert.Contains("\"Item[class]\"", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("\"Item[global::Test.Key.class]\"", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("<Binding.Source><local:Settings /></Binding.Source>")]
	[InlineData("<Binding.Source><local:DerivedSettings /></Binding.Source>")]
	[InlineData("<Binding.Source><x:Static Member=\"local:Settings.Current\" /></Binding.Source>")]
	[InlineData("<Binding.Source><local:SettingsProvider /></Binding.Source>")]
	[InlineData("<Binding.Source><local:UntypedSettingsProvider /></Binding.Source>")]
	[InlineData("<Binding.Source><local:ObjectSettingsProvider /></Binding.Source>")]
	[InlineData("<Binding.Source><local:SettingsValueProvider /></Binding.Source>")]
	public void MatchingPropertyElementSourceRetainsCompiledBinding(string source)
	{
		var generated = Generate($"<Label><Label.Text><Binding Path=\"Name\">{source}</Binding></Label.Text></Label>", "local:Settings");
		Assert.Contains("TypedBinding<global::Test.Settings, string>", generated, StringComparison.Ordinal);
		Assert.Contains("source.Name", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("SettingsProvider", "local:Reference")]
	[InlineData("UntypedSettingsProvider", null)]
	public void PropertyElementProviderWithoutCompatibleKnownTypeUsesRuntimeBinding(string provider, string? inheritedType)
	{
		var generated = Generate($"""
<Label>
	<Label.Text>
		<Binding Path="Name">
			<Binding.Source><local:{provider} /></Binding.Source>
		</Binding>
	</Label.Text>
</Label>
""", inheritedType);
		Assert.Contains("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("TypedBinding<", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void MatchingStaticAttributeSourceRetainsCompiledBinding()
	{
		var generated = Generate("""<Label Text="{Binding Source={x:Static local:SealedSettings.Current}, Path=Name}" />""", "local:SealedSettings");
		Assert.Contains("TypedBinding<global::Test.SealedSettings, string>", generated, StringComparison.Ordinal);
		Assert.Contains("source.Name", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("HiddenSettings.Instance")]
	[InlineData("Settings.Polymorphic")]
	public void StaticAttributeWithDerivedSourcePreservesRuntimeMemberLookup(string member)
	{
		var generated = Generate($$"""<Label Text="{Binding Source={x:Static local:{{member}}}, Path=Name}" />""", "local:Settings");
		Assert.Contains($"global::Test.{member}", generated, StringComparison.Ordinal);
		Assert.Contains("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("TypedBinding<", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("local:Settings", true)]
	[InlineData("local:Reference", false)]
	public void PropertyElementStaticResourceUsesCompatibleInheritedType(string inheritedType, bool compiled)
	{
		var generated = Generate("""
<ContentPage.Resources>
	<local:HiddenSettings x:Key="Current" />
</ContentPage.Resources>
<Label>
	<Label.Text>
		<Binding Path="Name">
			<Binding.Source><StaticResource Key="Current" /></Binding.Source>
		</Binding>
	</Label.Text>
</Label>
""", inheritedType);
		if (compiled)
		{
			Assert.Contains("TypedBinding<global::Test.Settings, string>", generated, StringComparison.Ordinal);
			Assert.Contains("source.Name", generated, StringComparison.Ordinal);
		}
		else
		{
			Assert.Contains("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
			Assert.DoesNotContain("TypedBinding<", generated, StringComparison.Ordinal);
		}
	}

	[Theory]
	[InlineData(null)]
	[InlineData("local:Reference")]
	public void CustomReferenceElementIsNotAnXReference(string? inheritedType)
	{
		var generated = Generate("""
<VerticalStackLayout>
	<Label x:Name="anchor" />
	<Label>
		<Label.Text>
			<Binding Path="Text">
				<Binding.Source><local:Reference Name="anchor" Text="Custom" /></Binding.Source>
			</Binding>
		</Label.Text>
	</Label>
</VerticalStackLayout>
""", inheritedType);
		Assert.DoesNotContain("TypedBinding<global::Microsoft.Maui.Controls.Label", generated, StringComparison.Ordinal);
		if (inheritedType is null)
			Assert.Contains("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
		else
			Assert.Contains("TypedBinding<global::Test.Reference, string>", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("local:RelativeSource")]
	public void CustomRelativeSourceElementDoesNotInferAncestorType(string? inheritedType)
	{
		var generated = Generate("""
<Label>
	<Label.Text>
		<Binding Path="Text">
			<Binding.Source><local:RelativeSource AncestorType="{x:Type Label}" Text="Custom" /></Binding.Source>
		</Binding>
	</Label.Text>
</Label>
""", inheritedType);
		Assert.DoesNotContain("TypedBinding<global::Microsoft.Maui.Controls.Label", generated, StringComparison.Ordinal);
		if (inheritedType is null)
			Assert.Contains("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
		else
			Assert.Contains("TypedBinding<global::Test.RelativeSource, string>", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("{x:Static local:SealedSettings.Current}", "Child.Name", ", TargetNullValue=None")]
	[InlineData("{x:Null}", "Child.Count", "")]
	public void AttributeSourcePreservesFallbackForNullIntermediate(string source, string path, string targetNull)
	{
		var generated = Generate($$"""<Label Text="{Binding Source={{source}}, Path={{path}}, FallbackValue=Loading{{targetNull}}}" />""", "local:SealedSettings");
		Assert.Contains("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
		Assert.Contains("FallbackValue =", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("TypedBinding<", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(StandardNamespace, true, true)]
	[InlineData(StandardNamespace, true, false)]
	[InlineData(StandardNamespace, false, true)]
	[InlineData(StandardNamespace, false, false)]
	[InlineData(GlobalNamespace, true, true)]
	[InlineData(GlobalNamespace, true, false)]
	[InlineData(GlobalNamespace, false, true)]
	[InlineData(GlobalNamespace, false, false)]
	public void BindingLocalDataTypePrecedenceDependsOnSourceSyntax(string mauiNamespace, bool propertyElement, bool reference)
	{
		var source = (propertyElement, reference) switch
		{
			(true, true) => """<Binding.Source><x:Reference Name="page" /></Binding.Source>""",
			(true, false) => """<Binding.Source><RelativeSource AncestorType="{x:Type local:TestPage}" /></Binding.Source>""",
			(false, true) => """Source="{x:Reference page}" """,
			(false, false) => """Source="{RelativeSource AncestorType={x:Type local:TestPage}}" """,
		};
		var binding = propertyElement
			? $"""<Binding Path="Text" x:DataType="local:Reference">{source}</Binding>"""
			: $"""<Binding Path="Text" x:DataType="local:Reference" {source}/>""";
		var generated = Generate($"<Label><Label.Text>{binding}</Label.Text></Label>", mauiNamespace: mauiNamespace);
		var expectedType = propertyElement ? "Reference" : "TestPage";
		Assert.Contains($"TypedBinding<global::Test.{expectedType}, string>", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(StandardNamespace, "BaseControl")]
	[InlineData(GlobalNamespace, "BaseControl")]
	[InlineData(StandardNamespace, "HiddenControl")]
	public void PropertyElementSelfKeepsCompatibleInheritedMemberSelection(string mauiNamespace, string inheritedType)
	{
		var generated = Generate("""
<local:HiddenControl>
	<local:HiddenControl.Text>
		<Binding Path="Name">
			<Binding.Source><RelativeSource Mode="Self" /></Binding.Source>
		</Binding>
	</local:HiddenControl.Text>
</local:HiddenControl>
""", $"local:{inheritedType}", mauiNamespace);
		Assert.Contains($"TypedBinding<global::Test.{inheritedType}, string>", generated, StringComparison.Ordinal);
		Assert.Contains("(source.Name, true)", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(StandardNamespace, "AncestorType=\"{x:Type local:TestPage}\"", true)]
	[InlineData(GlobalNamespace, "AncestorType=\"{x:Type local:TestPage}\"", true)]
	[InlineData(StandardNamespace, "Mode=\"Self\"", false)]
	[InlineData(GlobalNamespace, "Mode=\"Self\"", false)]
	[InlineData(StandardNamespace, "Mode=\"TemplatedParent\"", false)]
	[InlineData(GlobalNamespace, "Mode=\"TemplatedParent\"", false)]
	public void PropertyElementRelativeSourceDoesNotUseIncompatibleInheritedType(string mauiNamespace, string attributes, bool compiled)
	{
		var generated = Generate($"""
<Label>
	<Label.Text>
		<Binding Path="Text">
			<Binding.Source><RelativeSource {attributes} /></Binding.Source>
		</Binding>
	</Label.Text>
</Label>
""", "local:Reference", mauiNamespace);
		if (compiled)
			Assert.Contains("TypedBinding<global::Test.TestPage, string>", generated, StringComparison.Ordinal);
		else
		{
			Assert.Contains("new global::Microsoft.Maui.Controls.Binding(", generated, StringComparison.Ordinal);
			Assert.DoesNotContain("TypedBinding<", generated, StringComparison.Ordinal);
		}
	}

	string Generate(string content, string? inheritedType = null, string mauiNamespace = StandardNamespace)
	{
		var dataType = inheritedType is null ? "" : $"""x:DataType="{inheritedType}" """;
		var xaml = $$"""
<ContentPage xmlns="{{mauiNamespace}}"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	xmlns:local="clr-namespace:Test"
	x:Class="Test.TestPage" x:Name="page" {{dataType}}>
	{{content}}
</ContentPage>
""";
		var code = """
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Xaml;

[assembly: XmlnsDefinition("http://schemas.microsoft.com/dotnet/maui/global", "http://schemas.microsoft.com/dotnet/2021/maui")]

namespace Test;

[XamlProcessing(XamlInflator.SourceGen)]
public sealed partial class TestPage : ContentPage, IHasCaption
{
	public TestPage() => InitializeComponent();
	public string Text => "Page";
	public Coordinates Position { get; }
	public SealedSettings? Child => null;
	public Settings PolymorphicChild => HiddenSettings.Instance;
	public SealedItems Items { get; } = new();
	public SealedMap Map { get; } = new();
	string IHasCaption.InterfaceCaption => "Interface";
	public string @class { get; set; } = "";
	public string this[string key] { get => key; set { } }
}

public interface IHasCaption
{
	string InterfaceCaption { get; }
}

public class StringKeys : System.Collections.Generic.Dictionary<string, string>
{
}

public sealed class SealedItems : System.Collections.ObjectModel.ObservableCollection<SealedSettings>
{
}

public sealed class SealedMap : System.Collections.Generic.Dictionary<string, SealedSettings>
{
}

public class Settings
{
	public static Settings Current { get; } = new Settings();
	public static object ObjectCurrent { get; } = new HiddenSettings();
	public static Settings Polymorphic { get; } = new HiddenSettings();
	public string Name => "Settings";
}

public sealed class SealedSettings : Settings
{
	public new static SealedSettings Current { get; } = new SealedSettings();
	public SealedSettings? Child { get; } = null;
	public int Count => 1;
}

public class DerivedSettings : Settings
{
}

public class HiddenSettings : Settings
{
	public static HiddenSettings Instance { get; } = new HiddenSettings();
	public new string Name => "Hidden";
}

public class ObjectKeys : ObjectKeysBase
{
}

public sealed class SealedObjectKeys : ObjectKeysBase
{
}

public class NumericKeys : Label
{
	public string this[long key] { get => "Long"; set { } }
	public string this[string key] { get => "String"; set { } }
}

public class NumericAndObjectKeys : NumericKeys
{
	public int this[object key] { get => 0; set { } }
	public new string this[long key] { get => "Long"; set { } }
	public new string this[string key] { get => "String"; set { } }
}

public class ByteAndObjectKeys : Label
{
	public string this[byte key] { get => "Byte"; set { } }
	public string this[string key] { get => "String"; set { } }
	public int this[object key] { get => 0; set { } }
}

public class BaseKeys : Label
{
	public string this[int key] { get => "Integer"; set { } }
}

public class DerivedKeys : BaseKeys
{
	public string this[string key] { get => "String"; set { } }
}

public struct Coordinates
{
	public double X { get; set; }
}

public class BasePanel : ContentView
{
	public string Caption => "Base";
}

public sealed class HiddenPanel : BasePanel
{
	public new string Caption => "Hidden";
}

public class OverloadedKeys : Label
{
	public string this[object key] { get => "Object"; set { } }
	public string this[string key] { get => "String"; set { } }
}

public class BaseControl : Label
{
	public string Name => "Base";
}

public sealed class HiddenControl : BaseControl
{
	public new string Name => "Hidden";
	public string WriteOnlyCaption { private get; set; } = "";
}

public class ObjectKeysBase : Label
{
	readonly System.Collections.Generic.Dictionary<object, string> _values = new() { [123] = "Integer", ["123"] = "String" };
	public string this[object key] { get => _values[key]; set => _values[key] = value; }
}

public enum Key { @class }

public class EnumKeys : Label
{
	public string this[Key key] { get => key.ToString(); set { } }
}

[AcceptEmptyServiceProvider]
public class SettingsProvider : IMarkupExtension<Settings>
{
	public Settings ProvideValue(System.IServiceProvider serviceProvider) => Settings.Current;
	object IMarkupExtension.ProvideValue(System.IServiceProvider serviceProvider) => ProvideValue(serviceProvider);
}

[AcceptEmptyServiceProvider]
public class UntypedSettingsProvider : IMarkupExtension
{
	public object ProvideValue(System.IServiceProvider serviceProvider) => HiddenSettings.Instance;
}

[AcceptEmptyServiceProvider]
public class ObjectSettingsProvider : IMarkupExtension<object>
{
	public object ProvideValue(System.IServiceProvider serviceProvider) => HiddenSettings.Instance;
}

[AcceptEmptyServiceProvider]
public class SettingsValueProvider : IValueProvider
{
	public object ProvideValue(System.IServiceProvider serviceProvider) => HiddenSettings.Instance;
}

public class RelativeSource
{
	public System.Type AncestorType { get; set; }
	public string Text { get; set; }
}

public class Reference
{
	public string Name { get; set; }
	public string Text { get; set; }
}
""";
		var (result, generated) = RunGenerator(xaml, code);
		Assert.Empty(result.Diagnostics);
		Assert.NotNull(generated);
		return generated;
	}
}
