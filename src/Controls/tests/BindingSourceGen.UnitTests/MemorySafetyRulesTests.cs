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
}
