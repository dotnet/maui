using System;
using System.IO;
using System.Linq;
using Xunit;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests;

public class SimplifyOnPlatform : SourceGenXamlInitializeComponentTestBase
{
	[Theory]
	[InlineData("net12.0-android", "Android")]
	[InlineData("net12.0-ios", "iOS")]
	public void PlatformLiteralUsesDestinationConverterInPrunedView(string targetFramework, string platform)
	{
		var xaml = $$"""
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.TestPage">
				<OnPlatform x:TypeArguments="View">
					<On Platform="Android"><Label FontSize="12" /></On>
					<On Platform="iOS">
						<Label FontSize="{OnPlatform Default=12, {{platform}}=Large}"
						       Text="{OnPlatform Default=Ready, {{platform}}=Large}" />
					</On>
				</OnPlatform>
			</ContentPage>
			""";

		const string code = """
			using Microsoft.Maui.Controls;
			using Microsoft.Maui.Controls.Xaml;

			namespace Test;

			[XamlProcessing(XamlInflator.SourceGen)]
			public partial class TestPage : ContentPage { }
			""";

		var (result, _) = RunGenerator(xaml, code, targetFramework: targetFramework);
		var diagnostic = Assert.Single(result.Diagnostics, d => d.Id == "MAUIX2025");
		Assert.Equal(6, diagnostic.Location.GetLineSpan().StartLinePosition.Line);
	}

	[Theory]
	[InlineData("net12.0-android", "25")]
	[InlineData("net12.0-ios", "25")]
	[InlineData("net12.0-android", "{OnPlatform iOS=25}")]
	public void SimplificationRejectsRetiredUwpArgument(string targetFramework, string uwpValue)
	{
		var xaml = $$"""
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.TestPage">
				<Label FontSize="{OnPlatform Android=20, iOS=20, UWP={{uwpValue}}}" />
			</ContentPage>
			""";

		const string code = """
			using Microsoft.Maui.Controls;
			using Microsoft.Maui.Controls.Xaml;

			namespace Test;

			[XamlProcessing(XamlInflator.SourceGen)]
			public partial class TestPage : ContentPage { }
			""";

		var (result, _) = RunGenerator(xaml, code, targetFramework: targetFramework);
		var diagnostic = Assert.Single(result.Diagnostics, d => d.Id == "MAUIG1001");
		Assert.Equal(Microsoft.CodeAnalysis.DiagnosticSeverity.Error, diagnostic.Severity);
		Assert.Contains("Use WinUI instead", diagnostic.GetMessage(), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("mx:OnPlatform")]
	[InlineData("local:CustomPlatform")]
	public void SimplificationRejectsRetiredUwpInInactiveBranch(string extension)
	{
		var nestedExtension = $"{{{extension} Android=25, UWP=25}}";
		var xaml = $$"""
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             xmlns:mx="clr-namespace:Microsoft.Maui.Controls.Xaml;assembly=Microsoft.Maui.Controls.Xaml"
			             xmlns:local="clr-namespace:Test"
			             x:Class="Test.TestPage">
				<Label FontSize="{OnPlatform Android=20, iOS={{nestedExtension}}}" />
			</ContentPage>
			""";

		const string code = """
			using Microsoft.Maui.Controls;
			using Microsoft.Maui.Controls.Xaml;

			namespace Test;

			public class CustomPlatformExtension : OnPlatformExtension { }

			[XamlProcessing(XamlInflator.SourceGen)]
			public partial class TestPage : ContentPage { }
			""";

		var (result, _) = RunGenerator(xaml, code, targetFramework: "net12.0-android");
		var diagnostic = Assert.Single(result.Diagnostics, d => d.Id == "MAUIG1001");
		Assert.Equal(Microsoft.CodeAnalysis.DiagnosticSeverity.Error, diagnostic.Severity);
		Assert.Contains("Use WinUI instead", diagnostic.GetMessage(), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("http://schemas.microsoft.com/dotnet/maui/global", "m:", "OnPlatformExtension")]
	[InlineData("http://schemas.microsoft.com/dotnet/2021/maui", "", "OnPlatform")]
	[InlineData("http://schemas.microsoft.com/dotnet/2021/maui", "", "OnPlatformExtension")]
	[InlineData("clr-namespace:Microsoft.Maui.Controls.Xaml;assembly=Microsoft.Maui.Controls.Xaml", "", "OnPlatformExtension")]
	[InlineData("clr-namespace:Microsoft.Maui.Controls.Xaml;assembly=Microsoft.Maui.Controls.Xaml", "m:", "OnPlatformExtension")]
	[InlineData("urn:custom", "", "OnPlatformExtension")]
	public void SimplificationRejectsRetiredUwpPropertyElement(string propertyNamespace, string extensionPrefix, string owner)
	{
		var propertyElement = propertyNamespace == "urn:custom"
			? """<OnPlatformExtension.UWP xmlns="urn:custom">25</OnPlatformExtension.UWP>"""
			: $"<m:{owner}.UWP>25</m:{owner}.UWP>";
		var xaml = $$"""
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             xmlns:m="{{propertyNamespace}}"
			             x:Class="Test.TestPage">
				<Label>
					<Label.FontSize>
						<OnPlatformExtension Android="20">
							<OnPlatformExtension.iOS>
								<{{extensionPrefix}}OnPlatformExtension Android="20">
									{{propertyElement}}
								</{{extensionPrefix}}OnPlatformExtension>
							</OnPlatformExtension.iOS>
						</OnPlatformExtension>
					</Label.FontSize>
				</Label>
			</ContentPage>
			""";

		const string code = """
			using Microsoft.Maui.Controls;
			using Microsoft.Maui.Controls.Xaml;

			namespace Test;

			[XamlProcessing(XamlInflator.SourceGen)]
			public partial class TestPage : ContentPage { }
			""";

		var (result, _) = RunGenerator(xaml, code, targetFramework: "net12.0-android");
		var diagnostic = Assert.Single(result.Diagnostics, d => d.Id == "MAUIG1001");
		Assert.Equal(Microsoft.CodeAnalysis.DiagnosticSeverity.Error, diagnostic.Severity);
		Assert.Contains("Use WinUI instead", diagnostic.GetMessage(), StringComparison.Ordinal);
	}

	[Fact]
	public void SimplificationAllowsCustomOnPlatformUwpAttachedProperty()
	{
		const string xaml = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             xmlns:local="clr-namespace:Test"
			             x:Class="Test.TestPage">
				<Label>
					<Label.FontSize>
						<OnPlatformExtension Android="20">
							<local:OnPlatformExtension.UWP>25</local:OnPlatformExtension.UWP>
						</OnPlatformExtension>
					</Label.FontSize>
				</Label>
			</ContentPage>
			""";

		const string code = """
			using Microsoft.Maui.Controls;
			using Microsoft.Maui.Controls.Xaml;

			namespace Test;

			public static class OnPlatformExtension
			{
				public static void SetUWP(Microsoft.Maui.Controls.Xaml.OnPlatformExtension target, double value) { }
			}

			[XamlProcessing(XamlInflator.SourceGen)]
			public partial class TestPage : ContentPage { }
			""";

		var (result, generated) = RunGenerator(xaml, code, targetFramework: "net12.0-android");
		Assert.Empty(result.Diagnostics);
		Assert.Contains("FontSize", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("CustomView", "")]
	[InlineData("OnPlatformExtension", "")]
	[InlineData("OnPlatformExtension", ": Microsoft.Maui.Controls.Xaml.OnPlatformExtension")]
	public void SimplificationAllowsOnPlatformValueOnCustomUwpProperty(string typeName, string baseType)
	{
		var xaml = $$"""
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             xmlns:local="clr-namespace:Test"
			             x:Class="Test.TestPage">
				<Label>
					<Label.BindingContext>
						<local:{{typeName}} UWP="{OnPlatform Android=25}" />
					</Label.BindingContext>
				</Label>
			</ContentPage>
			""";

		var code = $$"""
			using Microsoft.Maui.Controls;
			using Microsoft.Maui.Controls.Xaml;

			namespace Test;

			public class {{typeName}} {{baseType}}
			{
				public {{(baseType.Length == 0 ? "" : "new ")}}double UWP { get; set; }
			}

			[XamlProcessing(XamlInflator.SourceGen)]
			public partial class TestPage : ContentPage { }
			""";

		var (result, generated) = RunGenerator(xaml, code, targetFramework: "net12.0-android");
		Assert.Empty(result.Diagnostics);
		Assert.Contains(".UWP =", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void SimplifyOnPlatformMarkupExtension()
	{
		var xaml =
"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	x:Class="Test.TestPage">
    <ContentPage.Resources>
        <Style TargetType="Label" x:Key="style">
            <Setter Property="TextColor" Value="Pink " />
            <Setter Property="IsVisible" Value="{OnPlatform Android=True, iOS=False}" />
        </Style>
    </ContentPage.Resources>
</ContentPage>
""";

		var code =
"""
using System;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Xaml;

namespace Test;

[XamlProcessing(XamlInflator.SourceGen)]
public partial class TestPage : ContentPage
{
	public TestPage()
	{
		InitializeComponent();
	}
}
""";

		var testXamlFilePath = Path.Combine(Environment.CurrentDirectory, "Test.xaml");
		var expected = $$"""
//------------------------------------------------------------------------------
// <auto-generated>
//     This code was generated by a .NET MAUI source generator.
//
//     Changes to this file may cause incorrect behavior and will be lost if
//     the code is regenerated.
// </auto-generated>
//------------------------------------------------------------------------------
#nullable enable
#pragma warning disable CS0219 // Variable is assigned but its value is never used

namespace Test;

[global::System.CodeDom.Compiler.GeneratedCodeAttribute("Microsoft.Maui.Controls.SourceGen, Version=12.0.0.0, Culture=neutral, PublicKeyToken=null", "12.0.0.0")]
public partial class TestPage
{
	static global::System.Uri? __xamlSourceInfoUri;

	private partial void InitializeComponent()
	{
		// Fallback to Runtime inflation if the page was updated by HotReload
		static string? getPathForType(global::System.Type type)
		{
			var assembly = type.Assembly;
			foreach (var xria in global::System.Reflection.CustomAttributeExtensions.GetCustomAttributes<global::Microsoft.Maui.Controls.Xaml.XamlResourceIdAttribute>(assembly))
			{
				if (xria.Type == type)
					return xria.Path;
			}
			return null;
		}

		var rlr = global::Microsoft.Maui.Controls.Internals.ResourceLoader.ResourceProvider2?.Invoke(new global::Microsoft.Maui.Controls.Internals.ResourceLoader.ResourceLoadingQuery
		{
			AssemblyName = typeof(global::Test.TestPage).Assembly.GetName(),
			ResourcePath = getPathForType(typeof(global::Test.TestPage)),
			Instance = this,
		});

		if (rlr?.ResourceContent != null)
		{
			this.InitializeComponentRuntime();
			return;
		}

		var __root = this;
		global::Microsoft.Maui.VisualDiagnostics.RegisterSourceInfo(__root!, __xamlSourceInfoUri ??= new global::System.Uri(@"Test.xaml;assembly=SourceGeneratorDriver.Generated", global::System.UriKind.Relative), 2, 2);
#if !_MAUIXAML_SG_NAMESCOPE_DISABLE
		global::Microsoft.Maui.Controls.Internals.INameScope iNameScope = global::Microsoft.Maui.Controls.Internals.NameScope.GetNameScope(__root) ?? new global::Microsoft.Maui.Controls.Internals.NameScope();
#endif
#if !_MAUIXAML_SG_NAMESCOPE_DISABLE
		global::Microsoft.Maui.Controls.Internals.NameScope.SetNameScope(__root, iNameScope);
#endif
		__root.Resources.AddFactory("style", () =>
		{
			var style1 = new global::Microsoft.Maui.Controls.Style(typeof(global::Microsoft.Maui.Controls.Label));
			global::Microsoft.Maui.VisualDiagnostics.RegisterSourceInfo(style1!, __xamlSourceInfoUri ??= new global::System.Uri(@"Test.xaml;assembly=SourceGeneratorDriver.Generated", global::System.UriKind.Relative), 7, 10);
#if !_MAUIXAML_SG_NAMESCOPE_DISABLE
			global::Microsoft.Maui.Controls.Internals.INameScope iNameScope1 = new global::Microsoft.Maui.Controls.Internals.NameScope();
#endif
#if !_MAUIXAML_SG_NAMESCOPE_DISABLE
			global::Microsoft.Maui.Controls.Internals.INameScope iNameScope2 = new global::Microsoft.Maui.Controls.Internals.NameScope();
#endif
#if !_MAUIXAML_SG_NAMESCOPE_DISABLE
			global::Microsoft.Maui.Controls.Internals.INameScope iNameScope3 = new global::Microsoft.Maui.Controls.Internals.NameScope();
#endif
			var setter = new global::Microsoft.Maui.Controls.Setter {Property = global::Microsoft.Maui.Controls.Label.TextColorProperty, Value = global::Microsoft.Maui.Graphics.Colors.Pink};
			if (global::Microsoft.Maui.VisualDiagnostics.GetSourceInfo(setter!) == null)
				global::Microsoft.Maui.VisualDiagnostics.RegisterSourceInfo(setter!, __xamlSourceInfoUri ??= new global::System.Uri(@"Test.xaml;assembly=SourceGeneratorDriver.Generated", global::System.UriKind.Relative), 8, 14);
#line 8 "{{testXamlFilePath}}"
			((global::System.Collections.Generic.ICollection<global::Microsoft.Maui.Controls.Setter>)style1.Setters).Add((global::Microsoft.Maui.Controls.Setter)setter);
#line default
			var setter1 = new global::Microsoft.Maui.Controls.Setter {Property = global::Microsoft.Maui.Controls.VisualElement.IsVisibleProperty, Value = true};
			if (global::Microsoft.Maui.VisualDiagnostics.GetSourceInfo(setter1!) == null)
				global::Microsoft.Maui.VisualDiagnostics.RegisterSourceInfo(setter1!, __xamlSourceInfoUri ??= new global::System.Uri(@"Test.xaml;assembly=SourceGeneratorDriver.Generated", global::System.UriKind.Relative), 9, 14);
#line 9 "{{testXamlFilePath}}"
			((global::System.Collections.Generic.ICollection<global::Microsoft.Maui.Controls.Setter>)style1.Setters).Add((global::Microsoft.Maui.Controls.Setter)setter1);
#line default
			return style1;
		}, shared: true);
	}
}

""";

		var (result, generated) = RunGenerator(xaml, code, targetFramework: "net10.0-android");
		Assert.False(result.Diagnostics.Any());

		Assert.Equal(expected, generated, ignoreLineEndingDifferences: true);
	}

	[Fact]
	public void NonSimplifiedOnPlatformMarkupExtensionUsesPublicCustomPlatformProperties()
	{
		var xaml =
"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	x:Class="Test.TestPage">
	<Label Text="{OnPlatform Default=default, GTK=gtk, macOS=macos, WPF=wpf}" />
</ContentPage>
""";

		var code =
"""
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Xaml;

namespace Test;

[XamlProcessing(XamlInflator.SourceGen)]
public partial class TestPage : ContentPage
{
	public TestPage()
	{
		InitializeComponent();
	}
}
""";

		var (result, generated) = RunGenerator(xaml, code, targetFramework: "netstandard2.0");
		Assert.False(result.Diagnostics.Any());

		Assert.Contains("global::Microsoft.Maui.Controls.Xaml.OnPlatformExtension", generated, StringComparison.Ordinal);
		Assert.Matches(@"GTK\s*=\s*""gtk""", generated);
		Assert.Matches(@"macOS\s*=\s*""macos""", generated);
		Assert.Matches(@"WPF\s*=\s*""wpf""", generated);
		Assert.Contains("ProvideValue(xamlServiceProvider)", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void SimplifyOnPlatformElement()
	{
		// Issue #32521: OnPlatform elements should be simplified at compile time based on target framework
		var xaml =
"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	x:Class="Test.TestPage">
	<OnPlatform x:TypeArguments="View">
		<On Platform="Android">
			<Label x:Name="AndroidLabel" Text="Android Content" />
		</On>
		<On Platform="iOS">
			<Label x:Name="iOSLabel" Text="iOS Content" />
		</On>
	</OnPlatform>
</ContentPage>
""";

		var code =
"""
using System;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Xaml;

namespace Test;

[XamlProcessing(XamlInflator.SourceGen)]
public partial class TestPage : ContentPage
{
	public TestPage()
	{
		InitializeComponent();
	}
}
""";

		var (result, generated) = RunGenerator(xaml, code, targetFramework: "net10.0-android");
		Assert.False(result.Diagnostics.Any());

		// Should contain only Android label, not iOS label
		Assert.Contains("AndroidLabel", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("iOSLabel", generated, StringComparison.Ordinal);
		Assert.Contains("Android Content", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("iOS Content", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void SimplifyOnPlatformWithXKeyAndValueNodeWithoutTypeArguments()
	{
		// OnPlatform with x:Key but WITHOUT x:TypeArguments should NOT be simplified
		// when the target value is a ValueNode, because we don't know how to create the typed element
		var xaml =
"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	x:Class="Test.TestPage">
	<ContentPage.Resources>
		<OnPlatform x:Key="TestValue">
			<On Platform="Android" Value="10" />
			<On Platform="iOS" Value="20" />
		</OnPlatform>
	</ContentPage.Resources>
</ContentPage>
""";

		var code =
"""
using System;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Xaml;

namespace Test;

[XamlProcessing(XamlInflator.SourceGen)]
public partial class TestPage : ContentPage
{
	public TestPage()
	{
		InitializeComponent();
	}
}
""";

		var (result, generated) = RunGenerator(xaml, code, targetFramework: "net10.0-android");
		Assert.False(result.Diagnostics.Any());

		// OnPlatform should NOT be simplified because there's no x:TypeArguments and the target is a ValueNode
		Assert.Contains("OnPlatform", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void SimplifyOnPlatformWithXKeyAndXTypeArguments()
	{
		// OnPlatform with x:Key and x:TypeArguments should be simplified by creating a typed element
		// For example, OnPlatform with x:TypeArguments="Color" should become <Color x:Key="TestColor">Red</Color>
		var xaml =
"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	x:Class="Test.TestPage">
	<ContentPage.Resources>
		<OnPlatform x:Key="TestColor" x:TypeArguments="Color">
			<On Platform="Android" Value="Red" />
			<On Platform="iOS" Value="Blue" />
		</OnPlatform>
	</ContentPage.Resources>
	<Label Text="Test" TextColor="{StaticResource TestColor}" />
</ContentPage>
""";

		var code =
"""
using System;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Xaml;

namespace Test;

[XamlProcessing(XamlInflator.SourceGen)]
public partial class TestPage : ContentPage
{
	public TestPage()
	{
		InitializeComponent();
	}
}
""";

		var (result, generated) = RunGenerator(xaml, code, targetFramework: "net10.0-android");
		Assert.False(result.Diagnostics.Any());

		// OnPlatform SHOULD be simplified because x:TypeArguments tells us how to create a proper typed element
		Assert.DoesNotContain("OnPlatform", generated, StringComparison.Ordinal);
		Assert.Contains("TestColor", generated, StringComparison.Ordinal);
		// Should contain Red (Android), not Blue (iOS)
		Assert.Contains("Red", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("Blue", generated, StringComparison.Ordinal);

		// Verify the generated code creates a Color object directly
		Assert.Contains("Colors.Red", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void SimplifyOnPlatformWithXKeyAndElementNode()
	{
		// OnPlatform with x:Key should be simplified if the target value is an ElementNode
		// and the x:Key should be transferred to the replacement element
		var xaml =
"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	x:Class="Test.TestPage">
	<ContentPage.Resources>
		<OnPlatform x:Key="TestStyle" x:TypeArguments="Style">
			<On Platform="Android">
				<Style TargetType="Label">
					<Setter Property="TextColor" Value="Red" />
				</Style>
			</On>
			<On Platform="iOS">
				<Style TargetType="Label">
					<Setter Property="TextColor" Value="Blue" />
				</Style>
			</On>
		</OnPlatform>
	</ContentPage.Resources>
	<Label Text="Test" Style="{StaticResource TestStyle}" />
</ContentPage>
""";

		var code =
"""
using System;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Xaml;

namespace Test;

[XamlProcessing(XamlInflator.SourceGen)]
public partial class TestPage : ContentPage
{
	public TestPage()
	{
		InitializeComponent();
	}
}
""";

		var (result, generated) = RunGenerator(xaml, code, targetFramework: "net10.0-android");
		Assert.False(result.Diagnostics.Any());

		// OnPlatform should be simplified and the x:Key transferred to the Style element
		Assert.DoesNotContain("OnPlatform", generated, StringComparison.Ordinal);
		Assert.Contains("TestStyle", generated, StringComparison.Ordinal);
		// Should contain Android style (Red), not iOS style (Blue)
		Assert.Contains("Red", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("Blue", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void OnPlatformWithMissingTargetPlatformShouldUseDefault()
	{
		// Reproduces Bugzilla39636: When MacCatalyst is not defined in OnPlatform,
		// SourceGen should use default(T) instead of throwing an exception.
		// The SimplifyOnPlatformVisitor marks the node as IsOnPlatformDefaultValue,
		// and CreateValuesVisitor generates default(T) for it.
		var xaml =
"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	x:Class="Test.TestPage">
	<ContentPage.Resources>
		<OnPlatform x:Key="SizeMedium" x:TypeArguments="x:Double">
			<On Platform="iOS" Value="40"/>
			<On Platform="Android" Value="30"/>
			<On Platform="UWP" Value="60"/>
		</OnPlatform>
	</ContentPage.Resources>
	<Label Text="Test" WidthRequest="{StaticResource SizeMedium}" />
</ContentPage>
""";

		var code =
"""
using System;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Xaml;

namespace Test;

[XamlProcessing(XamlInflator.SourceGen)]
public partial class TestPage : ContentPage
{
	public TestPage()
	{
		InitializeComponent();
	}
}
""";

		// Test with MacCatalyst where platform is not defined
		var (result, generated) = RunGenerator(xaml, code, targetFramework: "net10.0-maccatalyst");
		
		// Should not have any errors (no TargetInvocationException)
		Assert.False(result.Diagnostics.Any(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error));
		
		// Should generate default(double) for the value since no matching platform
		// The generated code should include: double double0 = default;
		Assert.Contains("double double0 = default;", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void OnPlatformViewWithMissingTargetPlatformShouldNotEmitNullabilityWarnings()
	{
		var xaml =
"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	x:Class="Test.TestPage">
	<OnPlatform x:TypeArguments="View">
		<On Platform="WinUI">
			<Label Text="WinUI only" />
		</On>
	</OnPlatform>
</ContentPage>
""";

		var code =
"""
using System;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Xaml;

namespace Test;

[XamlProcessing(XamlInflator.SourceGen)]
public partial class TestPage : ContentPage
{
	public TestPage()
	{
		InitializeComponent();
	}
}
""";

		var (result, generated) = RunGenerator(xaml, code, targetFramework: "net10.0-android");

		Assert.DoesNotContain(result.Diagnostics, d => d.Id == "CS8600" || d.Id == "CS8602");
		Assert.Contains("global::Microsoft.Maui.Controls.View", generated, StringComparison.Ordinal);
		Assert.Contains("default!;", generated, StringComparison.Ordinal);
		Assert.DoesNotContain(".transientNamescope", generated, StringComparison.Ordinal);
	}
}
