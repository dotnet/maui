#nullable enable

using System;
using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Controls;

namespace Microsoft.Maui.Handlers.Benchmarks
{
	[MemoryDiagnoser]
	public partial class ReflectionHybridWebViewInvokerBenchmarker
	{
		static readonly string[] Parameters = ["41"];

		HybridWebViewInvoker _cachedLastMethod = null!;
		HybridWebViewInvoker _legacy = null!;
		HybridWebViewInvoker _methodInvoker = null!;
		HybridWebViewInvoker _production = null!;
		HybridWebViewInvoker _sourceGenerated = null!;

		[GlobalSetup]
		public void Setup()
		{
			var target = new InvocationTarget();
			_legacy = new LegacyReflectionInvoker(target, typeof(InvocationTarget));
#pragma warning disable IL2026, IL3050
			_production = new ReflectionHybridWebViewInvoker(target, typeof(InvocationTarget));
#pragma warning restore IL2026, IL3050
			_cachedLastMethod = new CachedReflectionInvoker(target, typeof(InvocationTarget));
			_methodInvoker = new MethodInvokerReflectionInvoker(target, typeof(InvocationTarget));

			var hybridWebView = new HybridWebView();
			hybridWebView.SetInvokeJavaScriptTarget(target, InvocationTargetJsonContext.Default);
			_sourceGenerated = hybridWebView.Invoker;
		}

		[Benchmark(Baseline = true)]
		public Task<string?> Legacy() =>
			_legacy.InvokeMethodAsync(nameof(InvocationTarget.AddAsync), Parameters);

		[Benchmark]
		public Task<string?> Production() =>
			_production.InvokeMethodAsync(nameof(InvocationTarget.AddAsync), Parameters);

		[Benchmark]
		public Task<string?> CachedLastMethod() =>
			_cachedLastMethod.InvokeMethodAsync(nameof(InvocationTarget.AddAsync), Parameters);

		[Benchmark]
		public Task<string?> MethodInvoker() =>
			_methodInvoker.InvokeMethodAsync(nameof(InvocationTarget.AddAsync), Parameters);

		[Benchmark]
		public Task<string?> SourceGenerated() =>
			_sourceGenerated.InvokeMethodAsync(nameof(InvocationTarget.AddAsync), Parameters);

		public sealed class InvocationTarget
		{
			public Task<int> AddAsync(int value) =>
				Task.FromResult(value + 1);
		}

		[JsonSerializable(typeof(int))]
		public sealed partial class InvocationTargetJsonContext : JsonSerializerContext
		{
		}

		abstract class ReflectionInvokerBase : HybridWebViewInvoker
		{
			protected static readonly BindingFlags MethodBindingFlags =
				BindingFlags.Public | BindingFlags.Instance | BindingFlags.InvokeMethod;

			protected ReflectionInvokerBase(object target, Type targetType)
				: base(target, targetType)
			{
			}

			protected (object Target, Type TargetType) GetTarget()
			{
				var target = InvokeJavaScriptTarget
					?? throw new InvalidOperationException($"The {nameof(IHybridWebView)}.{nameof(IHybridWebView.InvokeJavaScriptTarget)} property must have a value in order to invoke a .NET method from JavaScript.");
				var targetType = InvokeJavaScriptType
					?? throw new InvalidOperationException($"The {nameof(IHybridWebView)}.{nameof(IHybridWebView.InvokeJavaScriptType)} property must have a value in order to invoke a .NET method from JavaScript.");

				return (target, targetType);
			}

			protected static object?[]? DeserializeArguments(string methodName, string[]? paramJsonValues, ParameterInfo[] parameters)
			{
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

				return args;
			}
		}

		sealed class LegacyReflectionInvoker : ReflectionInvokerBase
		{
			public LegacyReflectionInvoker(object target, Type targetType)
				: base(target, targetType)
			{
			}

			public override async Task<string?> InvokeMethodAsync(string methodName, string[]? paramJsonValues)
			{
				var (target, targetType) = GetTarget();
				var method = targetType.GetMethod(methodName, MethodBindingFlags)
					?? throw new InvalidOperationException($"The method '{methodName}' was not found on type '{targetType.FullName}'.");
				var parameters = method.GetParameters();
				var args = DeserializeArguments(methodName, paramJsonValues, parameters);

				object? returnValue;
				try
				{
					returnValue = method.Invoke(target, args);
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

					var returnType = method.ReturnType;
					if (returnType.IsGenericType && returnType.GetGenericTypeDefinition() == typeof(Task<>))
					{
						var resultProperty = returnType.GetProperty(nameof(Task<object>.Result));
						var result = resultProperty?.GetValue(task);
						return result is null ? null : JsonSerializer.Serialize(result);
					}

					return null;
				}

				return JsonSerializer.Serialize(returnValue);
			}
		}

		sealed class CachedReflectionInvoker : ReflectionInvokerBase
		{
			MethodCache? _methodCache;

			public CachedReflectionInvoker(object target, Type targetType)
				: base(target, targetType)
			{
			}

			public override async Task<string?> InvokeMethodAsync(string methodName, string[]? paramJsonValues)
			{
				var (target, targetType) = GetTarget();
				var cache = GetMethodCache(targetType);
				var cachedMethod = cache.GetMethod(methodName, useLastMethod: true);
				var args = DeserializeArguments(methodName, paramJsonValues, cachedMethod.Parameters);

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
				var cache = _methodCache;
				if (cache?.TargetType != targetType)
				{
					cache = new MethodCache(targetType);
					_methodCache = cache;
				}

				return cache;
			}
		}

		sealed class MethodInvokerReflectionInvoker : ReflectionInvokerBase
		{
			readonly MethodCache _methodCache;

			public MethodInvokerReflectionInvoker(object target, Type targetType)
				: base(target, targetType)
			{
				_methodCache = new MethodCache(targetType);
			}

			public override async Task<string?> InvokeMethodAsync(string methodName, string[]? paramJsonValues)
			{
				var (target, _) = GetTarget();
				var cachedMethod = _methodCache.GetMethod(methodName, useLastMethod: true);
				var args = DeserializeArguments(methodName, paramJsonValues, cachedMethod.Parameters);
				var returnValue = cachedMethod.Invoker.Invoke(target, args);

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
		}

		sealed class MethodCache
		{
			readonly ConcurrentDictionary<string, CachedMethod> _methods = new(StringComparer.Ordinal);
			CachedMethod? _lastMethod;

			public MethodCache(Type targetType)
			{
				TargetType = targetType;
			}

			public Type TargetType { get; }

			public CachedMethod GetMethod(string methodName, bool useLastMethod)
			{
				if (useLastMethod && Volatile.Read(ref _lastMethod) is { } lastMethod && lastMethod.Name == methodName)
				{
					return lastMethod;
				}

				if (!_methods.TryGetValue(methodName, out var method))
				{
					method = _methods.GetOrAdd(
						methodName,
						static (name, targetType) =>
						{
							var method = targetType.GetMethod(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.InvokeMethod)
								?? throw new InvalidOperationException($"The method '{name}' was not found on type '{targetType.FullName}'.");
							return new CachedMethod(name, method);
						},
						TargetType);
				}

				if (useLastMethod)
				{
					Volatile.Write(ref _lastMethod, method);
				}

				return method;
			}
		}

		sealed class CachedMethod
		{
			public CachedMethod(string name, MethodInfo method)
			{
				Name = name;
				Method = method;
				Parameters = method.GetParameters();
				Invoker = System.Reflection.MethodInvoker.Create(method);

				var returnType = method.ReturnType;
				if (returnType.IsGenericType && returnType.GetGenericTypeDefinition() == typeof(Task<>))
				{
					ResultProperty = returnType.GetProperty(nameof(Task<object>.Result));
				}
			}

			public string Name { get; }
			public MethodInfo Method { get; }
			public ParameterInfo[] Parameters { get; }
			public MethodInvoker Invoker { get; }
			public PropertyInfo? ResultProperty { get; }
		}
	}
}
