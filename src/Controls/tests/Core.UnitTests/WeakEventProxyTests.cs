using System;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Microsoft.Maui.Graphics;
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

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void BrushResubscribeDoesNotAllocate(bool gradient)
		{
			Brush brush = gradient ? new LinearGradientBrush() : new SolidColorBrush(Colors.Red);
			var proxy = new WeakBrushChangedProxy();
			EventHandler handler = (_, _) => { };
			proxy.Subscribe(brush, handler);
			proxy.Subscribe(brush, handler);

			long before = GC.GetAllocatedBytesForCurrentThread();
			for (int i = 0; i < 100; i++)
				proxy.Subscribe(brush, handler);
			long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

			Assert.Equal(0, allocated);
			Assert.Single(brush.GetPropertyChangedInvocationList());
			GC.KeepAlive(handler);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void BrushUnsubscribeDoesNotAllocate(bool gradient)
		{
			Brush brush = gradient ? new LinearGradientBrush() : new SolidColorBrush(Colors.Red);
			var proxy = new WeakBrushChangedProxy();
			EventHandler handler = (_, _) => { };
			proxy.Subscribe(brush, handler);
			proxy.Unsubscribe();
			proxy.Subscribe(brush, handler);

			long before = GC.GetAllocatedBytesForCurrentThread();
			proxy.Unsubscribe();
			long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

			Assert.Equal(0, allocated);
			Assert.Empty(brush.GetPropertyChangedInvocationList());
			GC.KeepAlive(handler);
		}

		[Fact]
		public void BrushResubscribePreservesPropertyAndGradientNotifications()
		{
			var first = new SolidColorBrush(Colors.Red);
			var second = new LinearGradientBrush();
			var stop = new GradientStop(Colors.Red, 0);
			second.GradientStops.Add(stop);
			var proxy = new WeakBrushChangedProxy();
			int calls = 0;
			object lastSender = null;
			EventHandler handler = (sender, _) => { calls++; lastSender = sender; };
			proxy.Subscribe(first, handler);
			first.Color = Colors.Blue;
			Assert.Equal(1, calls);
			Assert.Same(first, lastSender);

			proxy.Subscribe(second, handler);
			first.Color = Colors.Green;
			Assert.Equal(1, calls);
			proxy.Subscribe(second, handler);
			second.StartPoint = new Point(0.5, 0.5);
			Assert.Equal(2, calls);
			stop.Color = Colors.Blue;
			Assert.Equal(3, calls);
			Assert.Same(second, lastSender);

			proxy.Unsubscribe();
			second.StartPoint = new Point(0.25, 0.25);
			stop.Color = Colors.Green;
			Assert.Equal(3, calls);
			GC.KeepAlive(handler);
		}

		[Fact]
		public void BrushProxyDoesNotKeepSubscriberAlive()
		{
			var brush = new SolidColorBrush(Colors.Red);
			var proxy = new WeakBrushChangedProxy();
			var reference = SubscribeBrush(proxy, brush);
			Assert.Single(brush.GetPropertyChangedInvocationList());

			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();

			Assert.False(reference.IsAlive);
			brush.Color = Colors.Blue;
			Assert.Empty(brush.GetPropertyChangedInvocationList());
			GC.KeepAlive(brush);
			GC.KeepAlive(proxy);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void BrushProxyDoesNotKeepSourceAlive(bool gradient)
		{
			var proxy = new WeakBrushChangedProxy();
			EventHandler handler = (_, _) => { };
			var reference = SubscribeTemporaryBrush(proxy, handler, gradient);

			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();

			Assert.False(reference.IsAlive);
			Assert.False(proxy.TryGetSource(out _));
			GC.KeepAlive(handler);
			GC.KeepAlive(proxy);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference SubscribeTemporaryBrush(WeakBrushChangedProxy proxy, EventHandler handler, bool gradient)
		{
			Brush brush = gradient ? new LinearGradientBrush() : new SolidColorBrush(Colors.Red);
			proxy.Subscribe(brush, handler);
			return new WeakReference(brush);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference SubscribeBrush(WeakBrushChangedProxy proxy, Brush brush)
		{
			var subscriber = new BrushSubscriber();
			proxy.Subscribe(brush, subscriber.Handler);
			return new WeakReference(subscriber);
		}

		class BrushSubscriber
		{
			public readonly EventHandler Handler;

			public BrushSubscriber() => Handler = OnBrushChanged;

			void OnBrushChanged(object sender, EventArgs e) { }
		}
	}
}
