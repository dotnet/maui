using System;
using BenchmarkDotNet.Attributes;

namespace Microsoft.Maui.Benchmarks
{
	[MemoryDiagnoser]
	public class WeakEventManagerBenchmarker
	{
		const string EventName = "TestEvent";

		readonly WeakEventManager _oneHandler = new();
		readonly WeakEventManager _fiveHandlers = new();
		readonly WeakEventManager _noHandlers = new();
		readonly Subscriber[] _subscribers = new Subscriber[5];

		[GlobalSetup]
		public void Setup()
		{
			for (int i = 0; i < _subscribers.Length; i++)
			{
				_subscribers[i] = new Subscriber();
				_fiveHandlers.AddEventHandler(new EventHandler(_subscribers[i].OnEvent), EventName);
			}

			_oneHandler.AddEventHandler(new EventHandler(_subscribers[0].OnEvent), EventName);
		}

		[Benchmark]
		public void RaiseNoHandlers() => _noHandlers.HandleEvent(this, EventArgs.Empty, EventName);

		[Benchmark]
		public void RaiseOneHandler() => _oneHandler.HandleEvent(this, EventArgs.Empty, EventName);

		[Benchmark]
		public void RaiseFiveHandlers() => _fiveHandlers.HandleEvent(this, EventArgs.Empty, EventName);

		class Subscriber
		{
			public int Count;

			public void OnEvent(object sender, EventArgs e) => Count++;
		}
	}
}
