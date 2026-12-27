using System;
using System.Linq;
using Xunit;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests;

public class AppThemeBinding : SourceGenXamlInitializeComponentTestBase
{
	[Theory]
	[InlineData("Text", "Default=Hello", "Default = \"Hello\"")]
	[InlineData("Opacity", "Light=0.5, Dark={x:Null}", "Light = 0.5D")]
	[InlineData("HorizontalTextAlignment", "Center", "Default = global::Microsoft.Maui.TextAlignment.Center")]
	[InlineData("Padding", "Default=8", "Default = new global::Microsoft.Maui.Thickness(")]
	[InlineData("Background", "Default=Red", "Default = new global::Microsoft.Maui.Controls.SolidColorBrush(")]
	public void CompileTimeThemeLiteralsDoNotCreateTheExtension(string property, string values, string expectedValue)
	{
		var xaml = $$"""
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.TestPage">
			    <Label {{property}}="{AppThemeBinding {{values}}}" />
			</ContentPage>
			""";
		const string code = """
			using Microsoft.Maui.Controls;
			namespace Test;
			public partial class TestPage : ContentPage { }
			""";

		var (result, generated) = RunGenerator(xaml, code, targetFramework: "net12.0");

		Assert.Empty(result.Diagnostics);
		Assert.Contains(expectedValue, generated, StringComparison.Ordinal);
		Assert.DoesNotContain("appThemeBindingExtension", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("netstandard2.0", false)]
	[InlineData("net12.0", true)]
	public void LiteralThemeBindingKeepsTheExtensionInFallbackModes(string targetFramework, bool enableIncrementalHotReload)
	{
		const string xaml = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.TestPage"
			             BackgroundColor="{AppThemeBinding Light=#F5F5F5}" />
			""";
		const string code = """
			using Microsoft.Maui.Controls;
			namespace Test;
			public partial class TestPage : ContentPage { }
			""";

		var (result, generated) = RunGenerator(xaml, code, targetFramework: targetFramework,
			enableIncrementalHotReload: enableIncrementalHotReload);

		Assert.Empty(result.Diagnostics);
		Assert.Contains("new global::Microsoft.Maui.Controls.Xaml.AppThemeBindingExtension()", generated, StringComparison.Ordinal);
		Assert.Contains("""appThemeBindingExtension.Light = "#F5F5F5";""", generated, StringComparison.Ordinal);
	}

	[Fact]
	public void ThemeBindingKeepsTheExtensionWhenOneLiteralNeedsRuntimeConversion()
	{
		const string xaml = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.TestPage"
			             Background="{AppThemeBinding Light=Red, Dark='linear-gradient(Blue, Black)'}" />
			""";
		const string code = """
			using Microsoft.Maui.Controls;
			namespace Test;
			public partial class TestPage : ContentPage { }
			""";

		var (result, generated) = RunGenerator(xaml, code, targetFramework: "net12.0");

		Assert.Empty(result.Diagnostics);
		Assert.Contains("new global::Microsoft.Maui.Controls.Xaml.AppThemeBindingExtension()", generated, StringComparison.Ordinal);
		Assert.Contains("new global::Microsoft.Maui.Controls.BrushTypeConverter()", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void NullAppThemeBinding_CreatesTheExtensionOnlyWithIncrementalHotReload(bool enableIncrementalHotReload)
	{
		const string xaml = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.TestPage"
			             BackgroundColor="{AppThemeBinding Default={x:Null}}" />
			""";
		const string code = """
			using Microsoft.Maui.Controls;

			namespace Test;

			public partial class TestPage : ContentPage { }
			""";

		var (result, generated) = RunGenerator(xaml, code, targetFramework: "net12.0",
			enableIncrementalHotReload: enableIncrementalHotReload);

		Assert.Empty(result.Diagnostics);
		Assert.NotNull(generated);
		const string extensionConstruction = "new global::Microsoft.Maui.Controls.Xaml.AppThemeBindingExtension()";
		if (enableIncrementalHotReload)
		{
			Assert.Contains(extensionConstruction, generated, StringComparison.Ordinal);
			Assert.Contains("appThemeBindingExtension.Default = ", generated, StringComparison.Ordinal);
		}
		else
		{
			Assert.DoesNotContain(extensionConstruction, generated, StringComparison.Ordinal);
		}
	}

	[Fact]
	public void AppThemeBindingWithLightAndDark()
	{
		var xaml =
"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	x:Class="Test.TestPage"
	BackgroundColor="{AppThemeBinding Light=White, Dark=Black}"/>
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

		var expected = """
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
		var appThemeBinding = new global::Microsoft.Maui.Controls.AppThemeBinding { Light = global::Microsoft.Maui.Graphics.Colors.White, Dark = global::Microsoft.Maui.Graphics.Colors.Black };
		if (global::Microsoft.Maui.VisualDiagnostics.GetSourceInfo(appThemeBinding!) == null)
			global::Microsoft.Maui.VisualDiagnostics.RegisterSourceInfo(appThemeBinding!, __xamlSourceInfoUri ??= new global::System.Uri(@"Test.xaml;assembly=SourceGeneratorDriver.Generated", global::System.UriKind.Relative), 6, 2);
		__root.SetBinding(global::Microsoft.Maui.Controls.VisualElement.BackgroundColorProperty, appThemeBinding);
	}
}

""";

		var (result, generated) = RunGenerator(xaml, code);
		Assert.False(result.Diagnostics.Any());
		Assert.Equal(expected, generated, ignoreLineEndingDifferences: true);
	}

	[Fact]
	public void AppThemeBindingWithDefault()
	{
		var xaml =
"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	x:Class="Test.TestPage"
	BackgroundColor="{AppThemeBinding Default=Gray, Dark=Black}"/>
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

		var expected = """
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
		var appThemeBinding = new global::Microsoft.Maui.Controls.AppThemeBinding { Dark = global::Microsoft.Maui.Graphics.Colors.Black, Default = global::Microsoft.Maui.Graphics.Colors.Gray };
		if (global::Microsoft.Maui.VisualDiagnostics.GetSourceInfo(appThemeBinding!) == null)
			global::Microsoft.Maui.VisualDiagnostics.RegisterSourceInfo(appThemeBinding!, __xamlSourceInfoUri ??= new global::System.Uri(@"Test.xaml;assembly=SourceGeneratorDriver.Generated", global::System.UriKind.Relative), 6, 2);
		__root.SetBinding(global::Microsoft.Maui.Controls.VisualElement.BackgroundColorProperty, appThemeBinding);
	}
}

""";

		var (result, generated) = RunGenerator(xaml, code);
		Assert.False(result.Diagnostics.Any());
		Assert.Equal(expected, generated, ignoreLineEndingDifferences: true);
	}

	[Fact]
	public void AppThemeBindingWithAllThree()
	{
		var xaml =
"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	x:Class="Test.TestPage"
	BackgroundColor="{AppThemeBinding Light=White, Dark=Black, Default=Gray}"/>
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

		var expected = """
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
		var appThemeBinding = new global::Microsoft.Maui.Controls.AppThemeBinding { Light = global::Microsoft.Maui.Graphics.Colors.White, Dark = global::Microsoft.Maui.Graphics.Colors.Black, Default = global::Microsoft.Maui.Graphics.Colors.Gray };
		if (global::Microsoft.Maui.VisualDiagnostics.GetSourceInfo(appThemeBinding!) == null)
			global::Microsoft.Maui.VisualDiagnostics.RegisterSourceInfo(appThemeBinding!, __xamlSourceInfoUri ??= new global::System.Uri(@"Test.xaml;assembly=SourceGeneratorDriver.Generated", global::System.UriKind.Relative), 6, 2);
		__root.SetBinding(global::Microsoft.Maui.Controls.VisualElement.BackgroundColorProperty, appThemeBinding);
	}
}

""";

		var (result, generated) = RunGenerator(xaml, code);
		Assert.False(result.Diagnostics.Any());
		Assert.Equal(expected, generated, ignoreLineEndingDifferences: true);
	}

	[Fact]
	public void AppThemeBindingWithPropertyElements()
	{
		var xaml =
"""
<?xml version="1.0" encoding="UTF-8"?>
<ContentPage
	xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
	xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
	x:Class="Test.TestPage">
	<Label>
		<Label.Background>
			<AppThemeBinding>
				<AppThemeBinding.Light>
					<SolidColorBrush Color="Red" />
				</AppThemeBinding.Light>
				<AppThemeBinding.Dark>
					<SolidColorBrush Color="Blue" />
				</AppThemeBinding.Dark>
				<AppThemeBinding.Default>
					<SolidColorBrush Color="Green" />
				</AppThemeBinding.Default>
			</AppThemeBinding>
		</Label.Background>
	</Label>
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

		var (result, generated) = RunGenerator(xaml, code);
		Assert.False(result.Diagnostics.Any());
		Assert.Contains("new global::Microsoft.Maui.Controls.AppThemeBinding { Light = solidColorBrush, Dark = solidColorBrush1, Default = solidColorBrush2 }", generated, StringComparison.Ordinal);
	}
}
