#nullable enable
using System;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace Microsoft.Maui
{
	internal static class TaskExtensions
	{
		public static void FireAndForget<TResult>(
			this Task<TResult> task,
			Action<Exception>? errorCallback = null,
			[CallerMemberName] string? callerName = null)
		{
			if (task.IsCompletedSuccessfully || task.IsCanceled)
				return;

			Observe(task, errorCallback, callerName);
		}

		public static void FireAndForget(
			this Task task,
			Action<Exception>? errorCallback = null,
			[CallerMemberName] string? callerName = null)
		{
			if (task.IsCompletedSuccessfully || task.IsCanceled)
				return;

			Observe(task, errorCallback, callerName);
		}

		public static void FireAndForget(this Task task, ILogger? logger, [CallerMemberName] string? callerName = null)
		{
			if (task.IsCompletedSuccessfully || task.IsCanceled)
				return;

			Observe(task, logger, callerName);
		}

#if !WEBVIEW2_MAUI
		public static void FireAndForget<T>(this Task task, T? viewHandler, [CallerMemberName] string? callerName = null)
			where T : IElementHandler
		{
			if (task.IsCompletedSuccessfully || task.IsCanceled)
				return;

			Observe(task, viewHandler, callerName);
		}

		static ILogger? CreateLogger<T>(this IElementHandler? elementHandler) =>
			elementHandler?.MauiContext?.Services?.CreateLogger<T>();
#endif

		static async void Observe<TResult>(
			Task<TResult> task,
			Action<Exception>? errorCallback,
			string? callerName)
		{
			try
			{
				_ = await task.ConfigureAwait(false);
			}
			catch (OperationCanceledException)
			{
			}
			catch (Exception ex)
			{
				Report(ex, errorCallback, callerName);
#if DEBUG
				throw;
#endif
			}
		}

		static async void Observe(
			Task task,
			Action<Exception>? errorCallback,
			string? callerName)
		{
			try
			{
				await task.ConfigureAwait(false);
			}
			catch (OperationCanceledException)
			{
			}
			catch (Exception ex)
			{
				Report(ex, errorCallback, callerName);
#if DEBUG
				throw;
#endif
			}
		}

		static async void Observe(Task task, ILogger? logger, string? callerName)
		{
			try
			{
				await task.ConfigureAwait(false);
			}
			catch (OperationCanceledException)
			{
			}
			catch (Exception ex)
			{
				if (!TryLog(logger, ex, callerName))
					TryLogGlobal(ex, callerName);
#if DEBUG
				throw;
#endif
			}
		}

#if !WEBVIEW2_MAUI
		static async void Observe<T>(Task task, T? viewHandler, string? callerName)
			where T : IElementHandler
		{
			try
			{
				await task.ConfigureAwait(false);
			}
			catch (OperationCanceledException)
			{
			}
			catch (Exception ex)
			{
				if (!TryLog(viewHandler, ex, callerName))
					TryLogGlobal(ex, callerName);
#if DEBUG
				throw;
#endif
			}
		}
#endif

		static void Report(Exception ex, Action<Exception>? errorCallback, string? callerName)
		{
			try
			{
				if (errorCallback is not null)
				{
					errorCallback(ex);
					return;
				}
			}
			catch (Exception)
			{
			}

			TryLogGlobal(ex, callerName);
		}

		static bool TryLog(ILogger? logger, Exception ex, string? callerName)
		{
			if (logger is null)
				return false;

			try
			{
				Log(logger, ex, callerName);
				return true;
			}
			catch (Exception)
			{
				return false;
			}
		}

#if !WEBVIEW2_MAUI
		static bool TryLog<T>(T? viewHandler, Exception ex, string? callerName)
			where T : IElementHandler
		{
			try
			{
				return TryLog(viewHandler?.CreateLogger<T>(), ex, callerName);
			}
			catch (Exception)
			{
				return false;
			}
		}
#endif

		static bool TryLogGlobal(Exception ex, string? callerName)
		{
			try
			{
				return TryLog(IPlatformApplication.Current?.Services?.CreateLogger(nameof(TaskExtensions)), ex, callerName);
			}
			catch (Exception)
			{
				return false;
			}
		}

		static void Log(ILogger? logger, Exception ex, string? callerName) =>
			logger?.LogError(ex, "Unexpected exception in {Member}.", callerName);

		public static async void RunAndReport<T>(this TaskCompletionSource<T> request, Task<T> task)
		{
			try
			{
				var result = await task.ConfigureAwait(false);
				request.SetResult(result);
			}
			catch (Exception ex)
			{
				request.SetException(ex);
			}
		}

#if WINDOWS
		public static async void RunAndReport<T>(this TaskCompletionSource<T> request, global::Windows.Foundation.IAsyncOperation<T> task)
		{
			try
			{
				var result = await task;
				request.SetResult(result);
			}
			catch (Exception ex)
			{
				request.SetException(ex);
			}
		}
#endif
	}
}
