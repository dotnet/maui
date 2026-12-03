using System;
using System.Collections.Generic;
using System.ComponentModel;
using Microsoft.Maui.Controls.Internals;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class ScalableEventHandlerTests
	{
		const int ManyHandlers = ScalableEventHandler.ListThreshold * 4;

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
