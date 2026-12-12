using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.UnitTests;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{

	public class ListProxyTests : BaseTestFixture
	{
		[Fact]
		public void IndexedAccessDoesNotAllocateWithoutSynchronization()
		{
			var list = new List<object> { new object(), new object() };
			var proxy = new ListProxy(list);
			object value = proxy[1];

			long before = GC.GetAllocatedBytesForCurrentThread();
			for (int i = 0; i < 100; i++)
				value = proxy[i % list.Count];
			long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

			Assert.Equal(0, allocated);
			Assert.Same(list[1], value);
		}

		[Fact]
		public void CollectionChangedDoesNotAllocateDispatchClosureWhenAlreadyOnDispatcher()
		{
			var source = new ReusableEventArgsCollection();
			source.Add(new object());
			var proxy = new ListProxy(source);
			int changeCount = 0;
			NotifyCollectionChangedEventArgs lastArgs = null;
			proxy.CollectionChanged += (_, e) => { changeCount++; lastArgs = e; };
			source.RaiseChanged();

			long before = GC.GetAllocatedBytesForCurrentThread();
			for (int i = 0; i < 100; i++)
				source.RaiseChanged();
			long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

			// Leave room for the event args while keeping the pre-fix closure allocation over budget.
			Assert.InRange(allocated, 0, 100 * 96);
			Assert.Equal(101, changeCount);
			Assert.Equal(source.Count, Assert.IsType<NotifyCollectionChangedEventArgsEx>(lastArgs).Count);
		}

		[Fact]
		public void SynchronizedIndexedAccessReadsThroughCallback()
		{
			var list = new List<object> { "foo", "bar" };
			int callbacks = 0;
			BindingBase.EnableCollectionSynchronization(list, null, (collection, context, access, writeAccess) =>
			{
				callbacks++;
				access();
			});

			try
			{
				var proxy = new ListProxy(list);
				Assert.Equal("bar", proxy[1]);
				Assert.Throws<ArgumentOutOfRangeException>(() => proxy[2]);
				Assert.Equal(2, callbacks);
			}
			finally
			{
				BindingBase.DisableCollectionSynchronization(list);
			}
		}

		[Fact]
		public void ListCount()
		{
			var list = new List<string> { "foo", "bar" };
			var proxy = new ListProxy(list);

			Assert.Equal(list.Count, proxy.Count);
			list.Add("baz");
			Assert.Equal(list.Count, proxy.Count);
		}

		[Fact]
		public void CollectionCount()
		{
			var list = new Collection<string> { "foo", "bar" };
			var proxy = new ListProxy(list);

			Assert.Equal(list.Count, proxy.Count);
			list.Add("baz");
			Assert.Equal(list.Count, proxy.Count);
		}

		[Fact("Count should ensure that the window is created if neccessary")]
		public void EnumerableInitialCount()
		{
			var enumerable = Enumerable.Range(0, 100);
			var proxy = new ListProxy(enumerable, 10);

			Assert.Equal(10, proxy.Count);
		}

		[Fact]
		public void EnumerableCount()
		{
			var enumerable = Enumerable.Range(0, 100);
			var proxy = new ListProxy(enumerable, 10);

			int changed = 0;
			proxy.CountChanged += (o, e) => changed++;

			var enumerator = proxy.GetEnumerator();
			enumerator.MoveNext();

			Assert.Equal(10, proxy.Count);
			Assert.Equal(1, changed);

			enumerator.MoveNext();

			Assert.Equal(10, proxy.Count);
			Assert.Equal(1, changed);

			while (enumerator.MoveNext())
			{
			}

			enumerator.Dispose();

			Assert.Equal(100, proxy.Count);
			Assert.Equal(19, changed);

			using (enumerator = proxy.GetEnumerator())
			{

				Assert.Equal(100, proxy.Count);

				while (enumerator.MoveNext())
					Assert.Equal(100, proxy.Count);

				Assert.Equal(100, proxy.Count);
			}

			Assert.Equal(19, changed);
		}

		[Fact]
		public void InsideWindowSize()
		{
			var numbers = Enumerable.Range(0, 100);
			var proxy = new ListProxy(numbers, 10);

			int i = (int)proxy[5];
			Assert.Equal(5, i);
		}

		[Fact]
		public void IndexOutsideWindowSize()
		{
			var numbers = Enumerable.Range(0, 100);
			var proxy = new ListProxy(numbers, 10);

			int i = (int)proxy[50];
			Assert.Equal(50, i);
		}

		[Fact]
		public void IndexInsideToOutsideWindowSize()
		{
			var numbers = Enumerable.Range(0, 100);
			var proxy = new ListProxy(numbers, 10);

			int i = (int)proxy[5];
			Assert.Equal(5, i);

			i = (int)proxy[50];
			Assert.Equal(50, i);
		}

		[Fact]
		public void IndexOutsideToPreWindowSize()
		{
			var numbers = Enumerable.Range(0, 100);
			var proxy = new ListProxy(numbers, 10);

			int i = (int)proxy[50];
			Assert.Equal(50, i);

			i = (int)proxy[5];
			Assert.Equal(5, i);
		}

		[Fact]
		public void EnumerableIndexOutOfRange()
		{
			var numbers = Enumerable.Range(0, 100);
			var proxy = new ListProxy(numbers);

			Assert.Throws<ArgumentOutOfRangeException>(() => proxy[100]);
		}

		class IntCollection
			: ICollection
		{
			readonly List<int> ints;

			public IntCollection(IEnumerable<int> ints)
			{
				this.ints = ints.ToList();
			}

			public IEnumerator GetEnumerator()
			{
				return ints.GetEnumerator();
			}

			IEnumerator IEnumerable.GetEnumerator()
			{
				return GetEnumerator();
			}

			public void CopyTo(Array array, int index)
			{
				throw new NotImplementedException();
			}

			public int Count { get { return ints.Count; } }

			public object SyncRoot
			{
				get { throw new NotImplementedException(); }
			}

			public bool IsSynchronized
			{
				get { throw new NotImplementedException(); }
			}

			public bool IsReadOnly { get { return true; } }
		}

		[Fact]
		public void CollectionIndexOutOfRange()
		{
			var numbers = new IntCollection(Enumerable.Range(0, 100));
			var proxy = new ListProxy(numbers);

			Assert.Throws<ArgumentOutOfRangeException>(() => proxy[100]);
		}

		[Fact]
		public void ListIndexOutOfRange()
		{
			var numbers = Enumerable.Range(0, 100).ToList();
			var proxy = new ListProxy(numbers);

			Assert.Throws<ArgumentOutOfRangeException>(() => proxy[100]);
		}

		[Fact]
		public void CollectionChangedWhileEnumerating()
		{
			var c = new ObservableCollection<string> { "foo", "bar" };
			var p = new ListProxy(c);

			IEnumerator<object> e = p.GetEnumerator();
			Assert.True(e.MoveNext(), "Initial MoveNext() failed, test can't continue");

			c.Add("baz");

			Assert.Throws<InvalidOperationException>(() => e.MoveNext());
		}

		[Fact]
		public void SynchronizedEnumerableReusesMoveDelegate()
		{
			var item = new object();
			var source = RepeatedItems(item, 100);
			var proxy = new ListProxy(source);
			Action move = null;
			int callbacks = 0;
			BindingBase.EnableCollectionSynchronization(source, new object(), (enumerable, context, access, writeAccess) =>
			{
				Assert.Same(source, enumerable);
				Assert.False(writeAccess);
				if (move is null)
					move = access;
				else
					Assert.Same(move, access);
				callbacks++;
				access();
			});

			try
			{
				Assert.Same(item, proxy[0]);
				Assert.Equal(101, callbacks);
				Assert.Equal(100, proxy.Count);
				Assert.Same(item, proxy[99]);
				Assert.Equal(101, callbacks);
			}
			finally
			{
				BindingBase.DisableCollectionSynchronization(source);
			}
		}

		static IEnumerable RepeatedItems(object item, int count)
		{
			for (int i = 0; i < count; i++)
				yield return item;
		}

		sealed class ReusableEventArgsCollection : ObservableCollection<object>
		{
			readonly NotifyCollectionChangedEventArgs _eventArgs = new(NotifyCollectionChangedAction.Reset);

			public void RaiseChanged() => OnCollectionChanged(_eventArgs);
		}

		[Fact]
		public void SynchronizedCollectionAccess()
		{
			var collection = new ObservableCollection<string> { "foo" };
			var context = new object();

			var list = new ListProxy(collection);

			bool executed = false;
			BindingBase.EnableCollectionSynchronization(collection, context, (enumerable, o, method, access) =>
			{
				executed = true;
				Assert.Same(collection, enumerable);
				Assert.Same(context, o);
				Assert.NotNull(method);
				Assert.False(access);

				lock (enumerable)
					method();
			});

			object value = list[0];

			Assert.True(executed, "Callback was not executed");
		}

		[Fact]
		public Task SynchronizedCollectionAdd() => DispatcherTest.Run(() =>
		{
			bool invoked = false;

			DispatcherProviderStubOptions.IsInvokeRequired = () => true;
			DispatcherProviderStubOptions.InvokeOnMainThread = action =>
			{
				invoked = true;
				action();
			};

			var collection = new ObservableCollection<string> { "foo" };
			var context = new object();

			var list = new ListProxy(collection);

			Assert.False(invoked, "An invoke shouldn't be executed just setting up ListProxy");

			bool executed = false;
			BindingBase.EnableCollectionSynchronization(collection, context, (enumerable, o, method, access) =>
			{
				executed = true;
				Assert.Same(collection, enumerable);
				Assert.Same(context, o);
				Assert.NotNull(method);
				Assert.False(access);

				lock (enumerable)
					method();
			});

			var mre = new ManualResetEvent(false);

			Task.Factory.StartNew(() =>
			{
				// The options are thread-static and this is a shared thread-pool thread, so restore them
				// before another test runs on it.
				DispatcherProviderStubOptions.IsInvokeRequired = () => true;
				DispatcherProviderStubOptions.InvokeOnMainThread = action =>
				{
					invoked = true;
					action();
				};

				try
				{
					lock (collection)
						collection.Add("foo");
				}
				finally
				{
					DispatcherProviderStubOptions.IsInvokeRequired = null;
					DispatcherProviderStubOptions.InvokeOnMainThread = null;
					mre.Set();
				}
			}, CancellationToken.None, TaskCreationOptions.None, TaskScheduler.Default);

			mre.WaitOne(5000);

			Assert.True(executed, "Callback was not executed");
			Assert.True(invoked, "Callback was not executed on the UI thread");
		});

		[Fact]
		public void ClearEnumerable()
		{
			var proxy = new ListProxy(Enumerable.Range(0, 100));
			var enumerator = proxy.GetEnumerator();
			enumerator.MoveNext();
			enumerator.MoveNext();

			proxy.Clear();

			Assert.Equal(100, proxy.Count);
			Assert.Throws<InvalidOperationException>(() => enumerator.MoveNext());
		}

		[Fact]
		public void ClearCollection()
		{
			var proxy = new ListProxy(new IntCollection(Enumerable.Range(0, 100)));
			var enumerator = proxy.GetEnumerator();
			enumerator.MoveNext();
			enumerator.MoveNext();

			proxy.Clear();

			Assert.Equal(100, proxy.Count);
			Assert.Throws<InvalidOperationException>(() => enumerator.MoveNext());
		}

		[Fact]
		public void ClearList()
		{
			var proxy = new ListProxy(Enumerable.Range(0, 100).ToList());
			var enumerator = proxy.GetEnumerator();
			enumerator.MoveNext();
			enumerator.MoveNext();

			proxy.Clear();

			Assert.Equal(100, proxy.Count);
			Assert.Throws<InvalidOperationException>(() => enumerator.MoveNext());
		}

		[Fact]
		public void IndexOfValueTypeNonList()
		{
			var proxy = new ListProxy(Enumerable.Range(0, 100));
			Assert.Equal(1, proxy.IndexOf(1));
		}

		[Fact]
		public void EnumeratorForEnumerable()
		{
			var proxy = new ListProxy(Enumerable.Range(0, 2));

			var enumerator = proxy.GetEnumerator();
			Assert.Null(enumerator.Current);
			Assert.True(enumerator.MoveNext());
			Assert.Equal(0, enumerator.Current);
			Assert.True(enumerator.MoveNext());
			Assert.Equal(1, enumerator.Current);
			Assert.False(enumerator.MoveNext());
		}

		[Fact]
		public void ProxyIsWeaklyHeldByINotifyCollectionChanged()
		{
			ObservableCollection<string> collection = new ObservableCollection<string>();

			WeakReference weakProxy = null;

			int i = 0;
			Action create = null;
			create = () =>
			{
				if (i++ < 1024)
				{
					create();
					return;
				}

				var proxy = new ListProxy(collection);
				weakProxy = new WeakReference(proxy);
			};

			create();

			GC.Collect();
			GC.WaitForPendingFinalizers();
			GC.Collect();

			Assert.False(weakProxy.IsAlive);
		}

		[Fact]
		public void IEnumerableAddDoesNotReport0()
		{
			var custom = new CustomINCC();
			custom.Add("test");
			custom.Add("test2");

			var proxy = new ListProxy(custom);
			Assert.Equal(2, proxy.Count);

			custom.Add("testing");
			Assert.Equal(3, proxy.Count);
		}

		class CustomINCC : IEnumerable<string>, INotifyCollectionChanged
		{
			public event NotifyCollectionChangedEventHandler CollectionChanged;
			List<string> Items = new List<string>();

			public void Add(string s)
			{
				Items.Add(s);
				if (CollectionChanged != null)
					CollectionChanged(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, s));
			}

			public IEnumerator<string> GetEnumerator()
			{
				return Items.GetEnumerator();
			}
			IEnumerator IEnumerable.GetEnumerator()
			{
				return Items.GetEnumerator();
			}
		}

		// Need a member to keep this reference around, otherwise it gets optimized
		// out early in Release mode during the WeakToWeak test
#pragma warning disable 0414 // Never accessed, it's just here to prevent GC
		ListProxy _proxyForWeakToWeakTest;
#pragma warning restore 0414

		[Fact(Skip = "https://github.com/dotnet/maui/issues/1524")]
		public void WeakToWeak()
		{
			WeakCollectionChangedList list = new WeakCollectionChangedList();
			_proxyForWeakToWeakTest = new ListProxy(list);

			Assert.True(list.AddObject(), "GC hasn't run");

			GC.Collect();
			GC.WaitForPendingFinalizers();

			Assert.True(list.AddObject(), "GC run, but proxy should still hold a reference");

			_proxyForWeakToWeakTest = null;

			GC.Collect();
			GC.WaitForPendingFinalizers();

			Assert.False(list.AddObject(), "Proxy is gone and GC has run");
		}

		public class WeakCollectionChangedList : List<object>, INotifyCollectionChanged
		{
			List<WeakHandler> handlers = new List<WeakHandler>();

			public WeakCollectionChangedList()
			{

			}
			public event NotifyCollectionChangedEventHandler CollectionChanged
			{
				add { handlers.Add(new WeakHandler(this, value)); }
				remove { throw new NotImplementedException(); }
			}


			public bool AddObject()
			{
				bool invoked = false;
				var me = new object();
				Console.WriteLine($"Handler count is {handlers.Count}");
				foreach (var handler in handlers.ToList())
				{
					if (handler.IsActive)
					{
						invoked = true;
						handler.Handler.DynamicInvoke(this, new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, me));
					}
					else
					{
						Console.WriteLine($"Handler is inactive");
						handlers.Remove(handler);
					}
				}

				return invoked;
			}

			class WeakHandler
			{
				WeakReference source;
				WeakReference originalHandler;

				public bool IsActive
				{
					get { return this.source != null && this.source.IsAlive && this.originalHandler != null && this.originalHandler.IsAlive; }
				}

				public NotifyCollectionChangedEventHandler Handler
				{
					get
					{
						if (this.originalHandler == null)
						{
							return default(NotifyCollectionChangedEventHandler);
						}
						else
						{
							return (NotifyCollectionChangedEventHandler)this.originalHandler.Target;
						}
					}
				}

				public WeakHandler(object source, NotifyCollectionChangedEventHandler originalHandler)
				{
					this.source = new WeakReference(source);
					this.originalHandler = new WeakReference(originalHandler);
				}
			}
		}
	}
}
