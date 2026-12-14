package com.microsoft.maui;

import android.graphics.Path;

/**
 * Builds the paths of simple Border shapes natively, matching the geometry produced by
 * the .NET shapes (Microsoft.Maui.Controls.Shapes) for Stretch.Fill. All values are in pixels.
 * The kinds match Microsoft.Maui.Graphics.NativeShapeKind.
 */
final class PlatformShapes {
    static final int NONE = 0;
    static final int RECTANGLE = 1;
    static final int ROUND_RECTANGLE = 2;
    static final int ELLIPSE = 3;

    private PlatformShapes() {
    }

    // Indices of the shape geometry computed by the get*Shape methods
    static final int LEFT = 0;
    static final int TOP = 1;
    static final int RIGHT = 2;
    static final int BOTTOM = 3;
    static final int RADIUS_X = 4;
    static final int RADIUS_Y = 5;
    static final int GEOMETRY_SIZE = 6;

    /**
     * Builds the path of a shape drawn inside a border stroke of the given thickness,
     * as done by MauiDrawable.UpdateClipPath.
     * @return false when the shape is degenerate and the .NET path must be used instead
     */
    static boolean buildPath(Path path, float[] geometry, int kind, int width, int height,
            float borderThickness, float cornerRadius, float shapeStrokeThickness) {
        float boundsWidth = width - borderThickness;
        float boundsHeight = height - borderThickness;
        float offset = (borderThickness + shapeStrokeThickness) / 2;

        return getShape(geometry, kind, offset, boundsWidth - shapeStrokeThickness, boundsHeight - shapeStrokeThickness,
            cornerRadius, boundsWidth, boundsHeight) && addShape(path, kind, geometry);
    }

    /**
     * Builds the path clipping the content of a border, as done by ContentViewGroup.GetClipPath.
     * @return false when the shape is degenerate and the .NET path must be used instead
     */
    static boolean buildContentClipPath(Path path, float[] geometry, int kind, int width, int height,
            float borderThickness, float cornerRadius, float shapeStrokeThickness) {
        return getContentClipShape(geometry, kind, width, height, borderThickness, cornerRadius, shapeStrokeThickness) &&
            addShape(path, kind, geometry);
    }

    /**
     * Computes the geometry of the path clipping the content of a border (see buildContentClipPath).
     * @return false when the shape is degenerate
     */
    static boolean getContentClipShape(float[] geometry, int kind, int width, int height,
            float borderThickness, float cornerRadius, float shapeStrokeThickness) {
        float boundsWidth = width - 2 * borderThickness;
        float boundsHeight = height - 2 * borderThickness;

        if (kind == ROUND_RECTANGLE) {
            // RoundRectangle uses its inner path: the corner radius shrinks by the border thickness
            float offset = borderThickness + shapeStrokeThickness / 2;
            return getShape(geometry, kind, offset, boundsWidth - shapeStrokeThickness, boundsHeight - shapeStrokeThickness,
                Math.max(0, cornerRadius - borderThickness), boundsWidth - borderThickness, boundsHeight - borderThickness);
        }

        float offset = 1.5f * borderThickness + shapeStrokeThickness / 2;
        float shapeWidth = boundsWidth - borderThickness - shapeStrokeThickness;
        float shapeHeight = boundsHeight - borderThickness - shapeStrokeThickness;
        return getShape(geometry, kind, offset, shapeWidth, shapeHeight, cornerRadius, shapeWidth, shapeHeight);
    }

    /**
     * Returns whether the rectangle lies inside the shape described by the geometry.
     */
    static boolean containsRect(float[] geometry, int kind, float left, float top, float right, float bottom) {
        float shapeLeft = geometry[LEFT];
        float shapeTop = geometry[TOP];
        float shapeRight = geometry[RIGHT];
        float shapeBottom = geometry[BOTTOM];
        if (left < shapeLeft || top < shapeTop || right > shapeRight || bottom > shapeBottom) {
            return false;
        }

        switch (kind) {
            case RECTANGLE:
                return true;
            case ELLIPSE:
                float centerX = (shapeLeft + shapeRight) / 2;
                float centerY = (shapeTop + shapeBottom) / 2;
                float radiusX = (shapeRight - shapeLeft) / 2;
                float radiusY = (shapeBottom - shapeTop) / 2;
                // The rectangle corner farthest from the center is the one that can fall outside the ellipse
                float dx = Math.max(centerX - left, right - centerX);
                float dy = Math.max(centerY - top, bottom - centerY);
                return isInsideEllipse(dx, dy, radiusX, radiusY);
            case ROUND_RECTANGLE:
                float cornerX = geometry[RADIUS_X];
                float cornerY = geometry[RADIUS_Y];
                if (cornerX <= 0 || cornerY <= 0) {
                    return true;
                }
                return isInsideCorner(shapeLeft + cornerX - left, shapeTop + cornerY - top, cornerX, cornerY) &&
                    isInsideCorner(right - (shapeRight - cornerX), shapeTop + cornerY - top, cornerX, cornerY) &&
                    isInsideCorner(shapeLeft + cornerX - left, bottom - (shapeBottom - cornerY), cornerX, cornerY) &&
                    isInsideCorner(right - (shapeRight - cornerX), bottom - (shapeBottom - cornerY), cornerX, cornerY);
            default:
                return false;
        }
    }

    // dx and dy are the distances of a point from the corner center towards the corner
    private static boolean isInsideCorner(float dx, float dy, float radiusX, float radiusY) {
        return dx <= 0 || dy <= 0 || isInsideEllipse(dx, dy, radiusX, radiusY);
    }

    private static boolean isInsideEllipse(float dx, float dy, float radiusX, float radiusY) {
        if (radiusX <= 0 || radiusY <= 0) {
            return false;
        }

        float x = dx / radiusX;
        float y = dy / radiusY;
        return x * x + y * y <= 1;
    }

    /**
     * Computes a shape at (offset, offset) with the given size. A round rectangle's radius is first
     * clamped to its unscaled path size and then scaled to the final size, like Stretch.Fill does.
     */
    private static boolean getShape(float[] geometry, int kind, float offset, float shapeWidth, float shapeHeight,
            float cornerRadius, float pathWidth, float pathHeight) {
        if (shapeWidth <= 0 || shapeHeight <= 0 || pathWidth <= 0 || pathHeight <= 0) {
            return false;
        }

        geometry[LEFT] = offset;
        geometry[TOP] = offset;
        geometry[RIGHT] = offset + shapeWidth;
        geometry[BOTTOM] = offset + shapeHeight;

        if (kind == ROUND_RECTANGLE) {
            float radius = Math.min(cornerRadius, Math.min(pathWidth / 2, pathHeight / 2));
            geometry[RADIUS_X] = radius * shapeWidth / pathWidth;
            geometry[RADIUS_Y] = radius * shapeHeight / pathHeight;
        } else {
            geometry[RADIUS_X] = 0;
            geometry[RADIUS_Y] = 0;
        }

        return kind == RECTANGLE || kind == ROUND_RECTANGLE || kind == ELLIPSE;
    }

    private static boolean addShape(Path path, int kind, float[] geometry) {
        path.reset();
        switch (kind) {
            case RECTANGLE:
                path.addRect(geometry[LEFT], geometry[TOP], geometry[RIGHT], geometry[BOTTOM], Path.Direction.CW);
                return true;
            case ELLIPSE:
                path.addOval(geometry[LEFT], geometry[TOP], geometry[RIGHT], geometry[BOTTOM], Path.Direction.CW);
                return true;
            case ROUND_RECTANGLE:
                path.addRoundRect(geometry[LEFT], geometry[TOP], geometry[RIGHT], geometry[BOTTOM],
                    geometry[RADIUS_X], geometry[RADIUS_Y], Path.Direction.CW);
                return true;
            default:
                return false;
        }
    }
}
