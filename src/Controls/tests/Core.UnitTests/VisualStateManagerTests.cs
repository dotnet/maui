using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;
using Xunit;
using static Microsoft.Maui.Controls.Core.UnitTests.VisualStateTestHelpers;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class VisualStateManagerTests : IDisposable
	{
		[Fact]
		public void InitialStateIsNormalIfAvailable()
		{
			var label1 = new Label();

			VisualStateManager.SetVisualStateGroups(label1, CreateTestStateGroups());

			var groups1 = VisualStateManager.GetVisualStateGroups(label1);

			Assert.Equal(NormalStateName, groups1[0].CurrentState.Name);
		}

		[Fact]
		public void InitialStateIsNullIfNormalNotAvailable()
		{
			var label1 = new Label();

			VisualStateManager.SetVisualStateGroups(label1, CreateStateGroupsWithoutNormalState());

			var groups1 = VisualStateManager.GetVisualStateGroups(label1);

			Assert.Null(groups1[0].CurrentState);
		}

		[Fact]
		public void VisualElementsStateGroupsAreDistinct()
		{
			var label1 = new Label();
			var label2 = new Label();

			VisualStateManager.SetVisualStateGroups(label1, CreateTestStateGroups());
			VisualStateManager.SetVisualStateGroups(label2, CreateTestStateGroups());

			var groups1 = VisualStateManager.GetVisualStateGroups(label1);
			var groups2 = VisualStateManager.GetVisualStateGroups(label2);

			Assert.NotSame(groups1, groups2);

			Assert.Equal(NormalStateName, groups1[0].CurrentState.Name);
			Assert.Equal(NormalStateName, groups2[0].CurrentState.Name);

			VisualStateManager.GoToState(label1, InvalidStateName);

			Assert.Equal(InvalidStateName, groups1[0].CurrentState.Name);
			Assert.Equal(NormalStateName, groups2[0].CurrentState.Name);
		}

		[Fact]
		public void VisualStateGroupsFromSettersAreDistinct()
		{
			var x = new Setter();
			x.Property = VisualStateManager.VisualStateGroupsProperty;
			x.Value = CreateTestStateGroups();

			var label1 = new Label();
			var label2 = new Label();

			x.Apply(label1, new SetterSpecificity());
			x.Apply(label2, new SetterSpecificity());

			var groups1 = VisualStateManager.GetVisualStateGroups(label1);
			var groups2 = VisualStateManager.GetVisualStateGroups(label2);

			Assert.NotNull(groups1);
			Assert.NotNull(groups2);

			Assert.NotSame(groups1, groups2);

			Assert.Equal(NormalStateName, groups1[0].CurrentState.Name);
			Assert.Equal(NormalStateName, groups2[0].CurrentState.Name);

			VisualStateManager.GoToState(label1, InvalidStateName);

			Assert.Equal(InvalidStateName, groups1[0].CurrentState.Name);
			Assert.Equal(NormalStateName, groups2[0].CurrentState.Name);
		}

		[Fact]
		public void ElementsDoNotHaveVisualStateGroupsCollectionByDefault()
		{
			var label1 = new Label();
			Assert.False(label1.HasVisualStateGroups());
			var vsg = VisualStateManager.GetVisualStateGroups(label1);
			Assert.False(label1.HasVisualStateGroups());
			vsg.Add(new VisualStateGroup());
			Assert.True(label1.HasVisualStateGroups());
		}

		[Fact]
		public void StateNamesMustBeUniqueWithinGroup()
		{
			IList<VisualStateGroup> vsgs = CreateTestStateGroups();

			var duplicate = new VisualState { Name = NormalStateName };

			Assert.Throws<InvalidOperationException>(() => vsgs[0].States.Add(duplicate));
		}

		[Fact]
		public void StateNamesMustBeUniqueWithinGroupList()
		{
			IList<VisualStateGroup> vsgs = CreateTestStateGroups();

			// Create and add a second VisualStateGroup
			var secondGroup = new VisualStateGroup { Name = "Foo" };
			vsgs.Add(secondGroup);

			// Create a VisualState with the same name as one in another group in this list
			var duplicate = new VisualState { Name = NormalStateName };

			Assert.Throws<InvalidOperationException>(() => secondGroup.States.Add(duplicate));
		}

		[Fact]
		public void StateNamesMustBeUniqueWithinGroupListWhenAddingGroup()
		{
			IList<VisualStateGroup> vsgs = CreateTestStateGroups();

			// Create and add a second VisualStateGroup
			var secondGroup = new VisualStateGroup { Name = "Foo" };

			// Create a VisualState with the same name as one in another group in the list
			var duplicate = new VisualState { Name = NormalStateName };
			secondGroup.States.Add(duplicate);

			Assert.Throws<InvalidOperationException>(() => vsgs.Add(secondGroup));
		}

		// Small lists are checked by scanning, large ones with a set.
		[Theory]
		[InlineData(2)]
		[InlineData(40)]
		public void StateNamesMustBeUniqueInSmallAndLargeGroupLists(int groupCount)
		{
			Assert.Throws<InvalidOperationException>(() => CreateGroups()[groupCount - 1].States.Add(new VisualState { Name = "A0" }));
			Assert.Throws<InvalidOperationException>(() => CreateGroups()[0].States.Add(new VisualState { Name = $"B{groupCount - 1}" }));

			var groups = CreateGroups();
			groups[0].States.Add(new VisualState { Name = "C" });
			Assert.Equal(3, groups[0].States.Count);

			IList<VisualStateGroup> CreateGroups()
			{
				IList<VisualStateGroup> vsgs = new VisualStateGroupList();
				for (int i = 0; i < groupCount; i++)
				{
					var group = new VisualStateGroup { Name = $"Group{i}" };
					group.States.Add(new VisualState { Name = $"A{i}" });
					group.States.Add(new VisualState { Name = $"B{i}" });
					vsgs.Add(group);
				}

				return vsgs;
			}
		}

		[Fact]
		public void GroupWithDuplicateNameReplacesExisting()
		{
			IList<VisualStateGroup> vsgs = CreateTestStateGroups();
			var secondGroup = new VisualStateGroup { Name = CommonStatesGroupName };
			secondGroup.States.Add(new VisualState { Name = NormalStateName });

			// Adding a group with the same name should replace the existing one, not throw
			vsgs.Add(secondGroup);
			Assert.Single(vsgs);
			Assert.Same(secondGroup, vsgs[0]);
		}

		[Fact]
		public void ReplacingGroupUpdatesVisualStateAndValidationSubscription()
		{
			var label = new Label();
			var originalMargin = new Thickness(1);
			var replacementMargin = new Thickness(2);
			var groups = new VisualStateGroupList
			{
				new VisualStateGroup
				{
					States =
					{
						new VisualState
						{
							Name = NormalStateName,
							Setters =
							{
								new Setter { Property = View.MarginProperty, Value = originalMargin }
							}
						}
					}
				}
			};

			VisualStateManager.SetVisualStateGroups(label, groups);
			Assert.Equal(originalMargin, label.Margin);

			var replacementGroup = new VisualStateGroup
			{
				States =
				{
					new VisualState
					{
						Name = NormalStateName,
						Setters =
						{
							new Setter { Property = View.MarginProperty, Value = replacementMargin }
						}
					}
				}
			};

			groups[0] = replacementGroup;

			Assert.Equal(replacementMargin, label.Margin);
			Assert.Throws<InvalidOperationException>(() => replacementGroup.States.Add(new VisualState { Name = NormalStateName }));
		}

		[Fact]
		public void StateNamesInGroupMayNotBeNull()
		{
			IList<VisualStateGroup> vsgs = CreateTestStateGroups();

			var nullStateName = new VisualState();

			Assert.Throws<InvalidOperationException>(() => vsgs[0].States.Add(nullStateName));
		}

		[Fact]
		public void StateNamesInGroupMayNotBeEmpty()
		{
			IList<VisualStateGroup> vsgs = CreateTestStateGroups();

			var emptyStateName = new VisualState { Name = "" };

			Assert.Throws<InvalidOperationException>(() => vsgs[0].States.Add(emptyStateName));
		}

		[Fact]
		public void VerifyVisualStateChanges()
		{
			var label1 = new Label();
			VisualStateManager.SetVisualStateGroups(label1, CreateTestStateGroups());

			var groups1 = VisualStateManager.GetVisualStateGroups(label1);
			Assert.Equal(NormalStateName, groups1[0].CurrentState.Name);

			label1.IsEnabled = false;

			groups1 = VisualStateManager.GetVisualStateGroups(label1);
			Assert.Equal(DisabledStateName, groups1[0].CurrentState.Name);


			label1.SetValue(VisualElement.IsFocusedPropertyKey, true);
			groups1 = VisualStateManager.GetVisualStateGroups(label1);
			Assert.Equal(DisabledStateName, groups1[0].CurrentState.Name);

			label1.IsEnabled = true;
			groups1 = VisualStateManager.GetVisualStateGroups(label1);
			Assert.Equal(FocusedStateName, groups1[0].CurrentState.Name);


			label1.SetValue(VisualElement.IsFocusedPropertyKey, false);
			groups1 = VisualStateManager.GetVisualStateGroups(label1);
			Assert.Equal(NormalStateName, groups1[0].CurrentState.Name);
		}

		[Fact]
		public void VisualElementGoesToCorrectStateWhenAvailable()
		{
			var label = new Label();
			double targetBottomMargin = 1.5;

			var group = new VisualStateGroup();
			var list = new VisualStateGroupList();

			var normalState = new VisualState { Name = NormalStateName };
			normalState.Setters.Add(new Setter { Property = View.MarginBottomProperty, Value = targetBottomMargin });

			list.Add(group);
			group.States.Add(normalState);

			VisualStateManager.SetVisualStateGroups(label, list);

			Assert.Equal(label.Margin.Bottom, targetBottomMargin);
		}

		[Fact]
		public void VisualElementGoesToCorrectStateWhenAvailableFromSetter()
		{
			double targetBottomMargin = 1.5;

			var group = new VisualStateGroup();
			var list = new VisualStateGroupList();

			var normalState = new VisualState { Name = NormalStateName };
			normalState.Setters.Add(new Setter { Property = View.MarginBottomProperty, Value = targetBottomMargin });

			var x = new Setter
			{
				Property = VisualStateManager.VisualStateGroupsProperty,
				Value = list
			};

			list.Add(group);
			group.States.Add(normalState);

			var label1 = new Label();
			var label2 = new Label();

			x.Apply(label1, new SetterSpecificity());
			x.Apply(label2, new SetterSpecificity());

			Assert.Equal(label1.Margin.Bottom, targetBottomMargin);
			Assert.Equal(label2.Margin.Bottom, targetBottomMargin);
		}

		[Fact]
		public void VisualElementGoesToCorrectStateWhenSetterHasTarget()
		{
			double defaultMargin = default(double);
			double targetMargin = 1.5;

			var label1 = new Label();
			var label2 = new Label();
			INameScope nameScope = new NameScope();
			NameScope.SetNameScope(label1, nameScope);
			nameScope.RegisterName("Label1", label1);
			NameScope.SetNameScope(label2, nameScope);
			nameScope.RegisterName("Label2", label2);

			var list = new VisualStateGroupList
			{
				new VisualStateGroup
				{
					States =
					{
						new VisualState
						{
							Name = NormalStateName,
							Setters =
							{
								new Setter { Property = View.MarginBottomProperty, Value = targetMargin },
								new Setter { TargetName = "Label2", Property = View.MarginTopProperty, Value = targetMargin }
							}
						}
					}
				}
			};

			VisualStateManager.SetVisualStateGroups(label1, list);

			Assert.Equal(label1.Margin.Top, defaultMargin);
			Assert.Equal(label1.Margin.Bottom, targetMargin);
			Assert.Equal(label1.Margin.Left, defaultMargin);

			Assert.Equal(label2.Margin.Top, targetMargin);
			Assert.Equal(label2.Margin.Bottom, defaultMargin);
		}

		[Fact]
		public void CanRemoveAStateAndAddANewStateWithTheSameName()
		{
			var stateGroups = new VisualStateGroupList();
			var visualStateGroup = new VisualStateGroup { Name = CommonStatesGroupName };
			var normalState = new VisualState { Name = NormalStateName };
			var invalidState = new VisualState { Name = InvalidStateName };

			stateGroups.Add(visualStateGroup);
			visualStateGroup.States.Add(normalState);
			visualStateGroup.States.Add(invalidState);

			var name = visualStateGroup.States[0].Name;

			visualStateGroup.States.Remove(visualStateGroup.States[0]);

			visualStateGroup.States.Add(new VisualState { Name = name });
		}

		[Fact]
		public void RemovingCurrentStateClearsStateAndUnappliesSetters()
		{
			var label = new Label();
			var state = new VisualState
			{
				Name = NormalStateName,
				Setters =
				{
					new Setter { Property = Label.TextProperty, Value = "Active" }
				}
			};
			var group = new VisualStateGroup { States = { state } };

			VisualStateManager.SetVisualStateGroups(label, new VisualStateGroupList { group });

			Assert.Same(state, group.CurrentState);
			Assert.Equal("Active", label.Text);

			group.States.Remove(state);

			Assert.Null(group.CurrentState);
			Assert.Null(label.Text);
		}

		[Fact]
		public void CanRemoveAGroupAndAddANewGroupWithTheSameName()
		{
			var stateGroups = new VisualStateGroupList();
			var visualStateGroup = new VisualStateGroup { Name = CommonStatesGroupName };
			var secondVisualStateGroup = new VisualStateGroup { Name = "Whatevs" };
			var normalState = new VisualState { Name = NormalStateName };
			var invalidState = new VisualState { Name = InvalidStateName };

			stateGroups.Add(visualStateGroup);
			visualStateGroup.States.Add(normalState);
			visualStateGroup.States.Add(invalidState);

			stateGroups.Add(secondVisualStateGroup);

			var name = stateGroups[0].Name;

			stateGroups.Remove(stateGroups[0]);

			stateGroups.Add(new VisualStateGroup { Name = name });
		}

		[Fact]
		public void ClearDetachesStateTriggers()
		{
			var (groups, trigger) = CreateAttachedStateTriggerGroup();

			groups.Clear();

			Assert.False(trigger.IsAttached);
		}

		[Fact]
		public void RemoveDetachesStateTriggers()
		{
			var (groups, trigger) = CreateAttachedStateTriggerGroup();

			groups.Remove(groups[0]);

			Assert.False(trigger.IsAttached);
		}

		[Fact]
		public void RemoveNonMemberReturnsFalse()
		{
			var group = new VisualStateGroup { Name = CommonStatesGroupName };
			var groups = new VisualStateGroupList { group };

			var removed = groups.Remove(new VisualStateGroup { Name = "Missing" });

			Assert.False(removed);
			Assert.Single(groups);
			Assert.Same(group, groups[0]);
		}

		[Fact]
		public void RemoveAtDetachesStateTriggers()
		{
			var (groups, trigger) = CreateAttachedStateTriggerGroup();

			groups.RemoveAt(0);

			Assert.False(trigger.IsAttached);
		}

		[Fact]
		public void AddingDuplicateNamedGroupDetachesReplacedStateTriggers()
		{
			var (groups, trigger) = CreateAttachedStateTriggerGroup();

			groups.Add(new VisualStateGroup { Name = groups[0].Name });

			Assert.False(trigger.IsAttached);
		}

		[Fact]
		public void ReplacingGroupByIndexDetachesStateTriggers()
		{
			var (groups, trigger) = CreateAttachedStateTriggerGroup();

			groups[0] = new VisualStateGroup { Name = "Replacement" };

			Assert.False(trigger.IsAttached);
		}

		[Fact]
		public void ReplacingGroupByIndexWithSameGroupKeepsStateTriggersAttached()
		{
			var (groups, trigger) = CreateAttachedStateTriggerGroup();

			groups[0] = groups[0];

			Assert.True(trigger.IsAttached);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void RemovingGroupDetachesTriggersBeforeUnapplyingSetters(bool replaceGroupList)
		{
			var label = new Label();
			var trigger = new LifecycleStateTrigger();
			var state = new VisualState
			{
				Name = NormalStateName,
				StateTriggers = { trigger },
				Setters = { new Setter { Property = Label.TextProperty, Value = "Active" } }
			};
			var group = new VisualStateGroup { States = { state } };
			var groups = new VisualStateGroupList { group };
			VisualStateManager.SetVisualStateGroups(label, groups);
			_ = new Window { Page = new ContentPage { Content = label } };
			Assert.True(trigger.IsAttached);
			Assert.Equal("Active", label.Text);

			bool? attachedWhenUnapplied = null;
			label.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == Label.TextProperty.PropertyName)
					attachedWhenUnapplied = trigger.IsAttached;
			};

			if (replaceGroupList)
				VisualStateManager.SetVisualStateGroups(label, new VisualStateGroupList());
			else
				groups.Remove(group);

			Assert.Equal(false, attachedWhenUnapplied);
			Assert.Null(label.Text);
			Assert.Null(group.CurrentState);
			Assert.Equal(1, trigger.DetachCount);
		}

		static (VisualStateGroupList Groups, StateTriggerBase Trigger) CreateAttachedStateTriggerGroup()
		{
			var trigger = new TestStateTrigger();
			var groups = new VisualStateGroupList
			{
				new VisualStateGroup
				{
					Name = CommonStatesGroupName,
					States =
					{
						new VisualState
						{
							Name = NormalStateName,
							StateTriggers = { trigger }
						}
					}
				}
			};

			trigger.SendAttached();
			Assert.True(trigger.IsAttached);

			return (groups, trigger);
		}

		sealed class TestStateTrigger : StateTriggerBase
		{
		}


		public VisualStateManagerTests()
		{
			AppInfo.SetCurrent(new MockAppInfo() { RequestedTheme = AppTheme.Light });
			Application.Current = new Application();
		}


		public void Dispose()
		{
			Application.Current = null;
		}

		[Fact]
		//https://github.com/dotnet/maui/issues/6251
		public void AppThemeBindingInVSM()
		{

			var label = new Label() { BackgroundColor = Colors.Red };
			var list = new VisualStateGroupList
			{
				new VisualStateGroup
				{
					States =
					{
						new VisualState { Name = NormalStateName},
						new VisualState
						{
							Name = DisabledStateName,
							Setters =
							{
								new Setter { Property = View.BackgroundColorProperty, Value = new AppThemeBinding{ Light=Colors.Purple, Dark=Colors.Purple, Default=Colors.Purple } },
							}
						}
					}
				}
			};

			VisualStateManager.SetVisualStateGroups(label, list);

			Assert.Equal(label.BackgroundColor, Colors.Red);
			VisualStateManager.GoToState(label, DisabledStateName);
			Assert.Equal(label.BackgroundColor, Colors.Purple);
			VisualStateManager.GoToState(label, NormalStateName);
			Assert.Equal(label.BackgroundColor, Colors.Red);
		}

		[Fact]
		//https://github.com/dotnet/maui/issues/4139
		public void ChangingStyleContainingVSMShouldResetStateValue()
		{
			var label = new Label();
			var SelectedStateName = "Selected";

			var style0 = new Style(typeof(Label))
			{
				Setters = {
					new Setter { Property = Label.TextColorProperty, Value = Colors.Black},
					new Setter {
						Property = VisualStateManager.VisualStateGroupsProperty,
						Value = new VisualStateGroupList {
							new VisualStateGroup {
								States = {
									new VisualState { Name = NormalStateName },
									new VisualState {
										Name = SelectedStateName,
										Setters = { new Setter { Property = Label.TextColorProperty, Value=Colors.Red } }
									}
								}
							}
						}
					},
				}
			};

			var style1 = new Style(typeof(Label))
			{
				Setters = {
					new Setter { Property = Label.TextColorProperty, Value = Colors.Black},
					new Setter {
						Property = VisualStateManager.VisualStateGroupsProperty,
						Value = new VisualStateGroupList {
							new VisualStateGroup {
								States = {
									new VisualState { Name = NormalStateName },
									new VisualState {
										Name = SelectedStateName,
										Setters = { new Setter { Property = Label.TextColorProperty, Value=Colors.Cyan } }
									}
								}
							}
						}
					},
				}
			};

			label.Style = style0;
			Assert.Equal(label.TextColor, Colors.Black);
			VisualStateManager.GoToState(label, SelectedStateName);
			Assert.Equal(label.TextColor, Colors.Red);
			label.Style = style1;
			Assert.Equal(label.TextColor, Colors.Black);
		}

		[Fact]
		//https://github.com/dotnet/maui/issues/26208
		public void RemovingImplicitStyleUnappliesItsVisualStateSetters()
		{
			Application.Current.Resources.Add(new Style(typeof(Button))
			{
				Setters = {
					new Setter { Property = VisualElement.BackgroundColorProperty, Value = Colors.Blue },
					new Setter {
						Property = VisualStateManager.VisualStateGroupsProperty,
						Value = new VisualStateGroupList {
							new VisualStateGroup {
								Name = CommonStatesGroupName,
								States = {
									new VisualState { Name = NormalStateName },
									new VisualState { Name = DisabledStateName },
								}
							}
						}
					},
				}
			});

			var button = new Button();
			var page = new ContentPage { Content = button };
			Application.Current.MainPage = page;
			Assert.Equal(Brush.Default, button.Background);
			Assert.Equal(Colors.Blue, button.BackgroundColor);

			page.Resources.Add(CreateVisualStateBackgroundStyle(Colors.Red));
			Assert.Equal(Colors.Red, (button.Background as SolidColorBrush)?.Color);

			page.Resources.Remove(typeof(Button).FullName);
			page.Resources.Add(CreateVisualStateBackgroundStyle(Colors.Green));
			Assert.Equal(Colors.Green, (button.Background as SolidColorBrush)?.Color);

			page.Resources.Remove(typeof(Button).FullName);
			Assert.Equal(Brush.Default, button.Background);
			Assert.Equal(Colors.Blue, button.BackgroundColor);

			Application.Current.Resources.Remove(typeof(Button).FullName);
			page.Resources.Add(CreateVisualStateBackgroundStyle(Colors.Red));
			Assert.Equal(Colors.Red, (button.Background as SolidColorBrush)?.Color);
			Assert.Equal(VisualElement.BackgroundColorProperty.DefaultValue, button.BackgroundColor);

			page.Resources.Remove(typeof(Button).FullName);
			Assert.Equal(Brush.Default, button.Background);
			Assert.Empty(VisualStateManager.GetVisualStateGroups(button));
		}

		[Fact]
		public void RemovingImplicitStyleUnappliesActiveStateAndPreservesExplicitStyle()
		{
			var implicitStyle = CreateVisualStateBackgroundStyle(Colors.Red);
			var groups = (VisualStateGroupList)implicitStyle.Setters[0].Value;
			groups[0].States[1].Setters.Add(new Setter
			{
				Property = VisualElement.BackgroundProperty,
				Value = new SolidColorBrush(Colors.Green),
			});
			var explicitStyle = new Style(typeof(Button))
			{
				Setters = { new Setter { Property = Button.TextColorProperty, Value = Colors.Blue } },
			};
			var button = new Button { Style = explicitStyle };
			var page = new ContentPage { Content = button };
			page.Resources.Add(implicitStyle);
			Application.Current.MainPage = page;

			Assert.True(VisualStateManager.GoToState(button, "PointerOver"));
			Assert.Equal(Colors.Green, (button.Background as SolidColorBrush)?.Color);

			page.Resources.Remove(typeof(Button).FullName);
			Assert.Equal(Brush.Default, button.Background);
			Assert.Empty(VisualStateManager.GetVisualStateGroups(button));
			Assert.Same(explicitStyle, button.Style);
			Assert.Equal(Colors.Blue, button.TextColor);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void RemovingImplicitStylePreservesShellSelectedStateOnFallback(bool replaceWithNull)
		{
			var fallback = CreateVisualStateBackgroundStyle(Colors.Blue);
			fallback.ApplyToDerivedTypes = replaceWithNull;
			var fallbackGroup = ((VisualStateGroupList)fallback.Setters[0].Value)[0];
			fallbackGroup.States[0].Setters[0].Property = VisualElement.BackgroundColorProperty;
			fallbackGroup.States[0].Setters[0].Value = Colors.Blue;
			fallbackGroup.States.Add(new VisualState
			{
				Name = "Selected",
				Setters = { new Setter { Property = VisualElement.BackgroundColorProperty, Value = Colors.Green } },
			});
			Application.Current.Resources.Add(fallback);

			var local = CreateVisualStateBackgroundStyle(Colors.Red, replaceWithNull ? typeof(DerivedButton) : typeof(Button));
			var localGroup = ((VisualStateGroupList)local.Setters[0].Value)[0];
			localGroup.States[0].Setters[0].Property = VisualElement.BackgroundColorProperty;
			localGroup.States[0].Setters[0].Value = Colors.Red;
			localGroup.States.Add(new VisualState
			{
				Name = "Selected",
				Setters = { new Setter { Property = VisualElement.BackgroundColorProperty, Value = Colors.Orange } },
			});
			var button = replaceWithNull ? new DerivedButton() : new Button();
			var page = new ContentPage { Content = button };
			page.Resources.Add(local);
			Application.Current.MainPage = page;
			var updating = false;
			var notifications = 0;
			((IElementDefinition)button).AddResourcesChangedListener((sender, e) =>
			{
				if (updating)
					return;
				try
				{
					updating = true;
					notifications++;
					VisualStateManager.GoToState(button, "Selected", force: true);
				}
				finally
				{
					updating = false;
				}
			});
			Assert.True(VisualStateManager.GoToState(button, "Selected", force: true));
			Assert.Equal(Colors.Orange, button.BackgroundColor);

			if (replaceWithNull)
				page.Resources[typeof(DerivedButton).FullName] = null;
			else
				page.Resources.Remove(typeof(Button).FullName);

			Assert.Equal(Colors.Green, button.BackgroundColor);
			Assert.Equal(replaceWithNull ? 2 : 1, notifications);
		}

		[Fact]
		public void RemovingShadowedImplicitStyleDoesNotNotifyOrdinaryListeners()
		{
			var first = new ResourceDictionary { CreateVisualStateBackgroundStyle(Colors.Blue) };
			var last = new ResourceDictionary { CreateVisualStateBackgroundStyle(Colors.Red) };
			var button = new Button();
			var page = new ContentPage { Content = button };
			page.Resources.MergedDictionaries.Add(first);
			page.Resources.MergedDictionaries.Add(last);
			Application.Current.MainPage = page;
			var notifications = 0;
			((IElementDefinition)button).AddResourcesChangedListener((sender, e) => notifications++);

			page.Resources.MergedDictionaries.Remove(first);

			Assert.Equal(Colors.Red, (button.Background as SolidColorBrush)?.Color);
			Assert.Equal(0, notifications);
		}

		[Fact]
		public void RemovingLessSpecificImplicitStyleDoesNotNotifyOrdinaryListeners()
		{
			var baseStyle = CreateVisualStateBackgroundStyle(Colors.Blue);
			baseStyle.ApplyToDerivedTypes = true;
			Application.Current.Resources.Add(baseStyle);
			var button = new DerivedButton();
			var page = new ContentPage { Content = button };
			page.Resources.Add(CreateVisualStateBackgroundStyle(Colors.Red, typeof(DerivedButton)));
			Application.Current.MainPage = page;
			var notifications = 0;
			((IElementDefinition)button).AddResourcesChangedListener((sender, e) => notifications++);

			Application.Current.Resources.Remove(typeof(Button).FullName);

			Assert.Equal(Colors.Red, (button.Background as SolidColorBrush)?.Color);
			Assert.Equal(0, notifications);
		}

		[Fact]
		public void RemovingApplicationImplicitStyleUpdatesWindowContent()
		{
			var button = new Button();
			Application.Current.AddWindow(new Window(new ContentPage { Content = button }));
			Application.Current.Resources.Add(CreateVisualStateBackgroundStyle(Colors.Red));
			Assert.Equal(Colors.Red, (button.Background as SolidColorBrush)?.Color);

			Application.Current.Resources.Remove(typeof(Button).FullName);
			Assert.Equal(Brush.Default, button.Background);
			Assert.Empty(VisualStateManager.GetVisualStateGroups(button));
		}

		[Theory]
		[InlineData("Clear")]
		[InlineData("KeyValuePair")]
		[InlineData("MergedRemove")]
		[InlineData("MergedClear")]
		[InlineData("MergedReplace")]
		//https://github.com/dotnet/maui/issues/26208
		public void RemovingImplicitStyleFromResourcesRestoresApplicationStyle(string removal)
		{
			Application.Current.Resources.Add(CreateVisualStateBackgroundStyle(Colors.Blue));
			var pageStyle = CreateVisualStateBackgroundStyle(Colors.Red);
			var merged = new ResourceDictionary { pageStyle };
			var button = new Button();
			var page = new ContentPage { Content = button };
			Application.Current.MainPage = page;

			if (removal.StartsWith("Merged", StringComparison.Ordinal))
				page.Resources.MergedDictionaries.Add(merged);
			else
				page.Resources.Add(pageStyle);

			Assert.Equal(Colors.Red, (button.Background as SolidColorBrush)?.Color);

			switch (removal)
			{
				case "Clear":
					page.Resources.Clear();
					break;
				case "KeyValuePair":
					var collection = (ICollection<KeyValuePair<string, object>>)page.Resources;
					Assert.False(collection.Remove(new KeyValuePair<string, object>(typeof(Button).FullName, new Style(typeof(Button)))));
					Assert.Equal(Colors.Red, (button.Background as SolidColorBrush)?.Color);
					Assert.True(collection.Remove(new KeyValuePair<string, object>(typeof(Button).FullName, pageStyle)));
					break;
				case "MergedRemove":
					Assert.True(page.Resources.MergedDictionaries.Remove(merged));
					break;
				case "MergedClear":
					page.Resources.MergedDictionaries.Clear();
					break;
				case "MergedReplace":
					((IList<ResourceDictionary>)page.Resources.MergedDictionaries)[0] = new ResourceDictionary();
					break;
			}

			Assert.Equal(Colors.Blue, (button.Background as SolidColorBrush)?.Color);

			Application.Current.Resources.Remove(typeof(Button).FullName);
			Assert.Equal(Brush.Default, button.Background);
			Assert.Empty(VisualStateManager.GetVisualStateGroups(button));
		}

		[Fact]
		public void RemovingMergedImplicitStyleFallsBackToNextDictionary()
		{
			var first = new ResourceDictionary { CreateVisualStateBackgroundStyle(Colors.Blue) };
			var last = new ResourceDictionary { CreateVisualStateBackgroundStyle(Colors.Red) };
			var button = new Button();
			var page = new ContentPage { Content = button };
			page.Resources.MergedDictionaries.Add(first);
			page.Resources.MergedDictionaries.Add(last);
			Application.Current.MainPage = page;

			Assert.Equal(Colors.Red, (button.Background as SolidColorBrush)?.Color);
			page.Resources.MergedDictionaries.Remove(last);
			Assert.Equal(Colors.Blue, (button.Background as SolidColorBrush)?.Color);
			page.Resources.MergedDictionaries.Remove(first);
			Assert.Equal(Brush.Default, button.Background);

			last[typeof(Button).FullName] = CreateVisualStateBackgroundStyle(Colors.Green);
			Assert.Equal(Brush.Default, button.Background);
			page.Resources.MergedDictionaries.Add(last);
			Assert.Equal(Colors.Green, (button.Background as SolidColorBrush)?.Color);
		}

		[Fact]
		public void ReplacingMergedImplicitStyleWithNullUnappliesState()
		{
			Application.Current.Resources.Add(CreateVisualStateBackgroundStyle(Colors.Blue));
			var button = new Button();
			var page = new ContentPage { Content = button };
			page.Resources.MergedDictionaries.Add(new ResourceDictionary { CreateVisualStateBackgroundStyle(Colors.Red) });
			Application.Current.MainPage = page;
			Assert.Equal(Colors.Red, (button.Background as SolidColorBrush)?.Color);

			var merged = (IList<ResourceDictionary>)page.Resources.MergedDictionaries;
			merged[0] = new ResourceDictionary { { typeof(Button).FullName, null } };
			Assert.Equal(Brush.Default, button.Background);
			Assert.Empty(VisualStateManager.GetVisualStateGroups(button));

			merged[0] = new ResourceDictionary();
			Assert.Equal(Colors.Blue, (button.Background as SolidColorBrush)?.Color);
		}

		[Fact]
		public void RemovingParentImplicitStylePreservesChildMergedStyle()
		{
			var protectedButton = new Button();
			var inheritedButton = new Button();
			var page = new ContentPage
			{
				Content = new VerticalStackLayout { Children = { protectedButton, inheritedButton } },
			};
			page.Resources.MergedDictionaries.Add(new ResourceDictionary { CreateVisualStateBackgroundStyle(Colors.Green) });
			page.Resources.Add(CreateVisualStateBackgroundStyle(Colors.Red));
			Application.Current.MainPage = page;
			protectedButton.Resources.MergedDictionaries.Add(new ResourceDictionary { CreateVisualStateBackgroundStyle(Colors.Blue) });

			Assert.Equal(Colors.Blue, (protectedButton.Background as SolidColorBrush)?.Color);
			Assert.Equal(Colors.Red, (inheritedButton.Background as SolidColorBrush)?.Color);

			page.Resources.Remove(typeof(Button).FullName);

			Assert.Equal(Colors.Blue, (protectedButton.Background as SolidColorBrush)?.Color);
			Assert.Equal(Colors.Green, (inheritedButton.Background as SolidColorBrush)?.Color);
		}

		[Fact]
		public void RemovingImplicitStyleWithNullFallbackUnappliesState()
		{
			Application.Current.Resources.Add(typeof(Button).FullName, null);
			var button = new Button();
			var page = new ContentPage { Content = button };
			page.Resources.Add(CreateVisualStateBackgroundStyle(Colors.Red));
			Application.Current.MainPage = page;

			Assert.Equal(Colors.Red, (button.Background as SolidColorBrush)?.Color);
			page.Resources.Remove(typeof(Button).FullName);
			Assert.Equal(Brush.Default, button.Background);
			Assert.Empty(VisualStateManager.GetVisualStateGroups(button));
		}

		[Fact]
		public void ReplacingImplicitStyleWithNullUnappliesState()
		{
			Application.Current.Resources.Add(CreateVisualStateBackgroundStyle(Colors.Blue));
			var button = new Button();
			var page = new ContentPage { Content = button };
			page.Resources.Add(CreateVisualStateBackgroundStyle(Colors.Red));
			Application.Current.MainPage = page;
			Assert.Equal(Colors.Red, (button.Background as SolidColorBrush)?.Color);

			page.Resources[typeof(Button).FullName] = null;
			Assert.Equal(Brush.Default, button.Background);
			Assert.Empty(VisualStateManager.GetVisualStateGroups(button));

			page.Resources.Remove(typeof(Button).FullName);
			Assert.Equal(Colors.Blue, (button.Background as SolidColorBrush)?.Color);
		}

		[Theory]
		[InlineData("Page", false)]
		[InlineData("Page", true)]
		[InlineData("Source", false)]
		[InlineData("Source", true)]
		[InlineData("Application", false)]
		[InlineData("Application", true)]
		public void ReplacingResourceDictionaryUpdatesRemovedImplicitStyle(string owner, bool nullStyle)
		{
			var button = new Button();
			var page = new ContentPage { Content = button };
			Application.Current.MainPage = page;
			Application.Current.Resources.Add(CreateVisualStateBackgroundStyle(Colors.Blue));

			var initial = new ResourceDictionary { CreateVisualStateBackgroundStyle(Colors.Red) };
			if (owner == "Page")
				page.Resources = initial;
			else if (owner == "Source")
				page.Resources.SetSource(new Uri("First.xaml", UriKind.Relative), initial);
			else
				Application.Current.Resources = initial;
			Assert.Equal(Colors.Red, (button.Background as SolidColorBrush)?.Color);

			var replacement = new ResourceDictionary();
			if (nullStyle)
				replacement.Add(typeof(Button).FullName, null);
			if (owner == "Page")
				page.Resources = replacement;
			else if (owner == "Source")
				page.Resources.SetSource(new Uri("Second.xaml", UriKind.Relative), replacement);
			else
				Application.Current.Resources = replacement;

			if (owner == "Application" || nullStyle)
			{
				Assert.Equal(Brush.Default, button.Background);
				Assert.Empty(VisualStateManager.GetVisualStateGroups(button));
			}
			else
				Assert.Equal(Colors.Blue, (button.Background as SolidColorBrush)?.Color);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ReplacingResourceDictionaryDoesNotTemporarilyRestoreOldBaseStyle(bool sourceDictionary)
		{
			var oldBase = CreateVisualStateBackgroundStyle(Colors.Blue);
			oldBase.ApplyToDerivedTypes = true;
			Application.Current.Resources.Add(oldBase);

			var initial = new ResourceDictionary { CreateVisualStateBackgroundStyle(Colors.Red, typeof(DerivedButton)) };
			var button = new DerivedButton();
			var page = new ContentPage { Content = button };
			if (sourceDictionary)
				page.Resources.SetSource(new Uri("First.xaml", UriKind.Relative), initial);
			else
				page.Resources = initial;
			Application.Current.MainPage = page;
			Assert.Equal(Colors.Red, (button.Background as SolidColorBrush)?.Color);

			var observed = new List<Color>();
			button.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(VisualElement.Background) && button.Background is SolidColorBrush background)
					observed.Add(background.Color);
			};

			var newBase = CreateVisualStateBackgroundStyle(Colors.Green);
			newBase.ApplyToDerivedTypes = true;
			var replacement = new ResourceDictionary { newBase };
			if (sourceDictionary)
				page.Resources.SetSource(new Uri("Second.xaml", UriKind.Relative), replacement);
			else
				page.Resources = replacement;

			Assert.Equal(Colors.Green, (button.Background as SolidColorBrush)?.Color);
			Assert.DoesNotContain(Colors.Blue, observed);
		}

		[Theory]
		[InlineData(true, false)]
		[InlineData(false, false)]
		[InlineData(true, true)]
		[InlineData(false, true)]
		public void ClearingDerivedAndBaseImplicitStylesUnappliesBoth(bool derivedFirst, bool merged)
		{
			var derivedStyle = CreateVisualStateBackgroundStyle(Colors.Red, typeof(DerivedButton));
			var baseStyle = CreateVisualStateBackgroundStyle(Colors.Blue);
			baseStyle.ApplyToDerivedTypes = true;
			var resources = new ResourceDictionary();
			resources.Add(derivedFirst ? derivedStyle : baseStyle);
			resources.Add(derivedFirst ? baseStyle : derivedStyle);
			var button = new DerivedButton();
			var page = new ContentPage { Content = button };
			if (merged)
				page.Resources.MergedDictionaries.Add(resources);
			else
				page.Resources = resources;
			Application.Current.MainPage = page;
			Assert.Equal(Colors.Red, (button.Background as SolidColorBrush)?.Color);

			var backgroundsDuringClear = new List<Color>();
			button.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(VisualElement.Background) && button.Background is SolidColorBrush background)
					backgroundsDuringClear.Add(background.Color);
			};
			if (merged)
				page.Resources.MergedDictionaries.Clear();
			else
				page.Resources.Clear();
			Assert.Equal(Brush.Default, button.Background);
			Assert.Empty(VisualStateManager.GetVisualStateGroups(button));
			Assert.DoesNotContain(Colors.Blue, backgroundsDuringClear);

			page.Resources.Add(baseStyle);
			Assert.Equal(Colors.Blue, (button.Background as SolidColorBrush)?.Color);
			page.Resources.Add(derivedStyle);
			Assert.Equal(Colors.Red, (button.Background as SolidColorBrush)?.Color);
			page.Resources.Remove(typeof(DerivedButton).FullName);
			Assert.Equal(Colors.Blue, (button.Background as SolidColorBrush)?.Color);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void RemovingImplicitStyleFromNestedDictionaryRestoresApplicationStyle(bool sourceDictionary)
		{
			Application.Current.Resources.Add(CreateVisualStateBackgroundStyle(Colors.Blue));
			var inner = new ResourceDictionary { CreateVisualStateBackgroundStyle(Colors.Red) };
			var outer = new ResourceDictionary();
			if (sourceDictionary)
				outer.SetSource(new Uri("Source.xaml", UriKind.Relative), inner);
			else
				outer.MergedDictionaries.Add(inner);

			var button = new Button();
			var page = new ContentPage { Resources = outer, Content = button };
			Application.Current.MainPage = page;
			Assert.Equal(Colors.Red, (button.Background as SolidColorBrush)?.Color);

			inner.Clear();

			Assert.Equal(Colors.Blue, (button.Background as SolidColorBrush)?.Color);
		}

		sealed class DerivedButton : Button
		{
		}

		static Style CreateVisualStateBackgroundStyle(Color normal, Type targetType = null) => new Style(targetType ?? typeof(Button))
		{
			Setters = {
				new Setter {
					Property = VisualStateManager.VisualStateGroupsProperty,
					Value = new VisualStateGroupList {
						new VisualStateGroup {
							Name = CommonStatesGroupName,
							States = {
								new VisualState {
									Name = NormalStateName,
									Setters = { new Setter { Property = VisualElement.BackgroundProperty, Value = new SolidColorBrush(normal) } }
								},
								new VisualState { Name = "PointerOver" },
							}
						}
					}
				},
			}
		};

		[Fact]
		//https://github.com/dotnet/maui/issues/6857
		public void VSMFromStyleAreUnApplied()
		{
			var label = new Label
			{
				Style = new Style(typeof(Label))
				{
					Setters = {
						new Setter {
							Property = VisualStateManager.VisualStateGroupsProperty,
							Value = new VisualStateGroupList {
								new VisualStateGroup {
									States = {
										new VisualState { Name = NormalStateName },
									}
								}
							}
						},
					}
				}
			};

			Assert.NotNull(VisualStateManager.GetVisualStateGroups(label));
			Assert.Single(VisualStateManager.GetVisualStateGroups(label)); //the list applied by style has one group			
			label.ClearValue(Label.StyleProperty); //clear the style
			Assert.Empty(VisualStateManager.GetVisualStateGroups(label)); //default style (created by defaultValueCreator) has no groups
		}

		[Fact]
		//https://github.com/dotnet/maui/issues/6885
		public void UnapplyingVSMShouldUnapplySetters()
		{
			var label = new Label();
			var SelectedStateName = "Selected";

			VisualStateManager.SetVisualStateGroups(label, new VisualStateGroupList {
				new VisualStateGroup {
					States = {
						new VisualState {
							Name = SelectedStateName,
							Setters = { new Setter { Property=Label.TextColorProperty, Value=Colors.HotPink} }
						}
					}
				}
			});

			VisualStateManager.GoToState(label, SelectedStateName);
			Assert.Equal(label.TextColor, Colors.HotPink);
			label.ClearValue(VisualStateManager.VisualStateGroupsProperty);
			Assert.Empty(VisualStateManager.GetVisualStateGroups(label)); //default style (created by defaultValueCreator) has no groups
			Assert.False(label.TextColor == Colors.HotPink); //setter should be unapplied
		}

		[Theory(Skip = "This test was created to check performance characteristics; leaving it in because it may be useful again.")]
		[InlineData(1, 10)]
		[InlineData(1, 10000)]
		[InlineData(10, 100)]
		[InlineData(10, 10000)]
		public void ValidatePerformance(int groups, int states)
		{
			IList<VisualStateGroup> vsgs = new VisualStateGroupList();

			var groupList = new List<VisualStateGroup>();

			for (int n = 0; n < groups; n++)
			{
				groupList.Add(new VisualStateGroup { Name = n.ToString() });
			}

			var watch = new Stopwatch();

			watch.Start();

			foreach (var group in groupList)
			{
				vsgs.Add(group);
			}

			watch.Stop();

			double iterations = states;
			var random = new Random();

			for (int n = 0; n < iterations; n++)
			{
				var state = new VisualState { Name = n.ToString() };
				var group = groupList[random.Next(0, groups - 1)];
				watch.Start();
				group.States.Add(state);
				watch.Stop();
			}

			var average = watch.ElapsedMilliseconds / iterations;

			Debug.WriteLine($">>>>> VisualStateManagerTests ValidatePerformance: {watch.ElapsedMilliseconds}ms over {iterations} iterations; average of {average}ms");

		}

		[Fact]
		// Regression test for https://github.com/dotnet/maui/issues/34363
		// Button with locally-set BackgroundColor and TextColor should show the Disabled visual state
		// when IsEnabled=false, even when the VSM originates from an implicit style.
		public void ImplicitStyleDisabledVSMOverridesLocalValue()
		{
			var disabledColor = Colors.Gray;
			var normalColor = Colors.Blue;
			var localColor = Colors.Red;

			var disabledTextColor = Colors.LightGray;
			var normalTextColor = Colors.White;
			var localTextColor = Colors.Green;

			var normalState = new VisualState { Name = NormalStateName };
			normalState.Setters.Add(new Setter { Property = Button.BackgroundColorProperty, Value = normalColor });
			normalState.Setters.Add(new Setter { Property = Button.TextColorProperty, Value = normalTextColor });

			var disabledState = new VisualState { Name = DisabledStateName };
			disabledState.Setters.Add(new Setter { Property = Button.BackgroundColorProperty, Value = disabledColor });
			disabledState.Setters.Add(new Setter { Property = Button.TextColorProperty, Value = disabledTextColor });

			var vsgList = new VisualStateGroupList
			{
				new VisualStateGroup
				{
					Name = CommonStatesGroupName,
					States = { normalState, disabledState }
				}
			};

			var implicitStyle = new Style(typeof(Button))
			{
				Setters =
				{
					new Setter
					{
						Property = VisualStateManager.VisualStateGroupsProperty,
						Value = vsgList
					}
				}
			};

			var button = new Button();

			// Apply the implicit style (StyleImplicit = 0x080, below StyleBasedOn threshold — triggers implicit VSM downgrade)
			((IStyle)implicitStyle).Apply(button, new SetterSpecificity(SetterSpecificity.StyleImplicit, 0, 0, 0));

			// Locally set BackgroundColor and TextColor — ManualValueSetter wins over implicit VSM in Normal state
			button.BackgroundColor = localColor;
			button.TextColor = localTextColor;
			Assert.Equal(localColor, button.BackgroundColor);
			Assert.Equal(localTextColor, button.TextColor);

			// Disable the button — the Disabled VSM state should override both locally-set values
			button.IsEnabled = false;
			Assert.Equal(disabledColor, button.BackgroundColor);
			Assert.Equal(disabledTextColor, button.TextColor);

			// Re-enable — Normal state does NOT override the local values (preserves #18103 behavior)
			button.IsEnabled = true;
			Assert.Equal(localColor, button.BackgroundColor);
			Assert.Equal(localTextColor, button.TextColor);
		}

		[Fact]
		// Custom (non-system) VSM states defined in an implicit style should NOT be promoted to full
		// VSM priority. Only built-in MAUI system-driven states (Disabled, Focused, etc.) get promoted.
		// This prevents implicit-style custom states from unexpectedly overriding manually-set values.
		public void CustomImplicitStyleVSMStateDoesNotOverrideLocalValue()
		{
			const string customStateName = "Highlighted";
			var highlightedColor = Colors.Yellow;
			var localColor = Colors.Red;

			var normalState = new VisualState { Name = NormalStateName };
			var highlightedState = new VisualState { Name = customStateName };
			highlightedState.Setters.Add(new Setter { Property = Button.BackgroundColorProperty, Value = highlightedColor });

			var vsgList = new VisualStateGroupList
			{
				new VisualStateGroup
				{
					Name = CommonStatesGroupName,
					States = { normalState, highlightedState }
				}
			};

			var implicitStyle = new Style(typeof(Button))
			{
				Setters =
				{
					new Setter
					{
						Property = VisualStateManager.VisualStateGroupsProperty,
						Value = vsgList
					}
				}
			};

			var button = new Button();
			((IStyle)implicitStyle).Apply(button, new SetterSpecificity(SetterSpecificity.StyleImplicit, 0, 0, 0));

			// Locally set BackgroundColor — ManualValueSetter wins over the implicit-style VSM in Normal state
			button.BackgroundColor = localColor;
			Assert.Equal(localColor, button.BackgroundColor);

			// Transition to the custom state — custom state is NOT promoted, so ManualValueSetter still wins
			VisualStateManager.GoToState(button, customStateName);
			Assert.Equal(localColor, button.BackgroundColor);
		}
		[Fact]
		// https://github.com/dotnet/maui/issues/35399
		public void SelectHoverDeselectRestoresPointerOverState()
		{
			var element = new Label();
			var groups = CreateStateGroupsWithSelectedAndPointerOver();
			VisualStateManager.SetVisualStateGroups(element, groups);

			// 1. Select the item (simulates CollectionView selection)
			element.IsItemSelected = true;
			Assert.Equal(VisualStateManager.CommonStates.Selected, groups[0].CurrentState.Name);

			// 2. Simulate pointer hover while selected — Selected takes priority
			SetIsPointerOver(element, true);
			element.ChangeVisualState();
			Assert.Equal(VisualStateManager.CommonStates.Selected, groups[0].CurrentState.Name);

			// 3. Deselect while pointer is still hovering — should restore to PointerOver
			element.IsItemSelected = false;
			Assert.Equal(VisualStateManager.CommonStates.PointerOver, groups[0].CurrentState.Name);
		}

		[Fact]
		// https://github.com/dotnet/maui/issues/35399
		public void SelectedStatePreservedAcrossMouseHover()
		{
			var element = new Label();
			var groups = CreateStateGroupsWithSelectedAndPointerOver();
			VisualStateManager.SetVisualStateGroups(element, groups);

			// Select the item (simulates Shell flyout item selection)
			element.IsItemSelected = true;
			Assert.Equal(VisualStateManager.CommonStates.Selected, groups[0].CurrentState.Name);

			// Pointer enters — Selected should be preserved
			SetIsPointerOver(element, true);
			element.ChangeVisualState();
			Assert.Equal(VisualStateManager.CommonStates.Selected, groups[0].CurrentState.Name);

			// Pointer exits — Selected should still be preserved
			SetIsPointerOver(element, false);
			element.ChangeVisualState();
			Assert.Equal(VisualStateManager.CommonStates.Selected, groups[0].CurrentState.Name);
		}

		[Fact]
		// https://github.com/dotnet/maui/issues/35399
		public void IsEnabledToggleWhileSelectedPreservesState()
		{
			var element = new Label();
			var groups = CreateStateGroupsWithSelectedAndPointerOver();
			VisualStateManager.SetVisualStateGroups(element, groups);

			// Select the item
			element.IsItemSelected = true;
			Assert.Equal(VisualStateManager.CommonStates.Selected, groups[0].CurrentState.Name);

			// Disable — should go to Disabled
			element.IsEnabled = false;
			Assert.Equal(DisabledStateName, groups[0].CurrentState.Name);
			Assert.True(element.IsItemSelected); // selection flag preserved

			// Re-enable — should restore to Selected since IsItemSelected is still true
			element.IsEnabled = true;
			Assert.Equal(VisualStateManager.CommonStates.Selected, groups[0].CurrentState.Name);
		}

		[Fact]
		// https://github.com/dotnet/maui/issues/35399
		public void SelectingWhileDisabledStaysDisabledUntilReEnabled()
		{
			var element = new Label();
			var groups = CreateStateGroupsWithSelectedAndPointerOver();
			VisualStateManager.SetVisualStateGroups(element, groups);

			// Disable first
			element.IsEnabled = false;
			Assert.Equal(DisabledStateName, groups[0].CurrentState.Name);

			// Select while disabled — visual state should remain Disabled
			element.IsItemSelected = true;
			Assert.Equal(DisabledStateName, groups[0].CurrentState.Name);

			// Re-enable — now it should go to Selected
			element.IsEnabled = true;
			Assert.Equal(VisualStateManager.CommonStates.Selected, groups[0].CurrentState.Name);
		}

		[Fact]
		// https://github.com/dotnet/maui/issues/35399
		public void AssigningSameIsItemSelectedValueIsNoOp()
		{
			var element = new Label();
			var groups = CreateStateGroupsWithSelectedAndPointerOver();
			VisualStateManager.SetVisualStateGroups(element, groups);

			// Select the item
			element.IsItemSelected = true;
			Assert.Equal(VisualStateManager.CommonStates.Selected, groups[0].CurrentState.Name);

			// Manually set to Normal to detect if ChangeVisualState fires again
			VisualStateManager.GoToState(element, VisualStateManager.CommonStates.Normal);
			Assert.Equal(VisualStateManager.CommonStates.Normal, groups[0].CurrentState.Name);

			// Assign same value — should be a no-op (equality guard)
			element.IsItemSelected = true;
			Assert.Equal(VisualStateManager.CommonStates.Normal, groups[0].CurrentState.Name);
		}

		[Theory]
		[InlineData(StateTriggerRemovalOperation.Clear)]
		[InlineData(StateTriggerRemovalOperation.Remove)]
		[InlineData(StateTriggerRemovalOperation.RemoveAt)]
		[InlineData(StateTriggerRemovalOperation.Replace)]
		public void RemovingStateTriggerDetachesIt(StateTriggerRemovalOperation operation)
		{
			var trigger = new LifecycleStateTrigger();
			var state = new VisualState { Name = "Active", StateTriggers = { trigger } };
			var label = new Label();

			VisualStateManager.SetVisualStateGroups(label, new VisualStateGroupList
			{
				new VisualStateGroup { States = { state } }
			});

			var page = new ContentPage { Content = label };
			_ = new Window { Page = page };
			Assert.True(trigger.IsAttached);

			switch (operation)
			{
				case StateTriggerRemovalOperation.Clear:
					state.StateTriggers.Clear();
					break;
				case StateTriggerRemovalOperation.Remove:
					state.StateTriggers.Remove(trigger);
					break;
				case StateTriggerRemovalOperation.RemoveAt:
					state.StateTriggers.RemoveAt(0);
					break;
				case StateTriggerRemovalOperation.Replace:
					state.StateTriggers[0] = new LifecycleStateTrigger();
					break;
			}

			Assert.False(trigger.IsAttached);
			Assert.Equal(1, trigger.DetachCount);
			Assert.Null(trigger.VisualState);
		}

		[Fact]
		public void ReplacingStateTriggerWithSameInstanceDoesNotDetachIt()
		{
			var trigger = new LifecycleStateTrigger();
			var state = new VisualState { Name = "Active", StateTriggers = { trigger } };
			trigger.SendAttached();

			state.StateTriggers[0] = trigger;

			Assert.True(trigger.IsAttached);
			Assert.Equal(0, trigger.DetachCount);
			Assert.Same(state, trigger.VisualState);
		}

		[Theory]
		[InlineData(TriggerCallbackPath.GroupAdded)]
		[InlineData(TriggerCallbackPath.StateAdded)]
		[InlineData(TriggerCallbackPath.GroupRemoved)]
		[InlineData(TriggerCallbackPath.StateRemoved)]
		public void TriggerCallbackModifyingItsStateTriggersThrows(TriggerCallbackPath path)
		{
			var trigger = new MutatingStateTrigger();
			var state = new VisualState { Name = "Active", StateTriggers = { trigger } };
			var group = new VisualStateGroup { Name = CommonStatesGroupName };
			var groups = new VisualStateGroupList();
			var label = new Label();
			VisualStateManager.SetVisualStateGroups(label, groups);
			_ = new Window { Page = new ContentPage { Content = label } };

			group.States.Add(state);
			if (path != TriggerCallbackPath.GroupAdded)
				groups.Add(group);
			if (path == TriggerCallbackPath.StateAdded)
				group.States.Remove(state);

			if (path is TriggerCallbackPath.GroupAdded or TriggerCallbackPath.StateAdded)
				trigger.MutateOnAttached = true;
			else
				trigger.MutateOnDetached = true;

			// The trigger collection is being iterated while the callback modifies it.
			Assert.Throws<InvalidOperationException>(() =>
			{
				switch (path)
				{
					case TriggerCallbackPath.GroupAdded:
						groups.Add(group);
						break;
					case TriggerCallbackPath.StateAdded:
						group.States.Add(state);
						break;
					case TriggerCallbackPath.GroupRemoved:
						groups.Remove(group);
						break;
					case TriggerCallbackPath.StateRemoved:
						group.States.Remove(state);
						break;
				}
			});
			Assert.Equal(2, state.StateTriggers.Count);
		}

		public enum TriggerCallbackPath
		{
			GroupAdded,
			StateAdded,
			GroupRemoved,
			StateRemoved,
		}

		sealed class MutatingStateTrigger : StateTriggerBase
		{
			public bool MutateOnAttached { get; set; }
			public bool MutateOnDetached { get; set; }

			protected override void OnAttached() => Mutate(MutateOnAttached);

			protected override void OnDetached() => Mutate(MutateOnDetached);

			void Mutate(bool enabled)
			{
				if (enabled && VisualState is { } state)
				{
					MutateOnAttached = MutateOnDetached = false;
					state.StateTriggers.Add(new StateTrigger());
				}
			}
		}

		static VisualStateGroupList CreateStateGroupsWithSelectedAndPointerOver()
		{
			return new VisualStateGroupList
			{
				new VisualStateGroup
				{
					Name = CommonStatesGroupName,
					States =
					{
						new VisualState { Name = NormalStateName },
						new VisualState { Name = VisualStateManager.CommonStates.Selected },
						new VisualState { Name = VisualStateManager.CommonStates.PointerOver },
						new VisualState { Name = DisabledStateName },
					}
				}
			};
		}

		static void SetIsPointerOver(VisualElement element, bool value)
		{
			var field = typeof(VisualElement).GetField("_isPointerOver", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
			field!.SetValue(element, value);
		}

		public enum StateTriggerRemovalOperation
		{
			Clear,
			Remove,
			RemoveAt,
			Replace,
		}

		sealed class LifecycleStateTrigger : StateTriggerBase
		{
			public int DetachCount { get; private set; }

			protected override void OnDetached()
			{
				DetachCount++;
			}
		}

		[Fact]
		public void InvalidateVisualStatesReappliesMutatedSetter()
		{
			var label = new Label();
			var normalState = new VisualState { Name = NormalStateName };
			normalState.Setters.Add(new Setter { Property = Label.TextProperty, Value = "original" });

			var group = new VisualStateGroup { Name = CommonStatesGroupName };
			group.States.Add(normalState);

			var groups = new VisualStateGroupList { group };
			VisualStateManager.SetVisualStateGroups(label, groups);

			// Initial state should be applied
			Assert.Equal("original", label.Text);

			// Mutate the setter in-place — the label should NOT update yet
			normalState.Setters[0].Value = "mutated";
			Assert.Equal("original", label.Text);

			// After InvalidateVisualStates, the new value should be applied
			VisualStateManager.InvalidateVisualStates(label);
			Assert.Equal("mutated", label.Text);
		}

		[Fact]
		public void InvalidateVisualStatesWithNoGroupsDoesNotThrow()
		{
			var label = new Label();
			var exception = Record.Exception(() => VisualStateManager.InvalidateVisualStates(label));
			Assert.Null(exception);
		}

		[Fact]
		public void InvalidateVisualStatesWithNoCurrentStateDoesNotThrow()
		{
			var label = new Label();
			var groups = CreateStateGroupsWithoutNormalState();
			VisualStateManager.SetVisualStateGroups(label, groups);

			// No current state is set (no Normal state)
			var exception = Record.Exception(() => VisualStateManager.InvalidateVisualStates(label));
			Assert.Null(exception);
		}

		[Fact]
		public void BindingContextAndVisualStateChangesDoNotCreateVisualStateGroups()
		{
			var label = new Label();

			label.BindingContext = new object();
			label.IsEnabled = false;
			label.IsEnabled = true;

			Assert.False(label.IsSet(VisualStateManager.VisualStateGroupsProperty));
		}

		[Fact]
		public void BindingContextPropagatesToStateTriggers()
		{
			var label = new Label();
			var trigger = new StateTrigger();
			var state = new VisualState { Name = "Bound", StateTriggers = { trigger } };
			VisualStateManager.SetVisualStateGroups(label, new VisualStateGroupList { new VisualStateGroup { States = { state } } });
			var context = new object();

			label.BindingContext = context;

			Assert.Same(context, trigger.BindingContext);
		}

		[Fact]
		public void DefaultVisualStateGroupListBehavesAsEmptyListUntilAGroupIsAdded()
		{
			var label = new Label();
			var groups = VisualStateManager.GetVisualStateGroups(label);
			var group = CreateTestStateGroups()[0];

			Assert.Empty(groups);
			Assert.DoesNotContain(group, groups);
			Assert.Equal(-1, groups.IndexOf(group));
			Assert.False(groups.Remove(group));
			groups.Clear();
			Assert.Throws<ArgumentOutOfRangeException>(() => groups[0]);
			Assert.False(label.HasVisualStateGroups());

			groups.Add(group);

			Assert.Same(group, Assert.Single(groups));
			Assert.True(label.HasVisualStateGroups());
			Assert.True(VisualStateManager.GoToState(label, NormalStateName));
		}

		[Fact]
		public void ClonedStatesKeepSettersAndTriggersIndependentOfTheSource()
		{
			const string selectedStateName = "Selected";
			var setter = new Setter { Property = Label.TextProperty, Value = "selected" };
			var trigger = new TestStateTrigger();
			var source = new VisualStateGroupList();
			var group = new VisualStateGroup { Name = CommonStatesGroupName };
			group.States.Add(new VisualState { Name = NormalStateName });
			var selected = new VisualState { Name = selectedStateName };
			selected.Setters.Add(setter);
			selected.StateTriggers.Add(trigger);
			group.States.Add(selected);
			source.Add(group);

			var label = new Label();
			VisualStateManager.SetVisualStateGroups(label, (VisualStateGroupList)source.Clone());
			var clonedGroup = VisualStateManager.GetVisualStateGroups(label)[0];
			var clonedNormal = clonedGroup.States[0];
			var clonedSelected = clonedGroup.States[1];

			Assert.Empty(clonedNormal.Setters);
			Assert.Empty(clonedNormal.StateTriggers);
			Assert.Same(setter, Assert.Single(clonedSelected.Setters));
			Assert.Same(trigger, Assert.Single(clonedSelected.StateTriggers));
			Assert.Same(clonedSelected, trigger.VisualState);
			Assert.Equal(group.States[0], clonedNormal);
			Assert.Equal(selected, clonedSelected);

			// Setters added to a clone's initially empty state apply to that element only.
			clonedNormal.Setters.Add(new Setter { Property = Label.TextProperty, Value = "normal" });
			Assert.Empty(group.States[0].Setters);
			Assert.NotEqual(group.States[0], clonedNormal);

			Assert.True(VisualStateManager.GoToState(label, selectedStateName));
			Assert.Equal("selected", label.Text);
			Assert.True(VisualStateManager.GoToState(label, NormalStateName));
			Assert.Equal("normal", label.Text);
		}

		[Fact]
		public void TriggersAddedToAnEmptyStateAreAttachedAndActivateIt()
		{
			var page = new ContentPage();
			_ = new TestWindow(page);
			var label = new Label();
			page.Content = label;
			VisualStateManager.SetVisualStateGroups(label, CreateTestStateGroups());
			var group = VisualStateManager.GetVisualStateGroups(label)[0];
			var pressed = group.States.Single(state => state.Name == PressedStateName);

			var trigger = new StateTrigger();
			pressed.StateTriggers.Add(trigger);
			Assert.Same(pressed, trigger.VisualState);

			trigger.IsActive = true;

			Assert.Equal(PressedStateName, group.CurrentState.Name);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void GetActiveTriggerWithAtMostOneMatchDoesNotAllocate(bool isActive)
		{
			var state = new VisualState { Name = "Active", StateTriggers = { new StateTrigger { IsActive = isActive } } };
			var group = new VisualStateGroup
			{
				States =
				{
					new VisualState { Name = "Inactive", StateTriggers = { new StateTrigger() } },
					state,
				},
			};
			var result = group.GetActiveTrigger();

			var before = GC.GetAllocatedBytesForCurrentThread();
			for (var i = 0; i < 100; i++)
				result = group.GetActiveTrigger();
			var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
			GC.KeepAlive(group);

			Assert.Equal(0, allocated);
			Assert.Same(isActive ? state : null, result);
		}

		[Fact]
		public void CloningEmptyStatesDoesNotAllocateTheirCollections()
		{
			const int stateCount = 64;
			var groups = new VisualStateGroupList();
			var group = new VisualStateGroup { Name = CommonStatesGroupName };
			for (var i = 0; i < stateCount; i++)
				group.States.Add(new VisualState { Name = "State" + i });
			groups.Add(group);

			var allocated = long.MaxValue;
			for (var attempt = 0; attempt < 6; attempt++)
			{
				var before = GC.GetAllocatedBytesForCurrentThread();
				GC.KeepAlive(groups.Clone());

				if (attempt > 0)
					allocated = Math.Min(allocated, GC.GetAllocatedBytesForCurrentThread() - before);
			}

			// A cloned state is the VisualState object plus its slot in the group's list; empty setter
			// and trigger collections (and the trigger list's delegates) must not be created.
			var perState = allocated / stateCount;
			Assert.True(perState <= 20 * IntPtr.Size, $"Cloning allocated {perState} bytes per state ({allocated} total).");
		}

		[Fact]
		public void ReassigningVisualElementDoesNotAllocate()
		{
			var label = new Label();
			var groups = new VisualStateGroupList();
			var group = new VisualStateGroup { Name = CommonStatesGroupName };

			var allocated = long.MaxValue;
			for (var attempt = 0; attempt < 6; attempt++)
			{
				var before = GC.GetAllocatedBytesForCurrentThread();
				for (var i = 0; i < 100; i++)
				{
					groups.VisualElement = label;
					groups.VisualElement = null;
					group.VisualElement = label;
					group.VisualElement = null;
				}

				if (attempt > 0)
					allocated = Math.Min(allocated, GC.GetAllocatedBytesForCurrentThread() - before);
			}

			Assert.Equal(0, allocated);
			group.VisualElement = label;
			Assert.Same(label, group.VisualElement);
		}

		[Fact]
		public void CloningDoesNotDetachTheSourceGroups()
		{
			var label = new Label();
			var source = CreateTestStateGroups();
			VisualStateManager.SetVisualStateGroups(label, source);

			var clone = (VisualStateGroupList)source.Clone();

			Assert.Same(label, source[0].VisualElement);
			Assert.Null(clone[0].VisualElement);
		}

		[Fact]
		public void GoToStateDoesNotAllocate()
		{
			var label = new Label();
			var groups = CreateTestStateGroups();
			// Setters on both states exercise the apply/unapply loops on each transition.
			groups[0].States.Single(state => state.Name == NormalStateName).Setters.Add(new Setter { Property = Label.TextProperty, Value = "normal" });
			groups[0].States.Single(state => state.Name == InvalidStateName).Setters.Add(new Setter { Property = Label.TextProperty, Value = "invalid" });
			VisualStateManager.SetVisualStateGroups(label, groups);
			const int transitions = 200;

			var allocated = long.MaxValue;
			for (var attempt = 0; attempt < 6; attempt++)
			{
				var before = GC.GetAllocatedBytesForCurrentThread();
				for (var i = 0; i < transitions / 2; i++)
				{
					VisualStateManager.GoToState(label, InvalidStateName);
					VisualStateManager.GoToState(label, NormalStateName);
				}

				if (attempt > 0)
					allocated = Math.Min(allocated, GC.GetAllocatedBytesForCurrentThread() - before);
			}

			Assert.Equal(0, allocated);
			Assert.Equal("normal", label.Text);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void GoToStateThrowsWhenPropertyChangedRemovesASetter(bool unapply)
		{
			var groups = CreateTestStateGroups();
			var state = groups[0].States.Single(state => state.Name == InvalidStateName);
			state.Setters.Add(new Setter { Property = Label.TextProperty, Value = "invalid" });
			state.Setters.Add(new Setter { Property = Label.TextColorProperty, Value = Colors.Red });
			var label = new Label();
			VisualStateManager.SetVisualStateGroups(label, groups);
			if (unapply)
				Assert.True(VisualStateManager.GoToState(label, InvalidStateName));

			label.PropertyChanged += (_, args) =>
			{
				if (args.PropertyName == nameof(Label.Text))
					state.Setters.RemoveAt(0);
			};

			Assert.Throws<InvalidOperationException>(() =>
				VisualStateManager.GoToState(label, unapply ? NormalStateName : InvalidStateName));
			Assert.Same(Label.TextColorProperty, Assert.Single(state.Setters).Property);
		}
	}
}
