using System;
using BenchmarkDotNet.Attributes;
using Microsoft.Maui.Animations;

namespace Microsoft.Maui.Benchmarks
{
	[MemoryDiagnoser]
	public class AnimationManagerBenchmarker
	{
		Animation[] _animations;
		AnimationManager _manager;
		AnimationManager _tickManager;
		BenchmarkTicker _ticker;

		[Params(1, 10, 100, 1_000, 10_000)]
		public int Count { get; set; }

		[GlobalSetup]
		public void Setup()
		{
			_animations = new Animation[Count];
			_manager = new AnimationManager(new BenchmarkTicker()) { AutoStartTicker = false };
			_ticker = new BenchmarkTicker();
			_tickManager = new AnimationManager(_ticker) { AutoStartTicker = false };
			for (int i = 0; i < Count; i++)
			{
				_animations[i] = new Animation { Duration = double.MaxValue };
				_tickManager.Add(_animations[i]);
			}
		}

		[Benchmark]
		public void AddAndRemove()
		{
			foreach (var animation in _animations)
				_manager.Add(animation);
			foreach (var animation in _animations)
				_manager.Remove(animation);
		}

		[Benchmark]
		public void Tick() => _ticker.Fire();

		[Benchmark]
		public void Finish()
		{
			foreach (var animation in _animations)
			{
				animation.Reset();
				_manager.Add(animation);
				animation.Update(1);
			}

			_manager.Ticker.Fire();
		}

		[GlobalCleanup]
		public void Cleanup()
		{
			_manager.Dispose();
			_tickManager.Dispose();
		}

		class BenchmarkTicker : ITicker
		{
			public bool IsRunning { get; private set; }
			public bool SystemEnabled => true;
			public int MaxFps { get; set; } = 60;
			public Action Fire { get; set; }
			public void Start() => IsRunning = true;
			public void Stop() => IsRunning = false;
		}
	}
}
