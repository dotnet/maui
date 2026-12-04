using System;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace Microsoft.Maui.Controls;

partial class BindingBase
{
	/// <summary>Observes the values of a stream in a compiled binding. The call must be the binding's complete getter expression.</summary>
	public static T Observe<T>(IObservable<T> source)
		=> throw new InvalidOperationException("Binding.Observe must be used as the complete expression of a compiled binding.");

	/// <summary>Creates a compiled binding from an explicitly async getter.</summary>
	public static BindingBase Create<TSource, TProperty>(Func<TSource, Task<TProperty>> getter,
		BindingMode mode = BindingMode.Default, IValueConverter? converter = null, object? converterParameter = null,
		string? stringFormat = null, object? source = null, object? fallbackValue = null, object? targetNullValue = null)
		=> MissingCompiledBinding();

	/// <summary>Creates a compiled binding from an explicitly async cancellation-aware getter.</summary>
	public static BindingBase Create<TSource, TProperty>(Func<TSource, CancellationToken, Task<TProperty>> getter,
		BindingMode mode = BindingMode.Default, IValueConverter? converter = null, object? converterParameter = null,
		string? stringFormat = null, object? source = null, object? fallbackValue = null, object? targetNullValue = null)
		=> MissingCompiledBinding();

	/// <summary>Creates a compiled binding whose getter receives a token cancelled when the evaluation is superseded or removed.</summary>
	public static BindingBase Create<TSource, TProperty>(Func<TSource, CancellationToken, TProperty> getter,
		BindingMode mode = BindingMode.Default, IValueConverter? converter = null, object? converterParameter = null,
		string? stringFormat = null, object? source = null, object? fallbackValue = null, object? targetNullValue = null)
		=> MissingCompiledBinding();

	/// <summary>Creates a compiled binding with an asynchronous write-back operation.</summary>
	[OverloadResolutionPriority(-1)]
	public static BindingBase Create<TSource, TProperty>(Func<TSource, TProperty> getter, Func<TSource, TProperty, Task> bindBack,
		BindingMode mode = BindingMode.Default, IValueConverter? converter = null, object? converterParameter = null,
		string? stringFormat = null, object? source = null, object? fallbackValue = null, object? targetNullValue = null)
		=> MissingCompiledBinding();

	/// <summary>Creates a compiled binding with a cancellation-aware asynchronous write-back operation.</summary>
	[OverloadResolutionPriority(-1)]
	public static BindingBase Create<TSource, TProperty>(Func<TSource, TProperty> getter, Func<TSource, TProperty, CancellationToken, Task> bindBack,
		BindingMode mode = BindingMode.Default, IValueConverter? converter = null, object? converterParameter = null,
		string? stringFormat = null, object? source = null, object? fallbackValue = null, object? targetNullValue = null)
		=> MissingCompiledBinding();

	/// <summary>Creates a compiled binding with an explicitly async getter and synchronous write-back.</summary>
	[OverloadResolutionPriority(-1)]
	public static BindingBase Create<TSource, TProperty>(Func<TSource, Task<TProperty>> getter, Action<TSource, TProperty> bindBack,
		BindingMode mode = BindingMode.Default, IValueConverter? converter = null, object? converterParameter = null,
		string? stringFormat = null, object? source = null, object? fallbackValue = null, object? targetNullValue = null)
		=> MissingCompiledBinding();

	/// <summary>Creates a compiled binding with an explicitly async getter and asynchronous write-back.</summary>
	[OverloadResolutionPriority(-1)]
	public static BindingBase Create<TSource, TProperty>(Func<TSource, Task<TProperty>> getter, Func<TSource, TProperty, Task> bindBack,
		BindingMode mode = BindingMode.Default, IValueConverter? converter = null, object? converterParameter = null,
		string? stringFormat = null, object? source = null, object? fallbackValue = null, object? targetNullValue = null)
		=> MissingCompiledBinding();

	/// <summary>Creates a compiled binding with an explicitly async getter and cancellation-aware asynchronous write-back.</summary>
	[OverloadResolutionPriority(-1)]
	public static BindingBase Create<TSource, TProperty>(Func<TSource, Task<TProperty>> getter, Func<TSource, TProperty, CancellationToken, Task> bindBack,
		BindingMode mode = BindingMode.Default, IValueConverter? converter = null, object? converterParameter = null,
		string? stringFormat = null, object? source = null, object? fallbackValue = null, object? targetNullValue = null)
		=> MissingCompiledBinding();

	/// <summary>Creates a compiled binding with a cancellation-aware async getter and synchronous write-back.</summary>
	[OverloadResolutionPriority(-1)]
	public static BindingBase Create<TSource, TProperty>(Func<TSource, CancellationToken, Task<TProperty>> getter, Action<TSource, TProperty> bindBack,
		BindingMode mode = BindingMode.Default, IValueConverter? converter = null, object? converterParameter = null,
		string? stringFormat = null, object? source = null, object? fallbackValue = null, object? targetNullValue = null)
		=> MissingCompiledBinding();

	/// <summary>Creates a compiled binding with a cancellation-aware async getter and asynchronous write-back.</summary>
	[OverloadResolutionPriority(-1)]
	public static BindingBase Create<TSource, TProperty>(Func<TSource, CancellationToken, Task<TProperty>> getter, Func<TSource, TProperty, Task> bindBack,
		BindingMode mode = BindingMode.Default, IValueConverter? converter = null, object? converterParameter = null,
		string? stringFormat = null, object? source = null, object? fallbackValue = null, object? targetNullValue = null)
		=> MissingCompiledBinding();

	/// <summary>Creates a compiled binding with cancellation-aware async reads and writes.</summary>
	[OverloadResolutionPriority(-1)]
	public static BindingBase Create<TSource, TProperty>(Func<TSource, CancellationToken, Task<TProperty>> getter, Func<TSource, TProperty, CancellationToken, Task> bindBack,
		BindingMode mode = BindingMode.Default, IValueConverter? converter = null, object? converterParameter = null,
		string? stringFormat = null, object? source = null, object? fallbackValue = null, object? targetNullValue = null)
		=> MissingCompiledBinding();

	/// <summary>Creates a compiled binding with a cancellation-aware getter and synchronous write-back.</summary>
	[OverloadResolutionPriority(-1)]
	public static BindingBase Create<TSource, TProperty>(Func<TSource, CancellationToken, TProperty> getter, Action<TSource, TProperty> bindBack,
		BindingMode mode = BindingMode.Default, IValueConverter? converter = null, object? converterParameter = null,
		string? stringFormat = null, object? source = null, object? fallbackValue = null, object? targetNullValue = null)
		=> MissingCompiledBinding();

	/// <summary>Creates a compiled binding with a cancellation-aware getter and asynchronous write-back.</summary>
	[OverloadResolutionPriority(-1)]
	public static BindingBase Create<TSource, TProperty>(Func<TSource, CancellationToken, TProperty> getter, Func<TSource, TProperty, Task> bindBack,
		BindingMode mode = BindingMode.Default, IValueConverter? converter = null, object? converterParameter = null,
		string? stringFormat = null, object? source = null, object? fallbackValue = null, object? targetNullValue = null)
		=> MissingCompiledBinding();

	/// <summary>Creates a compiled binding with a cancellation-aware getter and asynchronous write-back.</summary>
	[OverloadResolutionPriority(-1)]
	public static BindingBase Create<TSource, TProperty>(Func<TSource, CancellationToken, TProperty> getter, Func<TSource, TProperty, CancellationToken, Task> bindBack,
		BindingMode mode = BindingMode.Default, IValueConverter? converter = null, object? converterParameter = null,
		string? stringFormat = null, object? source = null, object? fallbackValue = null, object? targetNullValue = null)
		=> MissingCompiledBinding();

	/// <summary>Creates a compiled binding with cancellation-aware synchronous write-back.</summary>
	[OverloadResolutionPriority(-1)]
	public static BindingBase Create<TSource, TProperty>(Func<TSource, TProperty> getter, Action<TSource, TProperty, CancellationToken> bindBack,
		BindingMode mode = BindingMode.Default, IValueConverter? converter = null, object? converterParameter = null,
		string? stringFormat = null, object? source = null, object? fallbackValue = null, object? targetNullValue = null)
		=> MissingCompiledBinding();

	/// <summary>Creates a compiled binding with an explicitly async getter and cancellation-aware synchronous write-back.</summary>
	[OverloadResolutionPriority(-1)]
	public static BindingBase Create<TSource, TProperty>(Func<TSource, Task<TProperty>> getter, Action<TSource, TProperty, CancellationToken> bindBack,
		BindingMode mode = BindingMode.Default, IValueConverter? converter = null, object? converterParameter = null,
		string? stringFormat = null, object? source = null, object? fallbackValue = null, object? targetNullValue = null)
		=> MissingCompiledBinding();

	/// <summary>Creates a compiled binding with cancellation-aware synchronous reads and writes.</summary>
	[OverloadResolutionPriority(-1)]
	public static BindingBase Create<TSource, TProperty>(Func<TSource, CancellationToken, TProperty> getter, Action<TSource, TProperty, CancellationToken> bindBack,
		BindingMode mode = BindingMode.Default, IValueConverter? converter = null, object? converterParameter = null,
		string? stringFormat = null, object? source = null, object? fallbackValue = null, object? targetNullValue = null)
		=> MissingCompiledBinding();

	/// <summary>Creates a compiled binding with a cancellation-aware async getter and synchronous write-back.</summary>
	[OverloadResolutionPriority(-1)]
	public static BindingBase Create<TSource, TProperty>(Func<TSource, CancellationToken, Task<TProperty>> getter, Action<TSource, TProperty, CancellationToken> bindBack,
		BindingMode mode = BindingMode.Default, IValueConverter? converter = null, object? converterParameter = null,
		string? stringFormat = null, object? source = null, object? fallbackValue = null, object? targetNullValue = null)
		=> MissingCompiledBinding();

	internal static BindingBase MissingCompiledBinding()
		=> throw new InvalidOperationException(RuntimeFeature.AreBindingInterceptorsSupported
			? "The compiled binding call was not intercepted."
			: "Compiled binding interceptors are disabled. Enable _MauiBindingInterceptorsSupport.");
}
