using System;
using System.Collections.Generic;
using Android.Content;
using Android.Graphics;
using Android.Text;
using Android.Text.Style;
using Android.Util;
using Android.Widget;
using Microsoft.Maui.Controls.Internals;
using ALayout = Android.Text.Layout;
using AAplication = Android.App.Application;

namespace Microsoft.Maui.Controls.Platform
{
	public static class FormattedStringExtensions
	{
		public static SpannableString ToSpannableString(this Label label)
			=> ToSpannableString(
				label.FormattedText,
				label.RequireFontManager(),
				label.Handler?.MauiContext?.Context,
				label.CharacterSpacing,
				label.HorizontalTextAlignment,
				label.ToFont(),
				label.TextColor,
				label.TextTransform,
				label.TextDecorations);

		public static SpannableString ToSpannableString(
			this FormattedString formattedString,
			IFontManager fontManager,
			Context? context = null,
			double defaultCharacterSpacing = 0d,
			TextAlignment defaultHorizontalAlignment = TextAlignment.Start,
			Font? defaultFont = null,
			Graphics.Color? defaultColor = null,
			TextTransform defaultTextTransform = TextTransform.Default,
			TextDecorations defaultTextDecorations = TextDecorations.None)
		{
			if (formattedString == null)
				return new SpannableString(string.Empty);

			BuildPlatformFormattedText(formattedString, fontManager, context, defaultCharacterSpacing, defaultFont, defaultColor, defaultTextTransform, defaultTextDecorations);
			return PlatformFormattedText.Build();
		}

		/// <summary>
		/// Sets the formatted text of the label on the TextView. The text and spans are built on the Java side,
		/// so no .NET peers are created for them.
		/// </summary>
		internal static void UpdateFormattedText(this TextView textView, Label label)
		{
			BuildPlatformFormattedText(
				label.FormattedText,
				label.RequireFontManager(),
				label.Handler?.MauiContext?.Context,
				label.CharacterSpacing,
				label.ToFont(),
				label.TextColor,
				label.TextTransform,
				label.TextDecorations);
			PlatformFormattedText.SetText(textView);
		}

		static void BuildPlatformFormattedText(
			FormattedString formattedString,
			IFontManager fontManager,
			Context? context,
			double defaultCharacterSpacing,
			Font? defaultFont,
			Graphics.Color? defaultColor,
			TextTransform defaultTextTransform,
			TextDecorations defaultTextDecorations)
		{
			var defaultFontSize = defaultFont?.Size ?? fontManager.DefaultFontSize;
			var fontContext = context ?? AAplication.Context;
			PlatformFormattedText.Begin(context, fontContext, (float)defaultFontSize);

			var spans = formattedString.Spans;
			for (int i = 0; i < spans.Count; i++)
			{
				Span span = spans[i];
				var text = span.Text;
				if (text == null)
					continue;

				int flags = 0;

				var textColor = span.TextColor ?? defaultColor;
				int foregroundColor = 0;
				if (textColor is not null)
				{
					flags |= PlatformFormattedText.ForegroundColor;
					foregroundColor = textColor.ToPlatform().ToArgb();
				}

				var spanBackgroundColor = span.BackgroundColor;
				int backgroundColor = 0;
				if (spanBackgroundColor is not null)
				{
					flags |= PlatformFormattedText.BackgroundColor;
					backgroundColor = spanBackgroundColor.ToPlatform().ToArgb();
				}

				var lineHeight = span.LineHeight;
				if (lineHeight >= 0)
					flags |= PlatformFormattedText.LineHeight;

				var characterSpacing = span.IsSet(Span.CharacterSpacingProperty)
					? span.CharacterSpacing
					: defaultCharacterSpacing;
				characterSpacing = Math.Max(0, characterSpacing);

				var font = span.GetEffectiveFont(defaultFontSize, defaultFont);
				Typeface? typeface = null;
				float fontSize = 0;
				if (!font.IsDefault)
				{
					flags |= PlatformFormattedText.Font;
					typeface = font.ToTypeface(fontManager);
					fontSize = (float)fontManager.GetFontSize(font).Value;
				}

				var textDecorations = span.IsSet(Span.TextDecorationsProperty)
					? span.TextDecorations
					: defaultTextDecorations;
				if ((textDecorations & TextDecorations.Strikethrough) != 0)
					flags |= PlatformFormattedText.Strikethrough;

				int decorationColor = 0;
				float decorationThicknessPixels = -1f;
				if ((textDecorations & TextDecorations.Underline) != 0)
				{
					// A decoration color or thickness draws the underline in its own color / thickness (API 29+; below that the span
					// falls back to the standard text-colored underline). Android has no public API for a strikethrough color or
					// thickness, so strikethrough stays as it is.
					var spanDecorationColor = span.TextDecorationColor;
					var decorationThickness = span.TextDecorationThickness;
					if (spanDecorationColor is not null || decorationThickness > 0)
					{
						flags |= PlatformFormattedText.CustomUnderline;
						if (spanDecorationColor is not null)
						{
							flags |= PlatformFormattedText.UnderlineColor;
							decorationColor = spanDecorationColor.ToPlatform().ToArgb();
						}
						if (decorationThickness > 0)
							decorationThicknessPixels = (float)(decorationThickness * fontContext.GetDisplayDensity());
					}
					else
					{
						flags |= PlatformFormattedText.Underline;
					}
				}

				PlatformFormattedText.AppendSpan(
					GetTransformedSpanText(span, defaultTextTransform),
					flags,
					foregroundColor,
					backgroundColor,
					(float)lineHeight,
					characterSpacing.ToEm(),
					typeface,
					font.AutoScalingEnabled,
					fontSize,
					decorationColor,
					decorationThicknessPixels);
			}
		}

		static string GetTransformedSpanText(Span span, TextTransform defaultTransform)
		{
			var transform = span.TextTransform;
			return TextTransformUtilities.GetTransformedText(span.Text, transform != TextTransform.Default ? transform : defaultTransform);
		}

		internal static void RecalculateSpanPositions(this TextView textView, Label element, Graphics.Size finalSize)
		{
			var spans = element.FormattedText.Spans;
			var layout = textView.Layout;
			if (finalSize.Width <= 0 || finalSize.Height <= 0 || layout is null)
				return;

			var lastLayoutLine = layout.LineCount - 1;
			if (lastLayoutLine < 0)
				return;

			var layoutEndOffset = layout.GetLineEnd(lastLayoutLine);
			var padding = element.Padding;
			var context = textView.Context;
			var padLeft = (int)context.ToPixels(padding.Left);
			var padTop = (int)context.ToPixels(padding.Top);
			var transform = element.TextTransform;

			// A Span can occur more than once; clear stale regions before assigning any visible occurrence.
			for (var i = 0; i < spans.Count; i++)
				((ISpatialElement)spans[i]).Region = default;

			// The native builder appends the same transformed UTF-16 text for each span.
			var offset = 0;
			for (var i = 0; i < spans.Count && offset < layoutEndOffset; i++)
			{
				var span = spans[i];
				var end = offset + GetTransformedSpanText(span, transform).Length;
				if (end > offset)
					((ISpatialElement)span).Region = GetSpanRegion(layout, offset, end, lastLayoutLine, layoutEndOffset, padLeft, padTop);
				offset = end;
			}
		}

#pragma warning disable CS0618 // Type or member is obsolete
		public static void RecalculateSpanPositions(this TextView textView, Label element, SpannableString spannableString, SizeRequest finalSize)
#pragma warning restore CS0618 // Type or member is obsolete
		{
			if (element?.FormattedText?.Spans is null || element.FormattedText.Spans.Count == 0)
				return;

			var labelWidth = finalSize.Request.Width;
			if (labelWidth <= 0 || finalSize.Request.Height <= 0)
				return;

			if (spannableString == null || spannableString.IsDisposed())
				return;

			var layout = textView.Layout;
			if (layout == null)
				return;

			// Fix for https://github.com/dotnet/maui/issues/35755: skip spans in the
			// ellipsized tail to avoid IndexOutOfBoundsException.
			var lastLayoutLine = layout.LineCount - 1;
			if (lastLayoutLine < 0)
				return;
			var layoutEndOffset = layout.GetLineEnd(lastLayoutLine);

			int next = 0;
			int count = 0;

			var padding = element.Padding;
			var padLeft = (int)textView.Context.ToPixels(padding.Left);
			var padTop = (int)textView.Context.ToPixels(padding.Top);

#pragma warning disable CA1416
			var strlen = spannableString.Length();
#pragma warning restore CA1416

			for (int i = 0; i < strlen; i = next)
			{
				var type = Java.Lang.Class.FromType(typeof(Java.Lang.Object));

				var span = element.FormattedText.Spans[count];

				count++;

				if (string.IsNullOrEmpty(span.Text))
					continue;

				// Find the next span
				next = spannableString.NextSpanTransition(i, spannableString.Length(), type);

				// Get all spans in the range - Android can have overlapping spans				
				var spans = spannableString.GetSpans(i, next, type);

				if (spans is null || spans.Length == 0)
					continue;

				var startSpan = spans[0];
				var endSpan = spans[spans.Length - 1];

				var spanStartOffset = spannableString.GetSpanStart(startSpan);
				var spanEndOffset = spannableString.GetSpanEnd(endSpan);

				// Safe for TailTruncation only: both offsets share the same string prefix.
				if (spanStartOffset >= layoutEndOffset)
					continue;

				((ISpatialElement)span).Region =
					GetSpanRegion(layout, spanStartOffset, spanEndOffset, lastLayoutLine, layoutEndOffset, padLeft, padTop);
			}
		}

		static Region GetSpanRegion(ALayout layout, int spanStartOffset, int spanEndOffset, int lastLayoutLine, int layoutEndOffset, int padLeft, int padTop)
		{
			var spanStartLine = layout.GetLineForOffset(spanStartOffset);
			var spanEndLine = layout.GetLineForOffset(Math.Min(spanEndOffset, layoutEndOffset - 1));

			// Some OEM Layout subclasses don't cap GetLineForOffset at lineCount - 1 (#35755).
			spanEndLine = Math.Min(spanEndLine, lastLayoutLine);

			var spanRectangles = new List<Graphics.Rect>();
			for (var curLine = spanStartLine; curLine <= spanEndLine; curLine++)
			{
				var startOffset = curLine == spanStartLine ? spanStartOffset : layout.GetLineStart(curLine);
				var spanStartX = (int)layout.GetPrimaryHorizontal(startOffset);

				// GetLineVisibleEnd is exclusive; use the offset of the last visible character.
				var endOffset = curLine == spanEndLine ? spanEndOffset : layout.GetLineVisibleEnd(curLine) - 1;
				var validEndOffset = Math.Min(endOffset, layout.GetLineEnd(curLine));
				var spanEndX = (int)layout.GetSecondaryHorizontal(validEndOffset);

				var spanWidth = Math.Abs(spanEndX - spanStartX);
				if (spanWidth > 1)
				{
					var lineTop = layout.GetLineTop(curLine);
					var lineHeight = layout.GetLineTop(curLine + 1) - lineTop;
					var spanLeftX = Math.Min(spanStartX, spanEndX);
					spanRectangles.Add(new Graphics.Rect(spanLeftX + padLeft, lineTop + padTop, spanWidth, lineHeight));
				}
			}

			return Region.FromRectangles(spanRectangles).Inflate(10);
		}
	}
}