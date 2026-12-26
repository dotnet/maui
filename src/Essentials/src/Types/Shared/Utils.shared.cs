using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Microsoft.Maui.ApplicationModel
{
	static class Utils
	{
		internal static Version ParseVersion(string version)
		{
			if (Version.TryParse(version, out var number))
				return number;

			if (int.TryParse(version, out var major))
				return new Version(major, 0);

			return new Version(0, 0);
		}

		/// <summary>
		/// Creates a token source linked to <paramref name="cancellationToken"/> that also cancels after <paramref name="timeout"/>, if positive.
		/// </summary>
		/// <remarks>
		/// Callers must dispose the returned source once the operation completes. Otherwise a long-lived
		/// <paramref name="cancellationToken"/> keeps the linked source, and every callback registered on it, alive.
		/// </remarks>
		internal static CancellationTokenSource TimeoutTokenSource(CancellationToken cancellationToken, TimeSpan timeout)
		{
			var cancelTokenSrc = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

			if (timeout > TimeSpan.Zero)
				cancelTokenSrc.CancelAfter(timeout);

			return cancelTokenSrc;
		}

		internal static Task<T> WithTimeout<T>(Task<T> task, TimeSpan timeSpan) =>
			WithTimeout(task, timeSpan, CancellationToken.None);

		internal static async Task<T> WithTimeout<T>(Task<T> task, TimeSpan timeSpan, CancellationToken cancellationToken)
		{
#if NET6_0_OR_GREATER
			if (timeSpan < Timeout.InfiniteTimeSpan || timeSpan.TotalMilliseconds > uint.MaxValue - 1)
				throw new ArgumentOutOfRangeException(nameof(timeSpan));

			try
			{
				await task.WaitAsync(timeSpan, cancellationToken).ConfigureAwait(false);
			}
			catch (TimeoutException ex) when (task.IsFaulted && task.Exception.InnerExceptions.Contains(ex))
			{
				return task.Result;
			}
			catch (TimeoutException)
			{
				return default(T);
			}
			catch (OperationCanceledException) when (task.IsCanceled && !cancellationToken.IsCancellationRequested)
			{
				return task.Result;
			}
			catch (Exception ex) when (task.IsFaulted && task.Exception.InnerExceptions.Contains(ex))
			{
				return task.Result;
			}

			return task.Result;
#else
			using var delayCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
			var delayTask = Task.Delay(timeSpan, delayCancellation.Token);
			var completedTask = await Task.WhenAny(task, delayTask)
				.ConfigureAwait(false);

			if (completedTask == task)
			{
				delayCancellation.Cancel();
				return task.Result;
			}

			cancellationToken.ThrowIfCancellationRequested();

			return default(T);
#endif
		}
	}
}
