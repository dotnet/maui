using System.Buffers;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Maui.Controls.CollectionViewScrollBenchmark;

/// <summary>
/// Writes one JSON object per line: logged with the CVSCROLL tag on Android, and on iOS and Mac Catalyst written to
/// the console as "CVSCROLL {...}", which .NET for those platforms sends to NSLog (stderr, with NSLog's prefix).
/// Line types: env (once), pass (one per pass: cold, warmup or warm), summary (medians of the warm passes), done,
/// error.
/// </summary>
static class BenchmarkReport
{
	const string Tag = "CVSCROLL";

	static readonly JsonWriterOptions WriterOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

	/// <param name="startup">Counters after the first rows have been laid out; they include everything since the process started.</param>
	public static void Environment(BenchmarkOptions options, FrameScroller scroller, CollectionView collectionView, Snapshot startup) =>
		Write(options, "env", writer =>
		{
			var device = DeviceInfo.Current;
			writer.WriteString("platform", device.Platform.ToString());
			writer.WriteString("os", device.VersionString);
			writer.WriteString("model", $"{device.Manufacturer} {device.Model}");
			writer.WriteString("device_type", device.DeviceType.ToString());
			writer.WriteNumber("cores", System.Environment.ProcessorCount);
			writer.WriteString("runtime", Type.GetType("Mono.RuntimeStructs") is null ? "CoreCLR" : "Mono");
			writer.WriteString("framework", RuntimeInformation.FrameworkDescription);
			writer.WriteString("arch", RuntimeInformation.ProcessArchitecture.ToString());
			// Without compiled dynamic code (as on Mac Catalyst), code that isn't precompiled runs in the interpreter, and
			// the JIT counters count the methods the interpreter prepares.
			writer.WriteBoolean("dynamic_code_supported", RuntimeFeature.IsDynamicCodeSupported);
			writer.WriteBoolean("dynamic_code_compiled", RuntimeFeature.IsDynamicCodeCompiled);
			writer.WriteString("maui", typeof(CollectionView).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);
			writer.WriteString("native_view", scroller.NativeViewType);
			writer.WriteNumber("refresh_hz", Math.Round(scroller.RefreshRate, 2));
			writer.WriteNumber("density", DeviceDisplay.Current.MainDisplayInfo.Density);
			writer.WriteNumber("viewport_width", Math.Round(collectionView.Width, 1));
			writer.WriteNumber("viewport_height", Math.Round(collectionView.Height, 1));
			writer.WriteNumber("startup_rows", startup.RowsCreated);
			writer.WriteNumber("startup_first_bind_ms", Round(PassResult.TicksToMs(startup.FirstBindTicks)));
			writer.WriteNumber("startup_jit_methods", startup.JitMethods);
			writer.WriteNumber("startup_jit_ms", Round(startup.JitTime.TotalMilliseconds));
			writer.WriteNumber("startup_jit_methods_all_threads", startup.AllThreadsJitMethods);
			writer.WriteNumber("startup_jit_ms_all_threads", Round(startup.AllThreadsJitTime.TotalMilliseconds));
			writer.WriteNumber("startup_alloc_bytes", startup.AllocatedBytes);
			writer.WriteNumber("items", options.Items);
			writer.WriteNumber("warmup", options.Warmup);
			writer.WriteNumber("passes", options.Passes);
			writer.WriteNumber("frames", options.Frames);
			writer.WriteNumber("step", options.Step);
			writer.WriteNumber("settle_ms", options.SettleMs);
		});

	public static void Pass(BenchmarkOptions options, PassResult result) =>
		Write(options, "pass", writer =>
		{
			writer.WriteNumber("pass", result.Pass);
			writer.WriteString("kind", result.Kind);
			writer.WriteNumber("frames", result.Frames);
			writer.WriteNumber("wall_ms", Round(result.WallMs));
			writer.WriteNumber("cpu_ms", Round(result.CpuMs));
			writer.WriteNumber("binds", result.Binds);
			writer.WriteNumber("rebinds", result.Rebinds);
			writer.WriteNumber("rebind_ms", Round(result.RebindMs));
			writer.WriteNumber("rebind_cpu_ms", Round(result.RebindCpuMs));
			writer.WriteNumber("first_binds", result.FirstBinds);
			writer.WriteNumber("first_bind_ms", Round(result.FirstBindMs));
			writer.WriteNumber("rows_created", result.RowsCreated);
			writer.WriteNumber("alloc_bytes", result.AllocatedBytes);
			writer.WriteNumber("gen0", result.Gen0);
			writer.WriteNumber("gen1", result.Gen1);
			writer.WriteNumber("gen2", result.Gen2);
			writer.WriteNumber("gc_pause_ms", Round(result.GCPauseMs));
			writer.WriteNumber("jit_methods", result.JitMethods);
			writer.WriteNumber("jit_ms", Round(result.JitMs));
			writer.WriteNumber("jit_methods_all_threads", result.AllThreadsJitMethods);
			writer.WriteNumber("jit_ms_all_threads", Round(result.AllThreadsJitMs));
			writer.WriteNumber("frame_p50_ms", Round(result.FrameP50Ms));
			writer.WriteNumber("frame_p95_ms", Round(result.FrameP95Ms));
			writer.WriteNumber("frame_max_ms", Round(result.FrameMaxMs));
			writer.WriteNumber("slow_frames", result.SlowFrames);
			writer.WriteNumber("rebind_us", Round(result.RebindUs));
			writer.WriteNumber("rebind_cpu_us", Round(result.RebindCpuUs));
			writer.WriteNumber("cpu_us_per_row", Round(result.CpuUsPerRow));
			writer.WriteNumber("bytes_per_row", Round(result.BytesPerRow));
		});

	public static void Summary(BenchmarkOptions options, IReadOnlyList<PassResult> results) =>
		Write(options, "summary", writer =>
		{
			var warm = results.Where(result => result.Kind == "warm").ToList();
			writer.WriteNumber("warm_passes", warm.Count);
			writer.WriteNumber("rebind_us", Round(Median(warm, result => result.RebindUs)));
			writer.WriteNumber("rebind_cpu_us", Round(Median(warm, result => result.RebindCpuUs)));
			writer.WriteNumber("cpu_us_per_row", Round(Median(warm, result => result.CpuUsPerRow)));
			writer.WriteNumber("bytes_per_row", Round(Median(warm, result => result.BytesPerRow)));
			writer.WriteNumber("cpu_ms", Round(Median(warm, result => result.CpuMs)));
			writer.WriteNumber("wall_ms", Round(Median(warm, result => result.WallMs)));
			writer.WriteNumber("binds", Median(warm, result => result.Binds));
			if (results.FirstOrDefault(result => result.Kind == "cold") is { } cold)
			{
				writer.WriteNumber("cold_rebind_us", Round(cold.RebindUs));
				writer.WriteNumber("cold_cpu_ms", Round(cold.CpuMs));
				writer.WriteNumber("cold_jit_methods", cold.JitMethods);
				writer.WriteNumber("cold_jit_ms", Round(cold.JitMs));
			}
		});

	public static void Done(BenchmarkOptions options) => Write(options, "done", _ => { });

	public static void Error(Exception exception) =>
		Write(BenchmarkOptions.Current, "error", writer => writer.WriteString("message", exception.ToString()));

	static void Write(BenchmarkOptions options, string type, Action<Utf8JsonWriter> body)
	{
		var buffer = new ArrayBufferWriter<byte>();
		using (var writer = new Utf8JsonWriter(buffer, WriterOptions))
		{
			writer.WriteStartObject();
			writer.WriteString("type", type);
			writer.WriteString("variant", options.Variant);
			writer.WriteString("launch", options.Launch);
			body(writer);
			writer.WriteEndObject();
		}

		var line = Encoding.UTF8.GetString(buffer.WrittenSpan);
#if ANDROID
		Android.Util.Log.Info(Tag, line);
#else
		Console.WriteLine($"{Tag} {line}");
#endif
	}

	static double Round(double value) => double.IsFinite(value) ? Math.Round(value, 3) : -1;

	static double Median(IReadOnlyList<PassResult> results, Func<PassResult, double> selector)
	{
		if (results.Count == 0)
			return 0;

		var values = results.Select(selector).Order().ToArray();
		var middle = values.Length / 2;
		return values.Length % 2 == 1 ? values[middle] : (values[middle - 1] + values[middle]) / 2;
	}
}
