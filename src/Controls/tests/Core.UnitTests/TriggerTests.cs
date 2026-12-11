using System;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{

	public class TriggerTests : BaseTestFixture
	{
		class MockElement : VisualElement
		{
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void TriggerSpecificityIsAllocatedOnAttachAndReused(bool initiallyActive)
		{
			var element = new MockElement { IsEnabled = !initiallyActive };
			var trigger = new Trigger(typeof(VisualElement))
			{
				Property = VisualElement.IsEnabledProperty,
				Value = false,
				Setters = {
					new Setter { Property = VisualElement.ScaleProperty, Value = 2d },
				}
			};

			Assert.Null(element._triggerSpecificity);
			element.Triggers.Add(trigger);
			var specificities = element._triggerSpecificity;
			Assert.NotNull(specificities);
			Assert.Same(trigger, Assert.Single(specificities).Key);
			Assert.Equal(initiallyActive ? 2d : 1d, element.Scale);

			element.IsEnabled = true;
			Assert.Equal(1d, element.Scale);
			element.IsEnabled = false;
			Assert.Equal(2d, element.Scale);
			Assert.Same(specificities, element._triggerSpecificity);

			element.Triggers.Remove(trigger);
			Assert.Empty(specificities);
			Assert.Equal(1d, element.Scale);
			element.IsEnabled = true;
			element.IsEnabled = false;
			Assert.Equal(1d, element.Scale);

			element.Triggers.Add(trigger);
			Assert.Same(specificities, element._triggerSpecificity);
			Assert.Same(trigger, Assert.Single(specificities).Key);
			Assert.Equal(2d, element.Scale);

			element.Triggers.Clear();
			Assert.Same(specificities, element._triggerSpecificity);
			Assert.Empty(specificities);
			Assert.Equal(1d, element.Scale);
		}

		[Fact]
		public void SettersAppliedOnConditionChanged()
		{
			var conditionbp = BindableProperty.Create("foo", typeof(string), typeof(BindableObject), null);
			var setterbp = BindableProperty.Create("bar", typeof(string), typeof(BindableObject), null);
			var element = new MockElement();
			var trigger = new Trigger(typeof(VisualElement))
			{
				Property = conditionbp,
				Value = "foobar",
				Setters = {
					new Setter { Property = setterbp, Value = "qux" },
				}
			};

			element.SetValue(setterbp, "default");
			element.Triggers.Add(trigger);

			Assert.Equal("default", element.GetValue(setterbp));
			element.SetValue(conditionbp, "foobar");
			Assert.Equal("qux", element.GetValue(setterbp));
			element.SetValue(conditionbp, "");
			Assert.Equal("default", element.GetValue(setterbp));
		}

		[Fact]
		public void SettersAppliedOnAttachIfConditionIsTrue()
		{
			var conditionbp = BindableProperty.Create("foo", typeof(string), typeof(BindableObject), null);
			var setterbp = BindableProperty.Create("bar", typeof(string), typeof(BindableObject), null);
			var element = new MockElement();
			var trigger = new Trigger(typeof(VisualElement))
			{
				Property = conditionbp,
				Value = "foobar",
				Setters = {
					new Setter { Property = setterbp, Value = "qux" },
				}
			};

			element.SetValue(setterbp, "default");
			element.SetValue(conditionbp, "foobar");
			Assert.Equal("default", element.GetValue(setterbp));
			element.Triggers.Add(trigger);
			Assert.Equal("qux", element.GetValue(setterbp));
		}

		[Fact]
		public void SettersUnappliedOnDetach()
		{
			var conditionbp = BindableProperty.Create("foo", typeof(string), typeof(BindableObject), null);
			var setterbp = BindableProperty.Create("bar", typeof(string), typeof(BindableObject), null);
			var element = new MockElement();
			var trigger = new Trigger(typeof(VisualElement))
			{
				Property = conditionbp,
				Value = "foobar",
				Setters = {
					new Setter { Property = setterbp, Value = "qux" },
				}
			};

			element.SetValue(setterbp, "default");
			element.Triggers.Add(trigger);

			Assert.Equal("default", element.GetValue(setterbp));
			element.SetValue(conditionbp, "foobar");
			Assert.Equal("qux", element.GetValue(setterbp));
			element.Triggers.Remove(trigger);
			Assert.Equal("default", element.GetValue(setterbp));
		}

		[Fact]
		public void EnterAndExitActionsTriggered()
		{
			var conditionbp = BindableProperty.Create("foo", typeof(string), typeof(BindableObject), null);
			var element = new MockElement();
			var enteraction = new MockTriggerAction();
			var exitaction = new MockTriggerAction();
			var trigger = new Trigger(typeof(VisualElement))
			{
				Property = conditionbp,
				Value = "foobar",
				EnterActions = {
					enteraction
				},
				ExitActions = {
					exitaction
				}
			};

			Assert.False(enteraction.Invoked);
			Assert.False(exitaction.Invoked);
			element.Triggers.Add(trigger);
			Assert.False(enteraction.Invoked);
			Assert.False(exitaction.Invoked);
			element.SetValue(conditionbp, "foobar");
			Assert.True(enteraction.Invoked);
			Assert.False(exitaction.Invoked);

			enteraction.Invoked = exitaction.Invoked = false;
			Assert.False(enteraction.Invoked);
			Assert.False(exitaction.Invoked);
			element.SetValue(conditionbp, "");
			Assert.False(enteraction.Invoked);
			Assert.True(exitaction.Invoked);
		}

		[Fact]
		public void ConditionChangesDoNotAllocatePerActionOrSetterList()
		{
			// Same flips, with and without actions and setters: the difference is what
			// iterating the trigger's lists costs. It must not box an enumerator per list.
			long emptyListsBytes = MeasureConditionFlips(withActionsAndSetters: false, out var emptyTrigger);
			long populatedListsBytes = MeasureConditionFlips(withActionsAndSetters: true, out var populatedTrigger);

			Assert.Equal(0, populatedListsBytes - emptyListsBytes);
			Assert.Equal(102, ((CountingTriggerAction)populatedTrigger.EnterActions[0]).InvokeCount);
			Assert.Equal(102, ((CountingTriggerAction)populatedTrigger.ExitActions[0]).InvokeCount);
			GC.KeepAlive(emptyTrigger);
		}

		static long MeasureConditionFlips(bool withActionsAndSetters, out Trigger trigger)
		{
			var conditionbp = BindableProperty.Create("foo", typeof(string), typeof(BindableObject), null);
			var setterbp = BindableProperty.Create("bar", typeof(string), typeof(BindableObject), null);
			var element = new MockElement();
			trigger = new Trigger(typeof(VisualElement))
			{
				Property = conditionbp,
				Value = "foobar",
			};
			if (withActionsAndSetters)
			{
				trigger.Setters.Add(new Setter { Property = setterbp, Value = "qux" });
				trigger.EnterActions.Add(new CountingTriggerAction());
				trigger.ExitActions.Add(new CountingTriggerAction());
			}
			element.Triggers.Add(trigger);

			// Warm up: the first flips create the setter's value context and JIT the path.
			for (int i = 0; i < 2; i++)
			{
				element.SetValue(conditionbp, "foobar");
				element.SetValue(conditionbp, "");
			}

			long before = GC.GetAllocatedBytesForCurrentThread();
			for (int i = 0; i < 100; i++)
			{
				element.SetValue(conditionbp, "foobar");
				element.SetValue(conditionbp, "");
			}
			long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

			if (withActionsAndSetters)
				Assert.Null(element.GetValue(setterbp));
			GC.KeepAlive(element);
			return allocated;
		}

		[Fact]
		// https://bugzilla.xamarin.com/show_bug.cgi?id=32896
		public void SettersWithBindingsUnappliedIfConditionIsFalse()
		{
			var conditionbp = BindableProperty.Create("foo", typeof(string), typeof(BindableObject), null);
			var setterbp = BindableProperty.Create("bar", typeof(string), typeof(BindableObject), null);
			var element = new MockElement();
			var trigger = new Trigger(typeof(VisualElement))
			{
				Property = conditionbp,
				Value = "foobar",
				Setters = {
					new Setter { Property = setterbp, Value = new Binding(".", source: "Qux") },
				}
			};

			element.SetValue(setterbp, "default");
			element.Triggers.Add(trigger);
			Assert.Equal("default", element.GetValue(setterbp));

			//sets the condition to true
			element.SetValue(conditionbp, "foobar");
			Assert.Equal("Qux", element.GetValue(setterbp));

			//unsets the condition
			element.SetValue(conditionbp, "baz");
			Assert.Equal("default", element.GetValue(setterbp));
		}

		[Fact]
		public void ValuesOfThePropertyTypeAreNotConverted()
		{
			var value = new SolidColorBrush(Graphics.Colors.Red);
			var trigger = new Trigger(typeof(VisualElement)) { Value = value, Property = VisualElement.BackgroundProperty };
			Assert.Same(value, trigger.Value);

			trigger = new Trigger(typeof(VisualElement)) { Property = VisualElement.BackgroundProperty, Value = value };
			Assert.Same(value, trigger.Value);
		}

		[Fact]
		public void StringValuesAreConvertedWithTheConverterOfTheReturnType()
		{
			var trigger = new Trigger(typeof(Label)) { Property = Label.TextColorProperty, Value = "Red" };
			Assert.Equal(Graphics.Colors.Red, trigger.Value);

			var condition = new PropertyCondition { Value = "1,2", Property = View.MarginProperty };
			Assert.Equal(new Thickness(1, 2), condition.Value);
		}
	}
}
