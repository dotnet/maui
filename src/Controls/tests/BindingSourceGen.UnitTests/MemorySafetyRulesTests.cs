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

	[Theory]
	[InlineData("SetBindingUnsafe", "public struct ChildData { public string Name { get; set; } } private readonly ChildData _child;")]
	[InlineData("SetBindingUnsafe", "public struct ChildData { public string Name { get; unsafe set; } } private readonly ChildData _child;")]
	[InlineData("Binding.CreateUnsafe", "public struct ChildData { public string Name { get; unsafe set; } } private readonly ChildData _child;")]
	public void UnsafeBindingNeverWritesThroughReadOnlyValueTypeField(string method, string member)
	{
		var source = CreateUnsafeMemberSource(member, "sc._child.Name", method, "BindingMode.TwoWay");
		var result = SourceGenHelpers.RunWithMemorySafetyRules(source, updatedMemorySafetyRules: true, allowUnsafe: true);

		Assert.DoesNotContain(result.SourceCompilationDiagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
		Assert.Empty(result.SourceGeneratorDiagnostics);
		Assert.False(result.Binding?.SetterOptions.IsWritable);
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
		var source = CreateUnsafeMemberSource("private unsafe string Value { get; set; } = \"\";", "sc.Value");
		var result = SourceGenHelpers.RunWithMemorySafetyRules(source, updatedMemorySafetyRules: false, allowUnsafe: true);

		Assert.Empty(result.SourceGeneratorDiagnostics);
		Assert.Contains("static extern void SetUnsafeProperty_Value(", SourceGenHelpers.GetGeneratedBindingSource(result), StringComparison.Ordinal);
		Assert.DoesNotContain(result.GeneratedCodeCompilationDiagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
	}

	[Theory]
	[InlineData("private unsafe string _value = \"\";", "sc._value")]
	[InlineData("public unsafe string Value = \"\";", "sc.Value")]
	[InlineData("private unsafe string Value { get; set; } = \"\";", "sc.Value")]
	[InlineData("private string Value { unsafe get; set; } = \"\";", "sc.Value")]
	[InlineData("private string Value { get; unsafe set; } = \"\";", "sc.Value")]
	[InlineData("public string Value { unsafe get; set; } = \"\";", "sc.Value")]
	[InlineData("public string Value { get; unsafe set; } = \"\";", "sc.Value")]
	[InlineData("public unsafe string this[int index] { get => \"\"; set { } }", "sc[0]")]
	[InlineData("public MySourceClass? Child; public unsafe string Value = \"\";", "sc.Child?.Value")]
	[InlineData("public unsafe MySourceClass Child = null!; public string Value = \"\";", "sc.Child.Value")]
	public void SetBindingUnsafeInUnsafeBlockGeneratesUnsafeBinding(string member, string path)
	{
		var source = CreateUnsafeMemberSource(member, path, "SetBindingUnsafe", "BindingMode.TwoWay");
		var result = SourceGenHelpers.RunWithMemorySafetyRules(source, updatedMemorySafetyRules: true, allowUnsafe: true);

		Assert.DoesNotContain(result.SourceCompilationDiagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
		Assert.Empty(result.SourceGeneratorDiagnostics);
		var code = SourceGenHelpers.GetGeneratedBindingSource(result);
		Assert.Contains("unsafe" + Environment.NewLine, code, StringComparison.Ordinal);
		Assert.DoesNotContain("safe extern", code.Replace("unsafe extern", "", StringComparison.Ordinal), StringComparison.Ordinal);
		Assert.DoesNotContain(result.GeneratedCodeCompilationDiagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
	}

	[Theory]
	[InlineData("SetBindingUnsafe")]
	[InlineData("Binding.CreateUnsafe")]
	public void UnsafeBindingDeclaresUnsafeExternAccessors(string method)
	{
		var source = CreateUnsafeMemberSource("private string Value { get; unsafe set; } = \"\";", "sc.Value", method, "BindingMode.TwoWay");
		var result = SourceGenHelpers.RunWithMemorySafetyRules(source, updatedMemorySafetyRules: true, allowUnsafe: true);

		var code = SourceGenHelpers.GetGeneratedBindingSource(result);
		Assert.Contains("static unsafe extern void SetUnsafeProperty_Value(", code, StringComparison.Ordinal);
		Assert.DoesNotContain(result.GeneratedCodeCompilationDiagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
	}

	[Theory]
	[InlineData("""
		public void SetBinding()
		{
			new Label().SetBindingUnsafe(Label.TextProperty, static (MySourceClass sc) => sc.Value);
		}
		""")]
	[InlineData("""
		public unsafe void SetBinding()
		{
			new Label().SetBindingUnsafe(Label.TextProperty, static (MySourceClass sc) => sc.Value);
		}
		""")]
	[InlineData("""
		public void SetBinding()
		{
			unsafe { }
			new Label().SetBindingUnsafe(Label.TextProperty, static (MySourceClass sc) => sc.Value);
		}
		""")]
	public void SetBindingUnsafeOutsideUnsafeBlockReportsError(string method)
	{
		var source = $$"""
			using Microsoft.Maui.Controls;

			namespace MyNamespace
			{
				public class MySourceClass
				{
					public string Value { unsafe get; set; } = "";

					{{method}}
				}
			}
			""";
		var result = SourceGenHelpers.RunWithMemorySafetyRules(source, updatedMemorySafetyRules: true, allowUnsafe: true);

		var diagnostic = Assert.Single(result.SourceGeneratorDiagnostics);
		Assert.Equal("BSG0013", diagnostic.Id);
		Assert.DoesNotContain(result.GeneratedFiles.Keys, key => key.StartsWith(SourceGenHelpers.BindingGeneratedSourceHintNamePrefix, StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("SetBindingUnsafe")]
	[InlineData("Binding.CreateUnsafe")]
	public void UnsafeBindingInLambdaInsideUnsafeBlockOfAsyncMethodGeneratesBinding(string method)
	{
		var source = """
			using System;
			using System.Threading.Tasks;
			using Microsoft.Maui.Controls;

			namespace MyNamespace
			{
				public class MySourceClass
				{
					public string Value { unsafe get; set; } = "";

					public async Task SetBinding(Label label)
					{
						await Task.Yield();
						unsafe
						{
							Action bind = () => label.SetBindingUnsafe(Label.TextProperty, static (MySourceClass sc) => sc.Value);
							bind();
						}
					}
				}
			}
			""";
		var result = SourceGenHelpers.RunWithMemorySafetyRules(
			method == "SetBindingUnsafe" ? source : source.Replace("label.SetBindingUnsafe(Label.TextProperty, ", "Binding.CreateUnsafe(", StringComparison.Ordinal),
			updatedMemorySafetyRules: true, allowUnsafe: true);

		Assert.DoesNotContain(result.SourceCompilationDiagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
		Assert.Empty(result.SourceGeneratorDiagnostics);
		Assert.Contains("unsafe" + Environment.NewLine, SourceGenHelpers.GetGeneratedBindingSource(result), StringComparison.Ordinal);
		Assert.DoesNotContain(result.GeneratedCodeCompilationDiagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
	}

	[Theory]
	[InlineData("SetBindingUnsafe", "SetBinding")]
	[InlineData("Binding.CreateUnsafe", "Binding.Create")]
	public void UnsafeBindingWithLegacyRulesMatchesSafeBinding(string unsafeMethod, string safeMethod)
	{
		const string member = "private string Value { get; set; } = \"\";";
		var unsafeResult = SourceGenHelpers.RunWithMemorySafetyRules(
			CreateUnsafeMemberSource(member, "sc.Value", unsafeMethod, "BindingMode.TwoWay", unsafeBlock: false), updatedMemorySafetyRules: false, allowUnsafe: false);
		var safeResult = SourceGenHelpers.RunWithMemorySafetyRules(
			CreateUnsafeMemberSource(member, "sc.Value", safeMethod, "BindingMode.TwoWay", unsafeBlock: false), updatedMemorySafetyRules: false, allowUnsafe: false);

		Assert.DoesNotContain(unsafeResult.SourceCompilationDiagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
		Assert.Empty(unsafeResult.SourceGeneratorDiagnostics);
		var unsafeCode = SourceGenHelpers.GetGeneratedBindingSource(unsafeResult);
		Assert.DoesNotContain("unsafe", unsafeCode, StringComparison.Ordinal);
		Assert.Equal(WithoutLocations(SourceGenHelpers.GetGeneratedBindingSource(safeResult)), WithoutLocations(unsafeCode).Replace("SetBindingUnsafe", "SetBinding", StringComparison.Ordinal).Replace("CreateUnsafe", "Create", StringComparison.Ordinal));
		Assert.DoesNotContain(unsafeResult.GeneratedCodeCompilationDiagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
	}

	[Theory]
	[InlineData("SetBindingUnsafe")]
	[InlineData("Binding.CreateUnsafe")]
	public void UnsafeBindingWithUpdatedRulesAndWithoutUnsafeCodeDoesNotGenerateBinding(string method)
	{
		var source = CreateUnsafeMemberSource("public string Value { unsafe get; set; } = \"\";", "sc.Value", method);
		var result = SourceGenHelpers.RunWithMemorySafetyRules(source, updatedMemorySafetyRules: true, allowUnsafe: false);

		// The caller's own unsafe block fails to compile without AllowUnsafeBlocks.
		Assert.Contains(result.SourceCompilationDiagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
		Assert.DoesNotContain(result.GeneratedFiles.Keys, key => key.StartsWith(SourceGenHelpers.BindingGeneratedSourceHintNamePrefix, StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("Binding", false)]
	[InlineData("BindingBase", false)]
	[InlineData("global::Microsoft.Maui.Controls.Binding", false)]
	[InlineData("Binding", true)]
	public void CreateUnsafeReturnsBindingWithAllOptions(string bindingType, bool explicitTypeArguments)
	{
		var source = $$"""
			using Microsoft.Maui.Controls;
			public class Model
			{
				public unsafe string Value { get; set; } = "";
				public BindingBase Create()
				{
					unsafe
					{
						return {{bindingType}}.CreateUnsafe{{(explicitTypeArguments ? "<Model, string>" : "")}}(
							static (Model model) => model.Value, BindingMode.TwoWay,
							converter: null, converterParameter: "parameter", stringFormat: "{0}",
							source: this, fallbackValue: "fallback", targetNullValue: "null");
					}
				}
			}
			""";
		var result = SourceGenHelpers.RunWithMemorySafetyRules(source, updatedMemorySafetyRules: true, allowUnsafe: true);

		Assert.DoesNotContain(result.SourceCompilationDiagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
		Assert.Empty(result.SourceGeneratorDiagnostics);
		var code = SourceGenHelpers.GetGeneratedBindingSource(result);
		Assert.Contains("static global::Microsoft.Maui.Controls.BindingBase CreateUnsafe", code, StringComparison.Ordinal);
		Assert.Contains("return binding;", code, StringComparison.Ordinal);
		Assert.Contains("unsafe" + Environment.NewLine, code, StringComparison.Ordinal);
		Assert.DoesNotContain(result.GeneratedCodeCompilationDiagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
	}

	[Theory]
	[InlineData("private unsafe string _value = \"\";", "sc._value", "BindingMode.OneWay")]
	[InlineData("private unsafe string Value { get; set; } = \"\";", "sc.Value", "BindingMode.TwoWay")]
	[InlineData("public string Value { get; unsafe set; } = \"\";", "sc.Value", "BindingMode.OneWayToSource")]
	[InlineData("public unsafe string this[int i] { get => \"\"; set { } }", "sc[0]", "BindingMode.TwoWay")]
	[InlineData("public MySourceClass? Child; public unsafe string Value = \"\";", "sc.Child?.Value", "BindingMode.TwoWay")]
	[InlineData("public struct ChildData { public string Name { get; set; } } public ChildData Child { get; unsafe set; }", "sc.Child.Name", "BindingMode.TwoWay")]
	public void CreateUnsafeAcceptsUnsafeMemberPaths(string member, string path, string mode)
	{
		var source = CreateUnsafeMemberSource(member, path, "Binding.CreateUnsafe", mode);
		var result = SourceGenHelpers.RunWithMemorySafetyRules(source, updatedMemorySafetyRules: true, allowUnsafe: true);

		Assert.DoesNotContain(result.SourceCompilationDiagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
		Assert.Empty(result.SourceGeneratorDiagnostics);
		Assert.NotEmpty(SourceGenHelpers.GetGeneratedBindingSource(result));
		Assert.DoesNotContain(result.GeneratedCodeCompilationDiagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
	}

	[Theory]
	[InlineData("public")]
	[InlineData("public unsafe")]
	public void CreateUnsafeOutsideUnsafeBlockReportsError(string modifiers)
	{
		var source = $$"""
			using Microsoft.Maui.Controls;
			public class Model
			{
				public string Value { get; set; } = "";
				{{modifiers}} BindingBase Create()
				{
					unsafe { }
					return Binding.CreateUnsafe(static (Model model) => model.Value);
				}
			}
			""";
		var result = SourceGenHelpers.RunWithMemorySafetyRules(source, updatedMemorySafetyRules: true, allowUnsafe: true);

		Assert.DoesNotContain(result.SourceCompilationDiagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
		var diagnostic = Assert.Single(result.SourceGeneratorDiagnostics);
		Assert.Equal("BSG0013", diagnostic.Id);
		Assert.Contains("CreateUnsafe must be called inside an unsafe block", diagnostic.GetMessage(), StringComparison.Ordinal);
		Assert.DoesNotContain(result.GeneratedFiles.Keys, key => key.StartsWith(SourceGenHelpers.BindingGeneratedSourceHintNamePrefix, StringComparison.Ordinal));
	}

	[Fact]
	public void CreateStillRejectsUnsafeMembers()
	{
		var source = CreateUnsafeMemberSource("public unsafe string Value = \"\";", "sc.Value", "Binding.Create");
		var result = SourceGenHelpers.RunWithMemorySafetyRules(source, updatedMemorySafetyRules: true, allowUnsafe: true);

		Assert.DoesNotContain(result.SourceCompilationDiagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
		Assert.Equal("BSG0012", Assert.Single(result.SourceGeneratorDiagnostics).Id);
	}

	// The interceptable location encodes the length of the method name.
	static string WithoutLocations(string code)
		=> string.Join(Environment.NewLine, code.Split(Environment.NewLine).Where(line => !line.Contains("InterceptsLocationAttribute(1,", StringComparison.Ordinal)));

	// The caller discharges the member's obligation in its own unsafe block, which must not carry over to generated code.
	static string CreateUnsafeMemberSource(string member, string path, string method = "SetBinding", string mode = "BindingMode.OneWay", bool unsafeBlock = true) => $$"""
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
						{{(method.StartsWith("SetBinding", StringComparison.Ordinal) ? $"label.{method}(Label.TextProperty, " : $"_ = {method}(")}}static (MySourceClass sc) => {{path}}, {{mode}});
					}
				}
			}
		}
		""";
}
