using System.Linq;
using Microsoft.Maui.Controls.Core.UnitTests;
using Microsoft.Maui.Controls.Internals;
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
