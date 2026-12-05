using Android.Text;
using Android.Views;
using Android.Widget;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Handlers
{
	public partial class LabelHandler : ViewHandler<ILabel, TextView>
	{
		// The font and kind of text that the line spacing of the last LineHeight mapping was computed for
		(float FontSpacing, bool IsSpanned)? _lineHeightSource;

		protected override TextView CreatePlatformView()
			=> RuntimeFeature.IsAppCompatLabelEnabled ? new MauiTextView(Context) : new MauiFrameworkTextView(Context);

		public override void PlatformArrange(Rect frame)
		{
			this.PrepareForTextViewArrange(frame);
			base.PlatformArrange(frame);
		}

		public override Size GetDesiredSize(double widthConstraint, double heightConstraint)
		{
			// The line spacing depends on the font and on whether the text is spanned, which can change after
			// LineHeight was mapped (for example in a Font mapping that runs later). Map LineHeight again then,
			// through the mapper, so that Controls' rules and app customizations of the mapping still apply.
			if (_lineHeightSource is { } lineHeightSource && GetLineHeightSource(PlatformView) is var currentSource && currentSource != lineHeightSource)
			{
				_lineHeightSource = currentSource;
				UpdateValue(nameof(ILabel.LineHeight));
			}

			var size = base.GetDesiredSize(widthConstraint, heightConstraint);

			// Android TextView reports full available width instead of actual text width when
			// text wraps to multiple lines, causing incorrect positioning for non-Fill alignments.
			// We narrow the desired width to the widest rendered line, but only when that narrowing
			// won't cause re-wrapping that exceeds MaxLines and truncates visible text.
			if (VirtualView.HorizontalLayoutAlignment != Primitives.LayoutAlignment.Fill &&
				PlatformView?.Layout is Layout layout &&
				layout.LineCount > 1 &&
				PlatformView.Ellipsize == null)
			{
				float maxLineWidth = 0;
				float maxLineRight = 0;
				for (int i = 0; i < layout.LineCount; i++)
				{
					float lineWidth = layout.GetLineWidth(i);
					if (lineWidth > maxLineWidth)
						maxLineWidth = lineWidth;

					// GetLineRight() captures the true visual right edge, including RTL/bidi
					// offsets that GetLineWidth() can under-report for non-left-anchored text.
					float lineRight = layout.GetLineRight(i);
					if (lineRight > maxLineRight)
					{
						maxLineRight = lineRight;
					}
				}

				if (maxLineWidth > 0)
				{
					// If any line's visual right edge exceeds the computed content width,
					// narrowing to that width would clip the text (e.g. RTL/bidi in an RTL
					// container). Return the original size without an extra measure pass.
					if (maxLineRight > maxLineWidth)
					{
						return size;
					}

					var actualWidth = Context.FromPixels(maxLineWidth + PlatformView.PaddingLeft + PlatformView.PaddingRight);
					if (actualWidth < size.Width)
					{
						// When MaxLines is constrained, verify that narrowing doesn't cause the text
						// to re-wrap into more lines than MaxLines allows (which would truncate text).
						// Re-measure at exactly the pixel width the view will be arranged at.
						if (PlatformView.MaxLines != int.MaxValue)
						{
							var narrowedPx = (int)Context.ToPixels(actualWidth);

							// AtMost mirrors how the layout pass constrains width, ensuring the
							// re-measurement reflects the same wrapping behaviour the view will
							// experience when arranged at actualWidth.
							PlatformView.Measure(
								MeasureSpecMode.AtMost.MakeMeasureSpec(narrowedPx),
								MeasureSpecMode.Unspecified.MakeMeasureSpec(0));

							// Fail-safe: if Layout is null after re-measurement we cannot verify
							// that truncation won't occur, so return the original size.
							var measuredLayout = PlatformView.Layout;

							if (measuredLayout is null || measuredLayout.LineCount > PlatformView.MaxLines)
							{
								return size; // Narrowing causes truncation (or unverifiable); return original size
							}
						}

						return new Size(actualWidth, size.Height);
					}
				}
			}

			return size;
		}

		internal static void MapBackground(ILabelHandler handler, ILabel label)
		{
			var platformView = handler.PlatformView;
			if (platformView is null)
				return;

			if (label.Background.IsNullOrEmpty())
			{
				if (platformView.Background is MauiDrawable mauiDrawable)
				{
					platformView.Background = null;
					mauiDrawable.Dispose();
				}
				else
				{
					platformView.Background = null;
				}

				return;
			}

			platformView.UpdateBackground(label);
		}

		public static void MapText(ILabelHandler handler, ILabel label)
		{
			handler.PlatformView?.UpdateTextPlainText(label);
		}

		public static void MapTextColor(ILabelHandler handler, ILabel label)
		{
			handler.PlatformView?.UpdateTextColor(label);
		}

		public static void MapCharacterSpacing(ILabelHandler handler, ILabel label)
		{
			handler.PlatformView?.UpdateCharacterSpacing(label);
		}

		public static void MapHorizontalTextAlignment(ILabelHandler handler, ILabel label)
		{
			handler.PlatformView?.UpdateHorizontalTextAlignment(label);
		}

		public static void MapVerticalTextAlignment(ILabelHandler handler, ILabel label)
		{
			handler.PlatformView?.UpdateVerticalTextAlignment(label);
		}

		public static void MapPadding(ILabelHandler handler, ILabel label)
		{
			handler.PlatformView?.UpdatePadding(label);
		}

		public static void MapTextDecorations(ILabelHandler handler, ILabel label)
		{
			handler.PlatformView?.UpdateTextDecorations(label);
		}

		public static void MapIsTextSelectable(ILabelHandler handler, ILabel label)
		{
			handler.PlatformView?.UpdateIsTextSelectable(label);
		}

		public static void MapFont(ILabelHandler handler, ILabel label)
		{
			var fontManager = handler.GetRequiredService<IFontManager>();

			handler.PlatformView?.UpdateFont(label, fontManager);

			// The line spacing of plain text is computed from the font
			handler.UpdateValue(nameof(ILabel.LineHeight));
		}

		public static void MapLineHeight(ILabelHandler handler, ILabel label)
		{
			handler.PlatformView?.UpdateLineHeight(label);

			if (handler is LabelHandler labelHandler)
				labelHandler._lineHeightSource = label.LineHeight > 0 && handler.PlatformView is { } textView ? GetLineHeightSource(textView) : null;
		}

		static (float FontSpacing, bool IsSpanned) GetLineHeightSource(TextView textView) =>
			(PlatformInterop.GetFontSpacing(textView), textView.IsTextSpanned());
	}

	public class LabelHandler2 : LabelHandler
	{
		protected override MauiMaterialTextView CreatePlatformView()
		{
			return new MauiMaterialTextView(Context);
		}
	}
}
