#nullable enable
using System;
using System.Collections.Generic;
using Microsoft.Maui.Controls.Animations;
using Microsoft.Maui.Controls.Core.UnitTests.Animations;
using Xunit;
using static Microsoft.Maui.Controls.Core.UnitTests.VisualStateTestHelpers;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class TriStateCheckboxUnitTests : BaseTestFixture
	{
		class StateHolder
		{
			public bool? State { get; set; }
		}

		[Fact]
		public void DefaultIsUnchecked()
		{
			Assert.False(new TriStateCheckbox().IsChecked);
		}

		[Fact]
		public void ReplacingContentPreservesMixedStateAndReleasesView()
		{
			var inheritedContext = new object();
			var checkbox = new TriStateCheckbox { IsChecked = null, BindingContext = inheritedContext };
			var content = new Label();
			int notifications = 0;
			int executions = 0;
			checkbox.CheckedChanged += (_, _) => notifications++;
			checkbox.Command = new Command(() => executions++);

			checkbox.Content = content;
			Assert.Same(checkbox, content.Parent);
			Assert.Same(inheritedContext, content.BindingContext);

			checkbox.Content = "Select all";
			Assert.Null(content.Parent);
			var other = new TriStateCheckbox { Content = content };
			Assert.Same(other, content.Parent);
			other.Content = null;
			Assert.Null(content.Parent);

			Assert.Null(checkbox.IsChecked);
			Assert.Equal(0, notifications);
			Assert.Equal(0, executions);
		}

		[Fact]
		public void InvalidContentLeavesTheExistingLogicalChildInPlace()
		{
			var current = new Label();
			var otherOwner = new VerticalStackLayout { Children = { new Label() } };
			var checkbox = new TriStateCheckbox { Content = current };
			var ancestor = new VerticalStackLayout { Children = { checkbox } };

			foreach (var invalid in new object[] { 42, otherOwner.Children[0], checkbox, ancestor })
			{
				checkbox.Content = invalid;
				Assert.Same(current, checkbox.Content);
				Assert.Same(checkbox, current.Parent);
			}
		}

		[Fact]
		public void ThrowingCheckedChangedDoesNotBlockLaterWrites()
		{
			var checkbox = new TriStateCheckbox();
			var error = new InvalidOperationException();
			var values = new List<bool?>();
			checkbox.CheckedChanged += (_, e) =>
			{
				values.Add(e.Value);
				if (e.Value is true)
				{
					checkbox.IsChecked = null;
					throw error;
				}
			};

			Assert.Same(error, Assert.Throws<InvalidOperationException>(() => { checkbox.IsChecked = true; }));
			Assert.True(checkbox.IsChecked);

			checkbox.IsChecked = false;

			Assert.False(checkbox.IsChecked);
			Assert.Equal(new bool?[] { true, false }, values);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void DisablingDuringPropertyChangingNormalizesPendingNull(bool animated)
		{
			var checkbox = new TriStateCheckbox();
			var values = new List<bool?>();
			checkbox.CheckedChanged += (_, e) => values.Add(e.Value);
			DisableThreeStateOnCheckedChanging(checkbox);

			if (animated)
			{
				var owner = new AnimationTestBase.TestOwner();
				Assert.Equal(AnimationWriteResult.Written, checkbox.SetAnimationValue(TriStateCheckbox.IsCheckedProperty, null, owner));
				Assert.False(checkbox.IsChecked);
				checkbox.ClearAnimationValue(TriStateCheckbox.IsCheckedProperty, owner);
			}
			else
			{
				checkbox.IsChecked = null;
			}

			Assert.False(checkbox.TriState);
			Assert.False(checkbox.IsChecked);
			Assert.Empty(values);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void DisablingDuringPropertyChangingKeepsPendingCheckedValue(bool fromHandler)
		{
			var checkbox = new TriStateCheckbox { IsChecked = null };
			var values = new List<bool?>();
			int executions = 0;
			checkbox.Command = new Command(() => executions++);
			checkbox.CheckedChanged += (_, e) => values.Add(e.Value);
			DisableThreeStateOnCheckedChanging(checkbox);

			if (fromHandler)
				((ITriStateCheckbox)checkbox).IsChecked = true;
			else
				checkbox.IsChecked = true;

			Assert.False(checkbox.TriState);
			Assert.True(checkbox.IsChecked);
			Assert.Equal(new bool?[] { true }, values);
			Assert.Equal(1, executions);
			if (fromHandler)
				checkbox.ClearValue(TriStateCheckbox.IsCheckedProperty, SetterSpecificity.FromHandler);
			else
				checkbox.ClearValue(TriStateCheckbox.IsCheckedProperty);
			Assert.False(checkbox.IsChecked);
		}

		[Fact]
		public void DisablingFromCheckedChangedNormalizesPublishedNull()
		{
			var checkbox = new TriStateCheckbox();
			var values = new List<bool?>();
			checkbox.CheckedChanged += (_, e) =>
			{
				values.Add(e.Value);
				if (e.Value is null)
					checkbox.TriState = false;
			};

			checkbox.IsChecked = null;

			Assert.False(checkbox.IsChecked);
			Assert.Equal(new bool?[] { null, false }, values);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void DisablingDuringClearNotifiesOnceWithNormalizedValue(bool styled)
		{
			var checkbox = new TriStateCheckbox { IsChecked = styled ? true : null };
			if (styled)
			{
				checkbox.Style = new Style(typeof(TriStateCheckbox))
				{
					Setters = { new Setter { Property = TriStateCheckbox.IsCheckedProperty, Value = null } }
				};
			}

			var values = new List<bool?>();
			int executions = 0;
			checkbox.Command = new Command(() => executions++);
			checkbox.CheckedChanged += (_, e) => values.Add(e.Value);
			DisableThreeStateOnCheckedChanging(checkbox);

			checkbox.ClearValue(TriStateCheckbox.IsCheckedProperty);

			Assert.False(checkbox.TriState);
			Assert.False(checkbox.IsChecked);
			Assert.Equal(new bool?[] { false }, values);
			Assert.Equal(1, executions);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ClearDuringNormalizationDoesNotRestoreLocalValueOrNotifyTwice(bool queued)
		{
			var checkbox = new TriStateCheckbox();
			if (!queued)
				checkbox.IsChecked = null;

			var values = new List<bool?>();
			int executions = 0;
			bool cleared = false;
			checkbox.Command = new Command(() => executions++);
			checkbox.CheckedChanged += (_, e) =>
			{
				values.Add(e.Value);
				if (queued && e.Value is null)
					checkbox.TriState = false;
			};
			checkbox.PropertyChanging += (_, e) =>
			{
				if (e.PropertyName == nameof(TriStateCheckbox.IsChecked) && !checkbox.TriState && !cleared)
				{
					cleared = true;
					checkbox.ClearValue(TriStateCheckbox.IsCheckedProperty);
				}
			};

			if (queued)
				checkbox.IsChecked = null;
			else
				checkbox.TriState = false;

			Assert.False(checkbox.IsChecked);
			Assert.Equal(queued ? [null, false] : new bool?[] { false }, values);
			Assert.Equal(queued ? 2 : 1, executions);
			Assert.False(checkbox.IsSet(TriStateCheckbox.IsCheckedProperty));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ClearDuringCheckedWriteNotifiesOnce(bool animated)
		{
			var checkbox = new TriStateCheckbox { IsChecked = true };
			var values = new List<bool?>();
			int executions = 0;
			bool cleared = false;
			checkbox.Command = new Command(() => executions++);
			checkbox.CheckedChanged += (_, e) => values.Add(e.Value);
			checkbox.PropertyChanging += (_, e) =>
			{
				if (e.PropertyName != nameof(TriStateCheckbox.IsChecked) || cleared)
					return;

				cleared = true;
				checkbox.TriState = false;
				checkbox.ClearValue(TriStateCheckbox.IsCheckedProperty);
			};

			if (animated)
			{
				var owner = new AnimationTestBase.TestOwner();
				Assert.Equal(AnimationWriteResult.Written, checkbox.SetAnimationValue(TriStateCheckbox.IsCheckedProperty, null, owner));
				checkbox.ClearAnimationValue(TriStateCheckbox.IsCheckedProperty, owner);
			}
			else
			{
				checkbox.IsChecked = null;
			}

			Assert.False(checkbox.IsChecked);
			Assert.Equal(new bool?[] { false }, values);
			Assert.Equal(1, executions);
		}

		[Theory]
		[InlineData(null, true, true)]
		[InlineData(true, null, false)]
		[InlineData(false, null, false)]
		public void DisablingDuringAnimationReleasePublishesActualFallback(bool? frame, bool? local, bool expected)
		{
			var checkbox = new TriStateCheckbox { IsChecked = local };
			var owner = new AnimationTestBase.TestOwner();
			Assert.Equal(AnimationWriteResult.Written, checkbox.SetAnimationValue(TriStateCheckbox.IsCheckedProperty, frame, owner));
			var values = new List<bool?>();
			int executions = 0;
			checkbox.Command = new Command(() => executions++);
			checkbox.CheckedChanged += (_, e) => values.Add(e.Value);
			DisableThreeStateOnCheckedChanging(checkbox);

			checkbox.ClearAnimationValue(TriStateCheckbox.IsCheckedProperty, owner);

			Assert.False(checkbox.TriState);
			Assert.False(checkbox.HasAnimationValue(TriStateCheckbox.IsCheckedProperty));
			Assert.Equal(expected, checkbox.IsChecked);
			Assert.Equal(frame == expected ? [] : new bool?[] { expected }, values);
			Assert.Equal(frame == expected ? 0 : 1, executions);
			checkbox.IsChecked = !expected;
			Assert.Equal(!expected, checkbox.IsChecked);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void QueuedAnimationNormalizationAppliesOnlyIfFrameStillHeld(bool release)
		{
			var checkbox = new TriStateCheckbox { IsChecked = true };
			var owner = new AnimationTestBase.TestOwner();
			var property = TriStateCheckbox.IsCheckedProperty;
			checkbox.CheckedChanged += (_, e) =>
			{
				if (e.Value is not null)
					return;

				checkbox.TriState = false;
				if (release)
					checkbox.ClearAnimationValue(property, owner);
			};

			var result = checkbox.SetAnimationValue(property, null, owner);

			Assert.False(checkbox.TriState);
			Assert.Equal(release ? AnimationWriteResult.Lost : AnimationWriteResult.Written, result);
			Assert.Equal(!release, checkbox.HasAnimationValue(property));
			Assert.Equal(release, checkbox.IsChecked);
			checkbox.ClearAnimationValue(property, owner);
			Assert.True(checkbox.IsChecked);
		}

		[Fact]
		public void ReleasingFrameDuringQueuedNormalizationDoesNotRecreateAnimationSlot()
		{
			var checkbox = new TriStateCheckbox { IsChecked = true };
			var owner = new AnimationTestBase.TestOwner();
			var property = TriStateCheckbox.IsCheckedProperty;
			bool released = false;
			checkbox.CheckedChanged += (_, e) =>
			{
				if (e.Value is null)
					checkbox.TriState = false;
			};
			checkbox.PropertyChanging += (_, e) =>
			{
				if (e.PropertyName == nameof(TriStateCheckbox.IsChecked) && !checkbox.TriState && !released)
				{
					released = true;
					checkbox.ClearAnimationValue(property, owner);
				}
			};

			Assert.Equal(AnimationWriteResult.Lost, checkbox.SetAnimationValue(property, null, owner));
			Assert.True(released);
			Assert.True(checkbox.IsChecked);
			Assert.False(checkbox.HasAnimationValue(property));
			Assert.Null(checkbox.GetAnimationOwner(property));
			checkbox.IsChecked = false;
			Assert.False(checkbox.IsChecked);
		}

		[Fact]
		public void QueuedNormalizationFollowsRetainedFrameWhenOwnershipTransfers()
		{
			var checkbox = new TriStateCheckbox { IsChecked = true };
			var owner = new AnimationTestBase.TestOwner();
			var nextOwner = new AnimationTestBase.TestOwner();
			var property = TriStateCheckbox.IsCheckedProperty;
			checkbox.CheckedChanged += (_, e) =>
			{
				if (e.Value is not null)
					return;

				checkbox.TriState = false;
				Assert.True(checkbox.ClaimAnimation(property, nextOwner));
			};

			Assert.Equal(AnimationWriteResult.Lost, checkbox.SetAnimationValue(property, null, owner));
			Assert.Same(nextOwner, checkbox.GetAnimationOwner(property));
			Assert.False(checkbox.IsChecked);
			checkbox.ClearAnimationValue(property, nextOwner);
			Assert.True(checkbox.IsChecked);
		}

		static void DisableThreeStateOnCheckedChanging(TriStateCheckbox checkbox)
		{
			checkbox.PropertyChanging += (_, e) =>
			{
				if (e.PropertyName == nameof(TriStateCheckbox.IsChecked))
					checkbox.TriState = false;
			};
		}

		[Fact]
		public void ToggleCyclesCheckedIndeterminateUnchecked()
		{
			var checkbox = new TriStateCheckbox { IsChecked = true };

			checkbox.Toggle();
			Assert.Null(checkbox.IsChecked);

			checkbox.Toggle();
			Assert.False(checkbox.IsChecked);

			checkbox.Toggle();
			Assert.True(checkbox.IsChecked);
		}

		[Fact]
		public void HandlerToggleCyclesLikeUserActivation()
		{
			ITriStateCheckbox checkbox = new TriStateCheckbox();

			checkbox.Toggle();
			Assert.True(checkbox.IsChecked);

			checkbox.Toggle();
			Assert.Null(checkbox.IsChecked);

			checkbox.Toggle();
			Assert.False(checkbox.IsChecked);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void TwoStateToggleSkipsIndeterminateAndPreservesBinding(bool fromHandler)
		{
			var source = new StateHolder { State = true };
			var checkbox = new TriStateCheckbox { TriState = false, BindingContext = source };
			checkbox.SetBinding(TriStateCheckbox.IsCheckedProperty, nameof(StateHolder.State));
			var values = new List<bool?>();
			checkbox.CheckedChanged += (_, e) => values.Add(e.Value);

			for (int i = 0; i < 4; i++)
			{
				if (fromHandler)
				{
					((ITriStateCheckbox)checkbox).Toggle();
				}
				else
				{
					checkbox.Toggle();
				}

				Assert.Equal(i % 2 != 0, checkbox.IsChecked);
				Assert.Equal(checkbox.IsChecked, source.State);
			}

			Assert.Equal(new bool?[] { false, true, false, true }, values);
			Assert.True(checkbox.GetIsBound(TriStateCheckbox.IsCheckedProperty));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void TwoStateModeNormalizesIndeterminateAssignments(bool fromHandler)
		{
			var checkbox = new TriStateCheckbox { TriState = false, IsChecked = true };
			var values = new List<bool?>();
			checkbox.CheckedChanged += (_, e) => values.Add(e.Value);

			if (fromHandler)
			{
				((ITriStateCheckbox)checkbox).IsChecked = null;
			}
			else
			{
				checkbox.IsChecked = null;
			}

			Assert.False(checkbox.IsChecked);
			checkbox.IsChecked = null;
			checkbox.TriState = true;
			Assert.False(checkbox.IsChecked);
			Assert.Equal(new bool?[] { false }, values);
		}

		[Fact]
		public void DisablingThreeStateResetsMixedAndDoesNotRestoreIt()
		{
			int executions = 0;
			ITriStateCheckbox checkbox = new TriStateCheckbox
			{
				IsChecked = null,
				Command = new Command(() => executions++),
			};
			var values = new List<bool?>();
			((TriStateCheckbox)checkbox).CheckedChanged += (_, e) => values.Add(e.Value);

			Assert.True(checkbox.TriState);
			checkbox.TriState = false;
			Assert.False(checkbox.IsChecked);
			Assert.Equal(new bool?[] { false }, values);
			Assert.Equal(1, executions);

			checkbox.TriState = true;
			Assert.False(checkbox.IsChecked);
			Assert.Single(values);
			Assert.Equal(1, executions);

			checkbox.Toggle();
			Assert.True(checkbox.IsChecked);
			Assert.Equal(new bool?[] { false, true }, values);
			Assert.Equal(2, executions);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void DisablingThreeStateNormalizesQueuedMixedAssignment(bool fromHandler)
		{
			var source = new StateHolder { State = false };
			var checkbox = new TriStateCheckbox { BindingContext = source };
			checkbox.SetBinding(TriStateCheckbox.IsCheckedProperty, nameof(StateHolder.State));
			var values = new List<bool?>();
			checkbox.CheckedChanged += (_, e) =>
			{
				values.Add(e.Value);
				if (e.Value == true)
				{
					if (fromHandler)
					{
						((ITriStateCheckbox)checkbox).IsChecked = null;
					}
					else
					{
						checkbox.IsChecked = null;
					}

					checkbox.TriState = false;
				}
			};

			checkbox.IsChecked = true;

			Assert.False(checkbox.TriState);
			Assert.False(checkbox.IsChecked);
			Assert.False(source.State);
			Assert.Equal(new bool?[] { true, false }, values);
			Assert.True(checkbox.GetIsBound(TriStateCheckbox.IsCheckedProperty));

			checkbox.TriState = true;
			Assert.False(checkbox.IsChecked);
		}

		[Fact]
		public void DisablingThreeStatePreservesQueuedAssignmentOrder()
		{
			var checkbox = new TriStateCheckbox();
			var values = new List<bool?>();
			bool assignmentsQueued = false;
			checkbox.CheckedChanged += (_, e) =>
			{
				values.Add(e.Value);
				if (e.Value == true && !assignmentsQueued)
				{
					assignmentsQueued = true;
					checkbox.IsChecked = null;
					checkbox.IsChecked = true;
					checkbox.IsChecked = null;
					checkbox.TriState = false;
				}
			};

			checkbox.IsChecked = true;

			Assert.False(checkbox.TriState);
			Assert.False(checkbox.IsChecked);
			Assert.Equal(new bool?[] { true, false, true, false }, values);
		}

		[Fact]
		public void CheckedChangedReportsEveryStateAndSkipsUnchangedValues()
		{
			var checkbox = new TriStateCheckbox();
			var values = new List<bool?>();
			checkbox.CheckedChanged += (_, e) => values.Add(e.Value);

			checkbox.IsChecked = false;
			checkbox.IsChecked = null;
			checkbox.IsChecked = null;
			checkbox.IsChecked = true;
			checkbox.IsChecked = false;

			Assert.Equal(new bool?[] { null, true, false }, values);
		}

		[Fact]
		public void CommandRunsAfterCheckedChangedOnEachChange()
		{
			var order = new List<string>();
			var checkbox = new TriStateCheckbox
			{
				Command = new Command<object>(p => order.Add($"command:{p}"), _ => true),
				CommandParameter = "p",
			};
			checkbox.CheckedChanged += (_, e) => order.Add($"event:{e.Value?.ToString() ?? "null"}");

			checkbox.IsChecked = null;

			Assert.Equal(new[] { "event:null", "command:p" }, order);
		}

		[Fact]
		public void CommandCanExecuteFalseDisablesAndSkipsExecution()
		{
			bool invoked = false;
			var checkbox = new TriStateCheckbox
			{
				Command = new Command(() => invoked = true, () => false),
			};

			checkbox.Toggle();

			Assert.False(invoked);
			Assert.False(checkbox.IsEnabled);
		}

		[Fact]
		public void HandlerToggleUpdatesTwoWayBindingSource()
		{
			var source = new StateHolder { State = true };
			var checkbox = new TriStateCheckbox { BindingContext = source };
			checkbox.SetBinding(TriStateCheckbox.IsCheckedProperty, nameof(StateHolder.State));

			((ITriStateCheckbox)checkbox).Toggle();
			Assert.Null(source.State);

			((ITriStateCheckbox)checkbox).Toggle();
			Assert.False(source.State);
			Assert.True(checkbox.GetIsBound(TriStateCheckbox.IsCheckedProperty));
		}

		[Fact]
		public void BoundNullNormalizesWithoutRemovingBinding()
		{
			var source = new StateHolder { State = null };
			var checkbox = new TriStateCheckbox { TriState = false, BindingContext = source };
			checkbox.SetBinding(TriStateCheckbox.IsCheckedProperty, nameof(StateHolder.State));

			Assert.False(checkbox.IsChecked);
			Assert.True(checkbox.GetIsBound(TriStateCheckbox.IsCheckedProperty));

			((ITriStateCheckbox)checkbox).Toggle();
			Assert.True(checkbox.IsChecked);
			Assert.True(source.State);
		}

		[Fact]
		public void DisablingThreeStatePreservesBindingAndUpdatesSource()
		{
			var source = new StateHolder { State = null };
			var checkbox = new TriStateCheckbox { BindingContext = source };
			checkbox.SetBinding(TriStateCheckbox.IsCheckedProperty, nameof(StateHolder.State));

			checkbox.TriState = false;

			Assert.False(checkbox.IsChecked);
			Assert.False(source.State);
			Assert.True(checkbox.GetIsBound(TriStateCheckbox.IsCheckedProperty));
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ClearingLocalValueCannotRevealHiddenMixedStyleAfterDisabling(bool useTrigger)
		{
			var checkbox = new TriStateCheckbox
			{
				Style = new Style(typeof(TriStateCheckbox))
				{
					Setters = { new Setter { Property = TriStateCheckbox.IsCheckedProperty, Value = null } }
				}
			};
			Assert.Null(checkbox.IsChecked);
			checkbox.IsChecked = true;
			if (useTrigger)
			{
				checkbox.Triggers.Add(new Trigger(typeof(TriStateCheckbox))
				{
					Property = VisualElement.IsEnabledProperty,
					Value = false,
					Setters = { new Setter { Property = TriStateCheckbox.IsCheckedProperty, Value = false } }
				});
				checkbox.IsEnabled = false;
				Assert.False(checkbox.IsChecked);
			}

			checkbox.TriState = false;
			checkbox.IsEnabled = true;
			Assert.True(checkbox.IsChecked);
			checkbox.ClearValue(TriStateCheckbox.IsCheckedProperty);
			Assert.False(checkbox.IsChecked);

			checkbox.TriState = true;
			Assert.False(checkbox.IsChecked);
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public void InitializationOrderDoesNotAllowMixedWhenDisabled(bool setStateFirst)
		{
			var checkbox = new TriStateCheckbox();
			if (setStateFirst)
			{
				checkbox.IsChecked = null;
				checkbox.TriState = false;
			}
			else
			{
				checkbox.TriState = false;
				checkbox.IsChecked = null;
			}

			Assert.False(checkbox.IsChecked);
		}

		[Fact]
		public void VisualStatesTrackAllThreeStates()
		{
			var groups = CreateTestStateGroups();
			var group = groups[0];
			group.States.Add(new VisualState { Name = TriStateCheckbox.IsCheckedVisualState });
			group.States.Add(new VisualState { Name = TriStateCheckbox.IsIndeterminateVisualState });

			var checkbox = new TriStateCheckbox();
			VisualStateManager.SetVisualStateGroups(checkbox, groups);

			checkbox.IsChecked = true;
			Assert.Equal(TriStateCheckbox.IsCheckedVisualState, group.CurrentState.Name);

			checkbox.IsChecked = null;
			Assert.Equal(TriStateCheckbox.IsIndeterminateVisualState, group.CurrentState.Name);

			checkbox.IsChecked = false;
			Assert.Equal(NormalStateName, group.CurrentState.Name);
		}

		[Theory]
		[InlineData(true, TriStateCheckbox.IsCheckedVisualState)]
		[InlineData(null, TriStateCheckbox.IsIndeterminateVisualState)]
		public void CheckedAndMixedStatesUpdateIndependentFocusGroup(bool? state, string stateName)
		{
			var common = new VisualStateGroup { Name = CommonStatesGroupName };
			common.States.Add(new VisualState { Name = NormalStateName });
			common.States.Add(new VisualState { Name = stateName });
			var focus = new VisualStateGroup { Name = FocusStatesGroupName };
			var focused = new VisualState { Name = FocusedStateName };
			focused.Setters.Add(new Setter { Property = VisualElement.OpacityProperty, Value = 0.5 });
			focus.States.Add(focused);
			focus.States.Add(new VisualState { Name = UnfocusedStateName });
			var checkbox = new TriStateCheckbox();
			VisualStateManager.SetVisualStateGroups(checkbox, new VisualStateGroupList { common, focus });

			((IView)checkbox).IsFocused = true;
			checkbox.IsChecked = state;
			Assert.Equal(FocusedStateName, focus.CurrentState.Name);
			Assert.Equal(0.5, checkbox.Opacity);

			((IView)checkbox).IsFocused = false;
			Assert.Equal(UnfocusedStateName, focus.CurrentState.Name);
			Assert.Equal(1, checkbox.Opacity);
			Assert.Equal(stateName, common.CurrentState.Name);

			((IView)checkbox).IsFocused = true;
			Assert.Equal(FocusedStateName, focus.CurrentState.Name);
			Assert.Equal(0.5, checkbox.Opacity);
			Assert.Equal(stateName, common.CurrentState.Name);
		}

		[Theory]
		[InlineData(true, TriStateCheckbox.IsCheckedVisualState, null)]
		[InlineData(null, TriStateCheckbox.IsIndeterminateVisualState, true)]
		public void MissingCheckStateRestoresNormalAndUnappliesPriorSetters(
			bool? initial, string initialStateName, bool? missing)
		{
			var groups = CreateTestStateGroups();
			var active = new VisualState { Name = initialStateName };
			active.Setters.Add(new Setter { Property = VisualElement.OpacityProperty, Value = 0.5 });
			groups[0].States.Add(active);

			var checkbox = new TriStateCheckbox { IsChecked = initial };
			VisualStateManager.SetVisualStateGroups(checkbox, groups);
			Assert.Same(active, groups[0].CurrentState);
			Assert.Equal(0.5, checkbox.Opacity);

			checkbox.IsChecked = missing;
			Assert.Equal(missing, checkbox.IsChecked);
			Assert.Equal(NormalStateName, groups[0].CurrentState.Name);
			Assert.Equal(1, checkbox.Opacity);
		}

		[Theory]
		[InlineData(true, TriStateCheckbox.IsCheckedVisualState)]
		[InlineData(null, TriStateCheckbox.IsIndeterminateVisualState)]
		public void DisabledVisualStateTakesPrecedenceOverCheckedAndMixed(bool? state, string enabledState)
		{
			var groups = CreateTestStateGroups();
			var group = groups[0];
			group.States.Add(new VisualState { Name = TriStateCheckbox.IsCheckedVisualState });
			group.States.Add(new VisualState { Name = TriStateCheckbox.IsIndeterminateVisualState });
			var checkbox = new TriStateCheckbox { IsChecked = state };
			VisualStateManager.SetVisualStateGroups(checkbox, groups);

			Assert.Equal(enabledState, group.CurrentState.Name);

			((IView)checkbox).IsFocused = true;
			Assert.Equal(enabledState, group.CurrentState.Name);

			checkbox.IsEnabled = false;
			Assert.Equal(DisabledStateName, group.CurrentState.Name);

			checkbox.IsEnabled = true;
			Assert.Equal(enabledState, group.CurrentState.Name);
		}

		[Fact]
		public void CheckedAndMixedVisualStateLookupDoesNotAllocate()
		{
			var groups = CreateTestStateGroups();
			groups[0].States.Add(new VisualState { Name = TriStateCheckbox.IsCheckedVisualState });
			groups[0].States.Add(new VisualState { Name = TriStateCheckbox.IsIndeterminateVisualState });

			Assert.True(TriStateCheckbox.IsVisualStateAvailable(groups, TriStateCheckbox.IsCheckedVisualState));
			Assert.True(TriStateCheckbox.IsVisualStateAvailable(groups, TriStateCheckbox.IsIndeterminateVisualState));

			long before = GC.GetAllocatedBytesForCurrentThread();
			for (int i = 0; i < 100; i++)
			{
				TriStateCheckbox.IsVisualStateAvailable(groups, TriStateCheckbox.IsCheckedVisualState);
				TriStateCheckbox.IsVisualStateAvailable(groups, TriStateCheckbox.IsIndeterminateVisualState);
			}

			Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
		}

		[Theory]
		[InlineData(true)]
		[InlineData(null)]
		public void CheckedBindingDoesNotCreateVisualStateGroups(bool? state)
		{
			var checkbox = new TriStateCheckbox { BindingContext = new StateHolder { State = state } };
			checkbox.SetBinding(TriStateCheckbox.IsCheckedProperty, nameof(StateHolder.State));

			Assert.Equal(state, checkbox.IsChecked);
			Assert.Null(checkbox.GetContext(VisualStateManager.VisualStateGroupsProperty));
		}

	}
}
