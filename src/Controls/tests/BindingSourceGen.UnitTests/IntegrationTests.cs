using System.Text;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;
using Microsoft.Maui.Controls.BindingSourceGen;
using Microsoft.Maui.Dispatching;
using Xunit;

namespace BindingSourceGen.UnitTests;

public class IntegrationTests
{
	[Fact]
	public void AuditEnumIndexerNotificationMatchesReflectionBinding()
	{
		var values = RunScenario("""
			#nullable enable
			using System.ComponentModel;
			using Microsoft.Maui.Controls;
			public enum Key { Child, Other }
			public class Node : INotifyPropertyChanged
			{
				string _value = "initial";
				public event PropertyChangedEventHandler? PropertyChanged;
				public string this[Key key] => _value;
				public void Update(Key key, string value, bool useNumericNotification = false)
				{
					_value = value;
					var propertyName = useNumericNotification ? $"Item[{(int)key}]" : $"Item[{key}]";
					PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
				}
			}
			public static class Scenario
			{
				public static string?[] Run()
				{
					var source = new Node();
					var generated = new Label { BindingContext = source };
					generated.SetBinding(Label.TextProperty, static (Node n) => n[Key.Child]);
					var reflection = new Label { BindingContext = source };
					reflection.SetBinding(Label.TextProperty, new Binding("[Child]"));
					source.Update(Key.Child, "updated");
					var reflectionAfterNamed = reflection.Text;
					var generatedAfterNamed = generated.Text;
					source.Update(Key.Child, "updated by numeric notification", useNumericNotification: true);
					return [reflectionAfterNamed, generatedAfterNamed, generated.Text];
				}

				public static void Main() { }
			}
			""");

		Assert.Equal(new string?[] { "updated", "updated", "updated by numeric notification" }, values);
	}

	[Theory]
	[InlineData("public enum Key { Other = 9, Alternate = 9 }", "Key.Other")]
	[InlineData("public enum Key { Other = 9, Alternate = 9 }", "Key.Alternate")]
	[InlineData("[System.Flags] public enum Key { One = 1, Two = 2 }", "Key.One | Key.Two")]
	public void EnumIndexerNotificationMatchesRuntimeFormatting(string enumDeclaration, string keyExpression)
	{
		var values = RunScenario($$"""
			#nullable enable
			using System.ComponentModel;
			using System.Runtime.CompilerServices;
			using Microsoft.Maui.Controls;
			{{enumDeclaration}}
			public class Node : INotifyPropertyChanged
			{
				string _value = "initial";
				public event PropertyChangedEventHandler? PropertyChanged;
				public int GetterCount { get; private set; }
				[IndexerName("Lookup")]
				public string this[Key key]
				{
					get
					{
						GetterCount++;
						return _value;
					}
				}
				public void Update(Key key, string value, bool useNumericNotification = false)
				{
					_value = value;
					var propertyName = useNumericNotification ? $"Lookup[{(int)key}]" : $"Lookup[{key}]";
					PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
				}
				public int NotifyAll(string? propertyName)
				{
					int before = GetterCount;
					PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
					return GetterCount - before;
				}
			}
			public static class Scenario
			{
				public static string?[] Run()
				{
					var source = new Node();
					var generated = new Label { BindingContext = source };
					generated.SetBinding(Label.TextProperty, static (Node n) => n[{{keyExpression}}]);
					source.Update({{keyExpression}}, "updated");
					var afterFormatted = generated.Text;
					source.Update({{keyExpression}}, "updated by numeric notification", useNumericNotification: true);
					var afterNumeric = generated.Text;
					var nullNotificationCount = source.NotifyAll(null);
					var emptyNotificationCount = source.NotifyAll("");
					return [
						afterFormatted,
						afterNumeric,
						nullNotificationCount.ToString(System.Globalization.CultureInfo.InvariantCulture),
						emptyNotificationCount.ToString(System.Globalization.CultureInfo.InvariantCulture),
					];
				}

				public static void Main() { }
			}
			""");

		Assert.Equal(new string?[] { "updated", "updated by numeric notification", "2", "2" }, values);
	}

	static string?[] RunScenario(string source)
	{
		var result = SourceGenHelpers.Run(source);
		AssertExtensions.AssertNoDiagnostics(result);

		using var assemblyStream = new MemoryStream();
		var emitResult = result.GeneratedCompilation.Emit(assemblyStream);
		Assert.True(emitResult.Success, string.Join(Environment.NewLine, emitResult.Diagnostics));

		assemblyStream.Position = 0;
		var loadContext = new AssemblyLoadContext(name: null, isCollectible: true);
		var previousProvider = DispatcherProvider.Current;
		try
		{
			var assembly = loadContext.LoadFromStream(assemblyStream);
			var scenario = assembly.GetType("Scenario");
			Assert.NotNull(scenario);
			var run = scenario.GetMethod("Run");
			Assert.NotNull(run);

			DispatcherProvider.SetCurrent(new InlineDispatcherProvider());
			return Assert.IsType<string?[]>(run.Invoke(null, null));
		}
		finally
		{
			DispatcherProvider.SetCurrent(previousProvider);
			loadContext.Unload();
		}
	}

	sealed class InlineDispatcherProvider : IDispatcherProvider
	{
		readonly IDispatcher _dispatcher = new InlineDispatcher();

		public IDispatcher? GetForCurrentThread() => _dispatcher;
	}

	sealed class InlineDispatcher : IDispatcher
	{
		public bool IsDispatchRequired => false;

		public bool Dispatch(Action action)
		{
			action();
			return true;
		}

		public bool DispatchDelayed(TimeSpan delay, Action action) =>
			throw new NotSupportedException();

		public IDispatcherTimer CreateTimer() =>
			throw new NotSupportedException();
	}

	[Theory]
	[InlineData("char", "'a'")]
	[InlineData("char", "'\\n'")]
	[InlineData("long", "5L")]
	[InlineData("bool", "true")]
	[InlineData("float", "float.NaN")]
	[InlineData("float", "float.PositiveInfinity")]
	[InlineData("float", "float.NegativeInfinity")]
	[InlineData("double", "1.5")]
	[InlineData("double", "1D")]
	[InlineData("double", "double.NaN")]
	[InlineData("double", "double.PositiveInfinity")]
	[InlineData("double", "double.NegativeInfinity")]
	[InlineData("string", "\"a\\\"b\\\\c\"")]
	public void GenerateTwoWayBindingWithConstantIndexerKey(string keyType, string key)
	{
		var source = $$"""
        using Microsoft.Maui.Controls;

        var label = new Label();
        label.SetBinding(Label.TextProperty, static (IndexerSource source) => source[{{key}}], mode: BindingMode.TwoWay);

        public class IndexerSource
        {
            public string? this[{{keyType}} key] { get => null; set { } }
            public int this[int key] { get => 0; set { } }
        }
        """;

		var result = SourceGenHelpers.Run(source);

		AssertExtensions.AssertNoDiagnostics(result);
		Assert.Contains("] = value;", SourceGenHelpers.GetGeneratedBindingSource(result), StringComparison.Ordinal);
	}

	[Fact]
	public void GenerateSimpleBinding()
	{
		var source = """
        using Microsoft.Maui.Controls;
        // A nongeneric property, whose type the generator infers from its initializer.
        var dial = new Dial();
        dial.SetBinding(Dial.RotationProperty, static (string s) => s.Length);

        public sealed class Dial : BindableObject
        {
            public static readonly BindableProperty RotationProperty = BindableProperty.Create("Rotation", typeof(double), typeof(Dial), 0d);
        }
        """;

		var result = SourceGenHelpers.Run(source);
		Assert.NotNull(result.Binding);

		var id = SourceGenHelpers.GetStableBindingId(result.Binding);

		AssertExtensions.AssertNoDiagnostics(result);
		AssertExtensions.CodeIsEqual(
			$$"""
            //------------------------------------------------------------------------------
            // <auto-generated>
            //     This code was generated by a .NET MAUI source generator.
            //
            //     Changes to this file may cause incorrect behavior and will be lost if
            //     the code is regenerated.
            // </auto-generated>
            //------------------------------------------------------------------------------
            #nullable enable

            namespace System.Runtime.CompilerServices
            {
                using System;
                using System.Diagnostics;

                {{BindingCodeWriter.GeneratedCodeAttribute}}
                [Conditional("DEBUG")]
                [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
                file sealed class InterceptsLocationAttribute : Attribute
                {
                    public InterceptsLocationAttribute(int version, string data)
                    {
                        _ = version;
                        _ = data;
                    }
                }
            }

            namespace Microsoft.Maui.Controls.Generated
            {
                internal static partial class GeneratedBindingInterceptors
                {
            
                    {{BindingCodeWriter.GeneratedCodeAttribute}}
                    [global::System.Runtime.CompilerServices.InterceptsLocationAttribute({{result.Binding.InterceptableLocation!.Version}}, @"{{result.Binding.InterceptableLocation!.Data}}")]
                    public static void SetBinding{{id}}(
                        this global::Microsoft.Maui.Controls.BindableObject bindableObject,
                        global::Microsoft.Maui.Controls.BindableProperty bindableProperty,
                        global::System.Func<string, int> getter,
                        global::Microsoft.Maui.Controls.BindingMode mode = global::Microsoft.Maui.Controls.BindingMode.Default,
                        global::Microsoft.Maui.Controls.IValueConverter? converter = null,
                        object? converterParameter = null,
                        string? stringFormat = null,
                        object? source = null,
                        object? fallbackValue = null,
                        object? targetNullValue = null)
                    {
                        if (bindableProperty.ReturnType == typeof(double) && global::Microsoft.Maui.Controls.Internals.TypedBindingBase.CanUseGeneratedConversion(bindableProperty) && !ShouldUseSetter(mode, bindableProperty))
                        {
                            var targetTypedBinding = new global::Microsoft.Maui.Controls.Internals.TypedBinding<string, double>(
                                getter: source => ((double)getter(source), true),
                                setter: null,
                                listenerCount: 1,
                                subscriber: null)
                            {
                                Mode = mode,
                                Source = source,
                            };

                            bindableObject.SetBinding(bindableProperty, targetTypedBinding);
                            return;
                        }
                        global::System.Action<string, int>? setter = null;
                        if (ShouldUseSetter(mode, bindableProperty))
                        {
                            setter = global::Microsoft.Maui.Controls.Internals.TypedBinding<string, int>.ReadOnlySetter;
                        }

                        var binding = new global::Microsoft.Maui.Controls.Internals.TypedBinding<string, int>(
                            getter: source => (getter(source), true),
                            setter,
                            listenerCount: 1,
                            subscriber: null)

                            {

                            	Mode = mode,

                            	Converter = converter,

                            	ConverterParameter = converterParameter,

                            	StringFormat = stringFormat,

                            	Source = source,

                            	FallbackValue = fallbackValue,

                            	TargetNullValue = targetNullValue,

                            };
                        bindableObject.SetBinding(bindableProperty, binding);
                    }
                }
            }
            """,
			SourceGenHelpers.GetGeneratedBindingSource(result));
	}

	[Fact]
	public void GeneratedHintNameDoesNotIncludeSourceFilePath()
	{
		var source = """
        using Microsoft.Maui.Controls;
        var label = new Label();
        label.SetBinding(Label.RotationProperty, static (string s) => s.Length);
        """;
		var filePath = @"E:\GitHub\Esri\arcgis-toolkit-dotnet\src\Toolkit\Toolkit.Maui\Toolkit\UI\Controls\OfflineMapAreas\OfflineMapAreasView.Maui.cs";

		var result = SourceGenHelpers.Run(new Dictionary<string, string> { { filePath, source } });
		var generatedFile = SourceGenHelpers.GetGeneratedBindingFile(result);
		var stableLocationId = SourceGenHelpers.GetStableBindingId(result.Binding);

		AssertExtensions.AssertNoDiagnostics(result);
		Assert.StartsWith(SourceGenHelpers.BindingGeneratedSourceHintNamePrefix, generatedFile.Key, StringComparison.Ordinal);
		Assert.Contains(stableLocationId, generatedFile.Key, StringComparison.Ordinal);
		Assert.EndsWith("-3-7.g.cs", generatedFile.Key, StringComparison.Ordinal);
		Assert.DoesNotContain("OfflineMapAreasView", generatedFile.Key, StringComparison.Ordinal);
		Assert.DoesNotContain("GitHub", generatedFile.Key, StringComparison.Ordinal);
		Assert.True(generatedFile.Key.Length < 80);
	}

	[Fact]
	public void GeneratedMethodNameUsesStableLocationId()
	{
		var source = """
        using Microsoft.Maui.Controls;
        var label = new Label();
        label.SetBinding(Label.RotationProperty, static (string s) => s.Length);
        """;

		var result = SourceGenHelpers.Run(source);
		var stableLocationId = SourceGenHelpers.GetStableBindingId(result.Binding);

		AssertExtensions.AssertNoDiagnostics(result);
		Assert.Contains($"public static void SetBinding{stableLocationId}(", SourceGenHelpers.GetGeneratedBindingSource(result), StringComparison.Ordinal);
	}

	[Fact]
	public void GenerateBindingForNullConditionalTarget()
	{
		var source = """
        using Microsoft.Maui.Controls;
        Label? label = new Label();
        label?.SetBinding(Label.RotationProperty, static (string s) => s.Length);
        """;

		var result = SourceGenHelpers.Run(source);

		AssertExtensions.AssertNoDiagnostics(result);
		Assert.NotNull(result.Binding);
		Assert.NotNull(result.Binding.InterceptableLocation);
	}

	[Fact]
	public void GenerateSimpleBindingCreate()
	{
		var source = """
        using Microsoft.Maui.Controls;
        var bindingBase = Binding.Create(static (string s) => s.Length);
        """;

		var result = SourceGenHelpers.Run(source);
		AssertExtensions.AssertNoDiagnostics(result);
		Assert.NotNull(result.Binding);

		var id = SourceGenHelpers.GetStableBindingId(result.Binding);

		AssertExtensions.CodeIsEqual(
			$$"""
            //------------------------------------------------------------------------------
            // <auto-generated>
            //     This code was generated by a .NET MAUI source generator.
            //
            //     Changes to this file may cause incorrect behavior and will be lost if
            //     the code is regenerated.
            // </auto-generated>
            //------------------------------------------------------------------------------
            #nullable enable

            namespace System.Runtime.CompilerServices
            {
                using System;
                using System.Diagnostics;

                {{BindingCodeWriter.GeneratedCodeAttribute}}
                [Conditional("DEBUG")]
                [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
                file sealed class InterceptsLocationAttribute : Attribute
                {
                    public InterceptsLocationAttribute(int version, string data)
                    {
                        _ = version;
                        _ = data;
                    }
                }
            }

            namespace Microsoft.Maui.Controls.Generated
            {
                internal static partial class GeneratedBindingInterceptors
                {
                    {{BindingCodeWriter.GeneratedCodeAttribute}}
                    [global::System.Runtime.CompilerServices.InterceptsLocationAttribute({{result.Binding.InterceptableLocation!.Version}}, @"{{result.Binding.InterceptableLocation!.Data}}")]
                    public static global::Microsoft.Maui.Controls.BindingBase Create{{id}}(
                        global::System.Func<string, int> getter,
                        global::Microsoft.Maui.Controls.BindingMode mode = global::Microsoft.Maui.Controls.BindingMode.Default,
                        global::Microsoft.Maui.Controls.IValueConverter? converter = null,
                        object? converterParameter = null,
                        string? stringFormat = null,
                        object? source = null,
                        object? fallbackValue = null,
                        object? targetNullValue = null)
                    {
                        global::System.Action<string, int>? setter = null;
                        if (ShouldUseSetter(mode))
                        {
                            setter = global::Microsoft.Maui.Controls.Internals.TypedBinding<string, int>.ReadOnlySetter;
                        }

                        var binding = new global::Microsoft.Maui.Controls.Internals.TypedBinding<string, int>(
                            getter: source => (getter(source), true),
                            setter,
                            listenerCount: 1,
                            subscriber: null)

                            {

                            	Mode = mode,

                            	Converter = converter,

                            	ConverterParameter = converterParameter,

                            	StringFormat = stringFormat,

                            	Source = source,

                            	FallbackValue = fallbackValue,

                            	TargetNullValue = targetNullValue,

                            };
                        return binding;
                    }
                }
            }
            """,
			SourceGenHelpers.GetGeneratedBindingSource(result));
	}

	[Fact]
	public void IgnoresOtherOtherCreateMethod()
	{
		var source = """
        using System;
        using Microsoft.Maui.Controls.Internals;
        using MyNamespace;
        var bindingBase = MyBinding.Create(static (string s) => s.Length);

        namespace MyNamespace
        {
            public static class MyBinding
            {
                public static TypedBinding<string, int> Create(Func<string, int> getter)
                {
                    throw new NotImplementedException();
                }
            }
        }
        """;

		var result = SourceGenHelpers.Run(source);

		AssertExtensions.AssertNoDiagnostics(result);
		Assert.Null(result.Binding);
	}

	[Fact]
	public void IgnoresOtherBindingCreateMethod()
	{
		var source = """
        using MyNamespace;
        var bindingBase = Binding.Create(static (string s) => s.Length);
  
        namespace MyNamespace
        {
            public class Binding
            {
                public static Microsoft.Maui.Controls.BindingBase Create<TSource, TProperty>(
                    global::System.Func<TSource, TProperty> getter,
                    global::Microsoft.Maui.Controls.BindingMode mode = global::Microsoft.Maui.Controls.BindingMode.Default,
                    Microsoft.Maui.Controls.IValueConverter? converter = null,
                    object? converterParameter = null,
                    string? stringFormat = null,
                    object? source = null,
                    object? fallbackValue = null,
                    object? targetNullValue = null)
                {
                    throw new global::System.InvalidOperationException($"Call to Create<{typeof(TSource)}, {typeof(TProperty)}>() was not intercepted.");
                }
            }
        }
        """;

		var result = SourceGenHelpers.Run(source);

		AssertExtensions.AssertNoDiagnostics(result);
		Assert.Null(result.Binding);
	}

	[Fact]
	public void GenerateSimpleBindingWhenNullableDisabledNonNullableValueType()
	{
		var source = """
        #nullable disable
        using Microsoft.Maui.Controls;
        using MyNamespace;

        var dial = new Dial();
        dial.SetBinding(Dial.RotationProperty, static (A a) => a.B.C);

        public sealed class Dial : BindableObject
        {
            public static readonly BindableProperty RotationProperty = BindableProperty.Create("Rotation", typeof(double), typeof(Dial), 0d);
        }

        namespace MyNamespace
            {
                public class A
                {
                    public B B { get; set; }
                }

                public class B
                {
                    public int C { get; set; }
                }
            }
        """;

		var result = SourceGenHelpers.Run(source);
		Assert.NotNull(result.Binding);
		var id = SourceGenHelpers.GetStableBindingId(result.Binding);
		AssertExtensions.AssertNoDiagnostics(result);
		AssertExtensions.CodeIsEqual(
			$$"""
            //------------------------------------------------------------------------------
            // <auto-generated>
            //     This code was generated by a .NET MAUI source generator.
            //
            //     Changes to this file may cause incorrect behavior and will be lost if
            //     the code is regenerated.
            // </auto-generated>
            //------------------------------------------------------------------------------
            #nullable enable

            namespace System.Runtime.CompilerServices
            {
                using System;
                using System.Diagnostics;

                {{BindingCodeWriter.GeneratedCodeAttribute}}
                [Conditional("DEBUG")]
                [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
                file sealed class InterceptsLocationAttribute : Attribute
                {
                    public InterceptsLocationAttribute(int version, string data)
                    {
                        _ = version;
                        _ = data;
                    }
                }
            }

            namespace Microsoft.Maui.Controls.Generated
            {
                internal static partial class GeneratedBindingInterceptors
                {
            
                    {{BindingCodeWriter.GeneratedCodeAttribute}}
                    [global::System.Runtime.CompilerServices.InterceptsLocationAttribute({{result.Binding.InterceptableLocation!.Version}}, @"{{result.Binding.InterceptableLocation!.Data}}")]
                    public static void SetBinding{{id}}(
                        this global::Microsoft.Maui.Controls.BindableObject bindableObject,
                        global::Microsoft.Maui.Controls.BindableProperty bindableProperty,
                        global::System.Func<global::MyNamespace.A?, int> getter,
                        global::Microsoft.Maui.Controls.BindingMode mode = global::Microsoft.Maui.Controls.BindingMode.Default,
                        global::Microsoft.Maui.Controls.IValueConverter? converter = null,
                        object? converterParameter = null,
                        string? stringFormat = null,
                        object? source = null,
                        object? fallbackValue = null,
                        object? targetNullValue = null)
                    {
                        if (bindableProperty.ReturnType == typeof(double) && global::Microsoft.Maui.Controls.Internals.TypedBindingBase.CanUseGeneratedConversion(bindableProperty) && !ShouldUseSetter(mode, bindableProperty))
                        {
                            var targetTypedBinding = new global::Microsoft.Maui.Controls.Internals.TypedBinding<global::MyNamespace.A?, double>(
                                {{AssertExtensions.SingleReadGetter("if (source!.B is not { } receiver0) return (default!, false);", "receiver0.C", "(double)bindingValue")}}
                                setter: null,
                                listenerCount: 2,
                                subscriber: static (global::MyNamespace.A? source, ref global::Microsoft.Maui.Controls.Internals.TypedBindingListeners listeners) =>
                                {
                                    if (source is null) return;
                                    listeners.Listen(source, "B");
                                    if (source?.B is not { } part1) return;
                                    listeners.Listen(part1, "C");
                                })
                            {
                                Mode = mode,
                                Source = source,
                            };

                            bindableObject.SetBinding(bindableProperty, targetTypedBinding);
                            return;
                        }
                        global::System.Action<global::MyNamespace.A?, int>? setter = null;
                        if (ShouldUseSetter(mode, bindableProperty))
                        {
                            setter = static (source, value) =>
                            {
                                if (source is {} p0
                                    && p0.B is {} p1)
                                {
                                    p1.C = value;
                                }
                            };
                        }

                        var binding = new global::Microsoft.Maui.Controls.Internals.TypedBinding<global::MyNamespace.A?, int>(
                            {{AssertExtensions.SingleReadGetter("if (source!.B is not { } receiver0) return (default!, false);", "receiver0.C")}}
                            setter,
                            listenerCount: 2,
                            subscriber: static (global::MyNamespace.A? source, ref global::Microsoft.Maui.Controls.Internals.TypedBindingListeners listeners) =>
                            {
                                if (source is null) return;
                                listeners.Listen(source, "B");
                                if (source?.B is not { } part1) return;
                                listeners.Listen(part1, "C");
                            })

                            {

                            	Mode = mode,

                            	Converter = converter,

                            	ConverterParameter = converterParameter,

                            	StringFormat = stringFormat,

                            	Source = source,

                            	FallbackValue = fallbackValue,

                            	TargetNullValue = targetNullValue,

                            };
                        bindableObject.SetBinding(bindableProperty, binding);
                    }
                }
            }
            """,
			SourceGenHelpers.GetGeneratedBindingSource(result));
	}

	[Fact]
	public void GenerateSimpleBindingWhenNullableDisabledNonNullableValueTypeWithIndexers()
	{
		var source = """
        #nullable disable
        using Microsoft.Maui.Controls;
        using System.Collections.Generic;
        using MyNamespace;

        var dial = new Dial();
        dial.SetBinding(Dial.RotationProperty, static (A a) => a.B[0].C);

        public sealed class Dial : BindableObject
        {
            public static readonly BindableProperty RotationProperty = BindableProperty.Create("Rotation", typeof(double), typeof(Dial), 0d);
        }

        namespace MyNamespace
            {
                public class A
                {
                    public List<B> B { get; set; }
                }

                public class B
                {
                    public int C { get; set; }
                }
            }
        """;

		var result = SourceGenHelpers.Run(source);
		Assert.NotNull(result.Binding);
		var id = SourceGenHelpers.GetStableBindingId(result.Binding);
		AssertExtensions.AssertNoDiagnostics(result);
		AssertExtensions.CodeIsEqual(
			$$"""
            //------------------------------------------------------------------------------
            // <auto-generated>
            //     This code was generated by a .NET MAUI source generator.
            //
            //     Changes to this file may cause incorrect behavior and will be lost if
            //     the code is regenerated.
            // </auto-generated>
            //------------------------------------------------------------------------------
            #nullable enable

            namespace System.Runtime.CompilerServices
            {
                using System;
                using System.Diagnostics;

                {{BindingCodeWriter.GeneratedCodeAttribute}}
                [Conditional("DEBUG")]
                [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
                file sealed class InterceptsLocationAttribute : Attribute
                {
                    public InterceptsLocationAttribute(int version, string data)
                    {
                        _ = version;
                        _ = data;
                    }
                }
            }

            namespace Microsoft.Maui.Controls.Generated
            {
                internal static partial class GeneratedBindingInterceptors
                {
            
                    {{BindingCodeWriter.GeneratedCodeAttribute}}
                    [global::System.Runtime.CompilerServices.InterceptsLocationAttribute({{result.Binding.InterceptableLocation!.Version}}, @"{{result.Binding.InterceptableLocation!.Data}}")]
                    public static void SetBinding{{id}}(
                        this global::Microsoft.Maui.Controls.BindableObject bindableObject,
                        global::Microsoft.Maui.Controls.BindableProperty bindableProperty,
                        global::System.Func<global::MyNamespace.A?, int> getter,
                        global::Microsoft.Maui.Controls.BindingMode mode = global::Microsoft.Maui.Controls.BindingMode.Default,
                        global::Microsoft.Maui.Controls.IValueConverter? converter = null,
                        object? converterParameter = null,
                        string? stringFormat = null,
                        object? source = null,
                        object? fallbackValue = null,
                        object? targetNullValue = null)
                    {
                        if (bindableProperty.ReturnType == typeof(double) && global::Microsoft.Maui.Controls.Internals.TypedBindingBase.CanUseGeneratedConversion(bindableProperty) && !ShouldUseSetter(mode, bindableProperty))
                        {
                            var targetTypedBinding = new global::Microsoft.Maui.Controls.Internals.TypedBinding<global::MyNamespace.A?, double>(
                                {{AssertExtensions.SingleReadGetter("if (source!.B is not { } receiver0) return (default!, false);\nif (receiver0[0] is not { } receiver1) return (default!, false);", "receiver1.C", "(double)bindingValue")}}
                                setter: null,
                                listenerCount: 4,
                                subscriber: static (global::MyNamespace.A? source, ref global::Microsoft.Maui.Controls.Internals.TypedBindingListeners listeners) =>
                                {
                                    if (source is null) return;
                                    listeners.Listen(source, "B");
                                    if (source?.B is not { } part1) return;
                                    listeners.Listen(part1, "Item");
                                    if (source?.B is not { } part2) return;
                                    listeners.Listen(part2, "Item[0]");
                                    if (source?.B?[0] is not { } part3) return;
                                    listeners.Listen(part3, "C");
                                })
                            {
                                Mode = mode,
                                Source = source,
                            };

                            bindableObject.SetBinding(bindableProperty, targetTypedBinding);
                            return;
                        }
                        global::System.Action<global::MyNamespace.A?, int>? setter = null;
                        if (ShouldUseSetter(mode, bindableProperty))
                        {
                            setter = static (source, value) =>
                            {
                                if (source is {} p0
                                    && p0.B is {} p1
                                    && p1[0] is {} p2)
                                {
                                    p2.C = value;
                                }
                            };
                        }

                        var binding = new global::Microsoft.Maui.Controls.Internals.TypedBinding<global::MyNamespace.A?, int>(
                            {{AssertExtensions.SingleReadGetter("if (source!.B is not { } receiver0) return (default!, false);\nif (receiver0[0] is not { } receiver1) return (default!, false);", "receiver1.C")}}
                            setter,
                            listenerCount: 4,
                            subscriber: static (global::MyNamespace.A? source, ref global::Microsoft.Maui.Controls.Internals.TypedBindingListeners listeners) =>
                            {
                                if (source is null) return;
                                listeners.Listen(source, "B");
                                if (source?.B is not { } part1) return;
                                listeners.Listen(part1, "Item");
                                if (source?.B is not { } part2) return;
                                listeners.Listen(part2, "Item[0]");
                                if (source?.B?[0] is not { } part3) return;
                                listeners.Listen(part3, "C");
                            })

                            {

                            	Mode = mode,

                            	Converter = converter,

                            	ConverterParameter = converterParameter,

                            	StringFormat = stringFormat,

                            	Source = source,

                            	FallbackValue = fallbackValue,

                            	TargetNullValue = targetNullValue,

                            };
                        bindableObject.SetBinding(bindableProperty, binding);
                    }
                }
            }
            """,
							SourceGenHelpers.GetGeneratedBindingSource(result));
	}

	public static IEnumerable<object[]> GenerateSimpleBindingWhenNullableDisabledAndPropertyNullableData =>
		new List<object[]>
		{
			new object[]
			{
				"""
                // Nullable value type
                #nullable disable
                using Microsoft.Maui.Controls;
                using MyNamespace;

                var label = new Label();
                label.SetBinding(Label.RotationProperty, static (A a) => a.B.C);

                namespace MyNamespace
                    {
                        public class A
                        {
                            public B B { get; set; }
                        }

                        public class B
                        {
                            public C? C { get; set; }
                        }

                        public struct C
                        {

                        }
                    }
                """,
			},
			new object[]
			{
				"""
                // Reference Type
                #nullable disable
                using Microsoft.Maui.Controls;
                using MyNamespace;

                var label = new Label();
                label.SetBinding(Label.RotationProperty, static (A a) => a.B.C);

                namespace MyNamespace
                    {
                        public class A
                        {
                            public B B { get; set; }
                        }

                        public class B
                        {
                            public C C { get; set; }
                        }

                        public class C
                        {

                        }
                    }
                """,
			},
			new object[]
			{
				"""
                // Conditional access operator
                #nullable disable
                using Microsoft.Maui.Controls;
                using MyNamespace;

                var label = new Label();
                label.SetBinding(Label.RotationProperty, static (A a) => a?.B.C);

                namespace MyNamespace
                    {
                        public class A
                        {
                            public B B { get; set; }
                        }

                        public class B
                        {
                            public C C { get; set; }
                        }

                        public class C
                        {

                        }
                    }
                """,
			},
			new object[]
			{
				"""
                // Nullable value type on path
                #nullable disable
                using Microsoft.Maui.Controls;
                using MyNamespace;

                var label = new Label();
                label.SetBinding(Label.RotationProperty, static (A a) => a.B?.C);

                namespace MyNamespace
                    {
                        public class A
                        {
                            public B? B { get; set; }
                        }

                        public struct B
                        {
                            public C C { get; set; }
                        }

                        public class C
                        {

                        }
                    }
                """,
			},
		};

	[Theory]
	[MemberData(nameof(GenerateSimpleBindingWhenNullableDisabledAndPropertyNullableData))]
	public void GenerateSimpleBindingWhenNullableDisabledAndPropertyNullable(string source)
	{
		var result = SourceGenHelpers.Run(source);
		Assert.NotNull(result.Binding);
		var id = SourceGenHelpers.GetStableBindingId(result.Binding);
		AssertExtensions.AssertNoDiagnostics(result);
		AssertExtensions.CodeIsEqual(
			$$"""
            //------------------------------------------------------------------------------
            // <auto-generated>
            //     This code was generated by a .NET MAUI source generator.
            //
            //     Changes to this file may cause incorrect behavior and will be lost if
            //     the code is regenerated.
            // </auto-generated>
            //------------------------------------------------------------------------------
            #nullable enable

            namespace System.Runtime.CompilerServices
            {
                using System;
                using System.Diagnostics;

                {{BindingCodeWriter.GeneratedCodeAttribute}}
                [Conditional("DEBUG")]
                [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
                file sealed class InterceptsLocationAttribute : Attribute
                {
                    public InterceptsLocationAttribute(int version, string data)
                    {
                        _ = version;
                        _ = data;
                    }
                }
            }

            namespace Microsoft.Maui.Controls.Generated
            {
                internal static partial class GeneratedBindingInterceptors
                {
            
                    {{BindingCodeWriter.GeneratedCodeAttribute}}
                    [global::System.Runtime.CompilerServices.InterceptsLocationAttribute({{result.Binding.InterceptableLocation!.Version}}, @"{{result.Binding.InterceptableLocation!.Data}}")]
                    public static void SetBinding{{id}}(
                        this global::Microsoft.Maui.Controls.BindableObject bindableObject,
                        global::Microsoft.Maui.Controls.BindableProperty bindableProperty,
                        global::System.Func<global::MyNamespace.A?, global::MyNamespace.C?> getter,
                        global::Microsoft.Maui.Controls.BindingMode mode = global::Microsoft.Maui.Controls.BindingMode.Default,
                        global::Microsoft.Maui.Controls.IValueConverter? converter = null,
                        object? converterParameter = null,
                        string? stringFormat = null,
                        object? source = null,
                        object? fallbackValue = null,
                        object? targetNullValue = null)
                    {
                        global::System.Action<global::MyNamespace.A?, global::MyNamespace.C?>? setter = null;
                        if (ShouldUseSetter(mode, bindableProperty))
                        {
                            setter = static (source, value) =>
                            {
                                if (source is {} p0
                                    && p0.B is {} p1)
                                {
                                    p1.C = value;
                                }
                            };
                        }

                        var binding = new global::Microsoft.Maui.Controls.Internals.TypedBinding<global::MyNamespace.A?, global::MyNamespace.C?>(
                            {{(source.Contains("a?.B.C", StringComparison.Ordinal)
								? AssertExtensions.SingleReadGetter("if (source! is not { } receiver0) return (default!, true);\nif (receiver0.B is not { } receiver1) return (default!, false);", "receiver1.C")
								: source.Contains("a.B?.C", StringComparison.Ordinal)
									? "getter: source => (getter(source), true),"
									: AssertExtensions.SingleReadGetter("if (source!.B is not { } receiver0) return (default!, false);", "receiver0.C"))}}
                            setter,
                            listenerCount: 2,
                            subscriber: static (global::MyNamespace.A? source, ref global::Microsoft.Maui.Controls.Internals.TypedBindingListeners listeners) =>
                            {
                                if (source is null) return;
                                listeners.Listen(source, "B");
                                if (source?.B is not { } part1) return;
                                listeners.Listen(part1, "C");
                            })

                            {

                            	Mode = mode,

                            	Converter = converter,

                            	ConverterParameter = converterParameter,

                            	StringFormat = stringFormat,

                            	Source = source,

                            	FallbackValue = fallbackValue,

                            	TargetNullValue = targetNullValue,

                            };
                        bindableObject.SetBinding(bindableProperty, binding);
                    }
                }
            }
            """,
							SourceGenHelpers.GetGeneratedBindingSource(result));
	}

	[Fact]
	public void GenerateSimpleBindingWhenNullableDisabledAndNonNullableValueTypeInPath()
	{
		var source = """
        #nullable disable
        using Microsoft.Maui.Controls;
        using MyNamespace;


        var label = new Label();
        label.SetBinding(Label.RotationProperty, static (A a) => a.B.C.D);

        namespace MyNamespace
            {
                public class A
                {
                    public B B;
                }

                public struct B
                {
                    public C C;

                    public B()
                    {
                        C = null!;
                    }
                }

                public class C
                {
                    public D D { get; set;}
                }

                public class D {

                }
            }
        """;

		var result = SourceGenHelpers.Run(source);
		Assert.NotNull(result.Binding);
		var id = SourceGenHelpers.GetStableBindingId(result.Binding);
		AssertExtensions.AssertNoDiagnostics(result);
		AssertExtensions.CodeIsEqual(
			$$"""
            //------------------------------------------------------------------------------
            // <auto-generated>
            //     This code was generated by a .NET MAUI source generator.
            //
            //     Changes to this file may cause incorrect behavior and will be lost if
            //     the code is regenerated.
            // </auto-generated>
            //------------------------------------------------------------------------------
            #nullable enable

            namespace System.Runtime.CompilerServices
            {
                using System;
                using System.Diagnostics;

                {{BindingCodeWriter.GeneratedCodeAttribute}}
                [Conditional("DEBUG")]
                [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
                file sealed class InterceptsLocationAttribute : Attribute
                {
                    public InterceptsLocationAttribute(int version, string data)
                    {
                        _ = version;
                        _ = data;
                    }
                }
            }

            namespace Microsoft.Maui.Controls.Generated
            {
                internal static partial class GeneratedBindingInterceptors
                {
            
                    {{BindingCodeWriter.GeneratedCodeAttribute}}
                    [global::System.Runtime.CompilerServices.InterceptsLocationAttribute({{result.Binding.InterceptableLocation!.Version}}, @"{{result.Binding.InterceptableLocation!.Data}}")]
                    public static void SetBinding{{id}}(
                        this global::Microsoft.Maui.Controls.BindableObject bindableObject,
                        global::Microsoft.Maui.Controls.BindableProperty bindableProperty,
                        global::System.Func<global::MyNamespace.A?, global::MyNamespace.D?> getter,
                        global::Microsoft.Maui.Controls.BindingMode mode = global::Microsoft.Maui.Controls.BindingMode.Default,
                        global::Microsoft.Maui.Controls.IValueConverter? converter = null,
                        object? converterParameter = null,
                        string? stringFormat = null,
                        object? source = null,
                        object? fallbackValue = null,
                        object? targetNullValue = null)
                    {
                        global::System.Action<global::MyNamespace.A?, global::MyNamespace.D?>? setter = null;
                        if (ShouldUseSetter(mode, bindableProperty))
                        {
                            setter = static (source, value) =>
                            {
                                if (source is {} p0
                                    && p0.B.C is {} p1)
                                {
                                    p1.D = value;
                                }
                            };
                        }

                        var binding = new global::Microsoft.Maui.Controls.Internals.TypedBinding<global::MyNamespace.A?, global::MyNamespace.D?>(
                            getter: source => {
                                if (source!.B.C is not { } receiver0) return (default!, false);
                                return (receiver0.D, true);
                            },
                            setter,
                            listenerCount: 3,
                            subscriber: static (global::MyNamespace.A? source, ref global::Microsoft.Maui.Controls.Internals.TypedBindingListeners listeners) =>
                            {
                                if (source is null) return;
                                listeners.Listen(source, "B");
                                if (source?.B is not { } part1) return;
                                listeners.Listen(part1, "C");
                                if (source?.B.C is not { } part2) return;
                                listeners.Listen(part2, "D");
                            })

                            {

                            	Mode = mode,

                            	Converter = converter,

                            	ConverterParameter = converterParameter,

                            	StringFormat = stringFormat,

                            	Source = source,

                            	FallbackValue = fallbackValue,

                            	TargetNullValue = targetNullValue,

                            };
                        bindableObject.SetBinding(bindableProperty, binding);
                    }
                }
            }
            """,
							SourceGenHelpers.GetGeneratedBindingSource(result));
	}

	[Theory]
	[InlineData("(string)s.Any", "source.Any = value;", false, null)]
	[InlineData("s.Any as string", "source.Any = value;", true, "OneWayToSource")]
	[InlineData("(int)s.Any", "source.Any = value;", false, "TwoWay")]
	[InlineData("(string)s[0]", "source[0] = value;", false, "OneWayToSource")]
	[InlineData("(string)s.Values[0]", "source.Values[0] = value;", true, "TwoWay")]
	[InlineData("(string)s.Text", "source.Text = value;", true, "TwoWay")]
	[InlineData("(string)(object)s.Any", "source.Any = value;", false, "TwoWay")]
	[InlineData("(string)s.PrivateSetter", "SetUnsafeProperty_PrivateSetter(source, value);", false, "TwoWay")]
	[InlineData("(string)s.ReadOnly", null, false, "TwoWay")]
	[InlineData("(object)s.Text", null, true, "OneWayToSource")]
	[InlineData("(double)s.Number", null, true, "TwoWay")]
	public void GenerateBindingWithTerminalCast(string expression, string? assignment, bool useCreate, string? mode)
	{
		var getter = $"static (Model s) => {expression}";
		var modeArgument = mode is null ? "" : $", mode: BindingMode.{mode}";
		var invocation = useCreate
			? $"Binding.Create({getter}{modeArgument})"
			: $"new Entry().SetBinding(Entry.TextProperty, {getter}{modeArgument})";
		var result = SourceGenHelpers.Run($$"""
			using Microsoft.Maui.Controls;

			{{invocation}};

			public class Model
			{
				public object? Any { get; set; }
				public object?[] Values { get; } = new object?[1];
				public string Text { get; set; } = "";
				public int Number { get; set; }
				public object PrivateSetter { get; private set; } = "";
				public object ReadOnly => "";
				public object? this[int index]
				{
					get => Values[index];
					set => Values[index] = value;
				}
			}
			""");

		var generated = SourceGenHelpers.GetGeneratedBindingSource(result);
		if (assignment is null)
		{
			Assert.Contains("Cannot set value on the source object.", generated, StringComparison.Ordinal);
		}
		else
		{
			var setter = generated.Split("setter = static (source, value) =>")[1].Split("};")[0];
			Assert.Contains(assignment, setter, StringComparison.Ordinal);
			Assert.DoesNotContain(" is ", setter, StringComparison.Ordinal);
		}
		Assert.DoesNotContain(result.SourceCompilationDiagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
		Assert.Empty(result.SourceGeneratorDiagnostics);
		Assert.Equal(
			result.SourceCompilationDiagnostics.Select(diagnostic => diagnostic.ToString()),
			result.GeneratedCodeCompilationDiagnostics.Select(diagnostic => diagnostic.ToString()));
	}

	[Theory]
	[InlineData("enable", "s.Child?.Value as string", "if (source.Child is {} p0)", "SetUnsafeProperty_Value(p0, value);")]
	[InlineData("disable", "(string)s.Value", "if (source is {} p0)", "SetUnsafeProperty_Value(p0, value);")]
	[InlineData("enable", "(Model)s.Child.Child", null, "SetUnsafeProperty_Child(source.Child, value);")]
	[InlineData("enable", "(int?)s.Count", null, "SetUnsafeProperty_Count(source, value);")]
	[InlineData("enable", "(int)s.Count", null, "SetUnsafeProperty_Count(source, value);")]
	public void GenerateTerminalCastWithPrivateSetter(string nullableContext, string expression, string? guard, string assignment)
	{
		var result = SourceGenHelpers.Run($$"""
			#nullable {{nullableContext}}
			using Microsoft.Maui.Controls;

			Binding.Create(static (Model s) => {{expression}}, mode: BindingMode.TwoWay);

			public class Model
			{
				public Model Child { get; private set; } = null!;
				public object Value { get; private set; } = "";
				public int? Count { get; private set; } = 1;
			}
			""");

		var generated = SourceGenHelpers.GetGeneratedBindingSource(result);
		Assert.Contains(assignment, generated, StringComparison.Ordinal);
		if (guard is not null)
			Assert.Contains(guard, generated, StringComparison.Ordinal);
		if (expression.EndsWith(".Count", StringComparison.Ordinal))
			Assert.Contains("SetUnsafeProperty_Count(global::Model source, int? value);", generated, StringComparison.Ordinal);
		AssertBindingCompiles(result);
	}

	[Theory]
	[InlineData("(string)s[0]", null)]
	[InlineData("(string)s[Slot.Current]", "source[(global::Slot)(0)] = value;")]
	[InlineData("(string)s.Overloads[Slot.Current]", "source.Overloads[(global::Slot)(0)] = value;")]
	[InlineData("(string)s.Overloads[(Slot)(-1)]", "source.Overloads[(global::Slot)(-1)] = value;")]
	[InlineData("(int)s.ReadonlyState.Nested.Value", null)]
	[InlineData("(int)s.MutableState.Nested.Value", "source.MutableState.Nested.Value = value;")]
	[InlineData("(string)s.ReadonlyState.Referenced.Value", "source.ReadonlyState.Referenced.Value = value;")]
	public void GenerateTerminalCastWithIndexerOrStructReceiver(string expression, string? assignment)
	{
		var result = SourceGenHelpers.Run($$"""
			using Microsoft.Maui.Controls;

			Binding.Create(static (Model s) => {{expression}}, mode: BindingMode.OneWay);

			public enum Slot { Current = 0 }

			public class Model
			{
				public readonly State ReadonlyState;
				public State MutableState;
				public WritableIndexers Overloads { get; } = new();
				public object this[int index] { get => ""; private set { } }
				public object this[Slot slot] { get => ""; set { } }
			}

			public class WritableIndexers
			{
				public object this[int index] { get => ""; set { } }
				public object this[Slot slot] { get => ""; set { } }
			}

			public struct State
			{
				public NestedState Nested;
				public ReferencedState Referenced;
			}

			public struct NestedState
			{
				public object Value { get; set; }
			}

			public class ReferencedState
			{
				public object Value { get; set; } = "";
			}
			""");

		Assert.Contains(assignment ?? "Cannot set value on the source object.", SourceGenHelpers.GetGeneratedBindingSource(result), StringComparison.Ordinal);
		AssertBindingCompiles(result);
	}

	[Theory]
	[InlineData("(string)m[Key.Current]")]
	[InlineData("m.Labels[Key.Current]")]
	[InlineData("m.Items[Key.Current].Name")]
	public void GenerateBindingWithPrivateEnumIndex(string expression)
	{
		var result = SourceGenHelpers.Run($$"""
			using Microsoft.Maui.Controls;
			using System.Collections.Generic;

			PageBindings.Create();

			public static class PageBindings
			{
				private enum Key { Current = 1 }

				public static BindingBase Create() =>
					Binding.Create(static (Model m) => {{expression}}, mode: BindingMode.OneWay);
			}

			public class Model
			{
				public Dictionary<object, string> Labels { get; } = new();
				public Dictionary<object, Item> Items { get; } = new();
				public object this[object index] { get => ""; set { } }
			}

			public class Item
			{
				public string Name { get; set; } = "";
			}
			""");

		AssertBindingCompiles(result);
		var generated = SourceGenHelpers.GetGeneratedBindingSource(result);
		Assert.Contains("Cannot set value on the source object.", generated, StringComparison.Ordinal);
		Assert.DoesNotContain("source.Items[1]", generated, StringComparison.Ordinal);
	}

	private static void AssertBindingCompiles(CodeGeneratorResult result)
	{
		Assert.DoesNotContain(result.SourceCompilationDiagnostics, diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
		Assert.Empty(result.SourceGeneratorDiagnostics);
		Assert.Equal(
			result.SourceCompilationDiagnostics.Select(diagnostic => diagnostic.ToString()),
			result.GeneratedCodeCompilationDiagnostics.Select(diagnostic => diagnostic.ToString()));
	}

	[Theory]
	[InlineData("State? State { get; set; }", "s.State?.Value as string", "p0.Value = value;", true)]
	[InlineData("State? State;", "s.State?.Value as string", "p0.Value = value;", true)]
	[InlineData("State? State { get; set; }", "s.State?.Nested.Value as string", "p0.Nested.Value = value;", true)]
	[InlineData("State? State { get; }", "s.State?.Child.Value as string", "p0.Child.Value = value;", false)]
	public void GenerateTerminalCastWithNullableStructReceiver(string member, string expression, string assignment, bool copyBack)
	{
		var result = SourceGenHelpers.Run($$"""
			using Microsoft.Maui.Controls;

			Binding.Create(static (Model s) => {{expression}}, mode: BindingMode.TwoWay);

			public class Model
			{
				public {{member}}
			}

			public struct State
			{
				public object? Value { get; set; }
				public NestedState Nested;
				public Child Child { get; set; }
			}

			public struct NestedState
			{
				public object? Value { get; set; }
			}

			public class Child
			{
				public object? Value { get; set; }
			}
			""");

		AssertBindingCompiles(result);
		var generated = SourceGenHelpers.GetGeneratedBindingSource(result);
		Assert.Contains("if (source.State is {} p0)", generated, StringComparison.Ordinal);
		Assert.Contains(assignment, generated, StringComparison.Ordinal);
		if (copyBack)
			Assert.True(generated.IndexOf("source.State = p0;", StringComparison.Ordinal) > generated.IndexOf(assignment, StringComparison.Ordinal));
		else
			Assert.DoesNotContain("source.State = p0;", generated, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("static (MySourceClass s) => (((s.A as X)?.B as Y)?.C as Z)?.D")]
	[InlineData("static (MySourceClass s) => ((Z?)((Y?)((X?)s.A)?.B)?.C)?.D")]
	public void GenerateBindingWithNullableReferenceTypesCasts(string bindingLambda)
	{
		var source = $$"""
            using Microsoft.Maui.Controls;
            using MyNamespace;
            var label = new Label();
            label.SetBinding(Label.TextProperty, {{bindingLambda}});

            namespace MyNamespace
            {
                public class MySourceClass
                {
                    public object? A { get; set; }
                }

                public class X
                {
                    public object? B { get; set; }
                }

                public class Y
                {
                    public object C { get; set; } = null!;
                }

                public class Z
                {
                    public MyPropertyClass D { get; set; } = null!;
                }

                public class MyPropertyClass
                {
                }
            }
            """;

		var result = SourceGenHelpers.Run(source);
		Assert.NotNull(result.Binding);
		var id = SourceGenHelpers.GetStableBindingId(result.Binding);

		AssertExtensions.AssertNoDiagnostics(result);
		AssertExtensions.CodeIsEqual(
			$$"""
            //------------------------------------------------------------------------------
            // <auto-generated>
            //     This code was generated by a .NET MAUI source generator.
            //
            //     Changes to this file may cause incorrect behavior and will be lost if
            //     the code is regenerated.
            // </auto-generated>
            //------------------------------------------------------------------------------
            #nullable enable

            namespace System.Runtime.CompilerServices
            {
                using System;
                using System.Diagnostics;

                {{BindingCodeWriter.GeneratedCodeAttribute}}
                [Conditional("DEBUG")]
                [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
                file sealed class InterceptsLocationAttribute : Attribute
                {
                    public InterceptsLocationAttribute(int version, string data)
                    {
                        _ = version;
                        _ = data;
                    }
                }
            }

            namespace Microsoft.Maui.Controls.Generated
            {
                internal static partial class GeneratedBindingInterceptors
                {

                    {{BindingCodeWriter.GeneratedCodeAttribute}}
                    [global::System.Runtime.CompilerServices.InterceptsLocationAttribute({{result.Binding.InterceptableLocation!.Version}}, @"{{result.Binding.InterceptableLocation!.Data}}")]
                    public static void SetBinding{{id}}(
                        this global::Microsoft.Maui.Controls.BindableObject bindableObject,
                        global::Microsoft.Maui.Controls.BindableProperty bindableProperty,
                        global::System.Func<global::MyNamespace.MySourceClass, global::MyNamespace.MyPropertyClass?> getter,
                        global::Microsoft.Maui.Controls.BindingMode mode = global::Microsoft.Maui.Controls.BindingMode.Default,
                        global::Microsoft.Maui.Controls.IValueConverter? converter = null,
                        object? converterParameter = null,
                        string? stringFormat = null,
                        object? source = null,
                        object? fallbackValue = null,
                        object? targetNullValue = null)
                    {
                        global::System.Action<global::MyNamespace.MySourceClass, global::MyNamespace.MyPropertyClass?>? setter = null;
                        if (ShouldUseSetter(mode, bindableProperty))
                        {
                            setter = static (source, value) =>
                            {
                                if (value is null)
                                {
                                    return;
                                }
                                if (source.A is global::MyNamespace.X p0
                                    && p0.B is global::MyNamespace.Y p1
                                    && p1.C is global::MyNamespace.Z p2)
                                {
                                    p2.D = value;
                                }
                            };
                        }

                        var binding = new global::Microsoft.Maui.Controls.Internals.TypedBinding<global::MyNamespace.MySourceClass, global::MyNamespace.MyPropertyClass?>(
                            {{AssertExtensions.GuardedGetter("getter(source)", "source.A is {} p0 && ((p0 as global::MyNamespace.X) is not {} p1 || p1.B is {} p2 && ((p2 as global::MyNamespace.Y) is not {} p3 || p3.C is {} p4))")}}
                            setter,
                            listenerCount: 4,
                            subscriber: static (global::MyNamespace.MySourceClass source, ref global::Microsoft.Maui.Controls.Internals.TypedBindingListeners listeners) =>
                            {
                                if (source is null) return;
                                listeners.Listen(source, "A");
                                if ((source.A as global::MyNamespace.X) is not { } part1) return;
                                listeners.Listen(part1, "B");
                                if (((source.A as global::MyNamespace.X)?.B as global::MyNamespace.Y) is not { } part2) return;
                                listeners.Listen(part2, "C");
                                if ((((source.A as global::MyNamespace.X)?.B as global::MyNamespace.Y)?.C as global::MyNamespace.Z) is not { } part3) return;
                                listeners.Listen(part3, "D");
                            })

                            {

                            	Mode = mode,

                            	Converter = converter,

                            	ConverterParameter = converterParameter,

                            	StringFormat = stringFormat,

                            	Source = source,

                            	FallbackValue = fallbackValue,

                            	TargetNullValue = targetNullValue,

                            };

                        bindableObject.SetBinding(bindableProperty, binding);
                    }
                }
            }
            """,
			SourceGenHelpers.GetGeneratedBindingSource(result));
	}

	[Fact]
	public void GenerateBindingWithNonNullableReferenceTypesCasts()
	{
		var source = $$"""
            using Microsoft.Maui.Controls;
            using MyNamespace;
            var label = new Label();
            label.SetBinding(Label.TextProperty, static (MySourceClass s) => ((Z)((Y)((X)s.A).B).C).D);

            namespace MyNamespace
            {
                public class MySourceClass
                {
                    public object A { get; set; } = null!;
                }

                public class X
                {
                    public object B { get; set; } = null!;
                }

                public class Y
                {
                    public object C { get; set; } = null!;
                }

                public class Z
                {
                    public MyPropertyClass D { get; set; } = null!;
                }

                public class MyPropertyClass
                {
                }
            }
            """;

		var result = SourceGenHelpers.Run(source);
		Assert.NotNull(result.Binding);
		var id = SourceGenHelpers.GetStableBindingId(result.Binding);

		AssertExtensions.AssertNoDiagnostics(result);
		AssertExtensions.CodeIsEqual(
			$$"""
            //------------------------------------------------------------------------------
            // <auto-generated>
            //     This code was generated by a .NET MAUI source generator.
            //
            //     Changes to this file may cause incorrect behavior and will be lost if
            //     the code is regenerated.
            // </auto-generated>
            //------------------------------------------------------------------------------
            #nullable enable

            namespace System.Runtime.CompilerServices
            {
                using System;
                using System.Diagnostics;

                {{BindingCodeWriter.GeneratedCodeAttribute}}
                [Conditional("DEBUG")]
                [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
                file sealed class InterceptsLocationAttribute : Attribute
                {
                    public InterceptsLocationAttribute(int version, string data)
                    {
                        _ = version;
                        _ = data;
                    }
                }
            }

            namespace Microsoft.Maui.Controls.Generated
            {
                internal static partial class GeneratedBindingInterceptors
                {

                    {{BindingCodeWriter.GeneratedCodeAttribute}}
                    [global::System.Runtime.CompilerServices.InterceptsLocationAttribute({{result.Binding.InterceptableLocation!.Version}}, @"{{result.Binding.InterceptableLocation!.Data}}")]
                    public static void SetBinding{{id}}(
                        this global::Microsoft.Maui.Controls.BindableObject bindableObject,
                        global::Microsoft.Maui.Controls.BindableProperty bindableProperty,
                        global::System.Func<global::MyNamespace.MySourceClass, global::MyNamespace.MyPropertyClass> getter,
                        global::Microsoft.Maui.Controls.BindingMode mode = global::Microsoft.Maui.Controls.BindingMode.Default,
                        global::Microsoft.Maui.Controls.IValueConverter? converter = null,
                        object? converterParameter = null,
                        string? stringFormat = null,
                        object? source = null,
                        object? fallbackValue = null,
                        object? targetNullValue = null)
                    {
                        global::System.Action<global::MyNamespace.MySourceClass, global::MyNamespace.MyPropertyClass>? setter = null;
                        if (ShouldUseSetter(mode, bindableProperty))
                        {
                            setter = static (source, value) =>
                            {
                                if (source.A is global::MyNamespace.X p0
                                    && p0.B is global::MyNamespace.Y p1
                                    && p1.C is global::MyNamespace.Z p2)
                                {
                                    p2.D = value;
                                }
                            };
                        }

                        var binding = new global::Microsoft.Maui.Controls.Internals.TypedBinding<global::MyNamespace.MySourceClass, global::MyNamespace.MyPropertyClass>(
                            getter: source => {
                                if (((global::MyNamespace.X)(source.A)) is not { } receiver0) return (default!, false);
                                if (((global::MyNamespace.Y)(receiver0.B)) is not { } receiver1) return (default!, false);
                                if (((global::MyNamespace.Z)(receiver1.C)) is not { } receiver2) return (default!, false);
                                return (receiver2.D, true);
                            },
                            setter,
                            listenerCount: 4,
                            subscriber: static (global::MyNamespace.MySourceClass source, ref global::Microsoft.Maui.Controls.Internals.TypedBindingListeners listeners) =>
                            {
                                if (source is null) return;
                                listeners.Listen(source, "A");
                                if ((source.A as global::MyNamespace.X) is not { } part1) return;
                                listeners.Listen(part1, "B");
                                if (((source.A as global::MyNamespace.X)?.B as global::MyNamespace.Y) is not { } part2) return;
                                listeners.Listen(part2, "C");
                                if ((((source.A as global::MyNamespace.X)?.B as global::MyNamespace.Y)?.C as global::MyNamespace.Z) is not { } part3) return;
                                listeners.Listen(part3, "D");
                            })

                            {

                            	Mode = mode,

                            	Converter = converter,

                            	ConverterParameter = converterParameter,

                            	StringFormat = stringFormat,

                            	Source = source,

                            	FallbackValue = fallbackValue,

                            	TargetNullValue = targetNullValue,

                            };

                        bindableObject.SetBinding(bindableProperty, binding);
                    }
                }
            }
            """,
			SourceGenHelpers.GetGeneratedBindingSource(result));
	}

	[Fact]
	public void GenerateBindingWithForcedConditionalAccessAfterCast()
	{
		var source = $$"""
            using Microsoft.Maui.Controls;
            var label = new Label();
            label.SetBinding(Label.TextProperty, static (MyNamespace.A n) => ((MyNamespace.Wrapper)n.X).Wrapped.Y.Value.Length);

            namespace MyNamespace
            {
                public struct A
                {
                    public object X;
                    public B Y;
                }

                public struct B
                {
                    public string Value;
                }

                public class Wrapper
                {
                    public A Wrapped;
                }
            }
            """;

		var result = SourceGenHelpers.Run(source);
		Assert.NotNull(result.Binding);
		var id = SourceGenHelpers.GetStableBindingId(result.Binding);

		AssertExtensions.AssertNoDiagnostics(result);
		AssertExtensions.CodeIsEqual(
			$$"""
            //------------------------------------------------------------------------------
            // <auto-generated>
            //     This code was generated by a .NET MAUI source generator.
            //
            //     Changes to this file may cause incorrect behavior and will be lost if
            //     the code is regenerated.
            // </auto-generated>
            //------------------------------------------------------------------------------
            #nullable enable

            namespace System.Runtime.CompilerServices
            {
                using System;
                using System.Diagnostics;

                {{BindingCodeWriter.GeneratedCodeAttribute}}
                [Conditional("DEBUG")]
                [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
                file sealed class InterceptsLocationAttribute : Attribute
                {
                    public InterceptsLocationAttribute(int version, string data)
                    {
                        _ = version;
                        _ = data;
                    }
                }
            }

            namespace Microsoft.Maui.Controls.Generated
            {
                internal static partial class GeneratedBindingInterceptors
                {
                    {{BindingCodeWriter.GeneratedCodeAttribute}}
                    [global::System.Runtime.CompilerServices.InterceptsLocationAttribute({{result.Binding.InterceptableLocation!.Version}}, @"{{result.Binding.InterceptableLocation!.Data}}")]
                    public static void SetBinding{{id}}(
                        this global::Microsoft.Maui.Controls.BindableObject bindableObject,
                        global::Microsoft.Maui.Controls.BindableProperty bindableProperty,
                        global::System.Func<global::MyNamespace.A, int> getter,
                        global::Microsoft.Maui.Controls.BindingMode mode = global::Microsoft.Maui.Controls.BindingMode.Default,
                        global::Microsoft.Maui.Controls.IValueConverter? converter = null,
                        object? converterParameter = null,
                        string? stringFormat = null,
                        object? source = null,
                        object? fallbackValue = null,
                        object? targetNullValue = null)
                    {
                        if (global::Microsoft.Maui.Controls.Internals.TypedBindingBase.CanUseGeneratedConversion(bindableProperty) && !ShouldUseSetter(mode, bindableProperty))
                        {
                            var targetTypedBinding = new global::Microsoft.Maui.Controls.Internals.TypedBinding<global::MyNamespace.A, string?>(
                                {{AssertExtensions.GuardedGetter("getter(source).ToString()", "source.X is {} p0 && (p0 as global::MyNamespace.Wrapper) is {} p1 && p1.Wrapped.Y.Value is {} p2")}}
                                setter: null,
                                listenerCount: 5,
                                subscriber: static (global::MyNamespace.A source, ref global::Microsoft.Maui.Controls.Internals.TypedBindingListeners listeners) =>
                                {
                                    listeners.Listen(source, "X");
                                    if ((source.X as global::MyNamespace.Wrapper) is not { } part1) return;
                                    listeners.Listen(part1, "Wrapped");
                                    if ((source.X as global::MyNamespace.Wrapper)?.Wrapped is not { } part2) return;
                                    listeners.Listen(part2, "Y");
                                    if ((source.X as global::MyNamespace.Wrapper)?.Wrapped.Y is not { } part3) return;
                                    listeners.Listen(part3, "Value");
                                    if ((source.X as global::MyNamespace.Wrapper)?.Wrapped.Y.Value is null) return;
                                })
                            {
                                Mode = mode,
                                Source = source,
                            };

                            bindableObject.SetBinding(bindableProperty, targetTypedBinding);
                            return;
                        }
                        global::System.Action<global::MyNamespace.A, int>? setter = null;
                        if (ShouldUseSetter(mode, bindableProperty))
                        {
                            setter = global::Microsoft.Maui.Controls.Internals.TypedBinding<global::MyNamespace.A, int>.ReadOnlySetter;
                        }

                        var binding = new global::Microsoft.Maui.Controls.Internals.TypedBinding<global::MyNamespace.A, int>(
                            {{AssertExtensions.GuardedGetter("getter(source)", "source.X is {} p0 && (p0 as global::MyNamespace.Wrapper) is {} p1 && p1.Wrapped.Y.Value is {} p2")}}
                            setter,
                            listenerCount: 5,
                            subscriber: static (global::MyNamespace.A source, ref global::Microsoft.Maui.Controls.Internals.TypedBindingListeners listeners) =>
                            {
                                listeners.Listen(source, "X");
                                if ((source.X as global::MyNamespace.Wrapper) is not { } part1) return;
                                listeners.Listen(part1, "Wrapped");
                                if ((source.X as global::MyNamespace.Wrapper)?.Wrapped is not { } part2) return;
                                listeners.Listen(part2, "Y");
                                if ((source.X as global::MyNamespace.Wrapper)?.Wrapped.Y is not { } part3) return;
                                listeners.Listen(part3, "Value");
                                if ((source.X as global::MyNamespace.Wrapper)?.Wrapped.Y.Value is null) return;
                            })

                            {

                            	Mode = mode,

                            	Converter = converter,

                            	ConverterParameter = converterParameter,

                            	StringFormat = stringFormat,

                            	Source = source,

                            	FallbackValue = fallbackValue,

                            	TargetNullValue = targetNullValue,

                            };

                        bindableObject.SetBinding(bindableProperty, binding);
                    }
                }
            }
            """,
			SourceGenHelpers.GetGeneratedBindingSource(result));
	}

	[Fact]
	public void GenerateBindingWithIndexers()
	{
		var source = """
            using Microsoft.Maui.Controls;
            using System.Runtime.CompilerServices;
            using MyNamespace;

            var label = new Label();
            label.SetBinding(Label.TextProperty, static (MySourceClass s) => (s[12]?["Abc"][0]));

            namespace MyNamespace
            {
                public class MySourceClass
                {
                    public B this[int index] => new B();
                }

                public class B
                {
                    [IndexerName("Indexer")]
                    public MyPropertyClass[] this[string index] => [];
                }

                public class MyPropertyClass
                {

                }

            }
            """;

		var result = SourceGenHelpers.Run(source);
		Assert.NotNull(result.Binding);
		var id = SourceGenHelpers.GetStableBindingId(result.Binding);

		AssertExtensions.AssertNoDiagnostics(result);
		AssertExtensions.CodeIsEqual(
			$$"""
            //------------------------------------------------------------------------------
            // <auto-generated>
            //     This code was generated by a .NET MAUI source generator.
            //
            //     Changes to this file may cause incorrect behavior and will be lost if
            //     the code is regenerated.
            // </auto-generated>
            //------------------------------------------------------------------------------
            #nullable enable

            namespace System.Runtime.CompilerServices
            {
                using System;
                using System.Diagnostics;

                {{BindingCodeWriter.GeneratedCodeAttribute}}
                [Conditional("DEBUG")]
                [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
                file sealed class InterceptsLocationAttribute : Attribute
                {
                    public InterceptsLocationAttribute(int version, string data)
                    {
                        _ = version;
                        _ = data;
                    }
                }
            }

            namespace Microsoft.Maui.Controls.Generated
            {
                internal static partial class GeneratedBindingInterceptors
                {

                    {{BindingCodeWriter.GeneratedCodeAttribute}}
                    [global::System.Runtime.CompilerServices.InterceptsLocationAttribute({{result.Binding.InterceptableLocation!.Version}}, @"{{result.Binding.InterceptableLocation!.Data}}")]
                    public static void SetBinding{{id}}(
                        this global::Microsoft.Maui.Controls.BindableObject bindableObject,
                        global::Microsoft.Maui.Controls.BindableProperty bindableProperty,
                        global::System.Func<global::MyNamespace.MySourceClass, global::MyNamespace.MyPropertyClass?> getter,
                        global::Microsoft.Maui.Controls.BindingMode mode = global::Microsoft.Maui.Controls.BindingMode.Default,
                        global::Microsoft.Maui.Controls.IValueConverter? converter = null,
                        object? converterParameter = null,
                        string? stringFormat = null,
                        object? source = null,
                        object? fallbackValue = null,
                        object? targetNullValue = null)
                    {
                        global::System.Action<global::MyNamespace.MySourceClass, global::MyNamespace.MyPropertyClass?>? setter = null;
                        if (ShouldUseSetter(mode, bindableProperty))
                        {
                            setter = static (source, value) => 
                            {
                                if (value is null)
                                {
                                    return;
                                }

                                if (source[12] is {} p0
                                    && p0["Abc"] is {} p1)
                                {
                                    p1[0] = value;
                                }
                            };
                        }

                        var binding = new global::Microsoft.Maui.Controls.Internals.TypedBinding<global::MyNamespace.MySourceClass, global::MyNamespace.MyPropertyClass?>(
                            {{AssertExtensions.GuardedGetter("getter(source)", """(source[12] is not {} p0 || p0["Abc"] is {} p1)""")}}
                            setter,
                            listenerCount: 6,
                            subscriber: static (global::MyNamespace.MySourceClass source, ref global::Microsoft.Maui.Controls.Internals.TypedBindingListeners listeners) =>
                            {
                                if (source is null) return;
                                listeners.Listen(source, "Item");
                                listeners.Listen(source, "Item[12]");
                                if (source[12] is not { } part1) return;
                                listeners.Listen(part1, "Indexer");
                                if (source[12] is not { } part2) return;
                                listeners.Listen(part2, "Indexer[Abc]");
                                if (source[12]?["Abc"] is null) return;
                                if (source[12]?["Abc"] is null) return;
                            })

                            {

                            	Mode = mode,

                            	Converter = converter,

                            	ConverterParameter = converterParameter,

                            	StringFormat = stringFormat,

                            	Source = source,

                            	FallbackValue = fallbackValue,

                            	TargetNullValue = targetNullValue,

                            };

                        bindableObject.SetBinding(bindableProperty, binding);
                    }
                }
            }
            """,
			SourceGenHelpers.GetGeneratedBindingSource(result));
	}

	[Fact]
	public void GenerateBindingReferencingPrivateField()
	{
		var source = """

            using Microsoft.Maui.Controls;
            using MyNamespace;

            var mySourceClass = new MySourceClass();
            mySourceClass.SetBinding();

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

		var result = SourceGenHelpers.Run(source);
		Assert.NotNull(result.Binding);
		var id = SourceGenHelpers.GetStableBindingId(result.Binding);
		AssertExtensions.AssertNoDiagnostics(result);
		AssertExtensions.CodeIsEqual(
			$$"""
            //------------------------------------------------------------------------------
            // <auto-generated>
            //     This code was generated by a .NET MAUI source generator.
            //
            //     Changes to this file may cause incorrect behavior and will be lost if
            //     the code is regenerated.
            // </auto-generated>
            //------------------------------------------------------------------------------
            #nullable enable

            namespace System.Runtime.CompilerServices
            {
                using System;
                using System.Diagnostics;

                {{BindingCodeWriter.GeneratedCodeAttribute}}
                [Conditional("DEBUG")]
                [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
                file sealed class InterceptsLocationAttribute : Attribute
                {
                    public InterceptsLocationAttribute(int version, string data)
                    {
                        _ = version;
                        _ = data;
                    }
                }
            }

            namespace Microsoft.Maui.Controls.Generated
            {
                internal static partial class GeneratedBindingInterceptors
                {

                    {{BindingCodeWriter.GeneratedCodeAttribute}}
                    [global::System.Runtime.CompilerServices.InterceptsLocationAttribute({{result.Binding.InterceptableLocation!.Version}}, @"{{result.Binding.InterceptableLocation!.Data}}")]
                    public static void SetBinding{{id}}(
                        this global::Microsoft.Maui.Controls.BindableObject bindableObject,
                        global::Microsoft.Maui.Controls.BindableProperty bindableProperty,
                        global::System.Func<global::MyNamespace.MySourceClass, string> getter,
                        global::Microsoft.Maui.Controls.BindingMode mode = global::Microsoft.Maui.Controls.BindingMode.Default,
                        global::Microsoft.Maui.Controls.IValueConverter? converter = null,
                        object? converterParameter = null,
                        string? stringFormat = null,
                        object? source = null,
                        object? fallbackValue = null,
                        object? targetNullValue = null)
                    {
                        bindableObject.SetBinding(bindableProperty, new global::Microsoft.Maui.Controls.Internals.TwoWayBindingSlim<global::MyNamespace.MySourceClass, string>(
                            getter: getter,
                            setter: static (source, value) =>
                            {
                                if (GetUnsafeField__button(source) is {} p0)
                                {
                                    p0.Text = value;
                                }
                            },
                            listenerCount: 2,
                            subscriber: static (global::MyNamespace.MySourceClass source, ref global::Microsoft.Maui.Controls.Internals.TypedBindingListeners listeners) =>
                            {
                                if (source is null) return;
                                listeners.Listen(source, "_button");
                                if (GetUnsafeField__button(source) is not { } part1) return;
                                listeners.Listen(part1, "Text");
                            }));

                        [global::System.Runtime.CompilerServices.UnsafeAccessor(global::System.Runtime.CompilerServices.UnsafeAccessorKind.Field, Name = "_button")]
                        static extern ref global::Microsoft.Maui.Controls.Button GetUnsafeField__button(global::MyNamespace.MySourceClass source);
                    }

                }
            }
            """,
	SourceGenHelpers.GetGeneratedBindingSource(result));
	}

	[Fact]
	public void GenerateBindingReferencingPrivateProperty()
	{
		var source = """

            using Microsoft.Maui.Controls;
            using MyNamespace;

            var mySourceClass = new MySourceClass();
            mySourceClass.SetBinding();

            namespace MyNamespace
            {
                public class MySourceClass
                {
                    private Button Button {get; set;} = new Button();

                    public void SetBinding()
                    {
                        var entry = new Entry();
                        entry.SetBinding(Entry.TextProperty, static (MySourceClass sc) => sc.Button.Text);
                    }
                }
            }
        """;

		var result = SourceGenHelpers.Run(source);
		Assert.NotNull(result.Binding);
		var id = SourceGenHelpers.GetStableBindingId(result.Binding);
		AssertExtensions.AssertNoDiagnostics(result);
		AssertExtensions.CodeIsEqual(
			$$"""
            //------------------------------------------------------------------------------
            // <auto-generated>
            //     This code was generated by a .NET MAUI source generator.
            //
            //     Changes to this file may cause incorrect behavior and will be lost if
            //     the code is regenerated.
            // </auto-generated>
            //------------------------------------------------------------------------------
            #nullable enable

            namespace System.Runtime.CompilerServices
            {
                using System;
                using System.Diagnostics;

                {{BindingCodeWriter.GeneratedCodeAttribute}}
                [Conditional("DEBUG")]
                [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
                file sealed class InterceptsLocationAttribute : Attribute
                {
                    public InterceptsLocationAttribute(int version, string data)
                    {
                        _ = version;
                        _ = data;
                    }
                }
            }

            namespace Microsoft.Maui.Controls.Generated
            {
                internal static partial class GeneratedBindingInterceptors
                {

                    {{BindingCodeWriter.GeneratedCodeAttribute}}
                    [global::System.Runtime.CompilerServices.InterceptsLocationAttribute({{result.Binding.InterceptableLocation!.Version}}, @"{{result.Binding.InterceptableLocation!.Data}}")]
                    public static void SetBinding{{id}}(
                        this global::Microsoft.Maui.Controls.BindableObject bindableObject,
                        global::Microsoft.Maui.Controls.BindableProperty bindableProperty,
                        global::System.Func<global::MyNamespace.MySourceClass, string> getter,
                        global::Microsoft.Maui.Controls.BindingMode mode = global::Microsoft.Maui.Controls.BindingMode.Default,
                        global::Microsoft.Maui.Controls.IValueConverter? converter = null,
                        object? converterParameter = null,
                        string? stringFormat = null,
                        object? source = null,
                        object? fallbackValue = null,
                        object? targetNullValue = null)
                    {
                        bindableObject.SetBinding(bindableProperty, new global::Microsoft.Maui.Controls.Internals.TwoWayBindingSlim<global::MyNamespace.MySourceClass, string>(
                            getter: getter,
                            setter: static (source, value) =>
                            {
                                if (GetUnsafeProperty_Button(source) is {} p0)
                                {
                                    p0.Text = value;
                                }
                            },
                            listenerCount: 2,
                            subscriber: static (global::MyNamespace.MySourceClass source, ref global::Microsoft.Maui.Controls.Internals.TypedBindingListeners listeners) =>
                            {
                                if (source is null) return;
                                listeners.Listen(source, "Button");
                                if (GetUnsafeProperty_Button(source) is not { } part1) return;
                                listeners.Listen(part1, "Text");
                            }));

                        [global::System.Runtime.CompilerServices.UnsafeAccessor(global::System.Runtime.CompilerServices.UnsafeAccessorKind.Method, Name = "get_Button")]
                        static extern global::Microsoft.Maui.Controls.Button GetUnsafeProperty_Button(global::MyNamespace.MySourceClass source);
                    }
                }
            }
            """,
			SourceGenHelpers.GetGeneratedBindingSource(result));
	}

	[Fact]
	public void GenerateBindingWithPrivatePropertySetter()
	{
		var source = """

            using Microsoft.Maui.Controls;
            using MyNamespace;

            var mySourceClass = new MySourceClass();
            mySourceClass.SetBinding();

            namespace MyNamespace
            {
                public class MySourceClass
                {
                    private string Text {get; set;} = "Hello";

                    public void SetBinding()
                    {
                        var entry = new Entry();
                        entry.SetBinding(Entry.TextProperty, static (MySourceClass sc) => sc.Text);
                    }
                }
            }
        """;

		var result = SourceGenHelpers.Run(source);
		Assert.NotNull(result.Binding);
		var id = SourceGenHelpers.GetStableBindingId(result.Binding);
		AssertExtensions.AssertNoDiagnostics(result);
		AssertExtensions.CodeIsEqual(
			$$"""
            //------------------------------------------------------------------------------
            // <auto-generated>
            //     This code was generated by a .NET MAUI source generator.
            //
            //     Changes to this file may cause incorrect behavior and will be lost if
            //     the code is regenerated.
            // </auto-generated>
            //------------------------------------------------------------------------------
            #nullable enable

            namespace System.Runtime.CompilerServices
            {
                using System;
                using System.Diagnostics;

                {{BindingCodeWriter.GeneratedCodeAttribute}}
                [Conditional("DEBUG")]
                [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
                file sealed class InterceptsLocationAttribute : Attribute
                {
                    public InterceptsLocationAttribute(int version, string data)
                    {
                        _ = version;
                        _ = data;
                    }
                }
            }

            namespace Microsoft.Maui.Controls.Generated
            {
                internal static partial class GeneratedBindingInterceptors
                {

                    {{BindingCodeWriter.GeneratedCodeAttribute}}
                    [global::System.Runtime.CompilerServices.InterceptsLocationAttribute({{result.Binding.InterceptableLocation!.Version}}, @"{{result.Binding.InterceptableLocation!.Data}}")]
                    public static void SetBinding{{id}}(
                        this global::Microsoft.Maui.Controls.BindableObject bindableObject,
                        global::Microsoft.Maui.Controls.BindableProperty bindableProperty,
                        global::System.Func<global::MyNamespace.MySourceClass, string> getter,
                        global::Microsoft.Maui.Controls.BindingMode mode = global::Microsoft.Maui.Controls.BindingMode.Default,
                        global::Microsoft.Maui.Controls.IValueConverter? converter = null,
                        object? converterParameter = null,
                        string? stringFormat = null,
                        object? source = null,
                        object? fallbackValue = null,
                        object? targetNullValue = null)
                    {
                        bindableObject.SetBinding(bindableProperty, new global::Microsoft.Maui.Controls.Internals.TwoWayBindingSlim<global::MyNamespace.MySourceClass, string>(
                            getter: getter,
                            setter: static (source, value) =>
                            {
                                SetUnsafeProperty_Text(source, value);
                            },
                            listenerCount: 1,
                            subscriber: static (global::MyNamespace.MySourceClass source, ref global::Microsoft.Maui.Controls.Internals.TypedBindingListeners listeners) =>
                            {
                                if (source is null) return;
                                listeners.Listen(source, "Text");
                            }));

                        [global::System.Runtime.CompilerServices.UnsafeAccessor(global::System.Runtime.CompilerServices.UnsafeAccessorKind.Method, Name = "set_Text")]
                        static extern void SetUnsafeProperty_Text(global::MyNamespace.MySourceClass source, string value);
                    }
                }
            }
            """,
	SourceGenHelpers.GetGeneratedBindingSource(result));
	}

	[Fact]
	public void GenerateBindingWithPrivateReadonlyProperty()
	{
		var source = """

            using Microsoft.Maui.Controls;
            using MyNamespace;

            var mySourceClass = new MySourceClass();
            mySourceClass.SetBinding();

            namespace MyNamespace
            {
                public class MySourceClass
                {
                    private string Text {get;} = "Hello";

                    public void SetBinding()
                    {
                        var entry = new Entry();
                        entry.SetBinding(Entry.TextProperty, static (MySourceClass sc) => sc.Text.Length);
                    }
                }
            }
        """;

		var result = SourceGenHelpers.Run(source);
		Assert.NotNull(result.Binding);
		var id = SourceGenHelpers.GetStableBindingId(result.Binding);
		AssertExtensions.AssertNoDiagnostics(result);
		AssertExtensions.CodeIsEqual(
			$$"""
            //------------------------------------------------------------------------------
            // <auto-generated>
            //     This code was generated by a .NET MAUI source generator.
            //
            //     Changes to this file may cause incorrect behavior and will be lost if
            //     the code is regenerated.
            // </auto-generated>
            //------------------------------------------------------------------------------
            #nullable enable

            namespace System.Runtime.CompilerServices
            {
                using System;
                using System.Diagnostics;

                {{BindingCodeWriter.GeneratedCodeAttribute}}
                [Conditional("DEBUG")]
                [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
                file sealed class InterceptsLocationAttribute : Attribute
                {
                    public InterceptsLocationAttribute(int version, string data)
                    {
                        _ = version;
                        _ = data;
                    }
                }
            }

            namespace Microsoft.Maui.Controls.Generated
            {
                internal static partial class GeneratedBindingInterceptors
                {

                    {{BindingCodeWriter.GeneratedCodeAttribute}}
                    [global::System.Runtime.CompilerServices.InterceptsLocationAttribute({{result.Binding.InterceptableLocation!.Version}}, @"{{result.Binding.InterceptableLocation!.Data}}")]
                    public static void SetBinding{{id}}(
                        this global::Microsoft.Maui.Controls.BindableObject bindableObject,
                        global::Microsoft.Maui.Controls.BindableProperty bindableProperty,
                        global::System.Func<global::MyNamespace.MySourceClass, int> getter,
                        global::Microsoft.Maui.Controls.BindingMode mode = global::Microsoft.Maui.Controls.BindingMode.Default,
                        global::Microsoft.Maui.Controls.IValueConverter? converter = null,
                        object? converterParameter = null,
                        string? stringFormat = null,
                        object? source = null,
                        object? fallbackValue = null,
                        object? targetNullValue = null)
                    {
                        if (global::Microsoft.Maui.Controls.Internals.TypedBindingBase.CanUseGeneratedConversion(bindableProperty) && !ShouldUseSetter(mode, bindableProperty))
                        {
                            var targetTypedBinding = new global::Microsoft.Maui.Controls.Internals.TypedBinding<global::MyNamespace.MySourceClass, string?>(
                                getter: source => {
                                    if (GetUnsafeProperty_Text(source) is not { } receiver0) return (default!, false);
                                    int bindingValue = receiver0.Length;
                                    return (bindingValue.ToString(), true);
                                },
                                setter: null,
                                listenerCount: 2,
                                subscriber: static (global::MyNamespace.MySourceClass source, ref global::Microsoft.Maui.Controls.Internals.TypedBindingListeners listeners) =>
                                {
                                    if (source is null) return;
                                    listeners.Listen(source, "Text");
                                    if (GetUnsafeProperty_Text(source) is null) return;
                                })
                            {
                                Mode = mode,
                                Source = source,
                            };

                            bindableObject.SetBinding(bindableProperty, targetTypedBinding);
                            return;
                        }
                        global::System.Action<global::MyNamespace.MySourceClass, int>? setter = null;
                        if (ShouldUseSetter(mode, bindableProperty))
                        {
                            setter = global::Microsoft.Maui.Controls.Internals.TypedBinding<global::MyNamespace.MySourceClass, int>.ReadOnlySetter;
                        }

                        var binding = new global::Microsoft.Maui.Controls.Internals.TypedBinding<global::MyNamespace.MySourceClass, int>(
                            getter: source => {
                                if (GetUnsafeProperty_Text(source) is not { } receiver0) return (default!, false);
                                return (receiver0.Length, true);
                            },
                            setter,
                            listenerCount: 2,
                            subscriber: static (global::MyNamespace.MySourceClass source, ref global::Microsoft.Maui.Controls.Internals.TypedBindingListeners listeners) =>
                            {
                                if (source is null) return;
                                listeners.Listen(source, "Text");
                                if (GetUnsafeProperty_Text(source) is null) return;
                            })

                            {

                            	Mode = mode,

                            	Converter = converter,

                            	ConverterParameter = converterParameter,

                            	StringFormat = stringFormat,

                            	Source = source,

                            	FallbackValue = fallbackValue,

                            	TargetNullValue = targetNullValue,

                            };

                        bindableObject.SetBinding(bindableProperty, binding);

                        [global::System.Runtime.CompilerServices.UnsafeAccessor(global::System.Runtime.CompilerServices.UnsafeAccessorKind.Method, Name = "get_Text")]
                        static extern string GetUnsafeProperty_Text(global::MyNamespace.MySourceClass source);
                    }
                }
            }
            """,
	SourceGenHelpers.GetGeneratedBindingSource(result));
	}

	[Fact]
	public void GenerateSimpleBinding_WithInitSetter()
	{
		const string source =
		"""
		using Microsoft.Maui.Controls;
		using MyNamespace; 

		var label = new Label();
		label.SetBinding(Label.TextProperty, static (MyClass c) => c.Text);

		namespace MyNamespace
		{
		    public class MyClass
			{
				public required string Text { get; init; }
			}
		}
		""";

		var result = SourceGenHelpers.Run(source);
		var actual = SourceGenHelpers.GetGeneratedBindingSource(result);
		AssertExtensions.AssertNoDiagnostics(result);

		Assert.NotNull(result.Binding);
		var id = SourceGenHelpers.GetStableBindingId(result.Binding);

		AssertExtensions.CodeIsEqual(
			$$"""
            //------------------------------------------------------------------------------
            // <auto-generated>
            //     This code was generated by a .NET MAUI source generator.
            //
            //     Changes to this file may cause incorrect behavior and will be lost if
            //     the code is regenerated.
            // </auto-generated>
            //------------------------------------------------------------------------------
            #nullable enable

            namespace System.Runtime.CompilerServices
            {
                using System;
                using System.Diagnostics;

                {{BindingCodeWriter.GeneratedCodeAttribute}}
                [Conditional("DEBUG")]
                [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
                file sealed class InterceptsLocationAttribute : Attribute
                {
                    public InterceptsLocationAttribute(int version, string data)
                    {
                        _ = version;
                        _ = data;
                    }
                }
            }

            namespace Microsoft.Maui.Controls.Generated
            {
                internal static partial class GeneratedBindingInterceptors
                {

                    {{BindingCodeWriter.GeneratedCodeAttribute}}
                    [global::System.Runtime.CompilerServices.InterceptsLocationAttribute({{result.Binding.InterceptableLocation!.Version}}, @"{{result.Binding.InterceptableLocation!.Data}}")]
                    public static void SetBinding{{id}}(
                        this global::Microsoft.Maui.Controls.BindableObject bindableObject,
                        global::Microsoft.Maui.Controls.BindableProperty bindableProperty,
                        global::System.Func<global::MyNamespace.MyClass, string> getter,
                        global::Microsoft.Maui.Controls.BindingMode mode = global::Microsoft.Maui.Controls.BindingMode.Default,
                        global::Microsoft.Maui.Controls.IValueConverter? converter = null,
                        object? converterParameter = null,
                        string? stringFormat = null,
                        object? source = null,
                        object? fallbackValue = null,
                        object? targetNullValue = null)
                    {
                        bindableObject.SetBinding(bindableProperty, new global::Microsoft.Maui.Controls.Internals.OneWayBindingSlim<global::MyNamespace.MyClass, string>(
                            getter: getter,
                            listenerCount: 1,
                            subscriber: static (global::MyNamespace.MyClass source, ref global::Microsoft.Maui.Controls.Internals.TypedBindingListeners listeners) =>
                            {
                                if (source is null) return;
                                listeners.Listen(source, "Text");
                            }));
                    }
                }
            }
            """, actual);
	}

	[Fact]
	public void GenerateCreateBindingWithXamlGeneratedSource()
	{
		var source = """
			using Microsoft.Maui.Controls;
			using MyNamespace;

			var myPartialClass = new MyPartialClass();
			myPartialClass.CreateBinding();

			namespace MyNamespace
			{
				public partial class MyPartialClass
				{
					public void CreateBinding()
					{
						Binding.Create(static (Slider s) => s.Value, source: slider);
					}
				}
			}
		""";

		var result = SourceGenHelpers.Run(source, [new BindingSourceGenerator(), new IncrementalGeneratorSlider()]);
		Assert.NotNull(result.Binding);
		var id = SourceGenHelpers.GetStableBindingId(result.Binding);
		AssertExtensions.AssertNoDiagnostics(result.SourceGeneratorDiagnostics, "Source generator");
		AssertExtensions.AssertNoDiagnostics(result.GeneratedCodeCompilationDiagnostics, "Generated code compilation");

		AssertExtensions.CodeIsEqual(
			$$"""
			//------------------------------------------------------------------------------
			// <auto-generated>
			//     This code was generated by a .NET MAUI source generator.
			//
			//     Changes to this file may cause incorrect behavior and will be lost if
			//     the code is regenerated.
			// </auto-generated>
			//------------------------------------------------------------------------------
			#nullable enable

			namespace System.Runtime.CompilerServices
			{
				using System;
				using System.Diagnostics;


				{{BindingCodeWriter.GeneratedCodeAttribute}}
				[Conditional("DEBUG")]
				[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
				file sealed class InterceptsLocationAttribute : Attribute
				{
					public InterceptsLocationAttribute(int version, string data)
					{
						_ = version;
						_ = data;
					}
				}
			}

			namespace Microsoft.Maui.Controls.Generated
			{
				internal static partial class GeneratedBindingInterceptors
				{
					{{BindingCodeWriter.GeneratedCodeAttribute}}
					[global::System.Runtime.CompilerServices.InterceptsLocationAttribute({{result.Binding.InterceptableLocation!.Version}}, @"{{result.Binding.InterceptableLocation!.Data}}")]
					public static global::Microsoft.Maui.Controls.BindingBase Create{{id}}(
						global::System.Func<global::Microsoft.Maui.Controls.Slider, double> getter,
						global::Microsoft.Maui.Controls.BindingMode mode = global::Microsoft.Maui.Controls.BindingMode.Default,
						global::Microsoft.Maui.Controls.IValueConverter? converter = null,
						object? converterParameter = null,
						string? stringFormat = null,
						object? source = null,
						object? fallbackValue = null,
						object? targetNullValue = null)
					{
						global::System.Action<global::Microsoft.Maui.Controls.Slider, double>? setter = null;
						if (ShouldUseSetter(mode))
						{
							setter = static (source, value) =>
							{
								source.Value = value;
							};
						}

						var binding = new global::Microsoft.Maui.Controls.Internals.TypedBinding<global::Microsoft.Maui.Controls.Slider, double>(
							getter: source => (getter(source), true),
							setter,
							listenerCount: 1,
							subscriber: static (global::Microsoft.Maui.Controls.Slider source, ref global::Microsoft.Maui.Controls.Internals.TypedBindingListeners listeners) =>
							{
								if (source is null) return;
								listeners.Listen(source, "Value");
							})

							{

								Mode = mode,

								Converter = converter,

								ConverterParameter = converterParameter,

								StringFormat = stringFormat,

								Source = source,

								FallbackValue = fallbackValue,

								TargetNullValue = targetNullValue,

							};
						return binding;
					}
				}
			}
			""",
			SourceGenHelpers.GetGeneratedBindingSource(result));
	}

	[Theory]
	[InlineData("flag ? (static (s, value) => s.Value = value) : (static (s, value) => s.Value = -value)", true)]
	[InlineData("flag ? BindingMode.TwoWay : default", false)]
	[InlineData("flag switch { true => static (s, value) => s.Value = value, _ => static (s, value) => s.Value = -value }", true)]
	[InlineData("flag switch { true => BindingMode.TwoWay, _ => default }", false)]
	[InlineData("null!", true)]
	[InlineData("((null)!)", true)]
	[InlineData("default", false)]
	public void GenerateSetBindingWithPositionalArgumentOnXamlGeneratedReceiver(string argument, bool hasBindBack)
	{
		var source = $$"""
			using Microsoft.Maui.Controls;
			_ = new MyNamespace.MyPartialClass();
			namespace MyNamespace
			{
				public partial class MyPartialClass
				{
					public void CreateBinding(bool flag)
					{
						slider.SetBinding(Slider.ValueProperty, static (Slider s) => s.Value, {{argument}});
					}
				}
			}
			""";

		var result = SourceGenHelpers.Run(source, [new BindingSourceGenerator(), new IncrementalGeneratorSlider()]);
		AssertExtensions.AssertNoDiagnostics(result.SourceGeneratorDiagnostics, "Source generator");
		AssertExtensions.AssertNoDiagnostics(result.GeneratedCodeCompilationDiagnostics, "Generated code compilation");
		Assert.NotNull(result.Binding);
		Assert.Equal(hasBindBack, result.Binding.HasBindBack);
	}

	[Theory]
	[InlineData("static (Slider s, object value) => s.Value = (double)value")]
	[InlineData("setter: (static (Slider s, object value) => s.Value = (double)value)")]
	[InlineData("write")]
	[InlineData("setter: write")]
	public void GenerateSetBindingWithWiderBindBackOnXamlGeneratedReceiver(string setter)
	{
		var source = $$"""
			using Microsoft.Maui.Controls;
			_ = new MyNamespace.MyPartialClass();
			namespace MyNamespace
			{
				public partial class MyPartialClass
				{
					public void CreateBinding()
					{
						{{(setter is "write" or "setter: write" ? "System.Action<Slider, object> write = static (s, value) => s.Value = (double)value;" : "")}}
						slider.SetBinding(Slider.ValueProperty, static (Slider s) => s.Value, {{setter}});
					}
				}
			}
			""";

		var result = SourceGenHelpers.Run(source, [new BindingSourceGenerator(), new IncrementalGeneratorSlider()]);
		AssertExtensions.AssertNoDiagnostics(result.SourceGeneratorDiagnostics, "Source generator");
		AssertExtensions.AssertNoDiagnostics(result.GeneratedCodeCompilationDiagnostics, "Generated code compilation");
		Assert.NotNull(result.Binding);
		Assert.True(result.Binding.HasBindBack);
		Assert.Equal("object", result.Binding.PropertyType.GlobalName);
	}

	[Fact]
	public void GenerateSetBindingWithXamlGeneratedSource()
	{
		var source = """
			using Microsoft.Maui.Controls;
			using MyNamespace;

			var myPartialClass = new MyPartialClass();
			myPartialClass.CreateBinding();

			namespace MyNamespace
			{
				public partial class MyPartialClass
				{
					public Label label { get; set; } = new Label();
					public void CreateBinding()
					{
						label.SetBinding(Label.TextProperty, static (Slider s) => s.Value, source: slider);
					}
				}
			}
		""";

		var result = SourceGenHelpers.Run(source, [new BindingSourceGenerator(), new IncrementalGeneratorSlider()]);
		Assert.NotNull(result.Binding);
		var id = SourceGenHelpers.GetStableBindingId(result.Binding);
		AssertExtensions.AssertNoDiagnostics(result.SourceGeneratorDiagnostics, "Source generator");
		AssertExtensions.AssertNoDiagnostics(result.GeneratedCodeCompilationDiagnostics, "Generated code compilation");

		AssertExtensions.CodeIsEqual(
			$$"""
			//------------------------------------------------------------------------------
			// <auto-generated>
			//     This code was generated by a .NET MAUI source generator.
			//
			//     Changes to this file may cause incorrect behavior and will be lost if
			//     the code is regenerated.
			// </auto-generated>
			//------------------------------------------------------------------------------
			#nullable enable

			namespace System.Runtime.CompilerServices
			{
				using System;
				using System.Diagnostics;

				{{BindingCodeWriter.GeneratedCodeAttribute}}
				[Conditional("DEBUG")]
				[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
				file sealed class InterceptsLocationAttribute : Attribute
				{
					public InterceptsLocationAttribute(int version, string data)
					{
						_ = version;
						_ = data;
					}
				}
			}

			namespace Microsoft.Maui.Controls.Generated
			{
				internal static partial class GeneratedBindingInterceptors
				{
					
					{{BindingCodeWriter.GeneratedCodeAttribute}}
					[global::System.Runtime.CompilerServices.InterceptsLocationAttribute({{result.Binding.InterceptableLocation!.Version}}, @"{{result.Binding.InterceptableLocation!.Data}}")]
					public static void SetBinding{{id}}(
						this global::Microsoft.Maui.Controls.BindableObject bindableObject,
						global::Microsoft.Maui.Controls.BindableProperty bindableProperty,
						global::System.Func<global::Microsoft.Maui.Controls.Slider, double> getter,
						global::Microsoft.Maui.Controls.BindingMode mode = global::Microsoft.Maui.Controls.BindingMode.Default,
						global::Microsoft.Maui.Controls.IValueConverter? converter = null,
						object? converterParameter = null,
						string? stringFormat = null,
						object? source = null,
						object? fallbackValue = null,
						object? targetNullValue = null)
					{
						global::System.Action<global::Microsoft.Maui.Controls.Slider, double>? setter = null;
						if (ShouldUseSetter(mode, bindableProperty))
						{
							setter = static (source, value) =>
							{
								source.Value = value;
							};
						}

						var binding = new global::Microsoft.Maui.Controls.Internals.TypedBinding<global::Microsoft.Maui.Controls.Slider, double>(
							getter: source => (getter(source), true),
							setter,
							listenerCount: 1,
							subscriber: static (global::Microsoft.Maui.Controls.Slider source, ref global::Microsoft.Maui.Controls.Internals.TypedBindingListeners listeners) =>
							{
								if (source is null) return;
								listeners.Listen(source, "Value");
							})

							{

								Mode = mode,

								Converter = converter,

								ConverterParameter = converterParameter,

								StringFormat = stringFormat,

								Source = source,

								FallbackValue = fallbackValue,

								TargetNullValue = targetNullValue,

							};
						bindableObject.SetBinding(bindableProperty, binding);
					}
				}
			}
			""",
			SourceGenHelpers.GetGeneratedBindingSource(result));
	}

	[Theory]
	[InlineData("private", true)]
	[InlineData("protected", true)]
	[InlineData("internal", false)]
	[InlineData("private protected", true)]
	[InlineData("protected internal", false)]
	public void GenerateBindingWithPublicPropertyAndNonPublicSetter(string setterVisibility, bool shouldUseUnsafeAccessor)
	{
		var source = $$"""

            using Microsoft.Maui.Controls;
            using MyNamespace;

            var mySourceClass = new MySourceClass();
            mySourceClass.SetBinding();

            namespace MyNamespace
            {
                public class MySourceClass
                {
                    public string Text { get; {{setterVisibility}} set; } = "Hello";

                    public void SetBinding()
                    {
                        var entry = new Entry();
                        entry.SetBinding(Entry.TextProperty, static (MySourceClass sc) => sc.Text);
                    }
                }
            }
        """;

		var result = SourceGenHelpers.Run(source);
		AssertExtensions.AssertNoDiagnostics(result);

		var generatedCode = SourceGenHelpers.GetGeneratedBindingSource(result);

		if (shouldUseUnsafeAccessor)
		{
			// Verify that UnsafeAccessor is generated for the setter and is called correctly
			Assert.Contains("SetUnsafeProperty_Text(source, value);", generatedCode, StringComparison.Ordinal);
			Assert.Contains("[global::System.Runtime.CompilerServices.UnsafeAccessor(global::System.Runtime.CompilerServices.UnsafeAccessorKind.Method, Name = \"set_Text\")]", generatedCode, StringComparison.Ordinal);
		}
		else
		{
			// Setter should be accessible, so should NOT use UnsafeAccessor
			Assert.DoesNotContain("SetUnsafeProperty_Text", generatedCode, StringComparison.Ordinal);
			Assert.Contains("source.Text = value;", generatedCode, StringComparison.Ordinal);
		}
	}

	[Fact]
	public void GenerateBindingWithNullableObjectAndNullableReferenceTypeProperty_SetBinding()
	{
		var source = """
		using Microsoft.Maui.Controls;
		var label = new Label();
		label.SetBinding(Label.TextProperty, static (Foo f) => f.NullableObject?.StringProperty);

		class Foo
		{
			public Bar? NullableObject { get; set; }
		}

		class Bar
		{
			public string StringProperty { get; set; } = "";
		}
		""";

		var result = SourceGenHelpers.Run(source);
		Assert.NotNull(result.Binding);

		var id = SourceGenHelpers.GetStableBindingId(result.Binding);

		// The key assertion: no CS8603 errors should be present
		AssertExtensions.AssertNoDiagnostics(result);
		AssertExtensions.CodeIsEqual(
			$$"""
			//------------------------------------------------------------------------------
			// <auto-generated>
			//     This code was generated by a .NET MAUI source generator.
			//
			//     Changes to this file may cause incorrect behavior and will be lost if
			//     the code is regenerated.
			// </auto-generated>
			//------------------------------------------------------------------------------
			#nullable enable

			namespace System.Runtime.CompilerServices
			{
			    using System;
			    using System.Diagnostics;

			    {{BindingCodeWriter.GeneratedCodeAttribute}}
			    [Conditional("DEBUG")]
			    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
			    file sealed class InterceptsLocationAttribute : Attribute
			    {
			        public InterceptsLocationAttribute(int version, string data)
			        {
			            _ = version;
			            _ = data;
			        }
			    }
			}

			namespace Microsoft.Maui.Controls.Generated
			{
			    internal static partial class GeneratedBindingInterceptors
			    {

			        {{BindingCodeWriter.GeneratedCodeAttribute}}
			        [global::System.Runtime.CompilerServices.InterceptsLocationAttribute({{result.Binding.InterceptableLocation!.Version}}, @"{{result.Binding.InterceptableLocation!.Data}}")]
			        public static void SetBinding{{id}}(
			            this global::Microsoft.Maui.Controls.BindableObject bindableObject,
			            global::Microsoft.Maui.Controls.BindableProperty bindableProperty,
			            global::System.Func<global::Foo, string?> getter,
			            global::Microsoft.Maui.Controls.BindingMode mode = global::Microsoft.Maui.Controls.BindingMode.Default,
			            global::Microsoft.Maui.Controls.IValueConverter? converter = null,
			            object? converterParameter = null,
			            string? stringFormat = null,
			            object? source = null,
			            object? fallbackValue = null,
			            object? targetNullValue = null)
			        {
			            bindableObject.SetBinding(bindableProperty, new global::Microsoft.Maui.Controls.Internals.OneWayBindingSlim<global::Foo, string?>(
			                getter: getter,
			                listenerCount: 2,
			                subscriber: static (global::Foo source, ref global::Microsoft.Maui.Controls.Internals.TypedBindingListeners listeners) =>
			                {
			                    if (source is null) return;
			                    listeners.Listen(source, "NullableObject");
			                    if (source.NullableObject is not { } part1) return;
			                    listeners.Listen(part1, "StringProperty");
			                }));
			        }
			    }
			}
			""",
			SourceGenHelpers.GetGeneratedBindingSource(result));
	}

	[Fact]
	public void GenerateBindingWithNullableObjectAndNullableReferenceTypeProperty_Create()
	{
		var source = """
		using Microsoft.Maui.Controls;
		var binding = Binding.Create(static (Foo f) => f.NullableObject?.StringProperty);

		class Foo
		{
			public Bar? NullableObject { get; set; }
		}

		class Bar
		{
			public string StringProperty { get; set; } = "";
		}
		""";

		var result = SourceGenHelpers.Run(source);
		Assert.NotNull(result.Binding);

		// The key assertion: no CS8603 errors should be present
		AssertExtensions.AssertNoDiagnostics(result);
	}
}


internal class IncrementalGeneratorSlider : IIncrementalGenerator
{
	public void Initialize(IncrementalGeneratorInitializationContext context)
	{
		context.RegisterSourceOutput(
			context.CompilationProvider,
			(ctx, compilation) =>
			{
				var source = """
				using Microsoft.Maui.Controls;
				namespace MyNamespace
				{
					public partial class MyPartialClass
					{
						public Slider slider;
					}
				}
				""";
				ctx.AddSource("SampleSourceGeneratorOutput.g.cs", SourceText.From(source, Encoding.UTF8));
			});
	}
}
