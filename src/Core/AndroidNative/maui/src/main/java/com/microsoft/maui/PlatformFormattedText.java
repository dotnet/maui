package com.microsoft.maui;

import android.content.Context;
import android.graphics.Typeface;
import android.text.style.BackgroundColorSpan;
import android.text.SpannableString;
import android.text.Spanned;
import android.text.style.ForegroundColorSpan;
import android.text.style.StrikethroughSpan;
import android.text.style.UnderlineSpan;
import android.widget.TextView;

import androidx.annotation.NonNull;
import androidx.annotation.Nullable;

import java.util.ArrayList;

/**
 * Builds the SpannableString of a MAUI FormattedString on the Java side, so .NET does not create a
 * peer for the string and each of its spans every time the formatted text changes.
 * Call {@link #begin}, then {@link #appendSpan} for each span, then {@link #setText} or {@link #build}.
 * The builder state is per thread.
 */
public final class PlatformFormattedText {
    public static final int FOREGROUND_COLOR = 1;
    public static final int BACKGROUND_COLOR = 1 << 1;
    public static final int LINE_HEIGHT = 1 << 2;
    public static final int FONT = 1 << 3;
    public static final int STRIKETHROUGH = 1 << 4;
    public static final int UNDERLINE = 1 << 5;
    public static final int CUSTOM_UNDERLINE = 1 << 6;
    public static final int UNDERLINE_COLOR = 1 << 7;

    private static final ThreadLocal<PlatformFormattedText> current = new ThreadLocal<PlatformFormattedText>() {
        @Override
        protected PlatformFormattedText initialValue() {
            return new PlatformFormattedText();
        }
    };

    private final StringBuilder text = new StringBuilder();
    private final ArrayList<Object> spans = new ArrayList<>();
    private final ArrayList<int[]> ranges = new ArrayList<>();
    private Context lineHeightContext;
    private Context fontContext;
    private float defaultFontSize;

    private PlatformFormattedText() {
    }

    /**
     * Starts a new formatted text, discarding any unfinished one on this thread.
     * @param lineHeightContext the context used to resolve the font metrics of line heights, or null to use the line's own
     * @param fontContext the context used to resolve font sizes
     * @param defaultFontSize the label font size, used for the line height of spans
     */
    public static void begin(@Nullable Context lineHeightContext, @NonNull Context fontContext, float defaultFontSize) {
        PlatformFormattedText builder = current.get();
        builder.clear();
        builder.lineHeightContext = lineHeightContext;
        builder.fontContext = fontContext;
        builder.defaultFontSize = defaultFontSize;
    }

    /**
     * Appends a span. The spans are added in the order of the MAUI FormattedStringExtensions.ToSpannableString.
     * @param flags a combination of the flag constants of this class
     * @param letterSpacing the letter spacing in em, always applied
     * @param typeface the typeface, used with FONT
     * @param fontSize the font size in sp or dp, used with FONT
     * @param decorationThickness the underline thickness in pixels, used with CUSTOM_UNDERLINE; zero or less uses the font's
     */
    public static void appendSpan(
            @NonNull String spanText,
            int flags,
            int foregroundColor,
            int backgroundColor,
            float lineHeight,
            float letterSpacing,
            @Nullable Typeface typeface,
            boolean fontAutoScalingEnabled,
            float fontSize,
            int decorationColor,
            float decorationThickness) {
        current.get().append(spanText, flags, foregroundColor, backgroundColor, lineHeight, letterSpacing,
            typeface, fontAutoScalingEnabled, fontSize, decorationColor, decorationThickness);
    }

    /**
     * Sets the formatted text built since {@link #begin} on the TextView.
     */
    public static void setText(@NonNull TextView textView) {
        textView.setText(build());
    }

    /**
     * Returns the formatted text built since {@link #begin}.
     */
    @NonNull
    public static SpannableString build() {
        PlatformFormattedText builder = current.get();
        SpannableString spannable = new SpannableString(builder.text.toString());
        for (int i = 0; i < builder.spans.size(); i++) {
            int[] range = builder.ranges.get(i);
            spannable.setSpan(builder.spans.get(i), range[0], range[1], range[2]);
        }
        builder.clear();
        return spannable;
    }

    private void clear() {
        text.setLength(0);
        spans.clear();
        ranges.clear();
        lineHeightContext = null;
        fontContext = null;
    }

    private void append(
            String spanText,
            int flags,
            int foregroundColor,
            int backgroundColor,
            float lineHeight,
            float letterSpacing,
            Typeface typeface,
            boolean fontAutoScalingEnabled,
            float fontSize,
            int decorationColor,
            float decorationThickness) {
        int start = text.length();
        text.append(spanText);
        int end = text.length();

        if ((flags & FOREGROUND_COLOR) != 0) {
            add(new ForegroundColorSpan(foregroundColor), start, end, Spanned.SPAN_INCLUSIVE_EXCLUSIVE);
        }
        if ((flags & BACKGROUND_COLOR) != 0) {
            add(new BackgroundColorSpan(backgroundColor), start, end, Spanned.SPAN_INCLUSIVE_EXCLUSIVE);
        }
        if ((flags & LINE_HEIGHT) != 0) {
            add(new PlatformLineHeightSpan(lineHeightContext, lineHeight, defaultFontSize), start, end, Spanned.SPAN_INCLUSIVE_EXCLUSIVE);
        }
        add(new PlatformFontSpan(letterSpacing), start, end, Spanned.SPAN_INCLUSIVE_INCLUSIVE);
        if ((flags & FONT) != 0) {
            add(new PlatformFontSpan(fontContext, typeface, fontAutoScalingEnabled, fontSize), start, end, Spanned.SPAN_INCLUSIVE_INCLUSIVE);
        }
        if ((flags & STRIKETHROUGH) != 0) {
            add(new StrikethroughSpan(), start, end, Spanned.SPAN_INCLUSIVE_INCLUSIVE);
        }
        if ((flags & CUSTOM_UNDERLINE) != 0) {
            add(new PlatformUnderlineSpan((flags & UNDERLINE_COLOR) != 0, decorationColor, decorationThickness), start, end, Spanned.SPAN_INCLUSIVE_INCLUSIVE);
        } else if ((flags & UNDERLINE) != 0) {
            add(new UnderlineSpan(), start, end, Spanned.SPAN_INCLUSIVE_INCLUSIVE);
        }
    }

    private void add(Object span, int start, int end, int spanFlags) {
        spans.add(span);
        ranges.add(new int[] { start, end, spanFlags });
    }
}
