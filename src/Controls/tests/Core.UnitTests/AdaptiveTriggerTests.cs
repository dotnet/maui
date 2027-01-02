using System;
using Microsoft.Maui.Controls.Compatibility;
using Microsoft.Maui.Devices;
using Microsoft.Maui.Graphics;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{

	public class AdaptiveTriggerTests : BaseTestFixture
	{
		// Regression tests for https://github.com/dotnet/maui/issues/36032
		// AdaptiveTrigger leaks VisualElement when VisualStateGroups are replaced after attach

		[Fact]
		public void OldAdaptiveTriggerDetachedWhenVSGsReplacedAfterAttach()
		{
			// Arrange: set up a label with an AdaptiveTrigger, attach it to a Window
			var label = new Label();
			var oldTrigger = new AdaptiveTrigger { MinWindowWidth = 300 };
			var newTrigger = new AdaptiveTrigger { MinWindowWidth = 500 };

			VisualStateManager.SetVisualStateGroups(label, new VisualStateGroupList
			{
				new VisualStateGroup
				{
					States =
					{
						new VisualState
						{
							Name = "Large",
							StateTriggers = { oldTrigger },
							Setters = { new Setter { Property = Label.BackgroundProperty, Value = new SolidColorBrush(Colors.Green) } }
						},
					}
				}
			});

			var page = new ContentPage { Content = label };
			_ = new Window { Page = page };

			// Old trigger should be attached after element joins a Window
			Assert.True(oldTrigger.IsAttached);

			// Act: replace the VisualStateGroups while the element is already attached to a Window
			VisualStateManager.SetVisualStateGroups(label, new VisualStateGroupList
			{
				new VisualStateGroup
				{
					States =
					{
						new VisualState
						{
							Name = "ExtraLarge",
							StateTriggers = { newTrigger },
							Setters = { new Setter { Property = Label.BackgroundProperty, Value = new SolidColorBrush(Colors.Blue) } }
						},
					}
				}
			});

			// Assert: old trigger must be detached (unsubscribed from Window.SizeChanged)
			Assert.False(oldTrigger.IsAttached, "Old AdaptiveTrigger should be detached after VSGs are replaced");
			// Assert: new trigger should now be attached
			Assert.True(newTrigger.IsAttached, "New AdaptiveTrigger should be attached after VSGs are replaced");
		}

		[Fact]
		public void StateTriggerReattachesWhenStateIsReaddedAfterAttach()
		{
			var label = new Label();
			var trigger = new AdaptiveTrigger { MinWindowWidth = 300 };
			var state = new VisualState
			{
				Name = "Large",
				StateTriggers = { trigger }
			};
			var group = new VisualStateGroup { States = { state } };

			VisualStateManager.SetVisualStateGroups(label, new VisualStateGroupList { group });
			_ = new Window { Page = new ContentPage { Content = label } };

			Assert.True(trigger.IsAttached);

			group.States.Remove(state);

			Assert.False(trigger.IsAttached);

			group.States.Add(state);

			Assert.True(trigger.IsAttached);
		}

		[Fact]
		public void StateTriggerDoesNotAttachWhenStateIsAddedToRemovedGroup()
		{
			var label = new Label();
			var groups = new VisualStateGroupList();
			var group = new VisualStateGroup();
			var originalTrigger = new AdaptiveTrigger { MinWindowWidth = 300 };
			group.States.Add(new VisualState { Name = "Original", StateTriggers = { originalTrigger } });
			groups.Add(group);
			VisualStateManager.SetVisualStateGroups(label, groups);
			_ = new Window { Page = new ContentPage { Content = label } };

			Assert.True(originalTrigger.IsAttached);

			groups.Remove(group);

			Assert.False(originalTrigger.IsAttached);
			Assert.Null(group.VisualElement);

			var addedTrigger = new AdaptiveTrigger { MinWindowWidth = 500 };
			group.States.Add(new VisualState { Name = "Added", StateTriggers = { addedTrigger } });

			Assert.False(addedTrigger.IsAttached);
		}

		[Fact]
		public void StateTriggersAttachWhenGroupIsAddedAfterElementIsAttached()
		{
			var label = new Label();
			var groups = new VisualStateGroupList
			{
				new VisualStateGroup
				{
					Name = "Existing",
					States = { new VisualState { Name = "Normal" } }
				}
			};
			VisualStateManager.SetVisualStateGroups(label, groups);
			_ = new Window { Page = new ContentPage { Content = label } };

			var trigger = new AdaptiveTrigger { MinWindowWidth = 300 };
			var group = new VisualStateGroup
			{
				States =
				{
					new VisualState { Name = "Added", StateTriggers = { trigger } }
				}
			};

			groups.Add(group);

			Assert.Same(label, group.VisualElement);
			Assert.True(trigger.IsAttached);
		}

		[Fact]
		public void FirstDeclaredAdaptiveTriggerWinsWhenMinWindowWidthsAreEqual()
		{
			var first = new SolidColorBrush(Colors.Red);
			var second = new SolidColorBrush(Colors.Green);
			var label = CreateLabelWithStates(
				(new AdaptiveTrigger { MinWindowWidth = 300 }, first),
				(new AdaptiveTrigger { MinWindowWidth = 300 }, second));

			AttachToWindow(label, new Rect(0, 0, 500, 500));

			Assert.Same(first, label.Background);
		}

		[Fact]
		public void LargestActiveMinWindowHeightAdaptiveTriggerWins()
		{
			var small = new SolidColorBrush(Colors.Red);
			var large = new SolidColorBrush(Colors.Green);
			var label = CreateLabelWithStates(
				(new AdaptiveTrigger { MinWindowHeight = 100 }, small),
				(new AdaptiveTrigger { MinWindowHeight = 200 }, large));

			AttachToWindow(label, new Rect(0, 0, 500, 500));

			Assert.Same(large, label.Background);
		}

		[Fact]
		public void AdaptiveTriggerWinsUntilTwoCustomTriggersAreActive()
		{
			var firstCustom = new SolidColorBrush(Colors.Red);
			var adaptive = new SolidColorBrush(Colors.Green);
			var secondCustom = new SolidColorBrush(Colors.Blue);
			var trigger = new StateTrigger();
			var label = CreateLabelWithStates(
				(new StateTrigger { IsActive = true }, firstCustom),
				(new AdaptiveTrigger { MinWindowWidth = 300 }, adaptive),
				(trigger, secondCustom));

			AttachToWindow(label, new Rect(0, 0, 500, 500));
			Assert.Same(adaptive, label.Background);

			trigger.IsActive = true;
			Assert.Same(firstCustom, label.Background);
		}

		static Label CreateLabelWithStates(params (StateTriggerBase Trigger, Brush Background)[] states)
		{
			var label = new Label();
			var group = new VisualStateGroup();
			for (int i = 0; i < states.Length; i++)
			{
				group.States.Add(new VisualState
				{
					Name = $"State{i}",
					StateTriggers = { states[i].Trigger },
					Setters = { new Setter { Property = Label.BackgroundProperty, Value = states[i].Background } }
				});
			}

			VisualStateManager.SetVisualStateGroups(label, new VisualStateGroupList { group });
			return label;
		}

		static void AttachToWindow(Label label, Rect frame)
		{
			IWindow window = new Window
			{
				Page = new ContentPage { Frame = frame, Content = label }
			};
			window.FrameChanged(frame);
		}

		[Fact]
		public void ResizingWindowPageActivatesTrigger()
		{
			var redBrush = new SolidColorBrush(Colors.Red);
			var greenBrush = new SolidColorBrush(Colors.Green);
			var blueBrush = new SolidColorBrush(Colors.Blue);

			var label = new Label { Background = redBrush };

			VisualStateManager.SetVisualStateGroups(label, new VisualStateGroupList
			{
				new VisualStateGroup
				{
					States =
					{
						new VisualState
						{
							Name = "Large",
							StateTriggers = { new AdaptiveTrigger { MinWindowWidth = 300 } },
							Setters = { new Setter { Property = Label.BackgroundProperty, Value = greenBrush } }
						},
						new VisualState
						{
							Name = "Small",
							StateTriggers = { new AdaptiveTrigger { MinWindowWidth = 0 } },
							Setters = { new Setter { Property = Label.BackgroundProperty, Value = blueBrush } }
						}
					}
				}
			});

			var page = new ContentPage
			{
				Frame = new Rect(0, 0, 100, 100),
				Content = label,
			};

			IWindow window = new Window
			{
				Page = page
			};

			window.FrameChanged(new Rect(0, 0, 100, 100));

			Assert.Equal(label.Background, blueBrush);

			window.FrameChanged(new Rect(0, 0, 500, 100));

			Assert.Equal(label.Background, greenBrush);

			window.FrameChanged(new Rect(0, 0, 100, 100));

			Assert.Equal(label.Background, blueBrush);
		}


		[Fact]
		public void ValidateAdaptiveTriggerDisconnects()
		{
			var greenBrush = new SolidColorBrush(Colors.Green);
			var label = new Label();
			var trigger = new AdaptiveTrigger { MinWindowWidth = 300 };


			VisualStateManager.SetVisualStateGroups(label, new VisualStateGroupList
			{
				new VisualStateGroup
				{
					States =
					{
						new VisualState
						{
							Name = "Large",
							StateTriggers = { trigger },
							Setters = { new Setter { Property = Label.BackgroundProperty, Value = greenBrush } }
						},
					}
				}
			});

			var page = new ContentPage
			{
				Content = label,
			};

			Assert.False(trigger.IsAttached);
			_ = new Window
			{
				Page = page
			};

			Assert.True(trigger.IsAttached);

			page.Content = new Label();

			Assert.False(trigger.IsAttached);
		}
	}
}