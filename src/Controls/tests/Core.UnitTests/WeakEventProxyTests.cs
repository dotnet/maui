using System;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class WeakEventProxyTests
	{
		[Fact]
		public async Task DoesNotLeak()
		{
			var list = new ObservableCollection<string>();
			var proxy = new WeakNotifyCollectionChangedProxy();
			var reference = Subscribe(proxy, list);

			Assert.False(await reference.WaitForCollect(), "Subscriber should not be alive!");
			GC.KeepAlive(list);
			GC.KeepAlive(proxy);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference Subscribe(WeakNotifyCollectionChangedProxy proxy, ObservableCollection<string> list)
		{
			var subscriber = new Subscriber();
			proxy.Subscribe(list, subscriber.OnCollectionChanged);
			return new WeakReference(subscriber);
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

		[Fact]
		public void ResubscribeDetachesOldCallback()
		{
			var first = new ObservableCollection<string>();
			var second = new ObservableCollection<string>();
			var proxy = new WeakNotifyCollectionChangedProxy();
			int firstCalls = 0;
			int secondCalls = 0;
			NotifyCollectionChangedEventHandler firstHandler = (s, e) => firstCalls++;
			NotifyCollectionChangedEventHandler secondHandler = (s, e) => secondCalls++;
			proxy.Subscribe(first, firstHandler);
			first.Add("before");
			Assert.Equal(1, firstCalls);

			proxy.Subscribe(second, secondHandler);
			first.Add("old source");
			Assert.Equal(1, firstCalls);
			Assert.Equal(0, secondCalls);

			second.Add("new source");
			Assert.Equal(1, secondCalls);
			proxy.Unsubscribe();
			second.Add("after unsubscribe");
			Assert.Equal(1, secondCalls);
			GC.KeepAlive(firstHandler);
			GC.KeepAlive(secondHandler);
		}

		class Subscriber
		{
			public void OnCollectionChanged(object sender, NotifyCollectionChangedEventArgs e) { }
		}
	}
}
