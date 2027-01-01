; Unshipped analyzer release
; https://github.com/dotnet/roslyn-analyzers/blob/master/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
MAUIG1001 | XamlParsing | Error | XamlParsingFailed
MAUIG1002 | XamlParsing | Error | AmbiguousType
MAUIG1003 | XamlParsing | Error | ExpressionNotClosed
MAUIG1010 | XamlParsing | Error | ConversionFailed
MAUIX2000 | XamlInflation | Error | TypeResolutionFailed
MAUIX2001 | XamlInflation | Error | Descriptors
MAUIX2002 | XamlInflation | Error | Descriptors
MAUIX2003 | XamlInflation | Error | Descriptors
MAUIX2004 | XamlInflation | Error | Descriptors
MAUIX2005 | XamlInflation | Warning | Descriptors
MAUIX2006 | XamlParsing | Warning | PropertyElementWithAttribute
MAUIX2014 | XamlInflation | Error | MissingEventHandler
MAUIG2024 | XamlInflation | Warning | BindingWithXDataTypeFromOuterScope
MAUIG2041 | XamlInflation | Error | BindingIndexerNotClosed
MAUIG2042 | XamlInflation | Error | BindingIndexerEmpty
MAUIG2043 | XamlInflation | Error | BindingIndexerTypeUnsupported
MAUIG2045 | XamlInflation | Warning | BindingPropertyNotFound
MAUIG2046 | XamlInflation | Warning | BindingSourceNotWritable
MAUIG2047 | XamlInflation | Info | TemplateDataTypeMismatch
MAUIG2064 | XamlInflation | Error | NamescopeDuplicate
MAUIG2065 | XamlInflation | Warning | StaticResourceNotFound
MAUIX2007 | XamlParsing | Warning | AmbiguousExpressionOrMarkup
MAUIX2008 | XamlParsing | Error | AmbiguousMemberExpression
MAUIX2009 | XamlParsing | Error | MemberNotFound
MAUIX2010 | XamlParsing | Info | ExpressionNotSettable
MAUIX2011 | XamlParsing | Warning | AmbiguousMemberWithStaticType
MAUIX2012 | XamlParsing | Error | XCodeRequiresPreview
MAUIX2013 | XamlParsing | Error | AsyncLambdaNotSupported
MAUIX2015 | XamlParsing | Error | XCodeNotChildOfRoot
MAUIX2016 | XamlParsing | Error | XCodeRequiresXClass
MAUIX2017 | XamlInflation | Warning | DuplicatePropertyAssignment
MAUIX2018 | XamlParsing | Warning | StructIntermediateNotSettable
MAUIX2019 | XamlParsing | Error | LambdaMethodGroupReference
MAUIX2020 | XamlInflation | Warning | ConflictingXmlnsType
MAUIX2021 | XamlInflation | Error | ExtensionPropertyAmbiguous
MAUIX2022 | XamlInflation | Error | ExtensionPropertyResolution
MAUIX2023 | XamlParsing | Error | XCodeRequiresSourceGen
MAUIX2024 | XamlInflation | Warning | StyleTargetTypeMismatch
MAUIX2025 | XamlInflation | Warning | ObsoleteFontSize
MAUIX2026 | XamlInflation | Warning | ReadOnlyBindableProperty
MAUIX2027 | XamlInflation | Warning | RelativeSourceBindingOnNonElement
MAUIX2028 | XamlParsing | Error | BindBackRequiresBinding
MAUIX2029 | XamlParsing | Error | BindBackMethodNotFound
MAUIX2030 | XamlInflation | Warning | EventTriggerReflectionFallback
MAUIX2031 | XamlInflation | Info | GenericResourceShadowed
MAUIX2032 | XamlInflation | Info | ApplicationResourceCouldBeGeneric
MAUIX2033 | XamlInflation | Warning | GenericResourceRegistrationDisabled
MAUIX2034 | XamlInflation | Info | GenericResourceResolutionDisabled
MAUI1200 | QueryProperty | Error | QueryPropertyRequiresReflection
MAUI1201 | QueryProperty | Warning | QueryPropertyConflictsWithIQueryAttributable
MAUIG1050 | CssParsing | Warning | CssFailsAtRuntime
MAUIG1051 | CssParsing | Info | CssIgnored
