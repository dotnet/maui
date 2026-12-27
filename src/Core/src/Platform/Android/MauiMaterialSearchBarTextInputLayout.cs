using System;
using Android.Content;
using Android.Views;
using Google.Android.Material.TextField;

namespace Microsoft.Maui.Platform;

public class MauiMaterialSearchBarTextInputLayout : TextInputLayout
{
    bool? _defaultEndIconVisible;
    bool _lastAppliedEndIconVisible;

    public MauiMaterialSearchBarTextInputLayout(Context context) : base(context)
    {
        // Set the search icon as the start/leading icon
        SetStartIconDrawable(Resource.Drawable.abc_ic_search_api_material);

        // Custom mode lets the handler control clear-button visibility.
        EndIconMode = EndIconCustom;
        SetEndIconDrawable(Resource.Drawable.abc_ic_clear_material);

        // Set up click listener for clear button
        SetEndIconOnClickListener(new ClearButtonClickListener(this));
    }

    public void UpdateCloseButtonVisibility(bool hasText)
    {
        EndIconVisible = hasText;
    }

    internal void SetCloseButtonVisibilityOverride(bool? visible)
    {
        if (visible is bool show)
        {
            var nativeVisibility = EndIconVisible;
            if (!_defaultEndIconVisible.HasValue || nativeVisibility != _lastAppliedEndIconVisible)
                _defaultEndIconVisible = nativeVisibility;
            _lastAppliedEndIconVisible = show;
            if (nativeVisibility != show)
                UpdateCloseButtonVisibility(show);
        }
        else if (_defaultEndIconVisible is bool restore)
        {
            _defaultEndIconVisible = null;
            if (restore != _lastAppliedEndIconVisible && EndIconVisible == _lastAppliedEndIconVisible)
                UpdateCloseButtonVisibility(restore);
        }
    }

    internal void OnQueryTextChanged(bool hasText)
    {
        if (_defaultEndIconVisible.HasValue)
        {
            // A text edit supersedes any earlier native visibility customization.
            _defaultEndIconVisible = hasText;
            _lastAppliedEndIconVisible = EndIconVisible;
        }
        else
            UpdateCloseButtonVisibility(hasText);
    }

    protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec)
    {
        // Get the measure spec mode and size
        var widthMode = MeasureSpecExtensions.GetMode(widthMeasureSpec);
        var widthSize = MeasureSpec.GetSize(widthMeasureSpec);

        // If we have an AtMost constraint with a specific size, treat it as Exactly
        // to force the TextInputLayout to expand to the available width
        // This ensures the Material TextInputLayout fills the available space
        // instead of wrapping its content
        if (widthMode == MeasureSpecMode.AtMost && widthSize > 0)
        {
            widthMeasureSpec = MeasureSpec.MakeMeasureSpec(widthSize, MeasureSpecMode.Exactly);
        }

        base.OnMeasure(widthMeasureSpec, heightMeasureSpec);
    }
}

public class MauiMaterialSearchBarTextInputEditText : TextInputEditText
{
    public event EventHandler? SelectionChanged;
    public MauiMaterialSearchBarTextInputEditText(Context context) : base(context)
    {
    }

    protected override void OnSelectionChanged(int selStart, int selEnd)
    {
        base.OnSelectionChanged(selStart, selEnd);

        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec)
    {
        // Get the measure spec mode and size
        var heightMode = MeasureSpecExtensions.GetMode(heightMeasureSpec);
        var heightSize = MeasureSpec.GetSize(heightMeasureSpec);

        if (heightMode == MeasureSpecMode.AtMost && heightSize > 0)
        {
            heightMeasureSpec = MeasureSpec.MakeMeasureSpec(heightSize, MeasureSpecMode.Exactly);
        }

        base.OnMeasure(widthMeasureSpec, heightMeasureSpec);
    }
}

class ClearButtonClickListener : Java.Lang.Object, View.IOnClickListener
{
    readonly MauiMaterialSearchBarTextInputLayout _layout;

    public ClearButtonClickListener(MauiMaterialSearchBarTextInputLayout layout)
    {
        _layout = layout;
    }

    void View.IOnClickListener.OnClick(View? v)
    {
        // Clear the text in the EditText
        var editText = _layout.GetFirstChildOfType<TextInputEditText>();
        editText?.Text = string.Empty;
    }
}
