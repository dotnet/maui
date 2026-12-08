using System;
using System.Runtime.CompilerServices;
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

	[MemoryDiagnoser]
	public class WeakEventManagerSubscriptionBenchmarker
	{
		const string EventName = "TestEvent";
		readonly EventHandler _handler = new Subscriber().OnEvent;
		WeakEventManager _collectedHandlers;

		[Params(32, 512, 8192)]
		public int SubscriberCount { get; set; }

		[IterationSetup(Target = nameof(AddAfterCollection))]
		public void CollectSubscribers()
		{
			_collectedHandlers = new WeakEventManager();
			AddCollectableSubscribers(_collectedHandlers, SubscriberCount);
			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static void AddCollectableSubscribers(WeakEventManager manager, int count)
		{
			var subscribers = new Subscriber[count];
			for (int i = 0; i < count; i++)
			{
				subscribers[i] = new Subscriber();
				manager.AddEventHandler(new EventHandler(subscribers[i].OnEvent), EventName);
			}

			GC.KeepAlive(subscribers);
		}

		[Benchmark]
		public WeakEventManager AddLiveHandlers()
		{
			var manager = new WeakEventManager();
			for (int i = 0; i < SubscriberCount; i++)
				manager.AddEventHandler(_handler, EventName);
			return manager;
		}

		[Benchmark]
		public void AddAfterCollection()
		{
			for (int i = 0; i < SubscriberCount; i++)
				_collectedHandlers.AddEventHandler(_handler, EventName);
		}

		class Subscriber
		{
			public void OnEvent(object sender, EventArgs args) { }
		}
	}
}
