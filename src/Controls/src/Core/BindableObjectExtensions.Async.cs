using System;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui.Controls.Internals;

namespace Microsoft.Maui.Controls;

public static partial class BindableObjectExtensions
{
	/// <summary>Sets a compiled binding from an explicitly async getter.</summary>
	[OverloadResolutionPriority(1)] // Keep a positional default bound to BindingMode, not to the setter.
	public static void SetBinding<TSource, TProperty>(this BindableObject self, BindableProperty targetProperty,
		Func<TSource, Task<TProperty>> getter,
		BindingMode mode = BindingMode.Default, IValueConverter? converter = null, object? converterParameter = null,
		string? stringFormat = null, object? source = null, object? fallbackValue = null, object? targetNullValue = null)
		=> BindingBase.MissingCompiledBinding();

	/// <summary>Sets a compiled binding from an explicitly async cancellation-aware getter.</summary>
	[OverloadResolutionPriority(1)]
	public static void SetBinding<TSource, TProperty>(this BindableObject self, BindableProperty targetProperty,
		Func<TSource, CancellationToken, Task<TProperty>> getter,
		BindingMode mode = BindingMode.Default, IValueConverter? converter = null, object? converterParameter = null,
		string? stringFormat = null, object? source = null, object? fallbackValue = null, object? targetNullValue = null)
		=> BindingBase.MissingCompiledBinding();

	/// <summary>Sets a compiled binding whose getter receives a token cancelled when superseded or removed.</summary>
	public static void SetBinding<TSource, TProperty>(this BindableObject self, BindableProperty targetProperty,
		Func<TSource, CancellationToken, TProperty> getter,
		BindingMode mode = BindingMode.Default, IValueConverter? converter = null, object? converterParameter = null,
		string? stringFormat = null, object? source = null, object? fallbackValue = null, object? targetNullValue = null)
		=> BindingBase.MissingCompiledBinding();

	/// <summary>Sets a compiled binding with asynchronous write-back. Use <c>asyncSetter:</c> to opt in instead of discarding the returned task.</summary>
	[OverloadResolutionPriority(-2)]
	public static void SetBinding<TSource, TProperty>(this BindableObject self, BindableProperty targetProperty,
		Func<TSource, TProperty> getter, Func<TSource, TProperty, Task> asyncSetter,
		BindingMode mode = BindingMode.Default, IValueConverter? converter = null, object? converterParameter = null,
		string? stringFormat = null, object? source = null, object? fallbackValue = null, object? targetNullValue = null)
		=> BindingBase.MissingCompiledBinding();

	/// <summary>Sets a compiled binding with cancellation-aware asynchronous write-back.</summary>
	[OverloadResolutionPriority(-2)]
	public static void SetBinding<TSource, TProperty>(this BindableObject self, BindableProperty targetProperty,
		Func<TSource, TProperty> getter, Func<TSource, TProperty, CancellationToken, Task> asyncSetter,
		BindingMode mode = BindingMode.Default, IValueConverter? converter = null, object? converterParameter = null,
		string? stringFormat = null, object? source = null, object? fallbackValue = null, object? targetNullValue = null)
		=> BindingBase.MissingCompiledBinding();

	/// <summary>Sets a compiled binding with an explicitly async getter and synchronous write-back.</summary>
	public static void SetBinding<TSource, TProperty>(this BindableObject self, BindableProperty targetProperty,
		Func<TSource, AsyncBindingResult<TProperty>> getter, Action<TSource, TProperty> setter,
		BindingMode mode = BindingMode.Default, IValueConverter? converter = null, object? converterParameter = null,
		string? stringFormat = null, object? source = null, object? fallbackValue = null, object? targetNullValue = null)
		=> BindingBase.MissingCompiledBinding();

	/// <summary>Sets a compiled binding with an explicitly async getter returning a task and synchronous write-back.</summary>
	[OverloadResolutionPriority(-2)]
	public static void SetBinding<TSource, TProperty>(this BindableObject self, BindableProperty targetProperty,
		Func<TSource, Task<TProperty>> getter, Action<TSource, TProperty> setter,
		BindingMode mode = BindingMode.Default, IValueConverter? converter = null, object? converterParameter = null,
		string? stringFormat = null, object? source = null, object? fallbackValue = null, object? targetNullValue = null)
		=> BindingBase.MissingCompiledBinding();

	/// <summary>Sets a compiled binding with an explicitly async getter and asynchronous write-back.</summary>
	[OverloadResolutionPriority(-1)]
	public static void SetBinding<TSource, TProperty>(this BindableObject self, BindableProperty targetProperty,
		Func<TSource, AsyncBindingResult<TProperty>> getter, Func<TSource, TProperty, Task> asyncSetter,
		BindingMode mode = BindingMode.Default, IValueConverter? converter = null, object? converterParameter = null,
		string? stringFormat = null, object? source = null, object? fallbackValue = null, object? targetNullValue = null)
		=> BindingBase.MissingCompiledBinding();

	/// <summary>Sets a compiled binding with a task-returning getter and asynchronous write-back.</summary>
	[OverloadResolutionPriority(-3)]
	public static void SetBinding<TSource, TProperty>(this BindableObject self, BindableProperty targetProperty,
		Func<TSource, Task<TProperty>> getter, Func<TSource, TProperty, Task> asyncSetter,
		BindingMode mode = BindingMode.Default, IValueConverter? converter = null, object? converterParameter = null,
		string? stringFormat = null, object? source = null, object? fallbackValue = null, object? targetNullValue = null)
		=> BindingBase.MissingCompiledBinding();

	/// <summary>Sets a compiled binding with an explicitly async getter and cancellation-aware asynchronous write-back.</summary>
	[OverloadResolutionPriority(-1)]
	public static void SetBinding<TSource, TProperty>(this BindableObject self, BindableProperty targetProperty,
		Func<TSource, AsyncBindingResult<TProperty>> getter, Func<TSource, TProperty, CancellationToken, Task> asyncSetter,
		BindingMode mode = BindingMode.Default, IValueConverter? converter = null, object? converterParameter = null,
		string? stringFormat = null, object? source = null, object? fallbackValue = null, object? targetNullValue = null)
		=> BindingBase.MissingCompiledBinding();

	/// <summary>Sets a compiled binding with a task-returning getter and cancellation-aware asynchronous write-back.</summary>
	[OverloadResolutionPriority(-3)]
	public static void SetBinding<TSource, TProperty>(this BindableObject self, BindableProperty targetProperty,
		Func<TSource, Task<TProperty>> getter, Func<TSource, TProperty, CancellationToken, Task> asyncSetter,
		BindingMode mode = BindingMode.Default, IValueConverter? converter = null, object? converterParameter = null,
		string? stringFormat = null, object? source = null, object? fallbackValue = null, object? targetNullValue = null)
		=> BindingBase.MissingCompiledBinding();

	/// <summary>Sets a compiled binding with a cancellation-aware async getter and synchronous write-back.</summary>
	public static void SetBinding<TSource, TProperty>(this BindableObject self, BindableProperty targetProperty,
		Func<TSource, CancellationToken, AsyncBindingResult<TProperty>> getter, Action<TSource, TProperty> setter,
		BindingMode mode = BindingMode.Default, IValueConverter? converter = null, object? converterParameter = null,
		string? stringFormat = null, object? source = null, object? fallbackValue = null, object? targetNullValue = null)
		=> BindingBase.MissingCompiledBinding();

	/// <summary>Sets a compiled binding with a cancellation-aware async getter returning a task and synchronous write-back.</summary>
	[OverloadResolutionPriority(-3)]
	public static void SetBinding<TSource, TProperty>(this BindableObject self, BindableProperty targetProperty,
		Func<TSource, CancellationToken, Task<TProperty>> getter, Action<TSource, TProperty> setter,
		BindingMode mode = BindingMode.Default, IValueConverter? converter = null, object? converterParameter = null,
		string? stringFormat = null, object? source = null, object? fallbackValue = null, object? targetNullValue = null)
		=> BindingBase.MissingCompiledBinding();

	/// <summary>Sets a compiled binding with a cancellation-aware async getter and asynchronous write-back.</summary>
	[OverloadResolutionPriority(-1)]
	public static void SetBinding<TSource, TProperty>(this BindableObject self, BindableProperty targetProperty,
		Func<TSource, CancellationToken, AsyncBindingResult<TProperty>> getter, Func<TSource, TProperty, Task> asyncSetter,
		BindingMode mode = BindingMode.Default, IValueConverter? converter = null, object? converterParameter = null,
		string? stringFormat = null, object? source = null, object? fallbackValue = null, object? targetNullValue = null)
		=> BindingBase.MissingCompiledBinding();

	/// <summary>Sets a compiled binding with a cancellation-aware task-returning getter and asynchronous write-back.</summary>
	[OverloadResolutionPriority(-3)]
	public static void SetBinding<TSource, TProperty>(this BindableObject self, BindableProperty targetProperty,
		Func<TSource, CancellationToken, Task<TProperty>> getter, Func<TSource, TProperty, Task> asyncSetter,
		BindingMode mode = BindingMode.Default, IValueConverter? converter = null, object? converterParameter = null,
		string? stringFormat = null, object? source = null, object? fallbackValue = null, object? targetNullValue = null)
		=> BindingBase.MissingCompiledBinding();

	/// <summary>Sets a compiled binding with cancellation-aware asynchronous reads and writes.</summary>
	[OverloadResolutionPriority(-1)]
	public static void SetBinding<TSource, TProperty>(this BindableObject self, BindableProperty targetProperty,
		Func<TSource, CancellationToken, AsyncBindingResult<TProperty>> getter, Func<TSource, TProperty, CancellationToken, Task> asyncSetter,
		BindingMode mode = BindingMode.Default, IValueConverter? converter = null, object? converterParameter = null,
		string? stringFormat = null, object? source = null, object? fallbackValue = null, object? targetNullValue = null)
		=> BindingBase.MissingCompiledBinding();

	/// <summary>Sets a compiled binding with a cancellation-aware task-returning getter and asynchronous write-back.</summary>
	[OverloadResolutionPriority(-3)]
	public static void SetBinding<TSource, TProperty>(this BindableObject self, BindableProperty targetProperty,
		Func<TSource, CancellationToken, Task<TProperty>> getter, Func<TSource, TProperty, CancellationToken, Task> asyncSetter,
		BindingMode mode = BindingMode.Default, IValueConverter? converter = null, object? converterParameter = null,
		string? stringFormat = null, object? source = null, object? fallbackValue = null, object? targetNullValue = null)
		=> BindingBase.MissingCompiledBinding();

	/// <summary>Sets a compiled binding with a cancellation-aware getter and synchronous write-back.</summary>
	[OverloadResolutionPriority(-2)]
	public static void SetBinding<TSource, TProperty>(this BindableObject self, BindableProperty targetProperty,
		Func<TSource, CancellationToken, TProperty> getter, Action<TSource, TProperty> setter,
		BindingMode mode = BindingMode.Default, IValueConverter? converter = null, object? converterParameter = null,
		string? stringFormat = null, object? source = null, object? fallbackValue = null, object? targetNullValue = null)
		=> BindingBase.MissingCompiledBinding();

	/// <summary>Sets a compiled binding with a cancellation-aware getter and asynchronous write-back.</summary>
	[OverloadResolutionPriority(-2)]
	public static void SetBinding<TSource, TProperty>(this BindableObject self, BindableProperty targetProperty,
		Func<TSource, CancellationToken, TProperty> getter, Func<TSource, TProperty, Task> asyncSetter,
		BindingMode mode = BindingMode.Default, IValueConverter? converter = null, object? converterParameter = null,
		string? stringFormat = null, object? source = null, object? fallbackValue = null, object? targetNullValue = null)
		=> BindingBase.MissingCompiledBinding();

	/// <summary>Sets a compiled binding with a cancellation-aware getter and asynchronous write-back.</summary>
	[OverloadResolutionPriority(-2)]
	public static void SetBinding<TSource, TProperty>(this BindableObject self, BindableProperty targetProperty,
		Func<TSource, CancellationToken, TProperty> getter, Func<TSource, TProperty, CancellationToken, Task> asyncSetter,
		BindingMode mode = BindingMode.Default, IValueConverter? converter = null, object? converterParameter = null,
		string? stringFormat = null, object? source = null, object? fallbackValue = null, object? targetNullValue = null)
		=> BindingBase.MissingCompiledBinding();

	/// <summary>Sets a compiled binding with cancellation-aware synchronous write-back.</summary>
	[OverloadResolutionPriority(-2)] // Prefer the existing two-parameter setter for overloaded method groups.
	public static void SetBinding<TSource, TProperty>(this BindableObject self, BindableProperty targetProperty,
		Func<TSource, TProperty> getter, Action<TSource, TProperty, CancellationToken> setter,
		BindingMode mode = BindingMode.Default, IValueConverter? converter = null, object? converterParameter = null,
		string? stringFormat = null, object? source = null, object? fallbackValue = null, object? targetNullValue = null)
		=> BindingBase.MissingCompiledBinding();

	/// <summary>Sets a compiled binding with an explicitly async getter and cancellation-aware synchronous write-back.</summary>
	[OverloadResolutionPriority(-1)]
	public static void SetBinding<TSource, TProperty>(this BindableObject self, BindableProperty targetProperty,
		Func<TSource, AsyncBindingResult<TProperty>> getter, Action<TSource, TProperty, CancellationToken> setter,
		BindingMode mode = BindingMode.Default, IValueConverter? converter = null, object? converterParameter = null,
		string? stringFormat = null, object? source = null, object? fallbackValue = null, object? targetNullValue = null)
		=> BindingBase.MissingCompiledBinding();

	/// <summary>Sets a compiled binding with an explicitly async getter returning a task and cancellation-aware synchronous write-back.</summary>
	[OverloadResolutionPriority(-3)]
	public static void SetBinding<TSource, TProperty>(this BindableObject self, BindableProperty targetProperty,
		Func<TSource, Task<TProperty>> getter, Action<TSource, TProperty, CancellationToken> setter,
		BindingMode mode = BindingMode.Default, IValueConverter? converter = null, object? converterParameter = null,
		string? stringFormat = null, object? source = null, object? fallbackValue = null, object? targetNullValue = null)
		=> BindingBase.MissingCompiledBinding();

	/// <summary>Sets a compiled binding with cancellation-aware synchronous reads and writes.</summary>
	[OverloadResolutionPriority(-2)]
	public static void SetBinding<TSource, TProperty>(this BindableObject self, BindableProperty targetProperty,
		Func<TSource, CancellationToken, TProperty> getter, Action<TSource, TProperty, CancellationToken> setter,
		BindingMode mode = BindingMode.Default, IValueConverter? converter = null, object? converterParameter = null,
		string? stringFormat = null, object? source = null, object? fallbackValue = null, object? targetNullValue = null)
		=> BindingBase.MissingCompiledBinding();

	/// <summary>Sets a compiled binding with a cancellation-aware async getter and synchronous write-back.</summary>
	[OverloadResolutionPriority(-1)]
	public static void SetBinding<TSource, TProperty>(this BindableObject self, BindableProperty targetProperty,
		Func<TSource, CancellationToken, AsyncBindingResult<TProperty>> getter, Action<TSource, TProperty, CancellationToken> setter,
		BindingMode mode = BindingMode.Default, IValueConverter? converter = null, object? converterParameter = null,
		string? stringFormat = null, object? source = null, object? fallbackValue = null, object? targetNullValue = null)
		=> BindingBase.MissingCompiledBinding();

	/// <summary>Sets a compiled binding with a cancellation-aware async getter returning a task and synchronous write-back.</summary>
	[OverloadResolutionPriority(-3)]
	public static void SetBinding<TSource, TProperty>(this BindableObject self, BindableProperty targetProperty,
		Func<TSource, CancellationToken, Task<TProperty>> getter, Action<TSource, TProperty, CancellationToken> setter,
		BindingMode mode = BindingMode.Default, IValueConverter? converter = null, object? converterParameter = null,
		string? stringFormat = null, object? source = null, object? fallbackValue = null, object? targetNullValue = null)
		=> BindingBase.MissingCompiledBinding();
}
