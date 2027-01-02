package com.microsoft.maui;

import android.app.Application;
import android.content.Context;
import android.os.Build;

import android.graphics.BlurMaskFilter;
import android.graphics.Color;
import android.graphics.Bitmap;
import android.graphics.drawable.Drawable;
import android.graphics.Canvas;
import android.graphics.MaskFilter;
import android.graphics.Matrix;
import android.graphics.Paint;
import android.graphics.Path;
import android.graphics.PorterDuff;
import android.graphics.Rect;
import android.graphics.RectF;
import android.graphics.Shader;


import android.view.View;
import android.view.ViewParent;
import android.view.ViewTreeObserver;

import androidx.annotation.NonNull;

import com.microsoft.maui.PlatformPaintType;
import com.microsoft.maui.PlatformShadowDrawable;
import com.microsoft.maui.glide.ShadowBitmapPool;

import com.bumptech.glide.load.engine.bitmap_recycle.BitmapPool;
import com.bumptech.glide.load.engine.cache.MemorySizeCalculator;

public abstract class PlatformWrapperView extends PlatformContentViewGroup {

    // Keep an overflow shadow's ARGB bitmap and alpha mask below 20 MiB combined.
    // This limit is aligned to the bitmap pool's 48-pixel grid.
    private static final int MAX_OVERFLOW_SHADOW_BITMAP_DIMENSION = 2016;

    public PlatformWrapperView(Context context) {
        super(context);
        this.viewBounds = new Rect();
        this.bitmapPool = ShadowBitmapPool.get(context);
        setClipChildren(false);
        setWillNotDraw(true);
    }

    private final BitmapPool bitmapPool;
    private final Rect viewBounds;
    private RectF shadowClipBounds;
    private Rect shadowCaptureBounds;
    private boolean hasShadowCaptureBounds;
    private Rect visibleShadowBounds;
    private Rect lastCaptureBounds;
    private Rect hardwareShadowExtent;
    private Rect hardwareCaptureBounds;
    private Rect lastHardwareCaptureBounds;
    private RectF transformedShadowBounds;
    private Matrix shadowTransform;
    private Matrix inverseShadowTransform;
    private ViewTreeObserver.OnPreDrawListener shadowViewportListener;

    private Paint shadowPaint;
    private Bitmap shadowBitmap;
    private float shadowBitmapX;
    private float shadowBitmapY;
    private float shadowBitmapScale = 1;
    private Paint shadowBitmapPaint;
    private BlurMaskFilter scaledShadowBlur;
    private float scaledShadowBlurRadius;
    private Canvas shadowCanvas;
    private Matrix shadowStyleTransform;
    private boolean shadowInvalidated = true;
    private boolean hasClip = false;
    private boolean hasShadow = false;

    private float offsetX = 0;
    private float offsetY = 0;
    private float radius = 0;

    private PlatformDrawableStyle shadowStyle = new PlatformDrawableStyle();

    @Override
    protected void setHasClip(boolean hasClip) {
        super.setHasClip(hasClip);
        this.hasClip = hasClip;
        this.shadowInvalidated = true;
    }

    protected final void setLinearGradientShadow(float radius, float offsetX, float offsetY, float x1, float y1, float x2, float y2, int[] colors, float[] positions) {
        this.radius = radius;
        this.offsetX = offsetX;
        this.offsetY = offsetY;
        float[] bounds = { x1, y1, x2, y2 };
        this.shadowStyle.setStyle(PlatformPaintType.LINEAR, 0, colors, positions, bounds);
        onShadowStyleChanged();
    }
    
    protected final void setRadialGradientShadow(float radius, float offsetX, float offsetY, float x, float y, float gradientRadius, int[] colors, float[] positions) {
        this.radius = radius;
        this.offsetX = offsetX;
        this.offsetY = offsetY;
        float[] bounds = { x, y, gradientRadius };
        this.shadowStyle.setStyle(PlatformPaintType.RADIAL, 0, colors, positions, bounds);
        onShadowStyleChanged();
    }
    
    protected final void setSolidShadow(float radius, float offsetX, float offsetY, int solidColor) {
        this.radius = radius;
        this.offsetX = offsetX;
        this.offsetY = offsetY;
        this.shadowStyle.setStyle(PlatformPaintType.SOLID, solidColor, null, null, null);
        onShadowStyleChanged();
    }

    protected final void setNoShadow() {
        this.radius = 0;
        this.offsetX = 0;
        this.offsetY = 0;
        this.shadowStyle.setStyle(PlatformPaintType.NONE, 0, null, null, null);
        onShadowStyleChanged();
    }

    private void onShadowStyleChanged() {
        this.hasShadow = (this.shadowStyle.getPaintType() != PlatformPaintType.NONE);
        if (!this.hasShadow) {
            stopTrackingShadowViewport();
            this.shadowPaint = null;
            this.shadowCanvas = null;
            if (this.shadowBitmap != null) {
                this.bitmapPool.put(this.shadowBitmap);
                this.shadowBitmap = null;
            }
        } else {
            this.shadowCanvas = new Canvas();
            this.shadowPaint = new Paint();
            this.shadowPaint.setAntiAlias(true);
            this.shadowPaint.setDither(true);
            this.shadowPaint.setFilterBitmap(true);
            this.shadowPaint.setStyle(Paint.Style.FILL_AND_STROKE);

            if (this.radius > 0) {
                this.shadowPaint.setMaskFilter(new BlurMaskFilter(this.radius, BlurMaskFilter.Blur.NORMAL));
            }
        }

        this.shadowInvalidated = true;
        invalidate();
    }

    @Override
    protected void onDetachedFromWindow() {
        stopTrackingShadowViewport();
        super.onDetachedFromWindow();
        this.shadowInvalidated = true;
        if (this.shadowBitmap != null) {
            this.bitmapPool.put(this.shadowBitmap);
            this.shadowBitmap = null;
        }
    }

    @Override
    protected void onLayout(boolean changed, int left, int top, int right, int bottom) {
        this.shadowInvalidated = true;
    }

    @Override
    public void requestLayout() {
        super.requestLayout();
        this.shadowInvalidated = true;
    }

    @Override
    public void invalidate() {
        super.invalidate();
        this.shadowInvalidated = true;
    }

    @Override
    public void onDescendantInvalidated(@NonNull View child, @NonNull View target) {
        super.onDescendantInvalidated(child, target);

        if (shouldInvalidateShadow(child, target)) {
            invalidate();
        }
    }

    protected final boolean shouldInvalidateShadow(@NonNull View child, @NonNull View target) {
        // Shadowed controls such as Switch need a wrapper redraw when the immediate child
        // animates. Deeper descendants redraw through their own RenderNodes; invalidating the
        // wrapper for them makes scrolling content redraw the entire shadowed container.
        return this.hasShadow && child == target;
    }

    protected final void setShadowCaptureBounds(int left, int top, int right, int bottom) {
        if (this.shadowCaptureBounds == null) {
            this.shadowCaptureBounds = new Rect();
        }
        this.shadowCaptureBounds.set(left, top, right, bottom);
        this.hasShadowCaptureBounds = true;
        this.shadowInvalidated = true;
    }

    protected final void clearShadowCaptureBounds() {
        this.shadowInvalidated |= this.hasShadowCaptureBounds;
        this.hasShadowCaptureBounds = false;
    }

    // API 25 and below: invalidateChildInParent() is the legacy path called when a
    // descendant calls invalidate() in software or pre-26 hardware-accelerated mode.
    // Same shadow-stale problem applies — force wrapper redraw when shadow is active.
    @Override
    public ViewParent invalidateChildInParent(int[] location, Rect dirty) {
        if (this.hasShadow) {
            invalidate();
        }
        return super.invalidateChildInParent(location, dirty);
    }

    @Override
    protected void onMeasure(int widthMeasureSpec, int heightMeasureSpec) {
        if (getChildCount() == 0) {
            super.onMeasure(widthMeasureSpec, heightMeasureSpec);
            return;
        }

        View child = getChildAt(0);
        viewBounds.set(0, 0, MeasureSpec.getSize(widthMeasureSpec), MeasureSpec.getSize(heightMeasureSpec));
        child.measure(widthMeasureSpec, heightMeasureSpec);
        setMeasuredDimension(child.getMeasuredWidth(), child.getMeasuredHeight());
    }

    @Override
    protected void dispatchDraw(Canvas canvas) {
        if (this.shadowStyle.getPaintType() != PlatformPaintType.NONE) {
            int viewWidth = this.viewBounds.width();
            int viewHeight = this.viewBounds.height();
            if (getChildCount() > 0)
            {
                View child = getChildAt(0);
                if (viewWidth == 0)
                    viewWidth = child.getMeasuredWidth();
                if (viewHeight == 0)
                    viewHeight = child.getMeasuredHeight();
            }

            if (viewWidth > 0 && viewHeight > 0) {
                drawShadow(canvas, viewWidth, viewHeight);
            }
        }

        super.dispatchDraw(canvas);
    }

    protected void drawShadow(@NonNull Canvas canvas, int viewWidth, int viewHeight) {
        if (getChildCount() > 0)
        {
            View child = getChildAt(0);
            Drawable background = child.getBackground();
            // See if we can quickly draw shadow through Canvas API thanks to the fact we have a solid content
            if (background != null && background instanceof PlatformShadowDrawable && ((PlatformShadowDrawable)background).canDrawShadow()) {
                stopTrackingShadowViewport();
                // Layout has already happened on the child view, but not on its drawable, so we need to set the bounds manually
                int left = child.getLeft();
                int top = child.getTop();
                int right = child.getRight();
                int bottom = child.getBottom();
                background.setBounds(0, 0, right - left, bottom - top);
                // Draw shadow through the drawable
                drawShadowViaPlatformShadowDrawable(canvas, (PlatformShadowDrawable)background, viewWidth, viewHeight);
                return;
            }

            // Otherwise, draw shadow through dispatchDraw / bitmap generation / .. (very expensive)
            drawShadowViaDispatchDraw(canvas, viewWidth, viewHeight, child);
        } else {
            stopTrackingShadowViewport();
        }
    }

    private void drawShadowViaPlatformShadowDrawable(@NonNull Canvas canvas, @NonNull PlatformShadowDrawable drawable, int viewWidth, int viewHeight) {
        int radiusSafeSpace = getRadiusSafeSpace();
        int bitmapWidth = viewWidth + radiusSafeSpace;
        int bitmapHeight = viewHeight + radiusSafeSpace;

        // Apply shadow style
        this.shadowStyle.applyStyle(this.shadowPaint, bitmapWidth, bitmapHeight, null);

        Path clipPath = this.hasClip ? getClipPath(viewWidth, viewHeight) : null;

        canvas.save();
        canvas.translate(this.offsetX, this.offsetY);
        drawable.drawShadow(canvas, this.shadowPaint, clipPath);
        canvas.restore();
    }

    private void drawShadowViaDispatchDraw(@NonNull Canvas canvas, int viewWidth, int viewHeight, @NonNull View child) {
        // Use the laid-out child bounds, including any mirrored overflow, without resizing the wrapper.
        int captureLeft = Math.min(0, child.getLeft());
        int captureTop = Math.min(0, child.getTop());
        int captureRight = Math.max(viewWidth, child.getRight());
        int captureBottom = Math.max(viewHeight, child.getBottom());
        boolean overflowing = child.getLeft() < 0 || child.getTop() < 0 ||
                child.getRight() > getWidth() || child.getBottom() > getHeight();
        if (this.shadowInvalidated || overflowing || this.shadowViewportListener != null) {
            if (this.hasShadowCaptureBounds) {
                captureLeft = this.shadowCaptureBounds.left;
                captureTop = this.shadowCaptureBounds.top;
                captureRight = this.shadowCaptureBounds.right;
                captureBottom = this.shadowCaptureBounds.bottom;
            }
            Path clipPath = this.hasClip ? getClipPath(normalizeForPool(viewWidth), normalizeForPool(viewHeight)) : null;
            // Keep the legacy shadow raster and shader origin for unexpanded controls.
            if ((overflowing || this.hasShadowCaptureBounds) && clipPath != null && !clipPath.isInverseFillType()) {
                if (this.shadowClipBounds == null) {
                    this.shadowClipBounds = new RectF();
                }
                clipPath.computeBounds(this.shadowClipBounds, true);
                captureLeft = Math.max(captureLeft, (int)Math.floor(this.shadowClipBounds.left));
                captureTop = Math.max(captureTop, (int)Math.floor(this.shadowClipBounds.top));
                captureRight = Math.min(captureRight, (int)Math.ceil(this.shadowClipBounds.right));
                captureBottom = Math.min(captureBottom, (int)Math.ceil(this.shadowClipBounds.bottom));
            }
            int radiusSafeSpace = getRadiusSafeSpace();
            if (overflowing && captureRight > captureLeft && captureBottom > captureTop) {
                if (this.visibleShadowBounds == null) {
                    this.visibleShadowBounds = new Rect();
                    this.lastCaptureBounds = new Rect();
                }
                // Map the visible output back to the alpha mask, with a halo for blur and filtering.
                double halo = (double)radiusSafeSpace + 1;
                boolean hardware = canvas.isHardwareAccelerated();
                if (hardware) {
                    if (this.hardwareShadowExtent == null) {
                        this.hardwareShadowExtent = new Rect();
                        this.hardwareCaptureBounds = new Rect();
                        this.lastHardwareCaptureBounds = new Rect();
                        this.transformedShadowBounds = new RectF();
                        this.shadowTransform = new Matrix();
                        this.inverseShadowTransform = new Matrix();
                    }
                    this.hardwareCaptureBounds.set(captureLeft, captureTop, captureRight, captureBottom);
                    this.hardwareShadowExtent.set(
                            (int)Math.floor(captureLeft + (double)this.offsetX - halo),
                            (int)Math.floor(captureTop + (double)this.offsetY - halo),
                            (int)Math.ceil(captureRight + (double)this.offsetX + halo),
                            (int)Math.ceil(captureBottom + (double)this.offsetY + halo));
                    getHardwareShadowViewport(this.visibleShadowBounds);
                } else {
                    canvas.getClipBounds(this.visibleShadowBounds);
                }
                int left = captureLeft;
                int top = captureTop;
                int right = captureRight;
                int bottom = captureBottom;
                limitCaptureToVisibleShadow(this.visibleShadowBounds, left, top, right, bottom, halo);
                captureLeft = this.visibleShadowBounds.left;
                captureTop = this.visibleShadowBounds.top;
                captureRight = this.visibleShadowBounds.right;
                captureBottom = this.visibleShadowBounds.bottom;
                if (hardware) {
                    this.lastHardwareCaptureBounds.set(this.visibleShadowBounds);
                    if (this.shadowViewportListener == null && isAttachedToWindow()) {
                        this.shadowViewportListener = this::onShadowPreDraw;
                        getViewTreeObserver().addOnPreDrawListener(this.shadowViewportListener);
                    }
                }
            } else {
                stopTrackingShadowViewport();
            }

            if (this.lastCaptureBounds != null) {
                this.shadowInvalidated |= this.lastCaptureBounds.left != captureLeft || this.lastCaptureBounds.top != captureTop ||
                        this.lastCaptureBounds.right != captureRight || this.lastCaptureBounds.bottom != captureBottom;
                this.lastCaptureBounds.set(captureLeft, captureTop, captureRight, captureBottom);
            }
            if (!this.shadowInvalidated) {
                drawCachedShadow(canvas);
                return;
            }
            this.shadowInvalidated = false;
            if (captureRight <= captureLeft || captureBottom <= captureTop) {
                if (this.shadowBitmap != null) {
                    this.shadowCanvas.setBitmap(null);
                    this.bitmapPool.put(this.shadowBitmap);
                    this.shadowBitmap = null;
                }
                return;
            }

            double localWidth = (double)captureRight - captureLeft;
            double localHeight = (double)captureBottom - captureTop;
            double paddedSize = Math.max(localWidth, localHeight) + radiusSafeSpace;
            // Inverse viewport mapping can leave thousands of local pixels per output pixel.
            // Reduce the raster resolution, not the captured area.
            float scale = overflowing && paddedSize > MAX_OVERFLOW_SHADOW_BITMAP_DIMENSION
                    ? (float)((MAX_OVERFLOW_SHADOW_BITMAP_DIMENSION - 2) / paddedSize) : 1;
            this.shadowBitmapScale = scale;
            int captureWidth = (int)Math.ceil(localWidth * scale);
            int captureHeight = (int)Math.ceil(localHeight * scale);
            int padding = (int)Math.ceil((double)radiusSafeSpace * scale);
            int bitmapWidth = normalizeForPool(captureWidth + padding);
            int bitmapHeight = normalizeForPool(captureHeight + padding);
            int drawOriginX = (bitmapWidth - captureWidth) / 2;
            int drawOriginY = (bitmapHeight - captureHeight) / 2;

            if (this.shadowBitmap != null) {
                if (this.shadowBitmap.getWidth() == bitmapWidth && this.shadowBitmap.getHeight() == bitmapHeight) {
                    this.shadowBitmap.eraseColor(Color.TRANSPARENT);
                } else {
                    this.bitmapPool.put(this.shadowBitmap);
                    this.shadowBitmap = this.bitmapPool.get(bitmapWidth, bitmapHeight, Bitmap.Config.ARGB_8888);
                }
            } else {
                this.shadowBitmap = this.bitmapPool.get(bitmapWidth, bitmapHeight, Bitmap.Config.ARGB_8888);
            }

            this.shadowCanvas.setBitmap(this.shadowBitmap);

            // Create the local copy of all content to draw bitmap as a bottom layer of natural canvas.
            Bitmap extractAlpha = this.bitmapPool.get(normalizeForPool(captureWidth), normalizeForPool(captureHeight), Bitmap.Config.ALPHA_8);
            Canvas alphaCanvas = new Canvas(extractAlpha);
            alphaCanvas.scale(scale, scale);
            alphaCanvas.translate(-(float)captureLeft, -(float)captureTop);
            if (this.hasShadowCaptureBounds || overflowing) {
                alphaCanvas.clipRect(captureLeft, captureTop, captureRight, captureBottom);
            }
            if (clipPath != null) {
                alphaCanvas.clipPath(clipPath);
            }
            viewGroupDispatchDraw(alphaCanvas);

            // Keep gradient coordinates relative to the original shadow, not the expanded mask.
            int styleWidth = normalizeForPool(viewWidth + radiusSafeSpace);
            int styleHeight = normalizeForPool(viewHeight + radiusSafeSpace);
            int styleOriginX = (styleWidth - viewWidth) / 2;
            int styleOriginY = (styleHeight - viewHeight) / 2;
            this.shadowStyle.applyStyle(this.shadowPaint, styleWidth, styleHeight, null);

            // Why don't we simply draw the alpha bitmap directly on the view canvas?
            // Reason: setMaskFilter (used by shadowPaint) is *not* supported in hardware accelerated mode
            // https://developer.android.com/develop/ui/views/graphics/hardware-accel
            // If we use `SOFTWARE` layer, than we fall into a view-clipped `Canvas` where we can't draw the outer shadow.
            Shader styleShader = this.shadowPaint.getShader();
            MaskFilter originalBlur = null;
            boolean rescaleBlur = scale != 1 && this.radius > 0;
            if (rescaleBlur) {
                float scaledRadius = this.radius * scale;
                if (this.scaledShadowBlurRadius != scaledRadius) {
                    this.scaledShadowBlur = scaledRadius > 0 ? new BlurMaskFilter(scaledRadius, BlurMaskFilter.Blur.NORMAL) : null;
                    this.scaledShadowBlurRadius = scaledRadius;
                }
                originalBlur = this.shadowPaint.getMaskFilter();
                this.shadowPaint.setMaskFilter(this.scaledShadowBlur);
            }
            this.shadowCanvas.save();
            if (styleShader != null && (overflowing || this.hasShadowCaptureBounds)) {
                if (this.shadowStyleTransform == null) {
                    this.shadowStyleTransform = new Matrix();
                }
                // Draw at the mask origin so Android cannot shift the wrapper-relative shader
                // by the bitmap destination. Reset the cached shader for other shadow paths.
                this.shadowStyleTransform.setScale(scale, scale);
                this.shadowStyleTransform.preTranslate(-styleOriginX - (float)captureLeft, -styleOriginY - (float)captureTop);
                this.shadowCanvas.translate(drawOriginX, drawOriginY);
                styleShader.setLocalMatrix(this.shadowStyleTransform);
                this.shadowCanvas.drawBitmap(extractAlpha, 0, 0, this.shadowPaint);
                styleShader.setLocalMatrix(null);
            } else {
                this.shadowCanvas.translate(drawOriginX - styleOriginX - captureLeft, drawOriginY - styleOriginY - captureTop);
                this.shadowCanvas.drawBitmap(extractAlpha, styleOriginX + captureLeft, styleOriginY + captureTop, this.shadowPaint);
            }
            this.shadowCanvas.restore();
            if (rescaleBlur) {
                this.shadowPaint.setMaskFilter(originalBlur);
            }

            this.bitmapPool.put(extractAlpha);

            this.shadowBitmapX = this.offsetX + captureLeft - drawOriginX / scale;
            this.shadowBitmapY = this.offsetY + captureTop - drawOriginY / scale;
        }

        drawCachedShadow(canvas);
    }

    private void drawCachedShadow(@NonNull Canvas canvas) {
        if (this.shadowBitmap != null) {
            if (this.shadowBitmapScale == 1) {
                canvas.drawBitmap(this.shadowBitmap, this.shadowBitmapX, this.shadowBitmapY, null);
            } else {
                if (this.shadowBitmapPaint == null) {
                    this.shadowBitmapPaint = new Paint(Paint.FILTER_BITMAP_FLAG);
                }
                int save = canvas.save();
                canvas.translate(this.shadowBitmapX, this.shadowBitmapY);
                float bitmapToLocal = 1 / this.shadowBitmapScale;
                canvas.scale(bitmapToLocal, bitmapToLocal);
                canvas.drawBitmap(this.shadowBitmap, 0, 0, this.shadowBitmapPaint);
                canvas.restoreToCount(save);
            }
        }
    }

    private void getHardwareShadowViewport(@NonNull Rect bounds) {
        // A recording canvas reports the wrapper's bounds, not the ancestor clip of its RenderNode.
        bounds.set(this.hardwareShadowExtent);
        ViewParent parent = getParent();
        if (parent == null) {
            return;
        }
        if (!parent.getChildVisibleRect(this, bounds, null)) {
            bounds.setEmpty();
            return;
        }
        this.shadowTransform.reset();
        transformToRoot(this, this.shadowTransform);
        if (!this.shadowTransform.invert(this.inverseShadowTransform)) {
            bounds.setEmpty();
            return;
        }
        this.transformedShadowBounds.set(bounds);
        this.inverseShadowTransform.mapRect(this.transformedShadowBounds);
        this.transformedShadowBounds.roundOut(bounds);
    }

    private static void transformToRoot(@NonNull View view, @NonNull Matrix matrix) {
        if (view.getParent() instanceof View) {
            View parent = (View)view.getParent();
            transformToRoot(parent, matrix);
            matrix.preTranslate(-parent.getScrollX(), -parent.getScrollY());
        }
        matrix.preTranslate(view.getLeft(), view.getTop());
        matrix.preConcat(view.getMatrix());
    }

    private boolean onShadowPreDraw() {
        if (this.shadowInvalidated) {
            return true;
        }
        // Moving or clipping an ancestor need not re-record this RenderNode.
        getHardwareShadowViewport(this.visibleShadowBounds);
        Rect source = this.hardwareCaptureBounds;
        limitCaptureToVisibleShadow(this.visibleShadowBounds, source.left, source.top, source.right, source.bottom,
                (double)getRadiusSafeSpace() + 1);
        if (!this.visibleShadowBounds.equals(this.lastHardwareCaptureBounds)) {
            invalidate();
        }
        return true;
    }

    private void limitCaptureToVisibleShadow(@NonNull Rect bounds, int left, int top, int right, int bottom, double halo) {
        if (bounds.isEmpty()) {
            return;
        }
        bounds.set(Math.max(left, (int)Math.floor(bounds.left - (double)this.offsetX - halo)),
                Math.max(top, (int)Math.floor(bounds.top - (double)this.offsetY - halo)),
                Math.min(right, (int)Math.ceil(bounds.right - (double)this.offsetX + halo)),
                Math.min(bottom, (int)Math.ceil(bounds.bottom - (double)this.offsetY + halo)));
        if (bounds.isEmpty()) {
            bounds.setEmpty();
        }
    }

    private void stopTrackingShadowViewport() {
        if (this.shadowViewportListener != null) {
            getViewTreeObserver().removeOnPreDrawListener(this.shadowViewportListener);
            this.shadowViewportListener = null;
        }
    }

    private int getRadiusSafeSpace() {
        // Account for potentially different blurring algorithms
        return (int)(this.radius * 3);
    }

    private static int normalizeForPool(int pixels) {
        // We want to reuse memory as much as possible so let's normalize bitmaps to the nearest 48px grid.
        return (int)(Math.ceil(((double)pixels) / 48.0) * 48.0);
    }
}
