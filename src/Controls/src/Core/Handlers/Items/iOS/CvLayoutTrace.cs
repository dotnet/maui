#nullable enable
using System;
using System.Collections.Concurrent;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	// PROBE ONLY: records legacy CollectionView layout inputs for the device-test hang watchdog.
	static class CvLayoutTrace
	{
		internal static void Add(string message)
		{
			if (AppContext.GetData("MAUI_CVTRACE") is not ConcurrentQueue<string> queue)
				return;
			queue.Enqueue($"{DateTime.UtcNow:HH:mm:ss.ffff} {message}");
			while (queue.Count > 600 && queue.TryDequeue(out _))
			{
			}
		}
	}
}
