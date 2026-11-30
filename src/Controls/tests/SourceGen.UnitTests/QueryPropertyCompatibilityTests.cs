using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Maui.Controls.Xaml.UnitTests.SourceGen;
using Xunit;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests;

public class QueryPropertyCompatibilityTests
{
	[Fact]
	public void OlderGeneratedCodeInReferencedAssemblyStillAppliesQueryProperties()
	{
		var (assembly, image) = CompileReferenceAssembly();
		AssertGeneratorDoesNotProcessReference(image);
		var model = assembly.GetType("Compatibility.LegacyGeneratedModel", throwOnError: true)!;
		var instance = Activator.CreateInstance(model)!;

		((IQueryAttributable)instance).ApplyQueryProperties(
			new Dictionary<string, object> { ["value"] = "legacy" },
			new Dictionary<string, object>());

		Assert.Equal("legacy", model.GetProperty("Value")!.GetValue(instance));
	}

	[Fact]
	public void UngeneratedQueryPropertyInReferencedAssemblyFailsFast()
	{
		var (assembly, image) = CompileReferenceAssembly();
		AssertGeneratorDoesNotProcessReference(image);
		var model = assembly.GetType("Compatibility.LegacyHandwrittenModel", throwOnError: true)!;
		var instance = Activator.CreateInstance(model)!;

		var exception = Assert.Throws<InvalidOperationException>(() =>
			((IQueryAttributable)instance).ApplyQueryProperties(
				new Dictionary<string, object> { ["value"] = "legacy" },
				new Dictionary<string, object>()));

		Assert.Contains("source generator did not generate", exception.Message, StringComparison.Ordinal);
		Assert.Contains("Rebuild the type as partial", exception.Message, StringComparison.Ordinal);
		Assert.Contains("remove its [QueryProperty] attributes", exception.Message, StringComparison.Ordinal);
	}

	static (Assembly Assembly, byte[] Image) CompileReferenceAssembly()
	{
		var compilation = SourceGeneratorDriver.CreateMauiCompilation($"QueryPropertyReference{Guid.NewGuid():N}")
			.AddSyntaxTrees(CSharpSyntaxTree.ParseText("""
				using System;
				using System.Collections.Generic;
				using System.CodeDom.Compiler;
				using Microsoft.Maui.Controls;

				namespace Compatibility;

				[QueryProperty(nameof(Value), "value")]
				public sealed class LegacyGeneratedModel : IQueryAttributable
				{
					public string Value { get; set; }

					[GeneratedCode("Microsoft.Maui.Controls.SourceGen", "1.0.0.0")]
					void IQueryAttributable.ApplyQueryAttributes(IDictionary<string, object> query) { }

					[GeneratedCode("Microsoft.Maui.Controls.SourceGen", "1.0.0.0")]
					void IQueryAttributable.ApplyQueryProperties(IDictionary<string, object> query, IDictionary<string, object> previousQuery)
					{
						QueryPropertyConversion.ValidateGeneratedQueryProperties(this, typeof(LegacyGeneratedModel));
						if (query.TryGetValue("value", out var value))
							Value = QueryPropertyConversion.ConvertToString(query, "value", value);
					}
				}

				[QueryProperty(nameof(Value), "value")]
				public sealed class LegacyHandwrittenModel : IQueryAttributable
				{
					public string Value { get; set; }

					public void ApplyQueryAttributes(IDictionary<string, object> query) { }
				}
				""", new CSharpParseOptions(LanguageVersion.Preview), cancellationToken: TestContext.Current.CancellationToken));

		using var stream = new MemoryStream();
		var emitResult = compilation.Emit(stream, cancellationToken: TestContext.Current.CancellationToken);
		Assert.True(emitResult.Success, string.Join(Environment.NewLine, emitResult.Diagnostics));
		var image = stream.ToArray();
		stream.Position = 0;
		return (AssemblyLoadContext.Default.LoadFromStream(stream), image);
	}

	static void AssertGeneratorDoesNotProcessReference(byte[] image)
	{
		var compilation = SourceGeneratorDriver.CreateMauiCompilation($"QueryPropertyConsumer{Guid.NewGuid():N}")
			.AddReferences(MetadataReference.CreateFromImage(image))
			.AddSyntaxTrees(CSharpSyntaxTree.ParseText("""
				using Compatibility;

				public static class Consumer
				{
					public static LegacyGeneratedModel Create() => new();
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
}
