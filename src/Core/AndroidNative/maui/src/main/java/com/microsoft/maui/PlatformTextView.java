package com.microsoft.maui;

import android.content.Context;
import android.graphics.Typeface;
import android.text.Layout;

import android.widget.TextView;

import androidx.annotation.NonNull;

/**
 * The same as PlatformAppCompatTextView, but based on the framework TextView instead of AppCompatTextView.
 * Keep the two classes in sync.
 */
public class PlatformTextView extends TextView {
    public PlatformTextView(@NonNull Context context) {
        super(context);
    }

    private boolean isFormatted;
    private boolean layoutFormattedEnabled;
    private boolean widthFixedByParent;
    private int sizeGuardDepth;
    private boolean sizeGuardLayoutRequested;
    private int sizeGuardLayoutHeight;
    private int sizeGuardLineCount;
    private int sizeGuardDesiredLineTop;

    /**
     * Tells the view that its parent determines its width independently of its content,
     * so a text or typeface change can only affect its size through its height.
     * When set, such changes request a layout from the parent only if the text height changes.
     * @param value
     */
    public void setWidthFixedByParent(boolean value) {
        widthFixedByParent = value;
    }

    /**
     * Sets whether {@link #onLayoutFormatted} is called. .NET only needs it to calculate the regions of
     * spans with gesture recognizers, so it is off by default to avoid a call into .NET on each layout.
     * @param value
     */
    public void setLayoutFormattedEnabled(boolean value) {
        layoutFormattedEnabled = value;
    }

    /**
     * Sets isFormatted=true, used for FormattedString content
     * @param text
     * @param type
     */
    @Override
    public void setText(CharSequence text, BufferType type) {
        isFormatted = !(text instanceof String);

        if (!beginSizeNeutralChange()) {
            super.setText(text, type);
            return;
        }

        try {
            super.setText(text, type);
        } finally {
            endSizeNeutralChange();
        }
    }

    @Override
    public void setTypeface(Typeface tf) {
        if (!beginSizeNeutralChange()) {
            super.setTypeface(tf);
            return;
        }

        try {
            super.setTypeface(tf);
        } finally {
            endSizeNeutralChange();
        }
    }

    @Override
    public void requestLayout() {
        if (sizeGuardDepth > 0) {
            // Deferred until the change completes and we know whether the height changed.
            sizeGuardLayoutRequested = true;
            return;
        }

        super.requestLayout();
    }

    private boolean beginSizeNeutralChange() {
        if (sizeGuardDepth > 0) {
            sizeGuardDepth++;
            return true;
        }

        if (!widthFixedByParent || !isLaidOut() || isLayoutRequested()) {
            return false;
        }

        Layout layout = getLayout();
        if (layout == null || layout.getWidth() != getTextAvailableWidth()) {
            return false;
        }

        sizeGuardLayoutHeight = layout.getHeight();
        sizeGuardLineCount = layout.getLineCount();
        sizeGuardDesiredLineTop = getDesiredLineTop(layout);
        sizeGuardLayoutRequested = false;
        sizeGuardDepth = 1;
        return true;
    }

    private void endSizeNeutralChange() {
        if (--sizeGuardDepth > 0 || !sizeGuardLayoutRequested) {
            return;
        }

        sizeGuardLayoutRequested = false;

        int left = getLeft();
        int top = getTop();
        int right = getRight();
        int bottom = getBottom();
        int measuredWidth = getMeasuredWidth();
        int measuredHeight = getMeasuredHeight();

        // Rebuild the text layout at the last measured size. The parent fixes our width,
        // so the desired size can only change through the text height.
        forceLayout();
        measure(MeasureSpec.makeMeasureSpec(measuredWidth, MeasureSpec.EXACTLY),
            MeasureSpec.makeMeasureSpec(measuredHeight, MeasureSpec.EXACTLY));

        Layout layout = getLayout();
        boolean sizeNeutral = layout != null
            && layout.getWidth() == getTextAvailableWidth()
            && layout.getHeight() == sizeGuardLayoutHeight
            && layout.getLineCount() == sizeGuardLineCount
            && getDesiredLineTop(layout) == sizeGuardDesiredLineTop;

        if (!sizeNeutral) {
            super.requestLayout();
            return;
        }

        setMeasuredDimension(measuredWidth, measuredHeight);
        layout(left, top, right, bottom);
        invalidate();
    }

    private int getTextAvailableWidth() {
        // The text layout is built from the measured width, which can differ from the arranged width by rounding.
        return getMeasuredWidth() - getCompoundPaddingLeft() - getCompoundPaddingRight();
    }

    private int getDesiredLineTop(Layout layout) {
        int maxLines = getMaxLines();
        int lineCount = layout.getLineCount();
        return layout.getLineTop(maxLines >= 0 && maxLines < lineCount ? maxLines : lineCount);
    }

    @Override
    protected void onLayout(boolean changed, int left, int top, int right, int bottom) {
        super.onLayout(changed, left, top, right, bottom);

        if (isFormatted && layoutFormattedEnabled) {
            onLayoutFormatted(changed, left, top, right, bottom);
        }
    }

    /**
     * To be overridden from C#
     * @param changed
     * @param left
     * @param top
     * @param right
     * @param bottom
     */
    protected void onLayoutFormatted(boolean changed, int left, int top, int right, int bottom) { }
}
