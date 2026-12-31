using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class ScalableEventHandlerTests
	{
		const int ManyHandlers = ScalableEventHandler.ListThreshold * 4;
		static readonly TimeSpan BarrierTimeout = TimeSpan.FromSeconds(30);

		[Fact]
		public void InvokesHandlersInSubscriptionOrderPastThreshold()
		{
			var handlers = new ScalableEventHandler<EventHandler>();
			var calls = new List<int>();
			for (var i = 0; i < ManyHandlers; i++)
			{
				var index = i;
				handlers.Add((s, e) => calls.Add(index));
			}

			handlers.Invoke(this, EventArgs.Empty);

			Assert.Equal(ManyHandlers, calls.Count);
			for (var i = 0; i < ManyHandlers; i++)
				Assert.Equal(i, calls[i]);
		}

		[Theory]
		[InlineData(0)]
		[InlineData(1)]
		[InlineData(ScalableEventHandler.ListThreshold)]
		[InlineData(ManyHandlers)]
		public void GetInvocationListReturnsHandlersInOrder(int count)
		{
			var handlers = new ScalableEventHandler<EventHandler>();
			var expected = new EventHandler[count];
			for (var i = 0; i < count; i++)
				handlers.Add(expected[i] = (s, e) => { });

			Assert.Equal(expected, handlers.GetInvocationList());
		}

		[Fact]
		public void RemoveRemovesLastMatchingSubscription()
		{
			var handlers = new ScalableEventHandler<EventHandler>();
			var calls = new List<string>();
			EventHandler repeated = (s, e) => calls.Add("repeated");
			handlers.Add(repeated);
			for (var i = 0; i < ManyHandlers; i++)
				handlers.Add((s, e) => calls.Add("other"));
			handlers.Add(repeated);

			handlers.Remove(repeated);
			handlers.Invoke(this, EventArgs.Empty);

			Assert.Equal("repeated", calls[0]);
			Assert.Equal(ManyHandlers + 1, calls.Count);
		}

		[Fact]
		public void RaiseInvokesSnapshotWhenHandlersChangeSubscriptions()
		{
			var handlers = new ScalableEventHandler<EventHandler>();
			var calls = 0;
			var added = 0;
			EventHandler self = null;
			self = (s, e) =>
			{
				calls++;
				handlers.Remove(self);
				handlers.Add((s2, e2) => added++);
			};
			for (var i = 0; i < ManyHandlers; i++)
				handlers.Add(self);

			handlers.Invoke(this, EventArgs.Empty);

			Assert.Equal(ManyHandlers, calls);
			Assert.Equal(0, added);
			handlers.Invoke(this, EventArgs.Empty);
			Assert.Equal(ManyHandlers, added);
		}

		[Fact]
		public void MulticastValuesAreAddedAndRemovedAsAWhole()
		{
			var handlers = new ScalableEventHandler<EventHandler>();
			var calls = new List<string>();
			for (var i = 0; i < ManyHandlers; i++)
				handlers.Add((s, e) => calls.Add("single"));
			EventHandler multicast = (s, e) => calls.Add("a");
			multicast += (s, e) => calls.Add("b");

			handlers.Add(multicast);
			handlers.Invoke(this, EventArgs.Empty);
			Assert.Equal(new[] { "a", "b" }, calls.GetRange(ManyHandlers, 2));

			calls.Clear();
			handlers.Remove(multicast);
			handlers.Invoke(this, EventArgs.Empty);
			Assert.Equal(ManyHandlers, calls.Count);
			Assert.DoesNotContain("a", calls);
		}

		[Fact]
		public void RemovingAllHandlersEmptiesTheStore()
		{
			var handlers = new ScalableEventHandler<EventHandler>();
			var all = new EventHandler[ManyHandlers];
			for (var i = 0; i < all.Length; i++)
				handlers.Add(all[i] = (s, e) => { });

			foreach (var handler in all)
				handlers.Remove(handler);

			Assert.False(handlers.HasHandlers);
		}

		[Fact]
		public void RemovingAllButOneHandlerReleasesTheList()
		{
			var handlers = new ScalableEventHandler<EventHandler>();
			EventHandler survivor = (_, _) => { };
			EventHandler removed = (_, _) => { };
			handlers.Add(survivor);
			for (var i = 0; i < ManyHandlers; i++)
				handlers.Add(removed);

			for (var i = 0; i < ManyHandlers; i++)
				handlers.Remove(removed);

			Assert.Same(survivor, handlers.Handlers);
		}

		[Fact]
		public void PropertyChangingRemovesLastEquivalentDelegateAndMulticastSequence()
		{
			var label = new Label();
			var calls = new List<int>();
			void Record(object sender, PropertyChangingEventArgs args) => calls.Add(1);
			var first = new PropertyChangingEventHandler(Record);
			var equivalent = new PropertyChangingEventHandler(Record);
			Assert.NotSame(first, equivalent);
			Assert.Equal(first, equivalent);
			PropertyChangingEventHandler second = (_, _) => calls.Add(2);
			PropertyChangingEventHandler marker = (_, _) => calls.Add(3);
			for (var i = 0; i < ManyHandlers; i++)
				label.PropertyChanging += static (_, _) => { };

			label.PropertyChanging += first;
			label.PropertyChanging += second;
			label.PropertyChanging += marker;
			label.PropertyChanging += equivalent;
			label.PropertyChanging += second;
			label.PropertyChanging += equivalent;
			label.PropertyChanging -= first;
			label.PropertyChanging -= first + second;

			label.Text = "changed";
			Assert.Equal(new[] { 1, 2, 3 }, calls);
		}

		[Fact]
		public void ConcurrentAddAndRemoveDoNotLoseHandlers()
		{
			const int threads = 8;
			const int handlersPerThread = 200;
			const int iterations = 20;

			for (var iteration = 0; iteration < iterations; iteration++)
			{
				var label = new Label();
				int propertyChangedCalls = 0, bindingContextCalls = 0, parentSetCalls = 0;
				var handlers = new (PropertyChangedEventHandler propertyChanged, EventHandler bindingContextChanged, EventHandler parentSet)[threads, handlersPerThread];
				for (var t = 0; t < threads; t++)
					for (var i = 0; i < handlersPerThread; i++)
						handlers[t, i] = (
							(s, e) => { if (e.PropertyName == nameof(Label.Text)) Interlocked.Increment(ref propertyChangedCalls); },
							(s, e) => Interlocked.Increment(ref bindingContextCalls),
							(s, e) => Interlocked.Increment(ref parentSetCalls));

				using var added = new Barrier(threads + 1);
				using var removing = new Barrier(threads + 1);
				var tasks = new Task[threads];
				for (var t = 0; t < threads; t++)
				{
					var thread = t;
					tasks[t] = Task.Factory.StartNew(() =>
					{
						// Interleave adds with removals of earlier handlers so both race with the other threads.
						for (var i = 0; i < handlersPerThread; i++)
						{
							label.PropertyChanged += handlers[thread, i].propertyChanged;
							label.BindingContextChanged += handlers[thread, i].bindingContextChanged;
							label.ParentSet += handlers[thread, i].parentSet;
							if (i % 2 == 1)
							{
								label.PropertyChanged -= handlers[thread, i - 1].propertyChanged;
								label.BindingContextChanged -= handlers[thread, i - 1].bindingContextChanged;
								label.ParentSet -= handlers[thread, i - 1].parentSet;
							}
						}
						// Time out rather than hang the test run if another participant failed.
						if (!added.SignalAndWait(BarrierTimeout) || !removing.SignalAndWait(BarrierTimeout))
							throw new TimeoutException();
						for (var i = 1; i < handlersPerThread; i += 2)
						{
							label.PropertyChanged -= handlers[thread, i].propertyChanged;
							label.BindingContextChanged -= handlers[thread, i].bindingContextChanged;
							label.ParentSet -= handlers[thread, i].parentSet;
						}
					}, TaskCreationOptions.LongRunning);
				}

				if (!added.SignalAndWait(BarrierTimeout))
					Task.WaitAll(tasks);
				Assert.All(tasks, task => Assert.False(task.IsFaulted));
				label.Text = "changed";
				label.BindingContext = new object();
				label.Parent = new ContentView();
				// Each event fires once, and half of each thread's handlers remain subscribed.
				const int remaining = threads * handlersPerThread / 2;
				Assert.Equal(remaining, propertyChangedCalls);
				Assert.Equal(remaining, bindingContextCalls);
				Assert.Equal(remaining, parentSetCalls);
				Assert.True(removing.SignalAndWait(BarrierTimeout));
				Task.WaitAll(tasks);

				label.Text = "changed again";
				label.BindingContext = new object();
				label.Parent = new ContentView();
				Assert.Equal(remaining, propertyChangedCalls);
				Assert.Equal(remaining, bindingContextCalls);
				Assert.Equal(remaining, parentSetCalls);
			}
		}

		[Fact]
		public void UnsubscribingManyBindableObjectHandlersDoesNotCopyInvocationLists()
		{
			const int count = 1000;
			var bindable = new Label();
			var propertyChanged = new PropertyChangedEventHandler[count];
			var bindingContextChanged = new EventHandler[count];
			for (var i = 0; i < count; i++)
			{
				var index = i;
				propertyChanged[i] = (s, e) => GC.KeepAlive(index);
				bindingContextChanged[i] = (s, e) => GC.KeepAlive(index);
				bindable.PropertyChanged += propertyChanged[i];
				bindable.BindingContextChanged += bindingContextChanged[i];
			}

			long before = GC.GetAllocatedBytesForCurrentThread();
			for (var i = 0; i < count; i++)
			{
				bindable.PropertyChanged -= propertyChanged[i];
				bindable.BindingContextChanged -= bindingContextChanged[i];
			}
			long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

			// Delegate.Remove allocated a new invocation list per removal: about 8 MB here.
			Assert.Equal(0, allocated);
		}
	}
}
