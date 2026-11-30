using System.Diagnostics;
using System.Runtime;
using System.Runtime.InteropServices;

namespace Maui.Controls.CollectionViewScrollBenchmark;

/// <summary>
/// Scrolls the list by a fixed distance on every frame, so that rows come into view and get bound to their items
/// the same way they do when a user scrolls, and measures each pass on the UI thread. Every pass starts at the top
/// and covers the same rows. Pass 0 is the first scroll after launch (cold: JIT, new row views). The warm-up passes
/// that follow give the runtime time to finish recompiling hot code (tiering); the warm passes after them are measured.
/// </summary>
sealed class ScrollBenchmark
{
	readonly CollectionView _collectionView;
	readonly BenchmarkOptions _options;

	public ScrollBenchmark(CollectionView collectionView, BenchmarkOptions options)
	{
		_collectionView = collectionView;
		_options = options;
	}

	public async Task RunAsync()
	{
		using var scroller = new FrameScroller(_collectionView);

		// Let the first screen of rows finish its layout before anything is measured.
		await scroller.WaitForFramesAsync(10);
		await Task.Delay(_options.SettleMs);
		BenchmarkReport.Environment(_options, scroller, _collectionView, Snapshot.Take());

		var results = new List<PassResult>();
		var count = 1 + _options.Warmup + _options.Passes;
		for (var pass = 0; pass < count; pass++)
		{
			scroller.ResetToTop();
			await scroller.WaitForFramesAsync(3);
			await Task.Delay(_options.SettleMs);

			// Every pass starts from a collected heap, so that its allocations trigger the same collections.
			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();
			await scroller.WaitForFramesAsync(2);

			var kind = pass == 0 ? "cold" : pass <= _options.Warmup ? "warmup" : "warm";
			var result = await MeasurePassAsync(scroller, pass, kind);
			results.Add(result);
			BenchmarkReport.Pass(_options, result);
		}

		BenchmarkReport.Summary(_options, results);
		BenchmarkReport.Done(_options);
	}

	Task<PassResult> MeasurePassAsync(FrameScroller scroller, int pass, string kind)
	{
		var frames = _options.Frames;
		var step = scroller.ToNative(_options.Step);
		var frameTimes = new long[frames + 1];
		var frame = 0;
		var start = default(Snapshot);
		var completion = new TaskCompletionSource<PassResult>(TaskCreationOptions.RunContinuationsAsynchronously);

		// The pass runs from the start of the first frame to the start of the frame after the last scroll, so it
		// includes the layout and drawing of every scrolled frame and any binding done between frames (prefetch).
		void OnFrame(long frameTimeNanos)
		{
			if (frame == 0)
			{
				start = Snapshot.Take();
				BenchmarkEventSource.Log.PassStart(pass, kind switch { "cold" => 0, "warmup" => 1, _ => 2 });
			}

			frameTimes[frame] = frameTimeNanos;
			if (frame == frames)
			{
				var end = Snapshot.Take();
				BenchmarkEventSource.Log.PassStop(pass, (int)(end.Rebinds + end.FirstBinds - start.Rebinds - start.FirstBinds));
				completion.SetResult(new PassResult(pass, kind, start, end, frameTimes, scroller.RefreshRate));
				return;
			}

			frame++;
			scroller.ScrollBy(step);
			scroller.PostFrame(OnFrame);
		}

		scroller.PostFrame(OnFrame);
		return completion.Task;
	}
}

/// <summary>Counters of the UI thread (and the process, for JIT) at one point in time.</summary>
readonly struct Snapshot
{
	public long Timestamp { get; init; }
	public long ThreadCpuNanoseconds { get; init; }
	public long AllocatedBytes { get; init; }
	public int Gen0 { get; init; }
	public int Gen1 { get; init; }
	public int Gen2 { get; init; }
	public TimeSpan GCPause { get; init; }
	public long JitMethods { get; init; }
	public TimeSpan JitTime { get; init; }
	public long AllThreadsJitMethods { get; init; }
	public TimeSpan AllThreadsJitTime { get; init; }
	public long Rebinds { get; init; }
	public long RebindTicks { get; init; }
	public long RebindCpuNanoseconds { get; init; }
	public long FirstBinds { get; init; }
	public long FirstBindTicks { get; init; }
	public long RowsCreated { get; init; }

	public static Snapshot Take() => new()
	{
		Timestamp = Stopwatch.GetTimestamp(),
		ThreadCpuNanoseconds = ThreadCpuTime.Nanoseconds,
		AllocatedBytes = GC.GetAllocatedBytesForCurrentThread(),
		Gen0 = GC.CollectionCount(0),
		Gen1 = GC.CollectionCount(1),
		Gen2 = GC.CollectionCount(2),
		GCPause = GC.GetTotalPauseDuration(),
		JitMethods = JitInfo.GetCompiledMethodCount(currentThread: true),
		JitTime = JitInfo.GetCompilationTime(currentThread: true),
		AllThreadsJitMethods = JitInfo.GetCompiledMethodCount(currentThread: false),
		AllThreadsJitTime = JitInfo.GetCompilationTime(currentThread: false),
		Rebinds = BindProbe.Rebinds,
		RebindTicks = BindProbe.RebindTicks,
		RebindCpuNanoseconds = BindProbe.RebindCpuNanoseconds,
		FirstBinds = BindProbe.FirstBinds,
		FirstBindTicks = BindProbe.FirstBindTicks,
		RowsCreated = BindProbe.RowsCreated,
	};
}

sealed class PassResult
{
	public PassResult(int pass, string kind, Snapshot start, Snapshot end, long[] frameTimes, double refreshRate)
	{
		Pass = pass;
		Kind = kind;
		Frames = frameTimes.Length - 1;
		WallMs = TicksToMs(end.Timestamp - start.Timestamp);
		CpuMs = start.ThreadCpuNanoseconds < 0 ? double.NaN : (end.ThreadCpuNanoseconds - start.ThreadCpuNanoseconds) / 1e6;
		Rebinds = end.Rebinds - start.Rebinds;
		RebindMs = TicksToMs(end.RebindTicks - start.RebindTicks);
		RebindCpuMs = (end.RebindCpuNanoseconds - start.RebindCpuNanoseconds) / 1e6;
		FirstBinds = end.FirstBinds - start.FirstBinds;
		FirstBindMs = TicksToMs(end.FirstBindTicks - start.FirstBindTicks);
		RowsCreated = end.RowsCreated - start.RowsCreated;
		AllocatedBytes = end.AllocatedBytes - start.AllocatedBytes;
		Gen0 = end.Gen0 - start.Gen0;
		Gen1 = end.Gen1 - start.Gen1;
		Gen2 = end.Gen2 - start.Gen2;
		GCPauseMs = (end.GCPause - start.GCPause).TotalMilliseconds;
		JitMethods = end.JitMethods - start.JitMethods;
		JitMs = (end.JitTime - start.JitTime).TotalMilliseconds;
		AllThreadsJitMethods = end.AllThreadsJitMethods - start.AllThreadsJitMethods;
		AllThreadsJitMs = (end.AllThreadsJitTime - start.AllThreadsJitTime).TotalMilliseconds;

		var intervals = new double[Frames];
		for (var i = 0; i < Frames; i++)
			intervals[i] = (frameTimes[i + 1] - frameTimes[i]) / 1e6;
		Array.Sort(intervals);
		FrameP50Ms = Percentile(intervals, 0.50);
		FrameP95Ms = Percentile(intervals, 0.95);
		FrameMaxMs = intervals.Length == 0 ? 0 : intervals[^1];
		var slow = 1.5 * 1000 / refreshRate;
		SlowFrames = intervals.Count(interval => interval > slow);
	}

	public int Pass { get; }
	public string Kind { get; }
	public int Frames { get; }
	public double WallMs { get; }
	public double CpuMs { get; }
	public long Rebinds { get; }
	public double RebindMs { get; }
	public double RebindCpuMs { get; }
	public long FirstBinds { get; }
	public double FirstBindMs { get; }
	public long RowsCreated { get; }
	public long AllocatedBytes { get; }
	public int Gen0 { get; }
	public int Gen1 { get; }
	public int Gen2 { get; }
	public double GCPauseMs { get; }

	/// <summary>Methods compiled on the UI thread: first calls of code without precompiled (ReadyToRun or AOT) code.</summary>
	public long JitMethods { get; }
	public double JitMs { get; }

	/// <summary>Methods compiled on any thread, which includes the background recompilation of hot methods (tiering).</summary>
	public long AllThreadsJitMethods { get; }
	public double AllThreadsJitMs { get; }

	public double FrameP50Ms { get; }
	public double FrameP95Ms { get; }
	public double FrameMaxMs { get; }
	public int SlowFrames { get; }

	public long Binds => Rebinds + FirstBinds;
	public double RebindUs => Rebinds == 0 ? 0 : RebindMs * 1000 / Rebinds;
	public double RebindCpuUs => Rebinds == 0 ? 0 : RebindCpuMs * 1000 / Rebinds;
	public double CpuUsPerRow => Binds == 0 ? 0 : CpuMs * 1000 / Binds;
	public double BytesPerRow => Binds == 0 ? 0 : (double)AllocatedBytes / Binds;

	public static double TicksToMs(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;

	static double Percentile(double[] sorted, double p) =>
		sorted.Length == 0 ? 0 : sorted[Math.Min(sorted.Length - 1, (int)Math.Ceiling(p * sorted.Length) - 1)];
}

/// <summary>The CPU time of the calling thread, read straight from the C library, so that it is cheap enough to read per row.</summary>
static class ThreadCpuTime
{
#if ANDROID
	const int CLOCK_THREAD_CPUTIME_ID = 3;

	[StructLayout(LayoutKind.Sequential)]
	struct Timespec
	{
		public long Seconds;
		public long Nanoseconds;
	}

	[DllImport("libc")]
	static extern int clock_gettime(int clockId, out Timespec time);

	public static long Nanoseconds =>
		clock_gettime(CLOCK_THREAD_CPUTIME_ID, out var time) == 0 ? time.Seconds * 1_000_000_000 + time.Nanoseconds : -1;
#elif IOS || MACCATALYST
	const int CLOCK_THREAD_CPUTIME_ID = 16;

	[DllImport(ObjCRuntime.Constants.libSystemLibrary)]
	static extern ulong clock_gettime_nsec_np(int clockId);

	public static long Nanoseconds => (long)clock_gettime_nsec_np(CLOCK_THREAD_CPUTIME_ID);
#else
	public static long Nanoseconds => -1;
#endif
}
