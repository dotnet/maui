using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Xunit;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests;

public class BindBackTests : SourceGenXamlInitializeComponentTestBase
{
	const string CodeBehind =
"""
using System.ComponentModel;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Xaml;

namespace TestApp;

public readonly record struct Counter(int Value)
{
	public static Counter operator -(Counter value) => new(-value.Value);
	public static Counter operator +(Counter value, int offset) => new(value.Value + offset);
}

public class PersonViewModel : INotifyPropertyChanged
{
	string _name = "John";
	public string Name => _name;
	public string[] Names => [_name];
	public int Count => _name.Length;
	public Counter CountValue => new(Count);
	public bool IsActive => true;
	public string GetName() => _name;
	public int GetOverloadedName(int unused = 0) => 0;
	public string GetOverloadedName() => _name;
	public int GetOverloadedName<T>() => 0;
	public string Read(int index) => _name;
	public int Read(string name) => name.Length;
	public void SetName(int value) => throw new System.InvalidOperationException();
	public void SetName(string value) => _name = value;
	public void SetName(int value, int other) { }
	public void SetCount(string value) => throw new System.InvalidOperationException();
	public void SetCount(int value) { }
	public void SetCount(Counter value) { }
	public void SetActive(string value) => throw new System.InvalidOperationException();
	public void SetActive(bool value) { }
	public void SetByte(byte value) { }
	public void SetByte(int value) { }
	public void SetFormatted(System.FormattableString value) { }
	public void SetAlternateName(string? value) => _name = value ?? "";
	public void SetObject(object value) { }
	public static void SetStatic(string value) { }
	void SetPrivate(string value) { }
	public event PropertyChangedEventHandler? PropertyChanged;
}

public class PlainView : ContentView
{
	public string? Plain { get; set; }
}

public interface IBaseSetter { void SetName(string value); }
public interface ILeftSetter : IBaseSetter { }
public interface IRightSetter : IBaseSetter { }
public interface IPerson : ILeftSetter, IRightSetter { string Name { get; } }

[XamlProcessing(XamlInflator.SourceGen)]
public partial class BindBackPage : ContentPage
{
	public BindBackPage() => InitializeComponent();
	private int Offset => 1;
}
""";

	static string Page(string entry, string dataType = "PersonViewModel") =>
$"""
<?xml version="1.0" encoding="utf-8" ?>
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             xmlns:local="clr-namespace:TestApp"
             x:Class="TestApp.BindBackPage"
             x:DataType="local:{dataType}">
    {entry}
</ContentPage>
""";

	[Theory]
	[InlineData("{GetName(), BindBack=SetName}")]
	[InlineData("{(GetName())!, BindBack=SetName}")]
	[InlineData("{= GetName(), BindBack=SetName}")]
	[InlineData("{= (string)Name, BindBack=SetName}")]
	[InlineData("{= Names[0], BindBack=SetName}")]
	[InlineData("{= IsActive switch { true => GetName(), _ => 'Unknown' }, BindBack=SetName}")]
	[InlineData("{Name, BindBack = SetName}")]
	[InlineData("{$'Hello {Name}', BindBack=SetName}")]
	[InlineData("{IsActive ? $'Hello {Name}' : 'Unknown', BindBack=SetName}")]
	[InlineData("{IsActive ? Read(0) : 'Unknown', BindBack=SetName}")]
	[InlineData("{Name ?? 'Unknown', BindBack=SetName}")]
	[InlineData("{Name == 'John' ? Name : 'Unknown', BindBack=SetName}")]
	[InlineData("{Name == 'John' ? GetName() : 'Unknown', BindBack=SetName}")]
	[InlineData("{Name == 'John' ? Name.Substring(0) : 'Unknown', BindBack=SetName}")]
	[InlineData("{Name == 'John' ? GetOverloadedName() : 'Unknown', BindBack=SetName}")]
	[InlineData("{Name == 'John' ? 'Unknown' : (GetName())!, BindBack=SetName}")]
	[InlineData("{Name == 'John' ? default : Name, BindBack=SetName}")]
	[InlineData("{(Name), BindBack=SetName}")]
	public void Expression_WithBindBack_GeneratesSetterCallingMethod(string markup)
	{
		var (result, output) = RunGenerator(Page($"<Entry Text=\"{markup}\" />"), CodeBehind);

		Assert.Empty(result.Diagnostics.Where(d => d.Severity >= DiagnosticSeverity.Info && d.Id.StartsWith("MAUIX", StringComparison.Ordinal)));
		Assert.Contains("(__source, __value) => __source.SetName(__value)", output!, StringComparison.Ordinal);
	}

	[Fact]
	public void Expression_WithBindBack_InfersLogicalNegationGetter()
	{
		var (_, output) = RunGenerator(Page("<Switch IsToggled=\"{= !IsActive, BindBack=SetActive}\" />"), CodeBehind);

		Assert.Contains("__CreateBinding(", output!, StringComparison.Ordinal);
		Assert.Contains("(__source, __value) => __source.SetActive(__value)", output!, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("SetName", true)]
	[InlineData("Missing", false)]
	public void Expression_WithBindBack_LooksUpInheritedInterfaceSetter(string method, bool found)
	{
		var (result, output) = RunGenerator(Page($"<Entry Text=\"{{Name, BindBack={method}}}\" />", "IPerson"), CodeBehind, assertNoCompilationErrors: found);

		if (found)
			Assert.Contains("(__source, __value) => __source.SetName(__value)", output!, StringComparison.Ordinal);
		else
			Assert.Single(result.Diagnostics, d => d.Id == "MAUIX2029");
	}

	[Theory]
	[InlineData("{Name == 'John' ? (Count) : 0, BindBack=SetCount}")]
	[InlineData("{IsActive ? -Count : 0, BindBack=SetCount}")]
	[InlineData("{IsActive ? 0 : Count + 1, BindBack=SetCount}")]
	[InlineData("{IsActive ? -CountValue : CountValue + 1, BindBack=SetCount}")]
	[InlineData("{IsActive ? -this.Offset : 0, BindBack=SetCount}")]
	[InlineData("{= -Count, BindBack=SetCount}")]
	[InlineData("{= +Count, BindBack=SetCount}")]
	[InlineData("{= ~Count, BindBack=SetCount}")]
	public void Expression_WithBindBack_InfersCountGetterType(string markup)
	{
		var (_, output) = RunGenerator(Page($"<Entry Text=\"{markup}\" />"), CodeBehind);

		Assert.Contains("__CreateBinding(", output!, StringComparison.Ordinal);
		Assert.Contains("(__source, __value) => __source.SetCount(__value)", output!, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("{Name == 'John' ? default : default, BindBack=SetAlternateName}", "SetAlternateName")]
	[InlineData("{Name == 'John' ? Name : Count, BindBack=SetObject}", "SetObject")]
	[InlineData("{Name == 'John' ? GetName() : Count, BindBack=SetObject}", "SetObject")]
	[InlineData("{Name == 'John' ? Name.Substring(0) : Count, BindBack=SetObject}", "SetObject")]
	[InlineData("{IsActive ? -Count : Name, BindBack=SetObject}", "SetObject")]
	[InlineData("{IsActive ? Count + 1 : Name, BindBack=SetObject}", "SetObject")]
	[InlineData("{= IsActive switch { true => GetName(), _ => Count }, BindBack=SetObject}", "SetObject")]
	public void Expression_WithBindBack_PreservesTargetTypedConditionalGetter(string markup, string setter)
	{
		var (result, output) = RunGenerator(Page($"<Entry Text=\"{markup}\" />"), CodeBehind);

		Assert.Empty(result.Diagnostics.Where(d => d.Severity >= DiagnosticSeverity.Info && d.Id.StartsWith("MAUIX", StringComparison.Ordinal)));
		Assert.Contains($"(__source, __value) => __source.{setter}(__value)", output!, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("{$'Hello {Name}', BindBack=SetFormatted}")]
	[InlineData("{IsActive ? $'Hello {Name}' : $'Goodbye {Name}', BindBack=SetFormatted}")]
	[InlineData("{= IsActive switch { true => $'Hello {Name}', _ => $'Goodbye {Name}' }, BindBack=SetFormatted}")]
	public void Expression_WithBindBack_PreservesTargetTypedInterpolation(string markup)
	{
		var (_, output) = RunGenerator(Page($"<Entry Text=\"{markup}\" />"), CodeBehind);

		Assert.Contains("TypedBinding<global::TestApp.PersonViewModel, global::System.FormattableString>", output!, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(1, "TypedBinding<global::TestApp.PersonViewModel, byte>")]
	[InlineData(256, "__CreateBinding(")]
	public void Expression_WithBindBack_OnlyPreservesValidNumericSwitchConversions(int value, string expected)
	{
		var (_, output) = RunGenerator(Page($"<Entry Text=\"{{= IsActive switch {{ true => {value}, _ => 2 }}, BindBack=SetByte}}\" />"), CodeBehind);

		Assert.Contains(expected, output!, StringComparison.Ordinal);
	}

	[Fact]
	public void Expression_WithoutBindBack_OnMethodCall_HasNoSetter()
	{
		var (result, output) = RunGenerator(Page("<Entry Text=\"{GetName()}\" />"), CodeBehind, assertNoCompilationErrors: false);

		Assert.DoesNotContain(".SetName(", output!, StringComparison.Ordinal);
		Assert.Contains(result.Diagnostics, d => d.Id == "MAUIX2010");
	}

	[Theory]
	[InlineData("Missing")]
	[InlineData("SetStatic")]
	[InlineData("SetPrivate")]
	[InlineData("GetName")]
	public void Expression_WithInvalidBindBack_ReportsMethodNotFound(string method)
	{
		var (result, output) = RunGenerator(Page($"<Entry Text=\"{{GetName(), BindBack={method}}}\" />"), CodeBehind, assertNoCompilationErrors: false);

		var diagnostic = Assert.Single(result.Diagnostics, d => d.Id == "MAUIX2029");
		Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
		Assert.Contains(method, diagnostic.GetMessage(), StringComparison.Ordinal);
	}

	[Fact]
	public void Expression_WithBindBack_OnNonBindableProperty_ReportsRequiresBinding()
	{
		var (result, _) = RunGenerator(Page("<local:PlainView Plain=\"{GetName(), BindBack=SetName}\" />"), CodeBehind, assertNoCompilationErrors: false);

		Assert.Single(result.Diagnostics, d => d.Id == "MAUIX2028");
	}

	[Theory]
	[InlineData("{Binding Name, BindBack=SetName}")]
	[InlineData("{Binding Path=Name, Mode=TwoWay, BindBack=SetName}")]
	[InlineData("{Binding GetName(), BindBack=SetName}")]
	public void Binding_WithBindBack_GeneratesSetterCallingMethod(string markup)
	{
		var (result, output) = RunGenerator(Page($"<Entry Text=\"{markup}\" />"), CodeBehind);

		Assert.DoesNotContain(result.Diagnostics, d => d.Id.StartsWith("MAUIX", StringComparison.Ordinal) && d.Severity >= DiagnosticSeverity.Warning);
		Assert.Contains("static (source, value) => source.SetName(value);", output!, StringComparison.Ordinal);
		Assert.DoesNotContain("Cannot set value on the source object", output!, StringComparison.Ordinal);
	}

	[Fact]
	public void Binding_WithoutBindBack_OnReadOnlyPath_ThrowsFromSetter()
	{
		var (_, output) = RunGenerator(Page("<Entry Text=\"{Binding Name, Mode=TwoWay}\" />"), CodeBehind, assertNoCompilationErrors: false);

		Assert.DoesNotContain(".SetName(", output!, StringComparison.Ordinal);
		Assert.Contains("throw new global::System.InvalidOperationException(\"Cannot set value on the source object.\");", output!, StringComparison.Ordinal);
	}

	[Fact]
	public void Binding_WithInvalidBindBack_ReportsMethodNotFound()
	{
		var (result, _) = RunGenerator(Page("<Entry Text=\"{Binding Name, BindBack=Missing}\" />"), CodeBehind, assertNoCompilationErrors: false);

		Assert.Single(result.Diagnostics, d => d.Id == "MAUIX2029");
		Assert.DoesNotContain(result.Diagnostics, d => d.Id == "MAUIX2028");
	}

	[Fact]
	public void Binding_WithBindBack_WithoutDataType_ReportsRequiresBinding()
	{
		var xaml =
"""
<?xml version="1.0" encoding="utf-8" ?>
<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
             x:Class="TestApp.BindBackPage">
    <Entry Text="{Binding Name, BindBack=SetName}" />
</ContentPage>
""";
		var (result, _) = RunGenerator(xaml, CodeBehind, assertNoCompilationErrors: false);

		Assert.Single(result.Diagnostics, d => d.Id == "MAUIX2028");
	}
}
