package com.microsoft.maui;

import android.widget.ImageView;

import androidx.annotation.NonNull;

import com.bumptech.glide.Glide;
import com.microsoft.maui.glide.MauiCustomViewTarget;

import microsoft.maui.R;

public class PlatformGlide {
    /**
     * Clears the Glide request of the ImageView, if it has one.
     * MAUI calls this before it sets the image without Glide (a drawable resource, or no image), because Glide keeps
     * the last request in a view tag and a request that is still running would set its image when it finishes.
     */
    public static void clearImageView(@NonNull ImageView imageView) {
        // Loads posted from a Glide callback do not have a request tag yet.
        MauiCustomViewTarget.cancelDeferredLoads(imageView);

        Object request = imageView.getTag(com.bumptech.glide.R.id.glide_custom_view_target_tag);
        if (request == null) {
            return;
        }

        // Glide throws when a request is cleared from its own callbacks. The request that is running the callbacks
        // has already finished, and its target ignores any later result.
        Object invokingCallbacks = imageView.getTag(R.id.maui_custom_view_target_running_callbacks_tag);
        if (invokingCallbacks instanceof Boolean && (Boolean) invokingCallbacks) {
            return;
        }

        // Any request manager finds the one that owns the request; the application one is cheap to get and is never
        // destroyed with an activity.
        Glide.with(imageView.getContext().getApplicationContext()).clear(imageView);
        MauiCustomViewTarget.finishClearedLoad(imageView, request);
    }
}
