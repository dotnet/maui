using System;
using System.Reflection;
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
			var targets = typeof(EventTrigger).GetField("_associatedObjects", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(trigger);
			var count = (int)targets.GetType().GetProperty("Count").GetValue(targets);
			Assert.InRange(count, 1, 33);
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
	}
}