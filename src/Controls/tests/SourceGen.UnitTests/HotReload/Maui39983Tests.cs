using System;
using System.Collections.Generic;
using System.Reflection;
using Microsoft.Maui.Controls.Xaml;
using Microsoft.Maui.Graphics;
using Xunit;
using MauiResourceDictionary = Microsoft.Maui.Controls.ResourceDictionary;

namespace Microsoft.Maui.Controls.SourceGen.UnitTests.HotReload;

[Collection("XamlHotReloadTests")]
public class Maui39983Tests
{
	const string DictionarySource = """
		namespace Test39983;

		public partial class Styles : global::Microsoft.Maui.Controls.ResourceDictionary
		{
			public Styles() => InitializeComponent();
		}
		""";

	static string DictionaryXaml(string targetType, bool shared = true) => $$"""
		<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
		                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
		                    x:Class="Test39983.Styles">
		    <Style TargetType="{{targetType}}" x:Shared="{{shared}}">
		        <Setter Property="TextColor" Value="Red" />
		    </Style>
		</ResourceDictionary>
		""";

	[Fact]
	public void ImplicitStyleTargetTypeChange_DoesNotAssignReadOnlyTargetType()
	{
		using var harness = new XamlHotReloadTestHarness(nameof(ImplicitStyleTargetTypeChange_DoesNotAssignReadOnlyTargetType),
			"Test39983.Styles", DictionarySource);
		var generation = harness.Generate(DictionaryXaml("Label"), DictionaryXaml("Button"));

		Assert.DoesNotContain(").TargetType =", generation[1].UpdateComponentSource, StringComparison.Ordinal);
		harness.Compile(generation[1]);
	}

	[Fact]
	public void KeyedStyleTargetTypeChange_DoesNotAssignReadOnlyTargetType()
	{
		static string Xaml(string targetType) => $$"""
			<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			                    x:Class="Test39983.Styles">
			    <Style x:Key="Accent" TargetType="{{targetType}}">
			        <Setter Property="TextColor" Value="Red" />
			    </Style>
			</ResourceDictionary>
			""";
		using var harness = new XamlHotReloadTestHarness(nameof(KeyedStyleTargetTypeChange_DoesNotAssignReadOnlyTargetType),
			"Test39983.Styles", DictionarySource);
		var generation = harness.Generate(Xaml("Label"), Xaml("Button"));

		Assert.DoesNotContain(").TargetType =", generation[1].UpdateComponentSource, StringComparison.Ordinal);
		harness.Compile(generation[1]);
	}

	[MetadataUpdateTheory]
	[InlineData("Button", true)]
	[InlineData("Button", false)]
	[InlineData("{x:Type Button}", true)]
	public void ImplicitStyleTargetTypeChange_MovesStyleToNewTargetType(string newTargetType, bool shared)
	{
		using var harness = new XamlHotReloadTestHarness(nameof(ImplicitStyleTargetTypeChange_MovesStyleToNewTargetType),
			"Test39983.Styles", DictionarySource);
		var generation = harness.Generate(DictionaryXaml("Label", shared), DictionaryXaml(newTargetType, shared),
			DictionaryXaml("Label", shared));

		harness.RunLive(generation, live =>
		{
			var dictionary = live.GetInstance<MauiResourceDictionary>();
			var label = new Label();
			var button = new Button();
			var page = new ContentPage { Content = new VerticalStackLayout { Children = { label, button } } };
			page.Resources.MergedDictionaries.Add(dictionary);
			Assert.Equal(Colors.Red, label.TextColor);
			Assert.NotEqual(Colors.Red, button.TextColor);

			Assert.Same(dictionary, live.ApplyUpdate<MauiResourceDictionary>(1));
			Assert.False(dictionary.ContainsKey(typeof(Label).FullName!));
			Assert.Equal(typeof(Button), Assert.IsType<Style>(dictionary[typeof(Button).FullName!]).TargetType);
			Assert.NotEqual(Colors.Red, label.TextColor);
			Assert.Equal(Colors.Red, button.TextColor);

			live.ApplyUpdate<MauiResourceDictionary>(2);
			Assert.False(dictionary.ContainsKey(typeof(Button).FullName!));
			Assert.Equal(Colors.Red, label.TextColor);
			Assert.NotEqual(Colors.Red, button.TextColor);
		});
	}

	[MetadataUpdateFact]
	public void NamedImplicitStyle_RetargetsFieldAndRegistryForLaterEdits()
	{
		static IReadOnlyDictionary<string, XamlHotReloadDocument> Snapshot(string target, bool applyToDerivedTypes = false) =>
			new Dictionary<string, XamlHotReloadDocument>(StringComparer.Ordinal)
			{
				// Exercise the source-generated path only: the runtime fallback assumes an Element root for FindByName.
				["MainPage.xaml"] = new($$"""
					<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
					                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
					                    x:Class="Test39983.Styles">
					    <Style x:Name="Accent" TargetType="{{target}}" ApplyToDerivedTypes="{{applyToDerivedTypes}}" />
					</ResourceDictionary>
					""", EnableDiagnostics: false),
			};
		using var harness = new XamlHotReloadTestHarness(nameof(NamedImplicitStyle_RetargetsFieldAndRegistryForLaterEdits),
			"Test39983.Styles", DictionarySource);
		var generation = harness.GenerateDocuments(Snapshot("Label"), Snapshot("Button"), Snapshot("Button", true));

		harness.RunLive(generation, live =>
		{
			var dictionary = live.GetInstance<MauiResourceDictionary>();
			var field = dictionary.GetType().GetField("Accent", BindingFlags.Instance | BindingFlags.NonPublic);
			Assert.NotNull(field);
			var original = Assert.IsType<Style>(dictionary[typeof(Label).FullName!]);
			Assert.Same(original, field.GetValue(dictionary));
			// The first child of the dictionary has node ID 0.
			Assert.Same(original, XamlComponentRegistry.GetComponent(dictionary, "0"));

			live.ApplyUpdate<MauiResourceDictionary>(1);
			Assert.False(dictionary.ContainsKey(typeof(Label).FullName!));
			var replacement = Assert.IsType<Style>(dictionary[typeof(Button).FullName!]);
			Assert.Same(replacement, field.GetValue(dictionary));
			Assert.Same(replacement, XamlComponentRegistry.GetComponent(dictionary, "0"));
			Assert.False(replacement.ApplyToDerivedTypes);

			live.ApplyUpdate<MauiResourceDictionary>(2);
			Assert.Same(replacement, dictionary[typeof(Button).FullName!]);
			Assert.True(replacement.ApplyToDerivedTypes);
			Assert.False(original.ApplyToDerivedTypes);
		});
	}

	[MetadataUpdateFact]
	public void NamedImplicitStyle_RetargetsWithExternalNamedBaseStyle()
	{
		static IReadOnlyDictionary<string, XamlHotReloadDocument> Snapshot(string target) =>
			new Dictionary<string, XamlHotReloadDocument>(StringComparer.Ordinal)
			{
				["MainPage.xaml"] = new($$"""
					<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
					                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
					                    x:Class="Test39983.Styles">
					    <Style x:Key="Base" x:Name="BaseStyle" TargetType="VisualElement">
					        <Setter Property="BackgroundColor" Value="Red" />
					    </Style>
					    <Style x:Name="Accent" TargetType="{{target}}" BasedOn="{x:Reference BaseStyle}" />
					</ResourceDictionary>
					""", EnableDiagnostics: false),
			};
		using var harness = new XamlHotReloadTestHarness(nameof(NamedImplicitStyle_RetargetsWithExternalNamedBaseStyle),
			"Test39983.Styles", DictionarySource);
		var generation = harness.GenerateDocuments(Snapshot("Label"), Snapshot("Button"));

		harness.RunLive(generation, live =>
		{
			var dictionary = live.GetInstance<MauiResourceDictionary>();
			var baseStyle = Assert.IsType<Style>(dictionary["Base"]);
			Assert.Same(baseStyle, Assert.IsType<Style>(dictionary[typeof(Label).FullName!]).BasedOn);

			live.ApplyUpdate<MauiResourceDictionary>(1);
			Assert.False(dictionary.ContainsKey(typeof(Label).FullName!));
			var replacement = Assert.IsType<Style>(dictionary[typeof(Button).FullName!]);
			Assert.Same(baseStyle, replacement.BasedOn);
			var button = new Button { Style = replacement };
			Assert.Equal(Colors.Red, button.BackgroundColor);
		});
	}

	[MetadataUpdateFact]
	public void RetargetWithForwardNamedBase_LeavesLiveDictionaryUnchanged()
	{
		const string derivedTypes = """
			namespace Test39983;
			public class DerivedLabel : global::Microsoft.Maui.Controls.Label { }
			public class DerivedButton : global::Microsoft.Maui.Controls.Button { }
			""";
		static IReadOnlyDictionary<string, XamlHotReloadDocument> Snapshot(string target) =>
			new Dictionary<string, XamlHotReloadDocument>(StringComparer.Ordinal)
			{
				["MainPage.xaml"] = new($$"""
					<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
					                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
					                    xmlns:local="clr-namespace:Test39983"
					                    x:Class="Test39983.Styles">
					    <Style x:Name="Accent" TargetType="local:Derived{{target}}" BasedOn="{x:Reference BaseStyle}" />
					    <Style x:Name="BaseStyle" TargetType="{{target}}" />
					</ResourceDictionary>
					""", EnableDiagnostics: false, LazyRD: false, TrimmableStyles: "false"),
			};
		using var harness = new XamlHotReloadTestHarness(nameof(RetargetWithForwardNamedBase_LeavesLiveDictionaryUnchanged),
			"Test39983.Styles", DictionarySource, additionalSources: [derivedTypes]);
		var generations = harness.GenerateDocuments(Snapshot("Label"), Snapshot("Button"));

		harness.RunLive(generations, live =>
		{
			var dictionary = live.GetInstance<MauiResourceDictionary>();
			var labelKey = typeof(Label).FullName!;
			var accent = Assert.IsType<Style>(dictionary["Test39983.DerivedLabel"]);
			var baseStyle = Assert.IsType<Style>(dictionary[labelKey]);
			Assert.Same(baseStyle, accent.BasedOn);

			Assert.Same(dictionary, live.ApplyUpdate<MauiResourceDictionary>(1));
			Assert.Same(accent, dictionary["Test39983.DerivedLabel"]);
			Assert.Same(baseStyle, dictionary[labelKey]);
			Assert.Same(baseStyle, accent.BasedOn);
			Assert.False(dictionary.ContainsKey("Test39983.DerivedButton"));
			Assert.False(dictionary.ContainsKey(typeof(Button).FullName!));

			var fresh = live.CreateInstance<MauiResourceDictionary>();
			var newBase = Assert.IsType<Style>(fresh[typeof(Button).FullName!]);
			var newAccent = Assert.IsType<Style>(fresh["Test39983.DerivedButton"]);
			Assert.Same(newBase, newAccent.BasedOn);
		});
	}

	[MetadataUpdateTheory]
	[InlineData(true)]
	[InlineData(false)]
	public void RetargetWithNamedStyleConsumer_LeavesLiveDictionaryUnchanged(bool keepReference)
	{
		static IReadOnlyDictionary<string, XamlHotReloadDocument> Snapshot(string target, string color, bool hasReference) =>
			new Dictionary<string, XamlHotReloadDocument>
			{
				["MainPage.xaml"] = new($$"""
					<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
					                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
					                    x:Class="Test39983.Styles">
					    <Style x:Name="BaseStyle" TargetType="{{target}}">
					        <Setter Property="VisualElement.BackgroundColor" Value="{{color}}" />
					    </Style>
					    <Style x:Key="Derived" TargetType="Label"{{(hasReference ? " BasedOn=\"{x:Reference BaseStyle}\"" : "")}} />
					</ResourceDictionary>
					""", EnableDiagnostics: false, LazyRD: false, TrimmableStyles: "false"),
			};
		using var harness = new XamlHotReloadTestHarness(nameof(RetargetWithNamedStyleConsumer_LeavesLiveDictionaryUnchanged),
			"Test39983.Styles", DictionarySource);
		var generations = harness.GenerateDocuments(Snapshot("View", "Red", true), Snapshot("VisualElement", "Blue", keepReference));

		harness.RunLive(generations, live =>
		{
			var dictionary = live.GetInstance<MauiResourceDictionary>();
			var oldKey = typeof(View).FullName!;
			var newKey = typeof(VisualElement).FullName!;
			var original = Assert.IsType<Style>(dictionary[oldKey]);
			var derived = Assert.IsType<Style>(dictionary["Derived"]);
			Assert.Same(original, derived.BasedOn);
			Assert.Equal(Colors.Red, new Label { Style = derived }.BackgroundColor);

			Assert.Same(dictionary, live.ApplyUpdate<MauiResourceDictionary>(1));
			Assert.Same(original, dictionary[oldKey]);
			Assert.False(dictionary.ContainsKey(newKey));
			Assert.Same(derived, dictionary["Derived"]);
			Assert.Same(original, derived.BasedOn);
			Assert.Equal(Colors.Red, new Label { Style = derived }.BackgroundColor);

			var fresh = live.CreateInstance<MauiResourceDictionary>();
			Assert.False(fresh.ContainsKey(oldKey));
			var freshDerived = Assert.IsType<Style>(fresh["Derived"]);
			var replacement = Assert.IsType<Style>(fresh[newKey]);
			Assert.Equal(Colors.Blue, new Label { Style = replacement }.BackgroundColor);
			if (keepReference)
				Assert.Same(replacement, freshDerived.BasedOn);
			else
				Assert.Null(freshDerived.BasedOn);
		});
	}

	[MetadataUpdateTheory]
	[InlineData("Accent", false)]
	[InlineData("TemplateLabel", false)]
	[InlineData("TemplateLabel", true)]
	public void RetargetWithTemplateReference_RespectsNameScope(string localName, bool includeIgnoredName)
	{
		IReadOnlyDictionary<string, XamlHotReloadDocument> Snapshot(string target) =>
			new Dictionary<string, XamlHotReloadDocument>
			{
				["MainPage.xaml"] = new($$"""
					<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
					                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
					                    xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006"
					                    xmlns:ignored="clr-namespace:Ignored"
					                    mc:Ignorable="ignored"
					                    x:Class="Test39983.Styles">
					    <Style x:Name="Accent" TargetType="{{target}}">
					        <Setter Property="TextColor" Value="Red" />
					    </Style>
					    <ControlTemplate x:Key="Template">
					        <VerticalStackLayout>
					            <Label BindingContext="{x:Reference Accent}" />
					            <Label x:Name="{{localName}}" />
					            {{(includeIgnoredName ? "<ignored:Label x:Name=\"Accent\" />" : "")}}
					        </VerticalStackLayout>
					    </ControlTemplate>
					</ResourceDictionary>
					""", EnableDiagnostics: false, LazyRD: false, TrimmableStyles: "false"),
			};
		using var harness = new XamlHotReloadTestHarness(nameof(RetargetWithTemplateReference_RespectsNameScope),
			"Test39983.Styles", DictionarySource);
		var generations = harness.GenerateDocuments(Snapshot("Label"), Snapshot("Button"));

		harness.RunLive(generations, live =>
		{
			var dictionary = live.GetInstance<MauiResourceDictionary>();
			var template = Assert.IsType<ControlTemplate>(dictionary["Template"]);
			var content = Assert.IsType<VerticalStackLayout>(template.CreateContent());
			var oldKey = typeof(Label).FullName!;
			var newKey = typeof(Button).FullName!;
			var originalStyle = Assert.IsType<Style>(dictionary[oldKey]);
			var isLocal = localName == "Accent";
			var expectedReference = isLocal ? (object)content.Children[1] : originalStyle;
			Assert.Same(expectedReference, ((Label)content.Children[0]).BindingContext);
			var label = new Label();
			var button = new Button();
			var page = new ContentPage { Content = new VerticalStackLayout { Children = { label, button } } };
			page.Resources.MergedDictionaries.Add(dictionary);
			Assert.Equal(Colors.Red, label.TextColor);
			Assert.NotEqual(Colors.Red, button.TextColor);

			Assert.Same(dictionary, live.ApplyUpdate<MauiResourceDictionary>(1));
			Assert.Same(template, dictionary["Template"]);
			Assert.Same(expectedReference, ((Label)content.Children[0]).BindingContext);
			if (!isLocal)
			{
				Assert.Same(originalStyle, dictionary[oldKey]);
				Assert.False(dictionary.ContainsKey(newKey));
				Assert.Equal(Colors.Red, label.TextColor);
				Assert.NotEqual(Colors.Red, button.TextColor);
				return;
			}

			Assert.False(dictionary.ContainsKey(oldKey));
			Assert.Equal(typeof(Button), Assert.IsType<Style>(dictionary[newKey]).TargetType);
			Assert.NotEqual(Colors.Red, label.TextColor);
			Assert.Equal(Colors.Red, button.TextColor);
			var newContent = Assert.IsType<VerticalStackLayout>(template.CreateContent());
			Assert.Same(newContent.Children[1], ((Label)newContent.Children[0]).BindingContext);
		});
	}

	[MetadataUpdateTheory]
	[InlineData(false)]
	[InlineData(true)]
	public void RetargetWithLocalReference_DoesNotTreatItAsAnIncomingReference(bool replaceConsumer)
	{
		IReadOnlyDictionary<string, XamlHotReloadDocument> Snapshot(bool after) => new Dictionary<string, XamlHotReloadDocument>
		{
			["MainPage.xaml"] = new($$"""
				<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
				                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
				                    xmlns:local="clr-namespace:Test39983"
				                    x:Class="Test39983.Styles">
				    <Style x:Name="Accent" TargetType="{{(after ? "Button" : "Label")}}" />
				    <Style {{(replaceConsumer ? "x:Name=\"Consumer\"" : "x:Key=\"Consumer\"")}}
				           TargetType="{{(after && replaceConsumer ? "local:CustomContentView" : "ContentView")}}">
				        {{(replaceConsumer ? """
				            <Setter Property="ControlTemplate">
				                <ControlTemplate>
				                    <VerticalStackLayout>
				                        <Label x:Name="Accent" />
				                        <Label BindingContext="{x:Reference Accent}" />
				                    </VerticalStackLayout>
				                </ControlTemplate>
				            </Setter>
				            """ : """
				            <Setter Property="BindingContext">
				                <VerticalStackLayout>
				                    <Label x:Name="Accent" />
				                    <Label BindingContext="{x:Reference Accent}" />
				                </VerticalStackLayout>
				            </Setter>
				            """)}}
				    </Style>
				</ResourceDictionary>
				""", EnableDiagnostics: false, LazyRD: false, TrimmableStyles: "false"),
		};
		using var harness = new XamlHotReloadTestHarness(nameof(RetargetWithLocalReference_DoesNotTreatItAsAnIncomingReference),
			"Test39983.Styles", DictionarySource,
			"namespace Test39983; public class CustomContentView : global::Microsoft.Maui.Controls.ContentView { }");
		var generations = harness.GenerateDocuments(Snapshot(false), Snapshot(true));
		harness.RunLive(generations, live =>
		{
			var dictionary = live.GetInstance<MauiResourceDictionary>();
			Assert.True(dictionary.ContainsKey(typeof(Label).FullName!));
			Assert.Same(dictionary, live.ApplyUpdate<MauiResourceDictionary>(1));
			Assert.False(dictionary.ContainsKey(typeof(Label).FullName!));
			Assert.True(dictionary.ContainsKey(typeof(Button).FullName!));
			var consumer = Assert.IsType<Style>(dictionary[replaceConsumer ? "Test39983.CustomContentView" : "Consumer"]);
			var value = Assert.Single(consumer.Setters).Value;
			var layout = Assert.IsType<VerticalStackLayout>(replaceConsumer ? Assert.IsType<ControlTemplate>(value).CreateContent() : value);
			Assert.Same(layout.Children[0], Assert.IsType<Label>(layout.Children[1]).BindingContext);
		});
	}

	const string RuntimeTargetExtension = """
		namespace Test39983;
		[global::Microsoft.Maui.Controls.ContentProperty(nameof(TypeName))]
		public class TypeExtension : global::Microsoft.Maui.Controls.Xaml.IMarkupExtension<global::System.Type>
		{
			public string TypeName { get; set; } = "";
			public static int TargetEvaluations { get; private set; }
			public virtual global::System.Type ProvideValue(global::System.IServiceProvider provider)
			{
				TargetEvaluations++;
				return typeof(global::Microsoft.Maui.Controls.Label);
			}
			object global::Microsoft.Maui.Controls.Xaml.IMarkupExtension.ProvideValue(global::System.IServiceProvider provider) =>
				ProvideValue(provider);
		}
		public class RuntimeTypeExtension : TypeExtension
		{
			public static int Evaluations { get; private set; }
			public override global::System.Type ProvideValue(global::System.IServiceProvider provider) =>
				++Evaluations == 1
					? typeof(global::Microsoft.Maui.Controls.Label)
					: typeof(global::Microsoft.Maui.Controls.Button);
		}
		public class CountedValue
		{
			public static int Constructions { get; private set; }
			public CountedValue() => Constructions++;
		}
		""";

	[MetadataUpdateFact]
	public void RuntimeKeyedStyle_UpdatesAlreadyRealizedTemplateContent()
	{
		IReadOnlyDictionary<string, XamlHotReloadDocument> Snapshot(string text) => new Dictionary<string, XamlHotReloadDocument>
		{
			["MainPage.xaml"] = new($$"""
				<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
				                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
				                    xmlns:local="clr-namespace:Test39983"
				                    x:Class="Test39983.Styles">
				    <Style TargetType="{local:ViewTarget}" x:Shared="False">
				        <Setter Property="ContentView.ControlTemplate">
				            <ControlTemplate>
				                <Label Text="{{text}}" />
				            </ControlTemplate>
				        </Setter>
				    </Style>
				</ResourceDictionary>
				""", LazyRD: true),
		};
		const string extension = """
			namespace Test39983;
			public class ViewTargetExtension : global::Microsoft.Maui.Controls.Xaml.IMarkupExtension<global::System.Type>
			{
				public global::System.Type ProvideValue(global::System.IServiceProvider provider)
					=> typeof(global::Microsoft.Maui.Controls.ContentView);
				object global::Microsoft.Maui.Controls.Xaml.IMarkupExtension.ProvideValue(global::System.IServiceProvider provider)
					=> ProvideValue(provider);
			}
			""";
		using var harness = new XamlHotReloadTestHarness(nameof(RuntimeKeyedStyle_UpdatesAlreadyRealizedTemplateContent),
			"Test39983.Styles", DictionarySource, extension);
		var generations = harness.GenerateDocuments(Snapshot("Before"), Snapshot("After"));

		harness.RunLive(generations, live =>
		{
			var dictionary = live.GetInstance<MauiResourceDictionary>();
			var style = Assert.IsType<Style>(dictionary[typeof(ContentView).FullName!]);
			var template = Assert.IsType<ControlTemplate>(Assert.Single(style.Setters).Value);
			var label = Assert.IsType<Label>(template.CreateContent());
			Assert.Equal("Before", label.Text);
			Assert.Same(dictionary, live.ApplyUpdate<MauiResourceDictionary>(1));
			Assert.Equal("After", label.Text);
		});
	}

	[MetadataUpdateFact]
	public void LazyImplicitStyleRetarget_RegistersReplacementTemplateComponents()
	{
		IReadOnlyDictionary<string, XamlHotReloadDocument> Snapshot(string target, string text) => new Dictionary<string, XamlHotReloadDocument>
		{
			["MainPage.xaml"] = new($$"""
				<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
				                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
				                    xmlns:local="clr-namespace:Test39983"
				                    x:Class="Test39983.Styles">
				    <Style TargetType="{{target}}">
				        <Setter Property="ContentView.ControlTemplate">
				            <ControlTemplate>
				                <Label Text="{{text}}" />
				            </ControlTemplate>
				        </Setter>
				    </Style>
				</ResourceDictionary>
				""", LazyRD: true, TrimmableStyles: "false"),
		};
		using var harness = new XamlHotReloadTestHarness(nameof(LazyImplicitStyleRetarget_RegistersReplacementTemplateComponents),
			"Test39983.Styles", DictionarySource, """
			namespace Test39983;
			public class DerivedView : global::Microsoft.Maui.Controls.ContentView { }
			""");
		var generations = harness.GenerateDocuments(Snapshot("ContentView", "Before"),
			Snapshot("local:DerivedView", "Before"), Snapshot("local:DerivedView", "After"));

		harness.RunLive(generations, live =>
		{
			var dictionary = live.GetInstance<MauiResourceDictionary>();
			Assert.Same(dictionary, live.ApplyUpdate<MauiResourceDictionary>(1));
			Assert.False(dictionary.ContainsKey(typeof(ContentView).FullName!));
			var style = Assert.IsType<Style>(dictionary["Test39983.DerivedView"]);
			var template = Assert.IsType<ControlTemplate>(Assert.Single(style.Setters).Value);
			var label = Assert.IsType<Label>(template.CreateContent());
			Assert.Equal("Before", label.Text);
			Assert.Same(dictionary, live.ApplyUpdate<MauiResourceDictionary>(2));
			Assert.Equal("After", label.Text);
		});
	}

	[Theory]
	[InlineData("false", true)]
	[InlineData("false", false)]
	[InlineData("true", false)]
	public void LegacyImplicitStyleFactory_PreservesDeferredInitialization(string trimmableStyles, bool shared)
	{
		var xaml = $$"""
			<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			                    xmlns:local="clr-namespace:Test39983"
			                    x:Class="Test39983.Styles">
			    <Style TargetType="{local:Type TypeName=Label}" x:Shared="{{shared}}" BasedOn="{StaticResource Base}">
			        <Setter Property="Label.TextColor" Value="Red" />
			    </Style>
			    <Style x:Key="Base" TargetType="Label" />
			</ResourceDictionary>
			""";
		using var harness = new XamlHotReloadTestHarness(nameof(LegacyImplicitStyleFactory_PreservesDeferredInitialization),
			"Test39983.Styles", DictionarySource, RuntimeTargetExtension);
		var generation = harness.GenerateDocuments(new Dictionary<string, XamlHotReloadDocument>
		{
			["MainPage.xaml"] = new(xaml, LazyRD: true, TrimmableStyles: trimmableStyles),
		});
		harness.RunLive(generation, live =>
		{
			var dictionary = live.GetInstance<MauiResourceDictionary>();
			var evaluations = dictionary.GetType().Assembly.GetType("Test39983.TypeExtension")!.GetProperty("TargetEvaluations")!;
			Assert.Equal(0, Assert.IsType<int>(evaluations.GetValue(null)));
			var key = typeof(Label).FullName!;
			var style = Assert.IsType<Style>(dictionary[key]);
			Assert.Equal(1, Assert.IsType<int>(evaluations.GetValue(null)));
			Assert.Same(dictionary["Base"], style.BasedOn);
			Assert.Equal(shared, ReferenceEquals(style, dictionary[key]));
			Assert.Equal(shared ? 1 : 2, Assert.IsType<int>(evaluations.GetValue(null)));
		});
	}

	[MetadataUpdateTheory]
	[InlineData(false, false, "false")]
	[InlineData(true, false, "false")]
	[InlineData(false, true, "false")]
	[InlineData(false, false, "true")]
	[InlineData(false, true, "true")]
	public void LegacyImplicitStyleSetterEdit_DoesNotProbeDeferredTarget(bool shared, bool positional, string trimming)
	{
		IReadOnlyDictionary<string, XamlHotReloadDocument> Snapshot(string color) => new Dictionary<string, XamlHotReloadDocument>
		{
			["MainPage.xaml"] = new($$"""
				<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
				                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
				                    xmlns:local="clr-namespace:Test39983"
				                    xmlns:maui="http://schemas.microsoft.com/dotnet/2021/maui"
				                    x:Class="Test39983.Styles">
				    <Style {{(shared ? "" : """x:Shared="False" """)}} {{(positional ? """TargetType="{local:Type maui:Label}" """ : "")}}>
				        {{(positional ? "" : """<Style.TargetType xmlns=""><local:TypeExtension TypeName="maui:Label" /></Style.TargetType>""")}}
				        <Setter Property="Label.TextColor" Value="{{color}}" />
				    </Style>
				</ResourceDictionary>
				""", LazyRD: true, TrimmableStyles: trimming),
		};
		const string extension = """
			namespace Test39983;
			[global::Microsoft.Maui.Controls.ContentProperty(nameof(TypeName))]
			public class TypeExtension : global::Microsoft.Maui.Controls.Xaml.IMarkupExtension<global::System.Type>
			{
				public string TypeName { get; set; }
				public static int Evaluations { get; private set; }
				public global::System.Type ProvideValue(global::System.IServiceProvider provider)
				{
					Evaluations++;
					return typeof(global::Microsoft.Maui.Controls.Label);
				}
				object global::Microsoft.Maui.Controls.Xaml.IMarkupExtension.ProvideValue(global::System.IServiceProvider provider) =>
					ProvideValue(provider);
			}
			""";
		using var harness = new XamlHotReloadTestHarness(nameof(LegacyImplicitStyleSetterEdit_DoesNotProbeDeferredTarget),
			"Test39983.Styles", DictionarySource, extension);
		var generations = harness.GenerateDocuments(Snapshot("Red"), Snapshot("Blue"));

		harness.RunLive(generations, live =>
		{
			var dictionary = live.GetInstance<MauiResourceDictionary>();
			var counter = dictionary.GetType().Assembly.GetType("Test39983.TypeExtension")!.GetProperty("Evaluations")!;
			var key = typeof(Label).FullName!;
			Assert.Equal(0, Assert.IsType<int>(counter.GetValue(null)));
			Assert.Same(dictionary, live.ApplyUpdate<MauiResourceDictionary>(1));
			Assert.Equal(0, Assert.IsType<int>(counter.GetValue(null)));
			var first = Assert.IsType<Style>(dictionary[key]);
			if (shared)
				Assert.Same(first, dictionary[key]);
			else
				Assert.NotSame(first, dictionary[key]);
			Assert.Equal(shared ? 1 : 2, Assert.IsType<int>(counter.GetValue(null)));
			Assert.Equal(Colors.Blue, new Label { Style = first }.TextColor);
			var fresh = live.CreateInstance<MauiResourceDictionary>();
			Assert.Equal(Colors.Blue, new Label { Style = Assert.IsType<Style>(fresh[key]) }.TextColor);
		});
	}

	[MetadataUpdateTheory]
	[InlineData(false, "")]
	[InlineData(false, "String")]
	[InlineData(false, "Int32")]
	[InlineData(false, "SolidColorBrush")]
	[InlineData(false, "Style")]
	[InlineData(false, "", true)]
	[InlineData(false, "String", true)]
	[InlineData(true, "")]
	public void AddLegacyImplicitStyle_PreservesDeferredTarget(bool shared, string literalType, bool positional = false)
	{
		var sharing = shared ? "" : """x:Shared="False" """;
		var sibling = literalType switch
		{
			"" => "",
			"SolidColorBrush" => """<SolidColorBrush x:Key="Added" Color="Red" />""",
			"Style" => """<Style x:Key="Added" TargetType="Button" />""",
			_ => $"""<x:{literalType} x:Key="Added">42</x:{literalType}>""",
		};
		IReadOnlyDictionary<string, XamlHotReloadDocument> Snapshot(bool includeStyle) => new Dictionary<string, XamlHotReloadDocument>
		{
			["MainPage.xaml"] = new($$"""
				<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
				                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
				                    xmlns:local="clr-namespace:Test39983"
				                    xmlns:maui="http://schemas.microsoft.com/dotnet/2021/maui"
				                    x:Class="Test39983.Styles">
				    <x:String x:Key="Retained">before</x:String>
				    {{(includeStyle ? $$"""
				        <Style {{sharing}} {{(positional ? """TargetType="{local:Type maui:Label}" """ : "")}}>
				            {{(positional ? "" : """<Style.TargetType xmlns=""><local:TypeExtension TypeName="maui:Label" /></Style.TargetType>""")}}
				            <Setter Property="Label.TextColor" Value="Red" />
				        </Style>
				        """ : "")}}
				    {{(includeStyle ? sibling : "")}}
				</ResourceDictionary>
				""", LazyRD: true, TrimmableStyles: "false"),
		};
		using var harness = new XamlHotReloadTestHarness(nameof(AddLegacyImplicitStyle_PreservesDeferredTarget),
			"Test39983.Styles", DictionarySource, RuntimeTargetExtension);
		var generations = harness.GenerateDocuments(Snapshot(false), Snapshot(true));
		harness.RunLive(generations, live =>
		{
			var dictionary = live.GetInstance<MauiResourceDictionary>();
			var key = typeof(Label).FullName!;
			var counter = dictionary.GetType().Assembly.GetType("Test39983.TypeExtension")!.GetProperty("TargetEvaluations")!;
			Assert.False(dictionary.ContainsKey(key));
			Assert.Same(dictionary, live.ApplyUpdate<MauiResourceDictionary>(1));
			Assert.Equal(0, Assert.IsType<int>(counter.GetValue(null)));
			if (literalType == "String")
				Assert.Equal("42", dictionary["Added"]);
			if (literalType == "Int32")
				Assert.Equal(42, dictionary["Added"]);
			if (literalType == "SolidColorBrush")
				Assert.Equal(Colors.Red, Assert.IsType<SolidColorBrush>(dictionary["Added"]).Color);
			if (literalType == "Style")
				Assert.Equal(typeof(Button), Assert.IsType<Style>(dictionary["Added"]).TargetType);
			var style = Assert.IsType<Style>(dictionary[key]);
			Assert.Equal(1, Assert.IsType<int>(counter.GetValue(null)));
			if (shared)
				Assert.Same(style, dictionary[key]);
			else
				Assert.NotSame(style, dictionary[key]);
			Assert.Equal(shared ? 1 : 2, Assert.IsType<int>(counter.GetValue(null)));
			Assert.Equal(Colors.Red, new Label { Style = style }.TextColor);
			Assert.Equal("before", dictionary["Retained"]);
		});
	}

	[MetadataUpdateFact]
	public void HotAddedTrimmableStyle_SetterEditDoesNotOverwriteHintedKey()
	{
		IReadOnlyDictionary<string, XamlHotReloadDocument> Snapshot(string? color) => new Dictionary<string, XamlHotReloadDocument>
		{
			["MainPage.xaml"] = new($$"""
				<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
				                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
				                    xmlns:local="clr-namespace:Test39983"
				                    xmlns:maui="http://schemas.microsoft.com/dotnet/2021/maui"
				                    x:Class="Test39983.Styles">
				    <x:String x:Key="Retained">before</x:String>
				    {{(color is null ? "" : $$"""
				        <Style x:Shared="False">
				            <Style.TargetType xmlns=""><local:TypeExtension>maui:Button</local:TypeExtension></Style.TargetType>
				            <Setter Property="Label.TextColor" Value="{{color}}" />
				        </Style>
				        """)}}
				</ResourceDictionary>
				""", LazyRD: true, TrimmableStyles: "true"),
		};
		using var harness = new XamlHotReloadTestHarness(nameof(HotAddedTrimmableStyle_SetterEditDoesNotOverwriteHintedKey),
			"Test39983.Styles", DictionarySource, RuntimeTargetExtension);
		var generations = harness.GenerateDocuments(Snapshot(null), Snapshot("Red"), Snapshot("Blue"));
		Assert.DoesNotContain(generations[1].GeneratorResult.Diagnostics, diagnostic => diagnostic.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error);
		harness.RunLive(generations, live =>
		{
			var dictionary = live.GetInstance<MauiResourceDictionary>();
			var labelKey = typeof(Label).FullName!;
			var buttonKey = typeof(Button).FullName!;
			var incumbent = new Style(typeof(Button));
			dictionary.Add(incumbent);
			// This instance is not tracked by the harness, so it only receives the final patch.
			var delayedDictionary = Assert.IsAssignableFrom<MauiResourceDictionary>(Activator.CreateInstance(dictionary.GetType()));

			Assert.Same(dictionary, live.ApplyUpdate<MauiResourceDictionary>(1));
			Assert.Equal(Colors.Red, new Label { Style = Assert.IsType<Style>(dictionary[labelKey]) }.TextColor);
			Assert.Same(dictionary, live.ApplyUpdate<MauiResourceDictionary>(2));
			Assert.Same(incumbent, dictionary[buttonKey]);
			Assert.True(dictionary.ContainsKey(labelKey));

			var update = delayedDictionary.GetType().GetMethod("UpdateComponent", BindingFlags.Instance | BindingFlags.NonPublic);
			Assert.NotNull(update);
			update.Invoke(delayedDictionary, null);
			Assert.Equal(Colors.Blue, new Label { Style = Assert.IsType<Style>(delayedDictionary[labelKey]) }.TextColor);
		});
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void CustomTypeAlias_DoesNotRequireATypeExpression(bool inDictionary)
	{
		const string target = """<Style.TargetType xmlns=""><local:TypeExtension TypeName="label alias" /></Style.TargetType>""";
		const string source = """
			namespace Test39983;
			public partial class AliasPage : global::Microsoft.Maui.Controls.Label
			{
				public AliasPage() => InitializeComponent();
			}
			""";
		var xaml = $$"""
			<Label xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			       xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			       xmlns:local="clr-namespace:Test39983"
			       x:Class="Test39983.AliasPage">
			    {{(inDictionary ? "<Label.Resources>" : "<Label.Style>")}}
			        <Style>{{target}}</Style>
			    {{(inDictionary ? "</Label.Resources>" : "</Label.Style>")}}
			</Label>
			""";
		using var harness = new XamlHotReloadTestHarness(nameof(CustomTypeAlias_DoesNotRequireATypeExpression),
			"Test39983.AliasPage", source, RuntimeTargetExtension);
		var generation = harness.GenerateDocuments(new Dictionary<string, XamlHotReloadDocument>
		{
			["MainPage.xaml"] = new(xaml, LazyRD: true, TrimmableStyles: "false"),
		});
		harness.Compile(generation[0]);
	}

	[MetadataUpdateFact]
	public void RuntimeKeyedStyle_UpdatesAlreadyRealizedBrushes()
	{
		IReadOnlyDictionary<string, XamlHotReloadDocument> Snapshot(string color) => new Dictionary<string, XamlHotReloadDocument>
		{
			["MainPage.xaml"] = new($$"""
				<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
				                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
				                    xmlns:local="clr-namespace:Test39983"
				                    x:Class="Test39983.Styles">
				    <Style TargetType="{local:RuntimeType}" x:Shared="False">
				        <Setter Property="Label.Background">
				            <SolidColorBrush Color="{{color}}" />
				        </Setter>
				    </Style>
				</ResourceDictionary>
				""", LazyRD: true, TrimmableStyles: "false"),
		};
		using var harness = new XamlHotReloadTestHarness(nameof(RuntimeKeyedStyle_UpdatesAlreadyRealizedBrushes),
			"Test39983.Styles", DictionarySource, RuntimeTargetExtension);
		var generations = harness.GenerateDocuments(Snapshot("Red"), Snapshot("Blue"));
		harness.RunLive(generations, live =>
		{
			var dictionary = live.GetInstance<MauiResourceDictionary>();
			var key = typeof(Label).FullName!;
			SolidColorBrush GetBrush() => Assert.IsType<SolidColorBrush>(Assert.Single(Assert.IsType<Style>(dictionary[key]).Setters).Value);
			var first = GetBrush();
			var second = GetBrush();
			Assert.NotSame(first, second);
			Assert.Equal(Colors.Red, first.Color);
			Assert.Equal(Colors.Red, second.Color);
			Assert.Same(dictionary, live.ApplyUpdate<MauiResourceDictionary>(1));
			Assert.Equal(Colors.Blue, first.Color);
			Assert.Equal(Colors.Blue, second.Color);
		});
	}

	[MetadataUpdateTheory]
	[InlineData(false)]
	[InlineData(true)]
	[InlineData(true, true)]
	public void RetargetWithShadowedStaticResource_UpdatesLiveDictionary(bool nested, bool implicitStyle = false)
	{
		const string consumer = """<BoxView BindingContext="{StaticResource Microsoft.Maui.Controls.Label}" />""";
		var content = nested ? $$"""
			<VerticalStackLayout>
			    <VerticalStackLayout.Children>
			        <BoxView BindingContext="{StaticResource Microsoft.Maui.Controls.Label}">
			            <BoxView.Resources>
			                <x:String x:Key="Unrelated">unrelated</x:String>
			            </BoxView.Resources>
			        </BoxView>
			        <Label />
			    </VerticalStackLayout.Children>
			</VerticalStackLayout>
			""" : consumer;
		IReadOnlyDictionary<string, XamlHotReloadDocument> Snapshot(string target) => new Dictionary<string, XamlHotReloadDocument>
		{
			["MainPage.xaml"] = new($$"""
				<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
				                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
				                    x:Class="Test39983.Styles">
				    <Style x:Name="Accent" TargetType="{{target}}" />
				    <ContentView x:Key="Preview">
				        <ContentView.Resources>
				            {{(implicitStyle ? """<Style TargetType="Label" />""" : """<x:String x:Key="Microsoft.Maui.Controls.Label">local label</x:String>""")}}
				        </ContentView.Resources>
				        {{content}}
				    </ContentView>
				</ResourceDictionary>
				""", EnableDiagnostics: false, LazyRD: false, TrimmableStyles: "false"),
		};
		using var harness = new XamlHotReloadTestHarness(nameof(RetargetWithShadowedStaticResource_UpdatesLiveDictionary),
			"Test39983.Styles", DictionarySource);
		var generations = harness.GenerateDocuments(Snapshot("Label"), Snapshot("Button"));
		harness.RunLive(generations, live =>
		{
			var dictionary = live.GetInstance<MauiResourceDictionary>();
			var preview = Assert.IsType<ContentView>(dictionary["Preview"]);
			var box = nested
				? Assert.IsType<BoxView>(Assert.IsType<VerticalStackLayout>(preview.Content).Children[0])
				: Assert.IsType<BoxView>(preview.Content);
			var localResource = preview.Resources[typeof(Label).FullName!];
			Assert.Same(localResource, box.BindingContext);
			Assert.True(dictionary.ContainsKey(typeof(Label).FullName!));
			Assert.Same(dictionary, live.ApplyUpdate<MauiResourceDictionary>(1));
			Assert.False(dictionary.ContainsKey(typeof(Label).FullName!));
			Assert.Equal(typeof(Button), Assert.IsType<Style>(dictionary[typeof(Button).FullName!]).TargetType);
			Assert.Same(preview, dictionary["Preview"]);
			Assert.Same(localResource, box.BindingContext);
		});
	}

	[MetadataUpdateTheory]
	[InlineData("after")]
	[InlineData(null)]
	public void RetainedImplicitStyles_DoNotBlockKeyedResourceEdits(string? caption)
	{
		const string source = """
			namespace Test39983;
			public partial class Page : global::Microsoft.Maui.Controls.ContentPage
			{
				public Page() => InitializeComponent();
			}
			""";
		IReadOnlyDictionary<string, XamlHotReloadDocument> Snapshot(string? text) => new Dictionary<string, XamlHotReloadDocument>
		{
			["MainPage.xaml"] = new($$"""
				<ContentPage xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
				             xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
				             xmlns:local="clr-namespace:Test39983"
				             xmlns:maui="http://schemas.microsoft.com/dotnet/2021/maui"
				             x:Class="Test39983.Page">
				    <ContentPage.Resources>
				        <Style x:Shared="False">
				            <Style.TargetType xmlns=""><local:TypeExtension TypeName="maui:Label" /></Style.TargetType>
				        </Style>
				        <Style TargetType="Button" />
				        {{(text is null ? "" : $"""<x:String x:Key="Caption">{text}</x:String>""")}}
				    </ContentPage.Resources>
				    <Label Text="{DynamicResource Caption}" />
				</ContentPage>
				""", LazyRD: true, TrimmableStyles: "false"),
		};
		using var harness = new XamlHotReloadTestHarness(nameof(RetainedImplicitStyles_DoNotBlockKeyedResourceEdits),
			"Test39983.Page", source, RuntimeTargetExtension);
		var generations = harness.GenerateDocuments(Snapshot("before"), Snapshot(caption));
		harness.RunLive(generations, live =>
		{
			var page = live.GetInstance<ContentPage>();
			var button = page.Resources[typeof(Button).FullName!];
			var label = Assert.IsType<Label>(page.Content);
			Assert.Equal("before", label.Text);
			Assert.Same(page, live.ApplyUpdate<ContentPage>(1));
			if (caption is null)
				Assert.False(page.Resources.ContainsKey("Caption"));
			else
				Assert.Equal(caption, label.Text);
			Assert.Same(button, page.Resources[typeof(Button).FullName!]);
		});
	}

	[MetadataUpdateTheory]
	[InlineData(true)]
	[InlineData(false)]
	public void AddImplicitStyleWithRuntimeTargetDependency_DeclinesCombinedEdit(bool hasLegacyTypeHint)
	{
		IReadOnlyDictionary<string, XamlHotReloadDocument> Snapshot(string additions) => new Dictionary<string, XamlHotReloadDocument>
		{
			["MainPage.xaml"] = new($$"""
				<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
				                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
				                    xmlns:local="clr-namespace:Test39983"
				                    x:Class="Test39983.Styles">
				    <x:String x:Key="Retained">before</x:String>
				    {{additions}}
				</ResourceDictionary>
				""", LazyRD: true, TrimmableStyles: "false"),
		};
		const string extension = """
			namespace Test39983
			{
				public class TypeExtension : global::Microsoft.Maui.Controls.Xaml.IMarkupExtension<global::System.Type>
				{
					public TypeExtension(string resourceKey) => ResourceKey = resourceKey;
					private string ResourceKey { get; }
					public string TypeName { get; set; }
					public global::System.Type ProvideValue(global::System.IServiceProvider provider)
					{
						var target = (global::Microsoft.Maui.Controls.Xaml.IProvideValueTarget)provider.GetService(
							typeof(global::Microsoft.Maui.Controls.Xaml.IProvideValueTarget))!;
						_ = ((global::Microsoft.Maui.Controls.ResourceDictionary)target.TargetObject)[ResourceKey];
						return typeof(global::Microsoft.Maui.Controls.Label);
					}
					object global::Microsoft.Maui.Controls.Xaml.IMarkupExtension.ProvideValue(global::System.IServiceProvider provider) =>
						ProvideValue(provider);
				}
			}
			""";
		using var harness = new XamlHotReloadTestHarness(nameof(AddImplicitStyleWithRuntimeTargetDependency_DeclinesCombinedEdit),
			"Test39983.Styles", DictionarySource, extension);
		var typeNameAttribute = hasLegacyTypeHint ? """ TypeName="maui:Label" """ : "";
		var generations = harness.GenerateDocuments(Snapshot(""), Snapshot($$"""
			<Style>
			    <Style.TargetType xmlns="">
			        <local:TypeExtension{{typeNameAttribute}}>
			            <x:Arguments><x:String>Ready</x:String></x:Arguments>
			        </local:TypeExtension>
			    </Style.TargetType>
			    <Setter Property="Label.TextColor" Value="Red" />
			</Style>
			<x:String x:Key="Ready">ready</x:String>
			"""));

		harness.RunLive(generations, live =>
		{
			var dictionary = live.GetInstance<MauiResourceDictionary>();
			var key = typeof(Label).FullName!;
			Assert.Same(dictionary, live.ApplyUpdate<MauiResourceDictionary>(1));
			Assert.False(dictionary.ContainsKey("Ready"));
			Assert.False(dictionary.ContainsKey(key));
			Assert.Equal("before", dictionary["Retained"]);
			// Only the legacy key allows cold construction to defer the target until lookup.
			if (hasLegacyTypeHint)
			{
				var fresh = live.CreateInstance<MauiResourceDictionary>();
				Assert.Equal("ready", fresh["Ready"]);
				Assert.Equal(Colors.Red, new Label { Style = Assert.IsType<Style>(fresh[key]) }.TextColor);
			}
		});
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void RuntimeValuedStyleTarget_WithLazyResources_UsesRuntimeKey(bool shared)
	{
		var xaml = $$"""
			<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			                    xmlns:local="clr-namespace:Test39983"
			                    x:Class="Test39983.Styles">
			    <Style TargetType="{local:RuntimeType TypeName=Button}" x:Shared="{{shared}}">
			        <Setter Property="Label.TextColor" Value="Red" />
			    </Style>
			</ResourceDictionary>
			""";
		using var harness = new XamlHotReloadTestHarness(nameof(RuntimeValuedStyleTarget_WithLazyResources_UsesRuntimeKey),
			"Test39983.Styles", DictionarySource, RuntimeTargetExtension);
		var generation = harness.GenerateDocuments(new Dictionary<string, XamlHotReloadDocument>(StringComparer.Ordinal)
		{
			["MainPage.xaml"] = new(xaml, LazyRD: true),
		});

		harness.RunLive(generation, live =>
		{
			var dictionary = live.GetInstance<MauiResourceDictionary>();
			var counter = dictionary.GetType().Assembly.GetType("Test39983.RuntimeTypeExtension")!.GetProperty("Evaluations")!;
			Assert.Equal(1, Assert.IsType<int>(counter.GetValue(null)));
			var style = Assert.IsType<Style>(dictionary[typeof(Label).FullName!]);
			var nextStyle = Assert.IsType<Style>(dictionary[typeof(Label).FullName!]);
			Assert.Equal(shared, ReferenceEquals(style, nextStyle));
			Assert.Equal(typeof(Label), style.TargetType);
			Assert.Equal(typeof(Label), nextStyle.TargetType);
			Assert.Equal(Colors.Red, new Label { Style = style }.TextColor);
			Assert.Equal(1, Assert.IsType<int>(counter.GetValue(null)));
		});
	}

	[MetadataUpdateTheory]
	[InlineData(true, false, true)]
	[InlineData(false, false, true)]
	[InlineData(true, true, true)]
	[InlineData(false, true, true)]
	[InlineData(true, true, false)]
	[InlineData(false, true, false)]
	[InlineData(false, false, true, "true", "Label")]
	[InlineData(false, false, true, "true", "Button")]
	public void AddImplicitStyleWithRuntimeTarget_UsesActualKey(bool shared, bool keyExists, bool lazyResources,
		string? trimmableStyles = null, string hint = "Button")
	{
		IReadOnlyDictionary<string, XamlHotReloadDocument> Snapshot(bool includeStyle) => new Dictionary<string, XamlHotReloadDocument>
		{
			["MainPage.xaml"] = new($$"""
				<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
				                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
				                    xmlns:local="clr-namespace:Test39983"
				                    x:Class="Test39983.Styles">
				    <x:String x:Key="Retained">before</x:String>
				    {{(includeStyle ? $$"""
				        <Style TargetType="{local:Type TypeName={{hint}}}" x:Shared="{{shared}}">
				            <Setter Property="Label.TextColor" Value="Red" />
				            <Setter Property="Label.BindingContext"><local:CountedValue /></Setter>
				        </Style>
				        """ : "")}}
				</ResourceDictionary>
				""", EnableDiagnostics: false, LazyRD: lazyResources, TrimmableStyles: trimmableStyles),
		};
		using var harness = new XamlHotReloadTestHarness(nameof(AddImplicitStyleWithRuntimeTarget_UsesActualKey),
			"Test39983.Styles", DictionarySource, RuntimeTargetExtension);
		var generations = harness.GenerateDocuments(Snapshot(false), Snapshot(true));

		harness.RunLive(generations, live =>
		{
			var dictionary = live.GetInstance<MauiResourceDictionary>();
			var key = typeof(Label).FullName!;
			Assert.False(dictionary.ContainsKey(key));
			var incumbent = new Style(typeof(Label));
			var incumbentCalls = 0;
			if (keyExists)
				dictionary.AddFactory(key, () =>
				{
					incumbentCalls++;
					return incumbent;
				});

			Assert.Same(dictionary, live.ApplyUpdate<MauiResourceDictionary>(1));
			if (keyExists)
			{
				var counter = dictionary.GetType().Assembly.GetType("Test39983.CountedValue")!.GetProperty("Constructions")!;
				Assert.Equal(0, Assert.IsType<int>(counter.GetValue(null)));
				Assert.Equal(0, incumbentCalls);
				Assert.Same(incumbent, dictionary[key]);
				Assert.Equal(1, incumbentCalls);
				return;
			}
			var style = Assert.IsType<Style>(dictionary[key]);
			Assert.Equal(shared, ReferenceEquals(style, dictionary[key]));
			Assert.Equal(Colors.Red, new Label { Style = style }.TextColor);
			Assert.False(dictionary.ContainsKey(typeof(Button).FullName!));
			Assert.Equal("before", dictionary["Retained"]);
		});
	}

	[MetadataUpdateTheory]
	[InlineData(false)]
	[InlineData(true)]
	public void RetargetWithDependentResourceAddition_LeavesLiveDictionaryUnchanged(bool styleDependsOnAddition)
	{
		IReadOnlyDictionary<string, XamlHotReloadDocument> Snapshot(string target, bool addResource = false) =>
			new Dictionary<string, XamlHotReloadDocument>
			{
				["MainPage.xaml"] = new($$"""
					<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
					                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
					                    x:Class="Test39983.Styles">
					    {{(addResource && styleDependsOnAddition ? """<Style x:Key="Base" TargetType="Button" />""" : "")}}
					    <Style x:Name="Accent" TargetType="{{target}}" {{(addResource && styleDependsOnAddition ? """BasedOn="{StaticResource Base}" """ : "")}}>
					        <Setter Property="TextColor" Value="Red" />
					    </Style>
					    {{(addResource && !styleDependsOnAddition ? """<Button x:Key="Preview" Style="{StaticResource Microsoft.Maui.Controls.Button}" />""" : "")}}
					</ResourceDictionary>
					""", EnableDiagnostics: false, LazyRD: false),
			};
		using var harness = new XamlHotReloadTestHarness(nameof(RetargetWithDependentResourceAddition_LeavesLiveDictionaryUnchanged),
			"Test39983.Styles", DictionarySource);
		var generations = harness.GenerateDocuments(Snapshot("Label"), Snapshot("Button", addResource: true));

		harness.RunLive(generations, live =>
		{
			var dictionary = live.GetInstance<MauiResourceDictionary>();
			var labelKey = typeof(Label).FullName!;
			var buttonKey = typeof(Button).FullName!;
			var original = Assert.IsType<Style>(dictionary[labelKey]);
			Assert.Same(dictionary, live.ApplyUpdate<MauiResourceDictionary>(1));
			Assert.Same(original, dictionary[labelKey]);
			Assert.False(dictionary.ContainsKey(buttonKey));
			Assert.False(dictionary.ContainsKey("Preview"));
			Assert.False(dictionary.ContainsKey("Base"));

			var fresh = live.CreateInstance<MauiResourceDictionary>();
			Assert.False(fresh.ContainsKey(labelKey));
			var replacement = Assert.IsType<Style>(fresh[buttonKey]);
			if (styleDependsOnAddition)
				Assert.Same(fresh["Base"], replacement.BasedOn);
			else
				Assert.Same(replacement, Assert.IsType<Button>(fresh["Preview"]).Style);
			Assert.Equal(Colors.Red, new Button { Style = replacement }.TextColor);
		});
	}

	[MetadataUpdateFact]
	public void RetargetDependentImplicitStyles_LeavesLiveDictionaryUnchanged()
	{
		static IReadOnlyDictionary<string, XamlHotReloadDocument> Snapshot(string consumerTarget, string dependencyTarget) =>
			new Dictionary<string, XamlHotReloadDocument>
			{
				["MainPage.xaml"] = new($$"""
					<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
					                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
					                    x:Class="Test39983.Styles">
					    <Style TargetType="{{consumerTarget}}">
					        <Setter Property="VisualElement.BackgroundColor" Value="Red" />
					        <Setter Property="VisualElement.BindingContext"
					                Value="{StaticResource Microsoft.Maui.Controls.{{dependencyTarget}}}" />
					    </Style>
					    <Style TargetType="{{dependencyTarget}}">
					        <Setter Property="VisualElement.Opacity" Value="0.5" />
					    </Style>
					</ResourceDictionary>
					""", LazyRD: true, TrimmableStyles: "false"),
			};
		using var harness = new XamlHotReloadTestHarness(nameof(RetargetDependentImplicitStyles_LeavesLiveDictionaryUnchanged),
			"Test39983.Styles", DictionarySource);
		var generations = harness.GenerateDocuments(Snapshot("Label", "View"), Snapshot("Button", "VisualElement"));

		harness.RunLive(generations, live =>
		{
			var dictionary = live.GetInstance<MauiResourceDictionary>();
			var label = new Label();
			var button = new Button();
			var page = new ContentPage { Content = new VerticalStackLayout { Children = { label, button } } };
			page.Resources.MergedDictionaries.Add(dictionary);
			var viewKey = typeof(View).FullName!;
			var labelKey = typeof(Label).FullName!;
			var buttonKey = typeof(Button).FullName!;
			var visualElementKey = typeof(VisualElement).FullName!;
			var originalLabel = Assert.IsType<Style>(dictionary[labelKey]);
			var originalView = Assert.IsType<Style>(dictionary[viewKey]);
			Assert.Same(originalView, label.BindingContext);

			Assert.Same(dictionary, live.ApplyUpdate<MauiResourceDictionary>(1));
			Assert.Same(originalLabel, dictionary[labelKey]);
			Assert.Same(originalView, dictionary[viewKey]);
			Assert.Same(originalView, label.BindingContext);
			Assert.False(dictionary.ContainsKey(buttonKey));
			Assert.False(dictionary.ContainsKey(visualElementKey));
			Assert.Null(button.BindingContext);
		});

		using var coldHarness = new XamlHotReloadTestHarness(nameof(RetargetDependentImplicitStyles_LeavesLiveDictionaryUnchanged),
			"Test39983.Styles", DictionarySource);
		var updatedSnapshot = coldHarness.GenerateDocuments(Snapshot("Button", "VisualElement"));
		coldHarness.RunLive(updatedSnapshot, live =>
		{
			var fresh = live.GetInstance<MauiResourceDictionary>();
			var replacement = Assert.IsType<Style>(fresh[typeof(Button).FullName!]);
			Assert.Same(fresh[typeof(VisualElement).FullName!], new Button { Style = replacement }.BindingContext);
		});
	}

	[MetadataUpdateFact]
	public void RetargetDependencyOfSameKeyStyle_LeavesLiveDictionaryUnchanged()
	{
		static IReadOnlyDictionary<string, XamlHotReloadDocument> Snapshot(string dependencyTarget, string color) =>
			new Dictionary<string, XamlHotReloadDocument>
			{
				["MainPage.xaml"] = new($$"""
					<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
					                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
					                    x:Class="Test39983.Styles">
					    <Style TargetType="{{dependencyTarget}}">
					        <Setter Property="VisualElement.Opacity" Value="0.5" />
					    </Style>
					    <Style TargetType="Label">
					        <Setter Property="VisualElement.BackgroundColor" Value="{{color}}" />
					        <Setter Property="VisualElement.BindingContext"
					                Value="{StaticResource Microsoft.Maui.Controls.{{dependencyTarget}}}" />
					    </Style>
					</ResourceDictionary>
					""", EnableDiagnostics: false, LazyRD: false),
			};
		using var harness = new XamlHotReloadTestHarness(nameof(RetargetDependencyOfSameKeyStyle_LeavesLiveDictionaryUnchanged),
			"Test39983.Styles", DictionarySource);
		var generations = harness.GenerateDocuments(Snapshot("View", "Blue"), Snapshot("VisualElement", "Green"));

		harness.RunLive(generations, live =>
		{
			var dictionary = live.GetInstance<MauiResourceDictionary>();
			var label = new Label();
			var page = new ContentPage { Content = label };
			page.Resources.MergedDictionaries.Add(dictionary);
			var labelKey = typeof(Label).FullName!;
			var viewKey = typeof(View).FullName!;
			var visualElementKey = typeof(VisualElement).FullName!;
			var original = Assert.IsType<Style>(dictionary[labelKey]);
			var oldDependency = Assert.IsType<Style>(dictionary[viewKey]);
			Assert.Same(oldDependency, label.BindingContext);
			Assert.Equal(Colors.Blue, label.BackgroundColor);

			Assert.Same(dictionary, live.ApplyUpdate<MauiResourceDictionary>(1));
			Assert.Same(original, dictionary[labelKey]);
			Assert.Same(oldDependency, dictionary[viewKey]);
			Assert.False(dictionary.ContainsKey(visualElementKey));
			Assert.Equal(Colors.Blue, label.BackgroundColor);
			Assert.Same(oldDependency, label.BindingContext);

			var fresh = live.CreateInstance<MauiResourceDictionary>();
			var replacement = Assert.IsType<Style>(fresh[labelKey]);
			var freshLabel = new Label { Style = replacement };
			Assert.Same(fresh[visualElementKey], freshLabel.BindingContext);
			Assert.Equal(Colors.Green, freshLabel.BackgroundColor);
		});
	}

	[MetadataUpdateFact]
	public void ImplicitStyles_SwapTargetsWithoutLosingEitherStyle()
	{
		static string Xaml(string firstTarget, string secondTarget) => $$"""
			<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			                    x:Class="Test39983.Styles">
			    <Style TargetType="{{firstTarget}}">
			        <Setter Property="TextColor" Value="Red" />
			        <Setter Property="FontSize" Value="20" />
			    </Style>
			    <Style TargetType="{{secondTarget}}">
			        <Setter Property="TextColor" Value="Blue" />
			        <Setter Property="FontSize" Value="24" />
			    </Style>
			</ResourceDictionary>
			""";
		// Two distinct setters make the diff match each style to its own replacement,
		// rather than pairing styles by their unchanged dictionary keys.
		using var harness = new XamlHotReloadTestHarness(nameof(ImplicitStyles_SwapTargetsWithoutLosingEitherStyle),
			"Test39983.Styles", DictionarySource);
		var generation = harness.Generate(Xaml("Label", "Button"), Xaml("Button", "Label"));

		harness.RunLive(generation, live =>
		{
			var dictionary = live.GetInstance<MauiResourceDictionary>();
			var label = new Label();
			var button = new Button();
			var page = new ContentPage { Content = new VerticalStackLayout { Children = { label, button } } };
			page.Resources.MergedDictionaries.Add(dictionary);
			Assert.Equal(Colors.Red, label.TextColor);
			Assert.Equal(Colors.Blue, button.TextColor);

			Assert.Same(dictionary, live.ApplyUpdate<MauiResourceDictionary>(1));
			var labelStyle = Assert.IsType<Style>(dictionary[typeof(Label).FullName!]);
			var buttonStyle = Assert.IsType<Style>(dictionary[typeof(Button).FullName!]);
			Assert.Equal(typeof(Label), labelStyle.TargetType);
			Assert.Equal(typeof(Button), buttonStyle.TargetType);
			Assert.Equal(Colors.Blue, label.TextColor);
			Assert.Equal(Colors.Red, button.TextColor);
		});
	}

	[MetadataUpdateTheory]
	[InlineData("{StaticResource Microsoft.Maui.Controls.View}")]
	[InlineData("{StaticResource Key=Microsoft.Maui.Controls.View}")]
	public void ImplicitStyles_WithIncomingStaticResource_DeclineSwap(string basedOn)
	{
		IReadOnlyDictionary<string, XamlHotReloadDocument> Snapshot(string first, string second) =>
			new Dictionary<string, XamlHotReloadDocument>
			{
				["MainPage.xaml"] = new($$"""
					<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
					                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
					                    x:Class="Test39983.Styles">
					    <Style x:Name="A" TargetType="{{first}}">
					        <Setter Property="VisualElement.BackgroundColor" Value="Red" />
					    </Style>
					    <Style x:Name="B" TargetType="{{second}}">
					        <Setter Property="VisualElement.BackgroundColor" Value="Blue" />
					    </Style>
					    <Style x:Key="Consumer" TargetType="Label" BasedOn="{{basedOn}}" />
					</ResourceDictionary>
					""", EnableDiagnostics: false, LazyRD: false, TrimmableStyles: "false"),
			};
		using var harness = new XamlHotReloadTestHarness(nameof(ImplicitStyles_WithIncomingStaticResource_DeclineSwap),
			"Test39983.Styles", DictionarySource);
		var generations = harness.GenerateDocuments(Snapshot("View", "VisualElement"), Snapshot("VisualElement", "View"));
		harness.RunLive(generations, live =>
		{
			var dictionary = live.GetInstance<MauiResourceDictionary>();
			var key = typeof(View).FullName!;
			var oldStyle = Assert.IsType<Style>(dictionary[key]);
			var consumer = Assert.IsType<Style>(dictionary["Consumer"]);
			Assert.Same(oldStyle, consumer.BasedOn);
			Assert.Equal(Colors.Red, new Label { Style = consumer }.BackgroundColor);
			Assert.Same(dictionary, live.ApplyUpdate<MauiResourceDictionary>(1));
			Assert.Same(oldStyle, dictionary[key]);
			Assert.Same(oldStyle, Assert.IsType<Style>(dictionary["Consumer"]).BasedOn);

			var fresh = live.CreateInstance<MauiResourceDictionary>();
			var freshConsumer = Assert.IsType<Style>(fresh["Consumer"]);
			Assert.Same(fresh[key], freshConsumer.BasedOn);
			Assert.Equal(Colors.Blue, new Label { Style = freshConsumer }.BackgroundColor);
		});
	}

	[Fact]
	public void DeletedOldStyleTarget_DoesNotBreakUpdatedInitializeComponent()
	{
		const string oldSource = DictionarySource + """

			public class OldLabel : global::Microsoft.Maui.Controls.Label { }
			""";
		static string Xaml(string target) => $$"""
			<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
			                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
			                    xmlns:local="clr-namespace:Test39983"
			                    x:Class="Test39983.Styles">
			    <Style TargetType="{{target}}">
			        <Setter Property="TextColor" Value="Red" />
			    </Style>
			</ResourceDictionary>
			""";
		using var harness = new XamlHotReloadTestHarness(nameof(DeletedOldStyleTarget_DoesNotBreakUpdatedInitializeComponent),
			"Test39983.Styles", oldSource);
		var generation = harness.GenerateWithPageSources(new(Xaml("local:OldLabel"), oldSource), new(Xaml("Label"), DictionarySource));
		harness.Compile(generation[0]);
		harness.Compile(generation[1]);
	}

	[MetadataUpdateTheory]
	[InlineData("{x:Static local:StyleTypes.ButtonType}")]
	[InlineData("{local:Type Label}")]
	public void RuntimeValuedOldStyleTarget_LeavesLiveDictionaryUnpatched(string target)
	{
		static IReadOnlyDictionary<string, XamlHotReloadDocument> Snapshot(string target) =>
			new Dictionary<string, XamlHotReloadDocument>(StringComparer.Ordinal)
			{
				["MainPage.xaml"] = new($$"""
					<ResourceDictionary xmlns="http://schemas.microsoft.com/dotnet/2021/maui"
					                    xmlns:x="http://schemas.microsoft.com/winfx/2009/xaml"
					                    xmlns:local="clr-namespace:Test39983"
					                    x:Class="Test39983.Styles">
					    <Style TargetType="{{target}}">
					        <Setter Property="VisualElement.BackgroundColor" Value="Red" />
					    </Style>
					    <Style TargetType="Label">
					        <Setter Property="TextColor" Value="Blue" />
					    </Style>
					</ResourceDictionary>
					""", LazyRD: false),
			};
		const string styleTypes = """
			namespace Test39983;
			public static class StyleTypes
			{
				public static global::System.Type ButtonType => typeof(global::Microsoft.Maui.Controls.Button);
			}
			[global::Microsoft.Maui.Controls.ContentProperty(nameof(TypeName))]
			public class TypeExtension : global::Microsoft.Maui.Controls.Xaml.IMarkupExtension<global::System.Type>
			{
				public string TypeName { get; set; } = "";
				public global::System.Type ProvideValue(global::System.IServiceProvider provider) => StyleTypes.ButtonType;
				object global::Microsoft.Maui.Controls.Xaml.IMarkupExtension.ProvideValue(global::System.IServiceProvider provider) =>
					ProvideValue(provider);
			}
			""";
		using var harness = new XamlHotReloadTestHarness(nameof(RuntimeValuedOldStyleTarget_LeavesLiveDictionaryUnpatched),
			"Test39983.Styles", DictionarySource, styleTypes);
		var generation = harness.GenerateDocuments(Snapshot(target), Snapshot("Entry"));

		harness.RunLive(generation, live =>
		{
			var dictionary = live.GetInstance<MauiResourceDictionary>();
			var labelKey = typeof(Label).FullName!;
			var buttonKey = typeof(Button).FullName!;
			var entryKey = typeof(Entry).FullName!;
			var labelStyle = Assert.IsType<Style>(dictionary[labelKey]);
			var buttonStyle = Assert.IsType<Style>(dictionary[buttonKey]);

			Assert.Same(dictionary, live.ApplyUpdate<MauiResourceDictionary>(1));
			Assert.Same(labelStyle, dictionary[labelKey]);
			Assert.Same(buttonStyle, dictionary[buttonKey]);
			Assert.False(dictionary.ContainsKey(entryKey));

			var fresh = live.CreateInstance<MauiResourceDictionary>();
			Assert.True(fresh.ContainsKey(labelKey));
			Assert.False(fresh.ContainsKey(buttonKey));
			Assert.Equal(typeof(Entry), Assert.IsType<Style>(fresh[entryKey]).TargetType);
		});
	}
}
