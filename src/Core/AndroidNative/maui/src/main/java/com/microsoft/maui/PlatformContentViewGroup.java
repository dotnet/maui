package com.microsoft.maui;

import android.content.Context;
import android.graphics.Canvas;
import android.graphics.Outline;
import android.graphics.Path;
import android.os.Build;
import android.util.AttributeSet;
import android.view.View;
import android.view.ViewGroup;
import android.view.ViewOutlineProvider;

public abstract class PlatformContentViewGroup extends ViewGroup {

    public PlatformContentViewGroup(Context context) {
        super(context);
    }

    public PlatformContentViewGroup(Context context, AttributeSet attrs) {
        super(context, attrs);
    }

    public PlatformContentViewGroup(Context context, AttributeSet attrs, int defStyle) {
        super(context, attrs, defStyle);
    }

    public PlatformContentViewGroup(Context context, AttributeSet attrs, int defStyle, int defStyleRes) {
        super(context, attrs, defStyle, defStyleRes);
    }

    private boolean hasClip = false;

    // Clip shape (see PlatformShapes); NONE means getClipPath() provides the path
    private int clipShapeKind = PlatformShapes.NONE;
    private float clipBorderThickness;
    private float clipCornerRadius;
    private float clipShapeStrokeThickness;
    private boolean cacheClipPath;
    private boolean clipToShapeOutline;

    // The last clip path and the size it was built for; kept while detached so recycled views reuse it
    private Path cachedClipPath;
    private int cachedClipWidth = -1;
    private int cachedClipHeight = -1;

    // Geometry of the content clip shape, the size it was computed for (-1 when not computed) and whether it isn't degenerate
    private final float[] contentClipGeometry = new float[PlatformShapes.GEOMETRY_SIZE];
    private int contentClipGeometryWidth = -1;
    private int contentClipGeometryHeight = -1;
    private boolean hasContentClipGeometry;

    // Set when the last draw skipped the content clip because the children were inside it
    private boolean contentClipSkippedForChildren;

    /**
     * Set by C#, determining if we need to call getClipPath()
     * Intentionally invalidates the view in case clip changed
     * @param hasClip
     */
    protected void setHasClip(boolean hasClip) {
        setClipShape(hasClip, PlatformShapes.NONE, 0, 0, 0, false);
    }

    /**
     * Set by C# to describe the clip. Simple shapes are built natively (values in pixels);
     * other shapes call getClipPath(), whose result is reused for the same size when cachePath is true.
     * Intentionally invalidates the view in case clip changed.
     */
    protected final void setClipShape(boolean hasClip, int kind, float borderThickness, float cornerRadius,
            float shapeStrokeThickness, boolean cachePath) {
        this.hasClip = hasClip;
        this.clipShapeKind = hasClip ? kind : PlatformShapes.NONE;
        this.clipBorderThickness = borderThickness;
        this.clipCornerRadius = cornerRadius;
        this.clipShapeStrokeThickness = shapeStrokeThickness;
        this.cacheClipPath = hasClip && (cachePath || kind != PlatformShapes.NONE);
        this.cachedClipWidth = -1;
        this.cachedClipHeight = -1;
        this.contentClipGeometryWidth = -1;
        this.contentClipGeometryHeight = -1;
        if (!this.cacheClipPath) {
            this.cachedClipPath = null;
        }

        // Simple shapes clip to their outer shape outline on the render thread (see ShapeOutlineProvider).
        // Without strokes that outline is also the content clip, otherwise the content clip is applied in
        // dispatchDraw unless the children are inside it.
        boolean useOutline = this.clipShapeKind != PlatformShapes.NONE;
        if (useOutline != this.clipToShapeOutline) {
            this.clipToShapeOutline = useOutline;
            setOutlineProvider(useOutline ? ShapeOutlineProvider.INSTANCE : ViewOutlineProvider.BACKGROUND);
            setClipToOutline(useOutline);
        } else if (useOutline) {
            invalidateOutline();
        }

        invalidate();
    }

    @Override
    protected void dispatchDraw(Canvas canvas) {
        boolean skippedForChildren = false;

        // Only call into C# if there is a Clip
        if (hasClip) {
            // The clip is in view coordinates; a software canvas (e.g. a shadow bitmap) can be larger than the view
            int width = getWidth();
            int height = getHeight();
            boolean clipped = false;

            // Software canvases (e.g. shadow bitmaps and snapshots) ignore the outline, so they always use the path
            if (canvas.isHardwareAccelerated()) {
                if (isContentClippedByOutline(width, height)) {
                    clipped = true;
                } else if (areChildrenInsideContentClip(width, height)) {
                    clipped = true;
                    skippedForChildren = true;
                }
            }

            if (!clipped) {
                Path path = getCachedClipPath(width, height);
                if (path != null) {
                    canvas.clipPath(path);
                }
            }
        }

        contentClipSkippedForChildren = skippedForChildren;
        super.dispatchDraw(canvas);
    }

    @Override
    public void onDescendantInvalidated(View child, View target) {
        super.onDescendantInvalidated(child, target);

        // A child moving, resizing or changing its transform doesn't redraw this view, so the decision
        // to skip the content clip has to be made again
        if (contentClipSkippedForChildren && child == target) {
            contentClipSkippedForChildren = false;
            invalidate();
        }
    }

    private boolean isStroked() {
        return clipBorderThickness != 0 || clipShapeStrokeThickness != 0;
    }

    private boolean isContentClippedByOutline(int width, int height) {
        if (!clipToShapeOutline || isStroked()) {
            return false;
        }

        // Before API 33 only rectangles, round rectangles and circles clip; other ellipses need a path
        return clipShapeKind != PlatformShapes.ELLIPSE || width == height || Build.VERSION.SDK_INT >= 33;
    }

    /**
     * Returns whether every drawn child is inside the content clip. Such children are clipped to their
     * bounds by this view (clipChildren), which makes the content clip redundant.
     */
    private boolean areChildrenInsideContentClip(int width, int height) {
        // onDescendantInvalidated() reports child property changes from API 28
        if (clipShapeKind == PlatformShapes.NONE || Build.VERSION.SDK_INT < 28 ||
                !getClipChildren() || getScrollX() != 0 || getScrollY() != 0 || getForeground() != null) {
            return false;
        }

        if (contentClipGeometryWidth != width || contentClipGeometryHeight != height) {
            contentClipGeometryWidth = width;
            contentClipGeometryHeight = height;
            hasContentClipGeometry = PlatformShapes.getContentClipShape(contentClipGeometry, clipShapeKind, width, height,
                clipBorderThickness, clipCornerRadius, clipShapeStrokeThickness);
        }

        if (!hasContentClipGeometry) {
            return false;
        }

        int count = getChildCount();
        for (int i = 0; i < count; i++) {
            View child = getChildAt(i);
            if (child.getAnimation() != null) {
                return false;
            }
            if (child.getVisibility() != View.VISIBLE) {
                continue;
            }
            if (child.getZ() != 0 || !child.getMatrix().isIdentity() ||
                    !PlatformShapes.containsRect(contentClipGeometry, clipShapeKind,
                        child.getLeft(), child.getTop(), child.getRight(), child.getBottom())) {
                return false;
            }
        }

        return true;
    }

    private Path getCachedClipPath(int width, int height) {
        if (cacheClipPath && cachedClipWidth == width && cachedClipHeight == height) {
            return cachedClipPath;
        }

        Path path = null;
        if (clipShapeKind != PlatformShapes.NONE) {
            path = cachedClipPath != null ? cachedClipPath : new Path();
            if (!PlatformShapes.buildContentClipPath(path, contentClipGeometry, clipShapeKind, width, height,
                    clipBorderThickness, clipCornerRadius, clipShapeStrokeThickness)) {
                path = null;
            }
            // contentClipGeometry now describes this size
            contentClipGeometryWidth = width;
            contentClipGeometryHeight = height;
            hasContentClipGeometry = path != null;
        }

        if (path == null) {
            path = getClipPath(width, height);
        }

        if (cacheClipPath) {
            cachedClipPath = path;
            cachedClipWidth = width;
            cachedClipHeight = height;
        }

        return path;
    }

    /**
     * Provides the outer shape of the border. A border stroke is drawn inside this shape: the stroke of
     * a round rectangle with radius r has an outer radius of at least r, and the stroke of a circle is a circle.
     * The stroke of other ellipses isn't an ellipse, so those only clip to their bounds.
     */
    private static final class ShapeOutlineProvider extends ViewOutlineProvider {
        static final ShapeOutlineProvider INSTANCE = new ShapeOutlineProvider();

        @Override
        public void getOutline(View view, Outline outline) {
            PlatformContentViewGroup group = (PlatformContentViewGroup) view;
            int width = view.getWidth();
            int height = view.getHeight();

            switch (group.clipShapeKind) {
                case PlatformShapes.ROUND_RECTANGLE:
                    outline.setRoundRect(0, 0, width, height,
                        Math.max(0, Math.min(group.clipCornerRadius, Math.min(width, height) / 2f)));
                    break;
                case PlatformShapes.ELLIPSE:
                    if (width == height || !group.isStroked()) {
                        outline.setOval(0, 0, width, height);
                    } else {
                        outline.setRect(0, 0, width, height);
                    }
                    break;
                default:
                    outline.setRect(0, 0, width, height);
                    break;
            }

            // Like the background outline this view had before, the outline casts no elevation shadow
            outline.setAlpha(0);
        }
    }

    /**
     * Available for use from C# to call ViewGroup's dispatchDraw()
     * @param canvas
     */
    protected final void viewGroupDispatchDraw(Canvas canvas) {
        super.dispatchDraw(canvas);
    }

    /**
     * Implemented in C# for Clip/Geometry logic
     * @param width
     * @param height
     * @return a Path to pass to canvas.clipPath() or null if not needed
     */
    protected abstract Path getClipPath(int width, int height);
}
