using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Maui.Controls.SourceGen;
using Xunit;

using static Microsoft.Maui.Controls.Xaml.UnitTests.SourceGen.SourceGeneratorDriver;

namespace Microsoft.Maui.Controls.Xaml.UnitTests.SourceGen;

// This collection is also used by the XAML Incremental Hot Reload test harness: it disables
// parallelization because XamlHotReloadState is a process-wide static cache keyed on
// (AssemblyName, TargetFramework, RelativePath). Running these tests concurrently with other
// tests touching the same cache keys would make the assertions flaky.
[Collection("XamlHotReloadTests")]
public class CodeBehindFieldStabilityTests : SourceGenTestsBase
{
	private record AdditionalXamlFile(string Path, string Content, bool EnableIncrementalHotReload = true, string? XamlHotReload = null)
		: AdditionalFile(Text: SourceGeneratorDriver.ToAdditionalText(Path, Content), Kind: "Xaml", RelativePath: Path, TargetPath: null, ManifestResourceName: null, TargetFramework: null, NoWarn: null, EnableIncrementalHotReload: EnableIncrementalHotReload, XamlHotReload: XamlHotReload);

	public CodeBehindFieldStabilityTests() => XamlHotReloadState.Reset();

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void DiscardedRun_DoesNotDetermineNewFieldType(bool discardLabelRun)
	{
		const string codeBehind = """
			namespace Test;

			public partial class DiscardedField : Microsoft.Maui.Controls.ContentPage
			{
				public DiscardedField() => InitializeComponent();
			}
			""";
		const string baselineXaml = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.DiscardedField">
				<VerticalStackLayout />
			</ContentPage>
			""";
		var baselineFile = new AdditionalXamlFile("DiscardedField.xaml", baselineXaml);
		var discardedFile = new AdditionalXamlFile(baselineFile.Path,
			baselineXaml.Replace("<VerticalStackLayout />", """<Label x:Name="choice" />""", StringComparison.Ordinal));
		var appliedFile = new AdditionalXamlFile(baselineFile.Path,
			baselineXaml.Replace("<VerticalStackLayout />", """<Button x:Name="choice" />""", StringComparison.Ordinal));
		var compilation = CreateMauiCompilation().AddSyntaxTrees(
			CSharpSyntaxTree.ParseText(codeBehind, cancellationToken: TestContext.Current.CancellationToken));

		RunGeneratorWithChanges<XamlGenerator>(compilation, ApplyChanges, baselineFile);

		(GeneratorDriver, Compilation) ApplyChanges(GeneratorDriver driver, Compilation currentCompilation)
		{
			if (discardLabelRun)
			{
				_ = driver.ReplaceAdditionalText(baselineFile.Text, discardedFile.Text)
					.RunGeneratorsAndUpdateCompilation(currentCompilation, out var discardedCompilation, out var discardedDiagnostics,
						cancellationToken: TestContext.Current.CancellationToken);
				AssertNoErrors(discardedDiagnostics, discardedCompilation);
				Assert.DoesNotContain(discardedCompilation.GetDiagnostics(), diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
			}

			var appliedCompilation = currentCompilation.AddSyntaxTrees(CSharpSyntaxTree.ParseText("""
				namespace Test;
				public partial class DiscardedField
				{
					public Microsoft.Maui.Controls.Button Choice => choice;
				}
				""", cancellationToken: TestContext.Current.CancellationToken));
			driver = driver.ReplaceAdditionalText(baselineFile.Text, appliedFile.Text)
				.RunGeneratorsAndUpdateCompilation(appliedCompilation, out var outputCompilation, out var diagnostics,
					cancellationToken: TestContext.Current.CancellationToken);

			AssertNoErrors(diagnostics, outputCompilation);
			using var stream = new MemoryStream();
			var emit = outputCompilation.Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
			Assert.True(emit.Success, string.Join("\n", emit.Diagnostics.Select(diagnostic => diagnostic.ToString())));
			Assert.Contains("Microsoft.Maui.Controls.Button choice", GetCbOutput(driver.GetRunResult()), StringComparison.Ordinal);

			var pageType = Assembly.Load(stream.ToArray()).GetType("Test.DiscardedField", throwOnError: true)!;
			var page = Assert.IsAssignableFrom<ContentPage>(Activator.CreateInstance(pageType));
			var button = Assert.IsType<Button>(page.Content);
			Assert.Same(button, pageType.GetProperty("Choice")!.GetValue(page));
			return (driver, appliedCompilation);
		}
	}

	// Regression test for https://github.com/dotnet/maui/issues/38993:
	// renaming x:Name during a live Hot Reload session must not remove the previously generated
	// field, or Roslyn's EnC analyzer reports ENC0020 ("Renaming field 'x' requires restarting
	// the application") even though the user never renamed a C# field directly.
	[Fact]
	public void RenamingXName_PreservesOriginalGeneratedField()
	{
		const string xamlV1 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.RenamingXName_PreservesOriginalGeneratedField">
				<Label x:Name="count" Text="0" />
			</ContentPage>
			""";
		const string xamlV2 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.RenamingXName_PreservesOriginalGeneratedField">
				<Label x:Name="total" Text="0" />
			</ContentPage>
			""";

		var xamlFile = new AdditionalXamlFile("RenamingXName_PreservesOriginalGeneratedField.xaml", xamlV1);
		var compilation = CreateMauiCompilation();
		var result = RunGeneratorWithChanges<XamlGenerator>(compilation, ApplyChanges, xamlFile);

		var output1 = GetCbOutput(result.result1);
		var output2 = GetCbOutput(result.result2);

		Assert.Contains("Microsoft.Maui.Controls.Label count", output1, StringComparison.Ordinal);

		// The field generated for the original name must still be declared after the rename:
		// removing it is what makes Roslyn's EnC engine see a field deletion/rename.
		Assert.Contains("count", output2, StringComparison.Ordinal);
		// And the newly-named field must be added alongside it (additive-only change).
		Assert.Contains("Microsoft.Maui.Controls.Label total", output2, StringComparison.Ordinal);

		(GeneratorDriver, Compilation) ApplyChanges(GeneratorDriver driver, Compilation compilation)
		{
			var newXamlFile = new AdditionalXamlFile(xamlFile.Path, xamlV2);
			driver = driver.ReplaceAdditionalText(xamlFile.Text, newXamlFile.Text);
			return (driver, compilation);
		}
	}

	// A removed field must not disappear either: removing an x:Name altogether is the same
	// "field deletion" shape from Roslyn's point of view as a rename.
	[Fact]
	public void RemovingXName_PreservesOriginalGeneratedField()
	{
		const string xamlV1 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.RemovingXName_PreservesOriginalGeneratedField">
				<Label x:Name="count" Text="0" />
			</ContentPage>
			""";
		const string xamlV2 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.RemovingXName_PreservesOriginalGeneratedField">
				<Label Text="0" />
			</ContentPage>
			""";

		var xamlFile = new AdditionalXamlFile("RemovingXName_PreservesOriginalGeneratedField.xaml", xamlV1);
		var compilation = CreateMauiCompilation();
		var result = RunGeneratorWithChanges<XamlGenerator>(compilation, ApplyChanges, xamlFile);

		var output2 = GetCbOutput(result.result2);

		Assert.Contains("count", output2, StringComparison.Ordinal);

		(GeneratorDriver, Compilation) ApplyChanges(GeneratorDriver driver, Compilation compilation)
		{
			var newXamlFile = new AdditionalXamlFile(xamlFile.Path, xamlV2);
			driver = driver.ReplaceAdditionalText(xamlFile.Text, newXamlFile.Text);
			return (driver, compilation);
		}
	}

	[Fact]
	public void WhitespaceInXName_IsTrimmedBeforeFieldReconciliation()
	{
		const string codeBehind = """
			using Microsoft.Maui.Controls;
			using Microsoft.Maui.Controls.Xaml;

			namespace Test;

			[XamlProcessing(XamlInflator.SourceGen)]
			public partial class WhitespaceInXName_IsTrimmedBeforeFieldReconciliation : ContentPage
			{
				public WhitespaceInXName_IsTrimmedBeforeFieldReconciliation() => InitializeComponent();
				public Label NamedLabel => label0;
			}
			""";
		const string xamlV1 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.WhitespaceInXName_IsTrimmedBeforeFieldReconciliation">
				<Label x:Name=" label0" />
			</ContentPage>
			""";
		const string xamlV2 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.WhitespaceInXName_IsTrimmedBeforeFieldReconciliation">
				<Label x:Name="
					label0" />
			</ContentPage>
			""";

		var xamlFile = new AdditionalXamlFile("WhitespaceInXName_IsTrimmedBeforeFieldReconciliation.xaml", xamlV1);
		var compilation = CreateMauiCompilation().AddSyntaxTrees(CSharpSyntaxTree.ParseText(codeBehind, cancellationToken: TestContext.Current.CancellationToken));
		var (_, result, updatedCompilation, diagnostics) = RunGeneratorWithChangesAndUpdateCompilation<XamlGenerator>(compilation, ApplyChanges, xamlFile);

		AssertNoErrors(diagnostics, updatedCompilation);
		Assert.Contains("Microsoft.Maui.Controls.Label label0", GetCbOutput(result), StringComparison.Ordinal);

		(GeneratorDriver, Compilation) ApplyChanges(GeneratorDriver driver, Compilation currentCompilation)
		{
			var newXamlFile = new AdditionalXamlFile(xamlFile.Path, xamlV2);
			return (driver.ReplaceAdditionalText(xamlFile.Text, newXamlFile.Text), currentCompilation);
		}
	}

	// With incremental Hot Reload, the InitializeComponentRuntime fallback is only generated when
	// the IDE uses legacy XAML Hot Reload (MauiXamlHotReload=Legacy).
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void RuntimeInflation_PreservesXNameWhitespaceInNameScopeLookup(bool enableIncrementalHotReload)
	{
		var xamlHotReload = enableIncrementalHotReload ? "Legacy" : null;
		const string codeBehind = """
			using Microsoft.Maui.Controls;
			using Microsoft.Maui.Controls.Xaml;

			namespace Test;

			[XamlProcessing(XamlInflator.Runtime)]
			public partial class RuntimeXNameWhitespace : ContentPage
			{
				public RuntimeXNameWhitespace() => InitializeComponent();
			}
			""";
		const string xamlV1 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.RuntimeXNameWhitespace">
				<Label x:Name=" label0 " />
			</ContentPage>
			""";
		const string xamlV2 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.RuntimeXNameWhitespace">
				<Label x:Name="  label0  " />
			</ContentPage>
			""";

		var xamlFile = new AdditionalXamlFile("RuntimeXNameWhitespace.xaml", xamlV1, enableIncrementalHotReload);
		var compilation = CreateMauiCompilation().AddSyntaxTrees(CSharpSyntaxTree.ParseText(codeBehind, cancellationToken: TestContext.Current.CancellationToken));
		var (_, result, updatedCompilation, diagnostics) = RunGeneratorWithChangesAndUpdateCompilation<XamlGenerator>(compilation, ApplyChanges, xamlFile);
		var output = GetCbOutput(result);

		AssertNoErrors(diagnostics, updatedCompilation);
		Assert.Contains("Label label0;", output, StringComparison.Ordinal);
		Assert.Contains("FindByName<global::Microsoft.Maui.Controls.Label>(this, \"  label0  \")", output, StringComparison.Ordinal);

		(GeneratorDriver, Compilation) ApplyChanges(GeneratorDriver driver, Compilation currentCompilation)
		{
			var newXamlFile = new AdditionalXamlFile(xamlFile.Path, xamlV2, enableIncrementalHotReload, xamlHotReload);
			return (driver.ReplaceAdditionalText(xamlFile.Text, newXamlFile.Text), currentCompilation);
		}
	}

	// Reusing a previously-generated field name for an incompatible element type uses the current
	// element type: the previous type may come from a run that never reached the app (#41442), and if
	// it did, the type change is reported as a regular EnC rude edit.
	[Fact]
	public void ReusingXNameWithIncompatibleType_UsesCurrentFieldType()
	{
		const string xamlV1 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.ReusingXNameWithIncompatibleType">
				<Label x:Name="NamedElement" />
			</ContentPage>
			""";
		const string xamlV2 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.ReusingXNameWithIncompatibleType">
				<Button x:Name="NamedElement" />
			</ContentPage>
			""";

		var xamlFile = new AdditionalXamlFile("ReusingXNameWithIncompatibleType.xaml", xamlV1);
		var compilation = CreateMauiCompilation();
		var result = RunGeneratorWithChanges<XamlGenerator>(compilation, ApplyChanges, xamlFile);

		var output2 = GetCbOutput(result.result2);

		Assert.Contains("Microsoft.Maui.Controls.Button NamedElement", output2, StringComparison.Ordinal);
		Assert.DoesNotContain("Microsoft.Maui.Controls.Label NamedElement", output2, StringComparison.Ordinal);

		(GeneratorDriver, Compilation) ApplyChanges(GeneratorDriver driver, Compilation compilation)
		{
			var newXamlFile = new AdditionalXamlFile(xamlFile.Path, xamlV2);
			driver = driver.ReplaceAdditionalText(xamlFile.Text, newXamlFile.Text);
			return (driver, compilation);
		}
	}

	// Reusing an x:Name on a type that's assignable to the originally-generated field's type (e.g.
	// a derived control) must keep the field assigned - not ghosted - since reassigning it is safe
	// and compiles fine. This exercises symbol-based compatibility against the post-code-behind
	// compilation and validates the regenerated code against a live Compilation, so a regression in
	// either the CB reconciliation or the IC assignment-skip guard would surface as a real
	// compilation error or a wrongly-skipped assignment, not just a text mismatch.
	[Fact]
	public void ReusingXNameWithAssignableDerivedType_KeepsFieldAssigned_AndGeneratedCodeCompiles()
	{
		const string codeBehind = """
			using Microsoft.Maui.Controls;
			using Microsoft.Maui.Controls.Xaml;

			namespace Test;

			[XamlProcessing(XamlInflator.SourceGen)]
			public partial class ReusingXNameWithAssignableDerivedType : ContentPage
			{
				public ReusingXNameWithAssignableDerivedType()
				{
					InitializeComponent();
				}
			}

			public class MyLabel : Label
			{
			}
			""";
		const string xamlV1 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             xmlns:local="clr-namespace:Test"
			             x:Class="Test.ReusingXNameWithAssignableDerivedType">
				<Label x:Name="NamedElement" />
			</ContentPage>
			""";
		const string xamlV2 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             xmlns:local="clr-namespace:Test"
			             x:Class="Test.ReusingXNameWithAssignableDerivedType">
				<local:MyLabel x:Name="NamedElement" />
			</ContentPage>
			""";

		var xamlFile = new AdditionalXamlFile("ReusingXNameWithAssignableDerivedType.xaml", xamlV1);
		var compilation = CreateMauiCompilation().AddSyntaxTrees(CSharpSyntaxTree.ParseText(codeBehind, cancellationToken: TestContext.Current.CancellationToken));

		var (_, _, updatedCompilation2, diagnostics2) = RunGeneratorWithChangesAndUpdateCompilation<XamlGenerator>(compilation, ApplyChanges, xamlFile);

		AssertNoErrors(diagnostics2, updatedCompilation2);

		var icOutput2 = GetIcOutput(updatedCompilation2);
		Assert.Contains("this.NamedElement = ", icOutput2, StringComparison.Ordinal);

		(GeneratorDriver, Compilation) ApplyChanges(GeneratorDriver driver, Compilation compilation)
		{
			var newXamlFile = new AdditionalXamlFile(xamlFile.Path, xamlV2);
			driver = driver.ReplaceAdditionalText(xamlFile.Text, newXamlFile.Text);
			return (driver, compilation);
		}
	}

	// Strengthens ReusingXNameWithIncompatibleType_UsesCurrentFieldType: validates the regenerated
	// code against a real Compilation, with the retyped field assigned.
	[Fact]
	public void ReusingXNameWithIncompatibleType_AssignsField_AndGeneratedCodeCompiles()
	{
		const string codeBehind = """
			using Microsoft.Maui.Controls;
			using Microsoft.Maui.Controls.Xaml;

			namespace Test;

			[XamlProcessing(XamlInflator.SourceGen)]
			public partial class ReusingXNameWithIncompatibleType_Compiles : ContentPage
			{
				public ReusingXNameWithIncompatibleType_Compiles()
				{
					InitializeComponent();
				}
			}
			""";
		const string xamlV1 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.ReusingXNameWithIncompatibleType_Compiles">
				<Label x:Name="NamedElement" />
			</ContentPage>
			""";
		const string xamlV2 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.ReusingXNameWithIncompatibleType_Compiles">
				<Button x:Name="NamedElement" />
			</ContentPage>
			""";

		var xamlFile = new AdditionalXamlFile("ReusingXNameWithIncompatibleType_Compiles.xaml", xamlV1);
		var compilation = CreateMauiCompilation().AddSyntaxTrees(CSharpSyntaxTree.ParseText(codeBehind, cancellationToken: TestContext.Current.CancellationToken));

		var (_, _, updatedCompilation2, diagnostics2) = RunGeneratorWithChangesAndUpdateCompilation<XamlGenerator>(compilation, ApplyChanges, xamlFile);

		AssertNoErrors(diagnostics2, updatedCompilation2);

		var icOutput2 = GetIcOutput(updatedCompilation2);
		Assert.Contains("this.NamedElement = ", icOutput2, StringComparison.Ordinal);

		(GeneratorDriver, Compilation) ApplyChanges(GeneratorDriver driver, Compilation compilation)
		{
			var newXamlFile = new AdditionalXamlFile(xamlFile.Path, xamlV2);
			driver = driver.ReplaceAdditionalText(xamlFile.Text, newXamlFile.Text);
			return (driver, compilation);
		}
	}

	// Regression test for the fresh-session cache leak flagged in PR #39281 review: XamlHotReloadState
	// is a process-wide static cache that can outlive any single build in a long-lived build-server
	// host (e.g. VBCSCompiler). Unlike every other test in this class - which reuses the SAME
	// GeneratorDriver/generator instance across edits via RunGeneratorWithChanges, exactly like a live
	// Hot Reload sequence does - this test makes two independent RunGenerator<T> calls (each creating
	// its own fresh XamlGenerator/driver, like two unrelated `dotnet build` invocations) against the
	// SAME file path, and deliberately does NOT call XamlHotReloadState.Reset() in between. A field
	// unique to the first build must not survive as a ghost field in the unrelated second build.
	[Fact]
	public void FreshGeneratorSession_DoesNotReuseAccumulatedFieldsFromPreviousSession()
	{
		const string xamlV1 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.FreshGeneratorSession">
				<VerticalStackLayout>
					<Label x:Name="NamedElement" />
					<Label x:Name="FirstBuildOnly" />
				</VerticalStackLayout>
			</ContentPage>
			""";
		const string xamlV2 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.FreshGeneratorSession">
				<Button x:Name="NamedElement" />
			</ContentPage>
			""";

		var compilation = CreateMauiCompilation();

		// "Build 1": establishes the accumulated fields in the static cache.
		var file1 = new AdditionalXamlFile("FreshGeneratorSession.xaml", xamlV1);
		var result1 = RunGenerator<XamlGenerator>(compilation, file1);
		Assert.Contains("Microsoft.Maui.Controls.Label FirstBuildOnly", GetCbOutput(result1), StringComparison.Ordinal);

		// "Build 2": a brand-new generator/driver for the SAME file path - not a continuation of
		// build 1 (no Reset() either, so the static cache is still populated from build 1, exactly
		// as it would be in a long-lived build-server process).
		var file2 = new AdditionalXamlFile("FreshGeneratorSession.xaml", xamlV2);
		var result2 = RunGenerator<XamlGenerator>(compilation, file2);

		var cbOutput2 = GetCbOutput(result2);
		Assert.Contains("Microsoft.Maui.Controls.Button NamedElement", cbOutput2, StringComparison.Ordinal);
		Assert.DoesNotContain("Microsoft.Maui.Controls.Label NamedElement", cbOutput2, StringComparison.Ordinal);
		Assert.DoesNotContain("FirstBuildOnly", cbOutput2, StringComparison.Ordinal);

		var icOutput2 = GetIcOutputFromResult(result2);
		Assert.Contains("this.NamedElement = ", icOutput2, StringComparison.Ordinal);
	}

	// Regression test for overlapping drivers sharing the same cache key. A single history/token
	// slot per file lets driver B overwrite driver A's accumulated fields even when both tokens are
	// driver-scoped. Histories must be partitioned by the live driver token as well as the file key.
	[Fact]
	public void OverlappingDriverWithSameCacheKey_DoesNotInvalidateLiveDriversAccumulatedFields()
	{
		const string xamlV1 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.InterleavedDriverSession">
				<Label x:Name="count" Text="0" />
			</ContentPage>
			""";
		const string xamlV2 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.InterleavedDriverSession">
				<Label x:Name="total" Text="0" />
			</ContentPage>
			""";

		var xamlFile = new AdditionalXamlFile("InterleavedDriverSession.xaml", xamlV1);
		var compilation = CreateMauiCompilation();

		// Driver A is kept alive and reused across two generations below, simulating a live
		// Hot Reload edit sequence. In between those two generations, an independent driver B
		// runs a one-shot build using the exact same assembly/TFM/file cache key - simulating an
		// overlapping build of the same project - which must not disturb driver A's session.
		var result = RunGeneratorWithChanges<XamlGenerator>(compilation, ApplyChanges, xamlFile);

		var output1 = GetCbOutput(result.result1);
		var output2 = GetCbOutput(result.result2);

		Assert.Contains("Microsoft.Maui.Controls.Label count", output1, StringComparison.Ordinal);

		// Driver A's rename must still be seen as additive - the original field preserved - even
		// though driver B wrote the same cache key between driver A's two generations.
		Assert.Contains("count", output2, StringComparison.Ordinal);
		Assert.Contains("Microsoft.Maui.Controls.Label total", output2, StringComparison.Ordinal);

		(GeneratorDriver, Compilation) ApplyChanges(GeneratorDriver driver, Compilation comp)
		{
			// Driver B writes its own history under the exact same cache key. A cache with one
			// token/history slot per file loses driver A's history here; histories partitioned
			// by the live driver token keep both independently.
			var overlappingFile = new AdditionalXamlFile(xamlFile.Path, xamlV1);
			RunGenerator<XamlGenerator>(CreateMauiCompilation(), overlappingFile);

			var newXamlFile = new AdditionalXamlFile(xamlFile.Path, xamlV2);
			driver = driver.ReplaceAdditionalText(xamlFile.Text, newXamlFile.Text);
			return (driver, comp);
		}
	}

	[Fact]
	public void TransientUnresolvedType_DoesNotPoisonFieldHistory()
	{
		const string codeBehind = """
			using Microsoft.Maui.Controls;
			using Microsoft.Maui.Controls.Xaml;

			namespace Test;

			[XamlProcessing(XamlInflator.SourceGen)]
			public partial class TransientUnresolvedType : ContentPage
			{
				public TransientUnresolvedType() => InitializeComponent();
			}
			""";
		const string xamlV1 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.TransientUnresolvedType">
				<Label x:Name="count" />
			</ContentPage>
			""";
		const string xamlV2 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.TransientUnresolvedType">
				<Labl x:Name="newField" />
			</ContentPage>
			""";
		const string xamlV3 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.TransientUnresolvedType">
				<Label x:Name="newField" />
			</ContentPage>
			""";

		var compilation = CreateMauiCompilation().AddSyntaxTrees(CSharpSyntaxTree.ParseText(codeBehind, cancellationToken: TestContext.Current.CancellationToken));
		var results = RunThreeGenerations(compilation, "TransientUnresolvedType.xaml", xamlV1, xamlV2, xamlV3);

		var invalidOutput = GetCbOutput(results.result2);
		Assert.DoesNotContain("private  newField", invalidOutput, StringComparison.Ordinal);

		var correctedOutput = GetCbOutput(results.result3);
		Assert.Contains("Microsoft.Maui.Controls.Label count", correctedOutput, StringComparison.Ordinal);
		Assert.Contains("Microsoft.Maui.Controls.Label newField", correctedOutput, StringComparison.Ordinal);
	}

	[Fact]
	public void TransientEmptyXName_DoesNotGenerateOrPersistMalformedField()
	{
		const string xamlV1 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.TransientEmptyXName">
				<Label x:Name="count" />
			</ContentPage>
			""";
		const string xamlV2 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.TransientEmptyXName">
				<Label x:Name="" />
			</ContentPage>
			""";
		const string xamlV3 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.TransientEmptyXName">
				<Label x:Name="total" />
			</ContentPage>
			""";

		var results = RunThreeGenerations(CreateMauiCompilation(), "TransientEmptyXName.xaml", xamlV1, xamlV2, xamlV3);

		Assert.DoesNotContain("Label  =", GetCbOutput(results.result2), StringComparison.Ordinal);
		var correctedOutput = GetCbOutput(results.result3);
		Assert.Contains("Microsoft.Maui.Controls.Label count", correctedOutput, StringComparison.Ordinal);
		Assert.Contains("Microsoft.Maui.Controls.Label total", correctedOutput, StringComparison.Ordinal);
	}

	[Fact]
	public void FreshGeneratorSession_DoesNotReusePreviousXamlPatchState()
	{
		const string xamlV1 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.FreshPatchSession">
				<Label Text="First" />
			</ContentPage>
			""";
		const string xamlV2 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.FreshPatchSession">
				<Label Text="Second" />
			</ContentPage>
			""";

		var compilation = CreateMauiCompilation();
		RunGenerator<XamlGenerator>(compilation, new AdditionalXamlFile("FreshPatchSession.xaml", xamlV1));

		var freshResult = RunGenerator<XamlGenerator>(compilation, new AdditionalXamlFile("FreshPatchSession.xaml", xamlV2));
		var updateComponent = GetUcOutputFromResult(freshResult);

		Assert.DoesNotContain("\"Second\"", updateComponent, StringComparison.Ordinal);
	}

	[Fact]
	public void RenamedXName_IsAssignedByUpdateComponent()
	{
		const string xamlV1 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.RenamedXNameUpdateComponent">
				<VerticalStackLayout>
					<Label x:Name="count" />
				</VerticalStackLayout>
			</ContentPage>
			""";
		const string xamlV2 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.RenamedXNameUpdateComponent">
				<VerticalStackLayout>
					<Label x:Name="total" />
				</VerticalStackLayout>
			</ContentPage>
			""";

		var xamlFile = new AdditionalXamlFile("RenamedXNameUpdateComponent.xaml", xamlV1);
		var result = RunGeneratorWithChanges<XamlGenerator>(CreateMauiCompilation(), ApplyChanges, xamlFile);

		Assert.Contains("this.total =", GetUcOutputFromResult(result.result2), StringComparison.Ordinal);

		(GeneratorDriver, Compilation) ApplyChanges(GeneratorDriver driver, Compilation compilation)
		{
			var newXamlFile = new AdditionalXamlFile(xamlFile.Path, xamlV2);
			return (driver.ReplaceAdditionalText(xamlFile.Text, newXamlFile.Text), compilation);
		}
	}

	[Fact]
	public void ConstructedGenericDerivedType_RemainsAssigned()
	{
		const string codeBehind = """
			using Microsoft.Maui.Controls;
			using Microsoft.Maui.Controls.Xaml;

			namespace Test;

			[XamlProcessing(XamlInflator.SourceGen)]
			public partial class ConstructedGenericDerivedType : ContentPage
			{
				public ConstructedGenericDerivedType() => InitializeComponent();
			}

			public class GenericView<T> : ContentView
			{
			}
			""";
		const string xamlV1 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.ConstructedGenericDerivedType">
				<ContentView x:Name="card" />
			</ContentPage>
			""";
		const string xamlV2 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             xmlns:local="clr-namespace:Test"
			             x:Class="Test.ConstructedGenericDerivedType">
				<local:GenericView x:TypeArguments="x:String" x:Name="card" />
			</ContentPage>
			""";

		var xamlFile = new AdditionalXamlFile("ConstructedGenericDerivedType.xaml", xamlV1);
		var compilation = CreateMauiCompilation().AddSyntaxTrees(CSharpSyntaxTree.ParseText(codeBehind, cancellationToken: TestContext.Current.CancellationToken));
		var (_, _, updatedCompilation, diagnostics) = RunGeneratorWithChangesAndUpdateCompilation<XamlGenerator>(compilation, ApplyChanges, xamlFile);

		AssertNoErrors(diagnostics, updatedCompilation);
		Assert.Contains("this.card = ", GetIcOutput(updatedCompilation), StringComparison.Ordinal);

		(GeneratorDriver, Compilation) ApplyChanges(GeneratorDriver driver, Compilation currentCompilation)
		{
			var newXamlFile = new AdditionalXamlFile(xamlFile.Path, xamlV2);
			return (driver.ReplaceAdditionalText(xamlFile.Text, newXamlFile.Text), currentCompilation);
		}
	}

	[Fact]
	public void XamlGeneratedDerivedType_RemainsAssigned()
	{
		const string codeBehind = """
			using Microsoft.Maui.Controls;
			using Microsoft.Maui.Controls.Xaml;

			namespace Test;

			[XamlProcessing(XamlInflator.SourceGen)]
			public partial class XamlGeneratedDerivedType : ContentPage
			{
				public XamlGeneratedDerivedType() => InitializeComponent();
			}

			public partial class MyCard
			{
			}
			""";
		const string pageV1 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.XamlGeneratedDerivedType">
				<ContentView x:Name="card" />
			</ContentPage>
			""";
		const string pageV2 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             xmlns:local="clr-namespace:Test"
			             x:Class="Test.XamlGeneratedDerivedType">
				<local:MyCard x:Name="card" />
			</ContentPage>
			""";
		const string cardXaml = """
			<ContentView xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.MyCard" />
			""";

		var pageFile = new AdditionalXamlFile("XamlGeneratedDerivedType.xaml", pageV1);
		var cardFile = new AdditionalXamlFile("MyCard.xaml", cardXaml);
		var compilation = CreateMauiCompilation().AddSyntaxTrees(CSharpSyntaxTree.ParseText(codeBehind, cancellationToken: TestContext.Current.CancellationToken));
		var (_, _, updatedCompilation, diagnostics) = RunGeneratorWithChangesAndUpdateCompilation<XamlGenerator>(compilation, ApplyChanges, pageFile, cardFile);

		AssertNoErrors(diagnostics, updatedCompilation);
		Assert.Contains("this.card = ", GetIcOutput(updatedCompilation), StringComparison.Ordinal);

		(GeneratorDriver, Compilation) ApplyChanges(GeneratorDriver driver, Compilation currentCompilation)
		{
			var newPageFile = new AdditionalXamlFile(pageFile.Path, pageV2);
			return (driver.ReplaceAdditionalText(pageFile.Text, newPageFile.Text), currentCompilation);
		}
	}

	[Fact]
	public void ReusingObjectFieldWithValueType_UsesImplicitBoxingAssignment()
	{
		const string codeBehind = """
			using Microsoft.Maui.Controls;
			using Microsoft.Maui.Controls.Xaml;

			namespace Test;

			[XamlProcessing(XamlInflator.SourceGen)]
			public partial class ReusingObjectFieldWithValueType : ContentPage
			{
				public ReusingObjectFieldWithValueType() => InitializeComponent();
			}
			""";
		const string xamlV1 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.ReusingObjectFieldWithValueType">
				<ContentPage.Resources>
					<x:Object x:Key="value" x:Name="value" />
				</ContentPage.Resources>
			</ContentPage>
			""";
		const string xamlV2 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.ReusingObjectFieldWithValueType">
				<ContentPage.Resources>
					<x:Int32 x:Key="value" x:Name="value">42</x:Int32>
				</ContentPage.Resources>
			</ContentPage>
			""";

		var xamlFile = new AdditionalXamlFile("ReusingObjectFieldWithValueType.xaml", xamlV1);
		var compilation = CreateMauiCompilation().AddSyntaxTrees(CSharpSyntaxTree.ParseText(codeBehind, cancellationToken: TestContext.Current.CancellationToken));
		var (_, _, updatedCompilation, diagnostics) = RunGeneratorWithChangesAndUpdateCompilation<XamlGenerator>(compilation, ApplyChanges, xamlFile);

		AssertNoErrors(diagnostics, updatedCompilation);
		Assert.Contains("this.value = ", GetIcOutput(updatedCompilation), StringComparison.Ordinal);

		(GeneratorDriver, Compilation) ApplyChanges(GeneratorDriver driver, Compilation currentCompilation)
		{
			var newXamlFile = new AdditionalXamlFile(xamlFile.Path, xamlV2);
			return (driver.ReplaceAdditionalText(xamlFile.Text, newXamlFile.Text), currentCompilation);
		}
	}

	// The root x:Name field is typed as the x:Class (#41391); Hot Reload must assign it using that type.
	[Fact]
	public void RenamingRootXName_AssignsXClassTypedField_AndGeneratedCodeCompiles()
	{
		const string codeBehind = """
			using Microsoft.Maui.Controls;
			using Microsoft.Maui.Controls.Xaml;

			namespace Test;

			[XamlProcessing(XamlInflator.SourceGen)]
			public partial class RenamingRootXName : ContentPage
			{
				public RenamingRootXName() => InitializeComponent();
			}
			""";
		const string xamlV1 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.RenamingRootXName"
			             x:Name="Root">
				<Label />
			</ContentPage>
			""";
		const string xamlV2 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.RenamingRootXName"
			             x:Name="NewRoot">
				<Label />
			</ContentPage>
			""";

		var xamlFile = new AdditionalXamlFile("RenamingRootXName.xaml", xamlV1);
		var compilation = CreateMauiCompilation().AddSyntaxTrees(CSharpSyntaxTree.ParseText(codeBehind, cancellationToken: TestContext.Current.CancellationToken));

		var (_, result2, updatedCompilation2, diagnostics2) = RunGeneratorWithChangesAndUpdateCompilation<XamlGenerator>(compilation, ApplyChanges, xamlFile);

		AssertNoErrors(diagnostics2, updatedCompilation2);
		var cbOutput2 = GetCbOutput(result2);
		Assert.Contains("global::Test.RenamingRootXName Root", cbOutput2, StringComparison.Ordinal);
		Assert.Contains("global::Test.RenamingRootXName NewRoot", cbOutput2, StringComparison.Ordinal);
		Assert.Contains("this.NewRoot = (global::Test.RenamingRootXName)this;", GetUcOutputFromResult(result2), StringComparison.Ordinal);

		(GeneratorDriver, Compilation) ApplyChanges(GeneratorDriver driver, Compilation compilation)
		{
			var newXamlFile = new AdditionalXamlFile(xamlFile.Path, xamlV2);
			return (driver.ReplaceAdditionalText(xamlFile.Text, newXamlFile.Text), compilation);
		}
	}

	// Moving the root's x:Name to a child of the root's base type must not assign the base-typed
	// child to the x:Class-typed field preserved from the previous generation.
	[Fact]
	public void MovingRootXNameToBaseTypedChild_SkipsAssignment_AndGeneratedCodeCompiles()
	{
		const string codeBehind = """
			using Microsoft.Maui.Controls;
			using Microsoft.Maui.Controls.Xaml;

			namespace Test;

			[XamlProcessing(XamlInflator.SourceGen)]
			public partial class MovingRootXName : ContentView
			{
				public MovingRootXName() => InitializeComponent();
			}
			""";
		const string xamlV1 = """
			<ContentView xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.MovingRootXName"
			             x:Name="Root">
				<ContentView />
			</ContentView>
			""";
		const string xamlV2 = """
			<ContentView xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.MovingRootXName">
				<ContentView x:Name="Root" />
			</ContentView>
			""";

		var xamlFile = new AdditionalXamlFile("MovingRootXName.xaml", xamlV1);
		var compilation = CreateMauiCompilation().AddSyntaxTrees(CSharpSyntaxTree.ParseText(codeBehind, cancellationToken: TestContext.Current.CancellationToken));

		var (_, result2, updatedCompilation2, diagnostics2) = RunGeneratorWithChangesAndUpdateCompilation<XamlGenerator>(compilation, ApplyChanges, xamlFile);

		AssertNoErrors(diagnostics2, updatedCompilation2);
		Assert.Contains("global::Test.MovingRootXName Root", GetCbOutput(result2), StringComparison.Ordinal);
		Assert.DoesNotContain("this.Root = ", GetIcOutput(updatedCompilation2), StringComparison.Ordinal);
		Assert.DoesNotContain("this.Root = ", GetUcOutputFromResult(result2), StringComparison.Ordinal);

		(GeneratorDriver, Compilation) ApplyChanges(GeneratorDriver driver, Compilation compilation)
		{
			var newXamlFile = new AdditionalXamlFile(xamlFile.Path, xamlV2);
			return (driver.ReplaceAdditionalText(xamlFile.Text, newXamlFile.Text), compilation);
		}
	}

	// The x:Class contract must resolve to the x:Class itself, not to a same-named "<x:Class>Extension" markup extension.
	[Fact]
	public void RootXName_WithSameNamedMarkupExtension_IsStillAssigned()
	{
		const string codeBehind = """
			using System;
			using Microsoft.Maui.Controls;
			using Microsoft.Maui.Controls.Xaml;

			namespace Test;

			[XamlProcessing(XamlInflator.SourceGen)]
			public partial class RootWithExt : ContentPage
			{
				public RootWithExt() => InitializeComponent();
			}

			public class RootWithExtExtension : IMarkupExtension
			{
				public object ProvideValue(IServiceProvider serviceProvider) => this;
			}
			""";
		const string xamlV1 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.RootWithExt"
			             x:Name="Root">
				<Label />
			</ContentPage>
			""";
		const string xamlV2 = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			             x:Class="Test.RootWithExt"
			             x:Name="Root">
				<Label Text="Hello" />
			</ContentPage>
			""";

		var xamlFile = new AdditionalXamlFile("RootWithExt.xaml", xamlV1);
		var compilation = CreateMauiCompilation().AddSyntaxTrees(CSharpSyntaxTree.ParseText(codeBehind, cancellationToken: TestContext.Current.CancellationToken));

		var (_, result2, updatedCompilation2, diagnostics2) = RunGeneratorWithChangesAndUpdateCompilation<XamlGenerator>(compilation, ApplyChanges, xamlFile);

		AssertNoErrors(diagnostics2, updatedCompilation2);
		Assert.Contains("global::Test.RootWithExt Root", GetCbOutput(result2), StringComparison.Ordinal);
		Assert.Contains("this.Root = ", GetIcOutput(updatedCompilation2), StringComparison.Ordinal);

		(GeneratorDriver, Compilation) ApplyChanges(GeneratorDriver driver, Compilation compilation)
		{
			var newXamlFile = new AdditionalXamlFile(xamlFile.Path, xamlV2);
			return (driver.ReplaceAdditionalText(xamlFile.Text, newXamlFile.Text), compilation);
		}
	}

	static void AssertNoErrors(System.Collections.Immutable.ImmutableArray<Diagnostic> generatorDiagnostics, Compilation updatedCompilation)
	{
		var generatorErrors = generatorDiagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
		Assert.True(generatorErrors.Length == 0, "Generator diagnostics:\n" + string.Join("\n", generatorErrors.Select(d => d.ToString())));

		var compileErrors = updatedCompilation.GetDiagnostics()
			.Where(d => d.Severity == DiagnosticSeverity.Error)
			.Where(d => d.Location.SourceTree?.FilePath is string path
				&& (path.EndsWith(".sg.cs", StringComparison.OrdinalIgnoreCase)
					|| path.EndsWith(".xsg.cs", StringComparison.OrdinalIgnoreCase)))
			.ToArray();
		Assert.True(compileErrors.Length == 0, "Compilation errors:\n" + string.Join("\n", compileErrors.Select(d => d.ToString())));
	}

	// The InitializeComponent output only - exercises SetFieldsForXNamesVisitor's ghost-field
	// assignment-skip guard (what this fix changes). Excludes the separate UpdateComponent
	// (.uc.xsg.cs) output, which already had its own independent, symbol-based assignability
	// check (UpdateComponentCodeWriter.IsAssignableTo) and would otherwise mask a regression here.
	static string GetIcOutput(Compilation compilation) =>
		string.Join("\n", compilation.SyntaxTrees
			.Where(t => t.FilePath.EndsWith(".xsg.cs", StringComparison.OrdinalIgnoreCase)
				&& !t.FilePath.EndsWith(".uc.xsg.cs", StringComparison.OrdinalIgnoreCase))
			.Select(t => t.ToString()));

	static string GetCbOutput(GeneratorDriverRunResult result) =>
		result.Results.Single().GeneratedSources.Single(gs => gs.HintName.EndsWith(".sg.cs", StringComparison.OrdinalIgnoreCase)).SourceText.ToString();

	static string GetUcOutputFromResult(GeneratorDriverRunResult result) =>
		string.Join("\n", result.Results.Single().GeneratedSources
			.Where(gs => gs.HintName.EndsWith(".uc.xsg.cs", StringComparison.OrdinalIgnoreCase))
			.Select(gs => gs.SourceText.ToString()));

	// Same filtering as GetIcOutput, but reads straight off a GeneratorDriverRunResult's generated
	// sources instead of a post-compile Compilation - for callers (like RunGenerator<T>, used for
	// single, independent generations) that don't go through RunGeneratorWithChangesAndUpdateCompilation.
	static string GetIcOutputFromResult(GeneratorDriverRunResult result) =>
		string.Join("\n", result.Results.Single().GeneratedSources
			.Where(gs => gs.HintName.EndsWith(".xsg.cs", StringComparison.OrdinalIgnoreCase)
				&& !gs.HintName.EndsWith(".uc.xsg.cs", StringComparison.OrdinalIgnoreCase))
			.Select(gs => gs.SourceText.ToString()));

	static (GeneratorDriverRunResult result1, GeneratorDriverRunResult result2, GeneratorDriverRunResult result3) RunThreeGenerations(
		Compilation compilation,
		string path,
		string xamlV1,
		string xamlV2,
		string xamlV3)
	{
		var file1 = new AdditionalXamlFile(path, xamlV1);
		var file2 = new AdditionalXamlFile(path, xamlV2);
		var file3 = new AdditionalXamlFile(path, xamlV3);
		var options = new GeneratorDriverOptions(
			disabledOutputs: IncrementalGeneratorOutputKind.None,
			trackIncrementalGeneratorSteps: true);
		GeneratorDriver driver = CSharpGeneratorDriver.Create([new XamlGenerator().AsSourceGenerator()], driverOptions: options)
			.AddAdditionalTexts([file1.Text])
			.WithUpdatedAnalyzerConfigOptions(CreateAnalyzerConfigOptionsProvider(file1));

		driver = driver.RunGenerators(compilation);
		var result1 = driver.GetRunResult();
		driver = driver.ReplaceAdditionalText(file1.Text, file2.Text).RunGenerators(compilation);
		var result2 = driver.GetRunResult();
		driver = driver.ReplaceAdditionalText(file2.Text, file3.Text).RunGenerators(compilation);
		var result3 = driver.GetRunResult();

		return (result1, result2, result3);
	}
}
