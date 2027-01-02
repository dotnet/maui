using System;
using System.Collections.Generic;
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

	internal class RecordingTriggerAction : TriggerAction<BindableObject>
	{
		readonly List<string> _calls;
		readonly string _name;

		public RecordingTriggerAction(List<string> calls, string name)
		{
			_calls = calls;
			_name = name;
		}

		protected override void Invoke(BindableObject sender) => _calls.Add(_name);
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

		public static void Fire(BindableObject sender) => Pulse?.Invoke(sender, EventArgs.Empty);

		public static void ClearHandlers() => Pulse = null;
	}

	internal class MockViewWithWeakStaticEvent : Label
	{
		static WeakEventManager _publisher = new();

		public static event EventHandler Pulse
		{
			add => _publisher.AddEventHandler(value, nameof(Pulse));
			remove => _publisher.RemoveEventHandler(value, nameof(Pulse));
		}

		public static void Fire(BindableObject sender) => _publisher.HandleEvent(sender, EventArgs.Empty, nameof(Pulse));

		public static void ClearHandlers() => _publisher = new WeakEventManager();
	}

	internal class MockViewWithImmediateStaticEvent : Label
	{
		static EventHandler _pulse;

		public static MockViewWithImmediateStaticEvent Target { get; set; }
		public static int RemoveCount { get; private set; }
		public static int RemoveThreadId { get; private set; }

		public static event EventHandler Pulse
		{
			add
			{
				_pulse += value;
				if (Target is not null)
					value(Target, EventArgs.Empty);
			}
			remove
			{
				RemoveCount++;
				RemoveThreadId = Environment.CurrentManagedThreadId;
				_pulse -= value;
			}
		}

		public static int HandlerCount => _pulse?.GetInvocationList().Length ?? 0;

		public static void ClearHandlers()
		{
			Target = null;
			_pulse = null;
			RemoveCount = 0;
			RemoveThreadId = 0;
		}
	}

	internal class MockViewWithThrowingRemove : Label
	{
		static EventHandler _pulse;

		public static bool ThrowOnRemove { get; set; }

		public static event EventHandler Pulse
		{
			add => _pulse += value;
			remove
			{
				if (ThrowOnRemove)
					throw new InvalidOperationException("Cannot remove handler");
				_pulse -= value;
			}
		}

		public static int HandlerCount => _pulse?.GetInvocationList().Length ?? 0;

		public static void ClearHandlers()
		{
			ThrowOnRemove = false;
			_pulse = null;
		}
	}

	internal class MockViewWithInstancePulse : Label
	{
		public event EventHandler Pulse;
	}

	internal class AttachTriggerAction : TriggerAction<BindableObject>
	{
		readonly MockViewWithInstancePulse _target;
		readonly EventTrigger _trigger;

		public AttachTriggerAction(MockViewWithInstancePulse target, EventTrigger trigger)
		{
			_target = target;
			_trigger = trigger;
		}

		protected override void Invoke(BindableObject sender) => _target.Triggers.Add(_trigger);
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

		[Fact]
		public void DetachingViewWithoutEventDoesNotUnsubscribeAnotherView()
		{
			var target = new MockViewWithEvent();
			var missingEvent = new Label();
			var action = new CountingTriggerAction();
			var trigger = new EventTrigger { Event = nameof(MockViewWithEvent.MockEvent), Actions = { action } };
			target.Triggers.Add(trigger);
			missingEvent.Triggers.Add(trigger);

			missingEvent.Triggers.Remove(trigger);
			target.FireEvent();
			Assert.Equal(1, action.InvokeCount);

			target.Triggers.Remove(trigger);
			target.FireEvent();
			Assert.Equal(1, action.InvokeCount);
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
					Assert.Equal(batchSize, MockViewWithStaticEvent.HandlerCount);
				}

				var sweep = new MockViewWithStaticEvent();
				var sweepTrigger = new EventTrigger { Event = nameof(MockViewWithStaticEvent.Pulse) };
				sweep.Triggers.Add(sweepTrigger);
				Assert.Equal(1, MockViewWithStaticEvent.HandlerCount);
				sweep.Triggers.Remove(sweepTrigger);
				Assert.Equal(0, MockViewWithStaticEvent.HandlerCount);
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
				var sweep = new MockViewWithStaticEvent();
				var sweepTrigger = new EventTrigger { Event = nameof(MockViewWithStaticEvent.Pulse) };
				sweep.Triggers.Add(sweepTrigger);
				Assert.Equal(2, MockViewWithStaticEvent.HandlerCount);
				sweep.Triggers.Remove(sweepTrigger);
				Assert.Equal(1, MockViewWithStaticEvent.HandlerCount);
				GC.KeepAlive(liveTarget);
			}
			finally
			{
				liveTarget.Triggers.Remove(trigger);
				MockViewWithStaticEvent.ClearHandlers();
			}
		}

		[Fact, Category(TestCategory.Memory)]
		public void EventTrigger_Event_LiveAttachmentKeepsWeakStaticEventCallbackAlive()
		{
			var target = new MockViewWithWeakStaticEvent();
			var action = new CountingTriggerAction();
			var trigger = new EventTrigger { Event = nameof(MockViewWithWeakStaticEvent.Pulse), Actions = { action } };
			target.Triggers.Add(trigger);

			try
			{
				CollectTargets();
				MockViewWithWeakStaticEvent.Fire(target);
				Assert.Equal(1, action.InvokeCount);

				target.Triggers.Remove(trigger);
				MockViewWithWeakStaticEvent.Fire(target);
				Assert.Equal(1, action.InvokeCount);
				GC.KeepAlive(target);
			}
			finally
			{
				MockViewWithWeakStaticEvent.ClearHandlers();
			}
		}

		[Fact, Category(TestCategory.Memory)]
		public void EventTrigger_Event_PrunesTheCollectedTargetWithoutReorderingCallbacks()
		{
			var calls = new List<string>();
			var triggerA = new EventTrigger
			{
				Event = nameof(MockViewWithStaticEvent.Pulse),
				Actions = { new RecordingTriggerAction(calls, "A") }
			};
			var triggerB = new EventTrigger
			{
				Event = nameof(MockViewWithStaticEvent.Pulse),
				Actions = { new RecordingTriggerAction(calls, "B") }
			};
			var firstA = AttachTransientStaticEventTarget(triggerA);
			var targetB = new MockViewWithStaticEvent();
			var secondA = new MockViewWithStaticEvent();
			var sweep = new MockViewWithStaticEvent();
			var sweepTrigger = new EventTrigger { Event = nameof(MockViewWithStaticEvent.Pulse) };

			try
			{
				targetB.Triggers.Add(triggerB);
				secondA.Triggers.Add(triggerA);
				CollectTargets();
				Assert.False(firstA.IsAlive);

				sweep.Triggers.Add(sweepTrigger);
				MockViewWithStaticEvent.Fire(targetB);
				Assert.Equal(new[] { "B", "A" }, calls);
			}
			finally
			{
				sweep.Triggers.Remove(sweepTrigger);
				secondA.Triggers.Remove(triggerA);
				targetB.Triggers.Remove(triggerB);
				MockViewWithStaticEvent.ClearHandlers();
			}
		}

		[Fact]
		public void EventTrigger_Event_DetachingOneTriggerPreservesAnotherOnSameView()
		{
			var calls = new List<string>();
			var target = new MockViewWithStaticEvent();
			var triggerA = new EventTrigger
			{
				Event = nameof(MockViewWithStaticEvent.Pulse),
				Actions = { new RecordingTriggerAction(calls, "A") }
			};
			var triggerB = new EventTrigger
			{
				Event = nameof(MockViewWithStaticEvent.Pulse),
				Actions = { new RecordingTriggerAction(calls, "B") }
			};

			try
			{
				target.Triggers.Add(triggerA);
				target.Triggers.Add(triggerB);
				target.Triggers.Remove(triggerA);

				Assert.Equal(1, MockViewWithStaticEvent.HandlerCount);
				MockViewWithStaticEvent.Fire(target);
				Assert.Equal(new[] { "B" }, calls);
				Assert.Contains(triggerB, target.Triggers);
			}
			finally
			{
				target.Triggers.Remove(triggerB);
				MockViewWithStaticEvent.ClearHandlers();
			}
		}

		[Fact, Category(TestCategory.Memory)]
		public void EventTrigger_Event_RegistryDoesNotRetainTriggerAfterPublisherClearsHandlers()
		{
			var trigger = AttachTransientTriggerAndClearPublisher();
			CollectTargets();

			Assert.False(trigger.IsAlive);
			Assert.Equal(0, MockViewWithStaticEvent.HandlerCount);
		}

		[Fact, Category(TestCategory.Memory)]
		public void EventTrigger_Event_FailedPruneDoesNotBlockNewAttachment()
		{
			var staleTrigger = new EventTrigger { Event = nameof(MockViewWithThrowingRemove.Pulse) };
			var newTrigger = new EventTrigger { Event = nameof(MockViewWithThrowingRemove.Pulse) };

			try
			{
				var staleTarget = AttachTransientThrowingRemoveTarget(staleTrigger);
				CollectTargets();
				Assert.False(staleTarget.IsAlive);

				MockViewWithThrowingRemove.ThrowOnRemove = true;
				var newTarget = new MockViewWithThrowingRemove();
				newTarget.Triggers.Add(newTrigger);
				Assert.Equal(2, MockViewWithThrowingRemove.HandlerCount);

				MockViewWithThrowingRemove.ThrowOnRemove = false;
				var sweep = new MockViewWithThrowingRemove();
				sweep.Triggers.Add(newTrigger);
				Assert.Equal(2, MockViewWithThrowingRemove.HandlerCount);
				sweep.Triggers.Remove(newTrigger);
				newTarget.Triggers.Remove(newTrigger);
				Assert.Equal(0, MockViewWithThrowingRemove.HandlerCount);
				GC.KeepAlive(staleTrigger);
			}
			finally
			{
				MockViewWithThrowingRemove.ClearHandlers();
			}
		}

		[Fact, Category(TestCategory.Memory)]
		public void EventTrigger_Event_ReentrantAddTracksOriginalStaticRegistration()
		{
			var instanceTarget = new MockViewWithInstancePulse();
			var trigger = new EventTrigger { Event = nameof(MockViewWithImmediateStaticEvent.Pulse) };
			trigger.Actions.Add(new AttachTriggerAction(instanceTarget, trigger));

			try
			{
				var target = CreateImmediateStaticEventTarget(trigger);
				CollectTargets();
				Assert.False(target.IsAlive);
				Assert.Equal(0, MockViewWithImmediateStaticEvent.RemoveCount);

				var sweep = new MockViewWithImmediateStaticEvent();
				var sweepTrigger = new EventTrigger { Event = nameof(MockViewWithImmediateStaticEvent.Pulse) };
				var subscribingThread = Environment.CurrentManagedThreadId;
				sweep.Triggers.Add(sweepTrigger);
				Assert.Equal(1, MockViewWithImmediateStaticEvent.HandlerCount);
				Assert.Equal(1, MockViewWithImmediateStaticEvent.RemoveCount);
				Assert.Equal(subscribingThread, MockViewWithImmediateStaticEvent.RemoveThreadId);
				sweep.Triggers.Remove(sweepTrigger);
				Assert.Equal(0, MockViewWithImmediateStaticEvent.HandlerCount);
				GC.KeepAlive(instanceTarget);
			}
			finally
			{
				instanceTarget.Triggers.Remove(trigger);
				MockViewWithImmediateStaticEvent.ClearHandlers();
			}
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference CreateImmediateStaticEventTarget(EventTrigger trigger)
		{
			var target = new MockViewWithImmediateStaticEvent();
			var reference = new WeakReference(target);
			MockViewWithImmediateStaticEvent.Target = target;
			try
			{
				target.Triggers.Add(trigger);
			}
			finally
			{
				MockViewWithImmediateStaticEvent.Target = null;
			}
			return reference;
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference AttachTransientStaticEventTarget(EventTrigger trigger)
		{
			var target = new MockViewWithStaticEvent();
			target.Triggers.Add(trigger);
			return new WeakReference(target);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference AttachTransientTriggerAndClearPublisher()
		{
			var target = new MockViewWithStaticEvent();
			var trigger = new EventTrigger { Event = nameof(MockViewWithStaticEvent.Pulse) };
			target.Triggers.Add(trigger);
			var reference = new WeakReference(trigger);
			MockViewWithStaticEvent.ClearHandlers();
			return reference;
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference AttachTransientThrowingRemoveTarget(EventTrigger trigger)
		{
			var target = new MockViewWithThrowingRemove();
			target.Triggers.Add(trigger);
			return new WeakReference(target);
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