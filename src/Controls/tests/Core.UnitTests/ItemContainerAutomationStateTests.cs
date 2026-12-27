using Microsoft.Maui.Controls.Handlers.Items2;
using Xunit;
using Changes = Microsoft.Maui.Controls.Handlers.Items2.ItemContainerAutomationState.Changes;

namespace Microsoft.Maui.Controls.Core.UnitTests
{
	public class ItemContainerAutomationStateTests : BaseTestFixture
	{
		sealed class MutableItem
		{
			public string Text { get; set; }
			public override string ToString() => Text;
		}

		static Changes Update(ref ItemContainerAutomationState state, View view)
		{
			var semantics = ((IView)view).Semantics;
			return state.Update(ItemContainerAutomationState.GetName(view, semantics), semantics);
		}

		[Fact]
		public void FirstUpdateWritesEverything()
		{
			var state = new ItemContainerAutomationState();

			Assert.Equal(Changes.All, Update(ref state, new Label { BindingContext = "a" }));
		}

		[Fact]
		public void RebindWithSameValuesWritesNothing()
		{
			var state = new ItemContainerAutomationState();
			var view = new Label { BindingContext = "a" };
			Update(ref state, view);

			view.BindingContext = new string('a', 1);
			Assert.Equal(Changes.None, Update(ref state, view));

			SemanticProperties.SetHint(view, "hint");
			SemanticProperties.SetHeadingLevel(view, SemanticHeadingLevel.Level2);
			Update(ref state, view);
			Assert.Equal(Changes.None, Update(ref state, view));
		}

		[Fact]
		public void RecycledContainerNeverKeepsPreviousItemName()
		{
			var state = new ItemContainerAutomationState();
			var view = new Label { BindingContext = "first" };
			Update(ref state, view);

			view.BindingContext = "second";
			Assert.Equal(Changes.Name, Update(ref state, view));
			Assert.Equal("second", ItemContainerAutomationState.GetName(view, ((IView)view).Semantics));

			view.BindingContext = null;
			Assert.Equal(Changes.Name, Update(ref state, view));
			Assert.Equal(string.Empty, ItemContainerAutomationState.GetName(view, ((IView)view).Semantics));
		}

		[Fact]
		public void ChangedBindingContextTextIsWritten()
		{
			var state = new ItemContainerAutomationState();
			var item = new MutableItem { Text = "before" };
			var view = new Label { BindingContext = item };
			Update(ref state, view);

			item.Text = "after";
			Assert.Equal(Changes.Name, Update(ref state, view));
		}

		[Theory]
		[InlineData(null)]
		[InlineData("")]
		[InlineData("   ")]
		public void BlankDescriptionFallsBackToBindingContext(string description)
		{
			var view = new Label { BindingContext = 42 };
			SemanticProperties.SetDescription(view, description);

			Assert.Equal("42", ItemContainerAutomationState.GetName(view, ((IView)view).Semantics));
		}

		[Fact]
		public void DescriptionTakesPrecedenceOverBindingContext()
		{
			var view = new Label { BindingContext = 42 };
			SemanticProperties.SetDescription(view, "Answer");

			Assert.Equal("Answer", ItemContainerAutomationState.GetName(view, ((IView)view).Semantics));
		}

		[Fact]
		public void SemanticsChangesWriteOnlyAffectedProperties()
		{
			var state = new ItemContainerAutomationState();
			var view = new Label { BindingContext = "a" };
			Update(ref state, view);

			// Adding semantics sets HelpText and HeadingLevel, which were cleared.
			SemanticProperties.SetHint(view, "hint");
			Assert.Equal(Changes.HelpText | Changes.HeadingLevel, Update(ref state, view));

			SemanticProperties.SetHint(view, "other");
			Assert.Equal(Changes.HelpText, Update(ref state, view));

			SemanticProperties.SetHeadingLevel(view, SemanticHeadingLevel.Level1);
			Assert.Equal(Changes.HeadingLevel, Update(ref state, view));

			SemanticProperties.SetDescription(view, "desc");
			Assert.Equal(Changes.Name, Update(ref state, view));

			// Removing all semantics clears HelpText and HeadingLevel again.
			view.ClearValue(SemanticProperties.HintProperty);
			view.ClearValue(SemanticProperties.HeadingLevelProperty);
			view.ClearValue(SemanticProperties.DescriptionProperty);
			Assert.Equal(Changes.All, Update(ref state, view));
		}

		[Fact]
		public void NullAndEmptyHintAreWrittenAsDifferentValues()
		{
			var state = new ItemContainerAutomationState();
			var view = new Label { BindingContext = "a" };
			SemanticProperties.SetDescription(view, "desc");
			Update(ref state, view);

			SemanticProperties.SetHint(view, string.Empty);
			Assert.Equal(Changes.HelpText, Update(ref state, view));
		}
	}
}
