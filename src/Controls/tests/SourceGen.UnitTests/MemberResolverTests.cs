using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests;

public class MemberResolverTests
{
	private static bool ResolvesToStaticType(MemberResolutionResult result)
	{
		var property = typeof(MemberResolutionResult).GetProperty("ResolvesToStaticType");
		return property?.GetValue(result) is true;
	}

	private static Compilation CreateCompilation(params string[] sources)
	{
		return CSharpCompilation.Create(
			"TestAssembly",
			sources.Select(source => CSharpSyntaxTree.ParseText(source)),
			[MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
	}

	// Helper to create a type symbol from C# code
	private static ITypeSymbol? GetTypeSymbol(string typeName, string code)
	{
		var compilation = CreateCompilation(code);

		var type = compilation.GetTypeByMetadataName(typeName);
		return type;
	}

	private static ITypeSymbol GetPageType() => GetTypeSymbol("TestApp.MainPage",
@"namespace TestApp {
	public class MainPage {
		public string Title { get; set; }
		public string LocalOnly { get; set; }
		public string SharedName { get; set; }
	}
}")!;

	private static ITypeSymbol GetViewModelType() => GetTypeSymbol("TestApp.ViewModel",
@"namespace TestApp {
	public class ViewModel {
		public string Name { get; set; }
		public string DataTypeOnly { get; set; }
		public string SharedName { get; set; }
		public User User { get; set; }
	}
	public class User {
		public string DisplayName { get; set; }
	}
}")!;

	[Fact]
	public void Resolve_ThisPrefix_ReturnsForcedThis()
	{
		var result = MemberResolver.Resolve("this.Title", GetPageType(), GetViewModelType());

		Assert.Equal(MemberLocation.ForcedThis, result.Location);
		Assert.Equal("Title", result.Expression);
		Assert.Equal("Title", result.RootIdentifier);
		Assert.True(result.IsLocal);
		Assert.False(result.IsBinding);
	}

	[Fact]
	public void Resolve_DotPrefix_ReturnsForcedDataType()
	{
		var result = MemberResolver.Resolve(".Name", GetPageType(), GetViewModelType());

		Assert.Equal(MemberLocation.ForcedDataType, result.Location);
		Assert.Equal("Name", result.Expression);
		Assert.Equal("Name", result.RootIdentifier);
		Assert.True(result.IsBinding);
		Assert.False(result.IsLocal);
	}

	[Fact]
	public void Resolve_BindingContextPrefix_ReturnsForcedDataType()
	{
		var result = MemberResolver.Resolve("BindingContext.Name", GetPageType(), GetViewModelType());

		Assert.Equal(MemberLocation.ForcedDataType, result.Location);
		Assert.Equal("Name", result.Expression);
		Assert.Equal("Name", result.RootIdentifier);
		Assert.True(result.IsBinding);
	}

	[Fact]
	public void Resolve_OnlyOnThis_ReturnsThis()
	{
		var result = MemberResolver.Resolve("LocalOnly", GetPageType(), GetViewModelType());

		Assert.Equal(MemberLocation.This, result.Location);
		Assert.Equal("LocalOnly", result.Expression);
		Assert.True(result.IsLocal);
	}

	[Fact]
	public void Resolve_OnlyOnDataType_ReturnsDataType()
	{
		var result = MemberResolver.Resolve("DataTypeOnly", GetPageType(), GetViewModelType());

		Assert.Equal(MemberLocation.DataType, result.Location);
		Assert.Equal("DataTypeOnly", result.Expression);
		Assert.True(result.IsBinding);
	}

	[Fact]
	public void Resolve_OnBoth_ReturnsBoth()
	{
		var result = MemberResolver.Resolve("SharedName", GetPageType(), GetViewModelType());

		Assert.Equal(MemberLocation.Both, result.Location);
		Assert.True(result.IsAmbiguous);
	}

	[Fact]
	public void Resolve_OnNeither_ReturnsNeither()
	{
		var result = MemberResolver.Resolve("NonExistent", GetPageType(), GetViewModelType());

		Assert.Equal(MemberLocation.Neither, result.Location);
		Assert.True(result.IsNotFound);
	}

	[Fact]
	public void Resolve_NestedProperty_ResolvesRoot()
	{
		var result = MemberResolver.Resolve("User.DisplayName", GetPageType(), GetViewModelType());

		Assert.Equal(MemberLocation.DataType, result.Location);
		Assert.Equal("User.DisplayName", result.Expression);
		Assert.Equal("User", result.RootIdentifier);
	}

	[Fact]
	public void Resolve_WithMethodCall_ResolvesRoot()
	{
		var result = MemberResolver.Resolve("User.ToString()", GetPageType(), GetViewModelType());

		Assert.Equal(MemberLocation.DataType, result.Location);
		Assert.Equal("User", result.RootIdentifier);
	}

	[Fact]
	public void Resolve_NullDataType_OnlyChecksThis()
	{
		var result = MemberResolver.Resolve("Title", GetPageType(), null);

		Assert.Equal(MemberLocation.This, result.Location);
	}

	[Fact]
	public void Resolve_NullThisType_OnlyChecksDataType()
	{
		var result = MemberResolver.Resolve("Name", null, GetViewModelType());

		Assert.Equal(MemberLocation.DataType, result.Location);
	}

	[Fact]
	public void Resolve_BothNull_ReturnsNeither()
	{
		var result = MemberResolver.Resolve("Anything", null, null);

		Assert.Equal(MemberLocation.Neither, result.Location);
	}

	[Fact]
	public void Resolve_ExpressionWithOperators_ResolvesFirstIdentifier()
	{
		var result = MemberResolver.Resolve("User.Age > 18", GetPageType(), GetViewModelType());

		Assert.Equal(MemberLocation.DataType, result.Location);
		Assert.Equal("User", result.RootIdentifier);
	}

	[Fact]
	public void Resolve_DotPrefixWithNestedPath_Works()
	{
		var result = MemberResolver.Resolve(".User.DisplayName", GetPageType(), GetViewModelType());

		Assert.Equal(MemberLocation.ForcedDataType, result.Location);
		Assert.Equal("User.DisplayName", result.Expression);
		Assert.Equal("User", result.RootIdentifier);
	}

	[Theory]
	[InlineData("DateTime.Now")]
	[InlineData("DateTime.Now.ToString()")]
	[InlineData("System.DateTime.UtcNow")]
	[InlineData("global::System.DateTime.Today")]
	[InlineData("string.Empty")]
	[InlineData("int.MaxValue")]
	public void Resolve_StaticMemberAccess_RecognizesTypeRoot(string expression)
	{
		var compilation = CreateCompilation("global using System;");

		var result = MemberResolver.Resolve(expression, GetPageType(), GetViewModelType(), compilation);

		Assert.Equal(MemberLocation.Neither, result.Location);
		Assert.True(ResolvesToStaticType(result));
	}

	[Theory]
	[InlineData("global using Dt = System.DateTime;", "Dt.Now")]
	[InlineData("global using Sys = System;", "Sys.DateTime.Now")]
	public void Resolve_GlobalUsingAlias_RecognizesTypeRoot(string globalUsing, string expression)
	{
		var compilation = CreateCompilation(globalUsing);

		var result = MemberResolver.Resolve(expression, GetPageType(), GetViewModelType(), compilation);

		Assert.Equal(MemberLocation.Neither, result.Location);
		Assert.True(ResolvesToStaticType(result));
	}

	[Theory]
	[InlineData("DateTime")]
	[InlineData("DateTimeProperty")]
	public void Resolve_BareIdentifier_DoesNotResolveAsStaticMemberAccess(string expression)
	{
		var compilation = CreateCompilation("global using System;");

		var result = MemberResolver.Resolve(expression, GetPageType(), GetViewModelType(), compilation);

		Assert.Equal(MemberLocation.Neither, result.Location);
		Assert.False(ResolvesToStaticType(result));
	}

	[Fact]
	public void Resolve_FileScopedUsing_DoesNotApplyToGeneratedExpression()
	{
		var compilation = CreateCompilation("using System;");

		var result = MemberResolver.Resolve("DateTime.Now", GetPageType(), GetViewModelType(), compilation);

		Assert.Equal(MemberLocation.Neither, result.Location);
		Assert.False(ResolvesToStaticType(result));
	}

	[Fact]
	public void Resolve_MemberInheritedFromInterface_ReturnsDataType()
	{
		var compilation = CreateCompilation(
"""
namespace TestApp;

public interface IBaseViewModel
{
	string Name { get; }
}

public interface IViewModel : IBaseViewModel
{
}
""");
		var dataType = compilation.GetTypeByMetadataName("TestApp.IViewModel");

		var result = MemberResolver.Resolve("Name", GetPageType(), dataType);

		Assert.Equal(MemberLocation.DataType, result.Location);
	}

	[Theory]
	[InlineData(".Name", "Name")]
	[InlineData("!.IsBusy", "!IsBusy")]
	[InlineData(".A && .B", "A && B")]
	[InlineData("(.A ?? .B).Length", "(A ?? B).Length")]
	[InlineData("Foo(.A, .B)", "Foo(A, B)")]
	[InlineData("x ? .A : .B", "x ? A : B")]
	[InlineData("a.B", "a.B")]
	[InlineData("a?.B", "a?.B")]
	[InlineData("a!.B", "a!.B")]
	[InlineData("a! .B", "a! .B")]
	[InlineData("a !.B", "a !.B")]
	[InlineData("a /* before */ ! /* after */ .B", "a /* before */ ! /* after */ .B")]
	[InlineData("! /* negation */ .B", "! /* negation */ B")]
	[InlineData("++ /* increment */ .B", "++ /* increment */ B")]
	[InlineData("--.B", "--B")]
	[InlineData("new[] { 1, 2 }.Length + .Offset", "new[] { 1, 2 }.Length + Offset")]
	[InlineData("new Foo { Value = .Name }.Value", "new Foo { Value = Name }.Value")]
	[InlineData("(a).B", "(a).B")]
	[InlineData("(int?).B", "(int?)B")]
	[InlineData("nameof(int.MaxValue).Length + .Offset", "nameof(int.MaxValue).Length + Offset")]
	[InlineData("sizeof(int).ToString() + .Name", "sizeof(int).ToString() + Name")]
	[InlineData("a[0].B", "a[0].B")]
	[InlineData("this.A", "this.A")]
	[InlineData("string.Empty", "string.Empty")]
	[InlineData("\"x\".Length", "\"x\".Length")]
	[InlineData("\"\"\"\nabc\n\"\"\".Length + .Offset", "\"\"\"\nabc\n\"\"\".Length + Offset")]
	[InlineData("\"abc\"u8.Length + .Offset", "\"abc\"u8.Length + Offset")]
	[InlineData("\"\"\"abc\"\"\"u8.Length + .Offset", "\"\"\"abc\"\"\"u8.Length + Offset")]
	[InlineData("\"\"\"\nabc\n\"\"\"u8.Length + .Offset", "\"\"\"\nabc\n\"\"\"u8.Length + Offset")]
	[InlineData("a[..2]", "a[..2]")]
	[InlineData(".5 * .A", ".5 * A")]
	[InlineData("Value >.Limit", "Value >Limit")]
	[InlineData("x >= .A", "x >= A")]
	[InlineData("A < B && C >.D", "A < B && C >D")]
	[InlineData("A < (B) > .C", "A < (B) > C")]
	[InlineData("Generic<Value> >.Limit", "Generic<Value> >Limit")]
	[InlineData("Foo<T>.B", "Foo<T>.B")]
	[InlineData("Dictionary<string, int>.Empty", "Dictionary<string, int>.Empty")]
	public void StripBindingContextDotPrefixes_OnlyRemovesPrefixDots(string input, string expected)
	{
		Assert.Equal(expected, CSharpExpressionHelpers.StripBindingContextDotPrefixes(input));
	}

	[Fact]
	public void StripBindingContextDotPrefixes_KeepLeading()
	{
		Assert.Equal(".A && B", CSharpExpressionHelpers.StripBindingContextDotPrefixes(".A && .B", keepLeading: true));
	}

	[Fact]
	public void StripBindingContextDotPrefixes_ReportsPrefixedIdentifiers()
	{
		var stripped = CSharpExpressionHelpers.StripBindingContextDotPrefixes(".A && this.B != .C(.D) && E.F", out var prefixed, keepLeading: true);

		Assert.Equal(".A && this.B != C(D) && E.F", stripped);
		Assert.NotNull(prefixed);
		Assert.Equal(new[] { "A", "C", "D" }, prefixed!.OrderBy(n => n, StringComparer.Ordinal));
	}

	[Fact]
	public void StripBindingContextDotPrefixes_OnlyRewritesInterpolationExpressions()
	{
		var stripped = CSharpExpressionHelpers.StripBindingContextDotPrefixes(
			"$\".NotAnExpression {.Amount,8:0.00 .units} {User! .Name} {.Other}\"", out var prefixed, keepLeading: true);

		Assert.Equal("$\".NotAnExpression {Amount,8:0.00 .units} {User! .Name} {Other}\"", stripped);
		Assert.NotNull(prefixed);
		Assert.Equal(new[] { "Amount", "Other" }, prefixed!.OrderBy(n => n, StringComparer.Ordinal));
	}

	[Fact]
	public void Resolve_DataTypeIsThisType_ReturnsDataType()
	{
		var page = GetPageType();
		var result = MemberResolver.Resolve("SharedName", page, page);

		Assert.Equal(MemberLocation.DataType, result.Location);
	}
}
