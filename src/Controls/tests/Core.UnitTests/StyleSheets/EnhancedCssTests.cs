using System;
using System.Collections.Generic;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls.Core.UnitTests;
using Microsoft.Maui.Controls.Core.UnitTests.Animations;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Graphics;
using Xunit;

[assembly: Microsoft.Maui.Controls.Xaml.XamlResourceId("EnhancedCss.ImportFixtures.App.app.css", "ImportFixtures/App/app.css", null)]
[assembly: Microsoft.Maui.Controls.Xaml.XamlResourceId("EnhancedCss.ImportFixtures.Shared.theme.css", "ImportFixtures/Shared/theme (1).css", null)]
[assembly: Microsoft.Maui.Controls.Xaml.XamlResourceId("EnhancedCss.ResourceFixtures.grammar.css", "ResourceFixtures/grammar.css", null)]

namespace Microsoft.Maui.Controls.StyleSheets.UnitTests
{
	// These tests turn on the global MauiEnhancedCssEnabled switch, so they don't run in parallel with other tests.
	[CollectionDefinition("EnhancedCss", DisableParallelization = true)]
	public class EnhancedCssCollection
	{
	}

	[Collection("EnhancedCss")]
	public class EnhancedCssTests : BaseTestFixture
	{
		const string EnhancedSwitch = "Microsoft.Maui.RuntimeFeature.IsEnhancedCssEnabled";

		public EnhancedCssTests()
		{
			AppContext.SetSwitch(EnhancedSwitch, true);
			ApplicationExtensions.CreateAndSetMockApplication();
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				AppContext.SetSwitch(EnhancedSwitch, false);
				Application.ClearCurrent();
			}
			base.Dispose(disposing);
		}

		static (Window Window, ContentPage Page) CreateWindow(string css, View content, double width = 1024, double height = 768)
			=> CreateWindow(StyleSheet.FromString(css), content, width, height);

		static (Window Window, ContentPage Page) CreateWindow(StyleSheet sheet, View content, double width = 1024, double height = 768)
		{
			var page = new ContentPage { Content = content };
			page.Resources.Add(sheet);
			return (AttachWindow(page, width, height), page);
		}

		static Window AttachWindow(ContentPage page, double width, double height)
		{
			var window = new Window(page);
			((MockApplication)Application.Current).AddWindow(window);
			((IWindow)window).FrameChanged(new Rect(0, 0, width, height));
			return window;
		}

		static ContentPage CreatePage(string css, View content)
		{
			var page = new ContentPage { Content = content };
			page.Resources.Add(StyleSheet.FromString(css));
			return page;
		}

		[Fact]
		public void TreesBuiltBeforeTheFirstEnhancedStyleSheetAreStyledAndFollowStateChanges()
		{
			// Simulate a process that hasn't created an enhanced stylesheet yet: per-element paths skip the cascade.
			Element.HasEnhancedStyleSheets = false;
			var label = new Label();
			var stack = new VerticalStackLayout { IsEnabled = false };
			stack.Add(label);
			var page = new ContentPage { Content = stack };
			Assert.Equal(1, label.Opacity);

			page.Resources.Add(StyleSheet.FromString("label:disabled { opacity: 0.5; }"));
			Assert.True(Element.HasEnhancedStyleSheets);
			Assert.Equal(0.5, label.Opacity);

			stack.IsEnabled = true;
			Assert.Equal(1, label.Opacity);
			stack.IsEnabled = false;
			Assert.Equal(0.5, label.Opacity);
		}

		[Fact]
		public void ClassChangedDuringCssPropertyCallbackRemovesObsoleteValues()
		{
			var label = new Label { StyleClass = ["hot"] };
			var page = new ContentPage { Content = label };
			var sawStyledOpacity = false;
			label.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(Label.Opacity) && label.Opacity == 0.5)
				{
					sawStyledOpacity = true;
					label.StyleClass = [];
				}
			};

			page.Resources.Add(StyleSheet.FromString(".hot { opacity: 0.5; color: red; }"));

			Assert.True(sawStyledOpacity);
			Assert.Equal(1, label.Opacity);
			Assert.Equal(new Label().TextColor, label.TextColor);
		}

		[Fact]
		public void ClassChangesDuringCssCallbacksHaveBoundedReplays()
		{
			var label = new Label { StyleClass = ["a"] };
			var changes = 0;
			void ToggleClass(object sender, System.ComponentModel.PropertyChangedEventArgs e)
			{
				// Stop even on an unfixed build so the regression fails without hanging.
				if (e.PropertyName == nameof(Label.Opacity) && ++changes < 12)
					label.StyleClass = [label.Opacity == 0.5 ? "b" : "a"];
			}
			label.PropertyChanged += ToggleClass;

			CreatePage(".a { opacity: 0.5; } .b { opacity: 0.2; }", label);

			Assert.InRange(changes, 2, 11);
			label.PropertyChanged -= ToggleClass;
			label.StyleClass = ["b"];
			Assert.Equal(0.2, label.Opacity);
		}

		[Fact]
		public void UnchangedDashArrayDoesNotReplayClassChangeFeedback()
		{
			var border = new Border { StyleClass = ["dash"] };
			var changes = 0;
			border.PropertyChanged += (_, e) =>
			{
				// Queue just one walk so the original bug fails without hanging the test.
				if (e.PropertyName == nameof(Border.StrokeDashArray) && ++changes == 1)
					border.StyleClass = ["dash"];
			};
			CreatePage(".dash { stroke-dasharray: 1 2; } .other.dense { stroke-dasharray: 3 4; }", border);

			Assert.Equal(1, changes);
			Assert.Equal(new double[] { 1, 2 }, border.StrokeDashArray);
			border.StyleClass = ["other", "dense"];
			Assert.Equal(new double[] { 3, 4 }, border.StrokeDashArray);
			border.StyleClass = [];
			Assert.Empty(border.StrokeDashArray);
		}

		[Theory]
		[InlineData("initial")]
		[InlineData("unset")]
		[InlineData("revert")]
		[InlineData("inherit")]
		public void UnchangedDashArrayKeywordDoesNotReplayClassChangeFeedback(string keyword)
		{
			var border = new Border { StyleClass = ["dash"] };
			var changes = 0;
			border.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(Border.StrokeDashArray) && ++changes == 1)
					border.StyleClass = ["dash"];
			};

			CreatePage($".dash {{ stroke-dasharray: {keyword}; }}", border);

			Assert.Equal(1, changes);
			Assert.Empty(border.StrokeDashArray);
		}

		[Fact]
		public void SiblingStateChangedDuringHoverRestyleIsApplied()
		{
			var hovered = new Label { StyleClass = ["a"] };
			var sibling = new Label { StyleClass = ["b"] };
			CreatePage(".a:hover { opacity: 0.5; } .b:disabled { opacity: 0.2; }",
				new StackLayout { Children = { hovered, sibling } });
			hovered.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(Label.Opacity))
					sibling.IsEnabled = hovered.Opacity == 1;
			};
			var pointer = Assert.IsType<PointerGestureRecognizer>(Assert.Single(((IGestureController)hovered).CompositeGestureRecognizers));

			pointer.SendPointerEntered(hovered, null);
			Assert.False(sibling.IsEnabled);
			Assert.Equal(0.2, sibling.Opacity);

			pointer.SendPointerExited(hovered, null);
			Assert.True(sibling.IsEnabled);
			Assert.Equal(1, sibling.Opacity);
		}

		[Fact]
		public void SiblingStateChangesDuringCssCallbacksHaveBoundedReplays()
		{
			var first = new Label();
			var second = new Label();
			CreatePage("label:enabled { opacity: 0.5; } label:disabled { opacity: 0.2; }",
				new StackLayout { Children = { first, second } });
			var changes = 0;
			var feedback = true;
			first.PropertyChanged += (_, e) =>
			{
				if (feedback && e.PropertyName == nameof(Label.Opacity) && ++changes < 12)
					second.IsEnabled = !second.IsEnabled;
			};
			second.PropertyChanged += (_, e) =>
			{
				if (feedback && e.PropertyName == nameof(Label.Opacity) && ++changes < 12)
					first.IsEnabled = !first.IsEnabled;
			};

			first.IsEnabled = false;

			Assert.InRange(changes, 3, 11);
			feedback = false;
			first.IsEnabled = true;
			second.IsEnabled = true;
			first.IsEnabled = false;
			second.IsEnabled = false;
			Assert.Equal(0.2, first.Opacity);
			Assert.Equal(0.2, second.Opacity);
			first.IsEnabled = true;
			second.IsEnabled = true;
			Assert.Equal(0.5, first.Opacity);
			Assert.Equal(0.5, second.Opacity);
		}

		[Fact]
		public void AnimatedStateChangesApplyCssAfterTheGuardedWriteSettles()
		{
			var label = new Label();
			CreatePage("label:enabled { opacity: 0.5; } label:disabled { opacity: 0.2; }", label);

			label.SetAnimationValue(VisualElement.IsEnabledProperty, false, new AnimationTestBase.TestOwner());

			Assert.False(label.IsEnabled);
			Assert.Equal(0.2, label.Opacity);
		}

		[Fact]
		public void OrdinaryImportantOpacityWinsOnPointerEntryAndExit()
		{
			var button = new Button();
			CreatePage("button { opacity: 1 !important; background-color: blue; } button:hover { opacity: 0.5; background-color: red; }", button);
			var pointer = Assert.IsType<PointerGestureRecognizer>(Assert.Single(((IGestureController)button).CompositeGestureRecognizers));
			Assert.Equal(1, button.Opacity);

			pointer.SendPointerEntered(button, null);
			Assert.Equal(1, button.Opacity);
			Assert.Equal(Colors.Red, button.BackgroundColor);

			pointer.SendPointerExited(button, null);
			Assert.Equal(1, button.Opacity);
			Assert.Equal(Colors.Blue, button.BackgroundColor);
		}

		[Fact]
		public void HoverRestyleReconcilesStateChangesOnTheSameElement()
		{
			var label = new Label();
			CreatePage("label:hover { opacity: 0.5; } label:disabled { opacity: 0.2; }", label);
			var opacityChanges = 0;
			label.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(Label.Opacity))
				{
					opacityChanges++;
					label.IsEnabled = false;
				}
			};
			var pointer = Assert.IsType<PointerGestureRecognizer>(Assert.Single(((IGestureController)label).CompositeGestureRecognizers));

			pointer.SendPointerEntered(label, null);

			Assert.False(label.IsEnabled);
			Assert.Equal(0.2, label.Opacity);
			Assert.Equal(2, opacityChanges);
		}

		[Fact]
		public void InitialCascadeReconcilesStateChangesOnTheSameElement()
		{
			var label = new Label();
			label.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(Label.Opacity))
					label.IsEnabled = false;
			};

			CreatePage("label:enabled { opacity: 0.5; } label:disabled { opacity: 0.2; }", label);

			Assert.False(label.IsEnabled);
			Assert.Equal(0.2, label.Opacity);
		}

		[Fact]
		public void HoverRestyleCoalescesStateChangesAndReplaysUntilStable()
		{
			var label = new Label();
			CreatePage("label:hover { opacity: 0.5; } label:disabled { opacity: 0.2; }", label);
			var opacityChanges = 0;
			label.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName != nameof(Label.Opacity))
					return;
				if (++opacityChanges == 1)
				{
					for (var i = 0; i < 5; i++)
						label.IsEnabled = !label.IsEnabled;
				}
				else if (opacityChanges == 2)
					label.IsEnabled = true;
			};
			var pointer = Assert.IsType<PointerGestureRecognizer>(Assert.Single(((IGestureController)label).CompositeGestureRecognizers));

			pointer.SendPointerEntered(label, null);

			Assert.True(label.IsEnabled);
			Assert.Equal(0.5, label.Opacity);
			Assert.Equal(3, opacityChanges);
		}

		[Fact]
		public void HoverRestyleBoundsOscillatingStateChangesOnTheSameElement()
		{
			var label = new Label();
			CreatePage("label:hover { opacity: 0.5; } label:disabled { opacity: 0.2; }", label);
			var opacityChanges = 0;
			label.PropertyChanged += (_, e) =>
			{
				// Stop toggling one notification past the replay limit so an unbounded implementation fails without hanging.
				if (e.PropertyName == nameof(Label.Opacity) && ++opacityChanges < 6)
					label.IsEnabled = !label.IsEnabled;
			};
			var pointer = Assert.IsType<PointerGestureRecognizer>(Assert.Single(((IGestureController)label).CompositeGestureRecognizers));

			pointer.SendPointerEntered(label, null);

			Assert.Equal(5, opacityChanges);
		}

		[Theory]
		[InlineData("label:not(#)")]
		[InlineData("label:not(#, .excluded)")]
		public void EmptyIdInNegationDoesNotMatch(string selector)
		{
			var label = new Label();
			CreatePage($"{selector} {{ opacity: 0.5; }} label {{ color: blue; }}", label);

			Assert.Equal(1, label.Opacity);
			Assert.Equal(Colors.Blue, label.TextColor);
		}

		[Fact]
		public void CssOnlyHoverTracksPointerEntryAndExit()
		{
			var userGesture = new TapGestureRecognizer();
			var label = new Label { GestureRecognizers = { userGesture } };
			var unrelated = new Button();
			var layout = new StackLayout { Children = { label, unrelated } };
			CreatePage("label:hover { opacity: 0.5; }", layout);
			var gestures = ((IGestureController)label).CompositeGestureRecognizers;
			var pointer = Assert.IsType<PointerGestureRecognizer>(Assert.Single(gestures, gesture => gesture != userGesture));
			Assert.Empty(((IGestureController)unrelated).CompositeGestureRecognizers);

			pointer.SendPointerEntered(label, null);
			Assert.Equal(0.5, label.Opacity);
			pointer.SendPointerExited(label, null);
			Assert.Equal(1, label.Opacity);

			pointer.SendPointerEntered(label, null);
			layout.Children.Remove(label);
			Assert.False(label.IsPointerOver);
			Assert.Equal(1, label.Opacity);
			Assert.Same(userGesture, Assert.Single(gestures));
		}

		[Fact]
		public void NegatedSelectorListTracksPointerEntryAndExit()
		{
			var label = new Label();
			var unrelated = new Button();
			CreatePage("label:not(:hover, .disabled) { opacity: 0.5; }", new StackLayout { Children = { label, unrelated } });
			Assert.Equal(0.5, label.Opacity);
			Assert.Empty(((IGestureController)unrelated).CompositeGestureRecognizers);
			var pointer = Assert.IsType<PointerGestureRecognizer>(Assert.Single(((IGestureController)label).CompositeGestureRecognizers));

			pointer.SendPointerEntered(label, null);
			Assert.Equal(1, label.Opacity);
			pointer.SendPointerExited(label, null);
			Assert.Equal(0.5, label.Opacity);

			label.StyleClass = ["disabled"];
			Assert.Equal(1, label.Opacity);
		}

		[Fact]
		public void NegatedSelectorListTracksAncestorHoverFromDescendantSheet()
		{
			var label = new Label();
			var layout = new StackLayout { Children = { label } };
			label.Resources.Add(StyleSheet.FromString("label:not(stacklayout:hover > label, .disabled) { opacity: 0.5; }"));
			Assert.Equal(0.5, label.Opacity);
			Assert.Empty(((IGestureController)label).CompositeGestureRecognizers);
			var pointer = Assert.IsType<PointerGestureRecognizer>(Assert.Single(((IGestureController)layout).CompositeGestureRecognizers));

			pointer.SendPointerEntered(layout, null);
			Assert.Equal(1, label.Opacity);
			pointer.SendPointerExited(layout, null);
			Assert.Equal(0.5, label.Opacity);
		}

		[Fact]
		public void DescendantStylesheetTracksAndReleasesAncestorHover()
		{
			var label = new Label();
			var other = new Label();
			var layout = new StackLayout { Children = { label, other } };
			var gestures = ((IGestureController)layout).CompositeGestureRecognizers;
			var sheet = StyleSheet.FromString("stacklayout:hover > label { opacity: 0.5; }");
			label.Resources.Add(sheet);
			other.Resources.Add(sheet);
			var pointer = Assert.IsType<PointerGestureRecognizer>(Assert.Single(gestures));

			pointer.SendPointerEntered(layout, null);
			Assert.Equal(0.5, label.Opacity);
			pointer.SendPointerExited(layout, null);
			Assert.Equal(1, label.Opacity);

			pointer.SendPointerEntered(layout, null);
			Assert.Equal(0.5, other.Opacity);
			other.Resources = new ResourceDictionary();
			Assert.Equal(1, other.Opacity);
			Assert.Equal(0.5, label.Opacity);
			Assert.Same(pointer, Assert.Single(gestures));

			label.Resources = new ResourceDictionary();
			Assert.Same(layout, label.Parent);
			Assert.False(layout.IsPointerOver);
			Assert.Empty(gestures);
			Assert.Equal(1, label.Opacity);

			label.Resources.Add(sheet);
			pointer = Assert.IsType<PointerGestureRecognizer>(Assert.Single(gestures));
			pointer.SendPointerEntered(layout, null);
			layout.Children.Remove(label);
			Assert.False(layout.IsPointerOver);
			Assert.Empty(gestures);
			Assert.Equal(1, label.Opacity);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void RemovingBranchDuringDescendantLocalHoverRestyleDoesNotSkipSibling(bool nested)
		{
			var trigger = new Label();
			var remaining = new Label();
			View removed = nested ? new StackLayout { Children = { trigger } } : trigger;
			var layout = new StackLayout { Children = { removed, remaining } };
			var sheet = StyleSheet.FromString("stacklayout:hover label { opacity: 0.5; }");
			trigger.Resources.Add(sheet);
			remaining.Resources.Add(sheet);
			var pointer = Assert.IsType<PointerGestureRecognizer>(Assert.Single(((IGestureController)layout).CompositeGestureRecognizers));
			trigger.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(Label.Opacity) && trigger.Opacity == 0.5)
					layout.Children.Remove(removed);
			};

			pointer.SendPointerEntered(layout, null);

			Assert.Null(removed.Parent);
			Assert.Equal(0.5, remaining.Opacity);

			pointer.SendPointerExited(layout, null);
			Assert.Equal(1, remaining.Opacity);
		}

		[Fact]
		public void ReplacingStylesheetResourcesDuringCssCallbacksHasBoundedReplays()
		{
			var label = new Label();
			var dimmed = StyleSheet.FromString("label { opacity: 0.2; }");
			var faded = StyleSheet.FromString("label { opacity: 0.5; }");
			var changes = 0;
			var feedback = true;
			label.PropertyChanged += (_, e) =>
			{
				if (feedback && e.PropertyName == nameof(Label.Opacity) && ++changes < 8)
					label.Resources = new ResourceDictionary { label.Opacity == 0.5 ? dimmed : faded };
			};

			label.Resources = new ResourceDictionary { faded };

			Assert.InRange(changes, 2, 7);
			feedback = false;
			label.Resources = new ResourceDictionary();
			Assert.Equal(1, label.Opacity);
		}

		[Fact]
		public void ResourceChangesDuringCssCallbacksApplyOnlyTheLatestScope()
		{
			var label = new Label();
			var changes = new List<double>();
			label.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName != nameof(Label.Opacity))
					return;

				changes.Add(label.Opacity);
				if (changes.Count == 1)
				{
					label.Resources = new ResourceDictionary { StyleSheet.FromString("label { opacity: 0.2; }") };
					label.Resources.Add(StyleSheet.FromString("label { opacity: 0.4; }"));
					label.Resources = new ResourceDictionary { StyleSheet.FromString("label { opacity: 0.7; }") };
				}
			};

			label.Resources = new ResourceDictionary { StyleSheet.FromString("label { opacity: 0.5; }") };

			Assert.Equal(new[] { 0.5, 0.7 }, changes);
		}

		[Fact]
		public void FontWeightInheritsEffectiveParentValueAndTracksChanges()
		{
			var parent = new Label { StyleId = "parent", FontAttributes = FontAttributes.Bold | FontAttributes.Italic };
			var child = new Label { StyleId = "child" };
			var legacy = new Label { StyleId = "legacy" };
			parent.AddLogicalChild(child);
			parent.AddLogicalChild(legacy);
			CreatePage("#parent { font-weight: normal; } #child { font-weight: inherit; font-style: italic; } #legacy { font-style: inherit; }", parent);
			Assert.Equal(FontAttributes.Bold | FontAttributes.Italic, child.FontAttributes);
			Assert.Equal(FontAttributes.Italic, legacy.FontAttributes);

			parent.FontAttributes = FontAttributes.None;
			Assert.Equal(FontAttributes.Italic, child.FontAttributes);
			Assert.Equal(FontAttributes.None, legacy.FontAttributes);
		}

		[Fact]
		public void MarginLonghandRefreshesUnspecifiedSidesWhenImplicitStyleChanges()
		{
			static Controls.Style MarginStyle(double margin) => new Controls.Style(typeof(Label))
			{
				Setters =
				{
					new Setter { Property = View.MarginProperty, Value = new Thickness(margin) },
					new Setter { Property = PaddingElement.PaddingProperty, Value = new Thickness(margin) },
				}
			};

			var label = new Label();
			var page = new ContentPage { Content = label };
			page.Resources.Add(MarginStyle(10));
			page.Resources.Add(StyleSheet.FromString("label { margin-left: 1; padding-top: 2; }"));
			Assert.Equal(new Thickness(1, 10, 10, 10), label.Margin);
			Assert.Equal(new Thickness(10, 2, 10, 10), label.Padding);

			page.Resources[typeof(Label).FullName] = MarginStyle(20);
			Assert.Equal(new Thickness(1, 20, 20, 20), label.Margin);
			Assert.Equal(new Thickness(20, 2, 20, 20), label.Padding);

			label.Margin = new Thickness(99);
			page.Resources[typeof(Label).FullName] = MarginStyle(30);
			Assert.Equal(new Thickness(99), label.Margin);
			label.ClearValue(View.MarginProperty);
			Assert.Equal(new Thickness(1, 30, 30, 30), label.Margin);
		}

		[Fact]
		public void ImplicitMarginChangeDuringFirstCssApplicationRefreshesTheSameLabel()
		{
			static Controls.Style MarginStyle(double margin) => new Controls.Style(typeof(Label))
			{
				Setters = { new Setter { Property = View.MarginProperty, Value = new Thickness(margin) } },
			};

			var label = new Label();
			var page = new ContentPage { Content = label };
			page.Resources.Add(MarginStyle(10));
			Assert.Equal(new Thickness(10), label.Margin);

			label.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(Label.Opacity))
					page.Resources[typeof(Label).FullName] = MarginStyle(20);
			};

			page.Resources.Add(StyleSheet.FromString("label { margin-left: 1; opacity: 0.5; }"));

			Assert.Equal(0.5, label.Opacity);
			Assert.Equal(new Thickness(1, 20, 20, 20), label.Margin);
		}

		[Fact]
		public void ImplicitMarginRefreshBoundsRepeatingSameElementChanges()
		{
			var label = new Label();
			var page = new ContentPage { Content = label };
			page.Resources["spacing"] = new Thickness(10);
			page.Resources.Add(new Controls.Style(typeof(Label))
			{
				Setters = { new Setter { Property = View.MarginProperty, Value = new DynamicResource("spacing") } },
			});
			var changes = 0;
			label.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(Label.Margin) && ++changes <= 10)
					page.Resources["spacing"] = new Thickness(changes % 2 == 0 ? 10 : 20);
			};

			page.Resources.Add(StyleSheet.FromString("label { margin-left: 1; }"));

			Assert.InRange(changes, 2, 10);
			Assert.Equal(1, label.Margin.Left);
		}

		[Fact]
		public void ImplicitMarginRefreshBoundsRepeatingSiblingChanges()
		{
			var first = new Label();
			var second = new Label();
			first.Resources["spacing"] = new Thickness(10);
			second.Resources["spacing"] = new Thickness(10);
			var page = new ContentPage { Content = new StackLayout { Children = { first, second } } };
			page.Resources.Add(new Controls.Style(typeof(Label))
			{
				Setters = { new Setter { Property = View.MarginProperty, Value = new DynamicResource("spacing") } },
			});
			page.Resources.Add(StyleSheet.FromString("label { margin-left: 1; }"));
			Assert.Equal(new Thickness(1, 10, 10, 10), first.Margin);
			Assert.Equal(new Thickness(1, 10, 10, 10), second.Margin);

			var firstChanges = 0;
			var secondChanges = 0;
			// Cap the callbacks so a regression fails the assertion instead of hanging the test.
			first.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(Label.Margin) && ++firstChanges <= 12)
					second.Resources["spacing"] = new Thickness(firstChanges % 2 == 0 ? 10 : 20);
			};
			second.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(Label.Margin) && ++secondChanges <= 12)
					first.Resources["spacing"] = new Thickness(secondChanges % 2 == 0 ? 20 : 10);
			};

			first.Resources["spacing"] = new Thickness(20);

			Assert.InRange(firstChanges, 2, 5);
			Assert.InRange(secondChanges, 2, 4);
		}

		[Fact]
		public void ImplicitMarginRefreshDuringCssWalkKeepsNewStylesheet()
		{
			var trigger = new Label { StyleId = "trigger" };
			var label = new Label();
			var page = CreatePage("label { margin-left: 1; }", new StackLayout { Children = { trigger, label } });
			Assert.Equal(new Thickness(1, 0, 0, 0), label.Margin);

			trigger.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName != nameof(Label.Opacity))
					return;

				label.Resources.Add(StyleSheet.FromString("label { color: red; }"));
				label.Resources.Add(new Controls.Style(typeof(Label))
				{
					Setters = { new Setter { Property = View.MarginProperty, Value = new Thickness(10) } },
				});
			};

			page.Resources.Add(StyleSheet.FromString("#trigger { opacity: 0.5; }"));

			Assert.Equal(Colors.Red, label.TextColor);
			Assert.Equal(new Thickness(1, 10, 10, 10), label.Margin);
		}

		[Fact]
		public void MarginLonghandRefreshesUnspecifiedSidesWhenImplicitDynamicResourceChanges()
		{
			var label = new Label();
			var page = new ContentPage { Content = label };
			page.Resources["spacing"] = new Thickness(10);
			page.Resources.Add(new Controls.Style(typeof(Label))
			{
				Setters = { new Setter { Property = View.MarginProperty, Value = new DynamicResource("spacing") } },
			});
			page.Resources.Add(StyleSheet.FromString("label { margin-left: 1; }"));
			Assert.Equal(new Thickness(1, 10, 10, 10), label.Margin);

			page.Resources["spacing"] = new Thickness(20);
			Assert.Equal(new Thickness(1, 20, 20, 20), label.Margin);
		}

		[Fact]
		public void MarginLonghandRefreshesUnspecifiedSidesWhenBasedOnChangesUnderLocalValue()
		{
			static Controls.Style MarginStyle(double margin) => new Controls.Style(typeof(Label))
			{
				Setters = { new Setter { Property = View.MarginProperty, Value = new Thickness(margin) } },
			};

			var label = new Label();
			var implicitStyle = new Controls.Style(typeof(Label)) { BasedOn = MarginStyle(10) };
			var page = new ContentPage { Content = label };
			page.Resources.Add(implicitStyle);
			page.Resources.Add(StyleSheet.FromString("label { margin-left: 1; }"));
			Assert.Equal(new Thickness(1, 10, 10, 10), label.Margin);

			label.Margin = new Thickness(99);
			implicitStyle.BasedOn = MarginStyle(20);
			Assert.Equal(new Thickness(99), label.Margin);
			label.ClearValue(View.MarginProperty);
			Assert.Equal(new Thickness(1, 20, 20, 20), label.Margin);
		}

		[Fact]
		public void RemovingTransformClassRestoresDefaultRotation()
		{
			var label = new Label { StyleClass = ["tilted"] };
			CreatePage(".tilted { transform: rotate(45); }", label);
			Assert.Equal(45, label.Rotation);

			label.StyleClass = [];
			Assert.Equal(0, label.Rotation);
		}

		[Fact]
		public void TransformRuleRemovalRestoresUnderlyingProperties()
		{
			var label = new Label { StyleClass = ["keep", "tilted"], TranslationY = 100 };
			var page = CreatePage(".keep { rotate: 45; } .tilted { transform: rotate(45) translate(20,30); }", label);
			Assert.Equal(20, label.TranslationX);
			Assert.Equal(100, label.TranslationY);

			label.StyleClass = ["keep"];
			Assert.Equal(45, label.Rotation);
			Assert.Equal(0, label.TranslationX);
			Assert.Equal(100, label.TranslationY);

			label.StyleClass = ["keep", "tilted"];
			page.Content = null;
			Assert.Equal(0, label.Rotation);
			Assert.Equal(0, label.TranslationX);
			Assert.Equal(100, label.TranslationY);
		}

		[Fact]
		public void RemovingTransformOriginRevealsIndependentAnchorValues()
		{
			var label = new Label { StyleClass = ["origin"], AnchorY = 0.7 };
			CreatePage("label { -maui-anchor-x: 0.2; -maui-anchor-y: 0.3; } .origin { transform-origin: 0,0; }", label);
			Assert.Equal(0, label.AnchorX);
			Assert.Equal(0.7, label.AnchorY);
			Assert.False(label.IsSet(VisualElement.TransformOriginProperty));

			label.ClearValue(VisualElement.AnchorYProperty);
			Assert.Equal(0, label.AnchorY);
			label.StyleClass = [];
			Assert.Equal(0.2, label.AnchorX);
			Assert.Equal(0.3, label.AnchorY);
		}

		[Theory]
		[InlineData("scale(bogus)")]
		[InlineData("scale(1,2,3)")]
		[InlineData("scale(NaN)")]
		[InlineData("translate(20,bogus)")]
		[InlineData("translateX(bogus)")]
		[InlineData("scaleUnknown(2)")]
		[InlineData("scale(2)bogus")]
		[InlineData("translate(20,30) bogus")]
		[InlineData("translate(20,30) scale(bogus)")]
		[InlineData("rotate)45()")]
		public void InvalidTransformFallsBackWithoutRetainingAnyComponents(string invalid)
		{
			var label = new Label { StyleClass = ["bad"] };
			CreatePage($"label {{ transform: rotate(45); }} .bad {{ transform: {invalid}; }}", label);

			Assert.Equal(45, label.Rotation);
			Assert.Equal(0, label.TranslationX);
			Assert.Equal(0, label.TranslationY);
		}

		[Fact]
		public void TransformNoneRevealsIndependentCssComponent()
		{
			var label = new Label();
			CreatePage("label { rotate: 45; transform: rotate(65); } .reset { transform: none; }", label);
			Assert.Equal(65, label.Rotation);

			label.StyleClass = ["reset"];
			Assert.Equal(45, label.Rotation);
		}

		[Fact]
		public void ExplicitInheritRefreshesWhenTheParentValueChanges()
		{
			var label = new Label();
			var layout = new StackLayout { BackgroundColor = Colors.Red, Children = { label } };
			var replacement = new StackLayout { BackgroundColor = Colors.Green };
			CreatePage("label { background-color: inherit; }", new Grid { Children = { layout, replacement } });
			Assert.Equal(Colors.Red, label.BackgroundColor);

			layout.BackgroundColor = Colors.Blue;
			Assert.Equal(Colors.Blue, label.BackgroundColor);

			layout.Children.Remove(label);
			replacement.Children.Add(label);
			Assert.Equal(Colors.Green, label.BackgroundColor);
			layout.BackgroundColor = Colors.Pink;
			Assert.Equal(Colors.Green, label.BackgroundColor);
			replacement.BackgroundColor = Colors.Orange;
			Assert.Equal(Colors.Orange, label.BackgroundColor);
		}

		[Theory]
		[InlineData(0)]
		[InlineData(1)]
		[InlineData(2)]
		public void ExplicitInheritRefreshDoesNotSkipSiblingAfterChildRemoval(int earlierSiblings)
		{
			var trigger = new Label();
			var remaining = new Label();
			var layout = new StackLayout { BackgroundColor = Colors.Red };
			for (var i = 0; i < earlierSiblings; i++)
				layout.Children.Add(new Label());
			layout.Children.Add(trigger);
			layout.Children.Add(remaining);
			CreatePage("label { background-color: inherit; }", layout);
			Assert.Equal(Colors.Red, remaining.BackgroundColor);
			trigger.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(Label.BackgroundColor) && trigger.BackgroundColor == Colors.Blue)
				{
					for (var i = 0; i < Math.Max(1, earlierSiblings); i++)
						layout.Children.RemoveAt(0);
				}
			};

			layout.BackgroundColor = Colors.Blue;

			Assert.Equal(earlierSiblings == 0 ? 1 : 2, layout.Children.Count);
			Assert.Equal(Colors.Blue, remaining.BackgroundColor);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ExplicitInheritReplaysParentChangeDuringFirstApplication(bool addsLaterSheet)
		{
			var label = new Label();
			var sibling = new Label();
			var layout = new StackLayout { BackgroundColor = Colors.Red, Children = { label, sibling } };
			var inherit = StyleSheet.FromString("label { background-color: inherit; }");
			sibling.Resources.Add(inherit);
			Assert.Equal(Colors.Red, sibling.BackgroundColor);
			label.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(Label.BackgroundColor) && label.BackgroundColor == Colors.Red)
				{
					if (addsLaterSheet)
						label.Resources.Add(StyleSheet.FromString("label { background-color: green; }"));
					layout.BackgroundColor = Colors.Blue;
				}
			};

			label.Resources.Add(inherit);

			Assert.Equal(Colors.Blue, layout.BackgroundColor);
			Assert.Equal(Colors.Blue, sibling.BackgroundColor);
			Assert.Equal(addsLaterSheet ? Colors.Green : Colors.Blue, label.BackgroundColor);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ExplicitInheritBoundsMutableParentValueFeedback(bool startsWithParentWrite)
		{
			var child = new Border { StyleId = "child" };
			var parent = new Border { Content = child, StrokeDashArray = new DoubleCollection { 1, 2 } };
			var sheet = StyleSheet.FromString("#child { stroke-dasharray: inherit; }");
			if (startsWithParentWrite)
				child.Resources.Add(sheet);

			var changes = 0;
			var feedback = true;
			child.PropertyChanged += (_, e) =>
			{
				// Stop the feedback even without a replay limit so the regression fails without hanging.
				if (feedback && e.PropertyName == nameof(Border.StrokeDashArray) && ++changes < 12)
					parent.StrokeDashArray = new DoubleCollection { 1, 2 };
			};

			if (startsWithParentWrite)
				parent.StrokeDashArray = new DoubleCollection { 3, 4 };
			else
				child.Resources.Add(sheet);

			Assert.InRange(changes, 2, 11);
			Assert.Equal(new double[] { 1, 2 }, parent.StrokeDashArray);
			Assert.Equal(new double[] { 1, 2 }, child.StrokeDashArray);
			feedback = false;
			var replacement = new DoubleCollection { 5, 6 };
			parent.StrokeDashArray = replacement;
			Assert.Same(replacement, child.StrokeDashArray);
		}

		[Fact]
		public void ExplicitInheritUsesParentsEffectiveValueOverCssDeclaration()
		{
			var child = new Label { StyleId = "child" };
			var parent = new Label { StyleId = "parent", FontSize = 20 };
			parent.AddLogicalChild(child);
			CreatePage("#parent { font-size: 12; } #child { font-size: unset; }", parent);
			Assert.Equal(20, child.FontSize);

			parent.FontSize = 24;
			Assert.Equal(24, child.FontSize);
		}

		[Theory]
		[InlineData("inherit")]
		[InlineData("unset")]
		[InlineData("revert")]
		public void ExplicitInheritanceFlowsToGrandchildren(string keyword)
		{
			var leaf = new Label();
			var middle = new Label { StyleId = "middle" };
			var outer = new Label { FontSize = 20 };
			outer.AddLogicalChild(middle);
			middle.AddLogicalChild(leaf);
			CreatePage($"#middle {{ font-size: {keyword}; }}", outer);

			Assert.Equal(20, middle.FontSize);
			Assert.Equal(20, leaf.FontSize);

			outer.FontSize = 24;
			Assert.Equal(24, middle.FontSize);
			Assert.Equal(24, leaf.FontSize);
		}

		[Theory]
		[InlineData("inherit", 20)]
		[InlineData("inherit; font-size: 15", 15)]
		public void ExplicitInheritanceCrossesAnElementWithoutTheProperty(string value, double expected)
		{
			var leaf = new Label();
			var middle = new Label { StyleId = "middle" };
			var outer = new Label { FontSize = 20 };
			outer.AddLogicalChild(middle);
			middle.AddLogicalChild(new StackLayout { Children = { leaf } });
			CreatePage($"#middle {{ font-size: {value}; }}", outer);

			Assert.Equal(expected, middle.FontSize);
			Assert.Equal(expected, leaf.FontSize);
			outer.FontSize = 24;
			Assert.Equal(expected == 20 ? 24 : 15, leaf.FontSize);
		}

		[Theory]
		[InlineData("inherit")]
		[InlineData("unset")]
		[InlineData("revert")]
		public void ContainerWithoutFontSizePassesExplicitInheritanceToChildren(string keyword)
		{
			var child = new Label();
			var container = new StackLayout { Children = { child } };
			var parent = new Label { StyleId = "parent", FontSize = 20 };
			parent.AddLogicalChild(container);
			CreatePage($"#parent {{ font-size: 15; }} stacklayout {{ font-size: {keyword}; }}", parent);

			Assert.Equal(20, child.FontSize);
			parent.FontSize = 24;
			Assert.Equal(24, child.FontSize);
		}

		[Fact]
		public void ContainerWithoutFontStyleTracksParentWithoutInheritingLocalBoldAsStyle()
		{
			var child = new Label();
			var container = new StackLayout { Children = { child } };
			var parent = new Label { FontAttributes = FontAttributes.Bold | FontAttributes.Italic };
			parent.AddLogicalChild(container);
			CreatePage("stacklayout { font-style: inherit; }", parent);

			Assert.Equal(FontAttributes.Italic, child.FontAttributes);
			parent.FontAttributes = FontAttributes.Bold;
			Assert.Equal(FontAttributes.None, child.FontAttributes);
		}

		[Theory]
		[InlineData("", FontAttributes.Bold | FontAttributes.Italic)]
		[InlineData("font-weight: normal;", FontAttributes.Italic)]
		public void ExplicitFontStyleInheritancePreservesCssFontComponents(string weight, FontAttributes expected)
		{
			var leaf = new Label();
			var middle = new Label { StyleId = "middle" };
			var outer = new Label { StyleId = "outer" };
			outer.AddLogicalChild(middle);
			middle.AddLogicalChild(leaf);
			CreatePage($"#outer {{ font-style: Bold, Italic; {weight} }} #middle {{ font-style: inherit; }}", outer);

			Assert.Equal(expected, middle.FontAttributes);
			Assert.Equal(expected, leaf.FontAttributes);
		}

		[Theory]
		[InlineData("label/**/.primary", true)]
		[InlineData("label /**/.primary", false)]
		[InlineData("label/**/ .primary", false)]
		public void SelectorCommentsPreserveWhitespaceBoundaries(string selector, bool matches)
		{
			var label = new Label { StyleClass = ["primary"] };
			CreatePage($"{selector} {{ opacity: 0.5; }}", label);
			Assert.Equal(matches ? 0.5 : 1, label.Opacity);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void SelectorCommentRemovalDoesNotCreateAnotherComment(bool compiled)
		{
			const string css = "label//**/*#missing { opacity: 0.5; }";
			var label = new Label();
			var page = new ContentPage { Content = label };
			if (compiled)
			{
				var rule = Assert.Single(CssSheetParser.Parse(css).Rules);
				page.Resources.Add(StyleSheet.CreateCompiledEnhancedCss(
					[new CompiledCssRule(rule.Selector, rule.Declarations.ToArray())], css));
			}
			else
				page.Resources.Add(StyleSheet.FromString(css));

			Assert.Equal(1, label.Opacity);
		}

		[Theory]
		[InlineData("""[id="/* literal */target"]""", "/* literal */target", 0.5)]
		[InlineData("""[id="/* literal */target"]""", "target", 1)]
		public void QuotedAttributeSelectorsPreserveCommentText(string selector, string id, double opacity)
		{
			var label = new Label { StyleId = id };
			CreatePage($"{selector} {{ opacity: 0.5; }}", label);
			Assert.Equal(opacity, label.Opacity);
		}

		[Theory]
		[InlineData("""[id="/* literal */quoted\"target"]""", """/* literal */quoted"target""", 0.5)]
		[InlineData("""[id="a\"b"]""", """a\"b""", 1)]
		[InlineData("""[id='a\'b']""", "a'b", 0.5)]
		[InlineData("""[id="a\'b"]""", "a'b", 0.5)]
		[InlineData("""[id='a\"b']""", """a"b""", 0.5)]
		[InlineData("""[id="a\\b"]""", """a\b""", 0.5)]
		public void QuotedAttributeSelectorsDecodeEscapes(string selector, string id, double opacity)
		{
			var label = new Label { StyleId = id };
			CreatePage($"{selector} {{ opacity: 0.5; }}", label);
			Assert.Equal(opacity, label.Opacity);
		}

		[Fact]
		public void EnhancedSelectorsAreBoundedWithoutDroppingLaterRules()
		{
			var limit = Selector.MaxEnhancedSelectorSteps;
			var atLimit = string.Concat(System.Linq.Enumerable.Repeat(".example", limit));
			var label = new Label { StyleClass = ["example"] };
			CreatePage($"{atLimit} {{ opacity: 0.5; }} {atLimit}.example {{ opacity: 0.25; }} label {{ color: red; }}", label);
			Assert.Equal(0.5, label.Opacity);
			Assert.Equal(Colors.Red, label.TextColor);
		}

		[Theory]
		[InlineData(2, 1, true)]
		[InlineData(32, 1, true)]
		[InlineData(33, 1, false)]
		// The type and both :not() steps count toward the same 256-step budget as the inner classes.
		[InlineData(2, 253, true)]
		[InlineData(2, 254, false)]
		public void NestedNegationLimitsPreserveLaterRules(int depth, int classCount, bool accepted)
		{
			var innerClass = depth % 2 == 0 ? ".example" : ".excluded";
			var selector = "label" + string.Concat(System.Linq.Enumerable.Repeat(":not(", depth))
				+ string.Concat(System.Linq.Enumerable.Repeat(innerClass, classCount)) + new string(')', depth);
			var label = new Label { StyleClass = ["example"] };
			CreatePage($"{selector} {{ opacity: 0.5; }} label {{ color: red; }}", label);

			Assert.Equal(accepted ? 0.5 : 1, label.Opacity);
			Assert.Equal(Colors.Red, label.TextColor);
		}

		[Theory]
		[InlineData(1024, "green")]
		[InlineData(500, "green")]
		public void RulesAfterAMediaRuleWinBySourceOrder(int width, string expected)
		{
			var label = new Label();
			CreateWindow("label { color: red; } @media (min-width: 768px) { label { color: blue; } } label { color: green; }", label, width);
			Assert.Equal(Color.Parse(expected), label.TextColor);
		}

		[Fact]
		public void MediaRuleAfterOrdinaryRulesWinsWhileItMatches()
		{
			var label = new Label();
			var (window, _) = CreateWindow("label { color: red; } @media (min-width: 768px) { label { color: blue; } }", label);
			Assert.Equal(Colors.Blue, label.TextColor);

			((IWindow)window).FrameChanged(new Rect(0, 0, 500, 768));
			Assert.Equal(Colors.Red, label.TextColor);
		}

		[Fact]
		public void PartialRestyleDuringSizeChangedDoesNotHideMediaTransition()
		{
			var first = new Label();
			var second = new Label();
			var (window, _) = CreateWindow("@media (min-width: 768px) { label { opacity: 0.5; } }",
				new StackLayout { Children = { first, second } }, width: 500);
			window.SizeChanged += (_, _) => first.StyleClass = ["changed"];

			((IWindow)window).FrameChanged(new Rect(0, 0, 1024, 768));
			Assert.Equal(0.5, first.Opacity);
			Assert.Equal(0.5, second.Opacity);

			((IWindow)window).FrameChanged(new Rect(0, 0, 500, 768));
			Assert.Equal(1, second.Opacity);
		}

		[Fact]
		public void PartialRestyleIsReconciledWhenSizeChangedRestoresTheOriginalWidth()
		{
			var label = new Label();
			var (window, _) = CreateWindow("@media (min-width: 768px) { label { opacity: 0.5; } }",
				label, width: 500);
			window.SizeChanged += (_, _) =>
			{
				if (window.Width == 1024)
				{
					label.StyleClass = ["changed"];
					Assert.Equal(0.5, label.Opacity);
					window.Width = 500;
				}
			};

			((IWindow)window).FrameChanged(new Rect(0, 0, 1024, 768));

			Assert.Equal(1, label.Opacity);
		}

		[Theory]
		[InlineData("width", false, false)]
		[InlineData("width", true, false)]
		[InlineData("height", false, false)]
		[InlineData("height", true, false)]
		[InlineData("width", false, true)]
		public void WindowMediaRefreshBoundsRepeatingSizeChanges(string dimension, bool fromHandler, bool echoFrame)
		{
			bool isWidth = dimension == "width";
			var label = new Label();
			var (window, _) = CreateWindow($"@media (min-{dimension}: 768px) {{ label {{ opacity: 0.5; }} }}",
				label, width: 500, height: 500);
			Assert.Equal(1, label.Opacity);
			if (echoFrame)
			{
				window.SizeChanged += (_, _) =>
				{
					if (window.Height != window.Width)
						((IWindow)window).FrameChanged(new Rect(0, 0, window.Width, window.Width));
				};
			}

			Resize(1024);
			Assert.Equal(0.5, label.Opacity);
			Resize(500);
			Assert.Equal(1, label.Opacity);

			var changes = 0;
			// Stop the feedback in the fixture too, so the unfixed cascade returns and fails.
			label.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(Label.Opacity) && ++changes <= 12)
					SetSize(label.Opacity == 0.5 ? 500 : 1024);
			};

			Resize(1024);
			Assert.InRange(changes, 2, 5);

			void Resize(double size)
			{
				if (fromHandler)
					((IWindow)window).FrameChanged(new Rect(0, 0, isWidth ? size : 500, isWidth ? 500 : size));
				else
					SetSize(size);
			}

			void SetSize(double size)
			{
				if (isWidth)
					window.Width = size;
				else
					window.Height = size;
			}
		}

		[Fact]
		public void LaterSheetsWithinTheNearestScopeWin()
		{
			var label = new Label();
			var layout = new StackLayout { Children = { label } };
			layout.Resources.Add(StyleSheet.FromString("label { color: red; }"));
			layout.Resources.Add(StyleSheet.FromString("label { color: blue; }"));
			CreatePage("label { color: green; }", layout);
			Assert.Equal(Colors.Blue, label.TextColor);
		}

		[Fact]
		public void VariablesFollowSourceOrderAcrossMediaRules()
		{
			var label = new Label();
			CreateWindow(":root { --c: red; } @media (min-width: 768px) { :root { --c: blue; } } :root { --c: green; } label { color: var(--c); }", label);
			Assert.Equal(Colors.Green, label.TextColor);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void MediaOnlyCustomPropertyActivatesAndClears(bool compiled)
		{
			var label = new Label { StyleClass = ["media"] };
			var defaultColor = label.TextColor;
			var sheet = compiled ? GetGeneratedCascadeSheet() : StyleSheet.FromString(
				"@media (min-width: 768px) { :root { --c: blue; } } .media { color: var(--c); }");
			var (window, _) = CreateWindow(sheet, label, width: 500);
			Assert.Equal(defaultColor, label.TextColor);

			((IWindow)window).FrameChanged(new Rect(0, 0, 1024, 768));
			Assert.Equal(Colors.Blue, label.TextColor);

			((IWindow)window).FrameChanged(new Rect(0, 0, 500, 768));
			Assert.Equal(defaultColor, label.TextColor);
		}

		static StyleSheet GetGeneratedCascadeSheet()
		{
			// This fixture enables enhanced CSS after its assembly's module initializer ran.
			__CompiledCss_ResourceFixtures_cascade_d1a3a5e7.Register();
			return StyleSheet.FromResource("ResourceFixtures/cascade.css", typeof(EnhancedCssTests).Assembly);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void UnitLikePlaceholderIsAppliedAsText(bool compiled)
		{
			var entry = new Entry { StyleClass = ["unit-like-placeholder"] };
			var sheet = compiled ? GetGeneratedCascadeSheet() : StyleSheet.FromString(
				".unit-like-placeholder { -maui-placeholder: 20px; }");
			var page = new ContentPage { Content = entry };
			page.Resources.Add(sheet);

			Assert.Equal("20px", entry.Placeholder);
		}

		[Fact]
		public void MediaQueriesAcceptNewlinesAndCommaLists()
		{
			var first = new Label { StyleClass = ["a"] };
			var second = new Label { StyleClass = ["b"] };
			CreateWindow("""
				@media screen
				  and
				  (min-width: 768px) { .a { color: red; } }
				@media print, (max-width: 1200px) { .b { color: blue; } }
				@media not screen and (max-width: 2000px) { .b { color: green; } }
				""", new StackLayout { Children = { first, second } });
			Assert.Equal(Colors.Red, first.TextColor);
			Assert.Equal(Colors.Blue, second.TextColor);
		}

		[Theory]
		[InlineData("screen and", 1)]
		[InlineData("only", 1)]
		[InlineData("only (min-width: 1px)", 1)]
		[InlineData("not print and", 1)]
		[InlineData("screen and, print", 1)]
		[InlineData("screen and, (min-width: 1px)", 0.5)]
		[InlineData("screen", 0.5)]
		[InlineData("only screen and (min-width: 1px)", 0.5)]
		public void MediaQueryRequiresCompleteTerms(string condition, double expectedOpacity)
		{
			var label = new Label();
			CreateWindow($"@media {condition} {{ label {{ opacity: 0.5; }} }}", label);
			Assert.Equal(expectedOpacity, label.Opacity);
		}

		[Fact]
		public void CustomPropertiesAreScopedToTheElementsTheyAreDeclaredOn()
		{
			var inA = new Label();
			var inB = new Label();
			var outside = new Label();
			CreatePage(".a { --c: red; } .b { --c: blue; } label { color: var(--c); }", new StackLayout
			{
				Children =
				{
					new StackLayout { StyleClass = ["a"], Children = { inA } },
					new StackLayout { StyleClass = ["b"], Children = { inB } },
					outside,
				}
			});

			Assert.Equal(Colors.Red, inA.TextColor);
			Assert.Equal(Colors.Blue, inB.TextColor);
			Assert.Equal(Label.TextColorProperty.DefaultValue, outside.TextColor);
		}

		[Fact]
		public void RootMatchesTheElementThatDeclaresTheStyleSheet()
		{
			var label = new Label();
			var page = CreatePage(":root { --c: red; } label { color: var(--c); }", label);
			var window = new Window(new NavigationPage(page));
			Assert.Equal(Colors.Red, label.TextColor);
			Assert.Same(window, page.Window);
		}

		[Fact]
		public void DescendantsInheritTheComputedValueOfACustomProperty()
		{
			var label = new Label();
			CreatePage(".outer { --size: 10; --a: var(--size); } .inner { --size: 20; } label { font-size: var(--a); }",
				new StackLayout { StyleClass = ["outer"], Children = { new StackLayout { StyleClass = ["inner"], Children = { label } } } });
			Assert.Equal(10, label.FontSize);
		}

		[Theory]
		[InlineData(true, 12)]
		[InlineData(false, 4)]
		public void RevertedCustomPropertyUsesInheritedValueOrFallback(bool inherited, double expected)
		{
			var label = new Label();
			var layout = new StackLayout { StyleClass = ["inner"], Children = { label } };
			var parent = new StackLayout { StyleClass = inherited ? ["outer"] : [], Children = { layout } };
			CreatePage(".outer { --gap: 12px; } .inner { --gap: 8px; --gap: revert; } label { padding: var(--gap, 4px); }", parent);
			Assert.Equal(new Thickness(expected), label.Padding);
		}

		[Theory]
		[InlineData("--a: var(--a, red);")]
		[InlineData("--a: var(--b, red); --b: var(--a, green);")]
		[InlineData("--base: red; --a: var(--base, var(--a));")]
		[InlineData("--base: red; --a: var(--base, var(--b)); --b: var(--base, var(--a));")]
		public void CyclicDefinitionsDoNotUseTheirOwnFallback(string definitions)
		{
			var direct = new Label { StyleClass = ["direct"] };
			var dependent = new Label { StyleClass = ["dependent"] };
			CreatePage($":root {{ {definitions} --accent: var(--a, blue); }} .direct {{ color: var(--a, green); }} .dependent {{ color: var(--accent); }}",
				new StackLayout { Children = { direct, dependent } });
			Assert.Equal(Colors.Green, direct.TextColor);
			Assert.Equal(Colors.Blue, dependent.TextColor);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void CalcAcceptsACalculationFromACustomProperty(bool compiled)
		{
			var label = new Label { StyleClass = ["nested"] };
			var sheet = compiled ? GetGeneratedCascadeSheet() : StyleSheet.FromString(
				":root { --space: calc(1rem + 4px); } .nested { padding: calc(var(--space) / 2); }");
			var page = new ContentPage { Content = label };
			page.Resources.Add(sheet);
			Assert.Equal(new Thickness(10), label.Padding);
		}

		[Fact]
		public void AcyclicVariableExpansionRespectsWorkBudget()
		{
			var variables = new Dictionary<string, string> { ["--v0"] = "x" };
			for (var i = 1; i <= 15; i++)
				variables[$"--v{i}"] = $"var(--v{i - 1})var(--v{i - 1})";

			Assert.Equal(new string('x', 8), CssVariableResolver.Resolve("var(--v3)", variables));
			Assert.Null(CssVariableResolver.Resolve("var(--v15)", variables));
		}

		[Fact]
		public void AcyclicVariableExpansionRespectsLengthBudget()
		{
			var chunk = new string('x', 33 * 1024);
			var variables = new Dictionary<string, string> { ["--chunk"] = chunk };

			Assert.Equal(chunk, CssVariableResolver.Resolve("var(--chunk)", variables));
			Assert.Null(CssVariableResolver.Resolve("var(--chunk)var(--chunk)", variables));
		}

		[Theory]
		[InlineData(32, "red")]
		[InlineData(33, null)]
		public void MissingVariableFallbackRespectsDepthBudget(int depth, string expected)
		{
			var value = "red";
			for (var i = 0; i < depth; i++)
				value = $"var(--missing, {value})";

			Assert.Equal(expected, CssVariableResolver.Resolve(value, new Dictionary<string, string>()));
		}

		[Fact]
		public void QuotedTextInAnUnusedVariableFallbackIsNotACycle()
		{
			var label = new Label();
			CreatePage("label { --base: red; --a: var(--base, 'var(--a)'); color: var(--a, blue); }", label);
			Assert.Equal(Colors.Red, label.TextColor);
		}

		[Theory]
		[InlineData("""label { font-family: "var(--missing)"; }""", "var(--missing)")]
		[InlineData("""label { --family: 'var(--family)'; font-family: var(--family); }""", "var(--family)")]
		[InlineData("""label { font-family: var(--missing, "literal ), var(--missing)"); }""", "literal ), var(--missing)")]
		public void VariableSubstitutionPreservesQuotedLiterals(string css, string family)
		{
			var label = new Label();
			CreatePage(css, label);
			Assert.Equal(family, label.FontFamily);
		}

		[Theory]
		[InlineData("""font-family: "A\"B, C", fallback;""", """A"B, C""")]
		[InlineData("""font: 16 'A\'B', fallback;""", "A'B")]
		[InlineData("""font-family: "A\\", fallback;""", "A\\")]
		public void QuotedFontFamilyHonorsEscapes(string declaration, string expected)
		{
			var label = new Label();
			CreatePage($"label {{ {declaration} }}", label);

			Assert.Equal(expected, label.FontFamily);
		}

		[Fact]
		public void CustomPropertiesFollowClassChanges()
		{
			var label = new Label();
			var layout = new StackLayout { StyleClass = ["a"], Children = { label } };
			CreatePage(".a { --c: red; } .b { --c: blue; } label { color: var(--c); }", layout);
			Assert.Equal(Colors.Red, label.TextColor);

			layout.StyleClass = ["b"];
			Assert.Equal(Colors.Blue, label.TextColor);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ClassChangeReplacesTheValuesOfRulesThatNoLongerMatch(bool removeWithNull)
		{
			var label = new Label { StyleClass = ["b"] };
			CreatePage(".a { color: red; } .b { color: blue; }", label);
			Assert.Equal(Colors.Blue, label.TextColor);

			label.StyleClass = ["a"];
			Assert.Equal(Colors.Red, label.TextColor);

			label.StyleClass = removeWithNull ? null : [];
			Assert.Equal(Label.TextColorProperty.DefaultValue, label.TextColor);
		}

		[Theory]
		[InlineData("button:disabled.primary")]
		[InlineData(".primary:disabled")]
		[InlineData("label, .primary:disabled")]
		[InlineData(":disabled")]
		public void PseudoClassesMatchAnywhereInTheSelector(string selector)
		{
			var button = new Button { StyleClass = ["primary"], IsEnabled = false };
			CreatePage($"{selector} {{ opacity: 0.5; }}", button);
			Assert.Equal(0.5, button.Opacity);

			button.IsEnabled = true;
			Assert.Equal(1, button.Opacity);
		}

		[Fact]
		public void NegatedPseudoClassesFollowTheState()
		{
			var button = new Button();
			CreatePage("button:not(:disabled) { background-color: red; }", button);
			Assert.Equal(Colors.Red, button.BackgroundColor);

			button.IsEnabled = false;
			Assert.Null(button.BackgroundColor);

			button.IsEnabled = true;
			Assert.Equal(Colors.Red, button.BackgroundColor);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void DescendantStylesheetFollowsAncestorState(bool attachStylesheetLast)
		{
			var label = new Label { IsEnabled = false };
			var sheet = StyleSheet.FromString("stacklayout:disabled label { opacity: 0.5; }");
			if (!attachStylesheetLast)
				label.Resources.Add(sheet);
			var container = new Grid { Children = { label } };
			var layout = new StackLayout { Children = { container } };
			if (attachStylesheetLast)
				label.Resources.Add(sheet);
			Assert.Equal(1, label.Opacity);

			layout.IsEnabled = false;
			Assert.Equal(0.5, label.Opacity);

			layout.IsEnabled = true;
			Assert.False(label.IsEnabled);
			Assert.Equal(1, label.Opacity);

			var newParent = new StackLayout { IsEnabled = false };
			layout.Children.Remove(container);
			newParent.Children.Add(container);
			Assert.Equal(0.5, label.Opacity);

			newParent.IsEnabled = true;
			Assert.Equal(1, label.Opacity);
		}

		[Fact]
		public void DescendantStylesheetReplaysAncestorStateChangedDuringFirstApplication()
		{
			var label = new Label { IsEnabled = false };
			var layout = new StackLayout { Children = { new Grid { Children = { label } } } };
			label.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(Label.Opacity) && label.Opacity == 0.5)
					layout.IsEnabled = false;
			};

			label.Resources.Add(StyleSheet.FromString("label { opacity: 0.5; } stacklayout:disabled label { opacity: 0.2; }"));

			Assert.False(layout.IsEnabled);
			Assert.False(label.IsEnabled);
			Assert.Equal(0.2, label.Opacity);
		}

		[Fact]
		public void DescendantStylesheetBoundsOscillatingAncestorStateChanges()
		{
			var label = new Label { IsEnabled = false };
			var layout = new StackLayout { Children = { label } };
			var opacityChanges = 0;
			label.PropertyChanged += (_, e) =>
			{
				// Stop one notification past the replay limit so an unbounded implementation fails without hanging.
				if (e.PropertyName == nameof(Label.Opacity) && ++opacityChanges < 6)
					layout.IsEnabled = !layout.IsEnabled;
			};

			label.Resources.Add(StyleSheet.FromString("stacklayout:enabled label { opacity: 0.5; } stacklayout:disabled label { opacity: 0.2; }"));

			Assert.Equal(5, opacityChanges);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void ProgrammaticAncestorIsEnabledChangeBoundsCssFeedback(bool useDescendantStylesheet)
		{
			var label = new Label();
			var layout = new StackLayout { Children = { new Grid { Children = { label } } } };
			var scope = useDescendantStylesheet ? (VisualElement)label : layout;
			scope.Resources.Add(StyleSheet.FromString("label:enabled { opacity: 0.5; } label:disabled { opacity: 0.2; }"));
			Assert.Equal(0.5, label.Opacity);

			var opacityChanges = 0;
			void ToggleAncestor(object sender, System.ComponentModel.PropertyChangedEventArgs e)
			{
				// Stop past the replay limit so the regression fails without hanging.
				if (e.PropertyName == nameof(Label.Opacity) && ++opacityChanges < 6)
					layout.IsEnabled = label.Opacity == 0.2;
			}

			label.PropertyChanged += ToggleAncestor;
			layout.IsEnabled = false;
			Assert.Equal(5, opacityChanges);
			label.PropertyChanged -= ToggleAncestor;

			layout.IsEnabled = false;
			Assert.False(label.IsEnabled);
			Assert.Equal(0.2, label.Opacity);
			layout.IsEnabled = true;
			Assert.True(label.IsEnabled);
			Assert.Equal(0.5, label.Opacity);
		}

		[Fact]
		public void PseudoClassValuesUseInitialAndInheritLikeOtherRules()
		{
			var button = new Button();
			var layout = new StackLayout { Children = { button } };
			CreatePage("stacklayout { background-color: blue; } button { background-color: red; } button:disabled { background-color: inherit; } button:focus { background-color: initial; }", layout);
			Assert.Equal(Colors.Red, button.BackgroundColor);

			button.IsEnabled = false;
			Assert.Equal(Colors.Blue, button.BackgroundColor);

			button.IsEnabled = true;
			button.SetValue(VisualElement.IsFocusedPropertyKey, true);
			Assert.Null(button.BackgroundColor);
		}

		[Fact]
		public void IndependentlyLoadedSheetsDoNotShareMutableBrushes()
		{
			const string css = "label { background: red; }";
			var first = new Label();
			var second = new Label();
			CreatePage(css, first);
			CreatePage(css, second);

			Assert.IsType<SolidColorBrush>(first.Background).Color = Colors.Blue;
			Assert.Equal(Colors.Red, Assert.IsType<SolidColorBrush>(second.Background).Color);

			var third = new Label();
			CreatePage(css, third);
			Assert.Equal(Colors.Red, Assert.IsType<SolidColorBrush>(third.Background).Color);
		}

		[Fact]
		public void FirstChildIsReevaluatedWhenSiblingsChange()
		{
			var first = new Label();
			var layout = new StackLayout { Children = { first } };
			CreatePage("label:first-child { color: red; }", layout);
			Assert.Equal(Colors.Red, first.TextColor);

			var inserted = new Label();
			layout.Children.Insert(0, inserted);
			Assert.Equal(Colors.Red, inserted.TextColor);
			Assert.Equal(Label.TextColorProperty.DefaultValue, first.TextColor);
		}

		[Fact]
		public void FirstChildInItsOwnStylesheetIsReevaluatedWhenSiblingsChange()
		{
			var label = new Label();
			label.Resources.Add(StyleSheet.FromString("label:first-child { opacity: 0.5; }"));
			var layout = new StackLayout { Children = { label } };
			Assert.Equal(0.5, label.Opacity);

			layout.Children.Insert(0, new Label());
			Assert.Equal(1, label.Opacity);

			layout.Children.RemoveAt(0);
			Assert.Equal(0.5, label.Opacity);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void FirstChildIsReevaluatedAfterInsertionDuringFirstScopedWalk(bool matchAncestor)
		{
			var label = new Label();
			View first = matchAncestor ? new StackLayout { Children = { label } } : label;
			var layout = new StackLayout { Children = { first } };
			var inserted = new Label();
			label.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(Label.Opacity) && label.Opacity == 0.5 && inserted.Parent == null)
					layout.Children.Insert(0, inserted);
			};

			var selector = matchAncestor ? "stacklayout:first-child > label" : "label:first-child";
			label.Resources.Add(StyleSheet.FromString($"{selector} {{ opacity: 0.5; }}"));

			Assert.Same(inserted, layout.Children[0]);
			Assert.Same(first, layout.Children[1]);
			Assert.Equal(1, label.Opacity);
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public void RemovingChildDuringCssCallbackDoesNotSkipSibling(bool removeEarlierSibling)
		{
			var removed = new Label();
			var trigger = removeEarlierSibling ? new Label() : removed;
			var remaining = new Label();
			var layout = new StackLayout { Children = { removed } };
			if (removeEarlierSibling)
				layout.Children.Add(trigger);
			layout.Children.Add(remaining);
			var page = new ContentPage { Content = layout };
			trigger.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(Label.Opacity) && trigger.Opacity == 0.5)
					layout.Children.Remove(removed);
			};

			page.Resources.Add(StyleSheet.FromString("label { opacity: 0.5; color: red; }"));

			Assert.Null(removed.Parent);
			Assert.Equal(0.5, remaining.Opacity);
			Assert.Equal(Colors.Red, remaining.TextColor);
		}

		[Fact]
		public void FirstChildBoundsOscillatingChildListCallbacks()
		{
			var label = new Label { StyleId = "target" };
			var layout = new StackLayout { Children = { label } };
			var sibling = new Label();
			var changes = 0;
			void ToggleSibling(object sender, System.ComponentModel.PropertyChangedEventArgs e)
			{
				// Stop on an unfixed build so the assertion fails rather than hanging.
				if (e.PropertyName != nameof(Label.Opacity) || ++changes >= 12)
					return;
				if (label.Opacity == 0.5)
					layout.Children.Insert(0, sibling);
				else
					layout.Children.Remove(sibling);
			}
			label.PropertyChanged += ToggleSibling;

			layout.Resources.Add(StyleSheet.FromString("#target:first-child { opacity: 0.5; }"));

			Assert.InRange(changes, 2, 11);
			label.PropertyChanged -= ToggleSibling;
			if (sibling.Parent == null)
				layout.Children.Insert(0, sibling);
			Assert.Equal(1, label.Opacity);
			layout.Children.Remove(sibling);
			Assert.Equal(0.5, label.Opacity);
		}

		[Fact]
		public void ParentChangesDuringCssCallbacksHaveBoundedReplays()
		{
			var label = new Label();
			var first = new StackLayout { StyleId = "first", Children = { label } };
			var second = new StackLayout();
			var root = new StackLayout { Children = { first, second } };
			var changes = 0;
			void ToggleParent(object sender, System.ComponentModel.PropertyChangedEventArgs e)
			{
				if (e.PropertyName != nameof(Label.Opacity) || ++changes >= 12 || label.Parent is not StackLayout current)
					return;
				current.Children.Remove(label);
				(ReferenceEquals(current, first) ? second : first).Children.Add(label);
			}
			label.PropertyChanged += ToggleParent;

			root.Resources.Add(StyleSheet.FromString("#first > label { opacity: 0.5; }"));

			Assert.InRange(changes, 2, 11);
			label.PropertyChanged -= ToggleParent;
			((StackLayout)label.Parent).Children.Remove(label);
			second.Children.Add(label);
			Assert.Equal(1, label.Opacity);
		}

		[Theory]
		[InlineData("+", false)]
		[InlineData("+", true)]
		[InlineData("~", false)]
		[InlineData("~", true)]
		public void SiblingSelectorsFollowClassChanges(string combinator, bool descendantScope)
		{
			var first = new Label();
			var target = new Label();
			var branch = new StackLayout { Children = { target } };
			var layout = new StackLayout { Children = { first, branch } };
			if (combinator == "~")
				layout.Children.Insert(1, new BoxView());
			var css = $"label[class~=on] {combinator} stacklayout label {{ opacity: 0.5; }}";
			if (descendantScope)
				target.Resources.Add(StyleSheet.FromString(css));
			else
				CreatePage(css, layout);

			Assert.Equal(1, target.Opacity);
			first.StyleClass = ["on"];
			Assert.Equal(0.5, target.Opacity);
			first.StyleClass = null;
			Assert.Equal(1, target.Opacity);
		}

		[Fact]
		public void SiblingClassChangeDuringFirstScopedWalkIsReplayed()
		{
			var first = new Label { StyleClass = ["on"] };
			var target = new Label();
			var layout = new StackLayout { Children = { first, target } };
			var sawStyledOpacity = false;
			target.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(Label.Opacity) && target.Opacity == 0.5)
				{
					sawStyledOpacity = true;
					first.StyleClass = null;
				}
			};

			target.Resources.Add(StyleSheet.FromString(".on + label { opacity: 0.5; }"));

			Assert.True(sawStyledOpacity);
			Assert.Equal(1, target.Opacity);
			GC.KeepAlive(layout);
		}

		[Fact]
		public void DescendantStylesheetFollowsAnAncestorsPosition()
		{
			var label = new Label();
			label.Resources.Add(StyleSheet.FromString(".inner:first-child > label { opacity: 0.5; }"));
			var inner = new StackLayout { StyleClass = ["inner"], Children = { label } };
			var outer = new StackLayout { Children = { inner } };
			Assert.Equal(0.5, label.Opacity);

			outer.Children.Insert(0, new StackLayout());
			Assert.Equal(1, label.Opacity);

			outer.Children.RemoveAt(0);
			Assert.Equal(0.5, label.Opacity);
		}

		[Fact]
		public void ImportantWinsOverSpecificity()
		{
			var label = new Label { StyleId = "x" };
			CreatePage("#x { color: blue; } label { color: red !important; }", label);
			Assert.Equal(Colors.Red, label.TextColor);
		}

		[Fact]
		public void ResolvedVariablePreservesImportanceOverHigherSpecificity()
		{
			var label = new Label { StyleId = "title", StyleClass = ["title"] };
			CreatePage(":root { --accent: red; } .title { color: var(--accent) !important; } #title { color: blue; }", label);
			Assert.Equal(Colors.Red, label.TextColor);
		}

		[Fact]
		public void SelectorSpecificityBreaksTiesBetweenImportantDeclarations()
		{
			var label = new Label { StyleId = "x" };
			CreatePage("#x { color: red !important; } label { color: blue !important; }", label);
			Assert.Equal(Colors.Red, label.TextColor);
		}

		[Fact]
		public void LocalValuesStillWinOverCss()
		{
			var label = new Label { TextColor = Colors.Pink };
			CreatePage("label { color: red !important; }", label);
			Assert.Equal(Colors.Pink, label.TextColor);
		}

		[Fact]
		public void UniversalRuleRemovalRestoresImplicitStyle()
		{
			var style = new Controls.Style(typeof(Label));
			style.Setters.Add(new Setter { Property = VisualElement.OpacityProperty, Value = 0.8 });
			Application.Current.Resources.Add(style);
			var label = new Label();
			var (window, _) = CreateWindow("@media (max-width: 600px) { * { opacity: 0.5; } }", label, width: 500);
			Assert.Equal(0.5, label.Opacity);

			((IWindow)window).FrameChanged(new Rect(0, 0, 1024, 768));
			Assert.Equal(0.8, label.Opacity);
		}

		[Fact]
		public void InvalidValuesAreIgnoredForTheNextDeclaration()
		{
			var label = new Label();
			CreatePage("label { font-size: 12; } label { font-size: bogus; }", label);
			Assert.Equal(12, label.FontSize);
		}

		[Fact]
		public void ValuesRejectedByBindablePropertyValidationFallBackToTheNextDeclaration()
		{
			var label = new Label { StyleClass = ["bad"] };
			CreatePage("label { flex-grow: 2; } .bad { flex-grow: -1; }",
				new FlexLayout { Children = { label } });

			Assert.Equal(2f, FlexLayout.GetGrow(label));
		}

		[Theory]
		[InlineData("")]
		[InlineData("label { font-size: inherit; }")]
		public void InheritedValuesFallBackToTheNextValidDeclaration(string childRule)
		{
			var label = new Label();
			CreatePage("stacklayout { font-size: 12; font-size: not-a-size; } " + childRule,
				new StackLayout { Children = { label } });
			Assert.Equal(12, label.FontSize);
		}

		[Fact]
		public void InvalidNearerDeclarationsFallBackAcrossAncestors()
		{
			var label = new Label();
			var inner = new StackLayout { StyleClass = ["inner"], Children = { label } };
			var outer = new StackLayout { StyleClass = ["outer"], Children = { inner } };
			CreatePage(".outer { font-size: 12; } .inner { font-size: bogus; font-size: inherit; font-size: also-bogus; } label { font-size: invalid; }", outer);

			Assert.Equal(12, label.FontSize);
		}

		[Fact]
		public void LastDeclarationWithoutSemicolonIsApplied()
		{
			var label = new Label();
			CreatePage("label { color: red }", label);
			Assert.Equal(Colors.Red, label.TextColor);
		}

		[Fact]
		public void UnterminatedQuotedEscapeDoesNotDiscardEarlierRules()
		{
			var label = new Label();
			CreatePage("label { color: red; } label { font-family: \"unfinished\\", label);
			Assert.Equal(Colors.Red, label.TextColor);
		}

		[Theory]
		[InlineData("700 16px Arial", FontAttributes.Bold, 16, "Arial")]
		[InlineData("700 italic 16px Arial", FontAttributes.Bold | FontAttributes.Italic, 16, "Arial")]
		[InlineData("700 small-caps oblique 16 Arial", FontAttributes.Bold | FontAttributes.Italic, 16, "Arial")]
		[InlineData("bolder 16 Arial", FontAttributes.Bold, 16, "Arial")]
		[InlineData("italic 600 1rem/1.5 \"Open Sans\", sans-serif", FontAttributes.Bold | FontAttributes.Italic, 16, "Open Sans")]
		[InlineData("16px 'My  Font', sans-serif", FontAttributes.None, 16, "My  Font")]
		[InlineData("16px \"My\\\"  Font\", sans-serif", FontAttributes.None, 16, "My\"  Font")]
		[InlineData("400 20 Arial", FontAttributes.None, 20, "Arial")]
		[InlineData("12 Arial", FontAttributes.None, 12, "Arial")]
		[InlineData("16 Italic Works", FontAttributes.None, 16, "Italic Works")]
		[InlineData("calc(32px / 2) Arial", FontAttributes.None, 16, "Arial")]
		[InlineData("calc(32px / 2)/1.5 Arial", FontAttributes.None, 16, "Arial")]
		public void FontShorthandSetsWeightStyleSizeAndFamily(string font, FontAttributes attributes, double size, string family)
		{
			var label = new Label();
			CreatePage($"label {{ font: {font}; }}", label);
			Assert.Equal(attributes, label.FontAttributes);
			Assert.Equal(size, label.FontSize);
			Assert.Equal(family, label.FontFamily);
		}

		[Fact]
		public void CompiledFontShorthandRecognizesWeightBeforeStyleAfterVariableResolution()
		{
			var label = new Label();
			var page = new ContentPage { Content = label };
			page.Resources.Add(StyleSheet.CreateCompiledEnhancedCss(
				[new CompiledCssRule("label", [new("--font", "700 italic 16px Arial"), new("font", "var(--font)")])],
				"label { --font: 700 italic 16px Arial; font: var(--font); }"));

			Assert.Equal(FontAttributes.Bold | FontAttributes.Italic, label.FontAttributes);
			Assert.Equal(16, label.FontSize);
			Assert.Equal("Arial", label.FontFamily);
		}

		[Theory]
		[InlineData("calc(1px / 0)")]
		[InlineData("var(--invalid-size)")]
		[InlineData("400 calc(1px / 0)")]
		[InlineData("-1px")]
		[InlineData("NaN")]
		[InlineData("Infinity")]
		public void FontShorthandWithInvalidSizePreservesEarlierFont(string invalidFont)
		{
			var label = new Label();
			CreatePage($"label {{ --invalid-size: calc(1px / 0); font: italic 700 20/1.5 Arial; font: {invalidFont} Other; }}", label);

			Assert.Equal(20, label.FontSize);
			Assert.Equal(FontAttributes.Bold | FontAttributes.Italic, label.FontAttributes);
			Assert.Equal("Arial", label.FontFamily);
			Assert.Equal(1.5, label.LineHeight);
		}

		[Fact]
		public void FontShorthandRequiresFamilyAfterWeightBeforeStyle()
		{
			var label = new Label();
			CreatePage("label { font: italic 700 20 Arial; font: 700 italic 16px; }", label);

			Assert.Equal(20, label.FontSize);
			Assert.Equal(FontAttributes.Bold | FontAttributes.Italic, label.FontAttributes);
			Assert.Equal("Arial", label.FontFamily);
		}

		[Fact]
		public void FontInitialResetsEarlierLonghands()
		{
			var label = new Label();
			var defaults = new Label();
			CreatePage("label { font: italic 700 30 Arial; line-height: 2; font: initial; }", label);
			Assert.Equal(defaults.FontSize, label.FontSize);
			Assert.Equal(defaults.FontAttributes, label.FontAttributes);
			Assert.Equal(defaults.FontFamily, label.FontFamily);
			Assert.Equal(defaults.LineHeight, label.LineHeight);
		}

		[Theory]
		[InlineData("1rem 2px")]
		[InlineData("1rem,calc(3px - 1px)")]
		[InlineData("1rem,\t,calc(3px - 1px)")]
		public void StrokeDashArrayAcceptsCssLengths(string value)
		{
			var border = new Border();
			CreatePage($"border {{ stroke-dasharray: {value}; }}", border);
			Assert.Equal(new double[] { 16, 2 }, border.StrokeDashArray);
		}

		[Theory]
		[InlineData("16px/1.5 Arial")]
		[InlineData("16px / 1.5 Arial")]
		[InlineData("16px/ 1.5 Arial")]
		[InlineData("16px/calc(3 / 2) Arial")]
		public void FontShorthandAllowsWhitespaceAfterLineHeightSeparator(string font)
		{
			var label = new Label();
			CreatePage($"label {{ font: {font}; }}", label);
			Assert.Equal(16, label.FontSize);
			Assert.Equal(1.5, label.LineHeight);
			Assert.Equal("Arial", label.FontFamily);
		}

		[Theory]
		[InlineData("24px")]
		[InlineData("1.5em")]
		[InlineData("calc(16px + 8px)")]
		public void FontShorthandDoesNotTreatLengthLineHeightAsMultiplier(string length)
		{
			var label = new Label();
			CreatePage($"label {{ line-height: 1.5; font: 16px/{length} Arial; }}", label);

			Assert.Equal(16, label.FontSize);
			Assert.Equal(1.5, label.LineHeight);
			Assert.Equal("Arial", label.FontFamily);
		}

		[Fact]
		public void FontWithOmittedLineHeightResetsEarlierShorthand()
		{
			var label = new Label();
			CreatePage("label { font: 16px/2 Arial; } label { font: 18px Arial; }", label);
			Assert.Equal(18, label.FontSize);
			Assert.Equal(new Label().LineHeight, label.LineHeight);
		}

		[Theory]
		[InlineData("18px/normal Arial")]
		[InlineData("18px / NORMAL Arial")]
		public void FontWithNormalLineHeightResetsEarlierShorthand(string font)
		{
			var label = new Label();
			CreatePage($"label {{ font: 16px/2 Arial; font: {font}; }}", label);
			Assert.Equal(18, label.FontSize);
			Assert.Equal(new Label().LineHeight, label.LineHeight);
		}

		[Fact]
		public void FontWeightAndFontStyleCombine()
		{
			var label = new Label { StyleClass = ["bold"] };
			CreatePage("label { font-style: italic; } .bold { font-weight: 700; }", label);
			Assert.Equal(FontAttributes.Bold | FontAttributes.Italic, label.FontAttributes);

			label.StyleClass = [];
			Assert.Equal(FontAttributes.Italic, label.FontAttributes);
		}

		[Theory]
		[InlineData("bolder", FontAttributes.Bold)]
		[InlineData("bold; font-weight: lighter", FontAttributes.None)]
		public void FontWeightKeywordsMapToFontAttributes(string weight, FontAttributes expected)
		{
			var label = new Label();
			CreatePage($"label {{ font-weight: {weight}; }}", label);
			Assert.Equal(expected, label.FontAttributes);
		}

		[Theory]
		[InlineData("font-style: Bold", FontAttributes.Bold)]
		[InlineData("font-style: Bold, Italic", FontAttributes.Bold | FontAttributes.Italic)]
		[InlineData("font-style: oblique", FontAttributes.Italic)]
		[InlineData("font-style: Bold, Italic; font-weight: normal", FontAttributes.Italic)]
		[InlineData("font-weight: normal; font-style: Bold, Italic", FontAttributes.Italic)]
		[InlineData("font-style: Bold, Italic; font-style: normal", FontAttributes.None)]
		public void LegacyFontStyleFlagsCombineWithCssFontWeight(string declarations, FontAttributes expected)
		{
			var label = new Label();
			CreatePage($"label {{ {declarations}; }}", label);
			Assert.Equal(expected, label.FontAttributes);
		}

		[Theory]
		[InlineData("invalid", FontAttributes.Italic)]
		[InlineData("Bold, Italic", FontAttributes.Bold | FontAttributes.Italic)]
		public void FontStyleInheritsBoldOnlyFromAValidCssFontStyleDeclaration(string parentStyle, FontAttributes expected)
		{
			var parent = new Label { StyleId = "parent", FontAttributes = FontAttributes.Bold | FontAttributes.Italic };
			var child = new Label { StyleId = "child" };
			parent.AddLogicalChild(child);

			CreatePage($"#parent {{ font-style: {parentStyle}; }} #child {{ font-style: inherit; }}", parent);

			Assert.Equal(expected, child.FontAttributes);
		}

		[Fact]
		public void NamedFontSizeConversionUsesTheTargetControlType()
		{
			var previous = DependencyService.Get<IFontNamedSizeService>();
			DependencyService.RegisterSingleton<IFontNamedSizeService>(new TargetSpecificFontSizeService());
			try
			{
				var label = new NamedSizeLabel { StyleClass = ["named-size"] };
				var button = new NamedSizeButton { StyleClass = ["named-size"] };
				CreatePage(".named-size { font-size: Default; }", new StackLayout { Children = { label, button } });
				Assert.Equal(23, label.FontSize);
				Assert.Equal(29, button.FontSize);
			}
			finally
			{
				DependencyService.RegisterSingleton(previous);
			}
		}

		[Theory]
		[InlineData("Default")]
		[InlineData("initial")]
		public void InheritedFontSizeUsesTheDeclaringControlType(string value)
		{
			var previous = DependencyService.Get<IFontNamedSizeService>();
			DependencyService.RegisterSingleton<IFontNamedSizeService>(new TargetSpecificFontSizeService());
			try
			{
				var parent = new NamedSizeLabel { StyleId = "parent", StyleClass = ["named-size"] };
				var child = new NamedSizeButton();
				var nested = new NamedSizeButton();
				var childOfUnsupported = new NamedSizeButton();
				parent.AddLogicalChild(child);
				parent.AddLogicalChild(new StackLayout { Children = { nested } });
				var unsupported = new StackLayout { StyleClass = ["named-size"], Children = { childOfUnsupported } };
				var page = CreatePage($".named-size {{ font-size: {value}; }}",
					new StackLayout { Children = { parent, unsupported } });

				Assert.Equal(23, parent.FontSize);
				Assert.Equal(23, child.FontSize);
				Assert.Equal(23, nested.FontSize);
				Assert.Equal(29, childOfUnsupported.FontSize);

				page.Resources.Add(StyleSheet.FromString("#parent { font-size: invalid; }"));
				Assert.Equal(23, parent.FontSize);
				Assert.Equal(23, nested.FontSize);
			}
			finally
			{
				DependencyService.RegisterSingleton(previous);
			}
		}

		sealed class NamedSizeLabel : Label, IFontElement
		{
			double IFontElement.FontSizeDefaultValueCreator() => 23;
		}

		sealed class NamedSizeButton : Button, IFontElement
		{
			double IFontElement.FontSizeDefaultValueCreator() => 29;
		}

		[Obsolete]
		sealed class TargetSpecificFontSizeService : IFontNamedSizeService
		{
			public double GetNamedSize(NamedSize size, Type targetElementType, bool useOldSizes)
				=> targetElementType == typeof(NamedSizeButton) ? 29 : 23;
		}

		[Fact]
		public void ShorthandsUseVariables()
		{
			var border = new Border();
			CreatePage(":root { --w: 3px; --c: red; } border { border: var(--w) solid var(--c); }", border);
			Assert.Equal(3, border.StrokeThickness);
			Assert.Equal(new SolidColorBrush(Colors.Red), border.Stroke);
		}

		[Fact]
		public void BorderShorthandAcceptsSpacedFunctionalColors()
		{
			var border = new Border();
			CreatePage("border { border: 1px solid rgb(255, 0, 0); }", border);
			Assert.Equal(1, border.StrokeThickness);
			Assert.Equal(new SolidColorBrush(Colors.Red), border.Stroke);
		}

		[Theory]
		[InlineData("2px none red")]
		[InlineData("hidden 2px red")]
		public void BorderSuppressionWinsOverWidth(string value)
		{
			var border = new Border();
			CreatePage($"border {{ border: {value}; }}", border);
			Assert.Equal(0, border.StrokeThickness);
		}

		[Theory]
		[InlineData("solid red")]
		[InlineData("3px solid")]
		[InlineData("solid")]
		public void BorderShorthandResetsOmittedLonghands(string shorthand)
		{
			var border = new Border();
			var expected = new Border();
			CreatePage($"border {{ border: {shorthand}; }}", expected);
			CreatePage($"border {{ border-width: 8; border-color: blue; border: {shorthand}; }}", border);

			Assert.Equal(expected.StrokeThickness, border.StrokeThickness);
			Assert.Equal(expected.Stroke, border.Stroke);
		}

		[Theory]
		[InlineData("solid bogus")]
		[InlineData("calc(bogus) solid")]
		public void InvalidBorderShorthandComponentDoesNotResetTheOtherLonghand(string shorthand)
		{
			var border = new Border();
			CreatePage($"border {{ border-width: 8; border-color: blue; border: {shorthand}; }}", border);

			Assert.Equal(8, border.StrokeThickness);
			Assert.Equal(new SolidColorBrush(Colors.Blue), border.Stroke);
		}

		[Theory]
		[InlineData("inherit")]
		[InlineData("initial")]
		[InlineData("unset")]
		[InlineData("revert")]
		public void BorderShorthandKeywordResetsBothLonghands(string keyword)
		{
			var inner = new Border { StyleClass = ["inner"] };
			var outer = new Border { Content = inner, StrokeThickness = 2, Stroke = new SolidColorBrush(Colors.Blue) };
			CreatePage($".inner {{ border-width: 8; border-color: red; border: {keyword}; }}", outer);

			var expected = keyword == "inherit" ? outer : new Border();
			Assert.Equal(expected.StrokeThickness, inner.StrokeThickness);
			Assert.Equal(expected.Stroke, inner.Stroke);
		}

		[Fact]
		public void LengthsInEveryPartOfAValueAreConverted()
		{
			var label = new Label();
			CreatePage("label { margin: 0.5rem 1rem; padding: calc(2px * 3); }", label);
			Assert.Equal(new Thickness(16, 8), label.Margin);
			Assert.Equal(new Thickness(6), label.Padding);
		}

		[Theory]
		[InlineData(false, "chain", "calc(1rem + 2px + 3px)", 21)]
		[InlineData(true, "chain", "calc(1rem + 2px + 3px)", 21)]
		[InlineData(false, "precedence", "calc(1rem + 2px * 3)", 22)]
		[InlineData(true, "precedence", "calc(1rem + 2px * 3)", 22)]
		[InlineData(false, "grouping", "calc((1rem + 2px) * 3)", 54)]
		[InlineData(true, "grouping", "calc((1rem + 2px) * 3)", 54)]
		public void CalcAppliesComposedExpressions(bool compiled, string styleClass, string expression, double size)
		{
			var label = new Label { StyleClass = [styleClass] };
			var sheet = compiled ? GetGeneratedCascadeSheet() : StyleSheet.FromString($".{styleClass} {{ font-size: {expression}; }}");
			var page = new ContentPage { Content = label };
			page.Resources.Add(sheet);
			Assert.Equal(size, label.FontSize);
		}

		[Theory]
		[InlineData(false, 32, 24)]
		[InlineData(true, 32, 24)]
		[InlineData(false, 33, 12)]
		[InlineData(true, 33, 12)]
		public void CalcHonorsTheParenthesizedOperandDepthLimit(bool compiled, int depth, double size)
		{
			var styleClass = $"calc-depth-{depth}";
			var expression = $"calc({new string('(', depth)}24px{new string(')', depth)})";
			var label = new Label { StyleClass = [styleClass] };
			var sheet = compiled ? GetGeneratedCascadeSheet() : StyleSheet.FromString(
				$".{styleClass} {{ font-size: 12; font-size: {expression}; }}");
			var page = new ContentPage { Content = label };
			page.Resources.Add(sheet);

			Assert.Equal(size, label.FontSize);
		}

		[Theory]
		[InlineData("1rem", 16)]
		[InlineData("calc(2px * 3)", 6)]
		public void BorderRadiusSupportsLengthUnitsAndCalculations(string radius, double expected)
		{
			var border = new Border();
			CreatePage($"border {{ border-radius: {radius}; }}", border);
			Assert.Equal(new CornerRadius(expected), Assert.IsType<Shapes.RoundRectangle>(border.StrokeShape).CornerRadius);
		}

		[Fact]
		public void MarginAndPaddingLonghandsComposeWithAggregates()
		{
			var label = new Label { StyleClass = ["a"] };
			CreatePage("label { margin: 10; padding: 5; } .a { margin-left: 20; padding-top: 15; }", label);
			Assert.Equal(new Thickness(20, 10, 10, 10), label.Margin);
			Assert.Equal(new Thickness(5, 15, 5, 5), label.Padding);

			label.StyleClass = [];
			Assert.Equal(new Thickness(10), label.Margin);
			Assert.Equal(new Thickness(5), label.Padding);
		}

		[Fact]
		public void MarginLonghandUsesLowerPrioritySidesWhenLocalMarginIsCleared()
		{
			Application.Current.Resources.Add(new Controls.Style(typeof(Label))
			{
				Setters = { new Setter { Property = View.MarginProperty, Value = new Thickness(10, 20, 30, 40) } }
			});
			var label = new Label { Margin = new Thickness(99) };
			CreatePage("label { margin-left: 1; }", label);
			Assert.Equal(new Thickness(99), label.Margin);

			label.ClearValue(View.MarginProperty);
			Assert.Equal(new Thickness(1, 20, 30, 40), label.Margin);
		}

		[Fact]
		public void InheritedMarginAndPaddingLonghandsUseParentAggregateSides()
		{
			var label = new Label();
			var border = new Border
			{
				Margin = new Thickness(10, 20, 30, 40),
				Padding = new Thickness(4, 5, 6, 7),
				Content = label
			};
			CreatePage("label { margin: 1; margin-left: inherit; padding: 2; padding-top: inherit; }", border);
			Assert.Equal(new Thickness(10, 1, 1, 1), label.Margin);
			Assert.Equal(new Thickness(2, 5, 2, 2), label.Padding);
		}

		[Fact]
		public void StrokeLineCapButtOverridesRound()
		{
			var border = new Border();
			CreatePage("border { stroke-linecap: round; stroke-linecap: BuTt; }", border);
			Assert.Equal(PenLineCap.Flat, border.StrokeLineCap);
		}

		[Theory]
		[InlineData("break-word")]
		[InlineData("anywhere")]
		public void OverflowWrapKeywordsSetAndResetLineBreakMode(string keyword)
		{
			var label = new Label();
			CreatePage($"label {{ overflow-wrap: {keyword}; }} label.normal {{ overflow-wrap: normal; }}", label);
			Assert.Equal(LineBreakMode.CharacterWrap, label.LineBreakMode);

			label.StyleClass = ["normal"];
			Assert.Equal(LineBreakMode.WordWrap, label.LineBreakMode);
		}

		[Fact]
		public void InheritedPropertiesFlowToDescendantsAddedLater()
		{
			var layout = new StackLayout { StyleClass = ["text"] };
			CreatePage(".text { color: red; }", layout);
			var label = new Label();
			layout.Children.Add(label);
			Assert.Equal(Colors.Red, label.TextColor);
		}

		[Fact]
		public void PrefersColorSchemeFollowsTheAppTheme()
		{
			var label = new Label();
			CreateWindow("label { color: red; } @media (prefers-color-scheme: dark) { label { color: blue; } }", label);
			Assert.Equal(Colors.Red, label.TextColor);

			Application.Current.UserAppTheme = AppTheme.Dark;
			Assert.Equal(Colors.Blue, label.TextColor);

			Application.Current.UserAppTheme = AppTheme.Light;
			Assert.Equal(Colors.Red, label.TextColor);
		}

		[Fact]
		public void MediaQueryReevaluatesWhenItsPropertyChangeRestoresThePreviousTheme()
		{
			var app = Application.Current;
			app.UserAppTheme = AppTheme.Light;
			var label = new Label();
			CreateWindow("@media (prefers-color-scheme: dark) { label { opacity: 0.5; } }", label);
			Assert.Equal(1, label.Opacity);

			var restoredTheme = false;
			label.PropertyChanged += (_, e) =>
			{
				if (!restoredTheme && e.PropertyName == nameof(Label.Opacity) && label.Opacity == 0.5)
				{
					restoredTheme = true;
					app.UserAppTheme = AppTheme.Light;
				}
			};

			app.UserAppTheme = AppTheme.Dark;

			Assert.True(restoredTheme);
			Assert.Equal(AppTheme.Light, app.RequestedTheme);
			Assert.Equal(1, label.Opacity);

			app.UserAppTheme = AppTheme.Dark;
			Assert.Equal(0.5, label.Opacity);
		}

		[Fact]
		public void MediaQueryBoundsOscillatingThemeCallbacks()
		{
			// One initial application plus four replays.
			const int safetyCutoff = 6;
			var app = Application.Current;
			app.UserAppTheme = AppTheme.Light;
			var label = new Label();
			CreateWindow("@media (prefers-color-scheme: dark) { label { opacity: 0.5; } }", label);
			Assert.Equal(1, label.Opacity);

			var changes = 0;
			void ToggleTheme(object sender, System.ComponentModel.PropertyChangedEventArgs e)
			{
				// Stop even on an unbounded build so the assertion fails rather than hanging.
				if (e.PropertyName == nameof(Label.Opacity) && ++changes < safetyCutoff)
					app.UserAppTheme = label.Opacity == 0.5 ? AppTheme.Light : AppTheme.Dark;
			}
			label.PropertyChanged += ToggleTheme;

			app.UserAppTheme = AppTheme.Dark;

			Assert.InRange(changes, 2, safetyCutoff - 1);
			label.PropertyChanged -= ToggleTheme;
			app.UserAppTheme = AppTheme.Dark;
			app.UserAppTheme = AppTheme.Light;
			Assert.Equal(1, label.Opacity);
			app.UserAppTheme = AppTheme.Dark;
			Assert.Equal(0.5, label.Opacity);
		}

		[Fact]
		public void MediaQueryReevaluatesWhenThemeChangesBackDuringTheWindowWalk()
		{
			var app = Application.Current;
			AppInfo.SetCurrent(new MockAppInfo { RequestedTheme = AppTheme.Unspecified });
			((IApplication)app).ThemeChanged();
			var darkLabel = new Label { StyleClass = ["dark"] };
			var lightLabel = new Label { StyleClass = ["light"] };
			CreateWindow("""
				@media (prefers-color-scheme: dark) { .dark { opacity: 0.5; } }
				@media (prefers-color-scheme: light) { .light { opacity: 0.25; } }
				""", new StackLayout { Children = { darkLabel, lightLabel } });
			Assert.Equal(1, lightLabel.Opacity);

			darkLabel.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(Label.Opacity) && darkLabel.Opacity == 0.5)
					app.UserAppTheme = AppTheme.Light;
			};
			var lightApplied = false;
			lightLabel.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(Label.Opacity) && lightLabel.Opacity == 0.25)
				{
					lightApplied = true;
					app.UserAppTheme = AppTheme.Dark;
				}
			};

			app.UserAppTheme = AppTheme.Dark;

			Assert.True(lightApplied);
			Assert.Equal(AppTheme.Dark, app.RequestedTheme);
			Assert.Equal(0.5, darkLabel.Opacity);
			Assert.Equal(1, lightLabel.Opacity);
		}

		[Fact]
		public void MediaQueryUsesThemeChangedBeforeItsFirstEvaluation()
		{
			var app = Application.Current;
			app.UserAppTheme = AppTheme.Light;
			var host = new StackLayout { StyleId = "host" };
			AttachWindow(new ContentPage { Content = host }, 1024, 768);

			var trigger = new Label { StyleClass = ["trigger"] };
			trigger.Resources.Add(StyleSheet.FromString("#host .trigger { opacity: 0.5; }"));
			trigger.PropertyChanged += (_, e) =>
			{
				if (e.PropertyName == nameof(Label.Opacity) && trigger.Opacity == 0.5)
					app.UserAppTheme = AppTheme.Dark;
			};
			var label = new Label();
			label.Resources.Add(StyleSheet.FromString("@media (prefers-color-scheme: dark) { label { color: blue; } }"));
			var subtree = new StackLayout { Children = { trigger, label } };
			Assert.Equal(1, trigger.Opacity);
			Assert.Equal(AppTheme.Light, app.RequestedTheme);

			host.Children.Add(subtree);

			Assert.Equal(AppTheme.Dark, app.RequestedTheme);
			Assert.Equal(Colors.Blue, label.TextColor);
		}

		[Fact]
		public void ApplicationStyleSheetUsesEachWindowsWidthAndUpdatesBothOnThemeChanges()
		{
			var app = Application.Current;
			app.UserAppTheme = AppTheme.Light;
			app.Resources.Add(StyleSheet.FromString("""
				label { color: red; }
				@media (min-width: 768px) { label { opacity: 0.5; } }
				@media (prefers-color-scheme: dark) { label { color: blue; } }
				"""));

			var wideLabel = new Label();
			var wideWindow = AttachWindow(new ContentPage { Content = wideLabel }, 1024, 768);
			Assert.Equal(0.5, wideLabel.Opacity);

			var narrowLabel = new Label();
			var narrowWindow = AttachWindow(new ContentPage { Content = narrowLabel }, 500, 768);
			Assert.Equal(0.5, wideLabel.Opacity);
			Assert.Equal(1, narrowLabel.Opacity);
			Assert.Equal(Colors.Red, wideLabel.TextColor);
			Assert.Equal(Colors.Red, narrowLabel.TextColor);

			app.UserAppTheme = AppTheme.Dark;
			Assert.Equal(Colors.Blue, wideLabel.TextColor);
			Assert.Equal(Colors.Blue, narrowLabel.TextColor);
			Assert.Equal(0.5, wideLabel.Opacity);
			Assert.Equal(1, narrowLabel.Opacity);

			((IWindow)narrowWindow).FrameChanged(new Rect(0, 0, 800, 768));
			((IWindow)wideWindow).FrameChanged(new Rect(0, 0, 500, 768));
			Assert.Equal(0.5, narrowLabel.Opacity);
			Assert.Equal(1, wideLabel.Opacity);

			app.UserAppTheme = AppTheme.Light;
			Assert.Equal(Colors.Red, wideLabel.TextColor);
			Assert.Equal(Colors.Red, narrowLabel.TextColor);
		}

		[Theory]
		[InlineData(800, 0.5)]
		[InlineData(500, 1)]
		public void ApplicationStyleSheetUsesDestinationWidthWhenLabelMovesBetweenWindows(double destinationWidth, double expectedOpacity)
		{
			Application.Current.Resources.Add(StyleSheet.FromString("@media (min-width: 768px) { label { opacity: 0.5; } }"));
			var label = new Label();
			var sourceLayout = new StackLayout { Children = { label } };
			var destinationLayout = new StackLayout();
			var source = AttachWindow(new ContentPage { Content = sourceLayout }, 1024, 768);
			var destination = AttachWindow(new ContentPage { Content = destinationLayout }, destinationWidth, 768);
			Assert.Equal(0.5, label.Opacity);

			sourceLayout.Children.Remove(label);
			destinationLayout.Children.Add(label);
			Assert.Same(destination, label.Window);
			Assert.Equal(expectedOpacity, label.Opacity);

			((IWindow)source).FrameChanged(new Rect(0, 0, 500, 768));
			Assert.Equal(expectedOpacity, label.Opacity);
		}

		[Fact]
		public void ImportsOfEmbeddedTextResourcesAreAppliedBeforeRootRules()
		{
			var label = new Label();
			var page = new ContentPage { Content = label };
			page.Resources.Add(StyleSheet.FromResource("ImportFixtures/App/app.css", typeof(EnhancedCssTests).Assembly));

			Assert.Equal(0.5, label.Opacity);
			Assert.Equal(Colors.Blue, label.TextColor);
		}

		[Fact]
		public void ImportsOfRegisteredResourcesAreApplied()
		{
			var assembly = typeof(EnhancedCssTests).Assembly;
			StyleSheet.RegisterCompiledEnhancedCss(assembly, "Styles/theme/base colors.css",
				() => [new CompiledCssRule(":root", [new("--c", "red")])], []);
			StyleSheet.RegisterCompiledEnhancedCss(assembly, "Styles/app.css",
				() => [new CompiledCssRule("label", [new("color", "var(--c)")])], ["theme%2Fbase%20colors.css"]);

			var label = new Label();
			var page = new ContentPage { Content = label };
			page.Resources.Add(StyleSheet.FromResource("Styles/app.css", assembly));
			Assert.Equal(Colors.Red, label.TextColor);
		}

		[Theory]
		[InlineData("""@import url("theme(1).css");""", "theme(1).css")]
		[InlineData("""@import url('theme)name.css');""", "theme)name.css")]
		[InlineData("""@import url(theme\(1\).css);""", "theme(1).css")]
		[InlineData("""@import "theme\28 1\29.css";""", "theme(1).css")]
		[InlineData("""@import url(theme.css\ );""", "theme.css ")]
		[InlineData("@import 'the\\\r\nme.css';", "theme.css")]
		[InlineData("""@import url("theme(1).css") (min-width: 500px);""", null)]
		public void ImportUrlHandlesQuotingAndEscapes(string css, string expected)
		{
			var result = CssSheetParser.Parse(css);

			if (expected == null)
				Assert.Empty(result.Imports);
			else
				Assert.Equal(expected, Assert.Single(result.Imports));
		}

		[Fact]
		public void HotReloadContentTakesPrecedenceOverRegisteredEnhancedRules()
		{
			const string path = "HotReload/enhanced.css";
			const string hotReloadSwitch = "Microsoft.Maui.RuntimeFeature.IsHotReloadEnabled";
			var assembly = typeof(EnhancedCssTests).Assembly;
			StyleSheet.RegisterCompiledEnhancedCss(assembly, path,
				() => [new CompiledCssRule("label", [new("color", "red")])], []);

			object instance = null;
			var previousHotReload = RuntimeFeature.IsHotReloadEnabled;
			AppContext.SetSwitch(hotReloadSwitch, true);
			var previousProvider = ResourceLoader.ResourceProvider2;
			try
			{
				ResourceLoader.ResourceProvider2 = query =>
				{
					instance = query.Instance;
					return new ResourceLoader.ResourceLoadingResponse { ResourceContent = "label { color: blue; }" };
				};
				var sheet = StyleSheet.FromResource(path, assembly);
				var label = new Label();
				var page = new ContentPage { Content = label };
				page.Resources.Add(sheet);

				Assert.Same(sheet, instance);
				Assert.Equal(Colors.Blue, label.TextColor);
			}
			finally
			{
				ResourceLoader.ResourceProvider2 = previousProvider;
				AppContext.SetSwitch(hotReloadSwitch, previousHotReload);
			}
		}

		[Fact]
		public void ImportBudgetLeavesTheRootRulesInSourceOrder()
		{
			const string root = "ImportBudget/app.css";
			var assembly = typeof(EnhancedCssTests).Assembly;
			var imports = new string[StyleSheet.MaxEnhancedImportAttempts + 1];
			Array.Fill(imports, "theme.css");
			imports[^1] = "later.css";
			StyleSheet.RegisterCompiledEnhancedCss(assembly, "ImportBudget/theme.css",
				() => [new CompiledCssRule("label", [new("color", "red"), new("opacity", "0.5")])], []);
			StyleSheet.RegisterCompiledEnhancedCss(assembly, "ImportBudget/later.css",
				() => [new CompiledCssRule("label", [new("opacity", "0.25")])], []);
			StyleSheet.RegisterCompiledEnhancedCss(assembly, root,
				() => [new CompiledCssRule("label", [new("color", "blue")])], imports);

			var label = new Label();
			var page = new ContentPage { Content = label };
			var sheet = StyleSheet.FromResource(root, assembly);
			Assert.Equal(StyleSheet.MaxEnhancedImportAttempts + 1, sheet.Rules.Items.Count);
			page.Resources.Add(sheet);
			Assert.Equal(Colors.Blue, label.TextColor);
			Assert.Equal(0.5, label.Opacity);
		}

		[Fact]
		public void ImportDepthIncludesTheLastAllowedResource()
		{
			var assembly = typeof(EnhancedCssTests).Assembly;
			var limit = StyleSheet.MaxEnhancedImportDepth;
			for (var i = 0; i <= limit; i++)
			{
				var rules = i == limit - 1
					? new CompiledCssRule[] { new("label", [new("opacity", "0.5")]) }
					: i == limit ? [new("label", [new("color", "red")])] : [];
				StyleSheet.RegisterCompiledEnhancedCss(assembly, $"ImportDepth/{i}.css",
					() => rules, i < limit ? [$"{i + 1}.css"] : []);
			}

			var sheet = StyleSheet.FromResource("ImportDepth/0.css", assembly);
			var rule = Assert.Single(sheet.Rules.Items);
			Assert.Equal("opacity", Assert.Single(rule.Declarations).Name);
		}

		[Fact]
		public void ImportedRuleBudgetDoesNotCountRootRules()
		{
			const string root = "ImportedRuleBudget/app.css";
			var assembly = typeof(EnhancedCssTests).Assembly;
			var imported = new CompiledCssRule[StyleSheet.MaxEnhancedImportedRules];
			Array.Fill(imported, new CompiledCssRule("button", [new("opacity", "0.5")]));
			imported[0] = new CompiledCssRule("button, entry", [new("opacity", "0.5")]);
			imported[^2] = new CompiledCssRule("label", [new("opacity", "0.5")]);
			imported[^1] = new CompiledCssRule("label", [new("opacity", "0.25")]);
			StyleSheet.RegisterCompiledEnhancedCss(assembly, "ImportedRuleBudget/theme.css",
				() => imported, []);
			StyleSheet.RegisterCompiledEnhancedCss(assembly, root,
				() => [new CompiledCssRule("label", [new("color", "blue")])], ["theme.css"]);

			var label = new Label();
			var page = new ContentPage { Content = label };
			var sheet = StyleSheet.FromResource(root, assembly);
			Assert.Equal(StyleSheet.MaxEnhancedImportedRules + 1, sheet.Rules.Items.Count);
			page.Resources.Add(sheet);
			Assert.Equal(0.5, label.Opacity);
			Assert.Equal(Colors.Blue, label.TextColor);
		}

		[Fact]
		public void RuleBudgetDoesNotPartiallyAppendSelectorLists()
		{
			var builder = new CssRules.Builder();
			KeyValuePair<string, string>[] opacity = [new("opacity", "0.5")];
			Assert.True(builder.Add("label", opacity, media: null, ruleLimit: 2));
			Assert.False(builder.Add("button, entry", opacity, media: null, ruleLimit: 2));
			Assert.Single(builder.Build().Items);
			Assert.True(builder.Add("button, entry", opacity, media: null));
			Assert.Equal(3, builder.Build().Items.Count);
		}

		[Theory]
		[InlineData("Styles/app.css", "theme.css", "Styles/theme.css")]
		[InlineData("Styles/app.css", "../theme.css", "theme.css")]
		[InlineData("Styles/app.css", "/Other/theme.css", "Other/theme.css")]
		[InlineData("app.css", "./theme.css", "theme.css")]
		[InlineData("app.css", "../theme.css", null)]
		[InlineData("Styles/app.css", "%2e%2e/theme.css", "theme.css")]
		[InlineData("app.css", "%2e%2e%2Ftheme.css", null)]
		[InlineData("app.css", "%2F%2Fexample.com/theme.css", null)]
		[InlineData("app.css", "https://example.com/theme.css", null)]
		public void ImportUrlsAreResolvedAgainstTheImportingResource(string resource, string url, string expected)
			=> Assert.Equal(expected, StyleSheet.CombineResourcePath(resource, url));

		[Fact]
		public void CompiledRulesApplyLikeParsedRules()
		{
			var compiled = new Label();
			var parsed = new Label();
			const string css = "label { color: red; } @media (min-width: 768px) { label { color: blue; } }";
			var rules = new List<CompiledCssRule>();
			foreach (var rule in CssSheetParser.Parse(css).Rules)
				rules.Add(new CompiledCssRule(rule.Selector, rule.Declarations.ToArray(), rule.Media));

			var page = new ContentPage { Content = compiled };
			page.Resources.Add(StyleSheet.CreateCompiledEnhancedCss(rules.ToArray(), css));
			var window = new Window(page);
			((MockApplication)Application.Current).AddWindow(window);
			((IWindow)window).FrameChanged(new Rect(0, 0, 1024, 768));
			CreateWindow(css, parsed, width: 1024);
			Assert.Equal(Colors.Blue, compiled.TextColor);
			Assert.Equal(Colors.Blue, parsed.TextColor);
		}

		[Theory]
		[InlineData("label\0#missing", false)]
		[InlineData("label\0#missing", true)]
		[InlineData("label/*\0", true)]
		public void SelectorContainingNullDoesNotApplyItsPrefix(string selector, bool compiled)
		{
			var label = new Label();
			var page = new ContentPage { Content = label };

			page.Resources.Add(compiled
				? StyleSheet.CreateCompiledEnhancedCss([new CompiledCssRule(selector, [new("opacity", "0")])], "")
				: StyleSheet.FromString($"{selector} {{ opacity: 0; }}"));

			Assert.Equal(1, label.Opacity);
		}

		[Fact]
		public void CssValuesKeepTheirPriorityRelativeToImplicitVisualStates()
		{
			static Color ApplyCssWithImplicitNormalState()
			{
				var button = new Button();
				var normal = new VisualState { Name = VisualStateManager.CommonStates.Normal };
				normal.Setters.Add(new Setter { Property = VisualElement.BackgroundColorProperty, Value = Colors.Blue });
				var style = new Controls.Style(typeof(Button));
				style.Setters.Add(new Setter
				{
					Property = VisualStateManager.VisualStateGroupsProperty,
					Value = new VisualStateGroupList { new VisualStateGroup { Name = "CommonStates", States = { normal } } }
				});
				var page = new ContentPage();
				page.Resources.Add(style);
				page.Content = button;
				Assert.Null(button.Style);
				Assert.True(VisualStateManager.GoToState(button, VisualStateManager.CommonStates.Normal));
				Assert.Equal(Colors.Blue, button.BackgroundColor);
				page.Resources.Add(StyleSheet.FromString("button { background-color: red; }"));
				return button.BackgroundColor;
			}

			var enhanced = ApplyCssWithImplicitNormalState();
			AppContext.SetSwitch(EnhancedSwitch, false);
			var legacy = ApplyCssWithImplicitNormalState();
			Assert.Equal(Colors.Blue, legacy);
			Assert.Equal(legacy, enhanced);
		}

		[Fact]
		public void PreviouslyParsedEnhancedSheetDoesNotApplyWithEnhancedCssOff()
		{
			IStyle sheet = StyleSheet.FromString("label { opacity: 0.5; }");
			var label = new Label();
			AppContext.SetSwitch(EnhancedSwitch, false);

			sheet.Apply(label, new SetterSpecificity());

			Assert.Equal(1, label.Opacity);
		}
	}

	[Collection("EnhancedCss")]
	public class EnhancedCssDisabledTests : BaseTestFixture
	{
		[Theory]
		[InlineData(true, 0.5)]
		[InlineData(false, 1)]
		public void FromResourceReparsesWhenTheRegistrationUsesTheOtherGrammar(bool enhanced, double expectedOpacity)
		{
			const string path = "ResourceFixtures/grammar.css";
			const string enhancedSwitch = "Microsoft.Maui.RuntimeFeature.IsEnhancedCssEnabled";
			var assembly = typeof(EnhancedCssDisabledTests).Assembly;
			if (enhanced)
				StyleSheet.RegisterCompiled(assembly, path, () => []);
			else
				StyleSheet.RegisterCompiledEnhancedCss(assembly, path, () => [new CompiledCssRule("label", [new("opacity", "0.5")])], []);

			var previous = RuntimeFeature.IsEnhancedCssEnabled;
			AppContext.SetSwitch(enhancedSwitch, enhanced);
			try
			{
				var label = new Label();
				var page = new ContentPage { Content = label };
				page.Resources.Add(StyleSheet.FromResource(path, assembly));

				Assert.Equal(expectedOpacity, label.Opacity);
			}
			finally
			{
				AppContext.SetSwitch(enhancedSwitch, previous);
			}
		}

		[Fact]
		public void CompiledEnhancedCssFallsBackToLegacyCssWhenEnhancedCssIsDisabled()
		{
			var label = new Label();
			var page = new ContentPage { Content = label };
			page.Resources.Add(StyleSheet.CreateCompiledEnhancedCss(
				[new CompiledCssRule("label", [new("opacity", "0.25")])], "label { opacity: 0.5; }"));

			Assert.Equal(0.5, label.Opacity);
		}

		[Fact]
		public void CompiledEnhancedCssThrowsWhenAllCssIsDisabled()
		{
			const string cssSwitch = "Microsoft.Maui.RuntimeFeature.IsCssEnabled";
			const string enhancedSwitch = "Microsoft.Maui.RuntimeFeature.IsEnhancedCssEnabled";
			var originalCss = RuntimeFeature.IsCssEnabled;
			var originalEnhancedCss = RuntimeFeature.IsEnhancedCssEnabled;
			AppContext.SetSwitch(enhancedSwitch, true);
			AppContext.SetSwitch(cssSwitch, false);
			try
			{
				Assert.Throws<NotSupportedException>(() => StyleSheet.CreateCompiledEnhancedCss(
					[new CompiledCssRule("label", [new("opacity", "0.5")])], "label { opacity: 0.5; }"));
			}
			finally
			{
				AppContext.SetSwitch(cssSwitch, originalCss);
				AppContext.SetSwitch(enhancedSwitch, originalEnhancedCss);
			}
		}

		[Theory]
		[InlineData("stacklayout { -maui-spacing: 15; } entry { background-color: red; -maui-placeholder: \"CSS Placeholder\"; -maui-placeholder-color: blue; }")]
		[InlineData(".a { color: red; font-size: 20; margin: 1, 2, 3, 4; } .a { text-transform: uppercase; } #b { font-family: Arial; }")]
		public void BaselineStyleSheetsApplyTheSameWithEnhancedCss(string css)
		{
			static string Describe(string css)
			{
				var entry = new Entry { StyleClass = ["a"], StyleId = "b" };
				var layout = new StackLayout { Children = { entry } };
				var page = new ContentPage { Content = layout };
				page.Resources.Add(StyleSheet.FromString(css));
				return $"{layout.Spacing}|{entry.BackgroundColor}|{entry.Placeholder}|{entry.PlaceholderColor}|{entry.TextColor}|{entry.FontSize}|{entry.Margin}|{entry.TextTransform}|{entry.FontFamily}";
			}

			var expected = Describe(css);
			AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.IsEnhancedCssEnabled", true);
			try
			{
				Assert.Equal(expected, Describe(css));
			}
			finally
			{
				AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.IsEnhancedCssEnabled", false);
			}
		}

		[Theory]
		[InlineData("inherit")]
		[InlineData("unset")]
		public void DefaultCssIsUnchangedWhenEnhancedCssIsOff(string keyword)
		{
			var label = new Label();
			var page = new ContentPage { Content = label };
			page.Resources.Add(StyleSheet.FromString($"label {{ font-weight: bold; font-family: {keyword}; }}"));
			Assert.Equal(FontAttributes.None, label.FontAttributes);
			Assert.Equal(keyword, label.FontFamily);

			Assert.Throws<NotSupportedException>(() => StyleSheet.FromString("@media (min-width: 1px) { label { color: red; } }"));
		}

		[Fact]
		public void WindowChangesDoNotEvaluateMediaQueriesWhenCssIsDisabled()
		{
			AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.IsEnhancedCssEnabled", true);
			try
			{
				var label = new Label();
				var page = new ContentPage { Content = label };
				page.Resources.Add(StyleSheet.FromString("@media (max-width: 600px) { label { opacity: 0.5; } }"));
				var window = new CssRestyleTrackingWindow(page);
				((IWindow)window).FrameChanged(new Rect(0, 0, 500, 768));
				Assert.Equal(0.5, label.Opacity);

				AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.IsCssEnabled", false);
				var childrenReads = window.VisualChildrenReads;
				((IWindow)window).FrameChanged(new Rect(0, 0, 1024, 768));
				Assert.Equal(childrenReads, window.VisualChildrenReads);
				Assert.Equal(0.5, label.Opacity);

				// The disabled resize must not consume the breakpoint change.
				AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.IsCssEnabled", true);
				window.EvaluateCssMediaQueries();
				Assert.Equal(1, label.Opacity);
			}
			finally
			{
				AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.IsCssEnabled", true);
				AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.IsEnhancedCssEnabled", false);
			}
		}

		[Theory]
		[InlineData("Microsoft.Maui.RuntimeFeature.IsCssEnabled")]
		[InlineData("Microsoft.Maui.RuntimeFeature.IsEnhancedCssEnabled")]
		public void SettledStateChangeDoesNotRestyleWhenCssIsDisabled(string disabledSwitch)
		{
			const string enhancedSwitch = "Microsoft.Maui.RuntimeFeature.IsEnhancedCssEnabled";
			AppContext.SetSwitch(enhancedSwitch, true);
			try
			{
				var child = new Label();
				var layout = new CssRestyleTrackingLayout { StyleClass = ["tracked"], Children = { child } };
				var page = new ContentPage { Content = layout };
				page.Resources.Add(StyleSheet.FromString(".tracked:enabled { opacity: 0.5; }"));
				Assert.Equal(0.5, layout.Opacity);

				var readsDuringPropagation = -1;
				child.PropertyChanged += (_, e) =>
				{
					if (e.PropertyName == nameof(VisualElement.IsEnabled))
					{
						// The parent queued a CSS notification but has not finished propagating IsEnabled.
						readsDuringPropagation = layout.VisualChildrenReads;
						AppContext.SetSwitch(disabledSwitch, false);
					}
				};

				layout.IsEnabled = false;

				Assert.False(child.IsEnabled);
				Assert.NotEqual(-1, readsDuringPropagation);
				Assert.Equal(readsDuringPropagation, layout.VisualChildrenReads);
			}
			finally
			{
				AppContext.SetSwitch("Microsoft.Maui.RuntimeFeature.IsCssEnabled", true);
				AppContext.SetSwitch(enhancedSwitch, false);
			}
		}

		sealed class CssRestyleTrackingLayout : StackLayout, IVisualTreeElement
		{
			public int VisualChildrenReads { get; private set; }

			IReadOnlyList<IVisualTreeElement> IVisualTreeElement.GetVisualChildren()
			{
				VisualChildrenReads++;
				return LogicalChildrenInternal;
			}
		}

		sealed class CssRestyleTrackingWindow(Page page) : Window(page), IVisualTreeElement
		{
			public int VisualChildrenReads { get; private set; }

			// A CSS-disabled restyle would still walk the visual tree via the legacy path.
			IReadOnlyList<IVisualTreeElement> IVisualTreeElement.GetVisualChildren()
			{
				VisualChildrenReads++;
				return LogicalChildrenInternal;
			}
		}
	}
}
