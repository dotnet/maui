using System;
using Android.Content.Res;
using Android.Text;
using Android.Views;
using Android.Views.InputMethods;
using Android.Widget;
using Google.Android.Material.TextField;
using AView = Android.Views.View;

namespace Microsoft.Maui.Handlers;

public class SearchBarHandler2 : ViewHandler<ISearchBar, MauiMaterialSearchBarTextInputLayout>
{
    public static PropertyMapper<ISearchBar, SearchBarHandler2> Mapper =
    new PropertyMapper<ISearchBar, SearchBarHandler2>(ViewMapper)
    {
        [nameof(ISearchBar.Background)] = MapBackground,
        [nameof(ISearchBar.CharacterSpacing)] = MapCharacterSpacing,
        [nameof(ISearchBar.Font)] = MapFont,
        [nameof(ITextAlignment.HorizontalTextAlignment)] = MapHorizontalTextAlignment,
        [nameof(ITextAlignment.VerticalTextAlignment)] = MapVerticalTextAlignment,
        [nameof(ISearchBar.IsReadOnly)] = MapIsReadOnly,
        [nameof(ISearchBar.IsTextPredictionEnabled)] = MapIsTextPredictionEnabled,
        [nameof(ISearchBar.IsSpellCheckEnabled)] = MapIsSpellCheckEnabled,
        [nameof(ISearchBar.MaxLength)] = MapMaxLength,
        [nameof(ISearchBar.Placeholder)] = MapPlaceholder,
        [nameof(ISearchBar.PlaceholderColor)] = MapPlaceholderColor,
        [nameof(ISearchBar.Text)] = MapText,
        [nameof(ISearchBar.TextColor)] = MapTextColor,
        [nameof(ISearchBar.CancelButtonColor)] = MapCancelButtonColor,
        [nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility)] = MapClearButtonVisibility,
        [nameof(ISearchBar.SearchIconColor)] = MapSearchIconColor,
        [nameof(ISearchBar.Keyboard)] = MapKeyboard,
        [nameof(ISearchBar.ReturnType)] = MapReturnType,
        [nameof(ISearchBar.FlowDirection)] = MapFlowDirection,
        [nameof(ISearchBar.IsEnabled)] = MapIsEnabled,
        [nameof(ISearchBar.CursorPosition)] = MapCursorPosition,
        [nameof(ISearchBar.SelectionLength)] = MapSelectionLength,
    }.WithFrameworkMappingsSealed();

    public static CommandMapper<ISearchBar, SearchBarHandler2> CommandMapper =
            new(ViewCommandMapper)
            {
                [nameof(ISearchBar.Focus)] = MapFocus
            };

    public EditText? QueryEditor => PlatformView?.EditText;

    internal int AttachmentVersion { get; private set; }
    internal int TextChangeVersion { get; private set; }
    bool _settingQueryText;

    private protected override bool StopMappingOnAttachmentChange => CancelBulkMappingOnAttachmentChange;

    /// <summary>
    /// Gets whether to stop a bulk mapper pass when this handler detaches from its virtual view. The default is <see langword="true"/>.
    /// </summary>
    /// <remarks>
    /// Previously, if a mapping callback replaced the virtual view or disconnected the handler,
    /// the remaining callbacks still ran for the outgoing view. By default, the outgoing pass
    /// now stops and a replacement starts its own pass, regardless of the clear button visibility setting.
    /// If your app relies on the outgoing callbacks, register a custom <see cref="SearchBarHandler2"/>
    /// subclass that overrides this property to return <see langword="false"/>. Do this only if the
    /// remaining callbacks can run without assuming the outgoing view is still attached or using
    /// the handler's native view on its behalf.
    /// </remarks>
    protected virtual bool CancelBulkMappingOnAttachmentChange => true;

    /// <inheritdoc/>
    public override void SetVirtualView(IView view)
    {
        var handler = (IElementHandler)this;
        var retainedPlatformView = handler.PlatformView as MauiMaterialSearchBarTextInputLayout;
        var replacing = !ReferenceEquals(handler.VirtualView, view);
        if (replacing)
            AttachmentVersion++;

        base.SetVirtualView(view);

        if (replacing && ReferenceEquals(handler.VirtualView, view) &&
            handler.PlatformView is MauiMaterialSearchBarTextInputLayout platformView &&
            (retainedPlatformView is null || ReferenceEquals(retainedPlatformView, platformView)) &&
            platformView.EditText is EditText editor)
        {
            var isFocused = editor.HasFocus;
            handler.SynchronizeRetainedFocus(view, platformView, isFocused);
        }
    }

    public SearchBarHandler2() : base(Mapper, CommandMapper)
    {
    }

    protected override MauiMaterialSearchBarTextInputLayout CreatePlatformView()
    {
        var layout = new MauiMaterialSearchBarTextInputLayout(Context);
        layout.BoxBackgroundMode = TextInputLayout.BoxBackgroundFilled;
        layout.AddView(new MauiMaterialSearchBarTextInputEditText(layout.Context!));
        layout.UpdateCloseButtonVisibility(false);
        return layout;
    }

    protected override void ConnectHandler(MauiMaterialSearchBarTextInputLayout platformView)
    {
        base.ConnectHandler(platformView);
        if (platformView.EditText is not null)
        {
            platformView.EditText.TextChanged += OnTextChanged;
            platformView.EditText.EditorAction += OnEditorAction;
            platformView.EditText.FocusChange += OnFocusChange;
            if (platformView.EditText is MauiMaterialSearchBarTextInputEditText editText)
            {
                editText.SelectionChanged += OnSelectionChanged;
            }
        }
    }

    protected override void DisconnectHandler(MauiMaterialSearchBarTextInputLayout platformView)
    {
        AttachmentVersion++;

        if (platformView.EditText is not null)
        {
            platformView.EditText.TextChanged -= OnTextChanged;
            platformView.EditText.EditorAction -= OnEditorAction;
            platformView.EditText.FocusChange -= OnFocusChange;

            if (platformView.EditText is MauiMaterialSearchBarTextInputEditText editText)
            {
                editText.SelectionChanged -= OnSelectionChanged;
            }
        }

        platformView.SetCloseButtonVisibilityOverride(null);
        platformView.SetEndIconOnClickListener(null);

        base.DisconnectHandler(platformView);
    }

    public static void MapBackground(SearchBarHandler2 handler, ISearchBar searchBar)
    {
        handler.PlatformView?.UpdateBackground(searchBar);
    }

    public static void MapCharacterSpacing(SearchBarHandler2 handler, ISearchBar searchBar)
    {
        handler.PlatformView?.EditText?.UpdateCharacterSpacing(searchBar);
    }

    public static void MapFont(SearchBarHandler2 handler, ISearchBar searchBar)
    {
        var fontManager = handler.GetRequiredService<IFontManager>();
        handler.PlatformView?.EditText?.UpdateFont(searchBar, fontManager);
    }

    public static void MapHorizontalTextAlignment(SearchBarHandler2 handler, ISearchBar searchBar)
    {
        handler.PlatformView?.EditText?.UpdateHorizontalTextAlignment(searchBar);
    }

    public static void MapVerticalTextAlignment(SearchBarHandler2 handler, ISearchBar searchBar)
    {
        handler.PlatformView?.EditText?.UpdateVerticalTextAlignment(searchBar);
    }

    public static void MapIsReadOnly(SearchBarHandler2 handler, ISearchBar searchBar)
    {
        IElementHandler elementHandler = handler;
        var platformView = elementHandler.PlatformView as MauiMaterialSearchBarTextInputLayout;
        handler.UpdateValue(nameof(ISearchBar.Text));

        if (platformView is not null && ReferenceEquals(elementHandler.PlatformView, platformView) &&
            ReferenceEquals(elementHandler.VirtualView, searchBar))
            platformView.EditText?.UpdateIsReadOnly(searchBar);
    }

    public static void MapIsTextPredictionEnabled(SearchBarHandler2 handler, ISearchBar searchBar)
    {
        handler.PlatformView?.EditText?.UpdateIsTextPredictionEnabled(searchBar);
    }

    public static void MapIsSpellCheckEnabled(SearchBarHandler2 handler, ISearchBar searchBar)
    {
        handler.PlatformView?.EditText?.UpdateIsSpellCheckEnabled(searchBar);
    }

    public static void MapMaxLength(SearchBarHandler2 handler, ISearchBar searchBar)
    {
        handler.PlatformView?.EditText?.UpdateMaxLength(searchBar.MaxLength);
    }

    public static void MapPlaceholder(SearchBarHandler2 handler, ISearchBar searchBar)
    {
        handler.PlatformView?.EditText?.UpdatePlaceholder(searchBar);
    }

    public static void MapPlaceholderColor(SearchBarHandler2 handler, ISearchBar searchBar)
    {
        handler.PlatformView?.EditText?.UpdatePlaceholderColor(searchBar);
    }

    public static void MapText(SearchBarHandler2 handler, ISearchBar searchBar)
    {
        var elementHandler = (IElementHandler)handler;
        if (!ReferenceEquals(elementHandler.VirtualView, searchBar) ||
            elementHandler.PlatformView is not MauiMaterialSearchBarTextInputLayout { EditText: { } editor } platformView)
            return;

        int attachmentVersion = handler.AttachmentVersion;
        string text = searchBar.Text ?? string.Empty;
        if ((editor.Text ?? string.Empty) != text)
            handler.SetQueryText(editor, text);

        if (handler.AttachmentVersion == attachmentVersion && ReferenceEquals(platformView.EditText, editor))
            handler.UpdateValue(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility));
    }

    internal void SetQueryText(EditText editor, string text)
    {
        bool settingQueryText = _settingQueryText;
        _settingQueryText = true;
        try
        {
            editor.Text = text;
        }
        finally
        {
            _settingQueryText = settingQueryText;
        }
    }

    public static void MapTextColor(SearchBarHandler2 handler, ISearchBar searchBar)
    {
        handler.PlatformView?.EditText?.UpdateTextColor(searchBar.TextColor);
    }

    public static void MapCancelButtonColor(SearchBarHandler2 handler, ISearchBar searchBar)
    {
        handler.PlatformView?.UpdateCancelButtonColor(searchBar);
    }

    /// <summary>Maps the search bar's cancel and clear button visibility.</summary>
    /// <param name="handler">The search bar handler.</param>
    /// <param name="searchBar">The search bar.</param>
    public static void MapClearButtonVisibility(SearchBarHandler2 handler, ISearchBar searchBar)
    {
        var elementHandler = (IElementHandler)handler;
        if (ReferenceEquals(elementHandler.VirtualView, searchBar) &&
            elementHandler.PlatformView is MauiMaterialSearchBarTextInputLayout platformView)
        {
            var visibility = searchBar.GetClearButtonVisibilityOverride();
            platformView.SetCloseButtonVisibilityOverride(visibility is null ? null :
                visibility == ClearButtonVisibility.WhileEditing && searchBar.IsFocused &&
                platformView.EditText?.Length() > 0);
        }
    }

    public static void MapSearchIconColor(SearchBarHandler2 handler, ISearchBar searchBar)
    {
        handler.PlatformView?.UpdateSearchIconColor(searchBar);
    }

    public static void MapKeyboard(SearchBarHandler2 handler, ISearchBar searchBar)
    {
        IElementHandler elementHandler = handler;
        var platformView = elementHandler.PlatformView as MauiMaterialSearchBarTextInputLayout;
        handler.UpdateValue(nameof(ISearchBar.Text));

        if (platformView is not null && ReferenceEquals(elementHandler.PlatformView, platformView) &&
            ReferenceEquals(elementHandler.VirtualView, searchBar))
            platformView.EditText?.SetInputType(searchBar);
    }

    public static void MapReturnType(SearchBarHandler2 handler, ISearchBar searchBar)
    {
        handler.PlatformView?.EditText?.UpdateReturnType(searchBar);
    }

    public static void MapFlowDirection(SearchBarHandler2 handler, ISearchBar searchBar)
    {
        if (searchBar.FlowDirection == FlowDirection.MatchParent && searchBar.Parent is not null && searchBar.Parent is IView parentView)
        {
            // When FlowDirection is MatchParent, respect the parent's FlowDirection
            if (handler.PlatformView is AView platformView)
            {
                Microsoft.Maui.Platform.ViewExtensions.UpdateFlowDirection(platformView, parentView);
            }

            if (handler.PlatformView?.EditText is TextView textView)
            {
                Microsoft.Maui.Platform.TextViewExtensions.UpdateFlowDirection(textView, parentView);
            }
        }
        else
        {
            // Otherwise, use the SearchBar's own FlowDirection
            handler.PlatformView?.UpdateFlowDirection(searchBar);
            handler.PlatformView?.EditText?.UpdateFlowDirection(searchBar);
        }
    }

    public static void MapIsEnabled(SearchBarHandler2 handler, ISearchBar searchBar)
    {
        handler.PlatformView?.UpdateIsEnabled(searchBar);
    }

    public static void MapFocus(SearchBarHandler2 handler, ISearchBar searchBar, object? args)
    {
        if (args is FocusRequest request)
        {
            ViewHandler.RememberForFocusTracking(handler);
            handler.PlatformView?.EditText?.Focus(request);
        }
    }

    public static void MapCursorPosition(SearchBarHandler2 handler, ISearchBar searchBar)
    {
        handler.PlatformView?.EditText?.UpdateCursorPosition(searchBar);
    }

    public static void MapSelectionLength(SearchBarHandler2 handler, ISearchBar searchBar)
    {
        handler.PlatformView?.EditText?.UpdateSelectionLength(searchBar);
    }

    void OnTextChanged(object? sender, TextChangedEventArgs e)
    {
        var handler = (IViewHandler)this;
        if (handler.VirtualView is not ISearchBar searchBar ||
            handler.PlatformView is not MauiMaterialSearchBarTextInputLayout platformView ||
            sender is not EditText editText || !ReferenceEquals(platformView.EditText, editText))
        {
            return;
        }

        TextChangeVersion++;
        var newText = editText.Text ?? string.Empty;
        platformView.OnQueryTextChanged(newText.Length != 0);
        searchBar.UpdateText(newText);
        // A visibility mapper can reenter text or attachment changes. Wait for a managed native write
        // to finish before invoking it so Android can finish updating the current editable and its spans.
        if (!_settingQueryText && ReferenceEquals(handler.VirtualView, searchBar) && ReferenceEquals(handler.PlatformView, platformView))
            UpdateValue(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility));
    }

    void OnEditorAction(object? sender, TextView.EditorActionEventArgs e)
    {
        var returnType = VirtualView?.ReturnType;

        // Inside android implementations that map events to listeners, the default return value for "Handled" is always true.
        // Setting handled to false here maintains default behavior.
        bool handled = false;

        if (returnType is not null && PlatformView?.EditText is not null)
        {
            var actionId = e.ActionId;
            var evt = e.Event;
            // Mask out ImeFlags (e.g., NoFullscreen) so we compare only the action bits.
            // Without the mask, ImeOptions may contain 0x02000000 (NoFullscreen) OR'd with
            // the action value, causing action comparisons (e.g., ImeAction.Done) to fail.
            ImeAction currentInputImeFlag = (ImeAction)((int)PlatformView.EditText.ImeOptions & (int)ImeAction.ImeMaskAction);

            // On API 34 the issue where actionId is ImeAction.ImeNull when using a hardware keyboard was fixed.
            // Normalize it here so the rest of the logic is consistent across API levels.
            if (actionId == ImeAction.ImeNull && evt?.KeyCode == Keycode.Enter)
            {
                actionId = currentInputImeFlag;
            }

            // Hardware keyboard path: consume Down event, fire on Up event.
            if (evt?.KeyCode == Keycode.Enter && evt?.Action == KeyEventActions.Down)
            {
                handled = true;
            }
            else if (evt?.KeyCode == Keycode.Enter && evt?.Action == KeyEventActions.Up)
            {
                VirtualView?.SearchButtonPressed();
            }
            // Input pane path: fire when the action matches either the default Search action
            // or the ImeAction configured via ReturnType (Go, Send, Done, etc.).
            else if (evt?.KeyCode is null && (actionId == ImeAction.Search || actionId == currentInputImeFlag))
            {
                VirtualView?.SearchButtonPressed();
                // For Search, Go, Send the EditorAction is also invoked for KeyEventActions,
                // which would cause SearchButtonPressed to fire twice — so consume the event.
                if (actionId == ImeAction.Search ||
                    actionId == ImeAction.Go ||
                    actionId == ImeAction.Send)
                {
                    handled = true;
                }
            }
        }

        e.Handled = handled;
    }

    void OnSelectionChanged(object? sender, EventArgs e)
    {
        if (PlatformView.EditText is null || VirtualView is null)
        {
            return;
        }

        var cursorPosition = PlatformView.EditText.GetCursorPosition();
        var selectionLength = PlatformView.EditText.GetSelectedTextLength();

        if (VirtualView.CursorPosition != cursorPosition)
        {
            VirtualView.CursorPosition = cursorPosition;
        }

        if (VirtualView.SelectionLength != selectionLength)
        {
            VirtualView.SelectionLength = selectionLength;
        }
    }

    void OnFocusChange(object? sender, View.FocusChangeEventArgs e)
    {
        var handler = (IViewHandler)this;
        if (handler.VirtualView is not ISearchBar searchBar ||
            handler.PlatformView is not MauiMaterialSearchBarTextInputLayout platformView ||
            sender is not EditText editor || !ReferenceEquals(editor, platformView.EditText))
            return;

        searchBar.IsFocused = e.HasFocus;

        // Focused can replace the virtual view while retaining the native editor.
        if (handler.VirtualView is not ISearchBar currentSearchBar ||
            !ReferenceEquals(handler.PlatformView, platformView) ||
            !ReferenceEquals(platformView.EditText, editor) || editor.HasFocus != e.HasFocus)
            return;

        platformView.HideSoftInputIfReadOnly(currentSearchBar, e.HasFocus);
        UpdateValue(nameof(ISearchBarClearButtonVisibility.ClearButtonVisibility));
    }
}
