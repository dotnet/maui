using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Threading.Tasks;
using Microsoft.Maui.Storage;

namespace Microsoft.Maui.Media
{
	internal static class MediaPickerResultLoader
	{
		internal static async Task<List<FileResult>> LoadAsync<T>(IReadOnlyList<T> results, Func<T, Task> loadAsync)
			where T : FileResult, IDisposable
		{
			var loaded = new List<FileResult>(results.Count);
			ExceptionDispatchInfo firstError = null;
			var index = 0;
			try
			{
				for (; index < results.Count; index++)
				{
					var result = results[index];
					try
					{
						await loadAsync(result).ConfigureAwait(false);
						loaded.Add(result);
					}
					catch (Exception ex) when (ex is not OperationCanceledException)
					{
						result.Dispose();
						firstError ??= ExceptionDispatchInfo.Capture(ex);
						Debug.WriteLine($"Unable to load picked file '{result.FileName}': {ex}");
					}
				}
			}
			catch
			{
				// Successful results still belong to us until the selection is returned.
				foreach (T result in loaded)
					result.Dispose();
				for (; index < results.Count; index++)
					results[index].Dispose();
				throw;
			}
			// An entirely failed selection must remain distinguishable from user cancellation.
			if (loaded.Count == 0)
				firstError?.Throw();

			return loaded;
		}
	}
}
