#if __MACOS__
using AppKit;
#else
using NSStringAttributeKey = UIKit.UIStringAttributeKey;
#endif
using Microsoft.Maui.Graphics.Text;
using CoreText;
using Foundation;

namespace Microsoft.Maui.Graphics.Platform
{
	public static class AttributedTextExtensions
	{
		// Core Text can render the standard strikethrough attribute itself (undocumented), but it
		// does not inherit the CGContext fill used by the canvas. Combining the standard key with
		// the canvas decoration pass would also paint the strike twice, darkening translucent text.
		// The canvas path tags runs with this private marker and draws the decoration itself; the
		// public conversion keeps the standard key for UIKit/AppKit consumers.
		internal static readonly NSString MauiStrikethroughAttribute = new("org.dotnet.maui.graphics.strikethrough");

		public static NSAttributedString AsNSAttributedString(
			this IAttributedText target,
			IFont contextFont = null,
			float contextFontSize = 12f,
			string contextFontColor = null,
			bool coreTextCompatible = false)
			=> CreateAttributedString(target, contextFont, contextFontSize, contextFontColor, coreTextCompatible, forCanvas: false);

		internal static NSAttributedString AsNSAttributedStringForCanvas(
			this IAttributedText target,
			IFont contextFont = null,
			float contextFontSize = 12f,
			string contextFontColor = null)
			=> CreateAttributedString(target, contextFont, contextFontSize, contextFontColor, coreTextCompatible: true, forCanvas: true);

		static NSAttributedString CreateAttributedString(
			IAttributedText target,
			IFont contextFont,
			float contextFontSize,
			string contextFontColor,
			bool coreTextCompatible,
			bool forCanvas)
		{
			if (target != null)
			{
				var defaultAttributes = GetDefaultAttributes(contextFont, contextFontSize, contextFontColor);
				var attributedString = new NSMutableAttributedString(target.Text, defaultAttributes);

				var runs = target.Runs;
				if (runs != null)
				{
					if (Text.AttributedTextExtensions.NeedsAttributeRangeComposition(runs))
					{
						var start = 0;
						var length = target.Text.Length;
						while (start < length)
						{
							var end = Text.AttributedTextExtensions.GetAttributeRangeEnd(runs, start, length, out var attributes);
							if (attributes != null)
								AddAttributes(attributedString, attributes, start, end - start, contextFont, contextFontSize, contextFontColor, coreTextCompatible, forCanvas);

							start = end;
						}
					}
					else
					{
						for (var i = 0; i < runs.Count; i++)
						{
							var run = runs[i];
							AddAttributes(attributedString, run.Attributes, run.Start, run.Length, contextFont, contextFontSize, contextFontColor, coreTextCompatible, forCanvas);
						}
					}
				}

				return attributedString;
			}

			return null;
		}

		private static CTStringAttributes GetDefaultAttributes(
			IFont contextFont = null,
			float contextFontSize = 12f,
			string contextFontColor = null)
		{
			var ctattributes = new CTStringAttributes();

			var font = contextFont?.ToCTFont(contextFontSize) ?? FontExtensions.GetDefaultCTFont(contextFontSize);

			ctattributes.Font = font;

			if (contextFontColor != null)
				ctattributes.ForegroundColor = contextFontColor.Parse().ToCGColor();

			return ctattributes;
		}

		private static void AddAttributes(
			NSMutableAttributedString attributedString,
			Text.ITextAttributes attributes,
			int start,
			int length,
			IFont contextFont,
			float contextFontSize,
			string contextFontColor,
			bool coreTextCompatible,
			bool forCanvas)
		{
			var ctattributes = new CTStringAttributes();

			var font = contextFont?.ToCTFont(contextFontSize) ?? FontExtensions.GetDefaultCTFont(contextFontSize);

			if (attributes.GetBold() && attributes.GetItalic())
			{
				font = font.WithSymbolicTraits(
					contextFontSize,
					CTFontSymbolicTraits.Bold | CTFontSymbolicTraits.Italic,
					CTFontSymbolicTraits.Bold | CTFontSymbolicTraits.Italic);
			}
			else if (attributes.GetBold())
			{
				font = font.WithSymbolicTraits(contextFontSize, CTFontSymbolicTraits.Bold, CTFontSymbolicTraits.Bold);
			}
			else if (attributes.GetItalic())
			{
				font = font.WithSymbolicTraits(contextFontSize, CTFontSymbolicTraits.Italic, CTFontSymbolicTraits.Italic);
			}

			ctattributes.Font = font;

			if (attributes.GetUnderline())
				ctattributes.UnderlineStyle = CTUnderlineStyle.Single;

			var foreground = attributes.GetForegroundColor();
			if (foreground != null)
				ctattributes.ForegroundColor = foreground.Parse().ToCGColor();
			else
			{
				if (contextFontColor != null)
					ctattributes.ForegroundColor = contextFontColor.Parse().ToCGColor();
				else
					ctattributes.ForegroundColorFromContext = true;
			}

			var background = attributes.GetBackgroundColor();
			if (background != null)
				ctattributes.BackgroundColor = background.Parse().ToCGColor();

			attributedString.AddAttributes(ctattributes, new NSRange(start, length));

			NSMutableDictionary dictionary = null;

			// CTStringAttributes has no strikethrough property, so the attribute goes on the platform
			// dictionary with the same single style the underline uses. The canvas path uses a private
			// marker because Core Text would otherwise render the standard key a second time and ignore
			// the context fill; the public conversion keeps the standard key.
			if (attributes.GetStrikethrough())
			{
				if (dictionary == null)
					dictionary = new NSMutableDictionary();
				dictionary.Add(
					forCanvas ? MauiStrikethroughAttribute : NSStringAttributeKey.StrikethroughStyle,
					NSNumber.FromInt32((int)NSUnderlineStyle.Single));
			}

#if MONOMAC
#if DEBUG
			var previousCheckStatus = NSApplication.CheckForIllegalCrossThreadCalls;
			NSApplication.CheckForIllegalCrossThreadCalls = false;
#endif

			if (attributes.GetUnorderedList())
			{
				var paragraphStyle = new NSMutableParagraphStyle ();

				var textLists = new NSTextList[1];

				var marker = "{disc}";

				switch (attributes.GetMarker())
				{
					case MarkerType.Hyphen:
						marker = "{hyphen}";
						break;
					case MarkerType.OpenCircle:
						marker = "{circle}";
						break;
				}

				textLists [0] = new NSTextList (marker, NSTextListOptions.PrependEnclosingMarker);
				paragraphStyle.SetTextLists(textLists);

				if (dictionary == null) dictionary = new NSMutableDictionary ();
				dictionary.Add(NSStringAttributeKey.ParagraphStyle, paragraphStyle);
			}

#if DEBUG
			NSApplication.CheckForIllegalCrossThreadCalls = previousCheckStatus;
#endif
#endif

#if MONOMAC
			if (!coreTextCompatible)
			{
				if (attributes.GetSuperscript())
				{
					if (dictionary == null) dictionary = new NSMutableDictionary();
					dictionary.Add(NSStringAttributeKey.Superscript, NSNumber.FromInt32(1));
				}

				if (attributes.GetSubscript())
				{
					if (dictionary == null) dictionary = new NSMutableDictionary();
					dictionary.Add(NSStringAttributeKey.Superscript, NSNumber.FromInt32(-1));
				}
			}
			else
			{
#endif
			if (attributes.GetSuperscript())
			{
				if (dictionary == null)
					dictionary = new NSMutableDictionary();
				dictionary.Add(NSStringAttributeKey.BaselineOffset, NSNumber.FromFloat(contextFontSize * .5f));
			}

			if (attributes.GetSubscript())
			{
				if (dictionary == null)
					dictionary = new NSMutableDictionary();
				dictionary.Add(NSStringAttributeKey.BaselineOffset, NSNumber.FromFloat(-contextFontSize * .2f));
			}

#if MONOMAC
		}
#endif

			if (dictionary != null)
				attributedString.AddAttributes(dictionary, new NSRange(start, length));
		}
	}
}
