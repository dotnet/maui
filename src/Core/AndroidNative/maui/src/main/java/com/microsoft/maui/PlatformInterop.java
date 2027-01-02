package com.microsoft.maui;

import android.app.Activity;
import android.content.Context;
import android.content.ContextWrapper;
import android.content.res.ColorStateList;
import android.content.res.Resources;
import android.content.res.TypedArray;
import android.graphics.Bitmap;
import android.graphics.BlendMode;
import android.graphics.BlendModeColorFilter;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.Paint;
import android.graphics.Path;
import android.graphics.PathEffect;
import android.graphics.PorterDuff;
import android.graphics.Rect;
import android.graphics.Typeface;
import android.graphics.drawable.Animatable;
import android.graphics.drawable.BitmapDrawable;
import android.graphics.drawable.Drawable;
import android.graphics.drawable.GradientDrawable;
import android.graphics.drawable.InsetDrawable;
import android.graphics.drawable.LayerDrawable;
import android.graphics.drawable.RippleDrawable;
import android.graphics.drawable.PaintDrawable;
import android.graphics.drawable.ShapeDrawable;
import android.graphics.drawable.shapes.OvalShape;
import android.graphics.drawable.shapes.RectShape;
import android.net.Uri;
import android.os.Build;
import android.text.Editable;
import android.text.InputFilter;
import android.text.TextUtils;
import android.util.DisplayMetrics;
import android.view.Display;
import android.util.LruCache;
import android.util.TypedValue;
import android.view.Gravity;
import android.view.MenuItem;
import android.view.View;
import android.view.ViewGroup;
import android.view.ViewParent;
import android.view.accessibility.AccessibilityEvent;
import android.widget.Button;
import android.widget.CompoundButton;
import android.widget.EditText;
import android.widget.FrameLayout;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.TextView;

import androidx.annotation.ColorInt;
import androidx.annotation.NonNull;
import androidx.annotation.Nullable;
import androidx.annotation.RequiresApi;
import androidx.annotation.StringRes;
import androidx.appcompat.view.menu.MenuItemImpl;
import androidx.appcompat.widget.SearchView;
import androidx.appcompat.widget.SwitchCompat;
import androidx.appcompat.widget.TintTypedArray;
import androidx.coordinatorlayout.widget.CoordinatorLayout;
import androidx.core.widget.CompoundButtonCompat;
import androidx.recyclerview.widget.GridLayoutManager;
import androidx.viewpager2.adapter.FragmentStateAdapter;
import androidx.viewpager2.widget.ViewPager2;
import androidx.window.layout.WindowMetricsCalculator;

import com.bumptech.glide.Glide;
import com.bumptech.glide.RequestBuilder;
import com.bumptech.glide.RequestManager;
import com.bumptech.glide.load.engine.DiskCacheStrategy;
import com.bumptech.glide.request.target.Target;
import com.bumptech.glide.signature.ObjectKey;

import com.google.android.material.appbar.AppBarLayout;
import com.google.android.material.appbar.MaterialToolbar;
import com.google.android.material.bottomnavigation.BottomNavigationView;
import com.google.android.material.button.MaterialButton;
import com.google.android.material.imageview.ShapeableImageView;
import com.google.android.material.resources.MaterialResources;
import com.google.android.material.shape.CornerFamily;
import com.google.android.material.tabs.TabLayout;
import com.google.android.material.tabs.TabLayoutMediator;
import com.google.android.material.textfield.TextInputEditText;
import com.google.android.material.textfield.TextInputLayout;
import com.google.android.material.theme.overlay.MaterialThemeOverlay;

import com.microsoft.maui.glide.MauiCustomTarget;
import com.microsoft.maui.glide.MauiCustomViewTarget;
import com.microsoft.maui.glide.MauiTarget;
import com.microsoft.maui.glide.font.FontModel;
import com.microsoft.maui.glide.font.FontModelResourceDecoder;

import java.io.File;
import java.io.IOException;
import java.io.InputStream;
import java.lang.reflect.Field;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.List;
import java.util.concurrent.atomic.AtomicReference;

import microsoft.maui.R;

public class PlatformInterop {

    private static final ThreadLocal<Rect> canvasClipBounds = new ThreadLocal<Rect>() {
        @Override
        protected Rect initialValue() {
            return new Rect();
        }
    };

    public static void requestLayoutIfNeeded(View view) {
        if (!view.isInLayout() && !isRecyclerViewComputingLayout(view)) {
            view.requestLayout();
            return;
        }

        if (view.getTag(R.id.maui_pending_layout_request) != null) {
            return;
        }

        /*
            Something is requesting layout while the view is already in the middle of a layout pass. This is most
            likely because a layout-affecting property has been data bound to another layout-affecting property, e.g.
            binding the width of a child control to the ActualWidth of its parent.

            If we simply call `requestLayout()` again right now, it will set a flag which will be cleared at the end
            of the current layout pass, and the view will not be arranged with the updated values.

            RecyclerView can also lay out or bind items while scrolling when the view itself is not in a view-tree
            layout pass, so treat RecyclerView.isComputingLayout() the same way.

            Instead, we post the layout request to the UI thread's queue, ensuring that it will happen after the current
            layout pass has finished. Only deferred requests are coalesced; requests made after layout can run
            immediately. The marker is cleared before replaying so the retry can post again if layout is still in progress.
        */
        view.setTag(R.id.maui_pending_layout_request, Boolean.TRUE);
        if (!view.post(() -> {
            view.setTag(R.id.maui_pending_layout_request, null);
            requestLayoutIfNeeded(view);
        })) {
            view.setTag(R.id.maui_pending_layout_request, null);
            Log.w("PlatformInterop", "Unable to post a deferred layout request.");
        }
    }

    private static boolean isRecyclerViewComputingLayout(View view) {
        for (ViewParent parent = view.getParent(); parent instanceof View; parent = parent.getParent()) {
            if (parent instanceof RecyclerView && ((RecyclerView) parent).isComputingLayout()) {
                return true;
            }
        }

        return false;
    }

    /**
     * Lays out the view, mirroring the position within the parent's padded content box when
     * the parent is right-to-left. Done in Java to avoid exposing the parent to .NET.
     */
    public static void layoutView(@NonNull View view, int left, int top, int right, int bottom) {
        ViewParent parent = view.getParent();
        if (parent instanceof View && parent.getLayoutDirection() == View.LAYOUT_DIRECTION_RTL) {
            View parentView = (View) parent;
            int width = right - left;
            left = parentView.getWidth() - parentView.getPaddingRight() - (left - parentView.getPaddingLeft()) - width;
            right = left + width;
        }

        view.layout(left, top, right, bottom);
    }

    /**
     * Gets a hash of the context's configuration (night mode, density, font scale, locale, size...), without
     * exposing the Resources or the Configuration to .NET.
     */
    public static int getConfigurationHashCode(@NonNull Context context) {
        return context.getResources().getConfiguration().hashCode();
    }

    /**
     * Writes the system bars, display cutout and IME insets to result (12 values) as left, top,
     * right and bottom of each type, without exposing the Insets to .NET.
     */
    public static void getSafeAreaInsets(@NonNull androidx.core.view.WindowInsetsCompat insets, @NonNull int[] result) {
        writeInsets(insets.getInsets(androidx.core.view.WindowInsetsCompat.Type.systemBars()), result, 0);
        writeInsets(insets.getInsets(androidx.core.view.WindowInsetsCompat.Type.displayCutout()), result, 4);
        writeInsets(insets.getInsets(androidx.core.view.WindowInsetsCompat.Type.ime()), result, 8);
    }

    private static void writeInsets(@NonNull androidx.core.graphics.Insets value, @NonNull int[] result, int offset) {
        result[offset] = value.left;
        result[offset + 1] = value.top;
        result[offset + 2] = value.right;
        result[offset + 3] = value.bottom;
    }

    /**
     * Builds new window insets from the given ones with the system bars and display cutout
     * insets replaced, and, when setImeBottom is true, the IME insets replaced by imeBottom.
     * Mirrors WindowInsetsCompat.Builder usage without exposing the builder or Insets to .NET.
     * Always returns a new instance, like Builder.build().
     */
    @NonNull
    public static androidx.core.view.WindowInsetsCompat replaceSafeAreaInsets(
            @NonNull androidx.core.view.WindowInsetsCompat insets,
            int systemBarsLeft, int systemBarsTop, int systemBarsRight, int systemBarsBottom,
            int displayCutoutLeft, int displayCutoutTop, int displayCutoutRight, int displayCutoutBottom,
            boolean setImeBottom, int imeBottom) {
        androidx.core.view.WindowInsetsCompat.Builder builder = new androidx.core.view.WindowInsetsCompat.Builder(insets);
        builder.setInsets(androidx.core.view.WindowInsetsCompat.Type.systemBars(),
            androidx.core.graphics.Insets.of(systemBarsLeft, systemBarsTop, systemBarsRight, systemBarsBottom));
        builder.setInsets(androidx.core.view.WindowInsetsCompat.Type.displayCutout(),
            androidx.core.graphics.Insets.of(displayCutoutLeft, displayCutoutTop, displayCutoutRight, displayCutoutBottom));
        if (setImeBottom) {
            builder.setInsets(androidx.core.view.WindowInsetsCompat.Type.ime(), androidx.core.graphics.Insets.of(0, 0, 0, imeBottom));
        }

        return builder.build();
    }

    /**
     * Gets whether the text of the TextView is anything other than a plain String, without
     * exposing the CharSequence to .NET.
     */
    public static boolean isTextSpanned(@NonNull android.widget.TextView textView) {
        return !(textView.getText() instanceof String);
    }

    /**
     * Gets the natural font spacing without exposing the TextPaint to .NET.
     */
    public static float getFontSpacing(@NonNull android.widget.TextView textView) {
        Paint paint = textView.getPaint();
        return paint != null ? paint.getFontSpacing() : 0;
    }

    /**
     * Sets the text color of a TextView or, when hasColor is false, restores the themed text colors
     * that it had the first time this was called, without exposing the ColorStateList to .NET.
     */
    public static void setTextColor(@NonNull android.widget.TextView textView, boolean hasColor, @ColorInt int color) {
        Object defaultColors = textView.getTag(microsoft.maui.R.id.maui_default_text_colors_tag);
        if (!(defaultColors instanceof ColorStateList)) {
            defaultColors = textView.getTextColors();
            textView.setTag(microsoft.maui.R.id.maui_default_text_colors_tag, defaultColors);
        }

        if (hasColor) {
            textView.setTextColor(color);
        } else if (defaultColors != null) {
            textView.setTextColor((ColorStateList) defaultColors);
        }
    }

    /**
     * Gets the width of the widest line of a TextView's wrapped text, without exposing the text
     * Layout to .NET, so that the view can be narrowed to its text. Returns 0 when it shouldn't be
     * narrowed: when the text isn't laid out, has a single line or is ellipsized, or when a line's
     * visual right edge (for example of RTL or bidi text) is beyond the widest line width, where
     * narrowing would clip the text.
     */
    public static float getWidestWrappedLineWidth(@NonNull android.widget.TextView textView) {
        android.text.Layout layout = textView.getLayout();
        if (layout == null || layout.getLineCount() <= 1 || textView.getEllipsize() != null) {
            return 0;
        }

        float maxLineWidth = 0;
        float maxLineRight = 0;
        for (int i = 0; i < layout.getLineCount(); i++) {
            maxLineWidth = Math.max(maxLineWidth, layout.getLineWidth(i));
            // getLineRight captures the true visual right edge, including RTL/bidi offsets
            // that getLineWidth can under-report for text that isn't anchored to the left.
            maxLineRight = Math.max(maxLineRight, layout.getLineRight(i));
        }

        return maxLineRight > maxLineWidth ? 0 : maxLineWidth;
    }

    /**
     * Gets the number of lines of a TextView's text layout, or -1 when the text isn't laid out,
     * without exposing the Layout to .NET.
     */
    public static int getLayoutLineCount(@NonNull android.widget.TextView textView) {
        android.text.Layout layout = textView.getLayout();
        return layout != null ? layout.getLineCount() : -1;
    }

    /**
     * Applies a MAUI line height (a multiple of the natural line height) to a TextView, without
     * exposing the text or the font metrics to .NET. The line spacing multiplier also scales the
     * font padding that TextView adds to the first line, so plain text gets the same fixed extra
     * on every line instead. Spanned text (HTML) keeps the multiplier, which spaces lines of
     * different sizes by their own height.
     */
    public static void setLineHeight(@NonNull android.widget.TextView textView, float lineHeight) {
        if (isTextSpanned(textView)) {
            textView.setLineSpacing(0, lineHeight);
        } else {
            Paint.FontMetricsInt fontMetrics = textView.getPaint().getFontMetricsInt();
            textView.setLineSpacing((fontMetrics.descent - fontMetrics.ascent) * (lineHeight - 1), 1);
        }
    }

    private static final int[] MATERIAL_BUTTON_OVERLAYS = {com.google.android.material.R.attr.materialSizeOverlay};
    private static final int[] ENABLED_STATE = {android.R.attr.state_enabled};

    public static @ColorInt int getMaterialButtonDefaultBackgroundColor(@NonNull View view) {
        // Resolve the same style and overlays as MaterialButton's context-only constructor.
        int styleAttr = com.google.android.material.R.attr.materialButtonStyle;
        int defaultStyle = com.google.android.material.R.style.Widget_MaterialComponents_Button;
        Context context = MaterialThemeOverlay.wrap(view.getContext(), null, styleAttr, defaultStyle, MATERIAL_BUTTON_OVERLAYS);
        TypedArray attributes = context.obtainStyledAttributes(null, com.google.android.material.R.styleable.MaterialButton, styleAttr, defaultStyle);
        try {
            ColorStateList tint;
            if (attributes.hasValue(com.google.android.material.R.styleable.MaterialButton_android_background)) {
                // An overridden background uses AppCompat's tint instead of MaterialButtonHelper's tint.
                tint = new MaterialButton(view.getContext()).getBackgroundTintList();
            } else {
                tint = MaterialResources.getColorStateList(context, attributes,
                        com.google.android.material.R.styleable.MaterialButton_backgroundTint);
            }
            return tint == null ? Color.BLACK : tint.getColorForState(ENABLED_STATE, Color.BLACK);
        } finally {
            attributes.recycle();
        }
    }

    /**
     * Updates the background layer of a MAUI ripple background to a solid color without exposing
     * the drawables to .NET. Does nothing if the layer already has the requested values.
     * @return false if the view background is not a MAUI ripple background
     */
    public static boolean updateMauiRippleSolidBackground(@NonNull View view, int backgroundLayerId, int strokeLayerId, @ColorInt int color, int cornerRadius, int strokeWidth) {
        Drawable drawable = view.getBackground();
        if (!(drawable instanceof RippleDrawable)) {
            return false;
        }

        RippleDrawable ripple = (RippleDrawable) drawable;
        LayerDrawable layers = getMauiRippleLayers(ripple, backgroundLayerId, strokeLayerId);
        if (layers == null) {
            return false;
        }

        Drawable background = layers.findDrawableByLayerId(backgroundLayerId);
        if (background instanceof SolidBackgroundDrawable && ((SolidBackgroundDrawable) background).matches(color, cornerRadius, strokeWidth)) {
            return true;
        }

        // The previous background may have had a gradient which cannot be un-set, so use a new drawable
        layers.setDrawableByLayerId(backgroundLayerId, new SolidBackgroundDrawable(color, cornerRadius, strokeWidth));
        ripple.invalidateSelf();
        return true;
    }

    /**
     * Replaces the view's background with a new MAUI ripple background (a solid background layer and a stroke layer
     * inside a ripple with a rounded mask), the structure that updateMauiRippleSolidBackground updates.
     */
    public static void setMauiRippleSolidBackground(@NonNull View view, int backgroundLayerId, int strokeLayerId,
            @ColorInt int color, int cornerRadius, int strokeWidth, @ColorInt int strokeColor, @Nullable ColorStateList rippleColor, @ColorInt int defaultRippleColor) {
        GradientDrawable mask = new GradientDrawable();
        mask.setTint(Color.WHITE);
        mask.setCornerRadius(cornerRadius);

        GradientDrawable stroke = new GradientDrawable();
        stroke.setCornerRadius(cornerRadius);
        stroke.setStroke(strokeWidth, getButtonColorStateList(strokeColor, strokeColor, strokeColor, strokeColor));

        LayerDrawable layers = new LayerDrawable(new Drawable[] { new SolidBackgroundDrawable(color, cornerRadius, strokeWidth), stroke });
        layers.setId(0, backgroundLayerId);
        layers.setId(1, strokeLayerId);

        if (rippleColor == null) {
            rippleColor = ColorStateList.valueOf(defaultRippleColor);
        }

        view.setBackground(new RippleDrawable(rippleColor, new InsetDrawable(layers, 0, 0, 0, 0), mask));
    }

    public static boolean updateMauiRippleLinearBackground(@NonNull View view, int backgroundLayerId, int strokeLayerId,
            @ColorInt int first, float firstOffset, @ColorInt int second, float secondOffset, int angle, int cornerRadius, int strokeWidth) {
        Drawable drawable = view.getBackground();
        if (!(drawable instanceof RippleDrawable)) {
            return false;
        }

        RippleDrawable ripple = (RippleDrawable) drawable;
        LayerDrawable layers = getMauiRippleLayers(ripple, backgroundLayerId, strokeLayerId);
        if (layers == null) {
            return false;
        }

        GradientDrawable background = new GradientDrawable();
        background.setCornerRadius(cornerRadius);
        background.setStroke(strokeWidth, Color.TRANSPARENT);
        background.setOrientation(getGradientOrientation(angle));
        int[] colors = { first, second };
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
            background.setColors(colors, new float[] { firstOffset, secondOffset });
        } else {
            background.setColors(colors);
        }
        layers.setDrawableByLayerId(backgroundLayerId, background);
        ripple.invalidateSelf();
        return true;
    }

    /**
     * Updates the stroke of a MAUI ripple background, and the corners of its background and mask, without exposing
     * any drawables to .NET. The corners of a ShapeableImageView are rounded to match.
     * @return false if the view background is not a MAUI ripple background
     */
    public static boolean updateMauiRippleStroke(@NonNull View view, int backgroundLayerId, int strokeLayerId, int strokeWidth, @ColorInt int strokeColor, int cornerRadius) {
        Drawable drawable = view.getBackground();
        if (!(drawable instanceof RippleDrawable)) {
            return false;
        }

        RippleDrawable ripple = (RippleDrawable) drawable;
        LayerDrawable layers = getMauiRippleLayers(ripple, backgroundLayerId, strokeLayerId);
        if (layers == null) {
            return false;
        }

        GradientDrawable stroke = (GradientDrawable) layers.findDrawableByLayerId(strokeLayerId);
        stroke.setStroke(strokeWidth, getButtonColorStateList(strokeColor, strokeColor, strokeColor, strokeColor));
        stroke.setCornerRadius(cornerRadius);

        // The background is inset by half the stroke width like the stroke.
        GradientDrawable background = (GradientDrawable) layers.findDrawableByLayerId(backgroundLayerId);
        if (background instanceof SolidBackgroundDrawable) {
            ((SolidBackgroundDrawable) background).setGeometry(cornerRadius, strokeWidth);
        } else {
            background.setStroke(strokeWidth, Color.TRANSPARENT);
            background.setCornerRadius(cornerRadius);
        }
        ((GradientDrawable) ripple.getDrawable(1)).setCornerRadius(cornerRadius);

        if (view instanceof ShapeableImageView) {
            // The image is clipped to the same corners, but at most half its size so that it does not disappear.
            ShapeableImageView imageView = (ShapeableImageView) view;
            int maxRadius = Math.min(view.getWidth(), view.getHeight()) / 2;
            float shapeRadius = maxRadius > 0 ? Math.min(cornerRadius, maxRadius) : cornerRadius;
            imageView.setShapeAppearanceModel(imageView.getShapeAppearanceModel()
                .toBuilder()
                .setAllCorners(CornerFamily.ROUNDED, shapeRadius)
                .build());
        }

        return true;
    }

    private static GradientDrawable.Orientation getGradientOrientation(int angle) {
        switch (angle) {
            case 45: return GradientDrawable.Orientation.TL_BR;
            case 90: return GradientDrawable.Orientation.TOP_BOTTOM;
            case 135: return GradientDrawable.Orientation.TR_BL;
            case 180: return GradientDrawable.Orientation.RIGHT_LEFT;
            case 225: return GradientDrawable.Orientation.BR_TL;
            case 270: return GradientDrawable.Orientation.BOTTOM_TOP;
            case 315: return GradientDrawable.Orientation.BL_TR;
            default: return GradientDrawable.Orientation.LEFT_RIGHT;
        }
    }

    public static boolean hasMauiRippleBackground(@NonNull View view, int backgroundLayerId, int strokeLayerId) {
        Drawable background = view.getBackground();
        return background instanceof RippleDrawable &&
            getMauiRippleLayers((RippleDrawable) background, backgroundLayerId, strokeLayerId) != null;
    }

    @Nullable
    private static LayerDrawable getMauiRippleLayers(RippleDrawable ripple, int backgroundLayerId, int strokeLayerId) {
        if (ripple.getNumberOfLayers() < 2 ||
            !(ripple.getDrawable(0) instanceof InsetDrawable) ||
            !(ripple.getDrawable(1) instanceof GradientDrawable)) {
            return null;
        }

        Drawable inner = ((InsetDrawable) ripple.getDrawable(0)).getDrawable();
        if (!(inner instanceof LayerDrawable)) {
            return null;
        }

        LayerDrawable layers = (LayerDrawable) inner;
        Drawable background = layers.findDrawableByLayerId(backgroundLayerId);
        if (!(background instanceof GradientDrawable) || !(layers.findDrawableByLayerId(strokeLayerId) instanceof GradientDrawable)) {
            return null;
        }

        return layers;
    }

    private static final class SolidBackgroundDrawable extends GradientDrawable {
        private final int color;
        private int cornerRadius;
        private int strokeWidth;
        private boolean hasPerCornerRadii;

        SolidBackgroundDrawable(int color, int cornerRadius, int strokeWidth) {
            this.color = color;
            this.cornerRadius = cornerRadius;
            this.strokeWidth = strokeWidth;
            setCornerRadius(cornerRadius);
            setStroke(strokeWidth, Color.TRANSPARENT);
            setColor(color);
        }

        void setGeometry(int cornerRadius, int strokeWidth) {
            this.cornerRadius = cornerRadius;
            this.strokeWidth = strokeWidth;
            hasPerCornerRadii = false;
            setCornerRadius(cornerRadius);
            setStroke(strokeWidth, Color.TRANSPARENT);
        }

        @Override
        public void setCornerRadii(@Nullable float[] radii) {
            super.setCornerRadii(radii);
            hasPerCornerRadii = radii != null;
        }

        boolean matches(int color, int cornerRadius, int strokeWidth) {
            return !hasPerCornerRadii && this.color == color && this.cornerRadius == cornerRadius && this.strokeWidth == strokeWidth;
        }
    }

    /**
     * Sets the action flags of a toolbar menu item unless it already has them: setting them always rebuilds
     * the toolbar's action views, even when the value is unchanged.
     */
    public static void setShowAsActionIfChanged(@NonNull MenuItem item, int actionEnum) {
        if (item instanceof MenuItemImpl) {
            MenuItemImpl impl = (MenuItemImpl) item;
            int current = (impl.requiresActionButton() ? MenuItem.SHOW_AS_ACTION_ALWAYS : 0)
                | (impl.requestsActionButton() ? MenuItem.SHOW_AS_ACTION_IF_ROOM : 0)
                | (impl.showsTextAsAction() ? MenuItem.SHOW_AS_ACTION_WITH_TEXT : 0);
            // The collapse flag can't be read back, so only skip the update when it can't be involved.
            if (current == actionEnum && !impl.hasCollapsibleActionView()) {
                return;
            }
        }
        item.setShowAsAction(actionEnum);
    }

    public static void removeFromParent(View view) {
        ViewParent parent = view.getParent();
        if (parent == null)
            return;
        ((ViewGroup) parent).removeView(view);
    }

    public static void setPivotXIfNeeded(View view, float pivotX) {
        if (view.getPivotX() != pivotX)
            view.setPivotX(pivotX);
    }

    public static void setPivotYIfNeeded(View view, float pivotY) {
        if (view.getPivotY() != pivotY)
            view.setPivotY(pivotY);
    }

    public static void setContentDescriptionForAutomationId(View view, String description) {
        view = getSemanticPlatformElement(view);

        // Android automatically sets ImportantForAccessibility to "Yes" when you set the ContentDescription.
        // We are only setting the ContentDescription here for Automation testing purposes so
        // we don't want Layouts/images/Other controls to automatically toggle to Yes.
        // Unfortunately Android (AFAICT) doesn't have an obvious way of calculating what "Auto" will be interpreted as
        // iOS is kind of enough to indicate that anything inheriting from "UIControl" but the Android documentation
        // just says "Android uses heuristics to figure out what Auto will mean"
        // It seems like if we just toggle this back to "Auto" that everything just works.
        int importantForAccessibility = view.getImportantForAccessibility();
        view.setContentDescription(description);
        if (importantForAccessibility == View.IMPORTANT_FOR_ACCESSIBILITY_AUTO) {
            view.setImportantForAccessibility(View.IMPORTANT_FOR_ACCESSIBILITY_AUTO);
        }
    }

    public static void updateIndicatorAccessibility(@NonNull View view, @NonNull Context context, @StringRes int descriptionId, int itemNumber, int itemCount, boolean selected) {
        // Keep the format arguments and result in Java rather than marshalling them through JNI.
        view.setContentDescription(context.getString(descriptionId, itemNumber, itemCount));
        // Keep TalkBack from offering activation for the already-selected dot.
        view.setClickable(!selected);
        if (selected && view.isAccessibilityFocused())
            view.sendAccessibilityEvent(AccessibilityEvent.TYPE_VIEW_ACCESSIBILITY_FOCUSED);
    }

    @NonNull
    public static ShapeDrawable createIndicatorDrawable(boolean isCircle, int size, @ColorInt int color) {
        ShapeDrawable drawable = new ShapeDrawable(isCircle ? new OvalShape() : new RectShape());
        drawable.setIntrinsicHeight(size);
        drawable.setIntrinsicWidth(size);
        drawable.getPaint().setColor(color);
        return drawable;
    }

    public static View getSemanticPlatformElement(View view) {
        if (view instanceof SearchView) {
            view = view.findViewById(androidx.appcompat.R.id.search_src_text);
        } else if (view instanceof TextInputLayout) {
            EditText editText = ((TextInputLayout) view).getEditText();
            if (editText instanceof TextInputEditText) {
                // TextInputLayout wraps the EditText, but Appium cannot detect Entry directly during UI tests. Return the inner TextInputEditText so automation tools can properly interact with the control.
                view = editText;
            }
        }

        return view;
    }

    public static void set(
        View view,
        int visibility,
        int layoutDirection,
        int minimumHeight,
        int minimumWidth,
        boolean enabled,
        float alpha,
        float translationX,
        float translationY,
        float scaleX,
        float scaleY,
        float rotation,
        float rotationX,
        float rotationY,
        float pivotX,
        float pivotY) {
        requestLayoutIfNeeded(view);
        view.setVisibility(visibility);
        view.setLayoutDirection(layoutDirection);
        view.setMinimumHeight(minimumHeight);
        view.setMinimumWidth(minimumWidth);
        view.setEnabled(enabled);
        view.setAlpha(alpha);
        view.setTranslationX(translationX);
        view.setTranslationY(translationY);
        view.setScaleX(scaleX);
        view.setScaleY(scaleY);
        view.setRotation(rotation);
        view.setRotationX(rotationX);
        view.setRotationY(rotationY);
        setPivotXIfNeeded(view, pivotX);
        setPivotYIfNeeded(view, pivotY);
    }

    @NonNull
    public static LinearLayout createNavigationBarOuterLayout(Context context) {
        LinearLayout linearLayout = new LinearLayout(context);
        linearLayout.setOrientation(LinearLayout.VERTICAL);
        linearLayout.setLayoutParams(new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT));
        return linearLayout;
    }

    @NonNull
    public static FrameLayout createNavigationBarArea(Context context, LinearLayout linearLayout) {
        FrameLayout frameLayout = new FrameLayout(context);
        frameLayout.setId(View.generateViewId());
        LinearLayout.LayoutParams layoutParams = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, 0);
        layoutParams.gravity = Gravity.FILL;
        layoutParams.weight = 1;
        frameLayout.setLayoutParams(layoutParams);
        linearLayout.addView(frameLayout);
        return frameLayout;
    }

    @NonNull
    public static BottomNavigationView createNavigationBar(Context context, int styleAttribute, LinearLayout linearLayout, BottomNavigationView.OnItemSelectedListener listener) {
        BottomNavigationView navigationView = new BottomNavigationView(context, null, styleAttribute);
        navigationView.setLayoutParams(new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT));
        navigationView.setOnItemSelectedListener(listener);
        linearLayout.addView(navigationView);
        return navigationView;
    }

    @NonNull
    public static MaterialToolbar createToolbar(Context context, int actionBarHeight, int popupTheme) {
        MaterialToolbar toolbar = new MaterialToolbar(context);
        AppBarLayout.LayoutParams layoutParams = new AppBarLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, actionBarHeight);
        layoutParams.setScrollFlags(0);
        toolbar.setLayoutParams(layoutParams);

        if (popupTheme > 0)
            toolbar.setPopupTheme(popupTheme);

        return toolbar;
    }

    @NonNull
    public static CoordinatorLayout createShellCoordinatorLayout(Context context) {
        CoordinatorLayout layout = new CoordinatorLayout(context);
        layout.setLayoutParams(new ViewGroup.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT));
        return layout;
    }

    @NonNull
    public static AppBarLayout createShellAppBar(Context context, int appBarStyleAttribute, CoordinatorLayout layout) {
        AppBarLayout appbar = new AppBarLayout(context, null, appBarStyleAttribute);
        appbar.setLayoutParams(new ViewGroup.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT));
        layout.addView(appbar);
        return appbar;
    }

    @NonNull
    public static TabLayout createShellTabLayout(Context context, AppBarLayout appbar, int actionBarHeight) {
        TabLayout layout = new TabLayout(context);
        AppBarLayout.LayoutParams layoutParams = new AppBarLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, actionBarHeight);
        layoutParams.gravity = Gravity.BOTTOM;
        layout.setLayoutParams(layoutParams);
        layout.setTabMode(TabLayout.MODE_SCROLLABLE);
        appbar.addView(layout);
        return layout;
    }

    @NonNull
    public static ViewPager2 createShellViewPager(Context context, CoordinatorLayout layout, TabLayout tabLayout, TabLayoutMediator.TabConfigurationStrategy tabConfigurationStrategy, FragmentStateAdapter adapter, ViewPager2.OnPageChangeCallback callback) {
        ViewPager2 pager = new ViewPager2(context);
        CoordinatorLayout.LayoutParams layoutParams = new CoordinatorLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT);
        layoutParams.setBehavior(new AppBarLayout.ScrollingViewBehavior());
        pager.setOverScrollMode(ViewPager2.OVER_SCROLL_NEVER);
        pager.setId(View.generateViewId());
        pager.setLayoutParams(layoutParams);
        pager.setAdapter(adapter);
        pager.registerOnPageChangeCallback(callback);
        layout.addView(pager);

        new TabLayoutMediator(tabLayout, pager, tabConfigurationStrategy)
            .attach();

        return pager;
    }

    /**
     * Call setColorFilter on a Drawable, passing in (int)Microsoft.Maui.FilterMode
     * Calls the appropriate methods for Android API 29/Q+
     * @param drawable android.graphics.Drawable
     * @param color android.graphics.Color
     * @param mode (int)Microsoft.Maui.FilterMode
     */
    public static void setColorFilter(@NonNull Drawable drawable, int color, int mode) {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) {
            drawable.setColorFilter(new BlendModeColorFilter(color, getBlendMode(mode)));
        } else {
            drawable.setColorFilter(color, getPorterMode(mode));
        }
    }

    @RequiresApi(api = Build.VERSION_CODES.Q)
    static BlendMode getBlendMode(int mode) {
        // NOTE: keep in sync with src/Core/src/Primitives/FilterMode.cs
        switch (mode) {
            case 0: return BlendMode.SRC_IN;
            case 1: return BlendMode.MULTIPLY;
            case 2: return BlendMode.SRC_ATOP;
            default: throw new RuntimeException("Invalid Mode");
        }
    }

    static PorterDuff.Mode getPorterMode(int mode) {
        // NOTE: keep in sync with src/Core/src/Primitives/FilterMode.cs
        switch (mode) {
            case 0: return PorterDuff.Mode.SRC_IN;
            case 1: return PorterDuff.Mode.MULTIPLY;
            case 2: return PorterDuff.Mode.SRC_ATOP;
            default: throw new RuntimeException("Invalid Mode");
        }
    }

    private static void prepare(RequestBuilder<Drawable> builder, MauiTarget target, boolean cachingEnabled, ImageLoaderCallback callback) {
        // A special value to work around https://github.com/dotnet/maui/issues/6783 where targets
        // are actually re-used if all the variables are the same.
        // Adding this "error image" that will always load a null image makes each request unique,
        // but does not affect the various caching levels.
        builder = builder
            .error(callback);

        if (!cachingEnabled) {
            builder = builder
                .diskCacheStrategy(DiskCacheStrategy.NONE)
                .skipMemoryCache(true);
        }

        target.load(builder);
    }

    // Glyph images are small and cheap to draw, so they are drawn right away instead of through Glide.
    // Views that show the same glyph share its bitmap, which is never recycled while it is cached.
    private static final LruCache<FontModel, Bitmap> fontImageCache =
        new LruCache<FontModel, Bitmap>((int) Math.min(Runtime.getRuntime().maxMemory() / 64, Integer.MAX_VALUE)) {
            @Override
            protected int sizeOf(@NonNull FontModel key, @NonNull Bitmap value) {
                return value.getAllocationByteCount();
            }
        };

    @NonNull
    private static Bitmap getFontImage(@ColorInt int color, @NonNull String glyph, @Nullable Typeface typeface, float textSize) {
        FontModel fontModel = new FontModel(color, glyph, textSize, typeface);
        Bitmap bitmap = fontImageCache.get(fontModel);
        if (bitmap == null) {
            bitmap = FontModelResourceDecoder.drawGlyph(fontModel);
            fontImageCache.put(fontModel, bitmap);
        }
        return bitmap;
    }

    /**
     * Shows the glyph in the view right away, replacing the view's image (and stopping a load into it).
     * @return false if the view's activity was destroyed, so that nothing was shown
     */
    public static boolean setImageFromFont(@NonNull ImageView imageView, @ColorInt int color, @NonNull String glyph, @Nullable Typeface typeface, float textSize) {
        if (isContextDestroyed(imageView.getContext())) {
            return false;
        }
        Bitmap bitmap = getFontImage(color, glyph, typeface, textSize);
        // Like starting a load into the view, so that an earlier load cannot replace the glyph later.
        clearImageView(imageView);
        imageView.setImageDrawable(new FontImageDrawable(imageView.getResources(), bitmap));
        return true;
    }

    /**
     * A glyph that {@link #setImageFromFont} showed without Glide, so that the next load into the view can remove it
     * the way Glide removes an image it loaded itself.
     */
    private static final class FontImageDrawable extends BitmapDrawable {
        FontImageDrawable(Resources resources, Bitmap bitmap) {
            super(resources, bitmap);
        }
    }

    /**
     * Gets a new drawable that shows the glyph.
     * @return null if the context's activity was destroyed
     */
    @Nullable
    public static Drawable getImageFromFont(@NonNull Context context, @ColorInt int color, @NonNull String glyph, @Nullable Typeface typeface, float textSize) {
        if (isContextDestroyed(context)) {
            return null;
        }
        return new BitmapDrawable(context.getResources(), getFontImage(color, glyph, typeface, textSize));
    }

    public static String getGlyphHex(String glyph) {
        return FontModel.getGlyphHex(glyph);
    }

    private static void loadInto(RequestBuilder<Drawable> builder, ImageView imageView, boolean cachingEnabled, ImageLoaderCallback callback, Object model) {
        MauiCustomViewTarget target = new MauiCustomViewTarget(imageView, callback, model);
        prepare(builder, target, cachingEnabled, callback);
    }

    private static void load(RequestBuilder<Drawable> builder, Context context, boolean cachingEnabled, ImageLoaderCallback callback, Object model) {
        load(builder, context, cachingEnabled, callback, model, Target.SIZE_ORIGINAL, Target.SIZE_ORIGINAL);
    }

    private static void load(RequestBuilder<Drawable> builder, Context context, boolean cachingEnabled, ImageLoaderCallback callback, Object model, int width, int height) {
        MauiCustomTarget target = new MauiCustomTarget(context, callback, model, width, height);
        prepare(builder, target, cachingEnabled, callback);
    }

    public static void loadImageFromFile(ImageView imageView, String file, ImageLoaderCallback callback) {
        RequestBuilder<Drawable> builder = Glide
            .with(imageView)
            .load(file);
        loadInto(builder, imageView, true, callback, file);
    }

    public static void loadImageFromUri(ImageView imageView, String uri, boolean cachingEnabled, ImageLoaderCallback callback) {
        Uri androidUri = Uri.parse(uri);
        if (androidUri == null) {
            callback.onComplete(false, null, null);
            return;
        }
        RequestBuilder<Drawable> builder = Glide
            .with(imageView)
            .load(androidUri);
        loadInto(builder, imageView, cachingEnabled, callback, androidUri);
    }

    /**
     * Loads an image that MAUI downloaded into its own disk cache.
     * Glide does not cache the file on disk again, but keeps the decoded image in memory.
     * The version changes whenever the file content changes, so a refreshed file is never shown from Glide's memory cache.
     */
    public static void loadImageFromCachedFile(ImageView imageView, String file, long version, ImageLoaderCallback callback) {
        if (isContextDestroyed(imageView.getContext())) {
            callback.onComplete(false, null, null);
            return;
        }
        RequestBuilder<Drawable> builder = Glide
            .with(imageView)
            .load(new File(file))
            .diskCacheStrategy(DiskCacheStrategy.NONE)
            .signature(new ObjectKey(version));
        loadInto(builder, imageView, true, callback, file);
    }

    /**
     * Cancels the image load that is in progress for the view (and clears its image), as starting a new load would.
     * Used before waiting for a download, so that a previous load cannot complete into the view in the meantime.
     */
    /**
     * Stops a load into the view that has not finished yet, like starting a new load into it would (which also clears the view).
     * A load that finished, and the image it shows, are left alone.
     */
    public static void stopUnfinishedImageViewLoad(ImageView imageView) {
        MauiCustomViewTarget.stopUnfinishedLoad(imageView);
    }

    /**
     * Prepares the view for a load that does not keep the image it shows: stops an unfinished load into it like
     * {@link #stopUnfinishedImageViewLoad}, and removes a glyph that {@link #setImageFromFont} showed. Glide removes the
     * images it loaded itself when the new load starts, but it does not know about the glyph.
     */
    public static void prepareImageViewForLoad(ImageView imageView) {
        MauiCustomViewTarget.stopUnfinishedLoad(imageView);
        if (imageView.getDrawable() instanceof FontImageDrawable) {
            imageView.setImageDrawable(null);
        }
    }

    public static void clearImageView(ImageView imageView) {
        MauiCustomViewTarget.stopUnfinishedLoad(imageView);
        if (isContextDestroyed(imageView.getContext())) {
            return;
        }
        // Glide does not allow clearing from inside one of its target callbacks; the next load clears it instead.
        Object invokingCallbacks = imageView.getTag(microsoft.maui.R.id.maui_custom_view_target_running_callbacks_tag);
        if (invokingCallbacks instanceof Boolean && (Boolean) invokingCallbacks) {
            return;
        }
        Glide.with(imageView).clear(imageView);
    }

    /**
     * Loads image bytes that MAUI downloaded (and caches itself), decoding them for the view's size like a URI load.
     * Glide does not cache them on disk.
     */
    public static void loadImageFromDownloadedBytes(ImageView imageView, byte[] data, ImageLoaderCallback callback) {
        if (isContextDestroyed(imageView.getContext())) {
            callback.onComplete(false, null, null);
            return;
        }
        RequestBuilder<Drawable> builder = Glide
            .with(imageView)
            .load(data);
        loadInto(builder, imageView, false, callback, null);
    }

    public static void loadImageFromStream(ImageView imageView, InputStream inputStream, ImageLoaderCallback callback) {
        RequestBuilder<Drawable> builder = Glide
            .with(imageView)
            .load(inputStream)
            .override(Target.SIZE_ORIGINAL, Target.SIZE_ORIGINAL);
        loadInto(builder, imageView, false, callback, inputStream);
    }

    public static void loadImageFromBytes(ImageView imageView, byte[] bytes, ImageLoaderCallback callback) {
        RequestBuilder<Drawable> builder = Glide
            .with(imageView)
            .load(bytes)
            .override(Target.SIZE_ORIGINAL, Target.SIZE_ORIGINAL);
        loadInto(builder, imageView, false, callback, bytes);
    }

    public static void loadImageFromFont(ImageView imageView, @ColorInt int color, String glyph, Typeface typeface, float textSize, ImageLoaderCallback callback) {
        FontModel fontModel = new FontModel(color, glyph, textSize, typeface);
        RequestBuilder<Drawable> builder = Glide
            .with(imageView)
            .load(fontModel)
            .override(Target.SIZE_ORIGINAL, Target.SIZE_ORIGINAL);
        loadInto(builder, imageView, true, callback, fontModel);
    }

    public static void loadImageFromFile(Context context, String file, ImageLoaderCallback callback) {
        loadImageFromFile(context, file, Target.SIZE_ORIGINAL, Target.SIZE_ORIGINAL, callback);
    }

    /**
     * Loads an image file for a view of the given size (in pixels), decoding it like a load into that view would.
     */
    public static void loadImageFromFile(Context context, String file, int width, int height, ImageLoaderCallback callback) {
        if (isContextDestroyed(context)) {
            callback.onComplete(false, null, null);
            return;
        }
        RequestBuilder<Drawable> builder = Glide
            .with(context)
            .load(file);
        load(builder, context, true, callback, file, width, height);
    }

    public static void loadImageFromUri(Context context, String uri, boolean cachingEnabled, ImageLoaderCallback callback) {
        loadImageFromUri(context, uri, cachingEnabled, Target.SIZE_ORIGINAL, Target.SIZE_ORIGINAL, callback);
    }

    public static void loadImageFromUri(Context context, String uri, boolean cachingEnabled, int width, int height, ImageLoaderCallback callback) {
        if (isContextDestroyed(context)) {
            callback.onComplete(false, null, null);
            return;
        }
        Uri androidUri = Uri.parse(uri);
        if (androidUri == null) {
            callback.onComplete(false, null, null);
            return;
        }
        RequestBuilder<Drawable> builder = Glide
            .with(context)
            .load(androidUri);
        load(builder, context, cachingEnabled, callback, androidUri, width, height);
    }

    public static void loadImageFromCachedFile(Context context, String file, long version, ImageLoaderCallback callback) {
        loadImageFromCachedFile(context, file, version, Target.SIZE_ORIGINAL, Target.SIZE_ORIGINAL, callback);
    }

    public static void loadImageFromCachedFile(Context context, String file, long version, int width, int height, ImageLoaderCallback callback) {
        if (isContextDestroyed(context)) {
            callback.onComplete(false, null, null);
            return;
        }
        RequestBuilder<Drawable> builder = Glide
            .with(context)
            .load(new File(file))
            .diskCacheStrategy(DiskCacheStrategy.NONE)
            .signature(new ObjectKey(version));
        load(builder, context, true, callback, file, width, height);
    }

    public static void loadImageFromBytes(Context context, byte[] data, ImageLoaderCallback callback) {
        if (isContextDestroyed(context)) {
            callback.onComplete(false, null, null);
            return;
        }
        RequestBuilder<Drawable> builder = Glide
            .with(context)
            .load(data)
            .override(Target.SIZE_ORIGINAL, Target.SIZE_ORIGINAL);
        load(builder, context, false, callback, data);
    }

    public static void loadImageFromBytes(Context context, byte[] data, int width, int height, ImageLoaderCallback callback) {
        if (isContextDestroyed(context)) {
            callback.onComplete(false, null, null);
            return;
        }
        RequestBuilder<Drawable> builder = Glide
            .with(context)
            .load(data);
        load(builder, context, false, callback, null, width, height);
    }

    public static void loadImageFromStream(Context context, InputStream inputStream, ImageLoaderCallback callback) {
        if (isContextDestroyed(context)) {
            callback.onComplete(false, null, null);
            return;
        }
        RequestBuilder<Drawable> builder = Glide
            .with(context)
            .load(inputStream)
            .override(Target.SIZE_ORIGINAL, Target.SIZE_ORIGINAL);
        load(builder, context, false, callback, inputStream);
    }

    public static void loadImageFromFont(Context context, @ColorInt int color, String glyph, Typeface typeface, float textSize, ImageLoaderCallback callback) {
        if (isContextDestroyed(context)) {
            callback.onComplete(false, null, null);
            return;
        }
        FontModel fontModel = new FontModel(color, glyph, textSize, typeface);
        RequestBuilder<Drawable> builder = Glide
            .with(context)
            .load(fontModel)
            .override(Target.SIZE_ORIGINAL, Target.SIZE_ORIGINAL);
        load(builder, context, true, callback, fontModel);
    }

    public static ColorStateList getColorStateListForToolbarStyleableAttribute(Context context, int resId, int index) {
        // Use the appcompat styleable resource ID instead
        TintTypedArray styledAttributes = TintTypedArray.obtainStyledAttributes(context, null, androidx.appcompat.R.styleable.Toolbar, resId, 0);
        try {
            return styledAttributes.getColorStateList(index);
        } finally {
            styledAttributes.recycle();
        }
    }
    
    public static long measureAndGetWidthAndHeight(View view, int widthMeasureSpec, int heightMeasureSpec) {
        view.measure(widthMeasureSpec, heightMeasureSpec);
        int width = view.getMeasuredWidth();
        int height = view.getMeasuredHeight();
        return ((long)width << 32) | (height & 0xffffffffL);
    }

    @SuppressWarnings("deprecation") // Preserve the full display size, including system decorations.
    public static long getDisplayRealSize(@NonNull Display display) {
        DisplayMetrics metrics = new DisplayMetrics();
        display.getRealMetrics(metrics);
        return ((long)metrics.widthPixels << 32) | (metrics.heightPixels & 0xffffffffL);
    }

    /**
     * Gets the real size of the default display of the context's window manager, packed like
     * getDisplayRealSize. Returns -1 when the context has no window service or the window manager
     * has no default display, and -2 when the window service is not a WindowManager so the caller
     * can report that the same way it did before. Done in Java to avoid exposing the window
     * manager and display to .NET.
     */
    @SuppressWarnings("deprecation")
    public static long getContextDisplayRealSize(@NonNull Context context) {
        Object service = context.getSystemService(Context.WINDOW_SERVICE);
        if (service == null) {
            return -1L;
        }
        if (!(service instanceof android.view.WindowManager)) {
            return -2L;
        }

        Display display = ((android.view.WindowManager) service).getDefaultDisplay();
        if (display == null) {
            return -1L;
        }

        return getDisplayRealSize(display);
    }

    public static long getGridLayoutSpans(View view) {
        ViewGroup.LayoutParams layoutParams = view.getLayoutParams();
        if (!(layoutParams instanceof GridLayoutManager.LayoutParams)) {
            return -1L;
        }

        GridLayoutManager.LayoutParams gridParams = (GridLayoutManager.LayoutParams)layoutParams;
        return ((long)gridParams.getSpanIndex() << 32) | (gridParams.getSpanSize() & 0xffffffffL);
    }

    @NonNull
    public static ColorStateList getDefaultColorStateList(int color)
    {
        return new ColorStateList(ColorStates.DEFAULT, new int[] { color });
    }

    @NonNull
    public static ColorStateList getEditTextColorStateList(int enabled, int disabled)
    {
        return new ColorStateList(ColorStates.getEditTextState(), new int[] { enabled, disabled });
    }

    @NonNull
    public static ColorStateList getCheckBoxColorStateList(int enabledChecked, int enabledUnchecked, int disabledChecked, int disabledUnchecked)
    {
        return new ColorStateList(ColorStates.getCheckBoxState(), new int[] { enabledChecked, enabledUnchecked, disabledChecked, disabledUnchecked });
    }

    private static final class CheckBoxColorCache
    {
        private static final int[] keys = new int[16];
        private static final CheckBoxTint[] colors = new CheckBoxTint[keys.length];
        private static int next;

        static synchronized CheckBoxTint get(int color)
        {
            for (int i = 0; i < colors.length; i++) {
                if (colors[i] != null && keys[i] == color) {
                    return colors[i];
                }
            }

            CheckBoxTint list = new CheckBoxTint(color);
            keys[next] = color;
            colors[next] = list;
            next = (next + 1) % colors.length;
            return list;
        }
    }

    private static final Object NO_DEFAULT_CHECKBOX_TINT = new Object();

    /**
     * Tints the button of a check box with a color or, when useThemeDefault is true, with the
     * themed button tint that it had the first time this was called, without exposing the
     * ColorStateList to .NET. Returns false, without changing the tint, when useThemeDefault is
     * true and the check box had no button tint.
     */
    public static boolean setCheckBoxButtonTint(@NonNull android.widget.CompoundButton checkBox, boolean useThemeDefault, @ColorInt int color) {
        Object defaultTint = checkBox.getTag(microsoft.maui.R.id.maui_default_button_tint_tag);
        if (defaultTint == null) {
            ColorStateList currentTint = CompoundButtonCompat.getButtonTintList(checkBox);
            defaultTint = currentTint != null ? currentTint : NO_DEFAULT_CHECKBOX_TINT;
            checkBox.setTag(microsoft.maui.R.id.maui_default_button_tint_tag, defaultTint);
        }

        if (!useThemeDefault) {
            setCheckBoxColor(checkBox, color);
            return true;
        }
        if (defaultTint instanceof ColorStateList) {
            applyCheckBoxTint(checkBox, (ColorStateList) defaultTint);
            return true;
        }
        return false;
    }

    @NonNull
    public static ColorStateList getSwitchColorStateList(int disabled, int on, int normal)
    {
        return new ColorStateList(ColorStates.getSwitchState(), new int[] { disabled, on, normal });
    }

    @NonNull
    public static ColorStateList getSwitchTrackColorStateList(int enabledChecked, int enabledUnchecked, int disabledChecked, int disabledUnchecked)
    {
        return new ColorStateList(ColorStates.getSwitchTrackState(), new int[] { disabledChecked, disabledUnchecked, enabledChecked, enabledUnchecked });
    }

    @NonNull
    public static ColorStateList selectSwitchTrackTint(@NonNull ColorStateList checkedTint, @NonNull ColorStateList uncheckedTint)
    {
        // Flatten successive updates so each endpoint delegates straight to its selector.
        if (checkedTint instanceof SwitchTrackTint)
            checkedTint = ((SwitchTrackTint) checkedTint).checkedTint;
        if (uncheckedTint instanceof SwitchTrackTint)
            uncheckedTint = ((SwitchTrackTint) uncheckedTint).uncheckedTint;
        return checkedTint == uncheckedTint ? checkedTint : new SwitchTrackTint(checkedTint, uncheckedTint);
    }

    private static final class SwitchTrackTint extends ColorStateList {
        private static final int[] ENABLED_CHECKED = { android.R.attr.state_enabled, android.R.attr.state_checked };
        private static final int[] ENABLED_UNCHECKED = { android.R.attr.state_enabled };
        private static final int[] DISABLED_CHECKED = { android.R.attr.state_checked };
        private final ColorStateList checkedTint;
        private final ColorStateList uncheckedTint;

        SwitchTrackTint(ColorStateList checkedTint, ColorStateList uncheckedTint) {
            super(ColorStates.getSwitchTrackState(), new int[] {
                checkedTint.getColorForState(DISABLED_CHECKED, checkedTint.getDefaultColor()),
                uncheckedTint.getColorForState(ColorStates.EMPTY, uncheckedTint.getDefaultColor()),
                checkedTint.getColorForState(ENABLED_CHECKED, checkedTint.getDefaultColor()),
                uncheckedTint.getColorForState(ENABLED_UNCHECKED, uncheckedTint.getDefaultColor())
            });
            this.checkedTint = checkedTint;
            this.uncheckedTint = uncheckedTint;
        }

        @Override
        public int getColorForState(int[] stateSet, int defaultColor) {
            if (stateSet != null) {
                for (int state : stateSet) {
                    if (state == 0)
                        break;
                    if (state == android.R.attr.state_checked)
                        return checkedTint.getColorForState(stateSet, defaultColor);
                }
            }
            return uncheckedTint.getColorForState(stateSet, defaultColor);
        }

        @Override
        public ColorStateList withAlpha(int alpha) {
            return new SwitchTrackTint(checkedTint.withAlpha(alpha), uncheckedTint.withAlpha(alpha));
        }

        @Override
        public boolean isOpaque() {
            return checkedTint.isOpaque() && uncheckedTint.isOpaque();
        }
    }

    @NonNull
    public static ColorStateList getButtonColorStateList(int enabled, int disabled, int off, int pressed)
    {
        return new ColorStateList(ColorStates.getButtonState(), new int[] { enabled, disabled, off, pressed });
    }

    public static void setCheckBoxColor(@NonNull CompoundButton view, @ColorInt int color) {
        ColorStateList tint = CompoundButtonCompat.getButtonTintList(view);
        if (!(tint instanceof CheckBoxTint) || tint.getDefaultColor() != color) {
            CompoundButtonCompat.setButtonTintList(view, CheckBoxColorCache.get(color));
        }
        CompoundButtonCompat.setButtonTintMode(view, PorterDuff.Mode.SRC_IN);
    }

    public static void applyCheckBoxTint(@NonNull CompoundButton view, @NonNull ColorStateList tint) {
        CompoundButtonCompat.setButtonTintList(view, tint);
        CompoundButtonCompat.setButtonTintMode(view, PorterDuff.Mode.SRC_IN);
    }

    private static final class CheckBoxTint extends ColorStateList {
        CheckBoxTint(@ColorInt int color) {
            super(ColorStates.getCheckBoxState(), new int[] { color, color, color, color });
        }
    }

    public static void setSwitchTrackTint(@NonNull SwitchCompat view, @ColorInt int color) {
        view.setTrackTintList(ColorStateList.valueOf(color));
    }

    public static void setSwitchThumbTint(@NonNull SwitchCompat view, @ColorInt int color, boolean material3) {
        view.setThumbTintList(material3 ? ColorStateList.valueOf(color) : getDefaultColorStateList(color));
    }

    public static void setSwitchTrackColorFilter(@NonNull SwitchCompat view, @ColorInt int color, int mode) {
        Drawable track = view.getTrackDrawable();
        if (track != null) {
            setColorFilter(track, color, mode);
        }
    }

    public static boolean updateEditTextColor(@NonNull TextView view, @ColorInt int color) {
        ColorStateList tint = createEditTextColorStateList(view.getTextColors(), color);
        if (tint == null) {
            return false;
        }
        view.setTextColor(tint);
        return true;
    }

    public static void updateStepperButtons(@NonNull LinearLayout layout, boolean enableDown, boolean enableUp) {
        Button down = null;
        Button up = null;
        for (int i = 0; i < layout.getChildCount(); i++) {
            if (layout.getChildAt(i) instanceof Button) {
                Button button = (Button) layout.getChildAt(i);
                CharSequence text = button.getText();
                if (text == null) {
                    continue;
                }
                // Match the fullwidth characters set by StepperHandlerManager.
                if ("\uff0d".contentEquals(text)) {
                    down = button;
                } else if ("\uff0b".contentEquals(text)) {
                    up = button;
                }
            }
        }
        if (down != null) {
            down.setEnabled(enableDown);
        }
        if (up != null) {
            up.setEnabled(enableUp);
        }
    }

    /**
     * Gets a ColorStateList for EditText if the existing colors do not match
     * @return a ColorStateList, or null if one is not needed
     */
    public static ColorStateList createEditTextColorStateList(ColorStateList colorStateList, int color)
    {
        if (colorStateList == null) {
            return EditTextColorCache.get(color);
        }
        int[][] editTextState = ColorStates.getEditTextState();
        for (int i = 0; i < editTextState.length; i++) {
            if (colorStateList.getColorForState(editTextState[i], color) != color) {
                return EditTextColorCache.get(color);
            }
        }
        return null;
    }

    private static class EditTextColorCache
    {
        private static final ColorStateList[] colors = new ColorStateList[16];
        private static int next;

        static synchronized ColorStateList get(int color)
        {
            for (ColorStateList list : colors) {
                if (list != null && list.getDefaultColor() == color) {
                    return list;
                }
            }

            // Only cache the uniform recolor recipe, never a caller's state list.
            ColorStateList list = getEditTextColorStateList(color, color);
            colors[next] = list;
            next = (next + 1) % colors.length;
            return list;
        }
    }

    @Nullable
    public static Drawable getBottomCompoundDrawable(@NonNull TextView view) {
        // Keep the array on the Java side; callers only need the bottom slot.
        return view.getCompoundDrawablesRelative()[3];
    }

    public static boolean textMatches(@NonNull EditText editText, @Nullable String text) {
        return textMatches(editText.getText(), text);
    }

    public static boolean setTextIfChanged(@NonNull EditText editText, @Nullable String text) {
        if (textMatches(editText, text))
            return false;

        editText.setText(text);
        return true;
    }

    public static void setQueryIfChanged(@NonNull SearchView searchView, @Nullable String query) {
        if (!textMatches(searchView.getQuery(), query))
            searchView.setQuery(query, false);
    }

    private static boolean textMatches(@Nullable CharSequence current, @Nullable String desired) {
        // Compare characters rather than spans, without creating a String from the Editable.
        return TextUtils.equals(current == null ? "" : current, desired == null ? "" : desired);
    }

    /**
     * Sets the maxLength of an EditText
     * @param editText
     * @param maxLength
     */
    public static void updateMaxLength(@NonNull EditText editText, int maxLength)
    {
        setLengthFilter(editText, maxLength);

        if (maxLength < 0)
            return;

        Editable currentText = editText.getText();
        if (currentText.length() > maxLength) {
            editText.setText(currentText.subSequence(0, maxLength));
        }
    }

    /**
     * Updates the InputFilter[] of an EditText. Used for Entry and SearchBar.
     * @param editText
     * @param maxLength
     */
    public static void setLengthFilter(@NonNull EditText editText, int maxLength)
    {
        if (maxLength == -1)
            maxLength = Integer.MAX_VALUE;

        List<InputFilter> currentFilters = new ArrayList<>(Arrays.asList(editText.getFilters()));
        boolean changed = false;
        for (int i = 0; i < currentFilters.size(); i++) {
            InputFilter filter = currentFilters.get(i);
            if (filter instanceof InputFilter.LengthFilter) {
                currentFilters.remove(i);
                changed = true;
                break;
            }
        }

        if (maxLength >= 0) {
            currentFilters.add(new InputFilter.LengthFilter(maxLength));
            changed = true;
        }
        if (changed) {
            InputFilter[] newFilter = new InputFilter[currentFilters.size()];
            editText.setFilters(currentFilters.toArray(newFilter));
        }
    }

    /**
     * Computes the current WindowMetrics' bounds
     * @param activity
     * @return Rect value of the bounds
     */
    @NonNull
    public static Rect getCurrentWindowMetrics(Activity activity) {
        return WindowMetricsCalculator.Companion
            .getOrCreate()
            .computeCurrentWindowMetrics(activity)
            .getBounds();
    }

    /**
     * Writes the current window bounds to result as left, top, right and bottom, without
     * exposing the Rect to .NET.
     */
    public static void getCurrentWindowBounds(@NonNull Activity activity, @NonNull int[] result) {
        Rect bounds = getCurrentWindowMetrics(activity);
        result[0] = bounds.left;
        result[1] = bounds.top;
        result[2] = bounds.right;
        result[3] = bounds.bottom;
    }

    /**
     * Gets font metrics based on the given context and default font size
     * @param context
     * @param defaultFontSize
     * @return FontMetrics object or null if context or display metrics is null
     */
    public static Paint.FontMetrics getFontMetrics(Context context, float defaultFontSize) {
        if (context == null)
            return null;

        DisplayMetrics metrics = context.getResources().getDisplayMetrics();
        if (metrics != null) {
            return new Paint() {{
                setTextSize(
                    TypedValue.applyDimension(
                        TypedValue.COMPLEX_UNIT_SP,
                        defaultFontSize,
                        metrics
                ));
            }}.getFontMetrics();
        } else {
            return null;
        }
    }

    private static class ColorStates
    {
        static final int[] EMPTY = new int[] { };
        static final int[][] DEFAULT = new int[][] { EMPTY };

        private static int[][] editTextState, checkBoxState, switchState, switchTrackState, buttonState;

        static int[][] getEditTextState()
        {
            if (editTextState == null) {
                editTextState = new int[][] {
                  new int[] {  android.R.attr.state_enabled },
                  new int[] { -android.R.attr.state_enabled },
                };
            }
            return editTextState;
        }

        static int[][] getCheckBoxState()
        {
            if (checkBoxState == null) {
                checkBoxState = new int[][] {
                    new int[] {  android.R.attr.state_enabled,  android.R.attr.state_checked },
                    new int[] {  android.R.attr.state_enabled, -android.R.attr.state_checked },
                    new int[] { -android.R.attr.state_enabled,  android.R.attr.state_checked },
                    new int[] { -android.R.attr.state_enabled, -android.R.attr.state_checked },
                };
            }
            return checkBoxState;
        }

        static int[][] getSwitchState()
        {
            if (switchState == null) {
                switchState = new int[][] {
                    new int[] { -android.R.attr.state_enabled },
                    new int[] {  android.R.attr.state_checked },
                    EMPTY,
                };
            }
            return switchState;
        }

        static int[][] getSwitchTrackState()
        {
            if (switchTrackState == null) {
                switchTrackState = new int[][] {
                    new int[] { -android.R.attr.state_enabled, android.R.attr.state_checked },
                    new int[] { -android.R.attr.state_enabled, -android.R.attr.state_checked },
                    new int[] { android.R.attr.state_checked },
                    EMPTY,
                };
            }
            return switchTrackState;
        }

        static int[][] getButtonState()
        {
            if (buttonState == null) {
                buttonState = new int[][] {
                    new int[] {  android.R.attr.state_enabled },
                    new int[] { -android.R.attr.state_enabled },
                    new int[] { -android.R.attr.state_checked },
                    new int[] {  android.R.attr.state_pressed },
                };
            }
            return buttonState;
        }
    }

    /*
     * This method is used to get the Animatable object from a Drawable.
     * This is useful when we need to start/stop animations on a drawable.
     * @param drawable The drawable to get the Animatable object from.
     * @return The Animatable object if the drawable is an instance of Animatable, otherwise null.
     */
    public static Animatable getAnimatable(Drawable drawable) {
        if (drawable instanceof Animatable) {
            return (Animatable) drawable;
        }
        return null;
    }

    /**
     * Starts or stops an animated drawable of the image view without creating a .NET peer for the drawable.
     */
    public static void updateImageViewAnimation(@NonNull ImageView imageView, boolean isAnimationPlaying) {
        Drawable drawable = imageView.getDrawable();
        if (!(drawable instanceof Animatable)) {
            return;
        }
        Animatable animatable = (Animatable) drawable;
        if (isAnimationPlaying) {
            if (!animatable.isRunning()) {
                animatable.start();
            }
        } else if (animatable.isRunning()) {
            animatable.stop();
        }
    }

    /**
     * Checks for a drawable without returning it, so no .NET peer is created for the drawable.
     */
    public static boolean hasImageViewDrawable(@NonNull ImageView imageView) {
        return imageView.getDrawable() != null;
    }

    /*
     * Checks if the ScaleType of the ImageView is CENTER_CROP.
     * Avoids returning an object to C#.
     */
    public static boolean isImageViewCenterCrop(@NonNull ImageView imageView) {
        return imageView.getScaleType() == ImageView.ScaleType.CENTER_CROP;
    }

    /*
     * Sets View.ClipBounds without creating a Rect object in C#
     */
    public static void setClipBounds(@NonNull View view, int left, int top, int right, int bottom) {
        view.setClipBounds(new Rect(left, top, right, bottom));
    }

    private static class VisibleRectCache {
        static final AtomicReference<Rect> spare = new AtomicReference<>();
    }

    /**
     * Checks clipped visibility without passing a Rect across JNI. Borrow the scratch Rect
     * so a concurrent or reentrant visibility check cannot overwrite it.
     */
    public static boolean isViewGloballyVisible(@NonNull View view) {
        Rect rect = VisibleRectCache.spare.getAndSet(null);
        if (rect == null) {
            rect = new Rect();
        }

        try {
            return view.getGlobalVisibleRect(rect);
        } finally {
            VisibleRectCache.spare.compareAndSet(null, rect);
        }
    }

    public static void clipToCurrentBounds(@NonNull Canvas canvas) {
        // Preserve the recorded clip without returning a Rect peer to C# on every draw.
        Rect bounds = canvasClipBounds.get();
        bounds.setEmpty();
        canvas.getClipBounds(bounds);
        canvas.clipRect(bounds);
    }

    /**
     * Checks if the provided context's underlying Activity is destroyed or finishing.
     * This is used to prevent Glide crashes when attempting to load images after activity destruction.
     * @param context The context to check
     * @return true if the context is destroyed, false otherwise
     */
    public static boolean isContextDestroyed(Context context) {
        Activity activity = getActivity(context);
        if (activity != null) {
            if (activity.isFinishing() || activity.isDestroyed()) {
                return true;
            }
        }
        return false;
    }

    /**
     * Extracts the Activity from a Context, handling ContextWrapper chains.
     * @param context The context to extract the Activity from
     * @return The Activity if found, null otherwise
     */
    private static Activity getActivity(Context context) {
        if (context == null) {
            return null;
        }
        if (context instanceof Activity) {
            return (Activity) context;
        }
        if (context instanceof ContextWrapper) {
            Context baseContext = ((ContextWrapper) context).getBaseContext();
            return getActivity(baseContext);
        }
        return null;
    }

    /**
     * Returns the background of the view if MAUI created it, without making .NET wrap other backgrounds
     * (for example the ColorDrawable of a solid background color) just to check their type.
     */
    @Nullable
    public static PlatformDrawable getPlatformDrawableBackground(@NonNull View view) {
        Drawable background = view.getBackground();
        return background instanceof PlatformDrawable ? (PlatformDrawable) background : null;
    }

    /**
     * Resolves a theme color attribute for the enabled state of the view.
     * @return the ARGB color as an unsigned 32-bit value, or -1 if the theme does not define the attribute as a color
     */
    public static long getThemeStateColor(@NonNull View view, int attribute) {
        Context context = view.getContext();
        android.content.res.Resources.Theme theme = context != null ? context.getTheme() : null;
        if (theme == null) {
            return -1;
        }

        android.content.res.TypedArray attributes = theme.obtainStyledAttributes(new int[] { attribute });
        try {
            ColorStateList colors = attributes.getColorStateList(0);
            if (colors == null) {
                return -1;
            }

            int[] state = new int[] { view.isEnabled() ? android.R.attr.state_enabled : -android.R.attr.state_enabled };
            return colors.getColorForState(state, Color.BLACK) & 0xffffffffL;
        } finally {
            attributes.recycle();
        }
    }
}
