#nullable enable
using System;
using System.Collections;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Runtime.Versioning;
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
			Assert.Throws<ArgumentNullException>(() => wem.AddEventHandler(null, "test"));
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
			Assert.Throws<ArgumentNullException>(() => wem.RemoveEventHandler(null, "test"));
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
	}
}