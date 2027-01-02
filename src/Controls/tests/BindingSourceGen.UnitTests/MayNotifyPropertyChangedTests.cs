using System.ComponentModel;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Maui.Controls.BindingSourceGen;
using Xunit;

namespace BindingSourceGen.UnitTests;

// Generated bindings don't box or observe objects whose type can't implement INotifyPropertyChanged at runtime.
public class MayNotifyPropertyChangedTests
{
	static readonly MetadataReference[] References =
	[
		MetadataReference.CreateFromFile(typeof(object).GetTypeInfo().Assembly.Location),
		MetadataReference.CreateFromFile(typeof(INotifyPropertyChanged).GetTypeInfo().Assembly.Location),
		MetadataReference.CreateFromFile(AssemblyLoadContext.Default.LoadFromAssemblyName(new AssemblyName("System.Runtime")).Location),
	];

	[Theory]
	[InlineData("string", false)]
	[InlineData("int", false)]
	[InlineData("int?", false)]
	[InlineData("System.DateTime", false)]
	[InlineData("System.DayOfWeek", false)]
	[InlineData("System.Action", false)]
	[InlineData("int[]", false)]
	[InlineData("Notifying[]", false)]
	// A sealed class or a struct of the core library can't notify in any version of it.
	[InlineData("System.Version", false)]
	[InlineData("System.Collections.Generic.KeyValuePair<int, int>", false)]
	// A subclass or an implementation can notify.
	[InlineData("object", true)]
	[InlineData("System.Collections.Generic.List<int>", true)]
	[InlineData("System.IComparable", true)]
	[InlineData("T", true)]
	[InlineData("Notifying", true)]
	[InlineData("NotifyingStruct", true)]
	[InlineData("NotifyingStruct?", true)]
	// An IL weaver or a source generator can add the interface to a type of the compilation.
	[InlineData("SourceSealedClass", true)]
	[InlineData("SourceStruct", true)]
	[InlineData("SourceStruct?", true)]
	// The application can run with another version of a referenced assembly, in which a type implements the interface.
	[InlineData("ExternalSealedClass", true)]
	[InlineData("ExternalStruct", true)]
	public void ClassifiesTypes(string type, bool mayNotify)
	{
		var compilation = CSharpCompilation.Create("Probe",
			[CSharpSyntaxTree.ParseText($$"""
				#nullable enable
				using System.ComponentModel;

				public class Notifying : INotifyPropertyChanged { public event PropertyChangedEventHandler? PropertyChanged; }
				public struct NotifyingStruct : INotifyPropertyChanged { public event PropertyChangedEventHandler? PropertyChanged; }
				public sealed class SourceSealedClass { }
				public struct SourceStruct { }

				public class Probe<T>
				{
					public {{type}} Value = default!;
				}
				""", cancellationToken: TestContext.Current.CancellationToken)],
			[.. References, EmitExternalLibrary()],
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
		Assert.Empty(compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(static d => d.Severity == DiagnosticSeverity.Error));

		var field = compilation.GetTypeByMetadataName("Probe`1")!.GetMembers("Value").OfType<IFieldSymbol>().Single();

		Assert.Equal(mayNotify, field.Type.MayNotifyPropertyChanged());
	}

	static MetadataReference EmitExternalLibrary()
	{
		var library = CSharpCompilation.Create("External",
			[CSharpSyntaxTree.ParseText("public sealed class ExternalSealedClass { } public struct ExternalStruct { }")],
			References,
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
		using var stream = new MemoryStream();
		Assert.True(library.Emit(stream).Success);
		return MetadataReference.CreateFromImage(stream.ToArray());
	}
}
