using System.Collections.Generic;
using System.Threading.Tasks;
using Foundation;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Handlers;
using UIKit;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests
{
	public partial class LabelTests
	{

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

		static Label CreateFormattedLabel(TextDecorations textDecorations, Span secondSpan = null)
		{
			var formattedString = new FormattedString();
			formattedString.Spans.Add(new Span { Text = "First span, " });
			formattedString.Spans.Add(secondSpan ?? new Span { Text = "second span" });

			return new Label
			{
				TextDecorations = textDecorations,
				FormattedText = formattedString
			};
		}

		[Theory(DisplayName = "Label TextDecorations Apply To FormattedText Spans")]
		[InlineData(TextDecorations.Underline)]
		[InlineData(TextDecorations.Strikethrough)]
		[InlineData(TextDecorations.None)]
		public async Task LabelTextDecorationsApplyToFormattedTextSpans(TextDecorations textDecorations)
		{
			var label = CreateFormattedLabel(textDecorations);

			var handler = await CreateHandlerAsync<LabelHandler>(label);
			var actualTextDecorations = await InvokeOnMainThreadAsync(() => GetPlatformTextDecorations(handler));

			Assert.Equal(textDecorations, actualTextDecorations);
		}

		[Fact(DisplayName = "Changing Label TextDecorations Updates FormattedText Spans")]
		public async Task ChangingLabelTextDecorationsUpdatesFormattedTextSpans()
		{
			var label = CreateFormattedLabel(TextDecorations.None);

			var handler = await CreateHandlerAsync<LabelHandler>(label);
			var actualTextDecorations = await InvokeOnMainThreadAsync(() =>
			{
				label.TextDecorations = TextDecorations.Underline;
				return GetPlatformTextDecorations(handler);
			});

			Assert.Equal(TextDecorations.Underline, actualTextDecorations);
		}

		[Fact(DisplayName = "Span TextDecorations Override Label TextDecorations")]
		public async Task SpanTextDecorationsOverrideLabelTextDecorations()
		{
			var label = CreateFormattedLabel(TextDecorations.Underline, new Span { Text = "second span", TextDecorations = TextDecorations.None });

			var handler = await CreateHandlerAsync<LabelHandler>(label);
			await InvokeOnMainThreadAsync(() => AssertSpanUnderlineStyles(handler, NSUnderlineStyle.Single, NSUnderlineStyle.None));
		}

		[Fact]
		public async Task ChangingSpanDecorationOverrideUpdatesOnlyThatSpan()
		{
			var secondSpan = new Span { Text = "second span" };
			var label = CreateFormattedLabel(TextDecorations.Underline, secondSpan);
			var handler = await CreateHandlerAsync<LabelHandler>(label);

			await InvokeOnMainThreadAsync(() =>
			{
				AssertSpanUnderlineStyles(handler, NSUnderlineStyle.Single, NSUnderlineStyle.Single);

				secondSpan.TextDecorations = TextDecorations.None;
				AssertSpanUnderlineStyles(handler, NSUnderlineStyle.Single, NSUnderlineStyle.None);

				secondSpan.ClearValue(Span.TextDecorationsProperty);
				AssertSpanUnderlineStyles(handler, NSUnderlineStyle.Single, NSUnderlineStyle.Single);
			});
		}

		void AssertSpanUnderlineStyles(LabelHandler handler, NSUnderlineStyle firstStyle, NSUnderlineStyle secondStyle)
		{
			var attributedText = GetPlatformLabel(handler).AttributedText;
			var first = (NSNumber)attributedText.GetAttribute(UIStringAttributeKey.UnderlineStyle, 0, out _);
			var second = (NSNumber)attributedText.GetAttribute(UIStringAttributeKey.UnderlineStyle, attributedText.Length - 1, out _);
			Assert.Equal((int)firstStyle, first?.Int32Value ?? 0);
			Assert.Equal((int)secondStyle, second?.Int32Value ?? 0);
		}

		[Theory(DisplayName = "Span tap region includes label padding")]
		[InlineData(false)]
		[InlineData(true)]
		public async Task SpanTapRegionIncludesLabelPadding(bool wrapped)
		{
			SetupBuilder();

			var span = new Span { Text = wrapped ? "Wrapped span text that needs several lines to be displayed in this label" : "Tap" };
			var label = new Label
			{
				Padding = new Thickness(40, 30, 0, 0),
				WidthRequest = 200,
				FormattedText = new FormattedString { Spans = { span } }
			};

			await CreateHandlerAndAddToWindow<LabelHandler>(label, async handler =>
			{
				await AssertEventually(() => ((ISpatialElement)span).Region.Contains(45, 35));

				var region = ((ISpatialElement)span).Region;
				Assert.False(region.Contains(5, 5));
				Assert.False(region.Contains(5, 35));
				Assert.False(region.Contains(45, 5));
			});
		}
	}
}
