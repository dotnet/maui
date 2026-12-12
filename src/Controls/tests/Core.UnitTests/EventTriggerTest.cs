using System;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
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

	internal sealed class MockViewWithForwardedEvent : View
	{
		public MockViewWithEvent Inner { get; } = new();

		public event EventHandler Forwarded
		{
			add => Inner.MockEvent += value;
			remove => Inner.MockEvent -= value;
		}
	}

	internal delegate void CustomEventHandler(int number, ref string text, out bool accepted);

	internal class MockViewWithCustomEvent : View
	{
		public bool FireEvent(int number, ref string text)
		{
			var accepted = false;
			CustomEvent?.Invoke(number, ref text, out accepted);
			return accepted;
		}

		public event CustomEventHandler CustomEvent;
	}

	internal sealed class MockDerivedViewWithInheritedCustomEvent : MockViewWithCustomEvent
	{
	}

	internal class MockViewWithStaticEvent : View
	{
		public static void FireEvent()
			=> StaticMockEvent?.Invoke(null, EventArgs.Empty);

		public static event EventHandler StaticMockEvent;
	}

	internal class MockDerivedViewWithEvent : MockViewWithEvent
	{
		public void FireHiddenEvent()
			=> MockEvent?.Invoke(this, EventArgs.Empty);

		public new event EventHandler MockEvent;
	}

	internal class MockViewWithVirtualCustomEvent : View
	{
		public virtual event CustomEventHandler CustomEvent;

		public virtual bool FireEvent(int number, ref string text)
		{
			var accepted = false;
			CustomEvent?.Invoke(number, ref text, out accepted);
			return accepted;
		}
	}

	internal sealed class MockDerivedViewOverridingCustomEvent : MockViewWithVirtualCustomEvent
	{
		public override event CustomEventHandler CustomEvent;

		public override bool FireEvent(int number, ref string text)
		{
			var accepted = false;
			CustomEvent?.Invoke(number, ref text, out accepted);
			return accepted;
		}
	}


	public class EventTriggerTest : BaseTestFixture
	{
		[Fact, Category(TestCategory.Memory)]
		public async Task SharedEventTriggerPrunesCollectedTargetsOnAttach()
		{
			var trigger = new EventTrigger { Event = nameof(MockViewWithEvent.MockEvent) };
			var action = new CountingTriggerAction();
			trigger.Actions.Add(action);
			var style = new Style(typeof(MockViewWithEvent)) { Triggers = { trigger } };
			var reference = CreateStyledViews(style, 100);
			Assert.False(await reference.WaitForCollect());
			reference = CreateStyledViews(style, 32);
			Assert.False(await reference.WaitForCollect());

			var view = new MockViewWithEvent { Style = style };
			view.FireEvent();
			Assert.Equal(1, action.InvokeCount);
			view.Style = null;
			view.FireEvent();
			Assert.Equal(1, action.InvokeCount);
			GC.KeepAlive(style);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference CreateStyledViews(Style style, int count)
		{
			WeakReference reference = null;
			for (int i = 0; i < count; i++)
				reference = new(new MockViewWithEvent { Style = style });
			return reference;
		}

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
		public void MutableEventCanChangeBeforeAttachment()
		{
			var eventTrigger = new EventTrigger
			{
				Event = "MockEvent"
			};

			eventTrigger.Event = "MockEvent2";

			Assert.Equal("MockEvent2", eventTrigger.Event);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void CreatedEventTriggerUsesExactDelegateAndDetaches(bool useDerivedTarget)
		{
			var view = useDerivedTarget ? new MockDerivedViewWithInheritedCustomEvent() : new MockViewWithCustomEvent();
			var action = new CountingTriggerAction();
			var eventTrigger = EventTrigger.Create<MockViewWithCustomEvent, CustomEventHandler>(
				"CustomEvent",
				static (target, handler) => target.CustomEvent += handler,
				static (target, handler) => target.CustomEvent -= handler,
				static invoke => (CustomEventHandler)((int number, ref string text, out bool accepted) =>
				{
					accepted = true;
					invoke();
				}));
			eventTrigger.Actions.Add(action);
			Assert.Equal(typeof(MockViewWithCustomEvent), eventTrigger.TargetType);
			Assert.Equal("CustomEvent", eventTrigger.Event);
			Assert.False(eventTrigger.IsSealed);
			Assert.Throws<InvalidOperationException>(() => eventTrigger.Event = "OtherEvent");

			view.Triggers.Add(eventTrigger);
			var text = "value";
			Assert.True(view.FireEvent(42, ref text));
			Assert.Equal(1, action.InvokeCount);

			view.Triggers.Remove(eventTrigger);
			Assert.False(view.FireEvent(42, ref text));
			Assert.Equal(1, action.InvokeCount);
		}

		[Fact]
		public void CreatedEventTriggerTracksStaticEventPerTarget()
		{
			var action = new CountingTriggerAction();
			var eventTrigger = EventTrigger.Create<MockViewWithStaticEvent, EventHandler>(
				"StaticMockEvent",
				static (_, handler) => MockViewWithStaticEvent.StaticMockEvent += handler,
				static (_, handler) => MockViewWithStaticEvent.StaticMockEvent -= handler,
				static invoke => (sender, args) => invoke(),
				isStaticEvent: true);
			eventTrigger.Actions.Add(action);
			var first = new MockViewWithStaticEvent();
			var second = new MockViewWithStaticEvent();
			first.Triggers.Add(eventTrigger);
			second.Triggers.Add(eventTrigger);

			MockViewWithStaticEvent.FireEvent();
			Assert.Equal(2, action.InvokeCount);

			first.Triggers.Remove(eventTrigger);
			MockViewWithStaticEvent.FireEvent();
			Assert.Equal(3, action.InvokeCount);

			second.Triggers.Remove(eventTrigger);
			MockViewWithStaticEvent.FireEvent();
			Assert.Equal(3, action.InvokeCount);
		}

		[Fact]
		public void CreatedEventTriggerUsesRuntimeEventForDerivedTarget()
		{
			var action = new CountingTriggerAction();
			var eventTrigger = EventTrigger.Create<MockViewWithEvent, EventHandler>(
				"MockEvent",
				static (target, handler) => target.MockEvent += handler,
				static (target, handler) => target.MockEvent -= handler,
				static invoke => (sender, args) => invoke());
			eventTrigger.Actions.Add(action);
			var view = new MockDerivedViewWithEvent();
			view.Triggers.Add(eventTrigger);

			view.FireHiddenEvent();
			Assert.Equal(1, action.InvokeCount);

			view.FireEvent();
			Assert.Equal(1, action.InvokeCount);
			view.Triggers.Remove(eventTrigger);
		}

		[Fact]
		public void CreatedEventTriggerUsesSuppliedDelegatesForOverriddenEvent()
		{
			var action = new CountingTriggerAction();
			var eventTrigger = EventTrigger.Create<MockViewWithVirtualCustomEvent, CustomEventHandler>(
				"CustomEvent",
				static (target, handler) => target.CustomEvent += handler,
				static (target, handler) => target.CustomEvent -= handler,
				static invoke => (CustomEventHandler)((int number, ref string text, out bool accepted) =>
				{
					accepted = true;
					invoke();
				}));
			eventTrigger.Actions.Add(action);
			var view = new MockDerivedViewOverridingCustomEvent();
			view.Triggers.Add(eventTrigger);

			var text = "value";
			Assert.True(view.FireEvent(42, ref text));
			Assert.Equal(1, action.InvokeCount);

			view.Triggers.Remove(eventTrigger);
			Assert.False(view.FireEvent(42, ref text));
			Assert.Equal(1, action.InvokeCount);
		}

		[Fact]
		public void CreatedEventTriggerSkipsHiddenEventWhenReflectionSwitchDisabled()
		{
			const string switchName = "Microsoft.Maui.EventTrigger.HiddenEventReflectionSupported";
			var hadSwitch = AppContext.TryGetSwitch(switchName, out var previous);
			AppContext.SetSwitch(switchName, false);
			try
			{
				var action = new CountingTriggerAction();
				var eventTrigger = EventTrigger.Create<MockViewWithEvent, EventHandler>(
					"MockEvent",
					static (target, handler) => target.MockEvent += handler,
					static (target, handler) => target.MockEvent -= handler,
					static invoke => (sender, args) => invoke());
				eventTrigger.Actions.Add(action);
				var view = new MockDerivedViewWithEvent();
				view.Triggers.Add(eventTrigger);

				view.FireHiddenEvent();
				Assert.Equal(0, action.InvokeCount);
				view.FireEvent();
				Assert.Equal(1, action.InvokeCount);

				view.Triggers.Remove(eventTrigger);
				view.FireEvent();
				view.FireHiddenEvent();
				Assert.Equal(1, action.InvokeCount);
			}
			finally
			{
				// AppContext cannot remove a switch; true restores the default enabled behavior.
				AppContext.SetSwitch(switchName, !hadSwitch || previous);
			}
		}

		[Fact]
		public async Task ReflectionEventTriggerDoesNotRetainOwnerOfForwardedEvent()
		{
			var inner = new MockViewWithEvent();
			var (ownerReference, triggerReference) = CreateForwardedEventSubscription(inner);

			Assert.False(await ownerReference.WaitForCollect());
			Assert.False(await triggerReference.WaitForCollect());

			inner.FireEvent();
			GC.KeepAlive(inner);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static (WeakReference Owner, WeakReference Trigger) CreateForwardedEventSubscription(MockViewWithEvent inner)
		{
			var owner = new MockViewWithExternalForwardedEvent(inner);
			var trigger = new EventTrigger
			{
				Event = nameof(MockViewWithExternalForwardedEvent.Forwarded),
				Actions = { new CountingTriggerAction() }
			};
			owner.Triggers.Add(trigger);
			inner.FireEvent();
			Assert.Equal(1, ((CountingTriggerAction)trigger.Actions[0]).InvokeCount);
			return (new WeakReference(owner), new WeakReference(trigger));
		}

		sealed class MockViewWithExternalForwardedEvent(MockViewWithEvent inner) : View
		{
			public event EventHandler Forwarded
			{
				add => inner.MockEvent += value;
				remove => inner.MockEvent -= value;
			}
		}

		[Fact]
		public async Task CreatedEventTriggerInRootedStyleDoesNotRetainTarget()
		{
			var eventTrigger = EventTrigger.Create<MockViewWithEvent, EventHandler>(
				"MockEvent",
				static (target, handler) => target.MockEvent += handler,
				static (target, handler) => target.MockEvent -= handler,
				static invoke => (sender, args) => invoke());
			var action = new CountingTriggerAction();
			eventTrigger.Actions.Add(action);
			var style = new Style(typeof(MockViewWithEvent))
			{
				Triggers = { eventTrigger }
			};

			var viewReference = ApplyStyleToNewView(style, action);

			Assert.False(await viewReference.WaitForCollect());
			GC.KeepAlive(style);
			GC.KeepAlive(eventTrigger);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static WeakReference ApplyStyleToNewView(Style style, CountingTriggerAction action)
		{
			var view = new MockViewWithEvent { Style = style };
			view.FireEvent();
			Assert.Equal(1, action.InvokeCount);
			return new WeakReference(view);
		}

		[Fact]
		public void ReflectionEventTriggerPassesForwardedBindableSender()
		{
			var owner = new MockViewWithForwardedEvent();
			var action = new CaptureEventSenderAction();
			var counter = new CountingTriggerAction();
			var trigger = new EventTrigger
			{
				Event = nameof(MockViewWithForwardedEvent.Forwarded),
				Actions = { action, counter }
			};
			owner.Triggers.Add(trigger);

			owner.Inner.FireEvent();

			Assert.Same(owner.Inner, action.Sender);
			Assert.Equal(1, counter.InvokeCount);

			owner.Triggers.Remove(trigger);
			owner.Inner.FireEvent();
			Assert.Equal(1, counter.InvokeCount);
		}

		sealed class CaptureEventSenderAction : TriggerAction<BindableObject>
		{
			public BindableObject Sender { get; private set; }

			protected override void Invoke(BindableObject sender) => Sender = sender;
		}

		[Fact]
		public void ReflectionEventTriggerUsesAssociatedTargetForStaticEvent()
		{
			var action = new CountingTriggerAction();
			var eventTrigger = new EventTrigger
			{
				Event = "StaticMockEvent",
				Actions = { action }
			};
			var view = new MockViewWithStaticEvent();
			view.Triggers.Add(eventTrigger);

			MockViewWithStaticEvent.FireEvent();
			Assert.Equal(1, action.InvokeCount);

			view.Triggers.Remove(eventTrigger);
			MockViewWithStaticEvent.FireEvent();
			Assert.Equal(1, action.InvokeCount);
		}

		[Fact]
		public async Task StaticCreatedEventTriggerDoesNotRetainOwners()
		{
			var source = new TestStaticEventSource();
			var (viewReference, triggerReference) = CreateStaticEventSubscription(source);
			var liveOwner = new MockViewWithStaticEvent();
			var liveTrigger = CreateStaticEventTrigger(source);
			var action = new CountingTriggerAction();
			liveTrigger.Actions.Add(action);
			liveOwner.Triggers.Add(liveTrigger);
			Assert.Equal(2, source.SubscriberCount);

			Assert.False(await viewReference.WaitForCollect());
			Assert.False(await triggerReference.WaitForCollect());

			source.Raise();
			Assert.Equal(1, source.SubscriberCount);
			Assert.Equal(1, action.InvokeCount);
			source.Raise();
			Assert.Equal(1, source.SubscriberCount);
			Assert.Equal(2, action.InvokeCount);
			liveOwner.Triggers.Remove(liveTrigger);
			Assert.Equal(0, source.SubscriberCount);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		static (WeakReference View, WeakReference Trigger) CreateStaticEventSubscription(TestStaticEventSource source)
		{
			var view = new MockViewWithStaticEvent();
			var trigger = CreateStaticEventTrigger(source);
			view.Triggers.Add(trigger);
			return (new WeakReference(view), new WeakReference(trigger));
		}

		static EventTrigger CreateStaticEventTrigger(TestStaticEventSource source)
			=> EventTrigger.Create<MockViewWithStaticEvent, EventHandler>(
				nameof(TestStaticEventSource.Raised),
				(_, handler) => source.Raised += handler,
				(_, handler) => source.Raised -= handler,
				static invoke => (sender, args) => invoke(),
				isStaticEvent: true);

		sealed class TestStaticEventSource
		{
			public event EventHandler Raised;

			public int SubscriberCount => Raised?.GetInvocationList().Length ?? 0;

			public void Raise() => Raised?.Invoke(null, EventArgs.Empty);
		}

		// Regression test for https://github.com/dotnet/maui/issues/24152
		// EventTrigger in a global (implicit) style should fire exactly once per event,
		// not twice due to double-application in MergedStyle constructor.
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void EventTriggerInImplicitStyleFiresOnce(bool generatedSubscription)
		{
			var triggerAction = new CountingTriggerAction();
			EventTrigger eventTrigger = generatedSubscription
				? EventTrigger.Create<MockViewWithEvent, EventHandler>(
					"MockEvent",
					static (target, handler) => target.MockEvent += handler,
					static (target, handler) => target.MockEvent -= handler,
					static invoke => (sender, args) => invoke())
				: new EventTrigger { Event = "MockEvent" };
			eventTrigger.Actions.Add(triggerAction);
			var implicitStyle = new Style(typeof(MockViewWithEvent))
			{
				Triggers = { eventTrigger }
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
	}
}