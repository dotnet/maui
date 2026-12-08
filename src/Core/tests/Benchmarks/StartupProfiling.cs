using System;
using System.Diagnostics;
using System.Diagnostics.Tracing;
using System.Globalization;
using System.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Hosting;

namespace Microsoft.Maui.Handlers.Benchmarks
{
	internal static class StartupProfiling
	{
		internal static void Run(string[] args)
		{
			if (args.Length != 4 ||
				!Enum.TryParse<MauiAppStartupScenario>(args[1], out var scenario) ||
				!Enum.IsDefined(scenario) ||
				!int.TryParse(args[2], out var iterations) || iterations < 1 ||
				!int.TryParse(args[3], out var holdSeconds) || holdSeconds < 0)
			{
				throw new ArgumentException(
					"Usage: --startup-profile <Empty|Defaults|Controls|ControlsWithFonts|ControlsWithLogging|ControlsWithAspire> <iterations >= 1> <holdSeconds >= 0>");
			}

			MauiAppStartup.ConfigureRuntime(scenario);
			var previousDispatcher = DispatcherProvider.Current;
			DispatcherProvider.SetCurrent(new BindablePropertyLegacyBenchmarker.InlineDispatcherProvider());
			var events = StartupEvents.Log;
			var measurements = new Measurement[iterations, 5];
			var descriptors = 0;
			MauiApp app = null;
			try
			{
				for (int iteration = 0; iteration < iterations; iteration++)
				{
					var measurement = Begin(events, "CreateBuilder", iteration);
					var builder = MauiAppStartup.CreateBuilder(scenario);
					End(events, ref measurement, "CreateBuilder", iteration);
					measurements[iteration, 0] = measurement;

					measurement = Begin(events, "Configure", iteration);
					MauiAppStartup.Configure(builder, scenario);
					End(events, ref measurement, "Configure", iteration);
					measurements[iteration, 1] = measurement;
					descriptors = builder.Services.Count;

					measurement = Begin(events, "Build", iteration);
					app = builder.Build();
					End(events, ref measurement, "Build", iteration);
					measurements[iteration, 2] = measurement;

					measurement = Begin(events, "ResolveApplication", iteration);
					var application = app.Services.GetRequiredService<IApplication>();
					End(events, ref measurement, "ResolveApplication", iteration);
					measurements[iteration, 3] = measurement;
					GC.KeepAlive(application);

					// Keep only the final app alive for the optional retained-heap snapshot.
					if (iteration == iterations - 1 && holdSeconds > 0)
					{
						Console.WriteLine($"READY pid={Environment.ProcessId}; holding one built app for {holdSeconds}s");
						Thread.Sleep(TimeSpan.FromSeconds(holdSeconds));
						GC.KeepAlive(app);
					}

					measurement = Begin(events, "Dispose", iteration);
					app.Dispose();
					End(events, ref measurement, "Dispose", iteration);
					measurements[iteration, 4] = measurement;
					app = null;
				}

				Print(measurements, iterations, scenario, descriptors);
			}
			finally
			{
				app?.Dispose();
				DispatcherProvider.SetCurrent(previousDispatcher);
			}
		}

		static Measurement Begin(StartupEvents events, string phase, int iteration)
		{
			events.PhaseStart(phase, iteration);
			return new Measurement
			{
				AllocatedBytes = GC.GetAllocatedBytesForCurrentThread(),
				Ticks = Stopwatch.GetTimestamp()
			};
		}

		static void End(StartupEvents events, ref Measurement measurement, string phase, int iteration)
		{
			measurement.Ticks = Stopwatch.GetTimestamp() - measurement.Ticks;
			measurement.AllocatedBytes = GC.GetAllocatedBytesForCurrentThread() - measurement.AllocatedBytes;
			events.PhaseStop(phase, iteration);
		}

		static void Print(Measurement[,] measurements, int iterations, MauiAppStartupScenario scenario, int descriptors)
		{
			Console.WriteLine($"scenario={scenario}; descriptorsBeforeBuild={descriptors}; iterations={iterations}");
			Console.WriteLine("iteration,phase,elapsed_us,thread_allocated_bytes");
			string[] phases = { "CreateBuilder", "Configure", "Build", "ResolveApplication", "Dispose" };
			for (int iteration = 0; iteration < iterations; iteration++)
			{
				for (int phase = 0; phase < phases.Length; phase++)
				{
					var measurement = measurements[iteration, phase];
					if (measurement.Ticks != 0)
					{
						double microseconds = measurement.Ticks * 1_000_000.0 / Stopwatch.Frequency;
						Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
							$"{iteration},{phases[phase]},{microseconds:F3},{measurement.AllocatedBytes}"));
					}
				}
			}
		}

		struct Measurement
		{
			internal long Ticks;
			internal long AllocatedBytes;
		}
	}

	[EventSource(Name = "Microsoft-Maui-Startup-Profiling")]
	internal sealed class StartupEvents : EventSource
	{
		internal static readonly StartupEvents Log = new();

		[Event(1, Level = EventLevel.Informational, Opcode = EventOpcode.Start, ActivityOptions = EventActivityOptions.Disable)]
		public void PhaseStart(string phase, int iteration)
		{
			if (IsEnabled())
				WriteEvent(1, phase, iteration);
		}

		[Event(2, Level = EventLevel.Informational, Opcode = EventOpcode.Stop, ActivityOptions = EventActivityOptions.Disable)]
		public void PhaseStop(string phase, int iteration)
		{
			if (IsEnabled())
				WriteEvent(2, phase, iteration);
		}
	}
}
