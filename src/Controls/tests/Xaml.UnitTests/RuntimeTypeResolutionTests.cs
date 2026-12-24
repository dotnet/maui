using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Loader;
using Xunit;
using static Microsoft.Maui.Controls.Xaml.UnitTests.MockSourceGenerator;

namespace Microsoft.Maui.Controls.Xaml.UnitTests;

[Collection("Xaml Inflation")]
public class RuntimeTypeResolutionTests
{
	[Fact]
	public void SameElementNameInDifferentXmlnsResolvesIndependently()
	{
		const string xaml = """
			<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			             xmlns:item="NAMESPACE">
				<item:ConflictingLabel />
			</ContentPage>
			""";
		var one = xaml.Replace("NAMESPACE", "http://companyone.com/schemas/toolkit", StringComparison.Ordinal);
		var two = xaml.Replace("NAMESPACE", "http://companytwo.com/schemas/toolkit", StringComparison.Ordinal);

		Assert.IsType<CompanyOne.Controls.ConflictingLabel>(new ContentPage().LoadFromXaml(one).Content);
		Assert.IsType<CompanyTwo.Controls.ConflictingLabel>(new ContentPage().LoadFromXaml(two).Content);
		Assert.IsType<CompanyOne.Controls.ConflictingLabel>(new ContentPage().LoadFromXaml(one).Content);
	}

	[Fact]
	public void NestedGenericArgumentsResolveIndependently()
	{
		const string local = "clr-namespace:Microsoft.Maui.Controls.Xaml.UnitTests";
		XmlType LabelOf(string name) => new(local, nameof(RuntimeCacheGenericLabel<>),
			[new XmlType(local, nameof(RuntimeCacheGenericLabel<>), [new XmlType(XamlParser.X2009Uri, name, null)])]);

		Assert.Equal(typeof(RuntimeCacheGenericLabel<RuntimeCacheGenericLabel<string>>), Resolve(LabelOf("String")));
		Assert.Equal(typeof(RuntimeCacheGenericLabel<RuntimeCacheGenericLabel<int>>), Resolve(LabelOf("Int32")));
		Assert.Equal(typeof(RuntimeCacheGenericLabel<RuntimeCacheGenericLabel<string>>), Resolve(LabelOf("String")));
	}

	[Fact]
	public void ExtensionExpansionUsesSeparateLookup()
	{
		var xmlType = new XmlType(XamlParser.MauiUri, nameof(Binding), null);
		Assert.Equal(typeof(BindingExtension), Resolve(xmlType));
		Assert.Equal(typeof(Binding), Resolve(xmlType, expandToExtension: false));
		Assert.Equal(typeof(BindingExtension), Resolve(xmlType));
	}

	[Fact]
	public void ImplicitAssemblyIsPartOfTypeResolution()
	{
		var xmlType = new XmlType("clr-namespace:Microsoft.Maui.Controls", nameof(Label), null);
		Assert.Equal(typeof(Label), XamlParser.GetElementType(xmlType, null, typeof(Label).Assembly, true, out _));
		Assert.Null(XamlParser.GetElementType(xmlType, null, typeof(RuntimeTypeResolutionTests).Assembly, true, out var error));
		Assert.NotNull(error);
		Assert.Equal(typeof(Label), XamlParser.GetElementType(xmlType, null, typeof(Label).Assembly, true, out _));
	}

	[Fact]
	public void LateAssemblyCanIntroduceTypesAndMakeWarmMappingAmbiguous()
	{
		var id = Guid.NewGuid().ToString("N");
		var uri = $"urn:runtime-xaml:{id}";
		var shared = new XmlType(uri, "Shared", null);
		var late = new XmlType(uri, "Late", null);
		var currentAssembly = typeof(RuntimeTypeResolutionTests).Assembly;

		var first = LoadAssembly($"RuntimeXamlFirst_{id}", $$"""
			using Microsoft.Maui.Controls;
			[assembly: XmlnsDefinition("{{uri}}", "First")]
			namespace First;
			public class Shared { }
			""");
		Assert.Equal(first.GetType("First.Shared", throwOnError: true), Resolve(shared));
		Assert.Null(XamlParser.GetElementType(late, null, currentAssembly, true, out var missing));
		Assert.NotNull(missing);
		Assert.Equal(first.GetType("First.Shared", throwOnError: true), Resolve(shared));

		var second = LoadAssembly($"RuntimeXamlSecond_{id}", $$"""
			using Microsoft.Maui.Controls;
			[assembly: XmlnsDefinition("{{uri}}", "Second")]
			namespace Second;
			public class Shared { }
			public class Late { }
			""");
		Assert.Null(XamlParser.GetElementType(shared, null, currentAssembly, true, out var ambiguous));
		Assert.NotNull(ambiguous);
		Assert.Contains("Ambiguous type", ambiguous.Message, StringComparison.Ordinal);
		Assert.Equal(second.GetType("Second.Late", throwOnError: true), Resolve(late));
	}

	[Fact]
	public void HotReloadClearRefreshesWarmTypeResolution()
	{
		var id = Guid.NewGuid().ToString("N");
		var uri = $"urn:runtime-xaml-hot-reload:{id}";
		var assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName($"RuntimeXamlHotReload_{id}"), AssemblyBuilderAccess.RunAndCollect);
		var currentAssembly = typeof(RuntimeTypeResolutionTests).Assembly;
		var constructor = typeof(XmlnsDefinitionAttribute).GetConstructor([typeof(string), typeof(string)]);
		var assemblyName = typeof(XmlnsDefinitionAttribute).GetProperty(nameof(XmlnsDefinitionAttribute.AssemblyName));

		void AddMapping(string clrNamespace) => assembly.SetCustomAttribute(new CustomAttributeBuilder(
			constructor, [uri, clrNamespace], [assemblyName], [currentAssembly.FullName]));

		var xmlType = new XmlType(uri, "ConflictingLabel", null);
		AddMapping("CompanyOne.Controls");
		Assert.Equal(typeof(CompanyOne.Controls.ConflictingLabel), Resolve(xmlType));
		AddMapping("CompanyTwo.Controls");

		XamlIncrementalHotReloadHandler.ClearCache([typeof(CompanyTwo.Controls.ConflictingLabel)]);

		Assert.Null(XamlParser.GetElementType(xmlType, null, currentAssembly, true, out var error));
		Assert.NotNull(error);
		Assert.Contains("Ambiguous type", error.Message, StringComparison.Ordinal);
		GC.KeepAlive(assembly);
	}

	[Fact]
	public void CollectionAddStillConvertsValuesWhenInflatedAgain()
	{
		const string xaml = """
			<local:RuntimeCacheCollectionView xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			                                 xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			                                 xmlns:local="clr-namespace:Microsoft.Maui.Controls.Xaml.UnitTests"
			                                 x:Class="Microsoft.Maui.Controls.Xaml.UnitTests.RuntimeCacheCollectionView">
				<x:String>42</x:String>
			</local:RuntimeCacheCollectionView>
			""";

		for (int i = 0; i < 2; i++)
			Assert.Equal(42, Assert.Single(new RuntimeCacheCollectionView().LoadFromXaml(xaml).Items.Values));
	}

	static Assembly LoadAssembly(string name, string source)
	{
		using var stream = new MemoryStream();
		var result = CreateMauiCompilation(name).WithAdditionalSource(source).Emit(stream);
		Assert.True(result.Success, string.Join(Environment.NewLine, result.Diagnostics));
		stream.Position = 0;
		return AssemblyLoadContext.Default.LoadFromStream(stream);
	}

	static Type Resolve(XmlType type, bool expandToExtension = true)
	{
		var resolved = XamlParser.GetElementType(type, null, typeof(RuntimeTypeResolutionTests).Assembly, expandToExtension, out var error);
		Assert.Null(error);
		return resolved;
	}
}

public class RuntimeCacheGenericLabel<T> : Label;

[ContentProperty(nameof(Items))]
public class RuntimeCacheCollectionView : ContentView
{
	public IntCollection Items { get; } = new();

	public sealed class IntCollection : IEnumerable
	{
		public List<int> Values { get; } = [];

		public void Add(int value, bool unused) => throw new NotSupportedException();
		public void Add(int value) => Values.Add(value);
		IEnumerator IEnumerable.GetEnumerator() => Values.GetEnumerator();
	}
}
