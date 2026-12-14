using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{

	public class StateTriggerTests
	{
		const string NormalStateName = "Normal";
		const string RedStateName = "Red";
		const string GreenStateName = "Green";

		readonly Entry TestEntry = new Entry();

		VisualStateGroupList CreateTestStateGroups()
		{
			var stateGroups = new VisualStateGroupList();
			var visualStateGroup = new VisualStateGroup();

			var normalState = new VisualState { Name = NormalStateName };

			var greenStateTrigger = new CompareStateTrigger { Property = TestEntry.Text, Value = "Test" };
			var greenState = new VisualState { Name = GreenStateName };
			greenState.StateTriggers.Add(greenStateTrigger);

			var redStateTrigger = new CompareStateTrigger { Property = TestEntry.Text, Value = string.Empty };
			var redState = new VisualState { Name = RedStateName };
			redState.StateTriggers.Add(redStateTrigger);

			visualStateGroup.States.Add(normalState);
			visualStateGroup.States.Add(greenState);
			visualStateGroup.States.Add(redState);

			stateGroups.Add(visualStateGroup);

			return stateGroups;
		}

		[Fact]
		public void BindingContextReachesTriggersOfReimplementedGroupList()
		{
			var trigger = new StateTrigger();
			var state = new VisualState { Name = GreenStateName };
			state.StateTriggers.Add(trigger);
			var group = new VisualStateGroup();
			group.States.Add(state);

			var groups = new ReimplementedGroupList();
			((System.Collections.Generic.IList<VisualStateGroup>)groups).Add(group);
			var label = new Label();
			VisualStateManager.SetVisualStateGroups(label, groups);

			var context = new object();
			label.BindingContext = context;

			Assert.Same(context, trigger.BindingContext);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void InvalidateStateTriggersHandlesLazyAndReimplementedGroupLists(bool reimplemented)
		{
			var trigger = new StateTrigger();
			var state = new VisualState { Name = GreenStateName, StateTriggers = { trigger } };
			var group = new VisualStateGroup { States = { state } };
			VisualStateGroupList groups = reimplemented ? new ReimplementedGroupList() : new VisualStateGroupList();
			((System.Collections.Generic.IList<VisualStateGroup>)groups).Add(group);
			var label = new Label();
			VisualStateManager.SetVisualStateGroups(label, groups);

			Assert.False(trigger.IsAttached);
			label.InvalidateStateTriggers(true);
			Assert.True(trigger.IsAttached);

			label.InvalidateStateTriggers(false);
			Assert.False(trigger.IsAttached);
		}

		// Keeps its groups in its own storage, invisible to the base VisualStateGroupList.
		class ReimplementedGroupList : VisualStateGroupList, System.Collections.Generic.IList<VisualStateGroup>
		{
			readonly System.Collections.Generic.List<VisualStateGroup> _groups = new();

			VisualStateGroup System.Collections.Generic.IList<VisualStateGroup>.this[int index] { get => _groups[index]; set => _groups[index] = value; }
			int System.Collections.Generic.ICollection<VisualStateGroup>.Count => _groups.Count;
			bool System.Collections.Generic.ICollection<VisualStateGroup>.IsReadOnly => false;
			void System.Collections.Generic.ICollection<VisualStateGroup>.Add(VisualStateGroup item) => _groups.Add(item);
			void System.Collections.Generic.ICollection<VisualStateGroup>.Clear() => _groups.Clear();
			bool System.Collections.Generic.ICollection<VisualStateGroup>.Contains(VisualStateGroup item) => _groups.Contains(item);
			void System.Collections.Generic.ICollection<VisualStateGroup>.CopyTo(VisualStateGroup[] array, int arrayIndex) => _groups.CopyTo(array, arrayIndex);
			System.Collections.Generic.IEnumerator<VisualStateGroup> System.Collections.Generic.IEnumerable<VisualStateGroup>.GetEnumerator() => _groups.GetEnumerator();
			int System.Collections.Generic.IList<VisualStateGroup>.IndexOf(VisualStateGroup item) => _groups.IndexOf(item);
			void System.Collections.Generic.IList<VisualStateGroup>.Insert(int index, VisualStateGroup item) => _groups.Insert(index, item);
			bool System.Collections.Generic.ICollection<VisualStateGroup>.Remove(VisualStateGroup item) => _groups.Remove(item);
			void System.Collections.Generic.IList<VisualStateGroup>.RemoveAt(int index) => _groups.RemoveAt(index);
		}

		[Fact]
		public void InitialStateIsNormalIfAvailable()
		{
			var label1 = new Label();

			VisualStateManager.SetVisualStateGroups(label1, CreateTestStateGroups());

			var groups1 = VisualStateManager.GetVisualStateGroups(label1);

			Assert.Equal(NormalStateName, groups1[0].CurrentState.Name);
		}

		[Fact]
		public void StateTriggerDefaultVisualState()
		{
			var grid = new Grid();

			TestEntry.Text = string.Empty;

			grid.Children.Add(TestEntry);

			VisualStateManager.SetVisualStateGroups(grid, CreateTestStateGroups());

			var groups = VisualStateManager.GetVisualStateGroups(grid);

			Assert.Equal(RedStateName, groups[0].CurrentState.Name);
		}

		[Fact]
		public void StateTriggerChangedVisualState()
		{
			var grid = new Grid();

			TestEntry.Text = "Test";

			grid.Children.Add(TestEntry);

			VisualStateManager.SetVisualStateGroups(grid, CreateTestStateGroups());

			var groups = VisualStateManager.GetVisualStateGroups(grid);

			Assert.Equal(GreenStateName, groups[0].CurrentState.Name);
		}
	}
}
