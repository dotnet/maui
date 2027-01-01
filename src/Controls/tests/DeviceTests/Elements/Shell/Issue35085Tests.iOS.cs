using System.Threading.Tasks;
using Foundation;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Handlers.Compatibility;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using UIKit;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.Shell)]
	[Collection(ControlsHandlerTestBase.RunInNewWindowCollection)]
	public class Issue35085 : ControlsHandlerTestBase
	{
		[Fact]
		public async Task SearchHandlerTextMovesAfterDynamicAlignmentChanges()
		{
			ConfigureShellHandlers();

			var searchHandler = new SearchHandler
			{
				HorizontalTextAlignment = TextAlignment.Center,
				VerticalTextAlignment = TextAlignment.Center,
				Query = "Alignment sample",
				SearchBoxVisibility = SearchBoxVisibility.Expanded
			};
			var (shell, page) = CreateSearchShell(searchHandler);

			await CreateHandlerAndAddToWindow<ShellRenderer>(shell, async handler =>
			{
				await OnLoadedAsync(page);
				await OnNavigatedToAsync(page);

				UISearchBar searchBar = null;
				await AssertEventually(() =>
				{
					searchBar = handler.ViewController.View.FindDescendantView<UISearchBar>();
					return searchBar?.SearchTextField.Bounds.Width > 0 &&
						searchBar.SearchTextField.Text == searchHandler.Query;
				});

				var textField = searchBar.SearchTextField;
				var initialCaret = textField.GetCaretRectForPosition(textField.EndOfDocument);

				searchHandler.HorizontalTextAlignment = TextAlignment.End;
				searchHandler.VerticalTextAlignment = TextAlignment.Start;

				await AssertEventually(() =>
				{
					var updatedCaret = textField.GetCaretRectForPosition(textField.EndOfDocument);
					return updatedCaret.X > initialCaret.X + (textField.Bounds.Width / 4) &&
						updatedCaret.Y < initialCaret.Y - 1;
				}, message: "SearchHandler query text should visibly move to horizontal End and vertical Start.");
			});
		}

		[Theory]
		[InlineData(FlowDirection.LeftToRight, UITextAlignment.Right, UITextAlignment.Left)]
		[InlineData(FlowDirection.RightToLeft, UITextAlignment.Left, UITextAlignment.Right)]
		public async Task SearchHandlerPlaceholderFollowsDynamicHorizontalAlignment(
			FlowDirection flowDirection, UITextAlignment end, UITextAlignment start)
		{
			ConfigureShellHandlers();

			var searchHandler = new SearchHandler
			{
				HorizontalTextAlignment = TextAlignment.Center,
				Placeholder = "Search items",
				SearchBoxVisibility = SearchBoxVisibility.Expanded
			};
			var (shell, page) = CreateSearchShell(searchHandler, flowDirection);

			await CreateHandlerAndAddToWindow<ShellRenderer>(shell, async handler =>
			{
				await OnLoadedAsync(page);
				await OnNavigatedToAsync(page);

				var layoutDirection = flowDirection == FlowDirection.RightToLeft
					? UIUserInterfaceLayoutDirection.RightToLeft
					: UIUserInterfaceLayoutDirection.LeftToRight;
				UITextField textField = null;
				await AssertEventually(() =>
				{
					textField = handler.ViewController.View.FindDescendantView<UISearchBar>()?.SearchTextField;
					return textField?.Bounds.Width > 0 &&
						textField.AttributedPlaceholder?.Value == searchHandler.Placeholder &&
						textField.EffectiveUserInterfaceLayoutDirection == layoutDirection;
				}, message: "The search field should be visible with its placeholder and the Shell's layout direction.");

				AssertAlignment(UITextAlignment.Center);
				searchHandler.HorizontalTextAlignment = TextAlignment.End;
				AssertAlignment(end);
				searchHandler.HorizontalTextAlignment = TextAlignment.Start;
				AssertAlignment(start);

				void AssertAlignment(UITextAlignment expected)
				{
					Assert.True(string.IsNullOrEmpty(textField.Text));
					Assert.Equal(expected, textField.TextAlignment);
					var placeholder = Assert.IsAssignableFrom<NSAttributedString>(textField.AttributedPlaceholder);
					Assert.Equal(searchHandler.Placeholder, placeholder.Value);
					var style = Assert.IsAssignableFrom<NSParagraphStyle>(
						placeholder.GetAttribute(UIStringAttributeKey.ParagraphStyle, 0, out _));
					Assert.Equal(expected, style.Alignment);
				}
			});
		}

		void ConfigureShellHandlers()
		{
			EnsureHandlerCreated(builder =>
			{
				builder.ConfigureMauiHandlers(handlers =>
				{
					SetupShellHandlers(handlers);
					handlers.AddHandler(typeof(NavigationPage), typeof(NavigationRenderer));
				});
			});
		}

		static (Shell Shell, ContentPage Page) CreateSearchShell(
			SearchHandler searchHandler, FlowDirection flowDirection = FlowDirection.MatchParent)
		{
			var page = new ContentPage
			{
				Content = new Label { Text = "Search alignment" },
				Title = "Search alignment"
			};
			Shell.SetSearchHandler(page, searchHandler);

			var shell = new Shell
			{
				FlowDirection = flowDirection,
				FlyoutBehavior = FlyoutBehavior.Disabled,
				Items =
				{
					new ShellContent { Content = page }
				}
			};

			return (shell, page);
		}
	}
}
