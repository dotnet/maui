using System;
using System.Collections.Generic;
using Android.Content;
using Android.Views;
using AndroidX.Fragment.App;
using Google.Android.Material.DatePicker;

namespace Microsoft.Maui.Handlers;

public class DatePickerHandler2 : ViewHandler<IDatePicker, MauiMaterialDatePicker>
{
    internal MaterialDatePicker? _dialog;
    internal bool _isUpdatingIsOpen;
    internal MaterialDatePickerPositiveButtonClickListener? _positiveButtonClickListener;
    internal MaterialDatePickerDismissListener? _dismissListener;
    public static PropertyMapper<IDatePicker, DatePickerHandler2> Mapper =
                    new(ViewMapper)
                    {
                        [nameof(IDatePicker.Background)] = MapBackground,
                        [nameof(IDatePicker.CharacterSpacing)] = MapCharacterSpacing,
                        [nameof(IDatePicker.Date)] = MapDate,
                        [nameof(IDatePicker.Font)] = MapFont,
                        [nameof(IDatePicker.Format)] = MapFormat,
                        [nameof(IDatePicker.MaximumDate)] = MapMaximumDate,
                        [nameof(IDatePicker.MinimumDate)] = MapMinimumDate,
                        [nameof(IDatePicker.TextColor)] = MapTextColor,
                        [nameof(IDatePicker.IsOpen)] = MapIsOpen,

                    };

    public static CommandMapper<IDatePicker, DatePickerHandler2> CommandMapper = new(ViewCommandMapper)
    {
        [nameof(IView.Focus)] = MapFocus,
        [nameof(IView.Unfocus)] = MapUnfocus,
    };

    public DatePickerHandler2() : base(Mapper, CommandMapper)
    {
    }

    protected override MauiMaterialDatePicker CreatePlatformView()
    {
        return new MauiMaterialDatePicker(Context);
    }

    protected override void ConnectHandler(MauiMaterialDatePicker platformView)
    {
        base.ConnectHandler(platformView);

        _positiveButtonClickListener = new MaterialDatePickerPositiveButtonClickListener(this);
        _dismissListener = new MaterialDatePickerDismissListener(this);

        platformView.ShowPicker = ShowPickerDialog;
        platformView.HidePicker = HidePickerDialog;
        platformView.ConnectClickListener();

        // Focus lives on the inner edit text (the outer TextInputLayout never receives focus), so
        // subscribe here to keep VirtualView.IsFocused and the Focused/Unfocused events in sync.
        platformView.InputEditText?.FocusChange += OnInputFocusChange;
    }

    protected override void DisconnectHandler(MauiMaterialDatePicker platformView)
    {
        if (_dialog is not null)
        {
            RemoveListeners();

            if (_dialog.IsAdded)
            {
                _dialog.DismissAllowingStateLoss();
            }

            _dialog = null;
        }

        _positiveButtonClickListener?.Dispose();
        _positiveButtonClickListener = null;
        _dismissListener?.Dispose();
        _dismissListener = null;

        platformView.ShowPicker = null;
        platformView.HidePicker = null;
        platformView.DisconnectClickListener();

        // Reset focusability enabled by RequestInputFocus/FocusInput; the platform view can be reused
        // across reconnects, so a leftover focusable read-only field could become an initial-focus candidate.
        // Clear focus while the listener is still attached so VirtualView.IsFocused is also reset.
        platformView.ClearInputFocus();
        platformView.InputEditText?.FocusChange -= OnInputFocusChange;

        base.DisconnectHandler(platformView);
    }

    void OnInputFocusChange(object? sender, View.FocusChangeEventArgs e)
    {
        if (VirtualView is null)
        {
            return;
        }

        VirtualView.IsFocused = e.HasFocus;
    }

    // The outer TextInputLayout never takes focus, so route IView.Focus/Unfocus to the inner edit text.
    public static void MapFocus(DatePickerHandler2 handler, IDatePicker picker, object? args)
    {
        if (args is FocusRequest request)
        {
            ViewHandler.RememberForFocusTracking(handler);
            handler.PlatformView?.FocusInput(request);
        }
    }

    public static void MapUnfocus(DatePickerHandler2 handler, IDatePicker picker, object? args)
    {
        ViewHandler.RememberForFocusTracking(handler);
        handler.PlatformView?.ClearInputFocus();
    }

    static void MapBackground(DatePickerHandler2 handler, IDatePicker datePicker)
    {
        handler.PlatformView?.UpdateBoxBackground(datePicker);
    }

    static void MapIsOpen(DatePickerHandler2 handler, IDatePicker picker)
    {
        if (handler.IsConnected() && handler is DatePickerHandler2 platformHandler && !platformHandler._isUpdatingIsOpen)
        {
            if (picker.IsOpen)
            {
                platformHandler.ShowPickerDialog();
            }
            else
            {
                platformHandler.HidePickerDialog();
            }
        }
    }

    static void MapTextColor(DatePickerHandler2 handler, IDatePicker picker)
    {
        handler.PlatformView?.InputEditText?.UpdateTextColor(picker);
    }

    // Material3 MaterialDatePicker uses immutable CalendarConstraints.
    // Min/Max dates cannot be updated after Build().
    // A new picker is created each time the dialog is shown, so
    // min/max validation is handled via CalendarConstraints during creation.
    // No additional runtime validation is required.
    static void MapMinimumDate(DatePickerHandler2 handler, IDatePicker picker)
    {
    }

    static void MapMaximumDate(DatePickerHandler2 handler, IDatePicker picker)
    {
    }

    static void MapFormat(DatePickerHandler2 handler, IDatePicker picker)
    {
        handler.PlatformView?.InputEditText?.UpdateFormat(picker);
    }

    static void MapFont(DatePickerHandler2 handler, IDatePicker picker)
    {
        var fontManager = handler.GetRequiredService<IFontManager>();

        handler.PlatformView?.InputEditText?.UpdateFont(picker, fontManager);
    }

    static void MapDate(DatePickerHandler2 handler, IDatePicker picker)
    {
        handler.PlatformView?.InputEditText?.UpdateDate(picker);
    }

    static void MapCharacterSpacing(DatePickerHandler2 handler, IDatePicker picker)
    {
        handler.PlatformView?.InputEditText?.UpdateCharacterSpacing(picker);
    }

    protected virtual MaterialDatePicker? CreateDatePickerDialog(int year, int month, int day)
    {
        long selection = GetUtcMilliseconds(year, month, day);

        var builder = MaterialDatePicker.Builder.DatePicker()
            .SetSelection(selection)
            .SetInputMode(MaterialDatePicker.InputModeCalendar);

        var constraints = BuildCalendarConstraints();
        if (constraints is not null)
        {
            builder.SetCalendarConstraints(constraints);
        }

        var dialog = builder.Build();

        if (_positiveButtonClickListener is not null && _dismissListener is not null)
        {
            dialog.AddOnPositiveButtonClickListener(_positiveButtonClickListener);
            dialog.AddOnDismissListener(_dismissListener);
        }

        return dialog;
    }

    CalendarConstraints? BuildCalendarConstraints()
    {
        var minDate = VirtualView?.MinimumDate;
        var maxDate = VirtualView?.MaximumDate;

        if (!minDate.HasValue && !maxDate.HasValue)
        {
            return null;
        }

        var constraintsBuilder = new CalendarConstraints.Builder();
        var validators = new List<CalendarConstraints.IDateValidator>(2);

        if (minDate.HasValue)
        {
            long minMillis = GetUtcMilliseconds(minDate.Value.Year, minDate.Value.Month, minDate.Value.Day);
            constraintsBuilder.SetStart(minMillis);
            validators.Add(DateValidatorPointForward.From(minMillis));
        }

        if (maxDate.HasValue)
        {
            long maxMillis = GetUtcMilliseconds(maxDate.Value.Year, maxDate.Value.Month, maxDate.Value.Day);
            constraintsBuilder.SetEnd(maxMillis);
            validators.Add(DateValidatorPointBackward.Before(maxMillis));
        }

        if (validators.Count > 0)
        {
            var validator = validators.Count == 1
                ? validators[0]
                : CompositeDateValidator.AllOf(validators);
            constraintsBuilder.SetValidator(validator);
        }

        return constraintsBuilder.Build();
    }

    static long GetUtcMilliseconds(int year, int month, int day)
    {
        var date = new DateTimeOffset(year, month, day, 0, 0, 0, TimeSpan.Zero);
        return date.ToUnixTimeMilliseconds();
    }

    void ShowPickerDialog()
    {
        if (VirtualView is null)
        {
            return;
        }

        ShowPickerDialog(VirtualView.Date);
    }

    void ShowPickerDialog(DateTime? date)
    {
        // Get FragmentActivity - MaterialDatePicker requires AndroidX FragmentManager
        if (Context?.GetActivity() is not FragmentActivity fragmentActivity ||
        fragmentActivity.IsDestroyed ||
        fragmentActivity.IsFinishing)
        {
            return;
        }

        var fragmentManager = fragmentActivity.SupportFragmentManager;
        if (fragmentManager is null || fragmentManager.IsStateSaved)
        {
            return;
        }

        // Prevent duplicate dialogs
        if (_dialog is not null && (_dialog.IsVisible || _dialog.IsAdded))
        {
            return;
        }

        var year = date?.Year ?? DateTime.Today.Year;
        var month = date?.Month ?? DateTime.Today.Month;
        var day = date?.Day ?? DateTime.Today.Day;

        _dialog = CreateDatePickerDialog(year, month, day);
        if (_dialog is null)
        {
            return;
        }

        // Focus the field before Show() so the outlined layout shows its highlighted (focused) state
        // and to avoid racing with the dialog window taking focus. This also covers opens triggered
        // programmatically via IsOpen.
        PlatformView?.RequestInputFocus();

        try
        {
            _dialog.Show(fragmentManager, "MaterialDatePicker");
        }
        catch (Java.Lang.IllegalStateException)
        {
            // A rejected fragment transaction (e.g. state saved in a race after the guard above) must not
            // strand the field focused with no dialog; restore the resting state and abort the open.
            _dialog = null;
            PlatformView?.ClearInputFocus();
            UpdateIsOpenState(false);
            return;
        }

        UpdateIsOpenState(true);
    }

    internal void HidePickerDialog()
    {
        if (_dialog is null)
        {
            PlatformView?.ClearInputFocus();
            UpdateIsOpenState(false);
            return;
        }

        RemoveListeners();

        if (_dialog.IsAdded)
        {
            _dialog.DismissAllowingStateLoss();
        }

        _dialog = null;
        PlatformView?.ClearInputFocus();
        UpdateIsOpenState(false);
    }

    void RemoveListeners()
    {
        if (_dialog is not null)
        {
            if (_dismissListener is not null)
            {
                _dialog.RemoveOnDismissListener(_dismissListener);
            }
            if (_positiveButtonClickListener is not null)
            {
                _dialog.RemoveOnPositiveButtonClickListener(_positiveButtonClickListener);
            }
        }
    }

    internal void UpdateIsOpenState(bool isOpen)
    {
        if (VirtualView is null || _isUpdatingIsOpen)
        {
            return;
        }

        _isUpdatingIsOpen = true;
        VirtualView.IsOpen = isOpen;
        _isUpdatingIsOpen = false;
    }
}

public class MaterialDatePickerPositiveButtonClickListener : Java.Lang.Object, IMaterialPickerOnPositiveButtonClickListener
{
    readonly WeakReference<DatePickerHandler2> _handler;

    public MaterialDatePickerPositiveButtonClickListener(DatePickerHandler2 handler)
    {
        _handler = new WeakReference<DatePickerHandler2>(handler);
    }

    public void OnPositiveButtonClick(Java.Lang.Object? selection)
    {
        if (!_handler.TryGetTarget(out var handler) || handler.VirtualView is null)
        {
            return;
        }

        // Get the selected date from the dialog
        if (selection is Java.Lang.Long selectionLong)
        {
            var dateTimeOffset = DateTimeOffset.FromUnixTimeMilliseconds(selectionLong.LongValue());
            handler.VirtualView.Date = dateTimeOffset.UtcDateTime.Date;
        }

        handler.VirtualView.IsFocused = false;

        // HidePickerDialog removes all listeners and dismisses properly
        handler.HidePickerDialog();
    }
}

public class MaterialDatePickerDismissListener : Java.Lang.Object, IDialogInterfaceOnDismissListener
{
    readonly WeakReference<DatePickerHandler2> _handler;

    public MaterialDatePickerDismissListener(DatePickerHandler2 handler)
    {
        _handler = new WeakReference<DatePickerHandler2>(handler);
    }

    public void OnDismiss(IDialogInterface? dialog)
    {
        if (!_handler.TryGetTarget(out var handler))
        {
            return;
        }

        // Dialog was dismissed (back button, outside tap, cancel button, etc.)
        // Clean up without trying to dismiss again
        handler._dialog = null;
        handler.PlatformView?.ClearInputFocus();
        handler.UpdateIsOpenState(false);
    }
}