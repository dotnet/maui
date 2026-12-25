using System.Collections.Generic;
using System.Threading.Tasks;
using Foundation;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using UIKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class LabelTests
	{
		[Fact]
		public async Task ChangingWrappingAtFixedWidthUpdatesLineHeightBaselineOffset()
		{
			var label = new Label
			{
				Text = "Lorem ipsum dolor sit amet, consectetur adipiscing elit.",
				LineHeight = 2,
				MaxLines = 1,
				LineBreakMode = LineBreakMode.WordWrap
			};
			var handler = await CreateHandlerAsync<LabelHandler>(label);

			await InvokeOnMainThreadAsync(() =>
			{
				var platformLabel = handler.PlatformView;
				handler.PlatformArrange(new Rect(0, 0, 120, 200));
				platformLabel.LayoutIfNeeded();

				Assert.NotNull(platformLabel.AttributedText.GetAttribute(UIStringAttributeKey.BaselineOffset, 0, out _));

				label.MaxLines = -1;
				Assert.Equal(0, platformLabel.Lines);
				Assert.Null(platformLabel.AttributedText.GetAttribute(UIStringAttributeKey.BaselineOffset, 0, out _));

				label.MaxLines = 1;
				Assert.NotNull(platformLabel.AttributedText.GetAttribute(UIStringAttributeKey.BaselineOffset, 0, out _));

				label.MaxLines = -1;
				label.LineBreakMode = LineBreakMode.NoWrap;
				Assert.Equal(1, platformLabel.Lines);
				Assert.NotNull(platformLabel.AttributedText.GetAttribute(UIStringAttributeKey.BaselineOffset, 0, out _));

				label.LineBreakMode = LineBreakMode.WordWrap;
				Assert.Equal(0, platformLabel.Lines);
				Assert.Null(platformLabel.AttributedText.GetAttribute(UIStringAttributeKey.BaselineOffset, 0, out _));
				Assert.Equal(120, platformLabel.Bounds.Width);
			});
		}

		[Fact]
		public async Task ChangingHorizontalPaddingAtFixedWidthUpdatesLineHeightBaselineOffset()
		{
			var label = new Label
			{
				Text = "Lorem ipsum dolor sit amet",
				LineHeight = 2,
				LineBreakMode = LineBreakMode.WordWrap
			};
			var handler = await CreateHandlerAsync<LabelHandler>(label);

			await InvokeOnMainThreadAsync(() =>
			{
				var platformLabel = handler.PlatformView;
				handler.PlatformArrange(new Rect(0, 0, 240, 200));
				platformLabel.LayoutIfNeeded();
				Assert.NotNull(platformLabel.AttributedText.GetAttribute(UIStringAttributeKey.BaselineOffset, 0, out _));

				label.Padding = new Thickness(85, 0);
				Assert.Equal(240, platformLabel.Bounds.Width);
				Assert.Null(platformLabel.AttributedText.GetAttribute(UIStringAttributeKey.BaselineOffset, 0, out _));

				label.Padding = new Thickness(0);
				Assert.Equal(240, platformLabel.Bounds.Width);
				Assert.NotNull(platformLabel.AttributedText.GetAttribute(UIStringAttributeKey.BaselineOffset, 0, out _));
				Assert.Equal(2, label.LineHeight);
			});
		}

		[Fact]
		public async Task ChangingWrappingDoesNotCompensateFormattedSpans()
		{
			var label = new Label
			{
				FormattedText = new FormattedString
				{
					Spans = { new Span { Text = "Lorem ipsum dolor sit amet, consectetur adipiscing elit." } }
				},
				LineHeight = 2,
				MaxLines = 1
			};
			var handler = await CreateHandlerAsync<LabelHandler>(label);

			await InvokeOnMainThreadAsync(() =>
			{
				var platformLabel = handler.PlatformView;
				handler.PlatformArrange(new Rect(0, 0, 120, 200));
				platformLabel.LayoutIfNeeded();

				label.MaxLines = -1;
				Assert.Null(platformLabel.AttributedText.GetAttribute(UIStringAttributeKey.BaselineOffset, 0, out _));
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ReplacingCompensatedTextWithSpansDoesNotCarryOverBaselineOffset(bool resize)
		{
			var label = new Label { Text = "Plain text", LineHeight = 2, MaxLines = 1 };
			var handler = await CreateHandlerAsync<LabelHandler>(label);

			await InvokeOnMainThreadAsync(() =>
			{
				var platformLabel = handler.PlatformView;
				handler.PlatformArrange(new Rect(0, 0, 240, 100));
				platformLabel.LayoutIfNeeded();
				Assert.NotNull(platformLabel.AttributedText.GetAttribute(UIStringAttributeKey.BaselineOffset, 0, out _));

				label.FormattedText = new FormattedString { Spans = { new Span { Text = "Formatted text" } } };
				Assert.Equal("Formatted text", platformLabel.AttributedText.Value);

				if (resize)
				{
					handler.PlatformArrange(new Rect(0, 0, 200, 100));
					platformLabel.LayoutIfNeeded();
					Assert.Equal(200, platformLabel.Bounds.Width);
				}
				else
				{
					label.Padding = new Thickness(20, 0);
				}

				Assert.Null(platformLabel.AttributedText.GetAttribute(UIStringAttributeKey.BaselineOffset, 0, out _));

				label.Text = "Plain text again";
				Assert.NotNull(platformLabel.AttributedText.GetAttribute(UIStringAttributeKey.BaselineOffset, 0, out _));
			});
		}

		[Fact(DisplayName = "Using TailTruncation LineBreakMode changes MaxLines")]
		public async Task UsingTailTruncationSetMaxLines()
		{
			var label = new Label()
			{
				Text = "Lorem ipsum dolor sit amet, consectetur adipiscing elit",
				LineBreakMode = LineBreakMode.TailTruncation,
			};

			var handler = await CreateHandlerAsync<LabelHandler>(label);

			var platformLabel = GetPlatformLabel(handler);

			await InvokeOnMainThreadAsync((System.Action)(() =>
			{
				Assert.Equal(1, GetPlatformMaxLines(handler));
				Assert.Equal(LineBreakMode.TailTruncation.ToPlatform(), GetPlatformLineBreakMode(handler));
			}));
		}

		UILabel GetPlatformLabel(LabelHandler labelHandler) =>
			(UILabel)labelHandler.PlatformView;

		UILineBreakMode GetPlatformLineBreakMode(LabelHandler labelHandler) =>
			GetPlatformLabel(labelHandler).LineBreakMode;

		int GetPlatformMaxLines(LabelHandler labelHandler) =>
 			(int)GetPlatformLabel(labelHandler).Lines;

		double GetPlatformCharacterSpacing(LabelHandler labelHandler)
		{
			var attributedText = GetPlatformLabel(labelHandler).AttributedText;
			var characterSpacing = attributedText.GetCharacterSpacing();
			return characterSpacing;
		}

		Task<bool> GetPlatformIsVisible(LabelHandler labelHandler)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var nativeView = GetPlatformLabel(labelHandler);
				return !nativeView.Hidden;
			});
		}

		double GetPlatformLineHeight(LabelHandler labelHandler)
		{
			var attributedText = GetPlatformLabel(labelHandler).AttributedText;
			var lineHeight = attributedText.GetLineHeight();
			return lineHeight;
		}

		TextDecorations GetPlatformTextDecorations(LabelHandler labelHandler)
		{
			var attributedText = GetPlatformLabel(labelHandler).AttributedText;
			var textDecorations = attributedText.GetTextDecorations();
			return textDecorations;
		}

		Task<float> GetPlatformOpacity(LabelHandler labelHandler)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var nativeView = GetPlatformLabel(labelHandler);
				return (float)nativeView.Alpha;
			});
		}
		public static IEnumerable<object[]> GetCharacterSpacingWithLineHeightWithTextDecorationsWorksTestData()
		{
			var label1 = new Label()
			{
				Text = "This is label tests.",
				CharacterSpacing = 5d,
				LineHeight = 1.5d,
				TextDecorations = TextDecorations.Underline
			};

			var label2 = new Label()
			{
				Text = "This is label tests.",
				CharacterSpacing = 5d,
				LineHeight = 1.5d,
				TextDecorations = TextDecorations.Strikethrough
			};

			var label3 = new Label()
			{
				FormattedText = new FormattedString(),
				CharacterSpacing = 5d,
				LineHeight = 1.5d,
				TextDecorations = TextDecorations.Underline
			};
			label3.AddLogicalChild(
				new Span()
				{
					Text = "This is label tests.",
					CharacterSpacing = 5d,
					LineHeight = 1.5d,
					TextDecorations = TextDecorations.Underline
				}
			);

			var label4 = new Label()
			{
				TextType = TextType.Html,
				Text = "<h1>This is label tests.</h1>",
				CharacterSpacing = 5d,
				LineHeight = 1.5d,
				TextDecorations = TextDecorations.Underline
			};

			return new List<object[]>()
			{
				new object[] { label1, 5d, 1.5d, TextDecorations.Underline },
				new object[] { label2, 5d, 1.5d, TextDecorations.Strikethrough },
				new object[] { label3, 0d, 0d, TextDecorations.None },
				new object[] { label4, 5d, 1.5d, TextDecorations.Underline }
			};
		}

		[Theory(DisplayName = "Using CharacterSpacing with LineHeight and TextDecorations works Correctly")]
		[MemberData(nameof(GetCharacterSpacingWithLineHeightWithTextDecorationsWorksTestData))]
		public async Task CharacterSpacingWithLineHeightWithTextDecorationsWorksCorrectly(Label label, double expectedCharacterSpacing, double expectedLineHeight, TextDecorations expectedTextDecorations)
		{
			var handler = await CreateHandlerAsync<LabelHandler>(label);
			var actualCharacterSpacing = await InvokeOnMainThreadAsync(() => GetPlatformCharacterSpacing(handler));
			Assert.Equal(expectedCharacterSpacing, actualCharacterSpacing);
			var actualLineHeight = await InvokeOnMainThreadAsync(() => GetPlatformLineHeight(handler));
			Assert.Equal(expectedLineHeight, actualLineHeight);
			var actualTextDecorations = await InvokeOnMainThreadAsync(() => GetPlatformTextDecorations(handler));
			Assert.Equal(expectedTextDecorations, actualTextDecorations);
		}
	}
}
