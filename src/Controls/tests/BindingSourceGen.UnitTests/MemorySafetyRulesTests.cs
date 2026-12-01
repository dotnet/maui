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
	[InlineData("private string Value { unsafe get; set; } = \"\";", "sc.Value")]
	[InlineData("private string Value { get; unsafe set; } = \"\";", "sc.Value")]
	[InlineData("public string Value { unsafe get; set; } = \"\";", "sc.Value")]
	[InlineData("public unsafe string this[int index] => \"\";", "sc[0]")]
	[InlineData("public MySourceClass? Child; public unsafe string Value = \"\";", "sc.Child?.Value")]
	public void UpdatedRulesRejectMembersThatRequireUnsafeContext(string member, string path)
	{
		var result = SourceGenHelpers.RunWithMemorySafetyRules(CreateUnsafeMemberSource(member, path), updatedMemorySafetyRules: true, allowUnsafe: true);

		Assert.DoesNotContain(result.SourceCompilationDiagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
		var diagnostic = Assert.Single(result.SourceGeneratorDiagnostics);
		Assert.Equal("BSG0012", diagnostic.Id);
		Assert.DoesNotContain(result.GeneratedFiles.Keys, key => key.StartsWith(SourceGenHelpers.BindingGeneratedSourceHintNamePrefix, StringComparison.Ordinal));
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

	// The caller discharges the member's obligation in its own unsafe block, which must not carry over to generated code.
	static string CreateUnsafeMemberSource(string member, string path) => $$"""
		using Microsoft.Maui.Controls;

		namespace MyNamespace
		{
			public class MySourceClass
			{
				{{member}}

				public void SetBinding()
				{
					var label = new Label();
					unsafe
					{
						label.SetBinding(Label.TextProperty, static (MySourceClass sc) => {{path}});
					}
				}
			}
		}
		""";
}
