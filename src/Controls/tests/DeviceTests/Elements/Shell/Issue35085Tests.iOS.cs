using System;
using System.Threading.Tasks;
using CoreGraphics;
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
				Query = "Test",
				SearchBoxVisibility = SearchBoxVisibility.Expanded
			};
			var (shell, page) = CreateSearchShell(searchHandler, FlowDirection.LeftToRight);

			await CreateHandlerAndAddToWindow<ShellRenderer>(shell, async handler =>
			{
				await OnLoadedAsync(page);
				await OnNavigatedToAsync(page);

				UITextField textField = null;
				await AssertEventually(() =>
				{
					textField = handler.ViewController.View.FindDescendantView<UISearchBar>()?.SearchTextField;
					return textField?.Window is not null && textField.Bounds.Width > 0 && textField.Bounds.Height > 0 &&
						textField.Text == searchHandler.Query;
				});

				// Color only the query, not the search bar icons, so the bitmap identifies the displayed glyphs.
				textField.TextColor = UIColor.Red;
				(int X, int Y) centered = default;
				await AssertEventually(() =>
				{
					if (GetQueryOrigin(textField) is not { } origin)
						return false;

					centered = origin;
					return true;
				}, message: "Expected the centered query to be visible before changing alignment.");

				searchHandler.VerticalTextAlignment = TextAlignment.Start;
				await AssertEventually(() => GetQueryOrigin(textField) is { } origin && origin.Y < centered.Y,
					message: "Expected the displayed query to move up when only vertical alignment changes.");

				searchHandler.VerticalTextAlignment = TextAlignment.End;
				await AssertEventually(() => GetQueryOrigin(textField) is { } origin && origin.Y > centered.Y,
					message: "Expected the displayed query to move down when vertical alignment changes to End.");

				searchHandler.VerticalTextAlignment = TextAlignment.Center;
				await AssertEventually(() => GetQueryOrigin(textField) is { } origin && origin.Y == centered.Y,
					message: "Expected the displayed query to return to its original row when vertical alignment returns to Center.");
				Assert.Equal(UITextAlignment.Center, textField.TextAlignment);
				Assert.Equal("Test", searchHandler.Query);
				Assert.Equal(searchHandler.Query, textField.Text);

				searchHandler.HorizontalTextAlignment = TextAlignment.End;
				await AssertEventually(() =>
				{
					var end = GetQueryOrigin(textField);
					return end is { } origin && origin.X > centered.X + textField.Bounds.Width / 8;
				}, message: "Expected the displayed query to move right when only horizontal alignment changes.");
			});
		}

		static (int X, int Y)? GetQueryOrigin(UITextField textField)
		{
			var bounds = textField.Bounds;
			if (textField.Window is null || bounds.Width <= 0 || bounds.Height <= 0)
				return null;

			using var format = new UIGraphicsImageRendererFormat { Scale = 1 };
			using var renderer = new UIGraphicsImageRenderer(bounds.Size, format);
			var captured = false;
			using var bitmap = renderer.CreateImage(_ =>
				captured = textField.DrawViewHierarchy(bounds, afterScreenUpdates: true));
			if (!captured)
				return null;

			var image = bitmap.CGImage;
			var width = (int)image.Width;
			var height = (int)image.Height;
			var stride = width * 4;
			var pixels = new byte[stride * height];
			using var colorSpace = CGColorSpace.CreateDeviceRGB();
			using var context = new CGBitmapContext(pixels, width, height, 8, stride, colorSpace,
				CGBitmapFlags.ByteOrder32Big | CGBitmapFlags.PremultipliedLast);
			context.DrawImage(new CGRect(0, 0, width, height), image);

			var left = width;
			var top = height;
			for (var y = 0; y < height; y++)
			{
				for (var x = 0; x < width; x++)
				{
					var offset = y * stride + x * 4;
					if (pixels[offset] > 200 && pixels[offset + 1] < 80 && pixels[offset + 2] < 80)
					{
						left = Math.Min(left, x);
						top = Math.Min(top, y);
					}
				}
			}

			return left < width ? (left, top) : null;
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
