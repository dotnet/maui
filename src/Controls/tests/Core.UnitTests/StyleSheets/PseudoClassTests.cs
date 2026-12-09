using System.Linq;
using Microsoft.Maui.Controls.Core.UnitTests;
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
			Assert.NotEmpty(commonStates.States.First(state => state.Name == VisualStateManager.CommonStates.Focused).Setters);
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
			Assert.Contains(commonStates, s => s.Name == VisualStateManager.CommonStates.Unfocused);

			VisualStateManager.GoToState(button, VisualStateManager.CommonStates.PointerOver);
			Assert.Equal(0.5, button.Opacity);
			VisualStateManager.GoToState(button, VisualStateManager.CommonStates.Normal);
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
	}
}
