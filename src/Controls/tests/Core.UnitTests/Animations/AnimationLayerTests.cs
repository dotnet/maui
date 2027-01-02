using System.Collections.Generic;
using System.ComponentModel;
using Microsoft.Maui.Controls.Animations;
using Microsoft.Maui.Graphics;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests.Animations
{
	// The animation rank (SetterSpecificity.Animation): an animation shows a value without owning the property.
	public class AnimationLayerTests : AnimationTestBase
	{
		class ViewModel : INotifyPropertyChanged
		{
			double _value;

			public double Value
			{
				get => _value;
				set
				{
					_value = value;
					PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
				}
			}

			public int SetCount { get; set; }

			public event PropertyChangedEventHandler PropertyChanged;
		}

		[Fact]
		public void AnimationRankSitsBetweenVisualStatesAndHandler()
		{
			var highestVsm = new SetterSpecificity(1, 0xFFFF, 1, 1, 0, 0xFF, 0xFF, 0xFF);

			Assert.True(SetterSpecificity.Animation > highestVsm);
			Assert.True(SetterSpecificity.Animation > SetterSpecificity.ManualValueSetter);
			Assert.True(SetterSpecificity.Animation > SetterSpecificity.VisualStateSetter);
			Assert.True(SetterSpecificity.Animation < SetterSpecificity.FromHandler);
			Assert.False(SetterSpecificity.Animation.IsVsm);
			Assert.False(SetterSpecificity.Animation.IsManual);
			Assert.False(SetterSpecificity.Animation.IsBinding);
			Assert.False(SetterSpecificity.Animation.IsDynamicResource);
			Assert.Equal(SetterSpecificity.Animation, SetterSpecificity.Animation.WithFullVsmPriority());
		}

		[Fact]
		public void HoldShowsValueAndRaisesOneNotification()
		{
			var label = new Label { Opacity = 0.5 };
			var counter = new ChangeCounter(label, nameof(Label.Opacity));

			var result = label.SetAnimationValue(VisualElement.OpacityProperty, 0.2, new TestOwner());

			Assert.Equal(AnimationWriteResult.Written, result);
			Assert.Equal(0.2, label.Opacity);
			Assert.Equal(0.5, label.GetAnimationBaseValue(VisualElement.OpacityProperty));
			Assert.Equal(1, counter.Changed);
			Assert.Equal(1, counter.Changing);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void NonOptedInPropertyCoercesOnlyBeforePropertyChanging(bool animate)
		{
			int maximum = 5;
			int coercions = 0;
			var property = BindableProperty.Create("Value", typeof(int), typeof(Label), 0,
				coerceValue: (_, value) =>
				{
					coercions++;
					return System.Math.Min((int)value, maximum);
				},
				propertyChanging: (_, _, _) => maximum = 2);
			var label = new Label();
			if (animate)
				Assert.Equal(AnimationWriteResult.Written, label.SetAnimationValue(property, 9, new TestOwner()));
			else
				label.SetValue(property, 9);

			Assert.Equal(2, maximum);
			Assert.Equal(5, label.GetValue(property));
			Assert.Equal(1, coercions);
		}

		[Fact]
		public void LowerWritesDuringHoldAreStoredWithoutNotification()
		{
			var label = new Label();
			var owner = new TestOwner();
			label.SetAnimationValue(VisualElement.OpacityProperty, 0.2, owner);
			var counter = new ChangeCounter(label, nameof(Label.Opacity));

			label.Opacity = 0.7;

			Assert.Equal(0.2, label.Opacity);
			Assert.Equal(0.7, label.GetAnimationBaseValue(VisualElement.OpacityProperty));
			Assert.Equal(0, counter.Changed);
			Assert.Equal(1, owner.BaseValueChanges);
		}

		[Fact]
		public void ReleaseShowsLatestBaseValueWithExactlyOneNotification()
		{
			var label = new Label();
			var owner = new TestOwner();
			label.SetAnimationValue(VisualElement.OpacityProperty, 0.2, owner);
			label.Opacity = 0.7;
			var counter = new ChangeCounter(label, nameof(Label.Opacity));

			label.ClearAnimationValue(VisualElement.OpacityProperty, owner);

			Assert.Equal(0.7, label.Opacity);
			Assert.False(label.HasAnimationValue(VisualElement.OpacityProperty));
			Assert.Equal(1, counter.Changed);
			Assert.Equal(1, counter.Changing);
		}

		[Theory]
		[InlineData(3, 2, 3, 4)]
		[InlineData(2, 3, 4, 3)]
		public void ReleaseProjectsTheRevealedSliderStyleOnTheCurrentGrid(double initialStep, double newStep, double initial, double expected)
		{
			var slider = new Slider { StepSize = initialStep, Maximum = 10, Style = SliderValueStyle(4) };
			Assert.Equal(initial, slider.Value);
			var owner = new TestOwner();
			Assert.Equal(AnimationWriteResult.Written, slider.SetAnimationValue(Slider.ValueProperty, 6d, owner));

			slider.StepSize = newStep;
			Assert.Equal(6d, slider.Value);
			var counter = new ChangeCounter(slider, nameof(Slider.Value));
			slider.PropertyChanging += CheckHeldValue;
			slider.ValueChanged += CheckReleasedValue;

			slider.ClearAnimationValue(Slider.ValueProperty, owner);
			slider.PropertyChanging -= CheckHeldValue;
			slider.ValueChanged -= CheckReleasedValue;

			Assert.Equal(expected, slider.Value);
			Assert.Equal(1, counter.Changed);
			Assert.Equal(1, counter.Changing);
			slider.StepSize = null;
			Assert.Equal(4d, slider.Value);

			void CheckHeldValue(object sender, PropertyChangingEventArgs e)
			{
				if (e.PropertyName == nameof(Slider.Value))
					Assert.Equal(6d, slider.Value);
			}

			void CheckReleasedValue(object sender, ValueChangedEventArgs e)
			{
				Assert.Equal(6d, e.OldValue);
				Assert.Equal(expected, e.NewValue);
				Assert.Equal(expected, slider.Value);
			}
		}

		[Fact]
		public void ReleasePreservesTheLocalVisualStateSliderRequest()
		{
			var slider = new Slider { Maximum = 10, StepSize = 3 };
			var stepped = new VisualState
			{
				Name = "Stepped",
				Setters = { new Setter { Property = Slider.ValueProperty, Value = 4d } }
			};
			VisualStateManager.SetVisualStateGroups(slider, new VisualStateGroupList
			{
				new VisualStateGroup { States = { stepped } }
			});
			Assert.True(VisualStateManager.GoToState(slider, "Stepped"));
			Assert.Equal(3d, slider.Value);

			var player = Storyboard.Create()
				.WithDuration(Ms(100))
				.WithFillMode(AnimationFillMode.None)
				.AddTrack<double>(Slider.ValueProperty, track => track.At(0, 6d).At(1, 6d))
				.Build()
				.Begin(slider);

			Advance(50);
			Assert.Equal(6d, slider.Value);

			Advance(60);
			Assert.Equal(AnimationResult.Completed, player.Completion.Result);
			Assert.Equal(3d, slider.Value);
			slider.StepSize = null;
			Assert.Equal(4d, slider.Value);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void SliderValueQueuedDuringAnimationReleaseRetainsItsRequest(bool useBindableProperty)
		{
			var slider = new Slider { StepSize = 3, Maximum = 10, Style = SliderValueStyle(4) };
			var player = HoldSliderValue(slider);
			var changes = new List<double>();
			slider.ValueChanged += (_, e) => changes.Add(e.NewValue);
			slider.PropertyChanging += SetLocalValue;

			player.Stop(StopBehavior.Release);

			Assert.Equal(new[] { 3d, 9d }, changes);
			Assert.Equal(9d, slider.Value);
			slider.StepSize = null;
			Assert.Equal(8d, slider.Value);

			void SetLocalValue(object sender, PropertyChangingEventArgs e)
			{
				if (e.PropertyName != nameof(Slider.Value))
					return;

				slider.PropertyChanging -= SetLocalValue;
				Assert.Equal(6d, slider.Value);
				if (useBindableProperty)
					slider.SetValue(Slider.ValueProperty, 8d);
				else
					slider.Value = 8d;
			}
		}

		StoryboardPlayer HoldSliderValue(Slider slider)
		{
			var player = Storyboard.Create()
				.WithDuration(Ms(100))
				.WithFillMode(AnimationFillMode.None)
				.AddTrack<double>(Slider.ValueProperty, track => track.At(0, 6d).At(1, 6d))
				.Build()
				.Begin(slider);

			Advance(50);
			Assert.Equal(6d, slider.Value);
			return player;
		}

		[Fact]
		public void ReleaseOnEqualValueRaisesNothing()
		{
			var label = new Label { Opacity = 0.3 };
			var owner = new TestOwner();
			label.SetAnimationValue(VisualElement.OpacityProperty, 0.3, owner);
			var counter = new ChangeCounter(label, nameof(Label.Opacity));

			label.ClearAnimationValue(VisualElement.OpacityProperty, owner);

			Assert.Equal(0, counter.Changed);
		}

		[Fact]
		public void ContinuousSliderRangeChangeDuringAnimationUsesLegacyRequest()
		{
			var slider = new Slider { Maximum = 10, Style = SliderValueStyle(4) };
			var player = HoldSliderValue(slider);
			player.Pause();

			var changes = new List<(double Old, double New)>();
			slider.ValueChanged += (_, e) => changes.Add((e.OldValue, e.NewValue));
			slider.Maximum = 5;
			Assert.Equal(6d, slider.Value);
			Assert.Empty(changes);

			player.Stop(StopBehavior.Release);

			Assert.Equal(5d, slider.Value);
			Assert.Equal((6d, 5d), Assert.Single(changes));
		}

		[Fact]
		public void ReleaseByAnotherOwnerIsIgnored()
		{
			var label = new Label();
			label.SetAnimationValue(VisualElement.OpacityProperty, 0.2, new TestOwner());

			label.ClearAnimationValue(VisualElement.OpacityProperty, new TestOwner());

			Assert.Equal(0.2, label.Opacity);
		}

		[Fact]
		public void TakeOverReplacesInPlaceWithoutNotifyingAtTheSwitch()
		{
			var label = new Label();
			var first = new TestOwner();
			var second = new TestOwner();
			label.SetAnimationValue(VisualElement.OpacityProperty, 0.4, first);
			var counter = new ChangeCounter(label, nameof(Label.Opacity));

			label.SetAnimationValue(VisualElement.OpacityProperty, 0.4, second);

			Assert.Equal(0, counter.Changed);
			Assert.Equal(AnimationHoldLossReason.TakenOver, first.LostReason);
			Assert.Null(second.LostReason);
			Assert.Same(second, label.GetAnimationOwner(VisualElement.OpacityProperty));
		}

		[Fact]
		public void HandlerWriteEndsHoldAndStands()
		{
			var entry = new Entry { Text = "base" };
			var owner = new TestOwner();
			entry.SetAnimationValue(Entry.TextProperty, "animated", owner);

			entry.SetValueFromRenderer(Entry.TextProperty, "typed");

			Assert.Equal("typed", entry.Text);
			Assert.False(entry.HasAnimationValue(Entry.TextProperty));
			Assert.Equal(AnimationHoldLossReason.HandlerWrite, owner.LostReason);

			// Releasing afterwards keeps the user's value.
			entry.ClearAnimationValue(Entry.TextProperty, owner);
			Assert.Equal("typed", entry.Text);
		}

		[Fact]
		public void HandlerEchoOfShownValueDoesNotEndHold()
		{
			var label = new Label { Opacity = 0.9 };
			var owner = new TestOwner();
			label.SetAnimationValue(VisualElement.OpacityProperty, 0.4, owner);

			label.SetValueFromRenderer(VisualElement.OpacityProperty, 0.4);

			Assert.True(label.HasAnimationValue(VisualElement.OpacityProperty));
			Assert.Null(owner.LostReason);
			label.ClearAnimationValue(VisualElement.OpacityProperty, owner);
			Assert.Equal(0.9, label.Opacity);
		}

		[Fact]
		public void AnimatedValuesNeverReachABindingSource()
		{
			var vm = new ViewModel { Value = 0.5 };
			var label = new Label { BindingContext = vm };
			label.SetBinding(VisualElement.OpacityProperty, new Binding(nameof(ViewModel.Value), BindingMode.OneWay));
			var owner = new TestOwner();

			label.SetAnimationValue(VisualElement.OpacityProperty, 0.1, owner);

			Assert.Equal(0.1, label.Opacity);
			Assert.Equal(0.5, vm.Value);
		}

		[Fact]
		public void TwoWayBoundPropertiesAreExcluded()
		{
			var vm = new ViewModel { Value = 0.5 };
			var label = new Label { BindingContext = vm };
			label.SetBinding(VisualElement.OpacityProperty, new Binding(nameof(ViewModel.Value), BindingMode.TwoWay));

			var result = label.SetAnimationValue(VisualElement.OpacityProperty, 0.1, new TestOwner());

			Assert.Equal(AnimationWriteResult.Excluded, result);
			Assert.Equal(0.5, label.Opacity);
			Assert.Equal(0.5, vm.Value);
		}

		[Fact]
		public void BindingUpdatesDuringHoldShowOnRelease()
		{
			var vm = new ViewModel { Value = 0.5 };
			var label = new Label { BindingContext = vm };
			label.SetBinding(VisualElement.OpacityProperty, new Binding(nameof(ViewModel.Value)));
			var owner = new TestOwner();
			label.SetAnimationValue(VisualElement.OpacityProperty, 0.1, owner);

			vm.Value = 0.8;
			Assert.Equal(0.1, label.Opacity);

			label.ClearAnimationValue(VisualElement.OpacityProperty, owner);
			Assert.Equal(0.8, label.Opacity);

			// The binding is still live.
			vm.Value = 0.6;
			Assert.Equal(0.6, label.Opacity);
		}

		[Fact]
		public void OneWaySetBindingPreservesHold()
		{
			var vm = new ViewModel { Value = 0.5 };
			var label = new Label { BindingContext = vm, Opacity = 0.9 };
			var owner = new TestOwner();
			label.SetAnimationValue(VisualElement.OpacityProperty, 0.1, owner);

			label.SetBinding(VisualElement.OpacityProperty, new Binding(nameof(ViewModel.Value)));

			Assert.Equal(0.1, label.Opacity);
			Assert.True(label.HasAnimationValue(VisualElement.OpacityProperty));
			label.ClearAnimationValue(VisualElement.OpacityProperty, owner);
			Assert.Equal(0.5, label.Opacity);
		}

		[Fact]
		public void TwoWaySetBindingDuringHoldEndsItAndSourceNeverSeesAnimatedValue()
		{
			var vm = new ViewModel { Value = 0.5 };
			var label = new Label { BindingContext = vm };
			var owner = new TestOwner();
			label.SetAnimationValue(VisualElement.OpacityProperty, 0.1, owner);

			label.SetBinding(VisualElement.OpacityProperty, new Binding(nameof(ViewModel.Value), BindingMode.TwoWay));

			Assert.Equal(AnimationHoldLossReason.Excluded, owner.LostReason);
			Assert.False(label.HasAnimationValue(VisualElement.OpacityProperty));
			Assert.Equal(0.5, label.Opacity);
			Assert.Equal(0.5, vm.Value);
		}

		[Fact]
		public void DirectDynamicResourceSurvivesAnimation()
		{
			var label = new Label();
			label.Resources = new ResourceDictionary { ["Accent"] = Colors.Red };
			label.SetDynamicResource(Label.TextColorProperty, "Accent");
			var owner = new TestOwner();

			label.SetAnimationValue(Label.TextColorProperty, Colors.Blue, owner);
			label.ClearAnimationValue(Label.TextColorProperty, owner);
			label.Resources["Accent"] = Colors.Green;

			Assert.Equal(Colors.Green, label.TextColor);
		}

		[Fact]
		public void DynamicResourceChangeDuringHoldShowsOnRelease()
		{
			var label = new Label();
			label.Resources = new ResourceDictionary { ["Accent"] = Colors.Red };
			label.SetDynamicResource(Label.TextColorProperty, "Accent");
			var owner = new TestOwner();
			label.SetAnimationValue(Label.TextColorProperty, Colors.Blue, owner);

			label.Resources["Accent"] = Colors.Green;
			Assert.Equal(Colors.Blue, label.TextColor);

			label.ClearAnimationValue(Label.TextColorProperty, owner);
			Assert.Equal(Colors.Green, label.TextColor);
		}

		[Fact]
		public void ManualWriteDuringHoldDetachesDynamicResourceAsItWouldWithoutAnimation()
		{
			var label = new Label();
			label.Resources = new ResourceDictionary { ["Accent"] = Colors.Red };
			label.SetDynamicResource(Label.TextColorProperty, "Accent");
			var owner = new TestOwner();
			label.SetAnimationValue(Label.TextColorProperty, Colors.Blue, owner);

			label.TextColor = Colors.Yellow;
			label.ClearAnimationValue(Label.TextColorProperty, owner);
			label.Resources["Accent"] = Colors.Green;

			Assert.Equal(Colors.Yellow, label.TextColor);
		}

		[Fact]
		public void StyleValuesBeneathHoldWinAgainAfterRelease()
		{
			var style = new Style(typeof(Label)) { Setters = { new Setter { Property = VisualElement.OpacityProperty, Value = 0.6 } } };
			var label = new Label { Style = style };
			var owner = new TestOwner();
			label.SetAnimationValue(VisualElement.OpacityProperty, 0.1, owner);

			label.ClearAnimationValue(VisualElement.OpacityProperty, owner);

			Assert.Equal(0.6, label.Opacity);
		}

		[Fact]
		public void ProjectedSliderStyleRemainsEligibleForAnimation()
		{
			var slider = new Slider { StepSize = 3, Maximum = 10 };
			slider.Style = new Style(typeof(Slider))
			{
				Setters = { new Setter { Property = Slider.ValueProperty, Value = 4d } }
			};
			var owner = new TestOwner();

			Assert.Equal(3d, slider.Value);
			Assert.Equal(AnimationWriteResult.Written, slider.SetAnimationValue(Slider.ValueProperty, 6d, owner));
			Assert.Equal(6d, slider.Value);

			slider.ClearAnimationValue(Slider.ValueProperty, owner);
			Assert.Equal(3d, slider.Value);

			slider.StepSize = null;
			Assert.Equal(4d, slider.Value);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void EnablingSteppingAfterSliderStyleRemainsEligibleForAnimation(bool clearStep)
		{
			var slider = new Slider { Style = SliderValueStyle(0.4) };
			slider.StepSize = 0.3;
			Assert.Equal(0.3, slider.Value);
			if (clearStep)
			{
				slider.StepSize = null;
				Assert.Equal(0.4, slider.Value);
			}

			var player = Storyboard.Create()
				.WithDuration(Ms(100))
				.WithFillMode(AnimationFillMode.None)
				.AddTrack<double>(Slider.ValueProperty, track => track.At(0, 0.6).At(1, 0.6))
				.Build()
				.Begin(slider);

			Advance(50);
			Assert.Equal(0.6, slider.Value);
			Assert.Equal(clearStep ? 0.4 : 0.3, (double)slider.GetAnimationBaseValue(Slider.ValueProperty));

			Advance(60);
			Assert.Equal(AnimationResult.Completed, player.Completion.Result);
			Assert.Equal(clearStep ? 0.4 : 0.3, slider.Value);
		}

		[Fact]
		public void GridChangeDoesNotMakeActualSliderInputAnimatable()
		{
			var slider = new Slider { Style = SliderValueStyle(0.4), StepSize = 0.3 };
			slider.SetValueFromRenderer(Slider.ValueProperty, 0.9);
			slider.StepSize = 0.25;

			Assert.Equal(1d, slider.Value);
			Assert.Equal(AnimationWriteResult.Excluded,
				slider.SetAnimationValue(Slider.ValueProperty, 0.5, new TestOwner()));
			Assert.Equal(1d, slider.Value);
		}

		[Fact]
		public void SliderGridChangeDoesNotEndAnimationClaimBeforeFirstFrame()
		{
			var slider = new Slider { Style = SliderValueStyle(0.4) };
			var owner = new TestOwner();
			Assert.True(slider.ClaimAnimation(Slider.ValueProperty, owner));

			slider.StepSize = 0.3;

			Assert.Equal(0.3, slider.Value);
			Assert.Same(owner, slider.GetAnimationOwner(Slider.ValueProperty));
			Assert.Equal(AnimationWriteResult.Written, slider.SetAnimationValue(Slider.ValueProperty, 0.6, owner));
			slider.ClearAnimationValue(Slider.ValueProperty, owner);
		}

		[Fact]
		public void ProjectedSliderHandlerValueStillHonorsTwoWayBindingExclusion()
		{
			var vm = new ViewModel { Value = 0.4 };
			var slider = new Slider { BindingContext = vm };
			slider.SetBinding(Slider.ValueProperty, new Binding(nameof(ViewModel.Value), BindingMode.TwoWay));

			slider.StepSize = 0.3;

			Assert.Equal(0.3, slider.Value);
			Assert.Equal(0.3, vm.Value);
			Assert.Equal(AnimationWriteResult.Excluded,
				slider.SetAnimationValue(Slider.ValueProperty, 0.6, new TestOwner()));
		}

		[Fact]
		public void SliderStyleReplacementUnderAnimationHoldRetainsNewRequest()
		{
			var slider = new Slider { StepSize = 3, Maximum = 10, Style = SliderValueStyle(4) };
			var owner = new TestOwner();

			Assert.Equal(3d, slider.Value);
			Assert.Equal(AnimationWriteResult.Written, slider.SetAnimationValue(Slider.ValueProperty, 9d, owner));
			slider.Style = SliderValueStyle(5);
			Assert.Equal(9d, slider.Value);

			slider.ClearAnimationValue(Slider.ValueProperty, owner);
			Assert.Equal(6d, slider.Value);
			slider.StepSize = null;
			Assert.Equal(5d, slider.Value);
		}

		[Fact]
		public void SliderStyleQueuedDuringFirstAnimationFrameRetainsRawRequest()
		{
			var slider = new Slider(0, 10, 8) { StepSize = 3 };
			var owner = new TestOwner();
			slider.PropertyChanging += (_, e) =>
			{
				if (e.PropertyName == nameof(Slider.Value) && slider.Style is null)
					slider.Style = SliderValueStyle(4);
			};

			Assert.Equal(AnimationWriteResult.Written, slider.SetAnimationValue(Slider.ValueProperty, 6d, owner));
			slider.ClearValue(Slider.ValueProperty);
			Assert.Equal(6d, slider.Value);

			slider.ClearAnimationValue(Slider.ValueProperty, owner);
			Assert.Equal(3d, slider.Value);
			slider.StepSize = null;
			Assert.Equal(4d, slider.Value);
		}

		[Theory]
		[InlineData(6, 8, false)]
		[InlineData(5, 4, false)]
		[InlineData(6, 0, true)]
		public void SliderFirstFrameReprojectsAnimationInsteadOfQueuedBaseRequest(double request, double expected, bool cancelFrame)
		{
			var slider = new Slider { StepSize = 3, Maximum = 10, Style = SliderValueStyle(4) };
			var owner = new TestOwner();
			bool changedGrid = false;
			slider.PropertyChanging += (_, e) =>
			{
				if (changedGrid || e.PropertyName != nameof(Slider.Value))
					return;

				changedGrid = true;
				slider.Value = 1;
				slider.StepSize = 4;
				if (cancelFrame)
					slider.ClearAnimationValue(Slider.ValueProperty, owner);
			};

			var result = slider.SetAnimationValue(Slider.ValueProperty, request, owner);
			Assert.Equal(cancelFrame ? AnimationWriteResult.Lost : AnimationWriteResult.Written, result);
			Assert.Equal(expected, slider.Value);
			Assert.Same(cancelFrame ? null : owner, slider.GetAnimationOwner(Slider.ValueProperty));
			slider.ClearAnimationValue(Slider.ValueProperty, owner);
			slider.StepSize = null;
			Assert.Equal(1d, slider.Value);
		}

		[Theory]
		[InlineData(0.375, 0.375)]
		[InlineData(null, 0.4375)]
		public void SliderCanceledFirstFrameReprojectsUnderlyingStyleRequest(double? initialStep, double initialValue)
		{
			var slider = new Slider();
			if (initialStep.HasValue)
				slider.StepSize = initialStep;
			slider.Style = SliderValueStyle(0.4375);
			var owner = new TestOwner();
			bool changedGrid = false;
			slider.PropertyChanging += (_, e) =>
			{
				if (changedGrid || e.PropertyName != nameof(Slider.Value))
					return;

				changedGrid = true;
				slider.StepSize = 0.5;
				slider.ClearAnimationValue(Slider.ValueProperty, owner);
			};

			Assert.Equal(initialValue, slider.Value);
			Assert.Equal(AnimationWriteResult.Lost, slider.SetAnimationValue(Slider.ValueProperty, 0.75, owner));
			Assert.Equal(0.5, slider.Value);

			slider.StepSize = null;
			Assert.Equal(0.4375, slider.Value);
		}

		[Fact]
		public void SliderGridReprojectionDoesNotReplaceAnimationHold()
		{
			var slider = new Slider { StepSize = 3, Maximum = 10, Style = SliderValueStyle(4) };
			var player = Storyboard.Create()
				.WithDuration(Ms(100))
				.WithFillMode(AnimationFillMode.None)
				.AddTrack<double>(Slider.ValueProperty, track => track.At(0, 6d).At(1, 6d))
				.Build()
				.Begin(slider);

			Advance(50);
			Assert.Equal(6d, slider.Value);
			slider.StepSize = 4;

			Assert.Equal(8d, slider.Value);
			Assert.False(player.Completion.IsCompleted);

			slider.StepSize = null;
			Assert.Equal(6d, slider.Value);
			slider.StepSize = 4;
			Assert.Equal(8d, slider.Value);

			Advance(60);

			Assert.Equal(AnimationResult.Completed, player.Completion.Result);
			Assert.Equal(4d, slider.Value);
			slider.StepSize = null;
			Assert.Equal(4d, slider.Value);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void SliderGridChangeReprojectsRetainedFrameBeforeReplacementWrites(bool changeGridBeforeHandoff)
		{
			var slider = new Slider { StepSize = 3, Maximum = 10, Style = SliderValueStyle(4) };
			StoryboardPlayer replacement = null;
			var values = new List<double>();
			slider.ValueChanged += (_, args) =>
			{
				values.Add(args.NewValue);
				if (changeGridBeforeHandoff && values.Count == 1)
				{
					slider.StepSize = 4;
					replacement = HoldValue(9d).Begin(slider);
					replacement.Pause();
				}
			};

			var first = HoldValue(6d).Begin(slider);
			Advance(50);
			if (!changeGridBeforeHandoff)
			{
				Assert.Equal(6d, slider.Value);
				replacement = HoldValue(9d).Begin(slider);
				replacement.Pause();
				Assert.Equal(6d, slider.Value);
				slider.StepSize = 4;
			}

			Assert.NotNull(replacement);
			Assert.Equal(AnimationResult.Replaced, first.Completion.Result);
			Assert.Equal(PlaybackState.Paused, replacement.State);
			Assert.Equal(new[] { 6d, 8d }, values);
			Assert.Equal(8d, slider.Value);

			replacement.Resume();
			Advance(20);
			slider.StepSize = 3;
			Assert.Equal(9d, slider.Value);

			replacement.Stop();
			Assert.Equal(3d, slider.Value);

			static Storyboard HoldValue(double value) => Storyboard.Create()
				.WithDuration(Ms(100))
				.WithFillMode(AnimationFillMode.None)
				.AddTrack<double>(Slider.ValueProperty, track => track.At(0, value).At(1, value))
				.Build();
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void SliderGridReprojectionSurvivesHandoffDuringReplay(bool changeGridBeforeFirstFrame)
		{
			var slider = new Slider { StepSize = 3, Maximum = 10, Style = SliderValueStyle(4) };
			var owner = new TestOwner();
			var replacement = new TestOwner();
			slider.ValueChanged += (_, args) =>
			{
				if (!changeGridBeforeFirstFrame && args.NewValue == 6)
					slider.StepSize = 4;
			};
			slider.PropertyChanging += (_, args) =>
			{
				if (args.PropertyName != nameof(Slider.Value))
					return;
				if (slider.Value == 6)
					Assert.True(slider.ClaimAnimation(Slider.ValueProperty, replacement));
				else if (changeGridBeforeFirstFrame)
					slider.StepSize = 4;
			};

			Assert.Equal(AnimationWriteResult.Lost, slider.SetAnimationValue(Slider.ValueProperty, 6d, owner));
			Assert.Same(replacement, slider.GetAnimationOwner(Slider.ValueProperty));
			Assert.Equal(8d, slider.Value);
		}

		[Fact]
		public void SliderClaimDuringPropertyChangingRetainsTheStoredFrameRequest()
		{
			var slider = new Slider { StepSize = 3, Maximum = 10, Style = SliderValueStyle(4) };
			var first = new TestOwner();
			var replacement = new TestOwner();
			Assert.Equal(AnimationWriteResult.Written, slider.SetAnimationValue(Slider.ValueProperty, 6d, first));

			void ClaimDuringChange(object sender, PropertyChangingEventArgs args)
			{
				if (args.PropertyName == nameof(Slider.Value))
					Assert.True(slider.ClaimAnimation(Slider.ValueProperty, replacement));
			}

			slider.PropertyChanging += ClaimDuringChange;
			Assert.Equal(AnimationWriteResult.Lost, slider.SetAnimationValue(Slider.ValueProperty, 9d, first));
			slider.PropertyChanging -= ClaimDuringChange;

			Assert.Equal(6d, slider.Value);
			slider.StepSize = 4;
			Assert.Equal(8d, slider.Value);
			slider.StepSize = 3;
			Assert.Equal(6d, slider.Value);
			slider.ClearAnimationValue(Slider.ValueProperty, replacement);
			Assert.Equal(3d, slider.Value);
		}

		[Fact]
		public void SliderGridReprojectionFromValueChangedIsQueuedBehindTheFrame()
		{
			var slider = new Slider { StepSize = 3, Maximum = 10, Style = SliderValueStyle(4) };
			var owner = new TestOwner();
			var changedGrid = false;
			slider.ValueChanged += (_, e) =>
			{
				if (!changedGrid && e.NewValue == 6)
				{
					changedGrid = true;
					slider.StepSize = 4;
				}
			};

			Assert.Equal(AnimationWriteResult.Written, slider.SetAnimationValue(Slider.ValueProperty, 6d, owner));

			Assert.True(changedGrid);
			Assert.Equal(8d, slider.Value);
			Assert.Null(owner.LostReason);
			slider.ClearAnimationValue(Slider.ValueProperty, owner);
			Assert.Equal(4d, slider.Value);
		}

		[Theory]
		[InlineData(5, 5)]
		[InlineData(6, 6)]
		public void SliderAnimationReleaseProjectsTheStyleRequestOnTheGridChangedByPropertyChanging(double step, double expected)
		{
			var slider = new Slider { StepSize = 3, Maximum = 10, Style = SliderValueStyle(4) };
			var owner = new TestOwner();
			Assert.Equal(AnimationWriteResult.Written, slider.SetAnimationValue(Slider.ValueProperty, 6d, owner));

			var reportedValues = new List<double>();
			slider.ValueChanged += (_, e) => reportedValues.Add(e.NewValue);
			slider.PropertyChanging += (_, e) =>
			{
				if (e.PropertyName == nameof(Slider.Value) && slider.StepSize == 3)
				{
					Assert.Equal(6d, slider.Value);
					slider.StepSize = step;
				}
			};

			slider.ClearAnimationValue(Slider.ValueProperty, owner);

			Assert.Equal(expected, slider.Value);
			if (expected == 6d)
				Assert.Empty(reportedValues);
			else
				Assert.Equal(new[] { expected }, reportedValues);
			Assert.False(slider.HasAnimationValue(Slider.ValueProperty));
			slider.StepSize = 2;
			Assert.Equal(4d, slider.Value);
		}

		[Fact]
		public void SliderQueuedAnimationProjectionUsesTheLatestGrid()
		{
			var slider = new Slider { StepSize = 3, Maximum = 10, Style = SliderValueStyle(4) };
			var owner = new TestOwner();
			var reportedValues = new List<double>();
			slider.ValueChanged += (_, e) =>
			{
				reportedValues.Add(e.NewValue);
				if (reportedValues.Count == 1)
				{
					slider.StepSize = 4;
					slider.Maximum = 7;
				}
			};

			Assert.Equal(AnimationWriteResult.Written, slider.SetAnimationValue(Slider.ValueProperty, 6d, owner));

			Assert.Equal(new[] { 6d, 7d }, reportedValues);
			Assert.Equal(7d, slider.Value);
			Assert.Same(owner, slider.GetAnimationOwner(Slider.ValueProperty));
			slider.ClearAnimationValue(Slider.ValueProperty, owner);
			Assert.Equal(new[] { 6d, 7d, 4d }, reportedValues);
			Assert.Equal(4d, slider.Value);
		}

		[Theory]
		[InlineData(true, false)]
		[InlineData(true, true)]
		[InlineData(false, true)]
		public void SliderProjectionDoesNotPublishAValueSupersededDuringPropertyChanging(bool stepChangesBeforeFirstFrame, bool maximumChangesDuringReplay)
		{
			var slider = new Slider { StepSize = 3, Maximum = 10, Style = SliderValueStyle(4) };
			var owner = new TestOwner();
			var reportedValues = new List<double>();
			slider.ValueChanged += (_, e) =>
			{
				reportedValues.Add(e.NewValue);
				if (!stepChangesBeforeFirstFrame && reportedValues.Count == 1)
					slider.StepSize = 4;
			};
			slider.PropertyChanging += (_, e) =>
			{
				if (e.PropertyName != nameof(Slider.Value) || slider.Maximum == 7)
					return;

				if (stepChangesBeforeFirstFrame && reportedValues.Count == 0)
				{
					slider.StepSize = 4;
					if (!maximumChangesDuringReplay)
						slider.Maximum = 7;
				}
				else if (maximumChangesDuringReplay && slider.StepSize == 4)
					slider.Maximum = 7;
			};

			Assert.Equal(AnimationWriteResult.Written, slider.SetAnimationValue(Slider.ValueProperty, 6d, owner));

			Assert.Equal(new[] { 6d, 7d }, reportedValues);
			Assert.Equal(7d, slider.Value);
			Assert.Same(owner, slider.GetAnimationOwner(Slider.ValueProperty));
			slider.ClearAnimationValue(Slider.ValueProperty, owner);
			Assert.Equal(new[] { 6d, 7d, 4d }, reportedValues);
		}

		[Fact]
		public void SliderGridReprojectionIsDiscardedIfTheHoldEndsBeforeReplay()
		{
			var slider = new Slider { StepSize = 3, Maximum = 10, Style = SliderValueStyle(4) };
			var owner = new TestOwner();
			slider.ValueChanged += (_, e) =>
			{
				if (e.NewValue == 6)
				{
					slider.StepSize = 4;
					slider.ClearAnimationValue(Slider.ValueProperty, owner);
				}
			};

			Assert.Equal(AnimationWriteResult.Lost, slider.SetAnimationValue(Slider.ValueProperty, 6d, owner));

			Assert.Equal(4d, slider.Value);
			Assert.False(slider.HasAnimationValue(Slider.ValueProperty));
			Assert.Null(slider.GetAnimationOwner(Slider.ValueProperty));
		}

		[Fact]
		public void SliderGridReprojectionDoesNotRestoreAHoldReleasedDuringReplay()
		{
			var slider = new Slider { StepSize = 3, Maximum = 10, Style = SliderValueStyle(4) };
			var owner = new TestOwner();
			slider.ValueChanged += (_, e) =>
			{
				if (e.NewValue == 6)
					slider.StepSize = 4;
			};
			slider.PropertyChanging += (_, e) =>
			{
				if (e.PropertyName == nameof(Slider.Value) && slider.StepSize == 4 && slider.HasAnimationValue(Slider.ValueProperty))
					slider.ClearAnimationValue(Slider.ValueProperty, owner);
			};

			Assert.Equal(AnimationWriteResult.Lost, slider.SetAnimationValue(Slider.ValueProperty, 6d, owner));
			Assert.Equal(4d, slider.Value);
			Assert.False(slider.HasAnimationValue(Slider.ValueProperty));
		}

		static Style SliderValueStyle(double value) => new(typeof(Slider))
		{
			Setters = { new Setter { Property = Slider.ValueProperty, Value = value } }
		};

		[Fact]
		public void CommitKeepsValueWithoutNotificationAndBindingStaysLive()
		{
			var vm = new ViewModel { Value = 0.5 };
			var label = new Label { BindingContext = vm };
			label.SetBinding(VisualElement.OpacityProperty, new Binding(nameof(ViewModel.Value)));
			var owner = new TestOwner();
			label.SetAnimationValue(VisualElement.OpacityProperty, 0.2, owner);
			var counter = new ChangeCounter(label, nameof(Label.Opacity));

			label.CommitAnimationValue(VisualElement.OpacityProperty, 0.2, owner);

			Assert.Equal(0.2, label.Opacity);
			Assert.False(label.HasAnimationValue(VisualElement.OpacityProperty));
			Assert.Equal(0, counter.Changed);
			Assert.Equal(0.5, vm.Value);

			vm.Value = 0.9;
			Assert.Equal(0.9, label.Opacity);
		}

		[Fact]
		public void CommitReplacesProjectedSliderStyleRequest()
		{
			var slider = new Slider { StepSize = 3, Maximum = 10, Style = SliderValueStyle(4) };
			var owner = new TestOwner();

			Assert.Equal(3d, slider.Value);
			Assert.Equal(AnimationWriteResult.Written, slider.SetAnimationValue(Slider.ValueProperty, 9d, owner));
			slider.CommitAnimationValue(Slider.ValueProperty, 9d, owner);

			Assert.False(slider.HasAnimationValue(Slider.ValueProperty));
			Assert.Equal(9d, slider.Value);
			slider.StepSize = null;
			Assert.Equal(9d, slider.Value);
		}

		[Fact]
		public void CommitOverDefaultStaysAtDefaultRank()
		{
			var label = new Label();
			var owner = new TestOwner();
			label.SetAnimationValue(VisualElement.OpacityProperty, 0.2, owner);

			label.CommitAnimationValue(VisualElement.OpacityProperty, 0.2, owner);

			Assert.Equal(0.2, label.Opacity);
			Assert.False(label.IsSet(VisualElement.OpacityProperty));

			label.Opacity = 0.8;
			Assert.Equal(0.8, label.Opacity);
		}

		[Fact]
		public void SliderForwardFillOverDefaultRetainsRawEndpoint()
		{
			var slider = new Slider { StepSize = 3, Maximum = 10 };
			var player = Storyboard.Create()
				.WithDuration(Ms(100))
				.WithFillMode(AnimationFillMode.Forward)
				.AddTrack<double>(Slider.ValueProperty, track => track.At(0, 6d).At(1, 8d))
				.Build()
				.Begin(slider);

			Advance(50);
			Assert.True(slider.HasAnimationValue(Slider.ValueProperty));
			Assert.Equal(6d, slider.Value);
			Advance(60);
			Assert.Equal(AnimationResult.Completed, player.Completion.Result);
			Assert.False(slider.HasAnimationValue(Slider.ValueProperty));
			Assert.Equal(SetterSpecificity.DefaultValue, slider.GetContext(Slider.ValueProperty).Values.GetSpecificity());
			Assert.Equal(9d, slider.Value);

			slider.StepSize = null;
			Assert.Equal(8d, slider.Value);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void SliderSkipToFillOverDefaultRetainsRawEndpointAfterVisualState(bool queueCommit)
		{
			var slider = new Slider { StepSize = 3, Maximum = 10 };
			var selected = new VisualState { Name = "Selected" };
			selected.Setters.Add(new Setter { Property = Slider.ValueProperty, Value = 4d });
			VisualStateManager.SetVisualStateGroups(slider, new VisualStateGroupList
			{
				new VisualStateGroup { States = { new VisualState { Name = "Empty" }, selected } }
			});
			var player = Storyboard.Create()
				.WithDuration(Ms(100))
				.WithFillMode(AnimationFillMode.Forward)
				.AddTrack<double>(Slider.ValueProperty, track => track.At(0, 6d).At(1, 8d))
				.Build()
				.CreatePlayer(slider);

			if (queueCommit)
				slider.PropertyChanging += CommitWhileSettingValue;
			else
			{
				player.SkipToFill();
				Assert.Equal(9d, slider.Value);
			}

			Assert.True(VisualStateManager.GoToState(slider, "Selected"));
			Assert.True(player.Completion.IsCompletedSuccessfully);
			Assert.Equal(AnimationResult.Completed, player.Completion.Result);
			Assert.False(slider.HasAnimationValue(Slider.ValueProperty));
			Assert.Equal(3d, slider.Value);
			Assert.True(VisualStateManager.GoToState(slider, "Empty"));
			Assert.Equal(SetterSpecificity.DefaultValue, slider.GetContext(Slider.ValueProperty).Values.GetSpecificity());
			Assert.Equal(9d, slider.Value);

			slider.StepSize = null;
			Assert.Equal(8d, slider.Value);

			void CommitWhileSettingValue(object sender, PropertyChangingEventArgs args)
			{
				if (args.PropertyName != nameof(Slider.Value))
					return;

				slider.PropertyChanging -= CommitWhileSettingValue;
				player.SkipToFill();
			}
		}

		[Fact]
		public void AnimatedValuesCountAsSetForPresentationConsumers()
		{
			var label = new Label();

			label.SetAnimationValue(VisualElement.WidthRequestProperty, 150.0, new TestOwner());

			// IView.Width only reports a request that IsSet: an animated size request must reach layout.
			Assert.True(label.IsSet(VisualElement.WidthRequestProperty));
			Assert.Equal(150, ((IView)label).Width);
		}

		[Fact]
		public void RemovingABindingThatPromotesASourceWritingFallbackEndsTheHold()
		{
			var vm = new ViewModel { Value = 0.5 };
			var label = new Label { BindingContext = vm };
			label.SetBinding(VisualElement.OpacityProperty, new Binding(nameof(ViewModel.Value)));
			label.Style = new Style(typeof(Label))
			{
				Setters = { new Setter { Property = VisualElement.OpacityProperty, Value = new Binding(nameof(ViewModel.Value), BindingMode.OneWayToSource) } },
			};
			var owner = new TestOwner();
			label.SetAnimationValue(VisualElement.OpacityProperty, 0.1, owner);

			label.RemoveBinding(VisualElement.OpacityProperty);

			Assert.Equal(AnimationHoldLossReason.Excluded, owner.LostReason);
			Assert.NotEqual(0.1, vm.Value);
		}

		[Fact]
		public void WritesFromThePropertysOwnNotificationAreRefused()
		{
			var label = new Label();
			var owner = new TestOwner();
			AnimationWriteResult? inner = null;
			label.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(Label.Opacity) && inner is null)
					inner = label.SetAnimationValue(VisualElement.OpacityProperty, 0.3, owner);
			};

			label.Opacity = 0.5;

			Assert.Equal(AnimationWriteResult.Refused, inner);
			Assert.Equal(0.5, label.Opacity);
			Assert.False(label.HasAnimationValue(VisualElement.OpacityProperty));
		}

		[Fact]
		public void ThrowingHandlerLeavesPropertyUsable()
		{
			var label = new Label();
			var owner = new TestOwner();
			var throwOnce = true;
			label.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(Label.Opacity) && throwOnce)
				{
					throwOnce = false;
					throw new System.InvalidOperationException("handler");
				}
			};

			Assert.Throws<System.InvalidOperationException>(() => label.SetAnimationValue(VisualElement.OpacityProperty, 0.3, owner));

			label.ClearAnimationValue(VisualElement.OpacityProperty, owner);
			label.Opacity = 0.7;
			Assert.Equal(0.7, label.Opacity);
		}

		[Fact]
		public void ReadOnlyPropertiesAreExcluded()
		{
			var label = new Label();

			Assert.Equal(AnimationWriteResult.Excluded, label.SetAnimationValue(VisualElement.WidthProperty, 10.0, new TestOwner()));
		}

		class ValidatedView : View
		{
			public static readonly BindableProperty LevelProperty =
				BindableProperty.Create(nameof(Level), typeof(double), typeof(ValidatedView), 0.0, validateValue: (_, v) => (double)v <= 1.0);

			public double Level
			{
				get => (double)GetValue(LevelProperty);
				set => SetValue(LevelProperty, value);
			}
		}

		[Fact]
		public void CommitValidatesTheValueBeforeChangingAnything()
		{
			var view = new ValidatedView();
			var owner = new TestOwner();
			view.SetAnimationValue(ValidatedView.LevelProperty, 0.5, owner);

			Assert.Throws<System.ArgumentException>(() => view.CommitAnimationValue(ValidatedView.LevelProperty, 2.0, owner));

			Assert.Equal(0.5, view.Level);
			Assert.Equal(0.0, view.GetAnimationBaseValue(ValidatedView.LevelProperty));
		}

		[Fact]
		public void PropertyChangingObserversStillReadTheOldValue()
		{
			var label = new Label { Opacity = 0.9 };
			var owner = new TestOwner();
			var seen = new System.Collections.Generic.List<double>();
			label.PropertyChanging += (_, e) =>
			{
				if (e.PropertyName == nameof(Label.Opacity))
					seen.Add(label.Opacity);
			};

			label.SetAnimationValue(VisualElement.OpacityProperty, 0.2, owner);
			label.ClearAnimationValue(VisualElement.OpacityProperty, owner);

			Assert.Equal(new[] { 0.9, 0.2 }, seen);
		}

		[Fact]
		public void WritesQueuedWhileDrainingAreApplied()
		{
			var label = new Label();
			var owner = new TestOwner();
			label.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName != nameof(Label.Opacity))
					return;

				// The animated change queues a renderer write, whose own notification queues a normalizing write.
				if (label.Opacity == 0.2)
					label.SetValueFromRenderer(VisualElement.OpacityProperty, 0.7);
				else if (label.Opacity == 0.7)
					label.Opacity = 0.75;
			};

			label.SetAnimationValue(VisualElement.OpacityProperty, 0.2, owner);

			Assert.Equal(0.75, label.Opacity);
			Assert.Equal(AnimationHoldLossReason.HandlerWrite, owner.LostReason);
		}

		[Fact]
		public void RunStoppedByPropertyChangingLeavesNoOwnerlessValue()
		{
			var label = new Label { Opacity = 0.9 };
			var owner = new TestOwner();
			var counter = new ChangeCounter(label, nameof(Label.Opacity));
			var stopped = false;
			label.PropertyChanging += (_, e) =>
			{
				if (e.PropertyName == nameof(Label.Opacity) && !stopped)
				{
					stopped = true;
					label.ClearAnimationValue(VisualElement.OpacityProperty, owner);
				}
			};

			var result = label.SetAnimationValue(VisualElement.OpacityProperty, 0.2, owner);

			Assert.Equal(AnimationWriteResult.Lost, result);
			Assert.False(label.HasAnimationValue(VisualElement.OpacityProperty));
			Assert.Null(label.GetAnimationOwner(VisualElement.OpacityProperty));
			Assert.Equal(0.9, label.Opacity);
			Assert.Equal(1, counter.Changing);
			Assert.Equal(1, counter.Changed);

			label.Opacity = 0.5;
			Assert.Equal(0.5, label.Opacity);
		}

		[Fact]
		public void TakeOverStoppedByPropertyChangingReleasesThePreviousValueAndTellsItsOwner()
		{
			var label = new Label { Opacity = 0.9 };
			var first = new TestOwner();
			var second = new TestOwner();
			label.SetAnimationValue(VisualElement.OpacityProperty, 0.4, first);
			var stopped = false;
			label.PropertyChanging += (_, e) =>
			{
				if (e.PropertyName == nameof(Label.Opacity) && !stopped)
				{
					stopped = true;
					label.ClearAnimationValue(VisualElement.OpacityProperty, second);
				}
			};

			var result = label.SetAnimationValue(VisualElement.OpacityProperty, 0.2, second);

			Assert.Equal(AnimationWriteResult.Lost, result);
			Assert.Equal(AnimationHoldLossReason.TakenOver, first.LostReason);
			Assert.False(label.HasAnimationValue(VisualElement.OpacityProperty));
			Assert.Equal(0.9, label.Opacity);
		}

		[Fact]
		public void ThrowingPropertyChangingDuringReleaseLeavesNoOwnerlessValue()
		{
			var label = new Label { Opacity = 0.9 };
			var owner = new TestOwner();
			label.SetAnimationValue(VisualElement.OpacityProperty, 0.2, owner);
			label.PropertyChanging += (_, e) =>
			{
				if (e.PropertyName == nameof(Label.Opacity))
					throw new System.InvalidOperationException("changing");
			};

			Assert.Throws<System.InvalidOperationException>(() => label.ClearAnimationValue(VisualElement.OpacityProperty, owner));

			Assert.False(label.HasAnimationValue(VisualElement.OpacityProperty));
			Assert.Null(label.GetAnimationOwner(VisualElement.OpacityProperty));
			Assert.Equal(0.9, label.Opacity);
		}

		[Fact]
		public void WritesQueuedByACallbackThatStopsTheRunAreStillApplied()
		{
			var label = new Label { Opacity = 0.9 };
			var owner = new TestOwner();
			var once = false;
			label.PropertyChanging += (_, e) =>
			{
				if (e.PropertyName == nameof(Label.Opacity) && !once)
				{
					once = true;
					label.Opacity = 0.6; // queued: the property is being set
					label.ClearAnimationValue(VisualElement.OpacityProperty, owner);
				}
			};

			label.SetAnimationValue(VisualElement.OpacityProperty, 0.2, owner);

			Assert.False(label.HasAnimationValue(VisualElement.OpacityProperty));
			Assert.Equal(0.6, label.Opacity);
		}

		[Fact]
		public void TwoWayBindingDuringABeginDelayEndsTheClaim()
		{
			var vm = new ViewModel { Value = 0.5 };
			var label = new Label { BindingContext = vm };
			var owner = new TestOwner();
			label.ClaimAnimation(VisualElement.OpacityProperty, owner);

			label.SetBinding(VisualElement.OpacityProperty, new Binding(nameof(ViewModel.Value), BindingMode.TwoWay));

			Assert.Equal(AnimationHoldLossReason.Excluded, owner.LostReason);
			Assert.Null(label.GetAnimationOwner(VisualElement.OpacityProperty));
		}

		[Fact]
		public void ARefusedWriteHasNoCoercionSideEffects()
		{
			var button = new Button { IsEnabled = false };
			var layout = new VerticalStackLayout { Children = { button } };
			var owner = new TestOwner();
			AnimationWriteResult? result = null;
			button.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(Button.IsEnabled) && result is null)
					result = button.SetAnimationValue(VisualElement.IsEnabledProperty, false, owner);
			};

			button.IsEnabled = true;
			layout.IsEnabled = false;
			layout.IsEnabled = true;

			// IsEnabled's coercion records the explicit value; a refused write must not have changed it to false.
			Assert.Equal(AnimationWriteResult.Refused, result);
			Assert.True(button.IsEnabled);
		}

		[Fact]
		public void PlainWritesAreUnchangedWithoutAHold()
		{
			var label = new Label();
			var counter = new ChangeCounter(label, nameof(Label.Opacity));

			label.Opacity = 0.4;
			label.Opacity = 0.4;
			label.ClearValue(VisualElement.OpacityProperty);

			Assert.Equal(1.0, label.Opacity);
			Assert.Equal(2, counter.Changed);
		}
	}
}
