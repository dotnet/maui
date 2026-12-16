using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.Maui.Controls.BindingSourceGen;
using Xunit;

namespace BindingSourceGen.UnitTests;

internal static class AssertExtensions
{
	internal static string SingleReadGetter(string reads, string result, string? conversion = null) => $$"""
		getter: source => {
			{{reads}}
			{{(conversion is null ? "" : $"int bindingValue = {result};")}}
			return ({{conversion ?? result}}, true);
		},
		""";

	internal static string GuardedGetter(string value, string checks) => $$"""
		getter: source => {
			try
			{
				return ({{value}}, true);
			}
			catch (global::System.NullReferenceException)
			{
				if (global::System.AppContext.TryGetSwitch("Microsoft.Maui.Controls.SwallowCompiledBindingExceptions", out var swallow) && swallow)
					return (default!, false);

				try
				{
					throw;
				}
				catch (global::System.NullReferenceException) when (!({{checks}}))
				{
					return (default!, false);
				}
			}
		},
		""";

	internal static void CodeIsEqual(string expectedCode, string actualCode)
	{
		var expectedLines = SplitCode(expectedCode);
		var actualLines = SplitCode(actualCode);

		foreach (var (expectedLine, actualLine) in expectedLines.Zip(actualLines))
		{
			Assert.Equal(expectedLine, actualLine);
		}

		Assert.Equal(expectedLines.Count(), actualLines.Count());
	}

	internal static void BindingsAreEqual(BindingInvocationDescription expectedBinding, CodeGeneratorResult codeGeneratorResult)
	{
		AssertNoDiagnostics(codeGeneratorResult);
		Assert.NotNull(codeGeneratorResult.Binding);

		// Skip interceptable location
		Assert.Equal(expectedBinding.SimpleLocation, codeGeneratorResult.Binding.SimpleLocation);
		Assert.Equal(expectedBinding.SourceType, codeGeneratorResult.Binding.SourceType);
		Assert.Equal(expectedBinding.PropertyType, codeGeneratorResult.Binding.PropertyType);
		Assert.Equal(expectedBinding.Path, codeGeneratorResult.Binding.Path);
		Assert.Equal(expectedBinding.SetterOptions, codeGeneratorResult.Binding.SetterOptions);
		Assert.Equal(expectedBinding.NullableContextEnabled, codeGeneratorResult.Binding.NullableContextEnabled);
		Assert.Equal(expectedBinding.MethodType, codeGeneratorResult.Binding.MethodType);

	}

	private static IEnumerable<string> SplitCode(string code)
		=> code.Split(Environment.NewLine)
			.Select(static line => line.Trim())
			.Where(static line => !string.IsNullOrWhiteSpace(line));

	internal static void AssertNoDiagnostics(CodeGeneratorResult codeGeneratorResult)
	{
		AssertNoDiagnostics(codeGeneratorResult.SourceCompilationDiagnostics, "Source compilation");
		AssertNoDiagnostics(codeGeneratorResult.SourceGeneratorDiagnostics, "Source generator");
		AssertNoDiagnostics(codeGeneratorResult.GeneratedCodeCompilationDiagnostics, "Generated code compilation");
	}

	internal static void AssertNoDiagnostics(ImmutableArray<Diagnostic> diagnostics, string name)
	{
		if (diagnostics.Any())
		{
			var errorMessages = diagnostics.Select(error => error.ToString());
			throw new Exception($"\n{name} diagnostics: {string.Join(Environment.NewLine, errorMessages)}");
		}
	}

}
