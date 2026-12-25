using System;
using System.Threading.Tasks;
using Foundation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using ObjCRuntime;
using UIKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class LabelHandlerTests
	{
		[Fact(DisplayName = "Horizontal TextAlignment Updates Correctly")]
		public async Task HorizontalTextAlignmentInitializesCorrectly()
		{
			var xplatHorizontalTextAlignment = TextAlignment.End;

			var labelStub = new LabelStub()
			{
				Text = "Test",
				HorizontalTextAlignment = xplatHorizontalTextAlignment
			};

			UITextAlignment expectedValue = UITextAlignment.Right;

			var values = await GetValueAsync(labelStub, (handler) =>
			{
				return new
				{
					ViewValue = labelStub.HorizontalTextAlignment,
					PlatformViewValue = GetNativeHorizontalTextAlignment(handler)
				};
			});

			Assert.Equal(xplatHorizontalTextAlignment, values.ViewValue);
			values.PlatformViewValue.AssertHasFlag(expectedValue);
		}

		[Fact(DisplayName = "Padding Initializes Correctly")]
		public async Task PaddingInitializesCorrectly()
		{
			var label = new LabelStub()
			{
				Text = "Test",
				Padding = new Thickness(5, 10, 15, 20)
			};

			var handler = await CreateHandlerAsync(label);
			var insets = ((MauiLabel)handler.PlatformView).TextInsets;

			Assert.Equal(5, insets.Left);
			Assert.Equal(10, insets.Top);
			Assert.Equal(15, insets.Right);
			Assert.Equal(20, insets.Bottom);
		}

		[Fact(DisplayName = "TextDecorations Initializes Correctly")]
		public async Task TextDecorationsInitializesCorrectly()
		{
			var xplatTextDecorations = TextDecorations.Underline;

			var labelHandler = new LabelStub()
			{
				Text = "Test", // Native values won't actually apply unless there's text
				TextDecorations = xplatTextDecorations
			};

			var values = await GetValueAsync(labelHandler, (handler) =>
			{
				return new
				{
					ViewValue = labelHandler.TextDecorations,
					GetPlatformLabel(handler).AttributedText
				};
			});

			Assert.Equal(xplatTextDecorations, values.ViewValue);
			values.AttributedText.AssertHasUnderline();
		}

		[Fact]
		[Category(TestCategory.TextFormatting)]
		public async Task CanSetAlignmentAndLineHeight()
		{
			// Verifying that setting LineHeight (which requires an attributed string on iOS)
			// doesn't cancel out the text alignment value (which can be set without an attributed string)

			var xplatHorizontalTextAlignment = TextAlignment.End;
			double xplatLineHeight = 2;

			var label = new LabelStub()
			{
				Text = "Test",
				HorizontalTextAlignment = xplatHorizontalTextAlignment,
				LineHeight = xplatLineHeight
			};

			var expectedAlignment = UITextAlignment.Right;
			var expectedLineHeight = xplatLineHeight;

			var handler = await CreateHandlerAsync(label);
			var actualAlignment = await InvokeOnMainThreadAsync(() => GetNativeHorizontalTextAlignment(handler));
			var actualLineHeight = await InvokeOnMainThreadAsync(() => GetNativeLineHeight(handler));

			Assert.Equal(expectedLineHeight, actualLineHeight);
			Assert.Equal(expectedAlignment, actualAlignment);
		}

		[Fact]
		[Category(TestCategory.TextFormatting)]
		public async Task TextDecorationsAppliedWhenTextAdded()
		{
			TextDecorations xplatTextDecorations = TextDecorations.Underline;

			var label = new LabelStub() { TextDecorations = xplatTextDecorations }; // No text set

			var handler = await CreateHandlerAsync(label);

			label.Text = "Now we have text";
			await InvokeOnMainThreadAsync(() => handler.UpdateValue(nameof(label.Text)));

			var attributedText = await InvokeOnMainThreadAsync(() => GetAttributedText(handler));

			attributedText.AssertHasUnderline();
		}

		[Fact]
		[Category(TestCategory.TextFormatting)]
		public async Task LineHeightSurvivesTextDecorations()
		{
			TextDecorations xplatTextDecorations = TextDecorations.Underline;
			double xplatLineHeight = 2;
			var expectedLineHeight = xplatLineHeight;

			var label = new LabelStub() { Text = "test", LineHeight = xplatLineHeight };

			var handler = await CreateHandlerAsync(label);

			label.TextDecorations = xplatTextDecorations;
			await InvokeOnMainThreadAsync(() => handler.UpdateValue(nameof(label.TextDecorations)));

			var actualLineHeight = await InvokeOnMainThreadAsync(() => GetNativeLineHeight(handler));
			var attributedText = await InvokeOnMainThreadAsync(() => GetAttributedText(handler));

			Assert.Equal(expectedLineHeight, actualLineHeight);
			attributedText.AssertHasUnderline();
		}

		[Fact]
		[Category(TestCategory.TextFormatting)]
		public async Task LineHeightCentersGlyphsAndUpdatesWithFont()
		{
			var label = new LabelStub
			{
				Text = "Single line",
				LineHeight = 2,
				Font = Font.SystemFontOfSize(14)
			};

			var handler = await CreateHandlerAsync(label);
			var platformLabel = (MauiLabel)handler.PlatformView;

			await InvokeOnMainThreadAsync(() => handler.PlatformArrange(new Rect(0, 0, 200, 40)));
			var (initialOffset, initialLineHeight) = await InvokeOnMainThreadAsync(() =>
				(GetBaselineOffset(platformLabel), (double)platformLabel.Font.LineHeight));
			Assert.Equal(initialLineHeight / 2, initialOffset, 2);

			label.Font = Font.SystemFontOfSize(24);
			await InvokeOnMainThreadAsync(() => handler.UpdateValue(nameof(ILabel.Font)));

			var (updatedOffset, updatedLineHeight) = await InvokeOnMainThreadAsync(() =>
				(GetBaselineOffset(platformLabel), (double)platformLabel.Font.LineHeight));
			Assert.Equal(updatedLineHeight / 2, updatedOffset, 2);

			label.LineHeight = -1;
			await InvokeOnMainThreadAsync(() => handler.UpdateValue(nameof(ILabel.LineHeight)));

			Assert.Null(await InvokeOnMainThreadAsync(() =>
				platformLabel.AttributedText.GetAttribute(UIStringAttributeKey.BaselineOffset, 0, out _)));
		}

		static double GetBaselineOffset(MauiLabel label) =>
			((NSNumber)label.AttributedText.GetAttribute(UIStringAttributeKey.BaselineOffset, 0, out _)).DoubleValue;

		[Fact]
		[Category(TestCategory.TextFormatting)]
		public async Task UpdatingWrappedLabelLineHeightDoesNotAddBaselineOffset()
		{
			var label = new LabelStub
			{
				Text = "Lorem ipsum dolor sit amet, consectetur adipiscing elit. Lorem ipsum dolor sit amet, consectetur adipiscing elit.",
				LineHeight = 1
			};
			var handler = await CreateHandlerAsync(label);
			await InvokeOnMainThreadAsync(() =>
			{
				var platformLabel = (MauiLabel)handler.PlatformView;
				platformLabel.Lines = 0;
				platformLabel.LineBreakMode = UILineBreakMode.WordWrap;
				handler.PlatformArrange(new Rect(0, 0, 200, 250));

				label.LineHeight = 3;
				handler.UpdateValue(nameof(ILabel.LineHeight));

				Assert.Null(platformLabel.AttributedText.GetAttribute(UIStringAttributeKey.BaselineOffset, 0, out _));
			});
		}

		[Fact]
		[Category(TestCategory.TextFormatting)]
		public async Task UpdatingSingleLineLabelAfterArrangeKeepsBaselineCompensation()
		{
			var label = new LabelStub { Text = "Short text", LineHeight = 1 };
			var handler = await CreateHandlerAsync(label);
			await InvokeOnMainThreadAsync(() =>
			{
				var platformLabel = (MauiLabel)handler.PlatformView;
				platformLabel.Lines = 0;
				platformLabel.LineBreakMode = UILineBreakMode.WordWrap;
				handler.PlatformArrange(new Rect(0, 0, 200, 40));

				label.LineHeight = 2;
				handler.UpdateValue(nameof(ILabel.LineHeight));

				Assert.Equal((double)platformLabel.Font.LineHeight / 2, GetBaselineOffset(platformLabel), 2);
			});
		}

		[Fact]
		[Category(TestCategory.TextFormatting)]
		public async Task ResizingLabelAcrossWrappingThresholdUpdatesBaselineOffset()
		{
			var label = new LabelStub
			{
				Text = "Lorem ipsum dolor sit amet, consectetur adipiscing elit.",
				LineHeight = 2
			};
			var handler = await CreateHandlerAsync(label);
			await InvokeOnMainThreadAsync(() =>
			{
				var platformLabel = (MauiLabel)handler.PlatformView;
				platformLabel.Lines = 0;
				platformLabel.LineBreakMode = UILineBreakMode.WordWrap;
				platformLabel.Bounds = new CoreGraphics.CGRect(0, 0, 0, 0);
				handler.UpdateValue(nameof(ILabel.LineHeight));
				Assert.Null(platformLabel.AttributedText.GetAttribute(UIStringAttributeKey.BaselineOffset, 0, out _));

				handler.PlatformArrange(new Rect(0, 0, 120, 200));
				platformLabel.LayoutIfNeeded();
				Assert.Null(platformLabel.AttributedText.GetAttribute(UIStringAttributeKey.BaselineOffset, 0, out _));

				handler.PlatformArrange(new Rect(0, 0, 600, 200));
				platformLabel.LayoutIfNeeded();
				Assert.Equal((double)platformLabel.Font.LineHeight / 2, GetBaselineOffset(platformLabel), 2);

				handler.PlatformArrange(new Rect(0, 0, 0, 200));
				platformLabel.LayoutIfNeeded();
				Assert.Null(platformLabel.AttributedText.GetAttribute(UIStringAttributeKey.BaselineOffset, 0, out _));

				handler.PlatformArrange(new Rect(0, 0, 600, 200));
				platformLabel.LayoutIfNeeded();
				Assert.Equal((double)platformLabel.Font.LineHeight / 2, GetBaselineOffset(platformLabel), 2);

				handler.PlatformArrange(new Rect(0, 0, 120, 200));
				platformLabel.LayoutIfNeeded();
				Assert.Null(platformLabel.AttributedText.GetAttribute(UIStringAttributeKey.BaselineOffset, 0, out _));
				Assert.Equal(2, label.LineHeight);
			});
		}

		[Fact]
		[Category(TestCategory.TextFormatting)]
		public async Task ChangingCharacterSpacingAtFixedWidthUpdatesLineHeightBaselineOffset()
		{
			var label = new LabelStub { Text = "MMMMM MMMMM", LineHeight = 2 };
			var handler = await CreateHandlerAsync(label);

			await InvokeOnMainThreadAsync(() =>
			{
				var platformLabel = (MauiLabel)handler.PlatformView;
				platformLabel.Lines = 0;
				platformLabel.LineBreakMode = UILineBreakMode.WordWrap;
				handler.PlatformArrange(new Rect(0, 0, 240, 200));
				platformLabel.LayoutIfNeeded();
				Assert.Equal((double)platformLabel.Font.LineHeight / 2, GetBaselineOffset(platformLabel), 2);

				label.CharacterSpacing = 30;
				handler.UpdateValue(nameof(ILabel.CharacterSpacing));
				Assert.Equal(240, platformLabel.Bounds.Width);
				Assert.Null(platformLabel.AttributedText.GetAttribute(UIStringAttributeKey.BaselineOffset, 0, out _));

				label.CharacterSpacing = 0;
				handler.UpdateValue(nameof(ILabel.CharacterSpacing));
				Assert.Equal(240, platformLabel.Bounds.Width);
				Assert.Equal((double)platformLabel.Font.LineHeight / 2, GetBaselineOffset(platformLabel), 2);
			});
		}

		[Theory(DisplayName = "HorizontalTextAlignment adjusts for FlowDirection")]
		[InlineData(TextAlignment.Start, FlowDirection.LeftToRight, UITextAlignment.Left)]
		[InlineData(TextAlignment.End, FlowDirection.LeftToRight, UITextAlignment.Right)]
		[InlineData(TextAlignment.Start, FlowDirection.RightToLeft, UITextAlignment.Right)]
		[InlineData(TextAlignment.End, FlowDirection.RightToLeft, UITextAlignment.Left)]
		public async Task HorizontalTextAlignmentAdjustsForFlowDirection(TextAlignment alignment, FlowDirection flowDirection, UITextAlignment expected)
		{
			var label = new LabelStub
			{
				Text = "This is TEXT!",
				HorizontalTextAlignment = alignment,
				FlowDirection = flowDirection
			};


			var values = await GetValueAsync(label, (handler) =>
			{
				return new
				{
					ViewValue = label.HorizontalTextAlignment,
					PlatformViewValue = GetNativeHorizontalTextAlignment(handler)
				};
			});

			Assert.Equal(expected, values.PlatformViewValue);
		}

		UILabel GetPlatformLabel(LabelHandler labelHandler) =>
			(UILabel)labelHandler.PlatformView;

		string GetNativeText(LabelHandler labelHandler) =>
			GetPlatformLabel(labelHandler).Text;

		Color GetNativeTextColor(LabelHandler labelHandler) =>
			GetPlatformLabel(labelHandler).TextColor.ToColor();

		double GetNativeCharacterSpacing(LabelHandler labelHandler)
		{
			var platformLabel = GetPlatformLabel(labelHandler);
			var text = platformLabel.AttributedText;
			return text.GetCharacterSpacing();
		}

		async Task<NSAttributedString> GetAttributedText(LabelHandler labelHandler)
		{
			return await InvokeOnMainThreadAsync(() =>
			{
				var label = GetPlatformLabel(labelHandler);
				return label.AttributedText;
			});
		}

		UITextAlignment GetNativeHorizontalTextAlignment(LabelHandler labelHandler) =>
			GetPlatformLabel(labelHandler).TextAlignment;

		double GetNativeLineHeight(LabelHandler labelHandler)
		{
			var attrText = GetPlatformLabel(labelHandler).AttributedText;

			if (attrText == null)
				return new nfloat(-1.0f);

			var paragraphStyle = (NSParagraphStyle)attrText.GetAttribute(UIStringAttributeKey.ParagraphStyle, 0, out _);

			if (paragraphStyle == null)
				return new nfloat(-1.0f);

			return paragraphStyle.LineHeightMultiple;
		}
	}
}