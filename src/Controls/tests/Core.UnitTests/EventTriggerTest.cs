using System;
using System.Runtime.CompilerServices;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	internal class MockTriggerAction : TriggerAction<BindableObject>
	{
		public bool Invoked { get; set; }

		protected override void Invoke(BindableObject sender)
		{
			Invoked = true;
		}
	}

	internal class CountingTriggerAction : TriggerAction<BindableObject>
	{
		public int InvokeCount { get; private set; }

		protected override void Invoke(BindableObject sender)
		{
			InvokeCount++;
		}
	}

	internal class MockBindableWithEvent : VisualElement
	{
		public void FireEvent()
		{
			if (MockEvent != null)
				MockEvent(this, EventArgs.Empty);
		}

		public void FireEvent2()
		{
			if (MockEvent2 != null)
				MockEvent2(this, EventArgs.Empty);
		}

		public event EventHandler MockEvent;
		public event EventHandler MockEvent2;
	}

	internal class MockViewWithEvent : View
	{
		public void FireEvent()
		{
			MockEvent?.Invoke(this, EventArgs.Empty);
		}

		public event EventHandler MockEvent;
	}

	internal class MockViewWithStaticEvent : Label
	{
		public static event EventHandler Pulse;

		public static int HandlerCount => Pulse?.GetInvocationList().Length ?? 0;

		public static void ClearHandlers() => Pulse = null;
	}


	public class EventTriggerTest : BaseTestFixture
	{
		public EventTriggerTest()
		{
			// Required so Application.Current.Resources is available — this is the
			// condition under which the double-attachment bug manifests.
			ApplicationExtensions.CreateAndSetMockApplication();
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				Application.ClearCurrent();
			}

			base.Dispose(disposing);
		}
		[Fact]
		public void TestTriggerActionInvoked()
		{
			var bindable = new MockBindableWithEvent();
			var triggeraction = new MockTriggerAction();
			var eventtrigger = new EventTrigger() { Event = "MockEvent", Actions = { triggeraction } };
			var collection = bindable.Triggers;
			Assert.Null(bindable._triggerSpecificity);
			collection.Add(eventtrigger);

			Assert.False(triggeraction.Invoked);
			bindable.FireEvent();
			Assert.True(triggeraction.Invoked);
			Assert.Null(bindable._triggerSpecificity);

			collection.Remove(eventtrigger);
			triggeraction.Invoked = false;
			bindable.FireEvent();
			Assert.False(triggeraction.Invoked);
			Assert.Null(bindable._triggerSpecificity);

			collection.Add(eventtrigger);
			bindable.FireEvent();
			Assert.True(triggeraction.Invoked);
			Assert.Null(bindable._triggerSpecificity);
		}

		[Fact]
		public void TestChangeEventOnEventTrigger()
		{
			var bindable = new MockBindableWithEvent();
			var triggeraction = new MockTriggerAction();
			var eventtrigger = new EventTrigger { Event = "MockEvent", Actions = { triggeraction } };
			var collection = bindable.Triggers;
			collection.Add(eventtrigger);

			triggeraction.Invoked = false;
			Assert.False(triggeraction.Invoked);
			bindable.FireEvent();
			Assert.True(triggeraction.Invoked);

			triggeraction.Invoked = false;
			Assert.False(triggeraction.Invoked);
			bindable.FireEvent2();
			Assert.False(triggeraction.Invoked);

			Assert.Throws<InvalidOperationException>(() => eventtrigger.Event = "MockEvent2");
		}

		// Regression test for https://github.com/dotnet/maui/issues/24152
		// EventTrigger in a global (implicit) style should fire exactly once per event,
		// not twice due to double-application in MergedStyle constructor.
		[Fact]
		public void EventTriggerInImplicitStyleFiresOnce()
		{
			var triggerAction = new CountingTriggerAction();
			var implicitStyle = new Style(typeof(MockViewWithEvent))
			{
				Triggers = { new EventTrigger { Event = "MockEvent", Actions = { triggerAction } } }
			};

			// The bug only manifests when the implicit style is in Application.Current.Resources
			// (e.g., defined in App.xaml / Styles.xaml). The TryGetResource fallback resolves
			// the style synchronously during MergedStyle.RegisterImplicitStyles(), causing Apply()
			// to be called once there AND again in the MergedStyle constructor — registering the
			// event handler twice.
			Application.Current.Resources.Add(implicitStyle);

			var view = new MockViewWithEvent();
			view.FireEvent();

			Assert.Equal(1, triggerAction.InvokeCount);
		}

		[Fact, Category(TestCategory.Memory)]
		public void EventTrigger_Event_DoesNotRetainDeadStaticEventRegistrations()
		{
			const int batchSize = 20;
			var trigger = new EventTrigger { Event = nameof(MockViewWithStaticEvent.Pulse) };

			try
			{
				var control = CreateStaticEventTargets(trigger, batchSize, attach: false);
				CollectTargets();
				Assert.All(control, reference => Assert.False(reference.IsAlive));
				Assert.Equal(0, MockViewWithStaticEvent.HandlerCount);

				var detached = CreateStaticEventTargets(trigger, batchSize, attach: true, detach: true);
				CollectTargets();
				Assert.All(detached, reference => Assert.False(reference.IsAlive));
				Assert.Equal(0, MockViewWithStaticEvent.HandlerCount);

				for (var batch = 1; batch <= 3; batch++)
				{
					var targets = CreateStaticEventTargets(trigger, batchSize, attach: true);
					CollectTargets();
					Assert.All(targets, reference => Assert.False(reference.IsAlive));
					Assert.Equal(0, MockViewWithStaticEvent.HandlerCount);
				}

				GC.KeepAlive(trigger);
			}
			finally
			{
				MockViewWithStaticEvent.ClearHandlers();
			}
		}

		[Fact, Category(TestCategory.Memory)]
		public void EventTrigger_Event_CollectionPreservesLiveStaticEventRegistration()
		{
			var trigger = new EventTrigger { Event = nameof(MockViewWithStaticEvent.Pulse) };
			var liveTarget = new MockViewWithStaticEvent();
			liveTarget.Triggers.Add(trigger);

			try
			{
				var collected = CreateStaticEventTargets(trigger, 1, attach: true);
				CollectTargets();

				Assert.False(collected[0].IsAlive);
				Assert.Equal(1, MockViewWithStaticEvent.HandlerCount);
				GC.KeepAlive(liveTarget);
			}
			finally
			{
				liveTarget.Triggers.Remove(trigger);
				MockViewWithStaticEvent.ClearHandlers();
			}
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference[] CreateStaticEventTargets(EventTrigger trigger, int count, bool attach, bool detach = false)
		{
			var references = new WeakReference[count];
			for (var i = 0; i < count; i++)
			{
				var target = new MockViewWithStaticEvent();
				references[i] = new WeakReference(target);
				if (attach)
					target.Triggers.Add(trigger);
				if (detach)
					target.Triggers.Remove(trigger);
			}

			return references;
		}

		static void CollectTargets()
		{
			for (var i = 0; i < 3; i++)
			{
				GC.Collect();
				GC.WaitForPendingFinalizers();
				GC.Collect();
			}
		}
	}
}