package com.microsoft.maui.glide;

import android.content.Context;
import android.graphics.Color;
import android.graphics.drawable.BitmapDrawable;
import android.graphics.drawable.ColorDrawable;
import android.graphics.drawable.Drawable;
import android.os.Handler;
import android.os.Looper;

import androidx.annotation.NonNull;
import androidx.annotation.Nullable;
import androidx.appcompat.graphics.drawable.DrawableWrapperCompat;

import com.bumptech.glide.Glide;
import com.bumptech.glide.RequestBuilder;
import com.bumptech.glide.request.target.CustomTarget;
import com.bumptech.glide.request.transition.Transition;

import com.microsoft.maui.ImageLoaderCallback;
import com.microsoft.maui.PlatformInterop;
import com.microsoft.maui.PlatformLogger;
import com.microsoft.maui.glide.MauiTarget;

public class MauiCustomTarget extends CustomTarget<Drawable> implements MauiTarget {
    private static final PlatformLogger logger = new PlatformLogger("MauiCustomTarget");
    private static final Handler MAIN_HANDLER = new Handler(Looper.getMainLooper());

    private final Context context;
    private final ImageLoaderCallback callback;
    private final String resourceLogIdentifier;
    private boolean completed;
    private ClearableDrawable clearableDrawable;

    public MauiCustomTarget(Context context, ImageLoaderCallback callback, Object model) {
        this(context, callback, model, SIZE_ORIGINAL, SIZE_ORIGINAL);
    }

    /**
     * Creates a target that decodes the image for the given size (like a view of that size would), or at its original size.
     */
    public MauiCustomTarget(Context context, ImageLoaderCallback callback, Object model, int width, int height) {
        super(width, height);

        this.completed = false;
        this.context = context;
        this.callback = callback;

        if (logger.isVerboseLoggable && model != null) {
            this.resourceLogIdentifier = model.toString();
        } else {
            this.resourceLogIdentifier = null;
        }
    }

    public void load(RequestBuilder<Drawable> builder) {
        builder.into(this);
    }

    @Override
    public void onLoadFailed(@Nullable Drawable errorDrawable) {
        if (completed)
            return;

        this.completed = true;

        if (logger.isVerboseLoggable) logger.v("onLoadFailed: " + resourceLogIdentifier);

        callback.onComplete(false, errorDrawable, null);
    }

    @Override
    public void onResourceReady(@NonNull Drawable resource, @Nullable Transition<? super Drawable> transition) {
        if (completed)
            return;
        this.completed = true;

        if (logger.isVerboseLoggable) logger.v("onResourceReady: " + resourceLogIdentifier);

        // Once Glide clears the request, it may recycle the bitmap while the consumer still draws it.
        // Hand out a wrapper that is emptied on clear, as MauiCustomViewTarget does for an ImageView.
        Drawable result = resource;
        if (resource instanceof BitmapDrawable) {
            clearableDrawable = new ClearableDrawable(resource);
            result = clearableDrawable;
        }

        callback.onComplete(true, result, this::clear);
    }

    @Override
    public void onLoadCleared(@Nullable Drawable placeholder) {
        if (logger.isVerboseLoggable) logger.v("onLoadCleared: " + resourceLogIdentifier);

        ClearableDrawable drawable = clearableDrawable;
        clearableDrawable = null;
        if (drawable != null) {
            drawable.release();
        }
    }

    private void clear() {
        // TODO: it looks like no one is really disposing the result on C# side
        // we must fix it there to release the Glide cache entry properly

        // Always enqueued, never run inline: clear() is handed to the C# side from inside
        // onResourceReady, and Glide rejects a clear() issued from one of its own target callbacks
        // (SingleRequest.assertNotCallingCallbacks). A consumer disposing the result in its await
        // continuation is still on that callback stack, so running here would throw.
        MAIN_HANDLER.post(() -> {
            // Deferring took this body out of the disposer's stack, so nothing catches it any more
            // and a throw here would reach the looper as an unhandled exception. Releasing a cache
            // entry must not be able to take the process down: fail as quietly as the inline path
            // did, where the C# disposer logged and swallowed it.
            try {
                if (PlatformInterop.isContextDestroyed(context)) {
                    if (logger.isVerboseLoggable) {
                        logger.v("clear() skipped - context destroyed: " + resourceLogIdentifier);
                    }
                    return;
                }
                Glide
                    .with(context)
                    .clear(this);
            } catch (Throwable t) {
                if (logger.isVerboseLoggable) {
                    logger.v("clear() failed: " + resourceLogIdentifier);
                }
            }
        });
    }

    private static final class ClearableDrawable extends DrawableWrapperCompat {
        ClearableDrawable(@NonNull Drawable drawable) {
            super(drawable);
        }

        void release() {
            setDrawable(new ColorDrawable(Color.TRANSPARENT));
        }
    }
}