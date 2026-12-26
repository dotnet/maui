using Microsoft.CodeAnalysis;
using Microsoft.Maui.Controls.BindingSourceGen;
using Xunit;

namespace BindingSourceGen.UnitTests;

public class MemorySafetyRulesTests
{
	const string PrivateFieldSource = """
		using Microsoft.Maui.Controls;

		namespace MyNamespace
		{
			public class MySourceClass
			{
				private Button _button = new Button();

				public void SetBinding()
				{
					var entry = new Entry();
					entry.SetBinding(Entry.TextProperty, static (MySourceClass sc) => sc._button.Text);
				}
			}
		}
		""";

	const string PublicMemberSource = """
		using Microsoft.Maui.Controls;

		var entry = new Entry();
		entry.SetBinding(Entry.TextProperty, static (Button b) => b.Text);
		""";

	[Fact]
	public void LegacyRulesEmitUnmarkedExternAccessors()
	{
		var result = SourceGenHelpers.RunWithMemorySafetyRules(PrivateFieldSource, updatedMemorySafetyRules: false, allowUnsafe: false);

		Assert.Empty(result.SourceGeneratorDiagnostics);
		var code = SourceGenHelpers.GetGeneratedBindingSource(result);
		Assert.Contains("static extern ref global::Microsoft.Maui.Controls.Button GetUnsafeField__button(", code, StringComparison.Ordinal);
		Assert.DoesNotContain("safe extern", code, StringComparison.Ordinal);
		Assert.DoesNotContain("SAFETY:", code, StringComparison.Ordinal);
	}

	[Fact]
	public void UpdatedRulesWithUnsafeCodeEmitSafeExternAccessors()
	{
		var result = SourceGenHelpers.RunWithMemorySafetyRules(PrivateFieldSource, updatedMemorySafetyRules: true, allowUnsafe: true);

		Assert.Empty(result.SourceGeneratorDiagnostics);
		var code = SourceGenHelpers.GetGeneratedBindingSource(result);
		Assert.Contains("// SAFETY:", code, StringComparison.Ordinal);
		Assert.Contains("static safe extern ref global::Microsoft.Maui.Controls.Button GetUnsafeField__button(", code, StringComparison.Ordinal);
		Assert.DoesNotContain(result.GeneratedCodeCompilationDiagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
	}

	[Fact]
	public void UpdatedRulesWithoutUnsafeCodeReportErrorForInaccessibleMember()
	{
		var result = SourceGenHelpers.RunWithMemorySafetyRules(PrivateFieldSource, updatedMemorySafetyRules: true, allowUnsafe: false);

		var diagnostic = Assert.Single(result.SourceGeneratorDiagnostics);
		Assert.Equal("BSG0011", diagnostic.Id);
		Assert.Equal(11, diagnostic.Location.GetLineSpan().StartLinePosition.Line);
		Assert.DoesNotContain(result.GeneratedFiles.Keys, key => key.StartsWith(SourceGenHelpers.BindingGeneratedSourceHintNamePrefix, StringComparison.Ordinal));
	}

	[Fact]
	public void UpdatedRulesWithoutUnsafeCodeKeepPrivateTerminalGetterInCaller()
	{
		const string source = """
			#nullable enable
			using Microsoft.Maui.Controls;
			public class Model
			{
				public Model Child => this;
				private string Name => "value";
				public static BindingBase Create() =>
					Binding.Create(static (Model p) => p.Child.Name, BindingMode.OneTime);
			}
			""";

		var result = SourceGenHelpers.RunWithMemorySafetyRules(source, updatedMemorySafetyRules: true, allowUnsafe: false);

		Assert.Empty(result.SourceGeneratorDiagnostics);
		Assert.DoesNotContain(result.GeneratedCodeCompilationDiagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
		var code = SourceGenHelpers.GetGeneratedBindingSource(result);
		Assert.DoesNotContain("UnsafeAccessor", code, StringComparison.Ordinal);
		Assert.Contains("getter(source)", code, StringComparison.Ordinal);
	}

	[Fact]
	public void UpdatedRulesWithoutUnsafeCodeGenerateAccessibleMemberBinding()
	{
		var result = SourceGenHelpers.RunWithMemorySafetyRules(PublicMemberSource, updatedMemorySafetyRules: true, allowUnsafe: false);

		Assert.Empty(result.SourceGeneratorDiagnostics);
		var code = SourceGenHelpers.GetGeneratedBindingSource(result);
		Assert.DoesNotContain("UnsafeAccessor", code, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("private unsafe string _value = \"\";", "sc._value")]
	[InlineData("public unsafe string Value = \"\";", "sc.Value")]
	[InlineData("private unsafe string Value { get; set; } = \"\";", "sc.Value")]
	[InlineData("private string Value { get; unsafe set; } = \"\";", "sc.Value")]
	[InlineData("public unsafe string this[int index] { get => \"\"; set { } }", "sc[0]")]
	[InlineData("public MySourceClass? Child; public unsafe string Value = \"\";", "sc.Child?.Value")]
	[InlineData("public unsafe MySourceClass ReadChild() => this; public string Value = \"\";", "sc.ReadChild().Value")]
	public void UpdatedRulesRejectMembersThatRequireUnsafeContext(string member, string path)
	{
		var result = SourceGenHelpers.RunWithMemorySafetyRules(CreateUnsafeMemberSource(member, path), updatedMemorySafetyRules: true, allowUnsafe: true);

		Assert.DoesNotContain(result.SourceCompilationDiagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
		var diagnostic = Assert.Single(result.SourceGeneratorDiagnostics);
		Assert.Equal("BSG0012", diagnostic.Id);
		Assert.DoesNotContain(result.GeneratedFiles.Keys, key => key.StartsWith(SourceGenHelpers.BindingGeneratedSourceHintNamePrefix, StringComparison.Ordinal));
	}

	// Only the caller's getter lambda reads the final value, and the compiler checks it in the caller's unsafe block.
	[Theory]
	[InlineData("private string Value { unsafe get; set; } = \"\";", "sc.Value")]
	[InlineData("public string Value { unsafe get; set; } = \"\";", "sc.Value")]
	[InlineData("private unsafe string Value => \"\";", "sc.Value")]
	[InlineData("public unsafe string this[int index] => \"\";", "sc[0]")]
	[InlineData("public MySourceClass? Child; public string Value { unsafe get; set; } = \"\";", "sc.Child?.Value")]
	[InlineData("public unsafe string ReadValue() => \"\";", "sc.ReadValue()")]
	public void UpdatedRulesAllowUnsafeFinalGetterNotUsedByGeneratedBinding(string member, string path)
	{
		var result = SourceGenHelpers.RunWithMemorySafetyRules(CreateUnsafeMemberSource(member, path), updatedMemorySafetyRules: true, allowUnsafe: true);

		Assert.DoesNotContain(result.SourceCompilationDiagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
		Assert.Empty(result.SourceGeneratorDiagnostics);
		Assert.NotEmpty(SourceGenHelpers.GetGeneratedBindingSource(result));
		Assert.DoesNotContain(result.GeneratedCodeCompilationDiagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
	}

	[Theory]
	[InlineData("public class ChildData { public string Name { get; set; } = \"\"; }", "public ChildData Child { get; unsafe set; } = new();", "sc.Child.Name")]
	[InlineData("public class ChildData { public string Name { get; set; } = \"\"; }", "public ChildData Child { get; private unsafe set; } = new();", "sc.Child.Name")]
	[InlineData("public class ChildData { public string Name { get; set; } = \"\"; }", "public ChildData? Child { get; unsafe set; } = new();", "sc.Child?.Name")]
	[InlineData("public struct ChildData { public string Name { get; } }", "public ChildData Child { get; unsafe set; }", "sc.Child.Name")]
	[InlineData("public class ChildData { public string Name { get; set; } = \"\"; }", "public ChildData this[int i] { get => new(); unsafe set { } }", "sc[0].Name")]
	[InlineData("public class ChildData { public string Name { get; set; } = \"\"; }", "public ChildData this[int i] { get => new(); unsafe set { } }", "sc?[0].Name")]
	public void UpdatedRulesAllowUnusedUnsafeIntermediateSetter(string childType, string member, string path)
	{
		var source = CreateUnsafeMemberSource($"{childType} {member}", path);
		var result = SourceGenHelpers.RunWithMemorySafetyRules(source, updatedMemorySafetyRules: true, allowUnsafe: true);

		Assert.DoesNotContain(result.SourceCompilationDiagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
		Assert.Empty(result.SourceGeneratorDiagnostics);
		Assert.NotEmpty(SourceGenHelpers.GetGeneratedBindingSource(result));
		Assert.DoesNotContain(result.GeneratedCodeCompilationDiagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
	}

	[Theory]
	[InlineData("public class ChildData { public string Name { get; set; } = \"\"; }", "public ChildData Child { unsafe get; set; } = new();", "sc.Child.Name")]
	[InlineData("public class ChildData { public string Name { get; set; } = \"\"; }", "public ChildData? Child { unsafe get; set; } = new();", "sc.Child?.Name")]
	[InlineData("public class ChildData { public string Name { get; set; } = \"\"; }", "public unsafe ChildData this[int i] => new();", "sc[0].Name")]
	[InlineData("public struct ChildData { public string Name { get; set; } }", "public ChildData Child { get; unsafe set; }", "sc.Child.Name")]
	[InlineData("public struct ChildData { public string Name { get; set; } }", "public ChildData this[int i] { get => new(); unsafe set { } }", "sc[0].Name")]
	public void UpdatedRulesRejectUnsafeIntermediateAccessorsUsedByGeneratedBinding(string childType, string member, string path)
	{
		var source = CreateUnsafeMemberSource($"{childType} {member}", path);
		var result = SourceGenHelpers.RunWithMemorySafetyRules(source, updatedMemorySafetyRules: true, allowUnsafe: true);

		Assert.DoesNotContain(result.SourceCompilationDiagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
		Assert.Equal("BSG0012", Assert.Single(result.SourceGeneratorDiagnostics).Id);
		Assert.DoesNotContain(result.GeneratedFiles.Keys, key => key.StartsWith(SourceGenHelpers.BindingGeneratedSourceHintNamePrefix, StringComparison.Ordinal));
	}

	[Theory]
	[InlineData(false, "public struct ChildData { public string Name { get; set; } } private readonly ChildData _child;", "sc._child.Name", false)]
	[InlineData(true, "public struct ChildData { public string Name { get; set; } } private readonly ChildData _child;", "sc._child.Name", false)]
	[InlineData(true, "public struct ChildData { public string Name { get; set; } } public readonly ChildData Child;", "sc.Child.Name", false)]
	[InlineData(true, "public struct Inner { public string Name { get; set; } } public struct ChildData { public Inner Inner; } private readonly ChildData _child;", "sc._child.Inner.Name", false)]
	[InlineData(true, "public class Leaf { public string Name { get; set; } = \"\"; } public struct ChildData { public Leaf Leaf; } private readonly ChildData _child;", "sc._child.Leaf.Name", true)]
	[InlineData(true, "public class ChildData { public string Name { get; set; } = \"\"; } private readonly ChildData _child = new();", "sc._child.Name", true)]
	public void SetterNeverWritesThroughReadOnlyValueTypeField(bool updatedMemorySafetyRules, string member, string path, bool expectedWritable)
	{
		var source = CreateUnsafeMemberSource(member, path);
		var result = SourceGenHelpers.RunWithMemorySafetyRules(source, updatedMemorySafetyRules, allowUnsafe: true);

		Assert.DoesNotContain(result.SourceCompilationDiagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
		Assert.Empty(result.SourceGeneratorDiagnostics);
		Assert.Equal(expectedWritable, result.Binding?.SetterOptions.IsWritable);
		Assert.DoesNotContain(result.GeneratedCodeCompilationDiagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
	}

	[Fact]
	public void UpdatedRulesAllowUnsafeInitAccessorWhenNoSetterIsGenerated()
	{
		var source = CreateUnsafeMemberSource("public string Value { get; unsafe init; } = \"\";", "sc.Value");
		var result = SourceGenHelpers.RunWithMemorySafetyRules(source, updatedMemorySafetyRules: true, allowUnsafe: true);

		Assert.DoesNotContain(result.SourceCompilationDiagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
		Assert.Empty(result.SourceGeneratorDiagnostics);
		Assert.NotEmpty(SourceGenHelpers.GetGeneratedBindingSource(result));
		Assert.DoesNotContain(result.GeneratedCodeCompilationDiagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void UnsafeSetterChecksFollowNullablePathTransformation(bool nullableEnabled)
	{
		var nullableDirective = nullableEnabled ? "#nullable enable\n" : "#nullable disable\n";
		var source = CreateUnsafeMemberSource(
			"public struct ChildData { public string Name { get; set; } } public ChildData Child { get; unsafe set; }",
			"sc.Child.Name");
		var result = SourceGenHelpers.RunWithMemorySafetyRules(nullableDirective + source, updatedMemorySafetyRules: true, allowUnsafe: true);

		Assert.DoesNotContain(result.SourceCompilationDiagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
		Assert.Equal("BSG0012", Assert.Single(result.SourceGeneratorDiagnostics).Id);
	}

	[Fact]
	public void LegacyRulesKeepBindingMembersMarkedUnsafe()
	{
		// The default mode of Entry.TextProperty writes to the source.
		var source = CreateUnsafeMemberSource("private unsafe string Value { get; set; } = \"\";", "sc.Value", targetProperty: "Entry.TextProperty");
		var result = SourceGenHelpers.RunWithMemorySafetyRules(source, updatedMemorySafetyRules: false, allowUnsafe: true);

		Assert.Empty(result.SourceGeneratorDiagnostics);
		Assert.Contains("static extern void SetUnsafeProperty_Value(", SourceGenHelpers.GetGeneratedBindingSource(result), StringComparison.Ordinal);
		Assert.DoesNotContain(result.GeneratedCodeCompilationDiagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
	}

	[Theory]
	[InlineData("private unsafe string _value = \"\";", "unsafe(sc._value)", "BindingMode.OneWay")]
	[InlineData("private unsafe string Value { get; set; } = \"\";", "unsafe(sc.Value)", "BindingMode.TwoWay")]
	[InlineData("private string Value { get; unsafe set; } = \"\";", "unsafe(sc.Value)", "BindingMode.TwoWay")]
	[InlineData("public string Value { get; unsafe set; } = \"\";", "unsafe(sc.Value)", "BindingMode.OneWayToSource")]
	[InlineData("public unsafe string this[int index] { get => \"\"; set { } }", "unsafe(sc[0])", "BindingMode.TwoWay")]
	[InlineData("public MySourceClass? Child; public unsafe string Value = \"\";", "unsafe(sc.Child?.Value)", "BindingMode.TwoWay")]
	[InlineData("public class ChildData { public string Name { get; set; } = \"\"; } public ChildData Child { unsafe get; set; } = new();", "unsafe(sc.Child.Name)", "BindingMode.TwoWay")]
	[InlineData("public class ChildData { public string Name { get; set; } = \"\"; } public ChildData? Child { unsafe get; set; } = new();", "unsafe(sc.Child?.Name)", "BindingMode.TwoWay")]
	[InlineData("public class ChildData { public string Name { get; set; } = \"\"; } public unsafe ChildData this[int i] => new();", "unsafe(sc[0].Name)", "BindingMode.TwoWay")]
	[InlineData("public struct ChildData { public string Name { get; set; } } public ChildData Child { get; unsafe set; }", "unsafe(sc.Child).Name", "BindingMode.TwoWay")]
	[InlineData("public class ChildData { public string Name { get; set; } = \"\"; } public unsafe ChildData? Child = new();", "unsafe(sc.Child)?.Name", "BindingMode.TwoWay")]
	[InlineData("public class ChildData { public unsafe string Name = \"\"; } public unsafe ChildData Child = new();", "unsafe(unsafe(sc.Child).Name)", "BindingMode.TwoWay")]
	[InlineData("public class ChildData { public unsafe string Name = \"\"; } public unsafe ChildData Child = new();", "(object)unsafe(sc.Child.Name)", "BindingMode.OneWay")]
	[InlineData("public unsafe MySourceClass ReadChild() => this; public string Value = \"\";", "unsafe(sc.ReadChild().Value)", "BindingMode.TwoWay")]
	public void UnsafeExpressionAcceptsObligationsForGeneratedBinding(string member, string path, string mode)
	{
		foreach (var method in new[] { "SetBinding", "BindingBase.Create" })
		{
			var source = CreateUnsafeMemberSource(member, path, method, mode, unsafeBlock: false);
			var result = SourceGenHelpers.RunWithMemorySafetyRules(source, updatedMemorySafetyRules: true, allowUnsafe: true);

			Assert.DoesNotContain(result.SourceCompilationDiagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
			Assert.Empty(result.SourceGeneratorDiagnostics);
			Assert.True(result.Binding?.AcceptsUnsafeContextObligations);
			var code = SourceGenHelpers.GetGeneratedBindingSource(result);
			Assert.Contains("unsafe" + Environment.NewLine, code, StringComparison.Ordinal);
			Assert.DoesNotContain("safe extern", code.Replace("unsafe extern", "", StringComparison.Ordinal), StringComparison.Ordinal);
			Assert.DoesNotContain(result.GeneratedCodeCompilationDiagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
		}
	}

	[Theory]
	[InlineData("static (MySourceClass sc) => ", "unsafe(sc.Child.Name)", "sc.Child.Name")]
	[InlineData("static (MySourceClass sc, System.Threading.CancellationToken ct) => ", "unsafe(sc.Child.Name)", "sc.Child.Name")]
	[InlineData("static async (MySourceClass sc, System.Threading.CancellationToken ct) => ",
		"await System.Threading.Tasks.Task.FromResult(unsafe(sc.Child.Name))",
		"await System.Threading.Tasks.Task.FromResult(sc.Child.Name)")]
	public void GetterRequiresExplicitUnsafeExpression(string lambda, string coveredPath, string uncoveredPath)
	{
		const string member = "public class ChildData { public string Name { get; set; } = \"\"; } public unsafe ChildData Child = new();";
		var covered = CreateUnsafeMemberSource(member, coveredPath, unsafeBlock: false)
			.Replace("static (MySourceClass sc) => ", lambda, StringComparison.Ordinal);
		var accepted = SourceGenHelpers.RunWithMemorySafetyRules(covered, updatedMemorySafetyRules: true, allowUnsafe: true);
		Assert.Empty(accepted.SourceGeneratorDiagnostics);
		Assert.NotEmpty(SourceGenHelpers.GetGeneratedBindingSource(accepted));
		Assert.DoesNotContain(accepted.GeneratedCodeCompilationDiagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);

		var uncovered = CreateUnsafeMemberSource(member, uncoveredPath)
			.Replace("static (MySourceClass sc) => ", lambda, StringComparison.Ordinal);
		var rejected = SourceGenHelpers.RunWithMemorySafetyRules(uncovered, updatedMemorySafetyRules: true, allowUnsafe: true);
		Assert.Equal("BSG0012", Assert.Single(rejected.SourceGeneratorDiagnostics).Id);
	}

	[Fact]
	public void UnsafeExpressionDeclaresUnsafeExternAccessors()
	{
		var source = CreateUnsafeMemberSource("private string Value { get; unsafe set; } = \"\";", "unsafe(sc.Value)", mode: "BindingMode.TwoWay", unsafeBlock: false);
		var result = SourceGenHelpers.RunWithMemorySafetyRules(source, updatedMemorySafetyRules: true, allowUnsafe: true);

		Assert.Empty(result.SourceGeneratorDiagnostics);
		Assert.Contains("static unsafe extern void SetUnsafeProperty_Value(", SourceGenHelpers.GetGeneratedBindingSource(result), StringComparison.Ordinal);
		Assert.DoesNotContain(result.GeneratedCodeCompilationDiagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
	}

	// Only members lexically inside unsafe(...) are accepted; the generated setter still writes the uncovered member.
	[Theory]
	[InlineData("public class ChildData { public string Name { get; unsafe set; } = \"\"; } public unsafe ChildData Child = new();", "unsafe(sc.Child).Name")]
	[InlineData("public class ChildData { public string Name { get; unsafe set; } = \"\"; } public unsafe ChildData? Child = new();", "unsafe(sc.Child)?.Name")]
	public void UnsafeExpressionDoesNotCoverMembersOutsideIt(string member, string path)
	{
		var source = CreateUnsafeMemberSource(member, path, mode: "BindingMode.TwoWay", unsafeBlock: false);
		var result = SourceGenHelpers.RunWithMemorySafetyRules(source, updatedMemorySafetyRules: true, allowUnsafe: true);

		Assert.DoesNotContain(result.SourceCompilationDiagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
		Assert.Equal("BSG0012", Assert.Single(result.SourceGeneratorDiagnostics).Id);
		Assert.DoesNotContain(result.GeneratedFiles.Keys, key => key.StartsWith(SourceGenHelpers.BindingGeneratedSourceHintNamePrefix, StringComparison.Ordinal));
	}

	[Fact]
	public void UnsafeExpressionAroundSafeMembersKeepsSafeBinding()
	{
		var source = CreateUnsafeMemberSource("private string Value { get; set; } = \"\";", "unsafe(sc.Value)", mode: "BindingMode.TwoWay", unsafeBlock: false);
		var result = SourceGenHelpers.RunWithMemorySafetyRules(source, updatedMemorySafetyRules: true, allowUnsafe: true);

		Assert.Empty(result.SourceGeneratorDiagnostics);
		Assert.False(result.Binding?.AcceptsUnsafeContextObligations);
		var code = SourceGenHelpers.GetGeneratedBindingSource(result);
		Assert.Contains("static safe extern void SetUnsafeProperty_Value(", code, StringComparison.Ordinal);
		Assert.DoesNotContain("unsafe" + Environment.NewLine, code, StringComparison.Ordinal);
		Assert.DoesNotContain(result.GeneratedCodeCompilationDiagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
	}

	[Fact]
	public void UnsafeExpressionWithLegacyRulesMatchesPlainBinding()
	{
		const string member = "private unsafe string Value { get; set; } = \"\";";
		// A literal null converter counts as absent: both calls create a slim binding, which takes the getter as is, so the
		// generated code is the same for both.
		const string mode = "BindingMode.TwoWay, converter: null";
		var unsafeResult = SourceGenHelpers.RunWithMemorySafetyRules(
			CreateUnsafeMemberSource(member, "unsafe(sc.Value)", mode: mode, unsafeBlock: false, targetProperty: "Entry.TextProperty"), updatedMemorySafetyRules: false, allowUnsafe: true);
		var plainResult = SourceGenHelpers.RunWithMemorySafetyRules(
			CreateUnsafeMemberSource(member, "sc.Value", mode: mode, unsafeBlock: false, targetProperty: "Entry.TextProperty"), updatedMemorySafetyRules: false, allowUnsafe: true);

		Assert.DoesNotContain(unsafeResult.SourceCompilationDiagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
		Assert.Empty(unsafeResult.SourceGeneratorDiagnostics);
		Assert.False(unsafeResult.Binding?.AcceptsUnsafeContextObligations);
		Assert.Equal(plainResult.Binding?.Path, unsafeResult.Binding?.Path);
		Assert.Equal(plainResult.Binding?.SetterOptions, unsafeResult.Binding?.SetterOptions);
		Assert.Equal(WithoutLocations(SourceGenHelpers.GetGeneratedBindingSource(plainResult)), WithoutLocations(SourceGenHelpers.GetGeneratedBindingSource(unsafeResult)));
		Assert.DoesNotContain(unsafeResult.GeneratedCodeCompilationDiagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
	}

	[Fact]
	public void UnsafeExpressionWithoutUnsafeCodeDoesNotGenerateBinding()
	{
		var source = CreateUnsafeMemberSource("public unsafe string Value = \"\";", "unsafe(sc.Value)", unsafeBlock: false);
		var result = SourceGenHelpers.RunWithMemorySafetyRules(source, updatedMemorySafetyRules: true, allowUnsafe: false);

		// The caller's own unsafe(...) expression fails to compile without AllowUnsafeBlocks (CS0227).
		Assert.Contains(result.SourceCompilationDiagnostics, diagnostic => diagnostic.Id == "CS0227");
		Assert.DoesNotContain(result.GeneratedFiles.Keys, key => key.StartsWith(SourceGenHelpers.BindingGeneratedSourceHintNamePrefix, StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("public struct ChildData { public string Name { get; set; } } private readonly ChildData _child;", "unsafe(sc._child.Name)")]
	[InlineData("public struct ChildData { public string Name { get; unsafe set; } } private readonly ChildData _child;", "unsafe(sc._child.Name)")]
	public void UnsafeExpressionNeverWritesThroughReadOnlyValueTypeField(string member, string path)
	{
		var source = CreateUnsafeMemberSource(member, path, mode: "BindingMode.TwoWay", unsafeBlock: false);
		var result = SourceGenHelpers.RunWithMemorySafetyRules(source, updatedMemorySafetyRules: true, allowUnsafe: true);

		Assert.DoesNotContain(result.SourceCompilationDiagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
		Assert.Empty(result.SourceGeneratorDiagnostics);
		Assert.False(result.Binding?.SetterOptions.IsWritable);
		Assert.DoesNotContain(result.GeneratedCodeCompilationDiagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
	}

	// The interceptable location encodes a checksum of the caller's source.
	static string WithoutLocations(string code)
		=> string.Join(Environment.NewLine, code.Split(Environment.NewLine).Where(line => !line.Contains("InterceptsLocationAttribute(1,", StringComparison.Ordinal)));

	// By default, the caller discharges the member's obligation in its own unsafe block, which must not carry over to
	// generated code.
	static string CreateUnsafeMemberSource(string member, string path, string method = "SetBinding", string? mode = null, bool unsafeBlock = true, string targetProperty = "Label.TextProperty") => $$"""
		using Microsoft.Maui.Controls;

		namespace MyNamespace
		{
			public class MySourceClass
			{
				{{member}}

				public void SetBinding()
				{
					var label = new Label();
					{{(unsafeBlock ? "unsafe" : "")}}
					{
						{{(method == "SetBinding" ? $"label.SetBinding({targetProperty}, " : $"_ = {method}(")}}static (MySourceClass sc) => {{path}}{{(mode is null ? "" : ", " + mode)}});
					}
				}
			}
		}
		""";
}
