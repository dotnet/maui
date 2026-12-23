package com.microsoft.maui;

import android.text.Editable;
import android.text.TextUtils;
import android.text.TextWatcher;
import android.widget.EditText;

import androidx.annotation.NonNull;
import androidx.annotation.Nullable;

/**
 * A TextWatcher that forwards only onTextChanged to .NET, as a String.
 *
 * Avoids crossing into .NET for beforeTextChanged/afterTextChanged, and avoids marshaling
 * the CharSequence when the text equals the value .NET is setting through setTextIfChanged.
 */
public abstract class PlatformTextWatcher implements TextWatcher {
    @Nullable
    private String programmaticText;

    public PlatformTextWatcher() {
    }

    @Override
    public final void beforeTextChanged(CharSequence s, int start, int count, int after) {
    }

    @Override
    public final void onTextChanged(CharSequence s, int start, int before, int count) {
        String expected = programmaticText;
        if (expected != null && TextUtils.equals(s, expected)) {
            // .NET already has this string, so let it reuse its own instance
            onProgrammaticTextChanged();
        } else {
            onPlatformTextChanged(s == null ? null : s.toString());
        }
    }

    @Override
    public final void afterTextChanged(Editable s) {
    }

    /**
     * Called when the text changed to a value other than the one being set through setTextIfChanged.
     * @param text
     */
    protected abstract void onPlatformTextChanged(@Nullable String text);

    /**
     * Called when the text changed to exactly the value being set through setTextIfChanged.
     */
    protected abstract void onProgrammaticTextChanged();

    /**
     * Sets the text unless the EditText already contains the same characters.
     * While the text is being set, watcher reports changes to exactly that text via onProgrammaticTextChanged.
     * @param editText
     * @param text
     * @param watcher
     * @return true if the text was set
     */
    public static boolean setTextIfChanged(@NonNull EditText editText, @Nullable String text, @NonNull PlatformTextWatcher watcher) {
        if (PlatformInterop.textMatches(editText, text))
            return false;

        String previous = watcher.programmaticText;
        watcher.programmaticText = text == null ? "" : text;
        try {
            editText.setText(text);
        } finally {
            watcher.programmaticText = previous;
        }
        return true;
    }
}
