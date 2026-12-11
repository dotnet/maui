using System.Linq;
using Microsoft.Maui.Controls.Core.UnitTests;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;
using Xunit;

namespace Microsoft.Maui.Controls.StyleSheets.UnitTests
{
	[Collection("StyleSheet")]
	public class PseudoClassTests : BaseTestFixture
	{
		public PseudoClassTests()
		{
			ApplicationExtensions.CreateAndSetMockApplication();
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
				Application.ClearCurrent();

			base.Dispose(disposing);
		}

		[Fact]
		public void HoverAndOrdinaryDeclarationsShareTheCssCascade()
		{
			var button = new Button();
			var app = new MockApplication();
			app.Resources.Add(StyleSheet.FromString("""
				button { opacity: 0.9 !important; }
				button:hover { opacity: 0.5; border-width: 3; }
				"""));
			app.LoadPage(new ContentPage { Content = button });
			var pointer = ((IGestureController)button).CompositeGestureRecognizers.OfType<PointerGestureRecognizer>().Single();

			pointer.SendPointerEntered(button, null);
			Assert.Equal(0.9, button.Opacity);
			Assert.Equal(3, button.BorderWidth);
			pointer.SendPointerExited(button, null);
			Assert.Equal(0.9, button.Opacity);
		}

		[Fact]
		public void MovingToANarrowWindowRemovesTheActiveMediaHoverSetter()
		{
			var app = new MockApplication();
			app.Resources.Add(StyleSheet.FromString("@media (min-width: 768px) { button:hover { opacity: 0.5; } }"));
			var button = new Button();
			var from = new ContentPage { Content = button };
			var to = new ContentPage();
			var first = new Window(from);
			var second = new Window(to);
			app.AddWindow(first);
			app.AddWindow(second);
			((IWindow)first).FrameChanged(new Rect(0, 0, 1024, 768));
			((IWindow)second).FrameChanged(new Rect(0, 0, 500, 768));
			var pointer = ((IGestureController)button).CompositeGestureRecognizers.OfType<PointerGestureRecognizer>().Single();
			pointer.SendPointerEntered(button, null);
			Assert.Equal(0.5, button.Opacity);

			from.Content = null;
			to.Content = button;
			Assert.Equal(1, button.Opacity);
			pointer.SendPointerExited(button, null);
			pointer.SendPointerEntered(button, null);
			Assert.Equal(1, button.Opacity);
		}

		[Fact]
		public void ExcessiveNegationIsIgnored()
		{
			var selector = "button";
			for (int i = 0; i < 33; i++)
				selector = $":not({selector})";

			Assert.Equal(Selector.Invalid, Selector.Parse(selector));
		}

		[Fact]
		public void PseudoClassSelectorParsing()
		{
			Assert.NotEqual(Selector.Invalid, Selector.Parse("button:hover"));
			Assert.NotEqual(Selector.Invalid, Selector.Parse("input:focus"));
			Assert.NotEqual(Selector.Invalid, Selector.Parse(".btn:disabled"));
		}

		[Fact]
		public void PseudoClassVsmMapping()
		{
			var button = new Button { Text = "Click Me" };
			var app = new MockApplication();

			var stylesheet = StyleSheet.FromString(@"
				.primary { background-color: blue; }
				.primary:hover { background-color: darkblue; }
				.primary:focus { border-width: 2; }
				.primary:disabled { opacity: 0.5; }
			");

			button.StyleClass = new[] { "primary" };
			app.Resources.Add(stylesheet);
			app.LoadPage(new ContentPage { Content = button });

			var commonStates = VisualStateManager.GetVisualStateGroups(button)
				.FirstOrDefault(group => group.Name == "CommonStates");

			Assert.NotNull(commonStates);
			Assert.NotEmpty(commonStates.States.First(state => state.Name == VisualStateManager.CommonStates.PointerOver).Setters);
			var focusStates = VisualStateManager.GetVisualStateGroups(button).Single(group => group.Name == PseudoClassStyleHandler.FocusGroupName);
			Assert.NotEmpty(focusStates.States.Single(state => state.Name == PseudoClassStyleHandler.FocusedStateName).Setters);
			Assert.NotEmpty(commonStates.States.First(state => state.Name == VisualStateManager.CommonStates.Disabled).Setters);
		}

		[Fact]
		public void PseudoClassAddsNormalStatesSoSettersAreUnapplied()
		{
			var button = new Button();
			var app = new MockApplication();
			app.Resources.Add(StyleSheet.FromString(@"
				button:hover { opacity: 0.5; }
				button:focus { opacity: 0.7; }
			"));
			app.LoadPage(new ContentPage { Content = button });

			var groups = VisualStateManager.GetVisualStateGroups(button);
			var commonStates = groups.First(g => g.Name == "CommonStates").States;
			Assert.Contains(commonStates, s => s.Name == VisualStateManager.CommonStates.Normal);
			Assert.DoesNotContain(commonStates, s => s.Name == VisualStateManager.CommonStates.Unfocused);

			var pointer = ((IGestureController)button).CompositeGestureRecognizers.OfType<PointerGestureRecognizer>().Single();
			pointer.SendPointerEntered(button, null);
			Assert.Equal(0.5, button.Opacity);
			button.SetValue(VisualElement.IsFocusedPropertyKey, true, specificity: SetterSpecificity.FromHandler);
			Assert.Equal(0.7, button.Opacity);
			button.SetValue(VisualElement.IsFocusedPropertyKey, false, specificity: SetterSpecificity.FromHandler);
			Assert.Equal(0.5, button.Opacity);
			pointer.SendPointerExited(button, null);
			Assert.Equal(1.0, button.Opacity);
		}

		[Fact]
		public void ReapplyingPseudoClassDoesNotDuplicateSetters()
		{
			var button = new Button();
			var app = new MockApplication();
			var sheet = StyleSheet.FromString("button:hover { opacity: 0.5; }");
			app.Resources.Add(sheet);
			var page = new ContentPage { Content = button };
			app.LoadPage(page);

			sheet.Apply(button, null);
			sheet.Apply(button, null);

			var hover = VisualStateManager.GetVisualStateGroups(button)
				.First(g => g.Name == "CommonStates").States
				.Single(s => s.Name == VisualStateManager.CommonStates.PointerOver);
			Assert.Single(hover.Setters, s => s.Property == VisualElement.OpacityProperty);
		}

		[Theory]
		[InlineData("button.primary:hover { opacity: 0.4; } button:focus { opacity: 0.8; }", 0.4)]
		[InlineData("button:focus { opacity: 0.8; } button:hover { opacity: 0.4; }", 0.4)]
		[InlineData("button:hover { opacity: 0.4; } button:focus { opacity: 0.8; }", 0.8)]
		public void ConcurrentPseudoClassesUseSelectorSpecificityAndSourceOrder(string css, double expected)
		{
			var button = new Button { StyleClass = new[] { "primary" } };
			var app = new MockApplication();
			app.Resources.Add(StyleSheet.FromString(css));
			app.LoadPage(new ContentPage { Content = button });
			var pointer = ((IGestureController)button).CompositeGestureRecognizers.OfType<PointerGestureRecognizer>().Single();

			pointer.SendPointerEntered(button, null);
			button.SetValue(VisualElement.IsFocusedPropertyKey, true, specificity: SetterSpecificity.FromHandler);
			Assert.Equal(expected, button.Opacity);
			pointer.SendPointerExited(button, null);
			Assert.Equal(0.8, button.Opacity);
		}

		[Theory]
		[InlineData("button:hover { font: italic bold 16 Arial; }", FontAttributes.None)]
		[InlineData("button { font-style: italic; } button:hover { font-weight: bold; }", FontAttributes.Italic)]
		public void PseudoClassFontFlagsRemainIndependent(string css, FontAttributes beforeHover)
		{
			var app = new MockApplication();
			var button = new Button();
			app.Resources.Add(StyleSheet.FromString(css));
			app.LoadPage(new ContentPage { Content = button });
			var pointer = ((IGestureController)button).CompositeGestureRecognizers.OfType<PointerGestureRecognizer>().Single();

			Assert.Equal(beforeHover, button.FontAttributes);
			pointer.SendPointerEntered(button, null);
			Assert.Equal(FontAttributes.Bold | FontAttributes.Italic, button.FontAttributes);
			pointer.SendPointerExited(button, null);
			Assert.Equal(beforeHover, button.FontAttributes);
		}
	}
}
