using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Xunit;
using Xunit.Sdk;

namespace Microsoft.Maui.Controls.Core.UnitTests
{

	public class MessagingCenterTests : BaseTestFixture
	{
		TestSubcriber _subscriber;

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task SourceFilterDoesNotRetainSenderOrMatchOtherSendersAfterCollection(bool withArgs)
		{
			IMessagingCenter center = new MessagingCenter();
			var source = SubscribeWithTemporarySource(center, withArgs);

			Assert.False(await source.WaitForCollect());

			if (withArgs)
				center.Send(new object(), "Filtered", 1);
			else
				center.Send(new object(), "Filtered");

			GC.KeepAlive(this);
		}

		[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
		WeakReference SubscribeWithTemporarySource(IMessagingCenter center, bool withArgs)
		{
			var source = new object();
			if (withArgs)
				center.Subscribe<object, int>(this, "Filtered", static (_, _) => throw new XunitException("Unexpected sender"), source);
			else
				center.Subscribe<object>(this, "Filtered", static _ => throw new XunitException("Unexpected sender"), source);

			return new WeakReference(source);
		}

		[Fact]
		public void AddingHandlersBoundsCollectedSubscriptions()
		{
			IMessagingCenter center = new MessagingCenter();

			for (int batch = 0; batch < 6; batch++)
			{
				var references = SubscribeCollectableHandlers(center);
				GC.Collect();
				GC.WaitForPendingFinalizers();
				GC.Collect();

				Assert.All(references, reference => Assert.False(reference.IsAlive));
				Assert.InRange(GetSubscriptionCount(center), 1, 64);
			}

			GC.KeepAlive(center);
		}

		[Fact]
		public void UnsubscribeDoesNotPostponeCollectedSubscriptionCleanup()
		{
			IMessagingCenter center = new MessagingCenter();
			var survivor = new CollectableSubscriber();
			center.Subscribe<object>(survivor, "quiet", survivor.OnMessage);

			SubscribeAndUnsubscribeLiveHandlers(center);
			Assert.Equal(1, GetSubscriptionCount(center));

			for (int batch = 0; batch < 6; batch++)
			{
				var references = SubscribeCollectableHandlers(center);
				GC.Collect();
				GC.WaitForPendingFinalizers();
				GC.Collect();

				Assert.All(references, reference => Assert.False(reference.IsAlive));
				Assert.InRange(GetSubscriptionCount(center), 1, 64);
			}

			GC.KeepAlive(survivor);
			GC.KeepAlive(center);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference[] SubscribeCollectableHandlers(IMessagingCenter center)
		{
			var subscribers = new CollectableSubscriber[16];
			var references = new WeakReference[subscribers.Length];
			for (int i = 0; i < subscribers.Length; i++)
			{
				var subscriber = subscribers[i] = new CollectableSubscriber();
				center.Subscribe<object>(subscriber, "quiet", subscriber.OnMessage);
				references[i] = new WeakReference(subscriber);
			}

			GC.KeepAlive(subscribers);
			return references;
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static void SubscribeAndUnsubscribeLiveHandlers(IMessagingCenter center)
		{
			var subscribers = new CollectableSubscriber[1024];
			for (int i = 0; i < subscribers.Length; i++)
			{
				var subscriber = subscribers[i] = new CollectableSubscriber();
				center.Subscribe<object>(subscriber, "quiet", subscriber.OnMessage);
			}

			Assert.Equal(1025, GetSubscriptionCount(center));

			foreach (var subscriber in subscribers)
				center.Unsubscribe<object>(subscriber, "quiet");

			GC.KeepAlive(subscribers);
		}

		static int GetSubscriptionCount(IMessagingCenter center)
		{
			var field = typeof(MessagingCenter).GetField("_subscriptions", BindingFlags.Instance | BindingFlags.NonPublic);
			Assert.NotNull(field);
			var subscriptions = Assert.IsAssignableFrom<IDictionary>(field.GetValue(center));
			return subscriptions.Values.Cast<IList>().Sum(list => list.Count);
		}

		class CollectableSubscriber
		{
			public void OnMessage(object sender) => Assert.Fail("Collected subscriber was invoked.");
		}

		[Fact]
		public void CleanupPreservesLiveCallbacksAndMessageIsolation()
		{
			IMessagingCenter center = new MessagingCenter();
			var subscriber = new object();
			var calls = new System.Collections.Generic.List<int>();
			var sender = new object();
			Action<object> first = _ => calls.Add(1);
			Action<object> second = _ => calls.Add(2);
			Action<object> otherMessage = _ => calls.Add(3);
			Action<object, int> withArgs = (_, value) => calls.Add(value);
			center.Subscribe(subscriber, "quiet", first, sender);
			center.Subscribe(subscriber, "quiet", second, sender);
			center.Subscribe(subscriber, "other", otherMessage);
			center.Subscribe(subscriber, "quiet", withArgs);

			for (int batch = 0; batch < 8; batch++)
			{
				var references = SubscribeCollectableHandlers(center);
				GC.Collect();
				GC.WaitForPendingFinalizers();
				GC.Collect();
				Assert.All(references, reference => Assert.False(reference.IsAlive));
			}

			center.Send(new object(), "quiet");
			Assert.Empty(calls);
			center.Send(sender, "quiet");
			center.Send(sender, "other");
			center.Send(sender, "quiet", 4);
			Assert.Equal(new[] { 1, 2, 3, 4 }, calls);
			GC.KeepAlive(subscriber);
			GC.KeepAlive(center);
		}

		[Fact]
		public void SingleSubscriber()
		{
			string sentMessage = null;
			MessagingCenter.Subscribe<MessagingCenterTests, string>(this, "SimpleTest", (sender, args) => sentMessage = args);

			MessagingCenter.Send(this, "SimpleTest", "My Message");

			Assert.Equal("My Message", sentMessage);

			MessagingCenter.Unsubscribe<MessagingCenterTests, string>(this, "SimpleTest");
		}

		[Fact]
		public void Filter()
		{
			string sentMessage = null;
			MessagingCenter.Subscribe<MessagingCenterTests, string>(this, "SimpleTest", (sender, args) => sentMessage = args, this);

			MessagingCenter.Send(new MessagingCenterTests(), "SimpleTest", "My Message");

			Assert.Null(sentMessage);

			MessagingCenter.Send(this, "SimpleTest", "My Message");

			Assert.Equal("My Message", sentMessage);

			MessagingCenter.Unsubscribe<MessagingCenterTests, string>(this, "SimpleTest");
		}

		[Fact]
		public void MultiSubscriber()
		{
			var sub1 = new object();
			var sub2 = new object();
			string sentMessage1 = null;
			string sentMessage2 = null;
			MessagingCenter.Subscribe<MessagingCenterTests, string>(sub1, "SimpleTest", (sender, args) => sentMessage1 = args);
			MessagingCenter.Subscribe<MessagingCenterTests, string>(sub2, "SimpleTest", (sender, args) => sentMessage2 = args);

			MessagingCenter.Send(this, "SimpleTest", "My Message");

			Assert.Equal("My Message", sentMessage1);
			Assert.Equal("My Message", sentMessage2);

			MessagingCenter.Unsubscribe<MessagingCenterTests, string>(sub1, "SimpleTest");
			MessagingCenter.Unsubscribe<MessagingCenterTests, string>(sub2, "SimpleTest");
		}

		[Fact]
		public void Unsubscribe()
		{
			string sentMessage = null;
			MessagingCenter.Subscribe<MessagingCenterTests, string>(this, "SimpleTest", (sender, args) => sentMessage = args);
			MessagingCenter.Unsubscribe<MessagingCenterTests, string>(this, "SimpleTest");

			MessagingCenter.Send(this, "SimpleTest", "My Message");

			Assert.Null(sentMessage);
		}

		[Fact]
		public void SendWithoutSubscribers()
		{
			MessagingCenter.Send(this, "SimpleTest", "My Message");
		}

		[Fact]
		public void NoArgSingleSubscriber()
		{
			bool sentMessage = false;
			MessagingCenter.Subscribe<MessagingCenterTests>(this, "SimpleTest", sender => sentMessage = true);

			MessagingCenter.Send(this, "SimpleTest");

			Assert.True(sentMessage);

			MessagingCenter.Unsubscribe<MessagingCenterTests>(this, "SimpleTest");
		}

		[Fact]
		public void NoArgFilter()
		{
			bool sentMessage = false;
			MessagingCenter.Subscribe(this, "SimpleTest", (sender) => sentMessage = true, this);

			MessagingCenter.Send(new MessagingCenterTests(), "SimpleTest");

			Assert.False(sentMessage);

			MessagingCenter.Send(this, "SimpleTest");

			Assert.True(sentMessage);

			MessagingCenter.Unsubscribe<MessagingCenterTests>(this, "SimpleTest");
		}

		[Fact]
		public void NoArgMultiSubscriber()
		{
			var sub1 = new object();
			var sub2 = new object();
			bool sentMessage1 = false;
			bool sentMessage2 = false;
			MessagingCenter.Subscribe<MessagingCenterTests>(sub1, "SimpleTest", (sender) => sentMessage1 = true);
			MessagingCenter.Subscribe<MessagingCenterTests>(sub2, "SimpleTest", (sender) => sentMessage2 = true);

			MessagingCenter.Send(this, "SimpleTest");

			Assert.True(sentMessage1);
			Assert.True(sentMessage2);

			MessagingCenter.Unsubscribe<MessagingCenterTests>(sub1, "SimpleTest");
			MessagingCenter.Unsubscribe<MessagingCenterTests>(sub2, "SimpleTest");
		}

		[Fact]
		public void NoArgUnsubscribe()
		{
			bool sentMessage = false;
			MessagingCenter.Subscribe<MessagingCenterTests>(this, "SimpleTest", (sender) => sentMessage = true);
			MessagingCenter.Unsubscribe<MessagingCenterTests>(this, "SimpleTest");

			MessagingCenter.Send(this, "SimpleTest", "My Message");

			Assert.False(sentMessage);
		}

		[Fact]
		public void NoArgSendWithoutSubscribers()
		{
			MessagingCenter.Send(this, "SimpleTest");
		}

		[Fact]
		public void ThrowOnNullArgs()
		{
			Assert.Throws<ArgumentNullException>(() => MessagingCenter.Subscribe<MessagingCenterTests, string>(null, "Foo", (sender, args) => { }));
			Assert.Throws<ArgumentNullException>(() => MessagingCenter.Subscribe<MessagingCenterTests, string>(this, null, (sender, args) => { }));
			Assert.Throws<ArgumentNullException>(() => MessagingCenter.Subscribe<MessagingCenterTests, string>(this, "Foo", null));

			Assert.Throws<ArgumentNullException>(() => MessagingCenter.Subscribe<MessagingCenterTests>(null, "Foo", (sender) => { }));
			Assert.Throws<ArgumentNullException>(() => MessagingCenter.Subscribe<MessagingCenterTests>(this, null, (sender) => { }));
			Assert.Throws<ArgumentNullException>(() => MessagingCenter.Subscribe<MessagingCenterTests>(this, "Foo", null));

			Assert.Throws<ArgumentNullException>(() => MessagingCenter.Send<MessagingCenterTests, string>(null, "Foo", "Bar"));
			Assert.Throws<ArgumentNullException>(() => MessagingCenter.Send<MessagingCenterTests, string>(this, null, "Bar"));

			Assert.Throws<ArgumentNullException>(() => MessagingCenter.Send<MessagingCenterTests>(null, "Foo"));
			Assert.Throws<ArgumentNullException>(() => MessagingCenter.Send<MessagingCenterTests>(this, null));

			Assert.Throws<ArgumentNullException>(() => MessagingCenter.Unsubscribe<MessagingCenterTests>(null, "Foo"));
			Assert.Throws<ArgumentNullException>(() => MessagingCenter.Unsubscribe<MessagingCenterTests>(this, null));

			Assert.Throws<ArgumentNullException>(() => MessagingCenter.Unsubscribe<MessagingCenterTests, string>(null, "Foo"));
			Assert.Throws<ArgumentNullException>(() => MessagingCenter.Unsubscribe<MessagingCenterTests, string>(this, null));
		}

		[Fact]
		public void UnsubscribeInCallback()
		{
			int messageCount = 0;

			var subscriber1 = new object();
			var subscriber2 = new object();

			MessagingCenter.Subscribe<MessagingCenterTests>(subscriber1, "SimpleTest", (sender) =>
			{
				messageCount++;
				MessagingCenter.Unsubscribe<MessagingCenterTests>(subscriber2, "SimpleTest");
			});

			MessagingCenter.Subscribe<MessagingCenterTests>(subscriber2, "SimpleTest", (sender) =>
			{
				messageCount++;
				MessagingCenter.Unsubscribe<MessagingCenterTests>(subscriber1, "SimpleTest");
			});

			MessagingCenter.Send(this, "SimpleTest");

			Assert.Equal(1, messageCount);
		}

		[Fact]
		public void SubscriberShouldBeCollected()
		{
			new Action(() =>
			{
				var subscriber = new TestSubcriber();
				MessagingCenter.Subscribe<TestPublisher>(subscriber, "test", p => throw new XunitException("The subscriber should have been collected."));
			})();

			GC.Collect();
			GC.WaitForPendingFinalizers();

			var pub = new TestPublisher();
			pub.Test(); // Assert.Fail() shouldn't be called, because the TestSubcriber object should have ben GCed
		}

		[Fact]
		public void ShouldBeCollectedIfCallbackTargetIsSubscriber()
		{
			WeakReference wr = null;

			new Action(() =>
			{
				var subscriber = new TestSubcriber();

				wr = new WeakReference(subscriber);

				subscriber.SubscribeToTestMessages();
			})();

			GC.Collect();
			GC.WaitForPendingFinalizers();

			var pub = new TestPublisher();
			pub.Test();

			Assert.False(wr.IsAlive); // The Action target and subscriber were the same object, so both could be collected
		}

		[Fact]
		public void NotCollectedIfSubscriberIsNotTheCallbackTarget()
		{
			WeakReference wr = null;

			new Action(() =>
			{
				var subscriber = new TestSubcriber();

				wr = new WeakReference(subscriber);

				// This creates a closure, so the callback target is not 'subscriber', but an instancce of a compiler generated class 
				// So MC has to keep a strong reference to it, and 'subscriber' won't be collectable
				MessagingCenter.Subscribe<TestPublisher>(subscriber, "test", p => subscriber.SetSuccess());
			})();

			GC.Collect();
			GC.WaitForPendingFinalizers();

			Assert.True(wr.IsAlive); // The closure in Subscribe should be keeping the subscriber alive
			Assert.NotNull(wr.Target as TestSubcriber);

			Assert.False(((TestSubcriber)wr.Target).Successful);

			var pub = new TestPublisher();
			pub.Test();

			Assert.True(((TestSubcriber)wr.Target).Successful);  // Since it's still alive, the subscriber should still have received the message and updated the property
		}

		[Fact, Category(TestCategory.Memory)]
		public async Task SubscriberCollectableAfterUnsubscribeEvenIfHeldByClosure()
		{
			WeakReference CreateReference()
			{
				WeakReference wr = null;

				new Action(() =>
				{
					var subscriber = new TestSubcriber();

					wr = new WeakReference(subscriber);

					MessagingCenter.Subscribe<TestPublisher>(subscriber, "test", p => subscriber.SetSuccess());
				})();

				Assert.NotNull(wr.Target as TestSubcriber);

				MessagingCenter.Unsubscribe<TestPublisher>(wr.Target, "test");

				return wr;
			}

			var wr = CreateReference();

			await TestHelpers.Collect();

			Assert.False(wr.IsAlive); // The Action target and subscriber were the same object, so both could be collected
		}

		[Fact]
		public void StaticCallback()
		{
			int i = 4;

			_subscriber = new TestSubcriber(); // Using a class member so it doesn't get optimized away in Release build

			MessagingCenter.Subscribe<TestPublisher>(_subscriber, "test", p => MessagingCenterTestsCallbackSource.Increment(ref i));

			GC.Collect();
			GC.WaitForPendingFinalizers();

			var pub = new TestPublisher();
			pub.Test();

			Assert.True(i == 5, "The static method should have incremented 'i'");
		}

		[Fact]
		public void NothingShouldBeCollected()
		{
			var success = false;

			_subscriber = new TestSubcriber(); // Using a class member so it doesn't get optimized away in Release build

			var source = new MessagingCenterTestsCallbackSource();
			MessagingCenter.Subscribe<TestPublisher>(_subscriber, "test", p => source.SuccessCallback(ref success));

			GC.Collect();
			GC.WaitForPendingFinalizers();

			var pub = new TestPublisher();
			pub.Test();

			Assert.True(success); // TestCallbackSource.SuccessCallback() should be invoked to make success == true
		}

		[Fact]
		public void MultipleSubscribersOfTheSameClass()
		{
			var sub1 = new object();
			var sub2 = new object();

			string args2 = null;

			const string message = "message";

			MessagingCenter.Subscribe<MessagingCenterTests, string>(sub1, message, (sender, args) => { });
			MessagingCenter.Subscribe<MessagingCenterTests, string>(sub2, message, (sender, args) => args2 = args);
			MessagingCenter.Unsubscribe<MessagingCenterTests, string>(sub1, message);

			MessagingCenter.Send(this, message, "Testing");
			Assert.True(args2 == "Testing", "unsubscribing sub1 should not unsubscribe sub2");
		}

		class TestSubcriber
		{
			public void SetSuccess()
			{
				Successful = true;
			}

			public bool Successful { get; private set; }

			public void SubscribeToTestMessages()
			{
				MessagingCenter.Subscribe<TestPublisher>(this, "test", p => SetSuccess());
			}
		}

		class TestPublisher
		{
			public void Test()
			{
				MessagingCenter.Send(this, "test");
			}
		}

		public class MessagingCenterTestsCallbackSource
		{
			public void SuccessCallback(ref bool success)
			{
				success = true;
			}

			public static void Increment(ref int i)
			{
				i = i + 1;
			}
		}

		[Fact("This is a demonstration of what a test with a fake/mock/substitute IMessagingCenter might look like")]
		public void TestMessagingCenterSubstitute()
		{
			var mc = new FakeMessagingCenter();

			// In the real world, you'd construct this with `new ComponentWithMessagingDependency(MessagingCenter.Instance);`
			var component = new ComponentWithMessagingDependency(mc);
			component.DoAThing();

			Assert.True(mc.WasSubscribeCalled, "ComponentWithMessagingDependency should have subscribed in its constructor");
			Assert.True(mc.WasSendCalled, "The DoAThing method should send a message");
		}

		class ComponentWithMessagingDependency
		{
			readonly IMessagingCenter _messagingCenter;

			public ComponentWithMessagingDependency(IMessagingCenter messagingCenter)
			{
				_messagingCenter = messagingCenter;
				_messagingCenter.Subscribe<ComponentWithMessagingDependency>(this, "test", dependency => Console.WriteLine("test"));
			}

			public void DoAThing()
			{
				_messagingCenter.Send(this, "test");
			}
		}

		internal class FakeMessagingCenter : IMessagingCenter
		{
			public bool WasSubscribeCalled { get; private set; }
			public bool WasSendCalled { get; private set; }

			public void Send<TSender, TArgs>(TSender sender, string message, TArgs args) where TSender : class
			{
				WasSendCalled = true;
			}

			public void Send<TSender>(TSender sender, string message) where TSender : class
			{
				WasSendCalled = true;
			}

			public void Subscribe<TSender, TArgs>(object subscriber, string message, Action<TSender, TArgs> callback, TSender source = default(TSender)) where TSender : class
			{
				WasSubscribeCalled = true;
			}

			public void Subscribe<TSender>(object subscriber, string message, Action<TSender> callback, TSender source = default(TSender)) where TSender : class
			{
				WasSubscribeCalled = true;
			}

			public void Unsubscribe<TSender, TArgs>(object subscriber, string message) where TSender : class
			{

			}

			public void Unsubscribe<TSender>(object subscriber, string message) where TSender : class
			{

			}
		}
	}
}
