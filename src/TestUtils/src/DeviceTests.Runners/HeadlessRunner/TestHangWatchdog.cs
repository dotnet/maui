#nullable enable
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui.Dispatching;
#if IOS || MACCATALYST
using UIKit;
#endif

namespace Microsoft.Maui.TestUtils.DeviceTests.Runners.HeadlessRunner;

/// <summary>
/// Ends the run when a watched test does not finish (see HeadlessTestRunner.HangWatchedCategories). Without it, a test that blocks the main thread or awaits
/// work that never completes keeps the job running until the pipeline timeout, and the run produces no
/// results for the remaining tests and no stack. Failing fast lets the OS record a native crash report.
/// </summary>
sealed class TestHangWatchdog : IDisposable
{
	static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(30);
	static readonly TimeSpan MainThreadProbeTimeout = TimeSpan.FromSeconds(15);

	readonly ConcurrentDictionary<string, (string Name, long Started)> _running = new();
	readonly IDispatcher? _dispatcher;
	readonly TimeSpan _timeout;
	readonly Timer _timer;
	int _fired;

	public TestHangWatchdog(IDispatcher? dispatcher, TimeSpan timeout)
	{
		_dispatcher = dispatcher;
		_timeout = timeout;
		_timer = new Timer(_ => Check(), null, CheckInterval, CheckInterval);
		AppContext.SetData("MAUI_CVTRACE", _trace);
	}

	readonly ConcurrentQueue<string> _trace = new();

	// Different nonserializable theory rows can share a test node UID, so the display name is part of the key.
	public void Started(string uid, string name)
	{
		_trace.Clear();
		_running[uid + "\n" + name] = (name, Stopwatch.GetTimestamp());
	}

	public void Finished(string uid, string name) => _running.TryRemove(uid + "\n" + name, out _);

	public void Dispose() => _timer.Dispose();

	void Check()
	{
		if (Debugger.IsAttached || Volatile.Read(ref _fired) != 0 || _running.IsEmpty)
			return;

		var (name, started) = _running.Values.MinBy(test => test.Started);
		var elapsed = Stopwatch.GetElapsedTime(started);
		if (elapsed < _timeout || Interlocked.Exchange(ref _fired, 1) != 0)
			return;

		var report = new StringBuilder()
			.AppendLine($"TEST_HANG: '{name}' has not finished after {elapsed:hh\\:mm\\:ss}.")
			.AppendLine(DescribeMainThread());
		var trace = _trace.ToArray();
		report.AppendLine($"CVTRACE: {trace.Length} entries (oldest first)");
		foreach (var line in trace)
			report.AppendLine("CVTRACE: " + line);
		Console.Error.WriteLine(report);
#if WINDOWS
		MauiTestApplication.CaptureWindowsHangDump(name);
#endif
		Console.Out.Flush();
		Console.Error.Flush();
		Environment.FailFast($"Device test '{name}' did not finish after {elapsed:hh\\:mm\\:ss}. {report}");
	}

	string DescribeMainThread()
	{
		var probe = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
		if (_dispatcher is null || !_dispatcher.Dispatch(() =>
		{
			try
			{
				probe.TrySetResult(DescribeUserInterface());
			}
			catch (Exception exception)
			{
				probe.TrySetResult($"Could not describe the user interface: {exception}");
			}
		}))
			return "TEST_HANG: The main thread could not be probed.";

		return probe.Task.Wait(MainThreadProbeTimeout)
			? $"TEST_HANG: The main thread is responsive, so the test is awaiting work that never completes.{Environment.NewLine}{probe.Task.Result}"
			: $"TEST_HANG: The main thread did not respond within {MainThreadProbeTimeout.TotalSeconds} seconds, so it is blocked or busy.{Environment.NewLine}{DescribeBlockedMainThread()}";
	}

	static string DescribeBlockedMainThread()
	{
#if IOS || MACCATALYST
		Console.Error.WriteLine("TEST_HANG: The main thread did not respond; sampling its native stack.");
		Console.Error.Flush();
		// Bounded, so a sampler that cannot finish never keeps the watchdog from ending the run.
		var sampling = Task.Factory.StartNew(() =>
		{
			try
			{
				return AppleMainThreadBacktrace.Describe(samples: 3, TimeSpan.FromSeconds(1));
			}
			catch (Exception exception)
			{
				return $"TEST_HANG: Could not sample the main thread: {exception}";
			}
		}, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
		return sampling.Wait(TimeSpan.FromSeconds(20))
			? sampling.Result
			: "TEST_HANG: Sampling the main thread did not finish within 20 seconds.";
#else
		return string.Empty;
#endif
	}

	static string DescribeUserInterface()
	{
#if IOS || MACCATALYST
		var description = new StringBuilder();
		foreach (var scene in UIApplication.SharedApplication.ConnectedScenes)
		{
			if (scene is not UIWindowScene windowScene)
				continue;

			foreach (var window in windowScene.Windows)
			{
				description.Append($"TEST_HANG: {window.GetType().FullName} key={window.IsKeyWindow} hidden={window.Hidden}");
				for (var controller = window.RootViewController; controller is not null; controller = controller.PresentedViewController)
				{
					description.Append($" -> {controller.GetType().FullName}");
					if (controller.IsBeingPresented)
						description.Append(" (being presented)");
					if (controller.IsBeingDismissed)
						description.Append(" (being dismissed)");
				}
				description.AppendLine();
			}
		}
		return description.ToString();
#else
		return string.Empty;
#endif
	}
}
