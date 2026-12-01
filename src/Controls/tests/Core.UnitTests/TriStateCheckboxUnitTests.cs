#nullable enable
using System.Collections.Generic;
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

		[Fact]
		public void ClearingLocalValueCannotRevealHiddenMixedStyleAfterDisabling()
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

			checkbox.TriState = false;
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
	}
}
