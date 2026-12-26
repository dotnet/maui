using System;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Microsoft.Maui
{
	/// <summary>
	/// Reflection-based invoker for the legacy SetInvokeJavaScriptTarget overload. Use the JsonSerializerContext overload for NativeAOT-safe dispatch.
	/// </summary>
	[RequiresUnreferencedCode("Use SetInvokeJavaScriptTarget<T>(T target, JsonSerializerContext jsonSerializerContext) for trimming and NativeAOT compatibility.")]
	[RequiresDynamicCode("Use SetInvokeJavaScriptTarget<T>(T target, JsonSerializerContext jsonSerializerContext) for trimming and NativeAOT compatibility.")]
	internal sealed class ReflectionHybridWebViewInvoker : HybridWebViewInvoker
	{
		MethodCache? _methodCache;

		public ReflectionHybridWebViewInvoker(object target, Type targetType)
			: base(target, targetType)
		{
		}

		public override async Task<string?> InvokeMethodAsync(string methodName, string[]? paramJsonValues)
		{
			var target = InvokeJavaScriptTarget
				?? throw new InvalidOperationException($"The {nameof(IHybridWebView)}.{nameof(IHybridWebView.InvokeJavaScriptTarget)} property must have a value in order to invoke a .NET method from JavaScript.");
			var targetType = InvokeJavaScriptType
				?? throw new InvalidOperationException($"The {nameof(IHybridWebView)}.{nameof(IHybridWebView.InvokeJavaScriptType)} property must have a value in order to invoke a .NET method from JavaScript.");
			var cachedMethod = GetMethodCache(targetType).GetMethod(methodName);

			var parameters = cachedMethod.Parameters;
			if (paramJsonValues is not null && parameters.Length != paramJsonValues.Length)
			{
				throw new InvalidOperationException($"Method '{methodName}' expects {parameters.Length} parameter(s) but {paramJsonValues.Length} were provided.");
			}

			object?[]? args = null;
			if (paramJsonValues is not null)
			{
				args = new object?[paramJsonValues.Length];
				for (var i = 0; i < paramJsonValues.Length; i++)
				{
					args[i] = JsonSerializer.Deserialize(paramJsonValues[i], parameters[i].ParameterType);
				}
			}

			object? returnValue;
			try
			{
				returnValue = cachedMethod.Method.Invoke(target, args);
			}
			catch (TargetInvocationException tie) when (tie.InnerException is not null)
			{
				ExceptionDispatchInfo.Capture(tie.InnerException).Throw();
				throw;
			}

			if (returnValue is null)
			{
				return null;
			}

			if (returnValue is Task task)
			{
				await task;

				if (cachedMethod.ResultProperty is not null)
				{
					var result = cachedMethod.ResultProperty.GetValue(task);
					return result is null ? null : JsonSerializer.Serialize(result);
				}

				return null;
			}

			return JsonSerializer.Serialize(returnValue);
		}

		MethodCache GetMethodCache(Type targetType)
		{
			var cache = Volatile.Read(ref _methodCache);
			if (cache is null || !ReferenceEquals(cache.TargetType, targetType))
			{
				cache = new MethodCache(targetType);
				Volatile.Write(ref _methodCache, cache);
			}

			return cache;
		}

		[RequiresUnreferencedCode("Use SetInvokeJavaScriptTarget<T>(T target, JsonSerializerContext jsonSerializerContext) for trimming and NativeAOT compatibility.")]
		[RequiresDynamicCode("Use SetInvokeJavaScriptTarget<T>(T target, JsonSerializerContext jsonSerializerContext) for trimming and NativeAOT compatibility.")]
		sealed class MethodCache
		{
			readonly ConcurrentDictionary<string, CachedMethod> _methods = new(StringComparer.Ordinal);

			public MethodCache(Type targetType)
			{
				TargetType = targetType;
			}

			public Type TargetType { get; }

			public CachedMethod GetMethod(string methodName)
			{
				if (_methods.TryGetValue(methodName, out var cachedMethod))
				{
					return cachedMethod;
				}

				return _methods.GetOrAdd(
					methodName,
					static (name, targetType) =>
					{
						var method = targetType.GetMethod(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.InvokeMethod)
							?? throw new InvalidOperationException($"The method '{name}' was not found on type '{targetType.FullName}'.");
						return new CachedMethod(method);
					},
					TargetType);
			}
		}

		[RequiresUnreferencedCode("Use SetInvokeJavaScriptTarget<T>(T target, JsonSerializerContext jsonSerializerContext) for trimming and NativeAOT compatibility.")]
		[RequiresDynamicCode("Use SetInvokeJavaScriptTarget<T>(T target, JsonSerializerContext jsonSerializerContext) for trimming and NativeAOT compatibility.")]
		sealed class CachedMethod
		{
			public CachedMethod(MethodInfo method)
			{
				Method = method;
				Parameters = method.GetParameters();

				var returnType = method.ReturnType;
				if (returnType.IsGenericType && returnType.GetGenericTypeDefinition() == typeof(Task<>))
				{
					ResultProperty = returnType.GetProperty(nameof(Task<object>.Result));
				}
			}

			public MethodInfo Method { get; }
			public ParameterInfo[] Parameters { get; }
			public PropertyInfo? ResultProperty { get; }
		}
	}
}
