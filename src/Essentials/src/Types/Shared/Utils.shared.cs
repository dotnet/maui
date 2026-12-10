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

		internal static async Task<T> WithTimeout<T>(Task<T> task, TimeSpan timeSpan)
		{
			var retTask = await Task.WhenAny(task, Task.Delay(timeSpan))
				.ConfigureAwait(false);

			return retTask is Task<T> ? task.Result : default(T);
		}
	}
}
