using System;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Engines;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls.Hosting;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Storage;

namespace Microsoft.Maui.Handlers.Benchmarks
{
	public enum MauiAppStartupScenario
	{
		Empty,
		Defaults,
		Controls,
		ControlsWithFonts,
		ControlsWithLogging,
		ControlsWithAspire,
		ControlsWithServiceOverride
	}

	// Each cold measurement is the first construction in a fresh process, not merely a fresh container.
	[SimpleJob(RunStrategy.ColdStart, launchCount: 10, warmupCount: 0, iterationCount: 1, invocationCount: 1, id: "FirstConstruction")]
	[SimpleJob(RunStrategy.Monitoring, launchCount: 1, warmupCount: 5, iterationCount: 20, invocationCount: 1, id: "WarmedConstruction")]
	[MemoryDiagnoser]
	public class MauiAppStartupBenchmarker
	{
		MauiApp _app;
		IDispatcherProvider _previousDispatcher;

		[ParamsAllValues]
		public MauiAppStartupScenario Scenario { get; set; }

		[GlobalSetup]
		public void Setup()
		{
			MauiAppStartup.ConfigureRuntime(Scenario);
			_previousDispatcher = DispatcherProvider.Current;
			DispatcherProvider.SetCurrent(new BindablePropertyLegacyBenchmarker.InlineDispatcherProvider());
		}

		[Benchmark]
		public IApplication CreateAndResolveApplication()
		{
			var builder = MauiAppStartup.CreateBuilder(Scenario);
			MauiAppStartup.Configure(builder, Scenario);
			_app = builder.Build();
			return _app.Services.GetRequiredService<IApplication>();
		}

		[IterationCleanup]
		public void DisposeApp()
		{
			_app?.Dispose();
			_app = null;
		}

		[GlobalCleanup]
		public void Cleanup() => DispatcherProvider.SetCurrent(_previousDispatcher);
	}

	[MemoryDiagnoser]
	public class MauiAppStartupPhaseBenchmarker
	{
		const int BatchSize = 64;
		readonly MauiAppBuilder[] _builders = new MauiAppBuilder[BatchSize];
		readonly MauiApp[] _apps = new MauiApp[BatchSize];
		readonly ServiceProvider[] _providers = new ServiceProvider[BatchSize];
		IDispatcherProvider _previousDispatcher;

		[Params(MauiAppStartupScenario.ControlsWithFonts, MauiAppStartupScenario.ControlsWithServiceOverride)]
		public MauiAppStartupScenario Scenario { get; set; }

		[GlobalSetup]
		public void Setup()
		{
			MauiAppStartup.ConfigureRuntime(Scenario);
			_previousDispatcher = DispatcherProvider.Current;
			DispatcherProvider.SetCurrent(new BindablePropertyLegacyBenchmarker.InlineDispatcherProvider());
		}

		[IterationSetup(Target = nameof(RegisterControls))]
		public void SetupRegistration()
		{
			for (int i = 0; i < BatchSize; i++)
				_builders[i] = MauiApp.CreateBuilder();
		}

		[IterationSetup(Targets = new[] { nameof(Build), nameof(BuildServiceProvider) })]
		public void SetupBuild()
		{
			for (int i = 0; i < BatchSize; i++)
			{
				_builders[i] = MauiAppStartup.CreateBuilder(Scenario);
				MauiAppStartup.Configure(_builders[i], Scenario);
			}
		}

		[IterationSetup(Target = nameof(ResolveApplication))]
		public void SetupResolution()
		{
			SetupBuild();
			for (int i = 0; i < BatchSize; i++)
				_apps[i] = _builders[i].Build();
		}

		[Benchmark(OperationsPerInvoke = BatchSize)]
		public void CreateBuilder()
		{
			for (int i = 0; i < BatchSize; i++)
				_builders[i] = MauiApp.CreateBuilder();
		}

		[Benchmark(OperationsPerInvoke = BatchSize)]
		public void RegisterControls()
		{
			for (int i = 0; i < BatchSize; i++)
				_builders[i].UseMauiApp<ApplicationStub>();
		}

		// Lower bound: no MauiApp construction, default logging, or IMauiInitializeService execution.
		[Benchmark(OperationsPerInvoke = BatchSize)]
		public void BuildServiceProvider()
		{
			for (int i = 0; i < BatchSize; i++)
				_providers[i] = _builders[i].Services.BuildServiceProvider();
		}

		[Benchmark(OperationsPerInvoke = BatchSize)]
		public void Build()
		{
			for (int i = 0; i < BatchSize; i++)
				_apps[i] = _builders[i].Build();
		}

		[Benchmark(OperationsPerInvoke = BatchSize)]
		public void ResolveApplication()
		{
			for (int i = 0; i < BatchSize; i++)
				_ = _apps[i].Services.GetRequiredService<IApplication>();
		}

		[IterationCleanup]
		public void DisposeApp()
		{
			for (int i = BatchSize - 1; i >= 0; i--)
			{
				_apps[i]?.Dispose();
				_apps[i] = null;
				_providers[i]?.Dispose();
				_providers[i] = null;
				_builders[i] = null;
			}
		}

		[GlobalCleanup]
		public void Cleanup() => DispatcherProvider.SetCurrent(_previousDispatcher);
	}

	internal static class MauiAppStartup
	{
		internal static void ConfigureRuntime(MauiAppStartupScenario scenario)
		{
			AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.EnableMauiAspire",
				scenario == MauiAppStartupScenario.ControlsWithAspire);
			AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.IsHotReloadEnabled", false);
		}

		internal static MauiAppBuilder CreateBuilder(MauiAppStartupScenario scenario) =>
			MauiApp.CreateBuilder(useDefaults: scenario != MauiAppStartupScenario.Empty);

		internal static void Configure(MauiAppBuilder builder, MauiAppStartupScenario scenario)
		{
			if (scenario >= MauiAppStartupScenario.Controls)
				builder.UseMauiApp<ApplicationStub>();
			else
				builder.Services.AddSingleton<IApplication, ApplicationStub>();

			if (scenario == MauiAppStartupScenario.ControlsWithFonts)
			{
				builder.ConfigureFonts(static fonts =>
				{
					fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
					fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
				});
			}

			if (scenario == MauiAppStartupScenario.ControlsWithLogging)
				builder.Services.AddLogging();

			if (scenario == MauiAppStartupScenario.ControlsWithServiceOverride)
				builder.Services.AddSingleton<IPreferences>(new StartupPreferences());
		}

		sealed class StartupPreferences : IPreferences
		{
			public bool ContainsKey(string key, string sharedName = null) => false;
			public void Remove(string key, string sharedName = null) { }
			public void Clear(string sharedName = null) { }
			public void Set<T>(string key, T value, string sharedName = null) { }
			public T Get<T>(string key, T defaultValue, string sharedName = null) => defaultValue;
		}
	}
}
