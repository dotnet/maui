#nullable enable
using System;
using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Xunit;

namespace Microsoft.Maui.UnitTests
{
	public class WeakEventManagerTests : INotifyPropertyChanged
	{
		static int s_count;
		readonly WeakEventManager _propertyChangedWeakEventManager = new WeakEventManager();

		static void Handler(object? sender, EventArgs eventArgs)
		{
			s_count++;
		}

		internal class TestSource
		{
			public int Count = 0;
			public TestEventSource EventSource { get; set; }
			public TestSource()
			{
				EventSource = new TestEventSource();
				EventSource.TestEvent += EventSource_TestEvent;
			}
			public void Clean()
			{
				EventSource.TestEvent -= EventSource_TestEvent;
			}

			public void Fire()
			{
				EventSource.FireTestEvent();
			}


			void EventSource_TestEvent(object? sender, EventArgs e)
			{
				Count++;
			}
		}

		internal class TestEventSource
		{
			readonly WeakEventManager _weakEventManager;
			readonly bool _unwrapExceptions;

			public TestEventSource(bool unwrapExceptions = false)
			{
				_weakEventManager = new WeakEventManager();
				_unwrapExceptions = unwrapExceptions;
			}

			public void FireTestEvent()
			{
				OnTestEvent();
			}

			internal event EventHandler TestEvent
			{
				add { _weakEventManager.AddEventHandler(value); }
				remove { _weakEventManager.RemoveEventHandler(value); }
			}

			void OnTestEvent()
			{
				if (_unwrapExceptions)
					_weakEventManager.HandleEventWithoutWrapping(this, EventArgs.Empty, nameof(TestEvent));
				else
					_weakEventManager.HandleEvent(this, EventArgs.Empty, nameof(TestEvent));
			}

			public int EventHandlerCount
			{
				get
				{
					// Access private members:
					// Dictionary<string, SubscriptionList> eventHandlers = WeakEventManager._eventHandlers;
					var flags = BindingFlags.NonPublic | BindingFlags.Instance;
					var eventHandlers = _weakEventManager.GetType().GetField("_eventHandlers", flags)?.GetValue(_weakEventManager) as IDictionary;
					Assert.NotNull(eventHandlers);
					return eventHandlers.Values.Cast<IList>().Sum(l => l.Count);
				}
			}
		}

		internal class TestSubscriber
		{
			public void Subscribe(TestEventSource source)
			{
				source.TestEvent += SourceOnTestEvent;
			}

			public void Unsubscribe(TestEventSource source)
			{
				source.TestEvent -= SourceOnTestEvent;
			}

			void SourceOnTestEvent(object? sender, EventArgs eventArgs)
			{
				throw new Exception("Fail");
			}
		}

		public event PropertyChangedEventHandler? PropertyChanged
		{
			add => _propertyChangedWeakEventManager.AddEventHandler(value);
			remove => _propertyChangedWeakEventManager.RemoveEventHandler(value);
		}

		[Fact]
		public void AddHandlerWithEmptyEventNameThrowsException()
		{
			var wem = new WeakEventManager();
			Assert.Throws<ArgumentNullException>(() => wem.AddEventHandler((EventHandler)((sender, args) => { }), ""));
		}

		[Fact]
		public void AddHandlerWithNullEventHandlerThrowsException()
		{
			var wem = new WeakEventManager();
			Assert.Throws<ArgumentNullException>(() => wem.AddEventHandler((Delegate?)null, "test"));
		}

		[Fact]
		public void AddHandlerWithNullEventNameThrowsException()
		{
			var wem = new WeakEventManager();
#pragma warning disable CS8625 // Cannot convert null literal to non-nullable reference type.
			Assert.Throws<ArgumentNullException>(() => wem.AddEventHandler((EventHandler)((sender, args) => { }), null));
#pragma warning restore CS8625 // Cannot convert null literal to non-nullable reference type.
		}

		[Fact]
		public void CanRemoveEventHandler()
		{
			var source = new TestSource();
			int beforeRun = source.Count;
			source.Fire();

			Assert.True(source.Count == 1);
			source.Clean();
			source.Fire();
			Assert.True(source.Count == 1);
		}

		[Fact]
		public void CanRemoveStaticEventHandler()
		{
			int beforeRun = s_count;

			var source = new TestEventSource();
			source.TestEvent += Handler;
			source.TestEvent -= Handler;

			source.FireTestEvent();

			Assert.True(s_count == beforeRun);
		}

		[Fact]
		public void EventHandlerCalled()
		{
			var called = false;

			var source = new TestEventSource();
			source.TestEvent += (sender, args) => { called = true; };

			source.FireTestEvent();

			Assert.True(called);
		}

		[Fact]
		public void FiringEventWithoutHandlerShouldNotThrow()
		{
			var source = new TestEventSource();
			source.FireTestEvent();
		}

		[Fact]
		public void MultipleHandlersCalled()
		{
			var called1 = false;
			var called2 = false;

			var source = new TestEventSource();
			source.TestEvent += (sender, args) => { called1 = true; };
			source.TestEvent += (sender, args) => { called2 = true; };
			source.FireTestEvent();

			Assert.True(called1 && called2);
		}

		[Fact]
		public void RemoveHandlerWithEmptyEventNameThrowsException()
		{
			var wem = new WeakEventManager();
			Assert.Throws<ArgumentNullException>(() => wem.RemoveEventHandler((EventHandler)((sender, args) => { }), ""));
		}

		[Fact]
		public void RemoveHandlerWithNullEventHandlerThrowsException()
		{
			var wem = new WeakEventManager();
			Assert.Throws<ArgumentNullException>(() => wem.RemoveEventHandler((Delegate?)null, "test"));
		}

		[Fact]
		public void RemoveHandlerWithNullEventNameThrowsException()
		{
			var wem = new WeakEventManager();
#pragma warning disable CS8625 // Cannot convert null literal to non-nullable reference type.
			Assert.Throws<ArgumentNullException>(() => wem.RemoveEventHandler((EventHandler)((sender, args) => { }), null));
#pragma warning restore CS8625 // Cannot convert null literal to non-nullable reference type.
		}

		[Fact]
		public void RemovingNonExistentHandlersShouldNotThrow()
		{
			var wem = new WeakEventManager();
			wem.RemoveEventHandler((EventHandler)((sender, args) => { }), "fake");
			wem.RemoveEventHandler((Action<object?, EventArgs>)Handler, "alsofake");
		}

		[Fact]
		public void RemoveHandlerWithMultipleSubscriptionsRemovesOne()
		{
			int beforeRun = s_count;

			var source = new TestEventSource();
			source.TestEvent += Handler;
			source.TestEvent += Handler;
			source.TestEvent -= Handler;

			source.FireTestEvent();

			Assert.Equal(beforeRun + 1, s_count);
		}

		[Fact]
		public void StaticHandlerShouldRun()
		{
			int beforeRun = s_count;

			var source = new TestEventSource();
			source.TestEvent += Handler;

			source.FireTestEvent();

			Assert.True(s_count > beforeRun);
		}

		[Fact]
		public void VerifySubscriberCanBeCollected_FireEvent()
		{
			WeakReference? wr = null;
			var source = new TestEventSource();
			new Action(() =>
			{
				var ts = new TestSubscriber();
				wr = new WeakReference(ts);
				ts.Subscribe(source);
			})();

			GC.Collect();
			GC.WaitForPendingFinalizers();

			Assert.NotNull(wr);
			Assert.False(wr?.IsAlive);

			// The handler for this calls Assert.Fail, so if the subscriber has not been collected
			// the handler will be called and the test will fail
			source.FireTestEvent();
			Assert.Equal(0, source.EventHandlerCount);
		}

		[Fact]
		public void AddingHandlersBoundsCollectedSubscriptions()
		{
			var source = new TestEventSource();

			for (int batch = 0; batch < 6; batch++)
			{
				var references = SubscribeCollectableHandlers(source);
				Assert.True(source.EventHandlerCount >= references.Length);

				GC.Collect();
				GC.WaitForPendingFinalizers();
				GC.Collect();

				Assert.All(references, reference => Assert.False(reference.IsAlive));
				Assert.InRange(source.EventHandlerCount, 1, 64);
			}

			GC.KeepAlive(source);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void SubscriptionRemovalDoesNotPostponeCollectedSubscriptionCleanup(bool raiseEvent)
		{
			var source = new TestEventSource();
			AddLiveHandlers(source, removeHandlers: !raiseEvent);

			if (raiseEvent)
			{
				GC.Collect();
				GC.WaitForPendingFinalizers();
				GC.Collect();
				source.FireTestEvent();
			}

			Assert.Equal(0, source.EventHandlerCount);

			for (int batch = 0; batch < 6; batch++)
			{
				var references = SubscribeCollectableHandlers(source);
				GC.Collect();
				GC.WaitForPendingFinalizers();
				GC.Collect();

				Assert.All(references, reference => Assert.False(reference.IsAlive));
				Assert.InRange(source.EventHandlerCount, 1, 64);
			}

			GC.KeepAlive(source);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference[] SubscribeCollectableHandlers(TestEventSource source)
		{
			var subscribers = new TestSubscriber[16];
			var references = new WeakReference[subscribers.Length];
			for (int i = 0; i < subscribers.Length; i++)
			{
				subscribers[i] = new TestSubscriber();
				subscribers[i].Subscribe(source);
				references[i] = new WeakReference(subscribers[i]);
			}

			GC.KeepAlive(subscribers);
			return references;
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static void AddLiveHandlers(TestEventSource source, bool removeHandlers)
		{
			var subscribers = new TestSubscriber[1024];
			for (int i = 0; i < subscribers.Length; i++)
			{
				subscribers[i] = new TestSubscriber();
				subscribers[i].Subscribe(source);
			}

			Assert.Equal(subscribers.Length, source.EventHandlerCount);

			if (removeHandlers)
			{
				foreach (var subscriber in subscribers)
					subscriber.Unsubscribe(source);

				Assert.Equal(0, source.EventHandlerCount);
			}

			GC.KeepAlive(subscribers);
		}

		[Fact]
		public void AddingHandlersPreservesLiveStaticAndDuplicateSubscriptions()
		{
			var source = new TestEventSource();
			var calls = new System.Collections.Generic.List<int>();
			EventHandler first = (_, _) => calls.Add(1);
			EventHandler second = (_, _) => calls.Add(2);
			source.TestEvent += first;
			source.TestEvent += Handler;
			source.TestEvent += second;
			source.TestEvent += first;

			for (int batch = 0; batch < 8; batch++)
			{
				var references = SubscribeCollectableHandlers(source);
				GC.Collect();
				GC.WaitForPendingFinalizers();
				GC.Collect();
				Assert.All(references, reference => Assert.False(reference.IsAlive));
			}

			source.TestEvent -= first;
			int beforeRun = s_count;
			source.FireTestEvent();

			Assert.Equal(new[] { 1, 2 }, calls);
			Assert.Equal(beforeRun + 1, s_count);
			Assert.Equal(3, source.EventHandlerCount);
			GC.KeepAlive(first);
			GC.KeepAlive(second);
			GC.KeepAlive(source);
		}

		[Fact]
		public void VerifySubscriberCanBeCollected_Unsubscribe()
		{
			WeakReference? wr = null;
			var source = new TestEventSource();
			new Action(() =>
			{
				var ts = new TestSubscriber();
				wr = new WeakReference(ts);
				ts.Subscribe(source);
			})();

			GC.Collect();
			GC.WaitForPendingFinalizers();
			new TestSubscriber().Unsubscribe(source);

			Assert.NotNull(wr);
			Assert.False(wr?.IsAlive);
			Assert.Equal(0, source.EventHandlerCount);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void PublicHandleEventWrapsSubscriberException(bool handlerThrowsTargetInvocationException)
		{
			var source = new TestEventSource();
			var inner = new InvalidOperationException(ThrowingSubscriber.Message);
			Exception expected = handlerThrowsTargetInvocationException ? new TargetInvocationException(inner) : inner;
			EventHandler handler = (sender, args) => throw expected;
			source.TestEvent += handler;

			var wrapper = Assert.Throws<TargetInvocationException>(source.FireTestEvent);

			Assert.Same(expected, wrapper.InnerException);
			GC.KeepAlive(handler);
		}

		[Fact]
		public void HandlerExceptionIsNotWrapped()
		{
			var source = new TestEventSource(unwrapExceptions: true);
			var subscriber = new ThrowingSubscriber();
			source.TestEvent += subscriber.OnEvent;

			var exception = Assert.Throws<InvalidOperationException>(source.FireTestEvent);

			Assert.Equal(ThrowingSubscriber.Message, exception.Message);
			Assert.Equal(1, subscriber.CallCount);
			Assert.Contains(nameof(ThrowingSubscriber.OnEvent), exception.StackTrace, StringComparison.Ordinal);
		}

		[Fact]
		public void StaticHandlerExceptionIsNotWrapped()
		{
			var source = new TestEventSource(unwrapExceptions: true);
			source.TestEvent += ThrowingSubscriber.OnStaticEvent;

			var exception = Assert.Throws<InvalidOperationException>(source.FireTestEvent);

			Assert.Equal(ThrowingSubscriber.Message, exception.Message);
		}

		[Fact]
		public void ThrowingHandlerStopsDispatchUntilRemoved()
		{
			var source = new TestEventSource(unwrapExceptions: true);
			var subscriber = new ThrowingSubscriber();
			var laterCalls = 0;
			EventHandler laterHandler = (sender, args) => laterCalls++;
			source.TestEvent += subscriber.OnEvent;
			source.TestEvent += laterHandler;

			Assert.Throws<InvalidOperationException>(source.FireTestEvent);
			Assert.Equal(0, laterCalls);

			source.TestEvent -= subscriber.OnEvent;
			source.FireTestEvent();
			Assert.Equal(1, laterCalls);
			GC.KeepAlive(laterHandler);
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void HandlerTargetInvocationExceptionIsNotUnwrapped(bool hasInnerException)
		{
			var source = new TestEventSource(unwrapExceptions: true);
			var thrown = new TargetInvocationException(hasInnerException ? new InvalidOperationException(ThrowingSubscriber.Message) : null);
			EventHandler handler = (sender, args) => throw thrown;
			source.TestEvent += handler;

			Assert.Same(thrown, Assert.Throws<TargetInvocationException>(source.FireTestEvent));
			GC.KeepAlive(handler);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void NetStandard20HandlerExceptionPreservesIdentityAndStackTrace(bool throwsTargetInvocationException)
		{
			using var source = new NetStandard20WeakEventSource();
			var inner = new InvalidOperationException(ThrowingSubscriber.Message);
			Exception expected = throwsTargetInvocationException ? new TargetInvocationException(inner) : inner;
			var subscriber = new ThrowingSubscriber(expected);
			source.Add(subscriber.OnEvent);

			var exception = Assert.Throws(expected.GetType(), source.Raise);

			Assert.Same(expected, exception);
			Assert.Contains(nameof(ThrowingSubscriber.OnEvent), exception.StackTrace, StringComparison.Ordinal);
			Assert.Equal(1, subscriber.CallCount);
			GC.KeepAlive(subscriber);
		}

		[Fact]
		public void ThrowingHandlerCanBeCollected()
		{
			var source = new TestEventSource(unwrapExceptions: true);
			var reference = SubscribeAndThrow(source);

			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();

			Assert.False(reference.IsAlive);
			source.FireTestEvent();
			Assert.Equal(0, source.EventHandlerCount);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference SubscribeAndThrow(TestEventSource source)
		{
			var subscriber = new ThrowingSubscriber();
			source.TestEvent += subscriber.OnEvent;
			Assert.Throws<InvalidOperationException>(source.FireTestEvent);
			return new WeakReference(subscriber);
		}

		class ThrowingSubscriber
		{
			public const string Message = "thrown by the subscriber";

			public int CallCount { get; private set; }

			readonly Exception? _exception;

			public ThrowingSubscriber(Exception? exception = null)
			{
				_exception = exception;
			}

			public void OnEvent(object? sender, EventArgs args)
			{
				CallCount++;
				throw _exception ?? new InvalidOperationException(Message);
			}

			public static void OnStaticEvent(object? sender, EventArgs args) =>
				throw new InvalidOperationException(Message);
		}

		sealed class NetStandard20WeakEventSource : IDisposable
		{
			const string EventName = "TestEvent";
			readonly AssemblyLoadContext _loadContext;
			readonly Action<Delegate, string> _addEventHandler;
			readonly Action<object?, object?, string> _handleEventWithoutWrapping;

			public NetStandard20WeakEventSource()
			{
				_loadContext = new AssemblyLoadContext("WeakEventManager.NetStandard20", isCollectible: true);
				using var stream = typeof(WeakEventManagerTests).Assembly.GetManifestResourceStream("NetStandard20.Microsoft.Maui.dll");
				Assert.NotNull(stream);
				var assembly = _loadContext.LoadFromStream(stream);
				Assert.Equal(
					".NETStandard,Version=v2.0",
					assembly.GetCustomAttribute<TargetFrameworkAttribute>()?.FrameworkName);
				var managerType = assembly.GetType("Microsoft.Maui.WeakEventManager", throwOnError: true)!;
				var manager = Activator.CreateInstance(managerType)!;
				_addEventHandler = (Action<Delegate, string>)managerType
					.GetMethod("AddEventHandler", new[] { typeof(Delegate), typeof(string) })!
					.CreateDelegate(typeof(Action<Delegate, string>), manager);
				_handleEventWithoutWrapping = (Action<object?, object?, string>)managerType
					.GetMethod("HandleEventWithoutWrapping", BindingFlags.Instance | BindingFlags.NonPublic)!
					.CreateDelegate(typeof(Action<object?, object?, string>), manager);
			}

			public void Add(EventHandler handler)
				=> _addEventHandler(handler, EventName);

			public void Raise()
				=> _handleEventWithoutWrapping(this, EventArgs.Empty, EventName);

			public void Dispose()
				=> _loadContext.Unload();
		}

		[Fact]
		public void HandlersChangedDuringRaiseOnlyAffectLaterRaises()
		{
			var wem = new WeakEventManager();
			var calls = new System.Collections.Generic.List<string>();
			EventHandler? second = null;
			EventHandler added = (s, e) => calls.Add("added");
			EventHandler first = (s, e) =>
			{
				calls.Add("first");
				wem.RemoveEventHandler(second, "Test");
				wem.AddEventHandler(added, "Test");
			};
			second = (s, e) => calls.Add("second");
			wem.AddEventHandler(first, "Test");
			wem.AddEventHandler(second, "Test");

			wem.HandleEvent(this, EventArgs.Empty, "Test");
			Assert.Equal(new[] { "first", "second" }, calls);

			calls.Clear();
			wem.RemoveEventHandler(first, "Test");
			wem.HandleEvent(this, EventArgs.Empty, "Test");
			Assert.Equal(new[] { "added" }, calls);
		}

		[Fact]
		public void CollectedSubscribersAreRemovedAndOthersStillRaisedInOrder()
		{
			var source = new TestEventSource();
			var calls = new System.Collections.Generic.List<int>();
			EventHandler h1 = (s, e) => calls.Add(1);
			EventHandler h3 = (s, e) => calls.Add(3);

			source.TestEvent += h1;
			new Action(() => new TestSubscriber().Subscribe(source))();
			source.TestEvent += h3;
			source.TestEvent += Handler;
			new Action(() => new TestSubscriber().Subscribe(source))();

			GC.Collect();
			GC.WaitForPendingFinalizers();

			int beforeRun = s_count;
			source.FireTestEvent();

			Assert.Equal(new[] { 1, 3 }, calls);
			Assert.True(s_count > beforeRun);
			Assert.Equal(3, source.EventHandlerCount);
			GC.KeepAlive(h1);
			GC.KeepAlive(h3);
		}

		[Fact]
		public void HandlerExceptionPropagatesAndDoesNotKeepSubscribersAlive()
		{
			var source = new TestEventSource();
			WeakReference? wr = null;
			new Action(() =>
			{
				var ts = new TestSubscriber();
				wr = new WeakReference(ts);
				ts.Subscribe(source);
				Assert.IsType<Exception>(Assert.Throws<TargetInvocationException>(source.FireTestEvent).InnerException);
			})();

			GC.Collect();
			GC.WaitForPendingFinalizers();

			Assert.False(wr?.IsAlive);
		}

		[Fact]
		public void VerifyPropertyChanged()
		{
			//Arrange
			PropertyChanged += HandleDelegateTest;
			bool didEventFire = false;

			void HandleDelegateTest(object? sender, PropertyChangedEventArgs e)
			{
				Assert.NotNull(sender);
				Assert.Equal(this.GetType(), sender?.GetType());

				Assert.NotNull(e);

				didEventFire = true;
				PropertyChanged -= HandleDelegateTest;
			}

			//Act
			_propertyChangedWeakEventManager.HandleEvent(this, new PropertyChangedEventArgs("Test"), nameof(PropertyChanged));

			//Assert
			Assert.True(didEventFire);
		}

		[Fact]
		public void TypedOverloadsAddRaiseAndRemoveHandlers()
		{
			var wem = new WeakEventManager();
			int eventHandlerCount = 0, collectionChangedCount = 0, propertyChangedCount = 0;
			EventHandler eventHandler = (s, e) => eventHandlerCount++;
			NotifyCollectionChangedEventHandler collectionChanged = (s, e) => collectionChangedCount++;
			PropertyChangedEventHandler propertyChanged = (s, e) => propertyChangedCount++;

			wem.AddEventHandler(eventHandler, "EventHandler");
			wem.AddEventHandler(collectionChanged, "CollectionChanged");
			wem.AddEventHandler(propertyChanged, "PropertyChanged");

			RaiseAll();
			Assert.Equal((1, 1, 1), (eventHandlerCount, collectionChangedCount, propertyChangedCount));

			wem.RemoveEventHandler(eventHandler, "EventHandler");
			wem.RemoveEventHandler(collectionChanged, "CollectionChanged");
			wem.RemoveEventHandler(propertyChanged, "PropertyChanged");

			RaiseAll();
			Assert.Equal((1, 1, 1), (eventHandlerCount, collectionChangedCount, propertyChangedCount));

			Assert.Throws<ArgumentNullException>(() => wem.AddEventHandler((NotifyCollectionChangedEventHandler?)null, "test"));
			Assert.Throws<ArgumentNullException>(() => wem.RemoveEventHandler((PropertyChangedEventHandler?)null, "test"));
			Assert.Throws<ArgumentNullException>(() => wem.AddEventHandler(eventHandler, ""));

			void RaiseAll()
			{
				wem.HandleEvent(this, EventArgs.Empty, "EventHandler");
				wem.HandleEvent(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset), "CollectionChanged");
				wem.HandleEvent(this, new PropertyChangedEventArgs("Test"), "PropertyChanged");
			}
		}

		sealed class CountingSubscriber
		{
			public int Count;

			public void OnEvent(object? sender, EventArgs args) => Count++;
		}

		[Fact]
		public void HandlerStaysAliveWhileItsTargetIsAlive()
		{
			var source = new TestEventSource();
			var subscriber = new CountingSubscriber();
			// The delegate created here is referenced only by the manager.
			source.TestEvent += subscriber.OnEvent;

			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();

			source.FireTestEvent();
			Assert.Equal(1, subscriber.Count);

			GC.KeepAlive(subscriber);
		}

		[Fact]
		public void MulticastHandlerRaisesAndRemovesEveryInvocation()
		{
			var source = new TestEventSource();
			var first = new CountingSubscriber();
			var second = new CountingSubscriber();
			var handler = (EventHandler)first.OnEvent + second.OnEvent;

			source.TestEvent += handler;
			source.FireTestEvent();
			Assert.Equal((1, 1), (first.Count, second.Count));

			source.TestEvent -= handler;
			source.FireTestEvent();
			Assert.Equal((1, 1), (first.Count, second.Count));
			Assert.Equal(0, source.EventHandlerCount);
		}

		[Fact]
		public void MulticastHandlerDoesNotKeepEarlierTargetsAlive()
		{
			var source = new TestEventSource();
			var second = new CountingSubscriber();
			var first = SubscribeMulticast(source, second);

			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();

			Assert.False(first.IsAlive);
			source.FireTestEvent();
			Assert.Equal(1, second.Count);

			GC.KeepAlive(second);
			GC.KeepAlive(source);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference SubscribeMulticast(TestEventSource source, CountingSubscriber second)
		{
			var first = new CountingSubscriber();
			source.TestEvent += (EventHandler)first.OnEvent + second.OnEvent;
			return new WeakReference(first);
		}

		[Fact]
		public void GenericAndDelegateOverloadsRaiseRemoveAndWrapExceptions()
		{
			var wem = new WeakEventManager();
			var received = new System.Collections.Generic.List<string>();
			EventHandler<PropertyChangedEventArgs> generic = (s, e) => received.Add("generic:" + e.PropertyName);
			Delegate untyped = new EventHandler<PropertyChangedEventArgs>((s, e) => received.Add("delegate:" + e.PropertyName));

			wem.AddEventHandler(generic, "Generic");
			wem.AddEventHandler(untyped, "Untyped");
			wem.HandleEvent(this, new PropertyChangedEventArgs("A"), "Generic");
			wem.HandleEvent(this, new PropertyChangedEventArgs("B"), "Untyped");
			Assert.Equal(new[] { "generic:A", "delegate:B" }, received);

			wem.RemoveEventHandler(generic, "Generic");
			wem.RemoveEventHandler(untyped, "Untyped");
			wem.HandleEvent(this, new PropertyChangedEventArgs("C"), "Generic");
			wem.HandleEvent(this, new PropertyChangedEventArgs("D"), "Untyped");
			Assert.Equal(2, received.Count);

			wem.AddEventHandler((EventHandler<PropertyChangedEventArgs>)((s, e) => throw new InvalidOperationException()), "Throwing");
			wem.AddEventHandler((Delegate)new EventHandler<PropertyChangedEventArgs>((s, e) => throw new InvalidOperationException()), "ThrowingUntyped");
			Assert.IsType<InvalidOperationException>(Assert.Throws<TargetInvocationException>(() => wem.HandleEvent(this, new PropertyChangedEventArgs("E"), "Throwing")).InnerException);
			Assert.IsType<InvalidOperationException>(Assert.Throws<TargetInvocationException>(() => wem.HandleEvent(this, new PropertyChangedEventArgs("F"), "ThrowingUntyped")).InnerException);
		}
	}
}