using System;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Maui.Controls.Xaml.UnitTests.SourceGen;
using Xunit;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests;

public class QueryPropertyCompatibilityTests
{
	[Fact]
	public void ReferencedAssemblyIsNotProcessed()
	{
		var reference = EmitReference("""
			using Microsoft.Maui.Controls;

			[QueryProperty(nameof(Value), "value")]
			public class PrecompiledModel
			{
				public string Value { get; set; }
			}
			""");
		var compilation = SourceGeneratorDriver.CreateMauiCompilation($"QueryPropertyConsumer{Guid.NewGuid():N}")
			.AddReferences(reference)
			.AddSyntaxTrees(CSharpSyntaxTree.ParseText("""
				public sealed class Consumer
				{
					public PrecompiledModel Create() => new();
				}
				""", new CSharpParseOptions(LanguageVersion.Preview), cancellationToken: TestContext.Current.CancellationToken));
		GeneratorDriver driver = CSharpGeneratorDriver.Create(
			[new QueryPropertyGenerator().AsSourceGenerator()],
			parseOptions: new CSharpParseOptions(LanguageVersion.Preview));
		driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var updatedCompilation, out _, cancellationToken: TestContext.Current.CancellationToken);

		Assert.Empty(driver.GetRunResult().Diagnostics);
		Assert.Empty(driver.GetRunResult().GeneratedTrees);
		Assert.Empty(updatedCompilation.GetDiagnostics(cancellationToken: TestContext.Current.CancellationToken).Where(d => d.Severity == DiagnosticSeverity.Error));
	}

	static MetadataReference EmitReference(string source)
	{
		var compilation = SourceGeneratorDriver.CreateMauiCompilation($"QueryPropertyReference{Guid.NewGuid():N}")
			.AddSyntaxTrees(CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Preview), cancellationToken: TestContext.Current.CancellationToken));
		using var stream = new MemoryStream();
		var emitResult = compilation.Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
		Assert.True(emitResult.Success, string.Join(Environment.NewLine, emitResult.Diagnostics));
		return MetadataReference.CreateFromImage(stream.ToArray());
	}
}
