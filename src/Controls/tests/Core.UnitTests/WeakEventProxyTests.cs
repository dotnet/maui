using System;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class WeakEventProxyTests
	{
		[Fact]
		public async Task DoesNotLeak()
		{
			WeakReference reference;
			var list = new ObservableCollection<string>();
			var proxy = new WeakNotifyCollectionChangedProxy();

			{
				var subscriber = new Subscriber();
				proxy.Subscribe(list, subscriber.OnCollectionChanged);
				reference = new WeakReference(subscriber);
			}

			Assert.False(await reference.WaitForCollect(), "Subscriber should not be alive!");
		}

		[Fact]
		public async Task EventFires()
		{
			var list = new ObservableCollection<string>();
			var proxy = new WeakNotifyCollectionChangedProxy();

			bool fired = false;
			// NOTE: this test wouldn't pass if we didn't save this and GC.KeepAlive() it
			NotifyCollectionChangedEventHandler handler = (s, e) => fired = true;
			proxy.Subscribe(list, handler);

			await TestHelpers.Collect();
			GC.KeepAlive(handler);

			list.Add("a");

			Assert.True(fired);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void MovingSubscriptionPreservesInFlightAddUnlessUnsubscribed(bool unsubscribe)
		{
			var list = new ObservableCollection<string>();
			var proxy = new WeakNotifyCollectionChangedProxy();
			int notifications = 0;
			NotifyCollectionChangedEventHandler handler = (_, _) => notifications++;

			list.CollectionChanged += (_, _) =>
			{
				if (list.Count != 1)
					return;

				proxy = proxy.MoveToEnd();
				proxy = proxy.MoveToEnd();
				if (unsubscribe)
				{
					proxy.Unsubscribe();
					proxy = new(list, handler);
				}
			};
			proxy.Subscribe(list, handler);

			list.Add("In flight");
			Assert.Equal(unsubscribe ? 0 : 1, notifications);

			list.Add("Later");
			Assert.Equal(unsubscribe ? 1 : 2, notifications);
			GC.KeepAlive(handler);
		}

		[Fact]
		public void MovingSubscriptionForwardsInFlightUnequalReplacementOnSameThread()
		{
			var source = new ReplacementSource();
			var notifications = new ObservableCollection<NotifyCollectionChangedEventArgs>();
			NotifyCollectionChangedEventHandler handler = (_, args) => notifications.Add(args);
			Action<NotifyCollectionChangedEventArgs, int> retiredHandler = (_, _) => Assert.Fail("The size-changing replacement must be forwarded.");
			var proxy = new WeakNotifyCollectionChangedProxy();
			source.CollectionChanged += (_, _) => proxy = proxy.MoveToEnd(retiredHandler);
			proxy.Subscribe(source, handler);

			var replacement = new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Replace,
				new[] { "After", "Added" }, new[] { "Before" }, 0);
			source.Raise(replacement);

			Assert.Same(replacement, Assert.Single(notifications));
			proxy.Unsubscribe();
			GC.KeepAlive(handler);
			GC.KeepAlive(retiredHandler);
		}

		[Fact]
		public async Task MovingSubscriptionDoesNotSuppressInFlightReplacementOnAnotherThread()
		{
			var list = new ObservableCollection<string> { "Before" };
			var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			using var release = new ManualResetEventSlim();
			var timeout = TimeSpan.FromSeconds(10);
			list.CollectionChanged += (_, _) =>
			{
				entered.SetResult();
				Assert.True(release.Wait(timeout), "The subscription was not moved in time.");
			};

			var notifications = new ObservableCollection<NotifyCollectionChangedAction>();
			NotifyCollectionChangedEventHandler handler = (_, args) => notifications.Add(args.Action);
			Action<NotifyCollectionChangedEventArgs, int> retiredHandler = (_, _) => Assert.Fail("The worker replacement must not be suppressed.");
			var proxy = new WeakNotifyCollectionChangedProxy(list, handler);
			var replace = Task.Run(() => list[0] = "After");
			try
			{
				await entered.Task.WaitAsync(timeout);
				proxy = proxy.MoveToEnd(retiredHandler);
			}
			finally
			{
				release.Set();
				await replace;
				proxy.Unsubscribe();
				GC.KeepAlive(handler);
				GC.KeepAlive(retiredHandler);
			}

			Assert.Equal(NotifyCollectionChangedAction.Replace, Assert.Single(notifications));
		}

		sealed class ReplacementSource : INotifyCollectionChanged
		{
			public event NotifyCollectionChangedEventHandler CollectionChanged;

			public void Raise(NotifyCollectionChangedEventArgs args) => CollectionChanged?.Invoke(this, args);
		}

		class Subscriber
		{
			public void OnCollectionChanged(object sender, NotifyCollectionChangedEventArgs e) { }
		}
	}
}
