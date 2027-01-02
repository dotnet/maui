using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;
using Xunit;

namespace Microsoft.Maui.Controls.Core.UnitTests
{

	[CollectionDefinition(nameof(StyleTests), DisableParallelization = true)]
	public class StyleTestsCollection
	{
	}

	[Collection(nameof(StyleTests))]
	public class StyleTests : BaseTestFixture
	{

		public StyleTests()
		{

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
		public void ApplyUnapplyStyle()
		{
			var style = new Style(typeof(VisualElement))
			{
				Setters = {
					new Setter { Property = Label.TextProperty, Value = "foo" },
					new Setter { Property = VisualElement.BackgroundColorProperty, Value = Colors.Pink },
				}
			};

			var label = new Label
			{
				Style = style
			};
			Assert.Equal("foo", label.Text);
			Assert.Equal(Colors.Pink, label.BackgroundColor);

			label.Style = null;
			Assert.Equal(Label.TextProperty.DefaultValue, label.Text);
			Assert.Equal(VisualElement.BackgroundColorProperty.DefaultValue, label.BackgroundColor);
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public void SharedShadowDoesNotLogChildWarning(bool useStyle, bool useDerivedShadow)
		{
			var shadow = useDerivedShadow ? new DerivedShadow() : new Shadow();
			var resources = new ResourceDictionary { { "CardShadow", shadow } };
			var style = new Style(typeof(ContentView))
			{
				Setters = { new Setter { Property = VisualElement.ShadowProperty, Value = resources["CardShadow"] } }
			};
			var first = new ContentView();
			var second = new ContentView();

			if (useStyle)
			{
				first.Style = style;
				second.Style = style;
			}
			else
			{
				first.Shadow = (Shadow)resources["CardShadow"];
				second.Shadow = (Shadow)resources["CardShadow"];
			}

			Assert.Same(shadow, first.Shadow);
			Assert.Same(shadow, second.Shadow);
			Assert.Empty(MockApplication.MockLogger.Messages);

			int firstChanges = 0, secondChanges = 0;
			first.PropertyChanged += (_, e) => firstChanges += e.PropertyName == nameof(VisualElement.Shadow) ? 1 : 0;
			second.PropertyChanged += (_, e) => secondChanges += e.PropertyName == nameof(VisualElement.Shadow) ? 1 : 0;
			shadow.Radius = 24;

			Assert.True(firstChanges > 0);
			Assert.True(secondChanges > 0);
			first.Shadow = null;
			Assert.Same(second, shadow.Parent);
			second.Shadow = null;
			Assert.Null(shadow.Parent);
		}

		[Fact]
		public void SharedShadowRetainsInheritedStyleResourcesAndBinding()
		{
			var shadow = new Shadow();
			shadow.SetBinding(Shadow.OpacityProperty, new Binding("Opacity"));
			var style = new Style(typeof(Shadow))
			{
				Setters = { new Setter { Property = Shadow.RadiusProperty, Value = new DynamicResource("ShadowRadius") } }
			};
			var first = new ContentView
			{
				BindingContext = new { Opacity = 0.3f },
				Resources = new ResourceDictionary { { typeof(Shadow).FullName, style }, { "ShadowRadius", 12f } },
				Shadow = shadow
			};
			Assert.Equal(12f, shadow.Radius);
			Assert.Equal(0.3f, shadow.Opacity);

			var second = new ContentView
			{
				BindingContext = new { Opacity = 0.6f },
				Resources = new ResourceDictionary { { typeof(Shadow).FullName, style }, { "ShadowRadius", 16f } },
				Shadow = shadow
			};
			Assert.Equal(16f, shadow.Radius);
			Assert.Equal(0.6f, shadow.Opacity);

			first.Resources["ShadowRadius"] = 20f;
			Assert.Equal(16f, shadow.Radius);
			second.Resources["ShadowRadius"] = 24f;
			Assert.Equal(24f, shadow.Radius);
			Assert.Empty(MockApplication.MockLogger.Messages);
		}

		[Fact]
		public void ReparentingContentStillLogsChildWarning()
		{
			var child = new Label();
			var first = new ContentView { Content = child };
			var second = new ContentView { Content = child };

			Assert.Single(MockApplication.MockLogger.Messages);
			Assert.Contains("already a child", MockApplication.MockLogger.Messages[0], StringComparison.Ordinal);
			Assert.Same(second, child.Parent);
			GC.KeepAlive(first);
		}

		[Theory]
		[InlineData(0)]
		[InlineData(1)]
		[InlineData(2)]
		public void ReparentingOwnedShadowStillLogsChildWarning(int attachmentOrder)
		{
			var shadow = new DerivedShadow();
			var first = new ContentView();
			if (attachmentOrder == 1)
				first.Shadow = shadow;
			first.AddLogicalChild(shadow);
			if (attachmentOrder == 2)
				first.Shadow = shadow;

			var second = new ContentView { Shadow = shadow };

			Assert.Contains(shadow, first.LogicalChildrenInternal);
			Assert.Same(second, shadow.Parent);
			Assert.Single(MockApplication.MockLogger.Messages);
			Assert.Contains("already a child", MockApplication.MockLogger.Messages[0], StringComparison.Ordinal);
		}

		[Fact]
		public void ReparentingSharedShadowAsLogicalChildDoesNotLogChildWarning()
		{
			var shadow = new Shadow();
			var first = new ContentView { Shadow = shadow };
			var second = new ContentView();
			second.AddLogicalChild(shadow);

			Assert.Same(second, shadow.Parent);
			Assert.Same(shadow, first.Shadow);
			Assert.Empty(MockApplication.MockLogger.Messages);
		}

		[Fact]
		public void ReassigningSameParentKeepsShadowShareable()
		{
			var shadow = new Shadow();
			var first = new ContentView { Shadow = shadow };
			shadow.Parent = first;
			var second = new ContentView { Shadow = shadow };

			Assert.Same(second, shadow.Parent);
			Assert.Empty(MockApplication.MockLogger.Messages);
		}

		[Fact]
		public void ReparentingShadowUsedAsGestureStillLogsChildWarning()
		{
			var shadow = new GestureShadow();
			var first = new ContentView { Shadow = shadow };
			first.GestureRecognizers.Add(shadow);
			var second = new ContentView { Shadow = shadow };

			Assert.Contains(shadow, first.GestureRecognizers);
			Assert.Same(second, shadow.Parent);
			Assert.Single(MockApplication.MockLogger.Messages);
			Assert.Contains("already a child", MockApplication.MockLogger.Messages[0], StringComparison.Ordinal);
		}

		[Fact]
		public void ReparentingGestureStillLogsChildWarning()
		{
			var gesture = new TapGestureRecognizer();
			var first = new ContentView();
			var second = new ContentView();
			first.GestureRecognizers.Add(gesture);
			second.GestureRecognizers.Add(gesture);

			Assert.Contains(gesture, first.GestureRecognizers);
			Assert.DoesNotContain(gesture, first.LogicalChildrenInternal);
			Assert.Same(second, gesture.Parent);
			Assert.Single(MockApplication.MockLogger.Messages);
			Assert.Contains("already a child", MockApplication.MockLogger.Messages[0], StringComparison.Ordinal);
		}

		class DerivedShadow : Shadow
		{
		}

		class GestureShadow : Shadow, IGestureRecognizer
		{
		}

		[Fact]
		public void BindingAndDynamicResourcesInStyle()
		{
			var style = new Style(typeof(VisualElement))
			{
				Setters = {
					new Setter { Property = VisualElement.IsEnabledProperty, Value = false }
				}
			};
			style.Setters.AddBinding(Label.TextProperty, new Binding("foo"));
			style.Setters.AddDynamicResource(VisualElement.BackgroundColorProperty, "qux");

			var label = new Label
			{
				Style = style
			};

			label.BindingContext = new { foo = "FOO" };
			Assert.Equal("FOO", label.Text);

			label.Resources = new ResourceDictionary {
				{"qux", Colors.Pink}
			};
			Assert.Equal(Colors.Pink, label.BackgroundColor);

			label.Style = null;
			Assert.Equal(Label.TextProperty.DefaultValue, label.Text);
			Assert.Equal(VisualElement.BackgroundColorProperty.DefaultValue, label.BackgroundColor);
		}

		[Fact]
		public void StyleCanBeAppliedMultipleTimes()
		{
			var style = new Style(typeof(VisualElement))
			{
				Setters = {
					new Setter{ Property = VisualElement.IsEnabledProperty, Value = false }
				}
			};
			style.Setters.AddBinding(Label.TextProperty, new Binding("foo"));
			style.Setters.AddDynamicResource(VisualElement.BackgroundColorProperty, "qux");

			var label0 = new Label
			{
				Style = style
			};
			var label1 = new Label
			{
				Style = style
			};

			label0.BindingContext = label1.BindingContext = new { foo = "FOO" };
			label0.Resources = label1.Resources = new ResourceDictionary {
				{"qux", Colors.Pink}
			};

			Assert.Equal("FOO", label0.Text);
			Assert.Equal("FOO", label1.Text);

			Assert.Equal(Colors.Pink, label0.BackgroundColor);
			Assert.Equal(Colors.Pink, label1.BackgroundColor);

			label0.Style = label1.Style = null;

			Assert.Equal(Label.TextProperty.DefaultValue, label0.Text);
			Assert.Equal(Label.TextProperty.DefaultValue, label1.Text);
			Assert.Equal(VisualElement.BackgroundColorProperty.DefaultValue, label0.BackgroundColor);
			Assert.Equal(VisualElement.BackgroundColorProperty.DefaultValue, label1.BackgroundColor);
		}

		[Fact]
		public void BaseStyleIsAppliedUnapplied()
		{
			var baseStyle = new Style(typeof(VisualElement))
			{
				Setters = {
					new Setter { Property = Label.TextProperty, Value = "baseStyle" },
				}
			};
			var style = new Style(typeof(Label))
			{
				BasedOn = baseStyle,
			};

			var label = new Label
			{
				Style = style
			};
			Assert.Equal("baseStyle", label.Text);

			label.Style = null;
			Assert.Equal(Label.TextProperty.DefaultValue, label.Text);
		}

		[Fact]
		public void StyleOverrideBaseStyle()
		{
			var baseStyle = new Style(typeof(VisualElement))
			{
				Setters = {
					new Setter{Property= Label.TextProperty,Value= "baseStyle" },
				}
			};
			var style = new Style(typeof(VisualElement))
			{
				BasedOn = baseStyle,
				Setters = {
					new Setter{Property= Label.TextProperty,Value= "style" },
				}
			};

			var label = new Label
			{
				Style = style
			};
			Assert.Equal("style", label.Text);

			label.Style = null;
			Assert.Equal(Label.TextProperty.DefaultValue, label.Text);
		}

		[Fact]
		public void AddImplicitStyleToResourceDictionary()
		{
			var rd = new ResourceDictionary {
				new Style (typeof(Label)) { Setters = {
						new Setter { Property = Label.TextColorProperty, Value = Colors.Pink },
					}
				},
				{ "foo", "FOO" },
				{"labelStyle", new Style (typeof(Label)) { Setters = {
							new Setter { Property = Label.TextColorProperty, Value = Colors.Purple }
						}
					}
				}
			};

			Assert.Equal(3, rd.Count);
			Assert.Contains("Microsoft.Maui.Controls.Label", rd.Keys);
		}

		[Fact]
		public void ImplicitStylesAreAppliedOnSettingRD()
		{
			var rd = new ResourceDictionary {
				new Style (typeof(Label)) { Setters = {
						new Setter { Property = Label.TextColorProperty, Value = Colors.Pink },
					}
				},
				{ "foo", "FOO" },
				{"labelStyle", new Style (typeof(Label)) { Setters = {
							new Setter { Property = Label.TextColorProperty, Value = Colors.Purple }
						}
					}
				}
			};

			var label = new Label();
			var layout = new StackLayout { Children = { label } };

			Assert.Equal(label.TextColor, Label.TextColorProperty.DefaultValue);
			layout.Resources = rd;
			Assert.Equal(label.TextColor, Colors.Pink);
		}

		[Fact]
		public void ImplicitStylesAreAppliedOnSettingParrent()
		{
			var rd = new ResourceDictionary {
				new Style (typeof(Label)) { Setters = {
						new Setter { Property = Label.TextColorProperty, Value = Colors.Pink },
					}
				},
				{ "foo", "FOO" },
				{"labelStyle", new Style (typeof(Label)) { Setters = {
							new Setter { Property = Label.TextColorProperty, Value = Colors.Purple }
						}
					}
				}
			};

			var label = new Label();
			var layout = new StackLayout();
			layout.Resources = rd;

			Assert.Equal(label.TextColor, Label.TextColorProperty.DefaultValue);
			layout.Children.Add(label);
			Assert.Equal(label.TextColor, Colors.Pink);
		}

		[Fact]
		public void ImplicitStylesOverridenByStyle()
		{
			var rd = new ResourceDictionary {
				new Style (typeof(Label)) { Setters = { new Setter { Property = Label.TextColorProperty, Value = Colors.Pink }, } },
				{ "foo", "FOO" },
				{ "labelStyle", new Style (typeof(Label)) { Setters = { new Setter { Property = Label.TextColorProperty, Value = Colors.Purple } } } },
			};

			var label = new Label();

			var layout = new StackLayout { Children = { label }, Resources = rd };
			Assert.Equal(label.TextColor, Colors.Pink);

			label.SetDynamicResource(VisualElement.StyleProperty, "labelStyle");
			Assert.Equal(label.TextColor, Colors.Purple);
		}

		[Fact]
		public void UnsettingStyleReApplyImplicit()
		{
			var rd = new ResourceDictionary {
				new Style (typeof(Label)) { Setters = {
						new Setter { Property = Label.TextColorProperty, Value = Colors.Pink },
					}
				},
				{ "foo", "FOO" },
				{ "labelStyle", new Style (typeof(Label)) { Setters = {
							new Setter { Property = Label.TextColorProperty, Value = Colors.Purple }
						}
					}
				}
			};

			var label = new Label();
			label.SetDynamicResource(VisualElement.StyleProperty, "labelStyle");
			var layout = new StackLayout { Children = { label }, Resources = rd };

			Assert.Equal(label.TextColor, Colors.Purple);
			label.Style = null;
			Assert.Equal(label.TextColor, Colors.Pink);
		}

		[Fact]
		public void DynamicStyle()
		{
			var baseStyle0 = new Style(typeof(Label))
			{
				Setters = {
					new Setter {Property = Label.TextProperty, Value = "foo"},
					new Setter {Property = Label.TextColorProperty, Value = Colors.Pink}
				}
			};
			var baseStyle1 = new Style(typeof(Label))
			{
				Setters = {
					new Setter {Property = Label.TextProperty, Value = "bar"},
					new Setter {Property = Label.TextColorProperty, Value = Colors.Purple}
				}
			};
			var style = new Style(typeof(Label))
			{
				BaseResourceKey = "basestyle",
				Setters = {
					new Setter { Property = Label.BackgroundColorProperty, Value = Colors.Red },
					new Setter { Property = Label.TextColorProperty, Value = Colors.Red },
				}
			};

			var label0 = new Label
			{
				Style = style
			};

			Assert.Equal(Colors.Red, label0.BackgroundColor);
			Assert.Equal(Colors.Red, label0.TextColor);
			Assert.Equal(Label.TextProperty.DefaultValue, label0.Text);

			var layout0 = new StackLayout
			{
				Resources = new ResourceDictionary {
					{"basestyle", baseStyle0}
				},
				Children = {
					label0
				}
			};

			Assert.Equal(Colors.Red, label0.BackgroundColor);
			Assert.Equal(Colors.Red, label0.TextColor);
			Assert.Equal("foo", label0.Text);

			var label1 = new Label
			{
				Style = style
			};

			Assert.Equal(Colors.Red, label1.BackgroundColor);
			Assert.Equal(Colors.Red, label1.TextColor);
			Assert.Equal(Label.TextProperty.DefaultValue, label1.Text);

			var layout1 = new StackLayout
			{
				Children = {
					label1
				}
			};
			layout1.Resources = new ResourceDictionary {
				{"basestyle", baseStyle1}
			};

			Assert.Equal(Colors.Red, label1.BackgroundColor);
			Assert.Equal(Colors.Red, label1.TextColor);
			Assert.Equal("bar", label1.Text);
		}

		[Fact]
		public void TestTriggersAndBehaviors()
		{
			var behavior = new MockBehavior<Entry>();
			var style = new Style(typeof(Entry))
			{
				Setters = {
					new Setter {Property = Entry.TextProperty, Value = "foo"},
				},
				Triggers = {
					new Trigger (typeof (VisualElement)) {Property = Entry.IsPasswordProperty, Value=true, Setters = {
							new Setter {Property = VisualElement.ScaleProperty, Value = 2d},
						}}
				},
				Behaviors = {
					behavior,
				}
			};

			var entry = new Entry { Style = style };
			Assert.Equal("foo", entry.Text);
			Assert.Equal(1d, entry.Scale);

			entry.IsPassword = true;
			Assert.Equal(2d, entry.Scale);

			Assert.True(behavior.attached);

			entry.Style = null;

			Assert.Equal(Entry.TextProperty.DefaultValue, entry.Text);
			Assert.True(entry.IsPassword);
			Assert.Equal(1d, entry.Scale);
			Assert.True(behavior.detached);
		}

		[Fact]
		public void ApplyingStyleWithoutTriggersOrBehaviorsDoesNotCreateThem()
		{
			var style = new Style(typeof(Label))
			{
				Setters = { new Setter { Property = Label.TextProperty, Value = "foo" } }
			};
			var behaviors = typeof(Style).GetField("_behaviors", BindingFlags.Instance | BindingFlags.NonPublic);
			var triggers = typeof(Style).GetField("_triggers", BindingFlags.Instance | BindingFlags.NonPublic);

			var label = new Label { Style = style };
			label.Style = null;

			Assert.Null(behaviors.GetValue(style));
			Assert.Null(triggers.GetValue(style));
		}

		[Fact]
		public void TriggersAndBehaviorsAddedAfterStyleIsAppliedAttachToCurrentTargets()
		{
			var style = new Style(typeof(Label))
			{
				BasedOn = new Style(typeof(Label)),
			};
			var first = new Label { Style = style };
			var removed = new Label { Style = style };
			var implicitTarget = new Label();
			var view = new ContentView { Resources = new ResourceDictionary { style }, Content = implicitTarget };
			removed.Style = null;

			var behavior = new CountingBehavior();
			style.Behaviors.Add(behavior);
			style.Triggers.Add(new Trigger(typeof(Label))
			{
				Property = Label.TextProperty,
				Value = "on",
				Setters = { new Setter { Property = VisualElement.ScaleProperty, Value = 2d } }
			});

			Assert.Equal(new BindableObject[] { first, implicitTarget }, behavior.Attached);
			first.Text = removed.Text = implicitTarget.Text = "on";
			Assert.Equal(2d, first.Scale);
			Assert.Equal(1d, removed.Scale);
			Assert.Equal(2d, implicitTarget.Scale);

			first.Style = null;
			Assert.Equal(new BindableObject[] { first }, behavior.Detached);
			Assert.Equal(1d, first.Scale);

			style.Triggers.Clear();
			style.Behaviors.Remove(behavior);
			Assert.Equal(new BindableObject[] { first, implicitTarget }, behavior.Detached);
			Assert.Equal(1d, implicitTarget.Scale);
			GC.KeepAlive(view);
		}

		[Fact]
		public void BaseStyleBehaviorsFollowBasedOnChanges()
		{
			var oldBaseBehavior = new CountingBehavior();
			var newBaseBehavior = new CountingBehavior();
			var oldBase = new Style(typeof(Label)) { Behaviors = { oldBaseBehavior } };
			var newBase = new Style(typeof(Label));
			var style = new Style(typeof(Label)) { BasedOn = oldBase };
			var label = new Label { Style = style };
			Assert.Equal(new BindableObject[] { label }, oldBaseBehavior.Attached);

			style.BasedOn = newBase;
			Assert.Equal(new BindableObject[] { label }, oldBaseBehavior.Detached);

			newBase.Behaviors.Add(newBaseBehavior);
			oldBase.Behaviors.Remove(oldBaseBehavior);
			Assert.Equal(new BindableObject[] { label }, newBaseBehavior.Attached);
			Assert.Equal(new BindableObject[] { label }, oldBaseBehavior.Detached);

			label.Style = null;
			Assert.Equal(new BindableObject[] { label }, newBaseBehavior.Detached);
		}

		[Fact]
		public void TriggerAddedWhenStyleBehaviorAttachesFiresOnce()
		{
			var style = new Style(typeof(Button));
			var action = new CountClicksAction();
			style.Behaviors.Add(new CallbackBehavior
			{
				Attached = () => style.Triggers.Add(new EventTrigger
				{
					Event = nameof(Button.Clicked),
					Actions = { action }
				})
			});

			var button = new Button { Style = style };
			button.SendClicked();

			Assert.Equal(1, action.Count);
		}

		[Fact]
		public void TriggerAddedWhenStyleBehaviorDetachesOnlyFiresOnRemainingTarget()
		{
			var style = new Style(typeof(Button));
			var button = new Button();
			var action = new CountClicksAction();
			style.Behaviors.Add(new CallbackBehavior
			{
				Detaching = target =>
				{
					if (target == button)
						style.Triggers.Add(new EventTrigger
						{
							Event = nameof(Button.Clicked),
							Actions = { action }
						});
				}
			});
			button.Style = style;
			var remaining = new Button { Style = style };

			button.Style = null;
			button.SendClicked();
			Assert.Equal(0, action.Count);

			remaining.SendClicked();
			Assert.Equal(1, action.Count);
		}

		class CallbackBehavior : Behavior<Button>
		{
			public Action Attached { get; set; }
			public Action<Button> Detaching { get; set; }

			protected override void OnAttachedTo(Button bindable) => Attached?.Invoke();

			protected override void OnDetachingFrom(Button bindable) => Detaching?.Invoke(bindable);
		}

		class CountClicksAction : TriggerAction<Button>
		{
			public int Count { get; private set; }

			protected override void Invoke(Button sender) => Count++;
		}

		class CountingBehavior : Behavior<Label>
		{
			public List<BindableObject> Attached { get; } = new();
			public List<BindableObject> Detached { get; } = new();

			protected override void OnAttachedTo(BindableObject bindable)
			{
				base.OnAttachedTo(bindable);
				Attached.Add(bindable);
			}

			protected override void OnDetachingFrom(BindableObject bindable)
			{
				Detached.Add(bindable);
				base.OnDetachingFrom(bindable);
			}
		}

		[Fact]
		//Issue #2124
		public void SetValueOverridesStyle()
		{
			var style = new Style(typeof(Label))
			{
				Setters = {
					new Setter {Property = Label.TextColorProperty, Value=Colors.Black},
				}
			};

			var label = new Label { TextColor = Colors.White, Style = style };
			Assert.Equal(Colors.White, label.TextColor);
		}

		[Fact]
		public void SharedStyleTriggersHaveIndependentSpecificity()
		{
			var style = new Style(typeof(Label))
			{
				Triggers = {
					new Trigger(typeof(Label)) {
						Property = VisualElement.IsEnabledProperty,
						Value = false,
						Setters = { new Setter { Property = VisualElement.ScaleProperty, Value = 2d } },
					},
					new Trigger(typeof(Label)) {
						Property = VisualElement.IsVisibleProperty,
						Value = false,
						Setters = { new Setter { Property = VisualElement.ScaleProperty, Value = 3d } },
					},
				}
			};
			var first = new Label { IsEnabled = false, IsVisible = false };
			var second = new Label();
			Assert.Null(first._triggerSpecificity);
			Assert.Null(second._triggerSpecificity);

			first.Style = second.Style = style;
			Assert.Equal(2, first._triggerSpecificity.Count);
			Assert.Equal(2, second._triggerSpecificity.Count);
			Assert.NotSame(first._triggerSpecificity, second._triggerSpecificity);
			Assert.Equal(3d, first.Scale);
			Assert.Equal(1d, second.Scale);

			second.IsEnabled = false;
			Assert.Equal(2d, second.Scale);
			Assert.Equal(3d, first.Scale);
			first.IsVisible = true;
			Assert.Equal(2d, first.Scale);

			first.Style = null;
			Assert.Empty(first._triggerSpecificity);
			Assert.Equal(1d, first.Scale);
			Assert.Equal(2, second._triggerSpecificity.Count);
			Assert.Equal(2d, second.Scale);

			first.Style = style;
			Assert.Equal(2d, first.Scale);
			Assert.Equal(2d, second.Scale);
		}

		[Fact]
		//https://bugzilla.xamarin.com/show_bug.cgi?id=28556
		public void TriggersAppliedAfterSetters()
		{
			var style = new Style(typeof(Entry))
			{
				Setters = {
					new Setter { Property = Entry.TextColorProperty, Value = Colors.Yellow }
				},
				Triggers = {
					new Trigger (typeof(Entry)) {
						Property = VisualElement.IsEnabledProperty,
						Value = false,
						Setters = {
							new Setter { Property = Entry.TextColorProperty, Value = Colors.Red }
						},
					}
				},
			};

			var entry = new Entry { IsEnabled = false, Style = style };
			Assert.Equal(Colors.Red, entry.TextColor);
			entry.IsEnabled = true;
			Assert.Equal(Colors.Yellow, entry.TextColor);
		}

		[Fact]
		//https://bugzilla.xamarin.com/show_bug.cgi?id=31207
		public async Task StyleDontHoldStrongReferences()
		{
			var style = new Style(typeof(Label));
			var label = new Label();
			var tracker = new WeakReference(label);
			label.Style = style;
			label = null;

			await Task.Delay(10);
			GC.Collect();

			Assert.False(tracker.IsAlive);
			Assert.NotNull(style);
		}

		class MyLabel : Label
		{
		}

		class MyButton : Button
		{
		}

		[Fact]
		public void ImplicitStylesNotAppliedToDerivedTypesByDefault()
		{
			var style = new Style(typeof(Label))
			{
				Setters = {
					new Setter { Property = Label.TextProperty, Value = "Foo" }
				}
			};
			var view = new ContentView
			{
				Resources = new ResourceDictionary { style },
				Content = new MyLabel(),
			};

			Assert.Equal(Label.TextProperty.DefaultValue, ((MyLabel)view.Content).Text);
		}

		[Fact]
		public void ImplicitStylesAreAppliedToDerivedIfSpecified()
		{
			var style = new Style(typeof(Label))
			{
				Setters = {
					new Setter { Property = Label.TextProperty, Value = "Foo" }
				},
				ApplyToDerivedTypes = true
			};
			var view = new ContentView
			{
				Resources = new ResourceDictionary { style },
				Content = new MyLabel(),
			};

			Assert.Equal("Foo", ((MyLabel)view.Content).Text);
		}

		[Fact]
		public void ClassStylesAreApplied()
		{
			var classstyle = new Style(typeof(Label))
			{
				Setters = {
					new Setter { Property = Label.TextProperty, Value = "Foo" }
				},
				Class = "fooClass",
			};
			var style = new Style(typeof(Label))
			{
				Setters = {
					new Setter { Property = Label.TextColorProperty, Value = Colors.Red }
				},
			};
			var view = new ContentView
			{
				Resources = new ResourceDictionary { classstyle },
				Content = new Label
				{
					StyleClass = new[] { "fooClass" },
					Style = style
				}
			};
			Assert.Equal("Foo", ((Label)view.Content).Text);
			Assert.Equal(Colors.Red, ((Label)view.Content).TextColor);
		}

		[Fact]
		public void ImplicitStylesAppliedByDefaultIfAStyleExists()
		{
			var implicitstyle = new Style(typeof(Label))
			{
				Setters = {
					new Setter { Property = Label.TextProperty, Value = "Foo" }
				},
			};
			var style = new Style(typeof(Label))
			{
				Setters = {
					new Setter { Property = Label.TextColorProperty, Value = Colors.Red }
				},
			};
			var view = new ContentView
			{
				Resources = new ResourceDictionary { implicitstyle },
				Content = new Label
				{
					Style = style
				}
			};
			Assert.Equal("Foo", ((Label)view.Content).Text);
			Assert.Equal(Colors.Red, ((Label)view.Content).TextColor);
		}

		[Fact]
		public void ImplicitStylesAppliedIfStyleCanCascade()
		{
			var implicitstyle = new Style(typeof(Label))
			{
				Setters = {
					new Setter { Property = Label.TextProperty, Value = "Foo" }
				},
			};
			var style = new Style(typeof(Label))
			{
				Setters = {
					new Setter { Property = Label.TextColorProperty, Value = Colors.Red },
				},
				CanCascade = true
			};
			var view = new ContentView
			{
				Resources = new ResourceDictionary { implicitstyle },
				Content = new Label
				{
					Style = style
				}
			};
			Assert.Equal("Foo", ((Label)view.Content).Text);
			Assert.Equal(Colors.Red, ((Label)view.Content).TextColor);
		}

		[Fact]
		public void PageImplicitStyleWinsOverApplicationImplicitStyleWhenSetAsMainPage()
		{
			var app = new MockApplication();
			app.Resources.Add(new Style(typeof(Button))
			{
				Setters = { new Setter { Property = Button.BackgroundColorProperty, Value = Colors.Blue } }
			});
			Application.Current = app;

			var button = new Button();
			var page = new ContentPage
			{
				Resources = new ResourceDictionary
				{
					new Style(typeof(Button))
					{
						Setters = { new Setter { Property = Button.BorderColorProperty, Value = Colors.Red } }
					}
				},
				Content = button
			};
			Assert.Equal(Colors.Red, button.BorderColor);

#pragma warning disable CS0618 // Type or member is obsolete
			app.MainPage = page;
#pragma warning restore CS0618 // Type or member is obsolete

			Assert.Equal(Colors.Red, button.BorderColor);
			Assert.Null(button.BackgroundColor);
		}

		[Fact]
		//https://github.com/dotnet/maui/issues/20679
		public void ImplicitStyleWithCanCascadeAlsoAppliesOuterImplicitStyle()
		{
			var app = new MockApplication();
			app.Resources.Add(new Style(typeof(Button))
			{
				Setters = {
					new Setter { Property = Button.BackgroundColorProperty, Value = Colors.Blue },
					new Setter { Property = Button.TextColorProperty, Value = Colors.White },
				}
			});
			Application.Current = app;

			var button = new Button();
			var page = new ContentPage
			{
				Resources = new ResourceDictionary
				{
					new Style(typeof(Button))
					{
						CanCascade = true,
						Setters = {
							new Setter { Property = Button.BorderColorProperty, Value = Colors.Red },
							new Setter { Property = Button.TextColorProperty, Value = Colors.Green },
						}
					}
				},
				Content = new VerticalStackLayout { button }
			};

			Assert.Equal(Colors.Blue, button.BackgroundColor);
			Assert.Equal(Colors.Red, button.BorderColor);
			Assert.Equal(Colors.Green, button.TextColor);

#pragma warning disable CS0618 // Type or member is obsolete
			app.MainPage = page;
#pragma warning restore CS0618 // Type or member is obsolete

			Assert.Equal(Colors.Blue, button.BackgroundColor);
			Assert.Equal(Colors.Red, button.BorderColor);
			Assert.Equal(Colors.Green, button.TextColor);
		}

		[Fact]
		//https://github.com/dotnet/maui/issues/20679
		public void CascadedImplicitStylesAreUnappliedWithTheCascadingStyle()
		{
			var app = new MockApplication();
			app.Resources.Add(new Style(typeof(Button))
			{
				Setters = { new Setter { Property = Button.BackgroundColorProperty, Value = Colors.Blue } }
			});
			Application.Current = app;

			var pageStyle = new Style(typeof(Button))
			{
				CanCascade = true,
				Setters = { new Setter { Property = Button.BorderColorProperty, Value = Colors.Red } }
			};
			var viewStyle = new Style(typeof(Button))
			{
				CanCascade = true,
				Setters = { new Setter { Property = Button.TextColorProperty, Value = Colors.Green } }
			};
			var button = new Button();
			var view = new ContentView { Resources = new ResourceDictionary { viewStyle }, Content = button };
			var page = new ContentPage { Resources = new ResourceDictionary { pageStyle }, Content = view };

			Assert.Equal(Colors.Blue, button.BackgroundColor);
			Assert.Equal(Colors.Red, button.BorderColor);
			Assert.Equal(Colors.Green, button.TextColor);

			// The outer style no longer cascades: the application style is unapplied
			page.Resources[typeof(Button).FullName] = new Style(typeof(Button))
			{
				Setters = { new Setter { Property = Button.BorderColorProperty, Value = Colors.Orange } }
			};

			Assert.Null(button.BackgroundColor);
			Assert.Equal(Colors.Orange, button.BorderColor);
			Assert.Equal(Colors.Green, button.TextColor);

			// The nearest style no longer cascades: only that one applies
			view.Resources[typeof(Button).FullName] = new Style(typeof(Button));

			Assert.Null(button.BackgroundColor);
			Assert.Null(button.BorderColor);
			Assert.Null(button.TextColor);
		}

		[Fact]
		//https://github.com/dotnet/maui/issues/20679
		public void ImplicitStyleWithoutCanCascadeReplacesOuterImplicitStyle()
		{
			var app = new MockApplication();
			app.Resources.Add(new Style(typeof(Button))
			{
				Setters = { new Setter { Property = Button.BackgroundColorProperty, Value = Colors.Blue } }
			});
			Application.Current = app;

			var button = new Button();
			var view = new ContentView
			{
				Resources = new ResourceDictionary
				{
					new Style(typeof(Button))
					{
						Setters = { new Setter { Property = Button.BorderColorProperty, Value = Colors.Red } }
					}
				},
				Content = button
			};

			Assert.Null(button.BackgroundColor);
			Assert.Equal(Colors.Red, button.BorderColor);
		}

		[Fact]
		public void MultipleStylesCanShareTheSameClassName()
		{
			var buttonStyle = new Style(typeof(Button))
			{
				Setters = {
					new Setter { Property = Button.TextColorProperty, Value = Colors.Pink },
				},
				Class = "pink",
				ApplyToDerivedTypes = true,
			};
			var labelStyle = new Style(typeof(Label))
			{
				Setters = {
					new Setter { Property = Button.BackgroundColorProperty, Value = Colors.Pink },
				},
				Class = "pink",
				ApplyToDerivedTypes = false,
			};


			var button = new Button
			{
				StyleClass = new[] { "pink" },
			};
			var myButton = new MyButton
			{
				StyleClass = new[] { "pink" },
			};

			var label = new Label
			{
				StyleClass = new[] { "pink" },
			};
			var myLabel = new MyLabel
			{
				StyleClass = new[] { "pink" },
			};


			new StackLayout
			{
				Resources = new ResourceDictionary { buttonStyle, labelStyle },
				Children = {
					button,
					label,
					myLabel,
					myButton,
				}
			};

			Assert.Equal(Colors.Pink, button.TextColor);
			Assert.Null(button.BackgroundColor);

			Assert.Equal(Colors.Pink, myButton.TextColor);
			Assert.Null(myButton.BackgroundColor);

			Assert.Equal(Colors.Pink, label.BackgroundColor);
			Assert.Null(label.TextColor);

			Assert.Null(myLabel.BackgroundColor);
			Assert.Null(myLabel.TextColor);
		}

		[Fact]
		public void StyleClassAreCorrecltyMerged()
		{
			var buttonStyle = new Style(typeof(Button))
			{
				Setters = {
					new Setter { Property = Button.TextColorProperty, Value = Colors.Pink },
				},
				Class = "pink",
				ApplyToDerivedTypes = true,
			};
			var labelStyle = new Style(typeof(Label))
			{
				Setters = {
					new Setter { Property = Button.BackgroundColorProperty, Value = Colors.Pink },
				},
				Class = "pink",
				ApplyToDerivedTypes = false,
			};

			var button = new Button
			{
				StyleClass = new[] { "pink" },
			};
			var label = new Label
			{
				StyleClass = new[] { "pink" },
			};

			var cv = new ContentView
			{
				Resources = new ResourceDictionary { buttonStyle },
				Content = new StackLayout
				{
					Resources = new ResourceDictionary { labelStyle },
					Children = {
						button,
						label,
					}
				}
			};

			Assert.Equal(Colors.Pink, button.TextColor);
			Assert.Null(button.BackgroundColor);

			Assert.Equal(Colors.Pink, label.BackgroundColor);
			Assert.Null(label.TextColor);
		}

		[Fact]
		public void StyleClassAreCorrecltyMergedForAlreadyParentedPArents()
		{
			var buttonStyle = new Style(typeof(Button))
			{
				Setters = {
						new Setter { Property = Button.TextColorProperty, Value = Colors.Pink },
					},
				Class = "pink",
				ApplyToDerivedTypes = true,
			};
			var labelStyle = new Style(typeof(Label))
			{
				Setters = {
						new Setter { Property = Button.BackgroundColorProperty, Value = Colors.Pink },
					},
				Class = "pink",
				ApplyToDerivedTypes = false,
			};

			var button = new Button
			{
				StyleClass = new[] { "pink" },
			};
			var label = new Label
			{
				StyleClass = new[] { "pink" },
			};

			var cv = new ContentView
			{
				Resources = new ResourceDictionary { buttonStyle },
				Content = new StackLayout
				{
					Resources = new ResourceDictionary { labelStyle },
				}
			};

			(cv.Content as StackLayout).Children.Add(button);
			(cv.Content as StackLayout).Children.Add(label);

			Assert.Equal(Colors.Pink, button.TextColor);
			Assert.Null(button.BackgroundColor);

			Assert.Equal(Colors.Pink, label.BackgroundColor);
			Assert.Null(label.TextColor);
		}

		[Fact]
		public void MultipleStyleClassAreApplied()
		{
			var pinkStyle = new Style(typeof(Button))
			{
				Setters = {
					new Setter { Property = Button.TextColorProperty, Value = Colors.Pink },
				},
				Class = "pink",
				ApplyToDerivedTypes = true,
			};
			var bigStyle = new Style(typeof(Button))
			{
				Setters = {
					new Setter { Property = Button.FontSizeProperty, Value = 20 },
				},
				Class = "big",
				ApplyToDerivedTypes = true,
			};
			var button = new Button
			{
				StyleClass = new[] { "pink", "big" },
			};

			new ContentView
			{
				Resources = new ResourceDictionary { pinkStyle, bigStyle },
				Content = button
			};

			Assert.Equal(Colors.Pink, button.TextColor);
			Assert.Equal(20d, button.FontSize);
		}

		[Theory]
		[InlineData("")]
		[InlineData("missing")]
		public void EmptyOrUnresolvedClassDoesNotReapplyExplicitStyleTriggers(string className)
		{
			var enterAction = new CountingTriggerAction();
			var exitAction = new CountingTriggerAction();
			var label = new Label
			{
				Style = new Style(typeof(Label))
				{
					Triggers =
					{
						new Trigger(typeof(Label))
						{
							Property = VisualElement.IsEnabledProperty,
							Value = true,
							EnterActions = { enterAction },
							ExitActions = { exitAction }
						}
					}
				}
			};

			Assert.Equal(1, enterAction.InvokeCount);
			Assert.Equal(0, exitAction.InvokeCount);

			label.StyleClass = className.Length == 0 ? Array.Empty<string>() : new[] { className };

			Assert.Equal(1, enterAction.InvokeCount);
			Assert.Equal(0, exitAction.InvokeCount);

			label.IsEnabled = false;
			Assert.Equal(1, exitAction.InvokeCount);
			label.IsEnabled = true;

			Assert.Equal(2, enterAction.InvokeCount);
			Assert.Equal(1, exitAction.InvokeCount);
		}

		[Fact]
		public void ReplacingStyleClassWithSameResolvedClassDoesNotReapplyTriggers()
		{
			var enterAction = new CountingTriggerAction();
			var exitAction = new CountingTriggerAction();
			var label = new Label();
			new ContentView
			{
				Resources = new ResourceDictionary
				{
					new Style(typeof(Label))
					{
						Class = "accent",
						Triggers =
						{
							new Trigger(typeof(Label))
							{
								Property = VisualElement.IsEnabledProperty,
								Value = true,
								EnterActions = { enterAction },
								ExitActions = { exitAction }
							}
						}
					}
				},
				Content = label
			};

			label.StyleClass = new[] { "accent" };

			Assert.Equal(1, enterAction.InvokeCount);
			Assert.Equal(0, exitAction.InvokeCount);

			label.StyleClass = new[] { "accent" };

			Assert.Equal(1, enterAction.InvokeCount);
			Assert.Equal(0, exitAction.InvokeCount);

			label.IsEnabled = false;
			Assert.Equal(1, exitAction.InvokeCount);
			label.IsEnabled = true;

			Assert.Equal(2, enterAction.InvokeCount);
			Assert.Equal(1, exitAction.InvokeCount);
		}

		[Fact]
		public void ReplacingStyleClassDoesNotAllocatePerClassName()
		{
			var label = new Label();
			new ContentView
			{
				Resources = new ResourceDictionary
				{
					new Style(typeof(Label)) { Class = "accent", Setters = { new Setter { Property = Label.TextColorProperty, Value = Colors.Red } } },
					new Style(typeof(Label)) { Class = "big", Setters = { new Setter { Property = Label.FontSizeProperty, Value = 30d } } },
				},
				Content = label
			};
			var first = new[] { "accent", "big", "missing" };
			var second = new[] { "accent", "big", "missing" };
			label.StyleClass = first;
			label.StyleClass = second;

			const int iterations = 100;
			var allocated = long.MaxValue;
			for (var attempt = 0; attempt < 3; attempt++)
			{
				var before = GC.GetAllocatedBytesForCurrentThread();
				for (var i = 0; i < iterations; i++)
					label.StyleClass = (i & 1) == 0 ? first : second;
				allocated = Math.Min(allocated, GC.GetAllocatedBytesForCurrentThread() - before);
			}

			// Each assignment snapshots its class names in one small array and resolves the merged class
			// list of each resolved class; it must not create a BindableProperty, closure or resource key
			// per class name.
			Assert.True(allocated <= iterations * 256, $"Allocated {allocated} bytes for {iterations} StyleClass assignments");
			Assert.Equal(Colors.Red, label.TextColor);
			Assert.Equal(30d, label.FontSize);
		}

		[Fact]
		public void AlternatingStyleClassNamesDoesNotAccumulatePerElement()
		{
			var label = new Label();
			var first = new[] { "first" };
			var second = new[] { "second" };
			label.StyleClass = first;
			label.StyleClass = second;

			// Every replaced class must be unregistered, so later assignments cost no more than earlier ones.
			const int iterations = 100;
			long Measure()
			{
				var before = GC.GetAllocatedBytesForCurrentThread();
				for (var i = 0; i < iterations; i++)
					label.StyleClass = (i & 1) == 0 ? first : second;
				return GC.GetAllocatedBytesForCurrentThread() - before;
			}

			Measure();
			var allocated = Math.Min(Measure(), Measure());

			Assert.True(allocated <= iterations * 64, $"Allocated {allocated} bytes for {iterations} StyleClass assignments");
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ReusedStyleClassDoesNotKeepStyleFromPreviousScope(bool retainClass)
		{
			var label = new Label();
			var styledScope = new ContentView
			{
				Resources = new ResourceDictionary
				{
					new Style(typeof(Label)) { Class = "accent", Setters = { new Setter { Property = Label.TextColorProperty, Value = Colors.Red } } },
				},
				Content = label
			};

			label.StyleClass = new[] { "accent" };
			Assert.Equal(Colors.Red, label.TextColor);

			if (!retainClass)
				label.StyleClass = null;
			styledScope.Content = null;
			new ContentView { Content = label };
			label.StyleClass = new[] { "accent", "other" };

			Assert.Null(label.TextColor);
		}

		[Fact]
		public void NullStyleClassEntryIsIgnored()
		{
			var label = new Label();
			new ContentView
			{
				Resources = new ResourceDictionary
				{
					new Style(typeof(Label)) { Class = "accent", Setters = { new Setter { Property = Label.TextColorProperty, Value = Colors.Red } } },
				},
				Content = label
			};

			label.StyleClass = new List<string> { null, "accent" };

			Assert.Equal(Colors.Red, label.TextColor);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ReplacingApplicationClassResourcesBeforeCreatingWindowUpdatesLabelAndSpan(bool nestedScope)
		{
			var app = new MockApplication();
			Application.Current = app;
			app.Resources = CreateResources(Colors.Blue);
			var span = new Span { StyleClass = new[] { "accent" } };
			var label = new Label
			{
				StyleClass = new[] { "accent" },
				FormattedText = new FormattedString { Spans = { span } }
			};
			if (nestedScope)
			{
				label.Resources.Add(new Style(typeof(Button)) { Class = "accent" });
			}

			var page = new ContentPage { Content = label };
#pragma warning disable CS0618 // Exercise the legacy pre-window MainPage resource subscription.
			app.MainPage = page;
#pragma warning restore CS0618

			Assert.Empty(app.Windows);
			Assert.Equal(Colors.Blue, label.TextColor);
			Assert.Equal(Colors.Blue, span.TextColor);

			app.Resources = CreateResources(Colors.Red);

			Assert.Equal(Colors.Red, label.TextColor);
			Assert.Equal(Colors.Red, span.TextColor);

			static ResourceDictionary CreateResources(Color color) => new ResourceDictionary
			{
				new Style(typeof(Label))
				{
					Class = "accent",
					Setters = { new Setter { Property = Label.TextColorProperty, Value = color } }
				},
				new Style(typeof(Span))
				{
					Class = "accent",
					Setters = { new Setter { Property = Span.TextColorProperty, Value = color } }
				}
			};
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void AddingUnrelatedClassStyleDoesNotReapplyLabelTriggers(bool nestedScope)
		{
			var enterAction = new CountingTriggerAction();
			var exitAction = new CountingTriggerAction();
			var label = new Label();
			var parent = new ContentView
			{
				Content = label,
				Resources = new ResourceDictionary
				{
					new Style(typeof(Label))
					{
						Class = "accent",
						Triggers =
						{
							new Trigger(typeof(Label))
							{
								Property = VisualElement.IsEnabledProperty,
								Value = true,
								EnterActions = { enterAction },
								ExitActions = { exitAction }
							}
						}
					}
				}
			};
			if (nestedScope)
			{
				label.Resources.Add(new Style(typeof(Span)) { Class = "accent" });
			}

			label.StyleClass = new[] { "accent" };
			Assert.Equal(1, enterAction.InvokeCount);
			Assert.Equal(0, exitAction.InvokeCount);

			parent.Resources.Add(new Style(typeof(Button)) { Class = "accent" });

			Assert.Equal(1, enterAction.InvokeCount);
			Assert.Equal(0, exitAction.InvokeCount);
			label.IsEnabled = false;
			Assert.Equal(1, exitAction.InvokeCount);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ReplacingBaseResourceRefreshesReusedClassStyle(bool replaceDictionary)
		{
			var classStyle = new Style(typeof(Label))
			{
				Class = "accent",
				BaseResourceKey = "base"
			};
			var label = new Label { StyleClass = new[] { "accent" } };
			var parent = new ContentView
			{
				Resources = new ResourceDictionary
				{
					{ "base", new Style(typeof(Label))
						{
							Setters = { new Setter { Property = Label.TextColorProperty, Value = Colors.Blue } }
						}
					},
					classStyle
				},
				Content = label
			};

			Assert.Equal(Colors.Blue, label.TextColor);

			var newBase = new Style(typeof(Label))
			{
				Setters = { new Setter { Property = Label.TextColorProperty, Value = Colors.Red } }
			};
			if (replaceDictionary)
				parent.Resources = new ResourceDictionary { { "base", newBase }, classStyle };
			else
				parent.Resources["base"] = newBase;

			Assert.Equal(Colors.Red, label.TextColor);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ClearingClassBaseResourceDoesNotReplayUnchangedTrigger(bool replaceDictionary)
		{
			var enter = new CountingTriggerAction();
			var exit = new CountingTriggerAction();
			var trigger = new Trigger(typeof(Label))
			{
				Property = VisualElement.IsEnabledProperty,
				Value = true,
				EnterActions = { enter },
				ExitActions = { exit }
			};
			var accent = new Style(typeof(Label))
			{
				Class = "accent",
				BaseResourceKey = "base",
				Triggers = { trigger }
			};
			var baseStyle = new Style(typeof(Label))
			{
				Setters = { new Setter { Property = Label.TextColorProperty, Value = Colors.Blue } }
			};
			var label = new Label();
			var parent = new ContentView
			{
				Resources = new ResourceDictionary { { "base", baseStyle }, accent },
				Content = label
			};
			var defaultColor = label.TextColor;
			label.StyleClass = new[] { "accent" };
			Assert.Equal(Colors.Blue, label.TextColor);
			Assert.Equal(1, enter.InvokeCount);

			if (replaceDictionary)
				parent.Resources = new ResourceDictionary { { "base", null }, accent };
			else
				parent.Resources["base"] = null;

			Assert.Equal(defaultColor, label.TextColor);
			Assert.Equal(1, enter.InvokeCount);
			Assert.Equal(0, exit.InvokeCount);

			parent.Resources["base"] = baseStyle;

			Assert.Equal(Colors.Blue, label.TextColor);
			Assert.Equal(1, enter.InvokeCount);
			Assert.Equal(0, exit.InvokeCount);
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public void ReplacingBaseResourcePreservesComposedClassOrder(bool nestedBase, bool replaceDictionary)
		{
			var accent = new Style(typeof(Label))
			{
				Class = "accent",
				Setters = { new Setter { Property = Label.TextColorProperty, Value = Colors.Blue } }
			};
			var keyedStyle = nestedBase ? new Style(typeof(Label)) : accent;
			keyedStyle.BaseResourceKey = "base";
			if (nestedBase)
				accent.BasedOn = keyedStyle;

			var warningBase = new Style(typeof(Label))
			{
				Setters = { new Setter { Property = Label.FontSizeProperty, Value = 30d } }
			};
			var warning = new Style(typeof(Label))
			{
				Class = "warning",
				Setters = { new Setter { Property = Label.TextColorProperty, Value = Colors.Red } },
				BasedOn = nestedBase ? new Style(typeof(Label)) { BasedOn = warningBase } : warningBase
			};
			var explicitEnter = new CountingTriggerAction();
			var explicitExit = new CountingTriggerAction();
			var label = new Label
			{
				Style = new Style(typeof(Label))
				{
					Triggers =
					{
						new Trigger(typeof(Label))
						{
							Property = VisualElement.IsEnabledProperty,
							Value = true,
							EnterActions = { explicitEnter },
							ExitActions = { explicitExit }
						}
					}
				}
			};
			var parent = new ContentView
			{
				Content = label,
				Resources = new ResourceDictionary
				{
					{ "base", new Style(typeof(Label))
						{
							Setters = { new Setter { Property = Label.FontAttributesProperty, Value = FontAttributes.Bold } }
						}
					},
					accent,
					warning
				}
			};
			label.StyleClass = new[] { "accent", "warning" };
			Assert.Equal(Colors.Red, label.TextColor);
			Assert.Equal(FontAttributes.Bold, label.FontAttributes);
			// Class assignment already applied the explicit style. Measure only resource refresh.
			var enterCount = explicitEnter.InvokeCount;
			var exitCount = explicitExit.InvokeCount;

			var newBase = new Style(typeof(Label))
			{
				Setters =
				{
					new Setter { Property = Label.FontSizeProperty, Value = 20d },
					new Setter { Property = Label.CharacterSpacingProperty, Value = 3d }
				}
			};
			if (replaceDictionary)
				parent.Resources = new ResourceDictionary { { "base", newBase }, accent, warning };
			else
				parent.Resources["base"] = newBase;

			Assert.Equal(Colors.Red, label.TextColor);
			Assert.Equal(FontAttributes.None, label.FontAttributes);
			Assert.Equal(30d, label.FontSize);
			Assert.Equal(3d, label.CharacterSpacing);
			Assert.Equal(enterCount, explicitEnter.InvokeCount);
			Assert.Equal(exitCount, explicitExit.InvokeCount);
		}

		[Fact]
		public void NearbyStyleClassShadowsApplicationReplacementBeforeCreatingWindow()
		{
			var app = new MockApplication();
			Application.Current = app;
			app.Resources = CreateResources(Colors.Blue);

			var span = new Span { StyleClass = new[] { "accent" } };
			var label = new Label
			{
				StyleClass = new[] { "accent" },
				FormattedText = new FormattedString { Spans = { span } }
			};
			var page = new ContentPage
			{
				Content = label,
				Resources = CreateResources(Colors.Green)
			};
#pragma warning disable CS0618 // Exercise the legacy pre-window MainPage resource subscription.
			app.MainPage = page;
#pragma warning restore CS0618

			Assert.Empty(app.Windows);
			Assert.Equal(Colors.Green, label.TextColor);
			Assert.Equal(Colors.Green, span.TextColor);

			app.Resources = CreateResources(Colors.Red);

			Assert.Equal(Colors.Green, label.TextColor);
			Assert.Equal(Colors.Green, span.TextColor);

			static ResourceDictionary CreateResources(Color color) => new ResourceDictionary
			{
				new Style(typeof(Label))
				{
					Class = "accent",
					Setters = { new Setter { Property = Label.TextColorProperty, Value = color } }
				},
				new Style(typeof(Span))
				{
					Class = "accent",
					Setters = { new Setter { Property = Span.TextColorProperty, Value = color } }
				}
			};
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ReplacingExplicitStyleBaseResourceWithComposedClassesUpdatesExplicitStyle(bool useTypeName)
		{
			var label = new Label { StyleClass = new[] { "large", "bold" } };
			var parent = new ContentView
			{
				Content = label,
				Resources = new ResourceDictionary
				{
					{ "base", CreateBase(Colors.Blue) },
					new Style(typeof(Label))
					{
						Class = "large",
						Setters = { new Setter { Property = Label.FontSizeProperty, Value = 30d } }
					},
					new Style(typeof(Label))
					{
						Class = "bold",
						Setters = { new Setter { Property = Label.FontAttributesProperty, Value = FontAttributes.Bold } }
					}
				}
			};
			var style = useTypeName ? new Style(typeof(Label).AssemblyQualifiedName!) : new Style(typeof(Label));
			style.BaseResourceKey = "base";
			label.Style = style;

			Assert.Equal(Colors.Blue, label.TextColor);
			Assert.Equal(30d, label.FontSize);
			Assert.Equal(FontAttributes.Bold, label.FontAttributes);

			parent.Resources["base"] = CreateBase(Colors.Red);

			Assert.Equal(Colors.Red, label.TextColor);
			Assert.Equal(30d, label.FontSize);
			Assert.Equal(FontAttributes.Bold, label.FontAttributes);

			static Style CreateBase(Color color) => new Style(typeof(Label))
			{
				Setters = { new Setter { Property = Label.TextColorProperty, Value = color } }
			};
		}

		[Theory]
		[InlineData(ReplacementTriggerSource.Eager)]
		[InlineData(ReplacementTriggerSource.Lazy)]
		[InlineData(ReplacementTriggerSource.BaseResourceKey)]
		public void ReplacingClassBaseWithTriggerKeepsLaterClassTriggerWinning(ReplacementTriggerSource source)
		{
			var accent = new Style(typeof(Label)) { Class = "accent", BaseResourceKey = "base" };
			var warning = new Style(typeof(Label))
			{
				Class = "warning",
				Triggers = { CreateColorTrigger(Colors.Red) }
			};
			var label = new Label();
			var parent = new ContentView
			{
				Content = label,
				Resources = new ResourceDictionary { { "base", new Style(typeof(Label)) }, accent, warning }
			};
			label.StyleClass = new[] { "accent", "warning" };
			Assert.Equal(Colors.Red, label.TextColor);

			var replacement = new Style(typeof(Label));
			switch (source)
			{
				case ReplacementTriggerSource.Lazy:
					replacement.LazyInitialization = static (style, target) =>
					{
						if (target is not Label)
							return false;
						if (style is not null)
							AddReplacementTrigger(style);
						return true;
					};
					break;
				case ReplacementTriggerSource.BaseResourceKey:
					var nested = new Style(typeof(Label));
					AddReplacementTrigger(nested);
					parent.Resources["nested"] = nested;
					replacement.BaseResourceKey = "nested";
					break;
				default:
					AddReplacementTrigger(replacement);
					break;
			}

			parent.Resources["base"] = replacement;

			Assert.Equal(Colors.Red, label.TextColor);
			Assert.Equal(30d, label.FontSize);

			static void AddReplacementTrigger(Style style)
			{
				var trigger = CreateColorTrigger(Colors.Blue);
				trigger.Setters.Add(new Setter { Property = Label.FontSizeProperty, Value = 30d });
				style.Triggers.Add(trigger);
			}

			static Trigger CreateColorTrigger(Color color) => new Trigger(typeof(Label))
			{
				Property = VisualElement.IsEnabledProperty,
				Value = true,
				Setters = { new Setter { Property = Label.TextColorProperty, Value = color } }
			};
		}

		public enum ReplacementTriggerSource
		{
			Eager,
			Lazy,
			BaseResourceKey
		}

		[Fact]
		public void ReplacingClassBaseWithSelectedClassPreservesItsSetterPrecedence()
		{
			var accent = new Style(typeof(Label))
			{
				Class = "accent",
				BaseResourceKey = "base",
				Setters = { new Setter { Property = Label.TextColorProperty, Value = Colors.Red } }
			};
			var warning = new Style(typeof(Label))
			{
				Class = "warning",
				Setters = { new Setter { Property = Label.TextColorProperty, Value = Colors.Blue } }
			};
			var label = new Label();
			var parent = new ContentView
			{
				Resources = new ResourceDictionary { { "base", new Style(typeof(Label)) }, accent, warning },
				Content = label
			};
			label.StyleClass = new[] { "accent", "warning" };
			Assert.Equal(Colors.Blue, label.TextColor);

			parent.Resources["base"] = warning;

			Assert.Equal(Colors.Blue, label.TextColor);
		}

		[Fact]
		public void ReplacingClassBaseWithSetterOnlyStylePreservesExplicitTriggerPrecedence()
		{
			var explicitEnter = new CountingTriggerAction();
			var explicitExit = new CountingTriggerAction();
			var explicitTrigger = CreateTrigger(Colors.Green);
			explicitTrigger.EnterActions.Add(explicitEnter);
			explicitTrigger.ExitActions.Add(explicitExit);
			var label = new Label
			{
				Style = new Style(typeof(Label)) { Triggers = { explicitTrigger } }
			};
			var parent = new ContentView
			{
				Content = label,
				Resources = new ResourceDictionary
				{
					{ "base", new Style(typeof(Label)) },
					new Style(typeof(Label)) { Class = "accent", BaseResourceKey = "base" },
					new Style(typeof(Label)) { Class = "warning", Triggers = { CreateTrigger(Colors.Red) } }
				}
			};
			label.StyleClass = new[] { "accent", "warning" };
			Assert.Equal(Colors.Green, label.TextColor);
			var enterCount = explicitEnter.InvokeCount;
			var exitCount = explicitExit.InvokeCount;

			var newBase = new Style(typeof(Label))
			{
				Setters = { new Setter { Property = Label.FontSizeProperty, Value = 30d } }
			};
			parent.Resources["base"] = newBase;

			Assert.Equal(30d, label.FontSize);
			Assert.Equal(Colors.Green, label.TextColor);
			Assert.Equal(enterCount, explicitEnter.InvokeCount);
			Assert.Equal(exitCount, explicitExit.InvokeCount);
			label.Style = null;
			Assert.Equal(Colors.Red, label.TextColor);

			static Trigger CreateTrigger(Color color) => new Trigger(typeof(Label))
			{
				Property = VisualElement.IsEnabledProperty,
				Value = true,
				Setters = { new Setter { Property = Label.TextColorProperty, Value = color } }
			};
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ReplacingClassBasePreservesBaseSharedWithAnotherClass(bool wrapSharedBase)
		{
			var enterAction = new CountingTriggerAction();
			var shared = new Style(typeof(Label))
			{
				Setters = { new Setter { Property = Label.FontSizeProperty, Value = 30d } },
				Triggers = { new Trigger(typeof(Label))
				{
					Property = VisualElement.IsEnabledProperty,
					Value = true,
					EnterActions = { enterAction }
				} }
			};
			var oldBase = wrapSharedBase
				? new Style(typeof(Label))
				{
					BasedOn = shared,
					Setters = { new Setter { Property = Label.TextColorProperty, Value = Colors.Blue } }
				}
				: shared;
			var label = new Label { StyleClass = new[] { "accent", "warning" } };
			var defaultColor = label.TextColor;
			var parent = new ContentView
			{
				Resources = new ResourceDictionary
				{
					{ "base", oldBase },
					new Style(typeof(Label)) { Class = "accent", BaseResourceKey = "base" },
					new Style(typeof(Label)) { Class = "warning", BasedOn = shared }
				},
				Content = label
			};
			Assert.Equal(30d, label.FontSize);
			if (wrapSharedBase)
				Assert.Equal(Colors.Blue, label.TextColor);
			var entersBeforeRefresh = enterAction.InvokeCount;

			parent.Resources["base"] = new Style(typeof(Label))
			{
				Setters = { new Setter { Property = Label.CharacterSpacingProperty, Value = 2d } }
			};

			Assert.Equal(30d, label.FontSize);
			Assert.Equal(2d, label.CharacterSpacing);
			Assert.Equal(defaultColor, label.TextColor);
			Assert.Equal(entersBeforeRefresh, enterAction.InvokeCount);
		}

		[Theory]
		[InlineData(false, false, false)]
		[InlineData(false, true, false)]
		[InlineData(true, false, false)]
		[InlineData(true, true, false)]
		[InlineData(false, false, true)]
		[InlineData(false, true, true)]
		[InlineData(true, false, true)]
		[InlineData(true, true, true)]
		public void ReplacingClassBasePreservesBaseSharedWithExplicitOrImplicitStyle(bool implicitStyle, bool triggerBase, bool singleClass)
		{
			var shared = new Style(typeof(Label))
			{
				Setters = { new Setter { Property = Label.FontSizeProperty, Value = 30d } }
			};
			var surviving = new Style(typeof(Label)) { BasedOn = shared };
			var resources = new ResourceDictionary
			{
				{ "base", shared },
				new Style(typeof(Label)) { Class = "accent", BaseResourceKey = "base" },
				new Style(typeof(Label)) { Class = "other" }
			};
			if (implicitStyle)
				resources.Add(surviving);
			var label = new Label { StyleClass = singleClass ? new[] { "accent" } : new[] { "accent", "other" } };
			if (!implicitStyle)
				label.Style = surviving;
			var parent = new ContentView { Resources = resources, Content = label };
			Assert.Equal(30d, label.FontSize);

			parent.Resources["base"] = triggerBase
				? new Style(typeof(Label))
				{
					Triggers = { new Trigger(typeof(Label))
					{
						Property = VisualElement.IsEnabledProperty,
						Value = true,
						Setters = { new Setter { Property = Label.CharacterSpacingProperty, Value = 2d } }
					} }
				}
				: null;

			Assert.Equal(30d, label.FontSize);
			if (triggerBase)
				Assert.Equal(2d, label.CharacterSpacing);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ClearingClassBaseRestoresImplicitSetterPrecedence(bool keepDeeperBaseInAnotherClass)
		{
			var common = new Style(typeof(Label))
			{
				Setters = { new Setter { Property = Label.FontSizeProperty, Value = 30d } }
			};
			var shared = new Style(typeof(Label))
			{
				BasedOn = common,
				Setters = { new Setter { Property = Label.TextColorProperty, Value = Colors.Blue } }
			};
			var implicitStyle = new Style(typeof(Label))
			{
				BasedOn = shared,
				Setters =
				{
					new Setter { Property = Label.TextColorProperty, Value = Colors.Red },
					new Setter { Property = Label.FontSizeProperty, Value = 20d }
				}
			};
			var label = new Label();
			var parent = new ContentView
			{
				Content = label,
				Resources = new ResourceDictionary
				{
					{ "base", shared },
					implicitStyle,
					new Style(typeof(Label)) { Class = "accent", BaseResourceKey = "base" },
					new Style(typeof(Label)) { Class = "other", BasedOn = common }
				}
			};
			label.StyleClass = keepDeeperBaseInAnotherClass ? new[] { "accent", "other" } : new[] { "accent" };
			Assert.Equal(Colors.Blue, label.TextColor);
			Assert.Equal(30d, label.FontSize);

			parent.Resources["base"] = null;

			Assert.Equal(Colors.Red, label.TextColor);
			Assert.Equal(keepDeeperBaseInAnotherClass ? 30d : 20d, label.FontSize);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ReplacingNestedImplicitBasePreservesReplacementAlreadyAppliedByClass(bool hasTriggers)
		{
			var shared = new Style(typeof(Label))
			{
				Setters = { new Setter { Property = Label.TextColorProperty, Value = Colors.Blue } }
			};
			if (hasTriggers)
				shared.Triggers.Add(new Trigger(typeof(Label))
				{
					Property = VisualElement.IsEnabledProperty,
					Value = true,
					Setters = { new Setter { Property = Label.FontSizeProperty, Value = 30d } }
				});
			var implicitStyle = new Style(typeof(Label))
			{
				BasedOn = new Style(typeof(Label)) { BaseResourceKey = "base" },
				Setters = { new Setter { Property = Label.TextColorProperty, Value = Colors.Red } }
			};
			var label = new Label { StyleClass = new[] { "accent" } };
			var parent = new ContentView
			{
				Resources = new ResourceDictionary
				{
					{ "base", new Style(typeof(Label)) },
					implicitStyle,
					new Style(typeof(Label)) { Class = "accent", BasedOn = shared }
				},
				Content = label
			};

			Assert.Equal(Colors.Blue, label.TextColor);
			parent.Resources["base"] = shared;
			Assert.Equal(Colors.Blue, label.TextColor);
		}

		[Fact]
		public void ReplacingImplicitBaseAppliesStylePreviouslyDetachedFromClass()
		{
			var shared = new Style(typeof(Label))
			{
				Setters = { new Setter { Property = Label.FontSizeProperty, Value = 30d } }
			};
			var label = new Label { StyleClass = new[] { "accent" } };
			var parent = new ContentView
			{
				Resources = new ResourceDictionary
				{
					{ "base", new Style(typeof(Label)) },
					new Style(typeof(Label)) { BaseResourceKey = "base" },
					new Style(typeof(Label)) { Class = "accent", BasedOn = shared }
				},
				Content = label
			};

			Assert.Equal(30d, label.FontSize);
			label.StyleClass = Array.Empty<string>();
			Assert.NotEqual(30d, label.FontSize);
			parent.Resources["base"] = shared;
			Assert.Equal(30d, label.FontSize);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ReplacingImplicitBasePreservesHigherTriggerAndClassAncestor(bool removeBase)
		{
			var shared = new Style(typeof(Label))
			{
				Setters = { new Setter { Property = Label.FontSizeProperty, Value = 30d } }
			};
			var label = new Label
			{
				StyleClass = new[] { "accent" },
				Style = new Style(typeof(Label)) { Triggers = { ColorTrigger(Colors.Green) } }
			};
			var parent = new ContentView
			{
				Resources = new ResourceDictionary
				{
					{ "base", shared },
					new Style(typeof(Label)) { BaseResourceKey = "base", Triggers = { ColorTrigger(Colors.Red) } },
					new Style(typeof(Label)) { Class = "accent", BasedOn = shared }
				},
				Content = label
			};

			Assert.Equal(Colors.Green, label.TextColor);
			Assert.Equal(30d, label.FontSize);
			parent.Resources["base"] = removeBase ? null : new Style(typeof(Label))
			{
				Setters = { new Setter { Property = Label.FontSizeProperty, Value = 20d } }
			};
			Assert.Equal(Colors.Green, label.TextColor);
			Assert.Equal(30d, label.FontSize);

			static Trigger ColorTrigger(Color color) => new Trigger(typeof(Label))
			{
				Property = VisualElement.IsEnabledProperty,
				Value = true,
				Setters = { new Setter { Property = Label.TextColorProperty, Value = color } }
			};
		}

		[Fact]
		public void ReplacingNestedImplicitBasePreservesOuterSetters()
		{
			var enterAction = new CountingTriggerAction();
			var keyedEnterAction = new CountingTriggerAction();
			var keyed = new Style(typeof(Label))
			{
				BaseResourceKey = "base",
				Setters = { new Setter { Property = Label.TextColorProperty, Value = Colors.Blue } },
				Triggers = { new Trigger(typeof(Label))
				{
					Property = VisualElement.IsEnabledProperty,
					Value = true,
					EnterActions = { keyedEnterAction },
					Setters = { new Setter { Property = Label.CharacterSpacingProperty, Value = 2d } }
				} }
			};
			var derived = new Style(typeof(Label))
			{
				BasedOn = keyed,
				Setters = { new Setter { Property = Label.TextColorProperty, Value = Colors.Red } },
				Triggers = { new Trigger(typeof(Label))
				{
					Property = VisualElement.IsEnabledProperty,
					Value = true,
					EnterActions = { enterAction },
					Setters = { new Setter { Property = Label.CharacterSpacingProperty, Value = 3d } }
				} }
			};
			var label = new Label();
			var parent = new ContentView
			{
				Resources = new ResourceDictionary { { "base", CreateBase(20d) }, derived },
				Content = label
			};
			Assert.Equal(Colors.Red, label.TextColor);
			Assert.Equal(20d, label.FontSize);
			Assert.Equal(3d, label.CharacterSpacing);
			Assert.Equal(1, enterAction.InvokeCount);
			Assert.Equal(1, keyedEnterAction.InvokeCount);

			parent.Resources["base"] = CreateBase(30d);

			Assert.Equal(Colors.Red, label.TextColor);
			Assert.Equal(30d, label.FontSize);
			Assert.Equal(3d, label.CharacterSpacing);
			Assert.Equal(1, enterAction.InvokeCount);
			Assert.Equal(1, keyedEnterAction.InvokeCount);

			static Style CreateBase(double size) => new Style(typeof(Label))
			{
				Setters = { new Setter { Property = Label.FontSizeProperty, Value = size } }
			};
		}

		[Fact]
		public void ClassStyleWithBaseResourceRunsBaseTriggerActionsOnce()
		{
			var enterAction = new CountingTriggerAction();
			var exitAction = new CountingTriggerAction();
			var label = new Label();
			var parent = new ContentView
			{
				Resources = new ResourceDictionary
				{
					{ "base", new Style(typeof(Label))
						{
							Triggers =
							{
								new Trigger(typeof(Label))
								{
									Property = VisualElement.IsEnabledProperty,
									Value = true,
									EnterActions = { enterAction },
									ExitActions = { exitAction }
								}
							}
						}
					},
					new Style(typeof(Label)) { Class = "accent", BaseResourceKey = "base" }
				},
				Content = label
			};

			label.StyleClass = new[] { "accent" };

			Assert.Equal(1, enterAction.InvokeCount);
			Assert.Equal(0, exitAction.InvokeCount);

			label.IsEnabled = false;
			Assert.Equal(1, exitAction.InvokeCount);
			label.IsEnabled = true;
			Assert.Equal(2, enterAction.InvokeCount);

			label.StyleClass = null;
			Assert.Equal(2, exitAction.InvokeCount);
			label.IsEnabled = false;
			label.IsEnabled = true;
			Assert.Equal(2, enterAction.InvokeCount);
			Assert.Equal(2, exitAction.InvokeCount);
		}

		[Fact]
		public void SettingStyleToNullUnappliesActiveTriggerOnce()
		{
			var enterAction = new CountingTriggerAction();
			var exitAction = new CountingTriggerAction();
			var label = new Label
			{
				Style = new Style(typeof(Label))
				{
					Triggers =
					{
						new Trigger(typeof(Label))
						{
							Property = VisualElement.IsEnabledProperty,
							Value = true,
							EnterActions = { enterAction },
							ExitActions = { exitAction }
						}
					}
				}
			};

			Assert.Equal(1, enterAction.InvokeCount);
			Assert.Equal(0, exitAction.InvokeCount);

			label.Style = null;

			Assert.Equal(1, enterAction.InvokeCount);
			Assert.Equal(1, exitAction.InvokeCount);

			label.IsEnabled = false;
			label.IsEnabled = true;

			Assert.Equal(1, enterAction.InvokeCount);
			Assert.Equal(1, exitAction.InvokeCount);
		}

		[Theory]
		[InlineData(null)]
		[InlineData("")]
		[InlineData("missing")]
		public void RemovingClassStylesRestoresImplicitViewStyle(string replacement)
		{
			var label = new Label { StyleClass = new[] { "accent" } };
			var parent = new ContentView
			{
				Resources = new ResourceDictionary
				{
					new Style(typeof(Label))
					{
						Setters = { new Setter { Property = Label.TextColorProperty, Value = Colors.Black } }
					},
					new Style(typeof(Label))
					{
						Class = "accent",
						Setters = { new Setter { Property = Label.TextColorProperty, Value = Colors.Blue } }
					}
				},
				Content = label
			};
			Assert.Equal(Colors.Blue, label.TextColor);

			label.StyleClass = replacement == null ? null : replacement.Length == 0 ? Array.Empty<string>() : new[] { replacement };

			Assert.Equal(Colors.Black, label.TextColor);
		}

		[Fact]
		public void ReplacingResourcesDoesNotOverrideManuallySetProperties()
		{
			var label0 = new Label
			{
				TextColor = Colors.Pink
			};
			var label1 = new Label();

			Assert.Equal(label0.TextColor, Colors.Pink);
			Assert.Null(label1.TextColor);

			var rd0 = new ResourceDictionary {
				new Style (typeof(Label)) {
					Setters = {
						new Setter {Property = Label.TextColorProperty, Value = Colors.Olive}
					}
				}
			};
			var rd1 = new ResourceDictionary {
				new Style (typeof(Label)) {
					Setters = {
						new Setter {Property = Label.TextColorProperty, Value = Colors.Lavender}
					}
				}
			};

			var mockApp = new MockApplication();
			Application.Current = mockApp;
			mockApp.Resources = rd0;

			var layout = new StackLayout
			{
				Children = {
					label0,
					label1,
				}
			};

			mockApp.LoadPage(new ContentPage { Content = layout });
			//Assert.Equal(label0.TextColor, Color.Pink);
			//Assert.Equal(label1.TextColor, null);

			Assert.Equal(label0.TextColor, Colors.Pink);
			Assert.Equal(label1.TextColor, Colors.Olive);

			mockApp.Resources = rd1;
			Assert.Equal(label0.TextColor, Colors.Pink);
			Assert.Equal(label1.TextColor, Colors.Lavender);
		}

		[Fact]
		public void ImplicitInheritedStyleForTemplatedElementIsAppliedCorrectlyForContentPage()
		{
			var controlTemplate = new ControlTemplate(typeof(ContentPresenter));

			var rd0 = new ResourceDictionary {
				new Style (typeof(ContentPage)) {
					Setters = {
						new Setter {Property = TemplatedPage.ControlTemplateProperty, Value = controlTemplate}
					},
					ApplyToDerivedTypes = true
				}
			};

			MockApplication.Current.Resources = rd0;
			MockApplication.Current.LoadPage(new MyPage()
			{
				Content = new Button()
			});

			var parentPage = (ContentPage)MockApplication.Current.MainPage;
			var pageContent = parentPage.Content;
			Assert.Same(pageContent?.Parent, parentPage);
		}

		[Fact]
		public void ImplicitInheritedStyleForTemplatedElementIsAppliedCorrectlyForContentView()
		{
			var controlTemplate = new ControlTemplate(typeof(ContentPresenter));

			var rd0 = new ResourceDictionary {
				new Style (typeof(ContentView)) {
					Setters = {
						new Setter {Property = TemplatedView.ControlTemplateProperty, Value = controlTemplate}
					},
					ApplyToDerivedTypes = true
				}
			};

			var mockApp = new MockApplication();
			mockApp.Resources = rd0;
			mockApp.LoadPage(new ContentPage()
			{
				Content = new MyContentView()
				{
					Content = new Button()
				}
			});

			Application.Current = mockApp;

			var parentView = (ContentView)((ContentPage)mockApp.MainPage).Content;
			var content = parentView.Content;
			Assert.Same(content?.Parent, parentView);
		}

		class MyPage : ContentPage
		{
		}

		class MyContentView : ContentView
		{
		}

		[Fact]
		public void MismatchTargetTypeLogsWarningMessage1()
		{
			var s = new Style(typeof(Button));
			var t = new View();

			t.Style = s;

			Assert.Single(MockApplication.MockLogger.Messages);
			Assert.Equal($"Style TargetType Microsoft.Maui.Controls.Button is not compatible with element target type Microsoft.Maui.Controls.View", MockApplication.MockLogger.Messages.FirstOrDefault());
		}

		[Fact]
		public void MismatchTargetTypeLogsWarningMessage2()
		{
			var s = new Style(typeof(Button));
			var t = new Label();

			t.Style = s;

			Assert.Single(MockApplication.MockLogger.Messages);
			Assert.Equal($"Style TargetType Microsoft.Maui.Controls.Button is not compatible with element target type Microsoft.Maui.Controls.Label", MockApplication.MockLogger.Messages.FirstOrDefault());
		}

		[Fact]
		public void MatchTargetTypeDoesntLogWarningMessage()
		{
			var s = new Style(typeof(View));
			var t = new Button();

			t.Style = s;

			Assert.True(MockApplication.MockLogger.Messages.Count == 0,
				"A warning was logged: " + MockApplication.MockLogger.Messages.FirstOrDefault());
		}

		[Fact]
		public async Task CreatingStyledElementsOffMainThreadShouldNotCrash()
		{
			List<Task> tasks = new List<Task>();

			var style = new Style(typeof(VisualElement))
			{
				Setters = {
					new Setter { Property = Label.TextProperty, Value = "foo" },
					new Setter { Property = VisualElement.BackgroundColorProperty, Value = Colors.Pink },
				}
			};

			for (int n = 0; n < 100000; n++)
			{
				tasks.Add(Task.Run(() =>
				{
					var label = new Label
					{
						Style = style
					};
				}));
			}

			await Task.WhenAll(tasks);
		}

		[Fact]
		public async Task ApplyAndRemoveStyleOffMainThreadShouldNotCrash()
		{
			List<Task> tasks = new List<Task>();

			var style = new Style(typeof(VisualElement))
			{
				Setters = {
					new Setter { Property = Label.TextProperty, Value = "foo" },
					new Setter { Property = VisualElement.BackgroundColorProperty, Value = Colors.Pink },
				}
			};

			for (int n = 0; n < 10000; n++)
			{
				tasks.Add(Task.Run(() =>
				{
					var label = new Label
					{
						Style = style
					};

					label.Style = null;
				}));
			}

			await Task.WhenAll(tasks);
		}

		[Fact]
		//https://github.com/dotnet/maui/issues/4617
		public void ClearValueShouldntUnapplyStyles()
		{
			var button = new Button();
			var layout = new StackLayout
			{
				Resources = new ResourceDictionary {
					{ "Pinker", Colors.HotPink},
					new Style (typeof(Button)){ Setters = {
						new Setter{ Property=Button.BackgroundColorProperty, Value = new DynamicResource("Pinker")}
						}
					}
				},
				Children = { button },
			};

			Assert.Equal(button.BackgroundColor, Colors.HotPink);
			button.ClearValue(Button.BackgroundColorProperty);
			Assert.Equal(button.BackgroundColor, Colors.HotPink);
			button.BackgroundColor = Colors.Red;
			Assert.Equal(button.BackgroundColor, Colors.Red);
			button.ClearValue(Button.BackgroundColorProperty);
			Assert.Equal(button.BackgroundColor, Colors.HotPink);
		}

		[Fact]
		public void UnapplyingValueDefaultToStyle()
		{
			var label = new Label();
			var style = new Style(typeof(Label))
			{
				Setters = {
					new Setter { Property = Label.TextProperty, Value = "foo" },
				}
			};

			Assert.Equal(label.Text, Label.TextProperty.DefaultValue);

			label.Style = style;
			Assert.Equal("foo", label.Text);

			label.Text = "bar";
			Assert.Equal("bar", label.Text);

			label.ClearValue(Label.TextProperty);
			Assert.Equal("foo", label.Text);
		}

		[Fact]
		public void UnapplyingValueAfterStyleRemoval()
		{
			var label = new Label();
			var style = new Style(typeof(Label)) { Setters = { new Setter { Property = Label.TextProperty, Value = "foo" } } };

			Assert.Equal(label.Text, Label.TextProperty.DefaultValue);

			label.Style = style;
			Assert.Equal("foo", label.Text);

			label.Text = "bar";
			Assert.Equal("bar", label.Text);

			label.ClearValue(Label.StyleProperty);
			Assert.Equal("bar", label.Text);

			label.ClearValue(Label.TextProperty);
			Assert.Equal(Label.TextProperty.DefaultValue, label.Text);
		}

		[Fact]
		public void UnapplyingStyleDefaultToImplicit1()
		{
			var stackLayout = new StackLayout
			{
				Resources = new ResourceDictionary {
					new Style(typeof(Label)) { Setters = { new Setter { Property = Label.TextProperty, Value = "implicit" } } },
				}
			};
			var label = new Label();
			var style = new Style(typeof(Label)) { Setters = { new Setter { Property = Label.TextProperty, Value = "style" }, } };

			Assert.Equal(label.Text, Label.TextProperty.DefaultValue);

			stackLayout.Children.Add(label);
			Assert.Equal("implicit", label.Text);

			label.Style = style;
			Assert.Equal("style", label.Text);

			label.Text = "value";
			Assert.Equal("value", label.Text);

			label.ClearValue(Label.StyleProperty);
			Assert.Equal("value", label.Text);

			label.ClearValue(Label.TextProperty);
			Assert.Equal("implicit", label.Text);
		}

		[Fact]
		public void UnapplyingStyleDefaultToImplicit2()
		{
			var stackLayout = new StackLayout
			{
				Resources = new ResourceDictionary {
					new Style(typeof(Label)) { Setters = { new Setter { Property = Label.TextProperty, Value = "implicit" } } },
				}
			};
			var label = new Label();
			var style = new Style(typeof(Label)) { Setters = { new Setter { Property = Label.TextProperty, Value = "style" }, } };

			Assert.Equal(label.Text, Label.TextProperty.DefaultValue);

			label.Style = style;
			Assert.Equal("style", label.Text);

			stackLayout.Children.Add(label);
			Assert.Equal("style", label.Text);

			label.Text = "value";
			Assert.Equal("value", label.Text);

			label.ClearValue(Label.StyleProperty);
			Assert.Equal("value", label.Text);

			label.ClearValue(Label.TextProperty);
			Assert.Equal("implicit", label.Text);
		}

		[Fact]
		public void UnapplyingStyleDefaultToImplicit3()
		{
			var stackLayout = new StackLayout
			{
				Resources = new ResourceDictionary {
					new Style(typeof(Label)) { Setters = { new Setter { Property = Label.TextProperty, Value = "implicit" } } },
				}
			};
			var label = new Label();
			var style = new Style(typeof(Label)) { Setters = { new Setter { Property = Label.TextProperty, Value = "style" }, } };

			Assert.Equal(label.Text, Label.TextProperty.DefaultValue);

			label.Text = "value";
			Assert.Equal("value", label.Text);

			label.Style = style;
			Assert.Equal("value", label.Text);

			stackLayout.Children.Add(label);
			Assert.Equal("value", label.Text);

			label.ClearValue(Label.StyleProperty);
			Assert.Equal("value", label.Text);

			label.ClearValue(Label.TextProperty);
			Assert.Equal("implicit", label.Text);
		}

		[Fact]
		public void UnapplyingStyleDefaultToImplicit4()
		{
			var stackLayout = new StackLayout
			{
				Resources = new ResourceDictionary {
					new Style(typeof(Label)) { Setters = { new Setter { Property = Label.TextProperty, Value = "implicit" } } },
				}
			};
			var label = new Label();
			var style = new Style(typeof(Label)) { Setters = { new Setter { Property = Label.TextProperty, Value = "style" }, } };

			Assert.Equal(label.Text, Label.TextProperty.DefaultValue);

			stackLayout.Children.Add(label);
			Assert.Equal("implicit", label.Text);

			label.Style = style;
			Assert.Equal("style", label.Text);

			label.ClearValue(Label.StyleProperty);
			Assert.Equal("implicit", label.Text);
		}

		[Fact]
		public void UnapplyingStyleDefaultToImplicit5()
		{
			var stackLayout = new StackLayout
			{
				Resources = new ResourceDictionary {
					new Style(typeof(Label)) { Setters = { new Setter { Property = Label.TextProperty, Value = "implicit" } } },
				}
			};
			var label = new Label();
			var style = new Style(typeof(Label)) { Setters = { new Setter { Property = Label.TextProperty, Value = "style" }, } };

			Assert.Equal(label.Text, Label.TextProperty.DefaultValue);

			label.Style = style;
			Assert.Equal("style", label.Text);

			stackLayout.Children.Add(label);
			Assert.Equal("style", label.Text);

			label.ClearValue(Label.StyleProperty);
			Assert.Equal("implicit", label.Text);
		}

		[Fact]
		public void UnapplyingBasedOn()
		{
			var basedOn = new Style(typeof(Label)) { Setters = { new Setter { Property = Label.TextProperty, Value = "basedOn" }, } };
			var style = new Style(typeof(Label)) { BasedOn = basedOn };

			var label = new Label { Style = style };
			Assert.Equal("basedOn", label.Text);

			style.BasedOn = null;
			Assert.Equal(Label.TextProperty.DefaultValue, label.Text);

		}

		[Fact]
		public void InvalidateStyleReappliesMutatedSetter()
		{
			var style = new Style(typeof(Label))
			{
				Setters = {
					new Setter { Property = Label.TextProperty, Value = "original" },
				}
			};

			var label = new Label { Style = style };
			Assert.Equal("original", label.Text);

			// Mutate the setter in-place — the label should NOT update yet
			style.Setters[0].Value = "mutated";
			Assert.Equal("original", label.Text);

			// After InvalidateStyle, the new value should be applied
			label.InvalidateStyle();
			Assert.Equal("mutated", label.Text);
		}

		[Fact]
		public void InvalidateStyleReappliesMultipleSetters()
		{
			var style = new Style(typeof(Label))
			{
				Setters = {
					new Setter { Property = Label.TextProperty, Value = "text" },
					new Setter { Property = VisualElement.BackgroundColorProperty, Value = Colors.Red },
				}
			};

			var label = new Label { Style = style };
			Assert.Equal("text", label.Text);
			Assert.Equal(Colors.Red, label.BackgroundColor);

			style.Setters[0].Value = "updated";
			style.Setters[1].Value = Colors.Blue;

			label.InvalidateStyle();
			Assert.Equal("updated", label.Text);
			Assert.Equal(Colors.Blue, label.BackgroundColor);
		}

		[Fact]
		public void InvalidateStyleWithNoStyleDoesNotThrow()
		{
			var label = new Label();
			var exception = Record.Exception(() => label.InvalidateStyle());
			Assert.Null(exception);
		}

		#region Lazy/Trimmable Style Tests

		[Fact]
		public void LazyStyleIsNotInitializedUntilApplied()
		{
			bool initializerCalled = false;
			var style = new Style(typeof(Label))
			{
				LazyInitialization = (s, target) =>
				{
					initializerCalled = true;
					if (target is not Label)
						return false;
					if (s is null)
						return true;
					s.Setters.Add(new Setter { Property = Label.TextProperty, Value = "lazy" });
					return true;
				}
			};

			Assert.False(initializerCalled);

			var label = new Label { Style = style };

			Assert.True(initializerCalled);
			Assert.Equal("lazy", label.Text);
		}

		[Fact]
		public void LazyStyleSettersAreAppliedCorrectly()
		{
			var style = new Style(typeof(Label))
			{
				LazyInitialization = static (s, target) =>
				{
					if (target is not Label)
						return false;
					if (s is null)
						return true;
					s.Setters.Add(new Setter { Property = Label.TextProperty, Value = "test" });
					s.Setters.Add(new Setter { Property = Label.TextColorProperty, Value = Colors.Red });
					return true;
				}
			};

			var label = new Label { Style = style };

			Assert.Equal("test", label.Text);
			Assert.Equal(Colors.Red, label.TextColor);
		}

		[Fact]
		public void LazyStyleCanBeAppliedToMatchingType()
		{
			var style = new Style(typeof(Label))
			{
				LazyInitialization = static (s, target) =>
				{
					if (target is not Label)
						return false;
					if (s is null)
						return true;
					s.Setters.Add(new Setter { Property = Label.TextProperty, Value = "works" });
					return true;
				}
			};

			var label = new Label { Style = style };
			Assert.Equal("works", label.Text);
		}

		[Fact]
		public void LazyStyleIsPopulatedOnlyOnce()
		{
			int callCount = 0;
			var style = new Style(typeof(Label))
			{
				LazyInitialization = (s, target) =>
				{
					if (target is not Label)
						return false;
					if (s is null)
						return true;
					callCount++;
					s.Setters.Add(new Setter { Property = Label.TextProperty, Value = "once" });
					return true;
				}
			};

			var label1 = new Label { Style = style };
			var label2 = new Label { Style = style };
			var label3 = new Label { Style = style };

			Assert.Equal(1, callCount);
			Assert.Equal("once", label1.Text);
			Assert.Equal("once", label2.Text);
			Assert.Equal("once", label3.Text);
		}

		[Fact]
		public void LazyStyleCanBeAddedToResourceDictionary()
		{
			var style = new Style(typeof(Label))
			{
				LazyInitialization = static (s, target) =>
				{
					if (target is not Label)
						return false;
					if (s is null)
						return true;
					s.Setters.Add(new Setter { Property = Label.TextProperty, Value = "from RD" });
					return true;
				}
			};

			var rd = new ResourceDictionary();
			rd.Add(style);

			Assert.Contains("Microsoft.Maui.Controls.Label", rd.Keys);
		}

		[Fact]
		public void LazyStyleWithBehaviors()
		{
			var behavior = new MockBehavior<Entry>();
			var style = new Style(typeof(Entry))
			{
				LazyInitialization = (s, target) =>
				{
					if (target is not Entry)
						return false;
					if (s is null)
						return true;
					s.Setters.Add(new Setter { Property = Entry.TextProperty, Value = "with behavior" });
					s.Behaviors.Add(behavior);
					return true;
				}
			};

			var entry = new Entry { Style = style };

			Assert.Equal("with behavior", entry.Text);
			Assert.True(behavior.attached);
		}

		[Fact]
		public void LazyStyleWithTriggers()
		{
			var style = new Style(typeof(Entry))
			{
				LazyInitialization = static (s, target) =>
				{
					if (target is not Entry)
						return false;
					if (s is null)
						return true;
					s.Setters.Add(new Setter { Property = Entry.TextProperty, Value = "default" });
					s.Triggers.Add(new Trigger(typeof(Entry))
					{
						Property = Entry.IsPasswordProperty,
						Value = true,
						Setters = { new Setter { Property = Entry.TextProperty, Value = "password mode" } }
					});
					return true;
				}
			};

			var entry = new Entry { Style = style };

			Assert.Equal("default", entry.Text);

			entry.IsPassword = true;
			Assert.Equal("password mode", entry.Text);
		}

		[Fact]
		public void LazyStyleWithWrongFirstTargetInitializesForMatchingTarget()
		{
			var style = new Style(typeof(Button))
			{
				LazyInitialization = static (s, target) =>
				{
					if (target is not Button)
						return false;
					if (s is null)
						return true;
					s.Setters.Add(new Setter { Property = VisualElement.BackgroundColorProperty, Value = Colors.Red });
					return true;
				}
			};

			var label = new Label { Style = style };
			var button = new Button { Style = style };

			Assert.Null(label.BackgroundColor);
			Assert.Equal(Colors.Red, button.BackgroundColor);
		}

		[Fact]
		public void LazyStyleXamlSettersPrecedeSettersAddedInCode()
		{
			var style = new Style(typeof(Entry))
			{
				LazyInitialization = static (s, target) =>
				{
					if (target is not Entry)
						return false;
					if (s is null)
						return true;
					s.Setters.Add(new Setter { Property = InputView.TextColorProperty, Value = Colors.Red });
					s.Setters.Add(new Setter { Property = Entry.FontSizeProperty, Value = 20d });
					return true;
				}
			};
			var codeSetter = new Setter { Property = InputView.TextColorProperty, Value = Colors.Blue };
			style.Setters.Add(codeSetter);

			var entry = new Entry { Style = style };

			Assert.Equal(20d, entry.FontSize);
			Assert.Equal(Colors.Blue, entry.TextColor);
			Assert.Same(codeSetter, style.Setters[2]);
		}

		[Fact]
		public void LazyStyleXamlTriggersAndBehaviorsPrecedeItemsAddedInCode()
		{
			var xamlTrigger = new Trigger(typeof(Entry)) { Property = VisualElement.IsEnabledProperty, Value = false };
			var xamlBehavior = new NamedBehavior("xaml");
			var style = new Style(typeof(Entry))
			{
				LazyInitialization = (s, target) =>
				{
					if (target is not Entry)
						return false;
					if (s is null)
						return true;
					s.Triggers.Add(xamlTrigger);
					s.Behaviors.Add(xamlBehavior);
					return true;
				}
			};
			var codeTrigger = new Trigger(typeof(Entry)) { Property = VisualElement.IsFocusedProperty, Value = true };
			var codeBehavior = new NamedBehavior("code");
			style.Triggers.Add(codeTrigger);
			style.Behaviors.Add(codeBehavior);

			_ = new Entry { Style = style };

			Assert.Equal(new TriggerBase[] { xamlTrigger, codeTrigger }, style.Triggers);
			Assert.Equal(new Behavior[] { xamlBehavior, codeBehavior }, style.Behaviors);
		}

		[Fact]
		public void LazyStyleInitializerThatThrowsDoesNotLeavePartialContent()
		{
			var attempts = 0;
			var style = new Style(typeof(Entry))
			{
				LazyInitialization = (s, target) =>
				{
					if (target is not Entry)
						return false;
					if (s is null)
						return true;
					attempts++;
					s.Setters.Add(new Setter { Property = InputView.TextColorProperty, Value = Colors.Red });
					s.Triggers.Add(new Trigger(typeof(Entry)) { Property = VisualElement.IsEnabledProperty, Value = false });
					s.Behaviors.Add(new NamedBehavior("xaml"));
					if (attempts == 1)
						throw new InvalidOperationException("Resource not found");
					return true;
				}
			};

			Assert.Throws<InvalidOperationException>(() => new Entry { Style = style });
			Assert.Empty(style.Setters);
			Assert.Empty(style.Triggers);
			Assert.Empty(style.Behaviors);

			var entry = new Entry { Style = style };

			Assert.Equal(2, attempts);
			Assert.Single(style.Setters);
			Assert.Single(style.Triggers);
			Assert.Single(style.Behaviors);
			Assert.Equal(Colors.Red, entry.TextColor);
		}

		class NamedBehavior(string name) : Behavior<Entry>
		{
			public override string ToString() => name;
		}

		[Fact]
		public void LazyStyleIsNotAppliedToIncompatibleTargets()
		{
			var style = new Style(typeof(Entry))
			{
				LazyInitialization = static (s, target) =>
				{
					if (target is not Entry)
						return false;
					if (s is null)
						return true;
					s.Setters.Add(new Setter { Property = InputView.TextColorProperty, Value = Colors.Red });
					return true;
				}
			};

			var editorBeforeInitialization = new Editor { Style = style };
			var entry = new Entry { Style = style };
			var editorAfterInitialization = new Editor { Style = style };

			Assert.Equal(Colors.Red, entry.TextColor);
			Assert.Null(editorBeforeInitialization.TextColor);
			Assert.Null(editorAfterInitialization.TextColor);
			Assert.Equal(2, MockApplication.MockLogger.Messages.Count);
			Assert.All(MockApplication.MockLogger.Messages, message => Assert.Equal(
				"Style TargetType Microsoft.Maui.Controls.Entry is not compatible with element target type Microsoft.Maui.Controls.Editor. The style is not applied.",
				message));
		}

		[Fact]
		public void LazyStyleTargetTypeMismatchIsTracedWhenNoLoggerIsAvailable()
		{
			Application.ClearCurrent();
			var style = new Style(typeof(Entry))
			{
				LazyInitialization = static (s, target) => target is Entry
			};
			var listener = new CapturingTraceListener();
			System.Diagnostics.Trace.Listeners.Add(listener);
			try
			{
				_ = new Editor { Style = style };
			}
			finally
			{
				System.Diagnostics.Trace.Listeners.Remove(listener);
			}

			Assert.Contains(
				"Style TargetType Microsoft.Maui.Controls.Entry is not compatible with element target type Microsoft.Maui.Controls.Editor. The style is not applied.",
				listener.Messages);
		}

		sealed class CapturingTraceListener : System.Diagnostics.TraceListener
		{
			readonly List<string> _messages = new();

			public string[] Messages
			{
				get
				{
					lock (_messages)
						return _messages.ToArray();
				}
			}

			public override void Write(string message) => WriteLine(message);

			public override void WriteLine(string message)
			{
				lock (_messages)
					_messages.Add(message);
			}
		}

		[Fact]
		public void LazyStyleFirstAppliedToIncompatibleTargetAttachesTriggersAndBehaviorsOnlyToMatchingTargets()
		{
			var behavior = new MockBehavior<Entry>();
			var style = new Style(typeof(Entry))
			{
				LazyInitialization = (s, target) =>
				{
					if (target is not Entry)
						return false;
					if (s is null)
						return true;
					s.Behaviors.Add(behavior);
					s.Triggers.Add(new Trigger(typeof(Entry))
					{
						Property = Entry.IsPasswordProperty,
						Value = true,
						Setters = { new Setter { Property = Entry.TextProperty, Value = "password mode" } }
					});
					return true;
				}
			};

			var editor = new Editor { Style = style };
			var entry = new Entry();

			Assert.Null(Record.Exception(() => entry.Style = style));
			Assert.True(behavior.attached);
			entry.IsPassword = true;
			Assert.Equal("password mode", entry.Text);
			Assert.Null(Record.Exception(() => editor.Style = null));
		}

		[Fact]
		public void LazyStyleInitializerRunsOnceWhenStyleIsAppliedDuringInitialization()
		{
			var callCount = 0;
			Label nestedLabel = null;
			var style = new Style(typeof(Label));
			style.LazyInitialization = (s, target) =>
			{
				if (target is not Label)
					return false;
				if (s is null)
					return true;
				callCount++;
				if (nestedLabel is null)
				{
					nestedLabel = new Label();
					nestedLabel.Style = s;
				}
				s.Setters.Add(new Setter { Property = Label.TextProperty, Value = "lazy" });
				return true;
			};

			var label = new Label { Style = style };

			Assert.Equal(1, callCount);
			Assert.Single(style.Setters);
			Assert.Equal("lazy", label.Text);
			Assert.Equal("lazy", nestedLabel.Text);
		}

		[Fact]
		public void LazyStyleKeepsSettersReplacedBeforeInitialization()
		{
			var style = new Style(typeof(Button))
			{
				LazyInitialization = static (s, target) =>
				{
					if (target is not Button)
						return false;
					if (s is null)
						return true;
					s.Setters.Add(new Setter { Property = VisualElement.BackgroundColorProperty, Value = Colors.Red });
					s.Setters.Add(new Setter { Property = Button.TextColorProperty, Value = Colors.Red });
					s.Triggers.Add(new Trigger(typeof(Button)) { Property = VisualElement.IsEnabledProperty, Value = false });
					return true;
				}
			};

			// Hot Reload replaces the setters before the style was first applied: the TextColor setter
			// was removed and BackgroundColor changed. The initializer's stale setters must not come back.
			style.ReplaceSetters(new[] { new Setter { Property = VisualElement.BackgroundColorProperty, Value = Colors.Blue } });
			var button = new Button { Style = style };

			Assert.Single(style.Setters);
			Assert.Equal(Colors.Blue, button.BackgroundColor);
			Assert.Null(button.TextColor);
			Assert.Single(style.Triggers);
		}

		#endregion

		[Fact]
		public void ElementWithoutStylesDoesNotCreateMergedStyle()
		{
			var label = new Label { Text = "unstyled" };
			var layout = new StackLayout { Children = { label } };

			Assert.Null(label._mergedStyle);
			Assert.Null(layout._mergedStyle);
			Assert.Null(label.StyleClass);
			label.InvalidateStyle();
			label.StyleClass = null;
			Assert.Null(label._mergedStyle);
		}

		[Fact]
		public void ImplicitStylesFallBackThroughTheTypeHierarchyOnEveryInstance()
		{
			var layoutStyle = new Style(typeof(Layout)) { ApplyToDerivedTypes = true, Setters = { new Setter { Property = VisualElement.OpacityProperty, Value = 0.25 } } };
			var stackStyle = new Style(typeof(StackLayout)) { Setters = { new Setter { Property = VisualElement.OpacityProperty, Value = 0.5 } } };
			var first = new StackLayout();
			var second = new StackLayout();
			var page = new ContentPage { Content = new Grid { Children = { first, second } } };
			Assert.Null(first._mergedStyle);

			page.Resources.Add(layoutStyle);
			page.Resources.Add(stackStyle);

			Assert.NotNull(first._mergedStyle);
			Assert.Equal(0.5, first.Opacity);
			Assert.Equal(0.5, second.Opacity);

			page.Resources.Remove(typeof(StackLayout).FullName);

			Assert.Equal(0.25, first.Opacity);
			Assert.Equal(0.25, second.Opacity);

			page.Resources.Remove(typeof(Layout).FullName);

			Assert.Equal(1, first.Opacity);
			Assert.Equal(1, second.Opacity);
		}

		[Fact]
		public void FileImageSourceReceivesImplicitStylesFromItsCurrentAncestors()
		{
			var source = new FileImageSource();
			var image = new Image { Source = source };
			var first = new StackLayout { Children = { image } };
			var second = new StackLayout();
			second.Resources.Add(new Style(typeof(FileImageSource))
			{
				Setters = { new Setter { Property = FileImageSource.FileProperty, Value = "second.png" } },
			});
			Assert.Null(source.File);

			first.Resources.Add(new Style(typeof(FileImageSource))
			{
				Setters = { new Setter { Property = FileImageSource.FileProperty, Value = "first.png" } },
			});
			Assert.Equal("first.png", source.File);

			first.Children.Remove(image);
			second.Children.Add(image);
			Assert.Equal("second.png", source.File);

			second.Resources.Remove(typeof(FileImageSource).FullName);
			Assert.Null(source.File);
		}
	}
}
