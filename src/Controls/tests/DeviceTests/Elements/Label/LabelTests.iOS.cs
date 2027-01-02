using System.Collections.Generic;
using System.Threading.Tasks;
using Foundation;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using UIKit;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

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

		[Fact(DisplayName = "Text Changes With Default Formatting Don't Use AttributedText")]
		public async Task TextChangesWithDefaultFormattingDoNotUseAttributedText()
		{
			var label = new Label() { Text = "Initial" };

			var accesses = await InvokeOnMainThreadAsync(() =>
			{
				var handler = CreateHandler<AttributedTextCountingLabelHandler>(label);

				label.Text = "Updated";
				label.TextTransform = TextTransform.Uppercase;

				var platformLabel = (AttributedTextCountingLabel)handler.PlatformView;
				return (platformLabel.Reads, platformLabel.Writes);
			});

			// Reading AttributedText builds an attributed string from the plain text, and writing it replaces the text.
			Assert.Equal((0, 0), accesses);
		}

		class AttributedTextCountingLabel : MauiLabel
		{
			public int Reads { get; private set; }

			public int Writes { get; private set; }

			public override NSAttributedString AttributedText
			{
				get
				{
					Reads++;
					return base.AttributedText;
				}
				set
				{
					Writes++;
					base.AttributedText = value;
				}
			}
		}

		class AttributedTextCountingLabelHandler : LabelHandler
		{
			protected override MauiLabel CreatePlatformView() => new AttributedTextCountingLabel();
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
