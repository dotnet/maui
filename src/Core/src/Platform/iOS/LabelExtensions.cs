using Foundation;
using Microsoft.Maui.Graphics;
using ObjCRuntime;
using UIKit;

namespace Microsoft.Maui.Platform
{
	public static class LabelExtensions
	{
		static readonly NSString LineHeightOriginalBaselineOffsetKey = new("Microsoft.Maui.LineHeightOriginalBaselineOffset");

		public static void UpdateTextColor(this UILabel platformLabel, ITextStyle textStyle, UIColor? defaultColor = null)
		{
			// Default value of color documented to be black in iOS docs
			var textColor = textStyle.TextColor;
			platformLabel.TextColor = textColor.ToPlatform(defaultColor ?? ColorExtensions.LabelColor);
		}

		public static void UpdateCharacterSpacing(this UILabel platformLabel, ITextStyle textStyle)
		{
			if (textStyle.CharacterSpacing == 0 && HasNoFormattingToRemove(platformLabel))
				return;

			var textAttr = platformLabel.AttributedText?.WithCharacterSpacing(textStyle.CharacterSpacing);

			if (textAttr != null)
			{
				platformLabel.AttributedText = textAttr;
				if (platformLabel is MauiLabel { LineHeightMultiple: > 1 } mauiLabel)
					mauiLabel.UpdateLineHeightBaselineOffset(mauiLabel.LineHeightMultiple);
			}
		}

		public static void UpdateFont(this UILabel platformLabel, ITextStyle textStyle, IFontManager fontManager) =>
			platformLabel.UpdateFont(textStyle, fontManager, UIFont.LabelFontSize);

		public static void UpdateFont(this UILabel platformLabel, ITextStyle textStyle, IFontManager fontManager, double defaultSize)
		{
			var uiFont = fontManager.GetFont(textStyle.Font, defaultSize);
			platformLabel.Font = uiFont;
		}

		public static void UpdateHorizontalTextAlignment(this UILabel platformLabel, ILabel label)
		{
			platformLabel.TextAlignment = label.HorizontalTextAlignment.ToPlatformHorizontal(platformLabel.EffectiveUserInterfaceLayoutDirection);
		}

		// Don't use this method, it doesn't work. But we can't remove it.
		public static void UpdateVerticalTextAlignment(this UILabel platformLabel, ILabel label)
		{
			if (!platformLabel.Bounds.IsEmpty)
				platformLabel.InvalidateMeasure(label);
		}

		internal static void UpdateVerticalTextAlignment(this MauiLabel platformLabel, ILabel label)
		{
			platformLabel.VerticalAlignment = label.VerticalTextAlignment.ToPlatformVertical();
		}

		public static void UpdateIsTextSelectable(this MauiLabel platformLabel, ILabel label)
		{
			platformLabel.IsTextSelectable = label.IsTextSelectable;
		}

		public static void UpdatePadding(this MauiLabel platformLabel, ILabel label)
		{
			var previousInsets = platformLabel.TextInsets;
			platformLabel.TextInsets = new UIEdgeInsets(
				(float)label.Padding.Top,
				(float)label.Padding.Left,
				(float)label.Padding.Bottom,
				(float)label.Padding.Right);

			if (platformLabel.LineHeightMultiple > 1 &&
				(previousInsets.Left != platformLabel.TextInsets.Left || previousInsets.Right != platformLabel.TextInsets.Right))
			{
				platformLabel.UpdateLineHeightBaselineOffset(platformLabel.LineHeightMultiple);
			}
		}

		public static void UpdateTextDecorations(this UILabel platformLabel, ILabel label)
		{
			if (label.TextDecorations == TextDecorations.None && HasNoFormattingToRemove(platformLabel))
				return;

			var modAttrText = platformLabel.AttributedText?.WithDecorations(label.TextDecorations);

			if (modAttrText != null)
				platformLabel.AttributedText = modAttrText;
		}

		public static void UpdateLineHeight(this UILabel platformLabel, ILabel label)
		{
			if (label.LineHeight < 0 && HasNoFormattingToRemove(platformLabel))
				return;

			var modAttrText = platformLabel.AttributedText?.WithLineHeight(label.LineHeight);

			if (modAttrText is not null)
			{
				platformLabel.AttributedText = modAttrText;
				if (platformLabel is MauiLabel mauiLabel)
				{
					mauiLabel.LineHeightMultiple = label.LineHeight;
					mauiLabel.BaselineOffsetWidth = mauiLabel.Bounds.Width;
					mauiLabel.UpdateLineHeightBaselineOffset(label.LineHeight);
				}
			}
		}

		internal static void UpdateLineHeightBaselineOffset(this MauiLabel platformLabel, double lineHeight)
		{
			if (platformLabel.AttributedText is not { Length: > 0 } attributedText)
				return;

			NSMutableAttributedString? modAttrText = null;
			if (attributedText.GetAttribute(LineHeightOriginalBaselineOffsetKey, 0, out _) is not null)
			{
				modAttrText = new NSMutableAttributedString(attributedText);
				var range = new NSRange(0, modAttrText.Length);
				for (int index = 0; index < modAttrText.Length;)
				{
					var original = modAttrText.GetAttribute(LineHeightOriginalBaselineOffsetKey, index, out var originalRange);
					if (original is not null)
					{
						if (original is NSNull)
							modAttrText.RemoveAttribute(UIStringAttributeKey.BaselineOffset, originalRange);
						else
							modAttrText.AddAttribute(UIStringAttributeKey.BaselineOffset, original, originalRange);
					}

					index = (int)(originalRange.Location + originalRange.Length);
				}

				modAttrText.RemoveAttribute(LineHeightOriginalBaselineOffsetKey, range);
				platformLabel.AttributedText = modAttrText;
			}

			if (lineHeight <= 1 || platformLabel.Bounds.Width <= 0 || !IsSingleLine(platformLabel))
				return;

			modAttrText ??= new NSMutableAttributedString(attributedText);
			// UIKit places glyphs at the bottom of the enlarged line box.
			var offset = (double)platformLabel.Font.LineHeight * (lineHeight - 1) / 2;
			for (int index = 0; index < modAttrText.Length;)
			{
				var original = modAttrText.GetAttribute(UIStringAttributeKey.BaselineOffset, index, out var originalRange);
				modAttrText.AddAttribute(LineHeightOriginalBaselineOffsetKey, original ?? NSNull.Null, originalRange);
				var baseline = (original as NSNumber)?.DoubleValue ?? 0;
				modAttrText.AddAttribute(UIStringAttributeKey.BaselineOffset, NSNumber.FromDouble(baseline + offset), originalRange);
				index = (int)(originalRange.Location + originalRange.Length);
			}

			platformLabel.AttributedText = modAttrText;
		}

		static bool IsSingleLine(UILabel label)
		{
			var width = label.Bounds.Width;
			if (label.Lines == 1)
				return true;

			var singleLineHeight = label.SizeThatFits(new CoreGraphics.CGSize(nfloat.MaxValue, nfloat.MaxValue)).Height;
			var wrappedHeight = label.SizeThatFits(new CoreGraphics.CGSize(width, nfloat.MaxValue)).Height;
			return wrappedHeight <= singleLineHeight + 1;
		}

		// Default formatting only has to remove attributes that attributed text set earlier left behind. Skipping it
		// otherwise avoids building an attributed string from the plain text and replacing the text with a copy of it.
		static bool HasNoFormattingToRemove(UILabel platformLabel) =>
			platformLabel is MauiLabel { HasHadAttributedText: false };

		internal static void UpdateTextHtml(this UILabel platformLabel, string text)
		{
			var attr = new NSAttributedStringDocumentAttributes
			{
				DocumentType = NSDocumentType.HTML,
#if IOS17_5_OR_GREATER || MACCATALYST17_5_OR_GREATER
				CharacterEncoding = NSStringEncoding.UTF8
#else
				StringEncoding = NSStringEncoding.UTF8
#endif
			};

#pragma warning disable CS0618 // 'NSError.NSError()' is obsolete
			NSError nsError = new();
#pragma warning restore CS0618

			// NOTE: Sometimes this will crash with some sort of consistency error.
			// https://github.com/dotnet/maui/issues/25946
			// The caller should ensure that this extension is dispatched. We cannot
			// do it here as we need to re-apply the formatting and we cannot call
			// into Controls from Core.
			// This is observed with CarouselView 1 but not with 2, so hopefully this
			// will be just disappear once we switch.
#pragma warning disable CS8601
#pragma warning disable CS0618
			platformLabel.AttributedText = new NSAttributedString(text, attr, ref nsError);
#pragma warning restore CS0618
#pragma warning restore CS8601
		}

		internal static void UpdateTextPlainText(this UILabel platformLabel, IText label)
		{
			platformLabel.Text = label.Text;
		}
	}
}
