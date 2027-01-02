using System;
using Microsoft.CodeAnalysis;

#pragma warning disable RS1032 // The diagnostic message should not contain any line return character nor any leading or trailing whitespaces and should either be a single sentence without a trailing period or a multi-sentences with a trailing period

namespace Microsoft.Maui.Controls.SourceGen
{
	public static class Descriptors
	{
		//XamlParsing, general
		public static DiagnosticDescriptor XamlParserError = new DiagnosticDescriptor(
			id: "MAUIG1001",
			title: new LocalizableResourceString(nameof(MauiGResources.XamlParsingFailed), MauiGResources.ResourceManager, typeof(MauiGResources)),
			messageFormat: new LocalizableResourceString(nameof(MauiGResources.XamlParsingErrorMessage), MauiGResources.ResourceManager, typeof(MauiGResources)),
			category: "XamlParsing",
			defaultSeverity: DiagnosticSeverity.Error,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor AmbiguousType = new DiagnosticDescriptor(
			id: "MAUIG1002",
			title: new LocalizableResourceString(nameof(MauiGResources.AmbiguousTypeTitle), MauiGResources.ResourceManager, typeof(MauiGResources)),
			messageFormat: new LocalizableResourceString(nameof(MauiGResources.AmbiguousTypeMessage), MauiGResources.ResourceManager, typeof(MauiGResources)),
			category: "XamlParsing",
			defaultSeverity: DiagnosticSeverity.Error,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor ExpressionNotClosed = new DiagnosticDescriptor(
			id: "MAUIG1003",
			title: new LocalizableResourceString(nameof(MauiGResources.XamlParsingFailed), MauiGResources.ResourceManager, typeof(MauiGResources)),
			messageFormat: new LocalizableResourceString(nameof(MauiGResources.ExpressionNotClosed), MauiGResources.ResourceManager, typeof(MauiGResources)),
			category: "XamlParsing",
			defaultSeverity: DiagnosticSeverity.Error,
			isEnabledByDefault: true);

		//conversion
		public static DiagnosticDescriptor ConversionFailed = new DiagnosticDescriptor(
			id: "MAUIG1010",
			title: new LocalizableResourceString(nameof(MauiGResources.ConversionFailedTitle), MauiGResources.ResourceManager, typeof(MauiGResources)),
			messageFormat: new LocalizableResourceString(nameof(MauiGResources.ConversionFailed), MauiGResources.ResourceManager, typeof(MauiGResources)),
			category: "XamlParsing",
			defaultSeverity: DiagnosticSeverity.Error,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor RectConversionFailed = new DiagnosticDescriptor(
			id: "MAUIG1010",
			title: new LocalizableResourceString(nameof(MauiGResources.ConversionFailedTitle), MauiGResources.ResourceManager, typeof(MauiGResources)),
			messageFormat: new LocalizableResourceString(nameof(MauiGResources.RectConversionFailed), MauiGResources.ResourceManager, typeof(MauiGResources)),
			category: "XamlParsing",
			defaultSeverity: DiagnosticSeverity.Error,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor PointConversionFailed = new DiagnosticDescriptor(
			id: "MAUIG1010",
			title: new LocalizableResourceString(nameof(MauiGResources.ConversionFailedTitle), MauiGResources.ResourceManager, typeof(MauiGResources)),
			messageFormat: new LocalizableResourceString(nameof(MauiGResources.PointConversionFailed), MauiGResources.ResourceManager, typeof(MauiGResources)),
			category: "XamlParsing",
			defaultSeverity: DiagnosticSeverity.Error,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor ThicknessConversionFailed = new DiagnosticDescriptor(
			id: "MAUIG1010",
			title: new LocalizableResourceString(nameof(MauiGResources.ConversionFailedTitle), MauiGResources.ResourceManager, typeof(MauiGResources)),
			messageFormat: new LocalizableResourceString(nameof(MauiGResources.ThicknessConversionFailed), MauiGResources.ResourceManager, typeof(MauiGResources)),
			category: "XamlParsing",
			defaultSeverity: DiagnosticSeverity.Error,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor CornerRadiusConversionFailed = new DiagnosticDescriptor(
			id: "MAUIG1010",
			title: new LocalizableResourceString(nameof(MauiGResources.ConversionFailedTitle), MauiGResources.ResourceManager, typeof(MauiGResources)),
			messageFormat: new LocalizableResourceString(nameof(MauiGResources.CornerRadiusConversionFailed), MauiGResources.ResourceManager, typeof(MauiGResources)),
			category: "XamlParsing",
			defaultSeverity: DiagnosticSeverity.Error,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor EasingConversionFailed = new DiagnosticDescriptor(
			id: "MAUIG1010",
			title: new LocalizableResourceString(nameof(MauiGResources.ConversionFailedTitle), MauiGResources.ResourceManager, typeof(MauiGResources)),
			messageFormat: new LocalizableResourceString(nameof(MauiGResources.EasingConversionFailed), MauiGResources.ResourceManager, typeof(MauiGResources)),
			category: "XamlParsing",
			defaultSeverity: DiagnosticSeverity.Error,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor FlexBasisConversionFailed = new DiagnosticDescriptor(
			id: "MAUIG1010",
			title: new LocalizableResourceString(nameof(MauiGResources.ConversionFailedTitle), MauiGResources.ResourceManager, typeof(MauiGResources)),
			messageFormat: new LocalizableResourceString(nameof(MauiGResources.FlexBasisConversionFailed), MauiGResources.ResourceManager, typeof(MauiGResources)),
			category: "XamlParsing",
			defaultSeverity: DiagnosticSeverity.Error,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor FlowDirectionConversionFailed = new DiagnosticDescriptor(
			id: "MAUIG1010",
			title: new LocalizableResourceString(nameof(MauiGResources.ConversionFailedTitle), MauiGResources.ResourceManager, typeof(MauiGResources)),
			messageFormat: new LocalizableResourceString(nameof(MauiGResources.FlowDirectionConversionFailed), MauiGResources.ResourceManager, typeof(MauiGResources)),
			category: "XamlParsing",
			defaultSeverity: DiagnosticSeverity.Error,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor GridLengthConversionFailed = new DiagnosticDescriptor(
			id: "MAUIG1010",
			title: new LocalizableResourceString(nameof(MauiGResources.ConversionFailedTitle), MauiGResources.ResourceManager, typeof(MauiGResources)),
			messageFormat: new LocalizableResourceString(nameof(MauiGResources.GridLengthConversionFailed), MauiGResources.ResourceManager, typeof(MauiGResources)),
			category: "XamlParsing",
			defaultSeverity: DiagnosticSeverity.Error,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor ListStringConversionFailed = new DiagnosticDescriptor(
			id: "MAUIG1010",
			title: new LocalizableResourceString(nameof(MauiGResources.ConversionFailedTitle), MauiGResources.ResourceManager, typeof(MauiGResources)),
			messageFormat: new LocalizableResourceString(nameof(MauiGResources.ListStringConversionFailed), MauiGResources.ResourceManager, typeof(MauiGResources)),
			category: "XamlParsing",
			defaultSeverity: DiagnosticSeverity.Error,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor ColumnDefinitionCollectionConversionFailed = new DiagnosticDescriptor(
			id: "MAUIG1010",
			title: new LocalizableResourceString(nameof(MauiGResources.ConversionFailedTitle), MauiGResources.ResourceManager, typeof(MauiGResources)),
			messageFormat: new LocalizableResourceString(nameof(MauiGResources.ColumnDefinitionCollectionConversionFailed), MauiGResources.ResourceManager, typeof(MauiGResources)),
			category: "XamlParsing",
			defaultSeverity: DiagnosticSeverity.Error,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor RowDefinitionCollectionConversionFailed = new DiagnosticDescriptor(
			id: "MAUIG1010",
			title: new LocalizableResourceString(nameof(MauiGResources.ConversionFailedTitle), MauiGResources.ResourceManager, typeof(MauiGResources)),
			messageFormat: new LocalizableResourceString(nameof(MauiGResources.RowDefinitionCollectionConversionFailed), MauiGResources.ResourceManager, typeof(MauiGResources)),
			category: "XamlParsing",
			defaultSeverity: DiagnosticSeverity.Error,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor LayoutOptionsConversionFailed = new DiagnosticDescriptor(
			id: "MAUIG1010",
			title: new LocalizableResourceString(nameof(MauiGResources.ConversionFailedTitle), MauiGResources.ResourceManager, typeof(MauiGResources)),
			messageFormat: new LocalizableResourceString(nameof(MauiGResources.LayoutOptionsConversionFailed), MauiGResources.ResourceManager, typeof(MauiGResources)),
			category: "XamlParsing",
			defaultSeverity: DiagnosticSeverity.Error,
			isEnabledByDefault: true);

		//Symbol resolution
		public static DiagnosticDescriptor TypeResolution = new DiagnosticDescriptor(
			id: "MAUIX2000",
			title: new LocalizableResourceString(nameof(MauiGResources.SymbolResolution), MauiGResources.ResourceManager, typeof(MauiGResources)),
			messageFormat: new LocalizableResourceString(nameof(MauiGResources.TypeResolutionMessage), MauiGResources.ResourceManager, typeof(MauiGResources)),
			category: "XamlInflation",
			defaultSeverity: DiagnosticSeverity.Error,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor DuplicateTypeError = new DiagnosticDescriptor(
			id: "MAUIX2001",
			title: new LocalizableResourceString(nameof(MauiGResources.SymbolResolution), MauiGResources.ResourceManager, typeof(MauiGResources)),
			messageFormat: new LocalizableResourceString(nameof(MauiGResources.DuplicateTypeError), MauiGResources.ResourceManager, typeof(MauiGResources)),
			category: "XamlInflation",
			defaultSeverity: DiagnosticSeverity.Error,
			isEnabledByDefault: true);

		internal static DiagnosticDescriptor ConflictingXmlnsType = new DiagnosticDescriptor(
			id: "MAUIX2020",
			title: new LocalizableResourceString(nameof(MauiGResources.ConflictingXmlnsTypeTitle), MauiGResources.ResourceManager, typeof(MauiGResources)),
			messageFormat: new LocalizableResourceString(nameof(MauiGResources.ConflictingXmlnsTypeMessage), MauiGResources.ResourceManager, typeof(MauiGResources)),
			category: "XamlInflation",
			defaultSeverity: DiagnosticSeverity.Warning,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor UnrecognizedGeneratedMemberAccessibility = new DiagnosticDescriptor(
			id: "MAUIX2026",
			title: new LocalizableResourceString(nameof(MauiGResources.UnrecognizedGeneratedMemberAccessibilityTitle), MauiGResources.ResourceManager, typeof(MauiGResources)),
			messageFormat: new LocalizableResourceString(nameof(MauiGResources.UnrecognizedGeneratedMemberAccessibilityMessage), MauiGResources.ResourceManager, typeof(MauiGResources)),
			category: "XamlInflation",
			defaultSeverity: DiagnosticSeverity.Warning,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor MemberResolution = new DiagnosticDescriptor(
			id: "MAUIX2002",
			title: new LocalizableResourceString(nameof(MauiGResources.SymbolResolution), MauiGResources.ResourceManager, typeof(MauiGResources)),
			messageFormat: new LocalizableResourceString(nameof(MauiGResources.MemberResolution), MauiGResources.ResourceManager, typeof(MauiGResources)),
			category: "XamlInflation",
			defaultSeverity: DiagnosticSeverity.Error,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor MethodResolution = new DiagnosticDescriptor(
			id: "MAUIX2003",
			title: new LocalizableResourceString(nameof(MauiGResources.SymbolResolution), MauiGResources.ResourceManager, typeof(MauiGResources)),
			messageFormat: new LocalizableResourceString(nameof(MauiGResources.MethodResolution), MauiGResources.ResourceManager, typeof(MauiGResources)),
			category: "XamlInflation",
			defaultSeverity: DiagnosticSeverity.Error,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor DuplicateKeyInRD = new DiagnosticDescriptor(
			id: "MAUIX2004",
			title: new LocalizableResourceString(nameof(MauiGResources.DuplicateKeyInRD), MauiGResources.ResourceManager, typeof(MauiGResources)),
			messageFormat: new LocalizableResourceString(nameof(MauiGResources.DuplicateKeyInRD), MauiGResources.ResourceManager, typeof(MauiGResources)),
			category: "XamlInflation",
			defaultSeverity: DiagnosticSeverity.Error,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor RequiredProperty = new DiagnosticDescriptor(
			id: "MAUIX2005",
			title: new LocalizableResourceString(nameof(MauiGResources.RequiredPropertyTitle), MauiGResources.ResourceManager, typeof(MauiGResources)),
			messageFormat: new LocalizableResourceString(nameof(MauiGResources.RequiredPropertyMessage), MauiGResources.ResourceManager, typeof(MauiGResources)),
			category: "XamlInflation",
			defaultSeverity: DiagnosticSeverity.Warning,
			isEnabledByDefault: true);

		// Binding-related diagnostics (MAUIG2041-MAUIG2045 matching XC0041-XC0045)
		public static DiagnosticDescriptor BindingIndexerNotClosed = new DiagnosticDescriptor(
			id: "MAUIG2041",
			title: new LocalizableResourceString(nameof(MauiGResources.BindingCompilationFailed), MauiGResources.ResourceManager, typeof(MauiGResources)),
			messageFormat: new LocalizableResourceString(nameof(MauiGResources.BindingIndexerNotClosed), MauiGResources.ResourceManager, typeof(MauiGResources)),
			category: "XamlInflation",
			defaultSeverity: DiagnosticSeverity.Error,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor BindingIndexerEmpty = new DiagnosticDescriptor(
			id: "MAUIG2042",
			title: new LocalizableResourceString(nameof(MauiGResources.BindingCompilationFailed), MauiGResources.ResourceManager, typeof(MauiGResources)),
			messageFormat: new LocalizableResourceString(nameof(MauiGResources.BindingIndexerEmpty), MauiGResources.ResourceManager, typeof(MauiGResources)),
			category: "XamlInflation",
			defaultSeverity: DiagnosticSeverity.Error,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor BindingIndexerTypeUnsupported = new DiagnosticDescriptor(
			id: "MAUIG2043",
			title: new LocalizableResourceString(nameof(MauiGResources.BindingCompilationFailed), MauiGResources.ResourceManager, typeof(MauiGResources)),
			messageFormat: new LocalizableResourceString(nameof(MauiGResources.BindingIndexerTypeUnsupported), MauiGResources.ResourceManager, typeof(MauiGResources)),
			category: "XamlInflation",
			defaultSeverity: DiagnosticSeverity.Error,
			isEnabledByDefault: true);

		// MAUIG2045: BindingPropertyNotFound
		// This is a WARNING (not Error) because the MAUI source generator cannot always see properties
		// that are generated by other source generators (e.g., CommunityToolkit.Mvvm's [ObservableProperty]).
		// While this might indicate a typo, it could also be a valid property that will exist at runtime.
		// The binding will fall back to slower reflection-based binding, which will work if the property exists.
		// See: https://github.com/dotnet/maui/issues/[issue-number] for the source generator visibility limitation.
		public static DiagnosticDescriptor BindingPropertyNotFound = new DiagnosticDescriptor(
			id: "MAUIG2045",
			title: new LocalizableResourceString(nameof(MauiGResources.BindingCompilationWarning), MauiGResources.ResourceManager, typeof(MauiGResources)),
			messageFormat: new LocalizableResourceString(nameof(MauiGResources.BindingPropertyNotFound), MauiGResources.ResourceManager, typeof(MauiGResources)),
			category: "XamlInflation",
			defaultSeverity: DiagnosticSeverity.Warning,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor BindingSourceNotWritable = new DiagnosticDescriptor(
			id: "MAUIG2046",
			title: new LocalizableResourceString(nameof(MauiGResources.BindingCompilationWarning), MauiGResources.ResourceManager, typeof(MauiGResources)),
			messageFormat: new LocalizableResourceString(nameof(MauiGResources.BindingSourceNotWritable), MauiGResources.ResourceManager, typeof(MauiGResources)),
			category: "XamlInflation",
			defaultSeverity: DiagnosticSeverity.Warning,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor TemplateDataTypeMismatch = new DiagnosticDescriptor(
			id: "MAUIG2047",
			title: new LocalizableResourceString(nameof(MauiGResources.TemplateDataTypeMismatchTitle), MauiGResources.ResourceManager, typeof(MauiGResources)),
			messageFormat: new LocalizableResourceString(nameof(MauiGResources.TemplateDataTypeMismatch), MauiGResources.ResourceManager, typeof(MauiGResources)),
			category: "XamlInflation",
			defaultSeverity: DiagnosticSeverity.Info,
			isEnabledByDefault: true);

		// Binding warnings (MAUIG2024 matching XC0024)
		public static DiagnosticDescriptor BindingWithXDataTypeFromOuterScope = new DiagnosticDescriptor(
			id: "MAUIG2024",
			title: new LocalizableResourceString(nameof(MauiGResources.BindingCompilationWarning), MauiGResources.ResourceManager, typeof(MauiGResources)),
			messageFormat: new LocalizableResourceString(nameof(MauiGResources.BindingWithXDataTypeFromOuterScope), MauiGResources.ResourceManager, typeof(MauiGResources)),
			category: "XamlInflation",
			defaultSeverity: DiagnosticSeverity.Warning,
			isEnabledByDefault: true,
			helpLinkUri: "https://learn.microsoft.com/dotnet/maui/fundamentals/data-binding/compiled-bindings");

		// XAML issues (MAUIG2064 matching XC0064)
		public static DiagnosticDescriptor NamescopeDuplicate = new DiagnosticDescriptor(
			id: "MAUIG2064",
			title: new LocalizableResourceString(nameof(MauiGResources.NamescopeError), MauiGResources.ResourceManager, typeof(MauiGResources)),
			messageFormat: new LocalizableResourceString(nameof(MauiGResources.NamescopeDuplicate), MauiGResources.ResourceManager, typeof(MauiGResources)),
			category: "XamlInflation",
			defaultSeverity: DiagnosticSeverity.Error,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor StaticResourceNotFound = new DiagnosticDescriptor(
			id: "MAUIG2065",
			title: new LocalizableResourceString(nameof(MauiGResources.StaticResourceNotFoundTitle), MauiGResources.ResourceManager, typeof(MauiGResources)),
			messageFormat: new LocalizableResourceString(nameof(MauiGResources.StaticResourceNotFound), MauiGResources.ResourceManager, typeof(MauiGResources)),
			category: "XamlInflation",
			defaultSeverity: DiagnosticSeverity.Warning,
			isEnabledByDefault: true,
			helpLinkUri: "https://learn.microsoft.com/dotnet/maui/fundamentals/resource-dictionaries");

		public static DiagnosticDescriptor PropertyElementWithAttribute = new DiagnosticDescriptor(
			id: "MAUIX2006",
			title: "Property element has attributes",
			messageFormat: "{0}",
			category: "XamlParsing",
			defaultSeverity: DiagnosticSeverity.Warning,
			isEnabledByDefault: true);

		// C# Expressions
		public static DiagnosticDescriptor AmbiguousExpressionOrMarkup = new DiagnosticDescriptor(
			id: "MAUIX2007",
			title: "Ambiguous expression or markup extension",
			messageFormat: "'{0}' is ambiguous - both a property '{0}' and markup extension '{0}Extension' exist. Use '{{= {0}}}' for the property or '{{local:{0}}}' for the markup extension.",
			category: "XamlParsing",
			defaultSeverity: DiagnosticSeverity.Warning,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor AmbiguousMemberExpression = new DiagnosticDescriptor(
			id: "MAUIX2008",
			title: "Ambiguous member reference in expression",
			messageFormat: "'{0}' exists on both '{1}' and '{2}'. Use 'this.{0}' for the local member or '.{0}' for the binding.",
			category: "XamlParsing",
			defaultSeverity: DiagnosticSeverity.Error,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor MemberNotFound = new DiagnosticDescriptor(
			id: "MAUIX2009",
			title: "Member not found in expression",
			messageFormat: "'{0}' not found on '{1}' or '{2}'.",
			category: "XamlParsing",
			defaultSeverity: DiagnosticSeverity.Error,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor AmbiguousMemberWithStaticType = new DiagnosticDescriptor(
			id: "MAUIX2011",
			title: "Member name conflicts with static type",
			messageFormat: "'{0}' exists on '{1}' but is also a well-known static type. Use '.{0}' for the binding or fully qualify the static type (e.g., 'System.{0}').",
			category: "XamlParsing",
			defaultSeverity: DiagnosticSeverity.Warning,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor ExpressionNotSettable = new DiagnosticDescriptor(
			id: "MAUIX2010",
			title: "Expression cannot be used for two-way binding",
			messageFormat: "Expression '{0}' cannot generate a setter. Two-way binding to '{1}' will be one-way.",
			category: "XamlParsing",
			defaultSeverity: DiagnosticSeverity.Info,
			isEnabledByDefault: true);

		//CSS parsing
		public static DiagnosticDescriptor CssFailsAtRuntime = new DiagnosticDescriptor(
			id: "MAUIG1050",
			title: "Stylesheet fails to load",
			messageFormat: "This stylesheet throws when it is loaded at runtime: {0}",
			category: "CssParsing",
			defaultSeverity: DiagnosticSeverity.Warning,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor CssIgnored = new DiagnosticDescriptor(
			id: "MAUIG1051",
			title: "Stylesheet content is ignored",
			messageFormat: "Part of this stylesheet is ignored at runtime: {0}",
			category: "CssParsing",
			defaultSeverity: DiagnosticSeverity.Info,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor AsyncLambdaNotSupported = new DiagnosticDescriptor(
			id: "MAUIX2013",
			title: "Async lambda event handlers are not supported",
			messageFormat: "Async lambda event handlers are not supported. Use a regular method for async event handling.",
			category: "XamlParsing",
			defaultSeverity: DiagnosticSeverity.Error,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor LambdaMethodGroupReference = new DiagnosticDescriptor(
			id: "MAUIX2019",
			title: "Lambda body is a method group reference",
			messageFormat: "Lambda body '{0}' is a method group reference, not a method invocation.{1}",
			category: "XamlParsing",
			defaultSeverity: DiagnosticSeverity.Error,
			isEnabledByDefault: true);

		// x:Code diagnostics
		public static DiagnosticDescriptor XCodeRequiresPreview = new DiagnosticDescriptor(
			id: "MAUIX2012",
			title: "x:Code requires preview features",
			messageFormat: "x:Code requires EnablePreviewFeatures to be set to true.",
			category: "XamlParsing",
			defaultSeverity: DiagnosticSeverity.Error,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor XCodeNotChildOfRoot = new DiagnosticDescriptor(
			id: "MAUIX2015",
			title: "x:Code must be an immediate child of the root element",
			messageFormat: "x:Code must be an immediate child of the root element.",
			category: "XamlParsing",
			defaultSeverity: DiagnosticSeverity.Error,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor XCodeRequiresXClass = new DiagnosticDescriptor(
			id: "MAUIX2016",
			title: "x:Code requires x:Class on the root element",
			messageFormat: "x:Code requires x:Class to be specified on the root element.",
			category: "XamlParsing",
			defaultSeverity: DiagnosticSeverity.Error,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor XCodeRequiresSourceGen = new DiagnosticDescriptor(
			id: "MAUIX2023",
			title: "x:Code requires XAML source generation",
			messageFormat: "x:Code requires SourceGen as the only XAML inflator.",
			category: "XamlParsing",
			defaultSeverity: DiagnosticSeverity.Error,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor MissingEventHandler = new DiagnosticDescriptor(
			id: "MAUIX2014",
			title: new LocalizableResourceString(nameof(MauiGResources.MissingEventHandlerTitle), MauiGResources.ResourceManager, typeof(MauiGResources)),
			messageFormat: new LocalizableResourceString(nameof(MauiGResources.MissingEventHandler), MauiGResources.ResourceManager, typeof(MauiGResources)),
			category: "XamlInflation",
			defaultSeverity: DiagnosticSeverity.Error,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor StructIntermediateNotSettable = new DiagnosticDescriptor(
			id: "MAUIX2018",
			title: "Value type property in path has no setter",
			messageFormat: "Expression '{0}' contains a value type property without a setter, so two-way binding to '{1}' will be one-way. To enable two-way binding through a struct, add a setter to the intermediate property.",
			category: "XamlParsing",
			defaultSeverity: DiagnosticSeverity.Warning,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor ExtensionPropertyAmbiguous = new DiagnosticDescriptor(
			id: "MAUIX2021",
			title: new LocalizableResourceString(nameof(MauiGResources.SymbolResolution), MauiGResources.ResourceManager, typeof(MauiGResources)),
			messageFormat: new LocalizableResourceString(nameof(MauiGResources.ExtensionPropertyAmbiguous), MauiGResources.ResourceManager, typeof(MauiGResources)),
			category: "XamlInflation",
			defaultSeverity: DiagnosticSeverity.Error,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor ExtensionPropertyResolution = new DiagnosticDescriptor(
			id: "MAUIX2022",
			title: new LocalizableResourceString(nameof(MauiGResources.SymbolResolution), MauiGResources.ResourceManager, typeof(MauiGResources)),
			messageFormat: new LocalizableResourceString(nameof(MauiGResources.ExtensionPropertyResolution), MauiGResources.ResourceManager, typeof(MauiGResources)),
			category: "XamlInflation",
			defaultSeverity: DiagnosticSeverity.Error,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor StyleTargetTypeMismatch = new DiagnosticDescriptor(
			id: "MAUIX2024",
			title: new LocalizableResourceString(nameof(MauiGResources.StyleTargetTypeMismatchTitle), MauiGResources.ResourceManager, typeof(MauiGResources)),
			messageFormat: new LocalizableResourceString(nameof(MauiGResources.StyleTargetTypeMismatchMessage), MauiGResources.ResourceManager, typeof(MauiGResources)),
			category: "XamlInflation",
			defaultSeverity: DiagnosticSeverity.Warning,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor DuplicatePropertyAssignment = new DiagnosticDescriptor(
			id: "MAUIX2017",
			title: new LocalizableResourceString(nameof(MauiGResources.DuplicatePropertyAssignmentTitle), MauiGResources.ResourceManager, typeof(MauiGResources)),
			messageFormat: new LocalizableResourceString(nameof(MauiGResources.DuplicatePropertyAssignmentMessage), MauiGResources.ResourceManager, typeof(MauiGResources)),
			category: "XamlInflation",
			defaultSeverity: DiagnosticSeverity.Warning,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor ObsoleteFontSize = new DiagnosticDescriptor(
			id: "MAUIX2025",
			title: new LocalizableResourceString(nameof(MauiGResources.ObsoleteFontSizeTitle), MauiGResources.ResourceManager, typeof(MauiGResources)),
			messageFormat: new LocalizableResourceString(nameof(MauiGResources.ObsoleteFontSizeMessage), MauiGResources.ResourceManager, typeof(MauiGResources)),
			category: "XamlInflation",
			defaultSeverity: DiagnosticSeverity.Warning,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor EventTriggerReflectionFallback = new DiagnosticDescriptor(
			id: "MAUIX2030",
			title: "EventTrigger uses runtime reflection",
			messageFormat: "EventTrigger event '{0}' cannot use source-generated subscription because {1}. The trigger will use runtime reflection and may be incompatible with trimming or NativeAOT.",
			category: "XamlInflation",
			defaultSeverity: DiagnosticSeverity.Warning,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor GenericResourceShadowed = new DiagnosticDescriptor(
			id: "MAUIX2031",
			title: "Application resource hides a Generic.xaml resource",
			messageFormat: "Resource '{0}' is defined in both '{1}' and Generic.xaml. The definition in '{1}' takes precedence, so references to it are resolved at runtime. Move it to Generic.xaml to resolve them at build time.",
			category: "XamlInflation",
			defaultSeverity: DiagnosticSeverity.Info,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor ApplicationResourceCouldBeGeneric = new DiagnosticDescriptor(
			id: "MAUIX2032",
			title: "Application resource could move to Generic.xaml",
			messageFormat: "Resource '{0}' is defined in the application resources, so references to it are resolved at runtime. Move it to Generic.xaml to resolve them at build time.",
			category: "XamlInflation",
			defaultSeverity: DiagnosticSeverity.Info,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor GenericResourceRegistrationDisabled = new DiagnosticDescriptor(
			id: "MAUIX2033",
			title: "Generic.xaml resource fallback is unavailable",
			messageFormat: "Generic.xaml isn't registered for resource fallback because {0}.",
			category: "XamlInflation",
			defaultSeverity: DiagnosticSeverity.Warning,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor GenericResourceResolutionDisabled = new DiagnosticDescriptor(
			id: "MAUIX2034",
			title: "Generic.xaml build-time resolution is unavailable",
			messageFormat: "Build-time resolution of Generic.xaml resources is disabled because {0}.",
			category: "XamlInflation",
			defaultSeverity: DiagnosticSeverity.Info,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor ReadOnlyBindableProperty = new DiagnosticDescriptor(
			id: "MAUIX2026",
			title: new LocalizableResourceString(nameof(MauiGResources.ReadOnlyBindablePropertyTitle), MauiGResources.ResourceManager, typeof(MauiGResources)),
			messageFormat: new LocalizableResourceString(nameof(MauiGResources.ReadOnlyBindablePropertyMessage), MauiGResources.ResourceManager, typeof(MauiGResources)),
			category: "XamlInflation",
			defaultSeverity: DiagnosticSeverity.Warning,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor RelativeSourceBindingOnNonElement = new DiagnosticDescriptor(
			id: "MAUIX2027",
			title: new LocalizableResourceString(nameof(MauiGResources.RelativeSourceBindingOnNonElementTitle), MauiGResources.ResourceManager, typeof(MauiGResources)),
			messageFormat: new LocalizableResourceString(nameof(MauiGResources.RelativeSourceBindingOnNonElementMessage), MauiGResources.ResourceManager, typeof(MauiGResources)),
			category: "XamlInflation",
			defaultSeverity: DiagnosticSeverity.Warning,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor BindBackRequiresBinding = new DiagnosticDescriptor(
			id: "MAUIX2028",
			title: "BindBack requires a compiled binding",
			messageFormat: "BindBack '{0}' can only be used on a compiled binding to a bindable property with an x:DataType. '{1}' is not compiled to a binding.",
			category: "XamlParsing",
			defaultSeverity: DiagnosticSeverity.Error,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor BindBackMethodNotFound = new DiagnosticDescriptor(
			id: "MAUIX2029",
			title: "BindBack method not found",
			messageFormat: "BindBack method '{0}' was not found on '{1}'. It must be an accessible, non-generic instance method with exactly one parameter.",
			category: "XamlParsing",
			defaultSeverity: DiagnosticSeverity.Error,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor QueryPropertyConflictsWithIQueryAttributable = new DiagnosticDescriptor(
			id: "MAUI1201",
			title: "Use a single query parameter handling mechanism",
			messageFormat: "'{0}' implements IQueryAttributable and uses [QueryProperty] attributes. The source generator skips this type; handle the properties manually or remove the interface implementation.",
			category: "QueryProperty",
			defaultSeverity: DiagnosticSeverity.Warning,
			isEnabledByDefault: true);

		public static DiagnosticDescriptor QueryPropertyRequiresReflection = new DiagnosticDescriptor(
			id: "MAUI1200",
			title: "QueryProperty attributes cannot be source generated",
			messageFormat: "The [QueryProperty] attributes of '{0}' can't be source generated ({1}). Make the type partial or replace the attributes with an IQueryAttributable implementation.",
			category: "QueryProperty",
			defaultSeverity: DiagnosticSeverity.Error,
			isEnabledByDefault: true);

		// public static BuildExceptionCode TypeResolution = new BuildExceptionCode("XC", 0000, nameof(TypeResolution), "");
		// public static BuildExceptionCode PropertyResolution = new BuildExceptionCode("XC", 0001, nameof(PropertyResolution), "");
		// public static BuildExceptionCode MissingEventHandler = new BuildExceptionCode("XC", 0002, nameof(MissingEventHandler), "");
		// public static BuildExceptionCode PropertyMissing = new BuildExceptionCode("XC", 0003, nameof(PropertyMissing), "");
		// public static BuildExceptionCode ConstructorDefaultMissing = new BuildExceptionCode("XC", 0004, nameof(ConstructorDefaultMissing), "");
		// public static BuildExceptionCode ConstructorXArgsMissing = new BuildExceptionCode("XC", 0005, nameof(ConstructorXArgsMissing), "");
		// public static BuildExceptionCode MethodStaticMissing = new BuildExceptionCode("XC", 0006, nameof(MethodStaticMissing), "");
		// public static BuildExceptionCode EnumValueMissing = new BuildExceptionCode("XC", 0007, nameof(EnumValueMissing), "");
		// public static BuildExceptionCode AdderMissing = new BuildExceptionCode("XC", 0008, nameof(AdderMissing), "");
		// public static BuildExceptionCode MemberResolution = new BuildExceptionCode("XC", 0009, nameof(MemberResolution), "");

		// //BP,BO
		// public static BuildExceptionCode BPName = new BuildExceptionCode("XC", 0020, nameof(BPName), "");
		// public static BuildExceptionCode BPMissingGetter = new BuildExceptionCode("XC", 0021, nameof(BPMissingGetter), "");
		// public static BuildExceptionCode BindingWithoutDataType = new BuildExceptionCode("XC", 0022, nameof(BindingWithoutDataType), "https://learn.microsoft.com/dotnet/maui/fundamentals/data-binding/compiled-bindings"); //warning
		// public static BuildExceptionCode BindingWithNullDataType = new BuildExceptionCode("XC", 0023, nameof(BindingWithNullDataType), "https://learn.microsoft.com/dotnet/maui/fundamentals/data-binding/compiled-bindings"); //warning
		// public static BuildExceptionCode BindingWithXDataTypeFromOuterScope = new BuildExceptionCode("XC", 0024, nameof(BindingWithXDataTypeFromOuterScope), "https://learn.microsoft.com/dotnet/maui/fundamentals/data-binding/compiled-bindings");
		// public static BuildExceptionCode BindingWithSourceCompilationSkipped = new BuildExceptionCode("XC", 0025, nameof(BindingWithSourceCompilationSkipped), "https://learn.microsoft.com/dotnet/maui/fundamentals/data-binding/compiled-bindings"); //warning

		// //Bindings, conversions
		// public static BuildExceptionCode Conversion = new BuildExceptionCode("XC", 0040, nameof(Conversion), "");
		// public static BuildExceptionCode BindingIndexerNotClosed = new BuildExceptionCode("XC", 0041, nameof(BindingIndexerNotClosed), "");
		// public static BuildExceptionCode BindingIndexerEmpty = new BuildExceptionCode("XC", 0042, nameof(BindingIndexerEmpty), "");
		// public static BuildExceptionCode BindingIndexerTypeUnsupported = new BuildExceptionCode("XC", 0043, nameof(BindingIndexerTypeUnsupported), "");
		// public static BuildExceptionCode BindingIndexerParse = new BuildExceptionCode("XC", 0044, nameof(BindingIndexerParse), "");
		// public static BuildExceptionCode BindingPropertyNotFound = new BuildExceptionCode("XC", 0045, nameof(BindingPropertyNotFound), "");

		// //XAML issues
		// public static BuildExceptionCode MarkupNotClosed = new BuildExceptionCode("XC", 0060, nameof(MarkupNotClosed), "");
		// public static BuildExceptionCode MarkupParsingFailed = new BuildExceptionCode("XC", 0061, nameof(MarkupParsingFailed), "");
		// public static BuildExceptionCode XmlnsUndeclared = new BuildExceptionCode("XC", 0062, nameof(XmlnsUndeclared), "");
		// public static BuildExceptionCode SByteEnums = new BuildExceptionCode("XC", 0063, nameof(SByteEnums), "");
		// public static BuildExceptionCode NamescopeDuplicate = new BuildExceptionCode("XC", 0064, nameof(NamescopeDuplicate), "");
		// public static BuildExceptionCode ContentPropertyAttributeMissing = new BuildExceptionCode("XC", 0065, nameof(ContentPropertyAttributeMissing), "");
		// public static BuildExceptionCode InvalidXaml = new BuildExceptionCode("XC", 0066, nameof(InvalidXaml), "");


		// //Extensions
		// public static BuildExceptionCode XStaticSyntax = new BuildExceptionCode("XC", 0100, nameof(XStaticSyntax), "");
		// public static BuildExceptionCode XStaticResolution = new BuildExceptionCode("XC", 0101, nameof(XStaticResolution), "");
		// public static BuildExceptionCode XDataTypeSyntax = new BuildExceptionCode("XC", 0102, nameof(XDataTypeSyntax), "");
		// public static BuildExceptionCode UnattributedMarkupType = new BuildExceptionCode("XC", 0103, nameof(UnattributedMarkupType), ""); //warning

		// //Style, StyleSheets, Resources
		// public static BuildExceptionCode StyleSheetSourceOrContent = new BuildExceptionCode("XC", 0120, nameof(StyleSheetSourceOrContent), "");
		// public static BuildExceptionCode StyleSheetNoSourceOrContent = new BuildExceptionCode("XC", 0121, nameof(StyleSheetNoSourceOrContent), "");
		// public static BuildExceptionCode StyleSheetStyleNotALiteral = new BuildExceptionCode("XC", 0122, nameof(StyleSheetStyleNotALiteral), "");
		// public static BuildExceptionCode StyleSheetSourceNotALiteral = new BuildExceptionCode("XC", 0123, nameof(StyleSheetSourceNotALiteral), "");
		// public static BuildExceptionCode ResourceMissing = new BuildExceptionCode("XC", 0124, nameof(ResourceMissing), "");
		// public static BuildExceptionCode ResourceDictDuplicateKey = new BuildExceptionCode("XC", 0125, nameof(ResourceDictDuplicateKey), "");
		// public static BuildExceptionCode ResourceDictMissingKey = new BuildExceptionCode("XC", 0126, nameof(ResourceDictMissingKey), "");
		// public static BuildExceptionCode XKeyNotLiteral = new BuildExceptionCode("XC", 0127, nameof(XKeyNotLiteral), "");
		// public static BuildExceptionCode StaticResourceSyntax = new BuildExceptionCode("XC", 0128, nameof(StaticResourceSyntax), "");

		// //CSC equivalents
		// public static BuildExceptionCode ObsoleteProperty = new BuildExceptionCode("XC", 0618, nameof(ObsoleteProperty), ""); //warning

	}
}
