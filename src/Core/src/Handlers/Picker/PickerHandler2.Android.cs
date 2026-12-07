using System;
using Android.Content.Res;
using Android.Text;
using Android.Text.Style;
using Google.Android.Material.Dialog;
using AppCompatAlertDialog = AndroidX.AppCompat.App.AlertDialog;
using AResource = Android.Resource;

namespace Microsoft.Maui.Handlers;

public partial class PickerHandler2 : ViewHandler<IPicker, MauiMaterialPickerTextInputLayout>
{
	AppCompatAlertDialog? _dialog;
	ColorStateList? _defaultHintTextColors;
	PickerMenuPopup? _menuPopup;
	PickerClearButtonManager? _clearButtonManager;

	static readonly PropertyMapper<IPicker, PickerHandler2> DefaultMapper =
		new(ViewMapper)
		{
			[nameof(IPicker.Background)] = MapBackground,
			[nameof(IPicker.CharacterSpacing)] = MapCharacterSpacing,
			[nameof(IPicker.Font)] = MapFont,
			[nameof(ITextAlignment.HorizontalTextAlignment)] = MapHorizontalTextAlignment,
			[nameof(IPicker.Items)] = MapItems,
			[nameof(IPicker.SelectedIndex)] = MapSelectedIndex,
			[nameof(IPicker.TextColor)] = MapTextColor,
			[nameof(IPicker.Title)] = MapTitle,
			[nameof(IPicker.TitleColor)] = MapTitleColor,
			[nameof(IView.FlowDirection)] = MapFlowDirection,
			[nameof(ITextAlignment.VerticalTextAlignment)] = MapVerticalTextAlignment,
			[nameof(IPicker.PresentationMode)] = MapPresentationMode,
			[nameof(IPicker.IsOpen)] = MapIsOpen,
			[nameof(IView.IsEnabled)] = MapIsEnabled,
			[nameof(IPickerClearButton.IsClearButtonVisible)] = MapIsClearButtonVisible,
		};

	public static PropertyMapper<IPicker, PickerHandler2> Mapper = DefaultMapper;

	public static CommandMapper<IPicker, PickerHandler2> CommandMapper = new(ViewCommandMapper)
	{
		[nameof(IPicker.Focus)] = MapFocus,
		[nameof(IPicker.Unfocus)] = MapUnfocus,
	};

	public PickerHandler2() : base(Mapper, CommandMapper)
	{
	}

	protected override MauiMaterialPickerTextInputLayout CreatePlatformView()
	{
		var platformView = new MauiMaterialPickerTextInputLayout(Context);
		_defaultHintTextColors = platformView.DefaultHintTextColor;
		return platformView;
	}

	protected override void ConnectHandler(MauiMaterialPickerTextInputLayout platformView)
	{
		platformView.Picker.Click += OnClick;

		base.ConnectHandler(platformView);
	}

	protected override void DisconnectHandler(MauiMaterialPickerTextInputLayout platformView)
	{
		platformView.Picker.Click -= OnClick;
		platformView.Picker.ClearButtonManager = null;
		_clearButtonManager?.Dispose();
		_clearButtonManager = null;
		_menuPopup?.Dispose();
		_menuPopup = null;

		if (_dialog is not null)
		{
			_dialog.ShowEvent -= OnDialogShown;
			_dialog.DismissEvent -= OnDialogDismiss;
			_dialog.Dismiss();
			_dialog = null;
		}

		_defaultHintTextColors = null;

		base.DisconnectHandler(platformView);
	}

	public static void MapBackground(PickerHandler2 handler, IPicker picker)
	{
		handler.PlatformView?.UpdateBackground(picker);
	}

	public static void MapItems(PickerHandler2 handler, IPicker picker) => Reload(handler);

	public static void MapPresentationMode(PickerHandler2 handler, IPicker picker) =>
		handler.DismissPickerDialog();

	internal static void MapIsEnabled(PickerHandler2 handler, IPicker picker)
	{
		DefaultMapper.UpdateChainedProperty(nameof(IView.IsEnabled), handler, picker);
		handler.UpdateValue(nameof(IPickerClearButton.IsClearButtonVisible));
		if (picker.PresentationMode == PickerPresentationMode.Menu && !picker.IsEnabled)
			handler._menuPopup?.Dismiss();
	}

	public static void MapTitle(PickerHandler2 handler, IPicker picker)
	{
		handler.PlatformView?.UpdateTitle(picker);
	}

	public static void MapTitleColor(PickerHandler2 handler, IPicker picker)
	{
		if (picker.TitleColor is not null)
		{
			handler.PlatformView.DefaultHintTextColor = ColorStateList.ValueOf(picker.TitleColor.ToPlatform());
		}
		else
		{
			handler.PlatformView.DefaultHintTextColor = handler._defaultHintTextColors;
		}
	}

	public static void MapSelectedIndex(PickerHandler2 handler, IPicker picker)
	{
		handler.PlatformView?.UpdateSelectedIndex(picker);
		handler._menuPopup?.UpdateSelection(picker);
		handler.UpdateValue(nameof(IPickerClearButton.IsClearButtonVisible));
	}

	/// <summary>Updates the optional clear-selection affordance.</summary>
	/// <param name="handler">The picker handler.</param>
	/// <param name="picker">The picker.</param>
	public static void MapIsClearButtonVisible(PickerHandler2 handler, IPicker picker)
	{
		if (handler.PlatformView?.Picker is not { } platformPicker)
			return;

		if (handler._clearButtonManager is null && picker is IPickerClearButton { IsClearButtonVisible: true })
		{
			handler._clearButtonManager = new PickerClearButtonManager(platformPicker, handler.ClearSelection);
			platformPicker.ClearButtonManager = handler._clearButtonManager;
			if (handler._dialog is { IsShowing: true } dialog)
				handler._clearButtonManager.SetDialog(dialog);
		}

		handler._clearButtonManager?.Update(picker);
		if (handler._clearButtonManager is { } manager && picker is not IPickerClearButton { IsClearButtonVisible: true })
		{
			platformPicker.ClearButtonManager = null;
			handler._clearButtonManager = null;
			manager.Dispose();
		}
	}

	void ClearSelection() => VirtualView?.ClearSelection();

	public static void MapCharacterSpacing(PickerHandler2 handler, IPicker picker)
	{
		handler.PlatformView?.Picker.UpdateCharacterSpacing(picker);
	}

	public static void MapFont(PickerHandler2 handler, IPicker picker)
	{
		var fontManager = handler.GetRequiredService<IFontManager>();

		if (handler.PlatformView is { } platformView)
		{
			platformView.Picker.UpdateFont(picker, fontManager);
			platformView.Typeface = fontManager.GetTypeface(picker.Font);
		}
		handler.UpdateValue(nameof(IPickerClearButton.IsClearButtonVisible));
	}

	public static void MapHorizontalTextAlignment(PickerHandler2 handler, IPicker picker)
	{
		handler.PlatformView?.Picker.UpdateHorizontalAlignment(picker.HorizontalTextAlignment);
	}

	public static void MapTextColor(PickerHandler2 handler, IPicker picker)
	{
		handler.PlatformView?.Picker.UpdateTextColor(picker.TextColor);
		handler.UpdateValue(nameof(IPickerClearButton.IsClearButtonVisible));
	}

	public static void MapVerticalTextAlignment(PickerHandler2 handler, IPicker picker)
	{
		handler.PlatformView?.Picker.UpdateVerticalAlignment(picker.VerticalTextAlignment);
	}

	public static void MapFlowDirection(PickerHandler2 handler, IPicker picker)
	{
		handler.PlatformView?.Picker.UpdateFlowDirection(picker);
	}

	public static void MapIsOpen(PickerHandler2 handler, IPicker picker)
	{
		if (handler.IsConnected())
		{
			bool isOpen = picker.IsOpen;
			if (handler._menuPopup?.ShouldMapIsOpen(isOpen) == false)
				return;

			if (isOpen)
			{
				handler.ShowDialog();
			}
			else
			{
				handler.DismissPickerDialog();
			}
		}
	}

	public static void MapFocus(PickerHandler2 handler, IPicker picker, object? args)
	{
		if (handler.IsConnected())
		{
			ViewHandler.MapFocus(handler, picker, args);
			handler.ShowDialog();
		}
	}

	public static void MapUnfocus(PickerHandler2 handler, IPicker picker, object? args)
	{
		if (handler.IsConnected())
		{
			handler.DismissPickerDialog();
			ViewHandler.MapUnfocus(handler, picker, args);
		}
	}

	void ShowDialog()
	{
		if (PlatformView.Picker.Clickable)
		{
			PlatformView.Picker.CallOnClick();
		}
		else
		{
			OnClick(PlatformView.Picker, EventArgs.Empty);
		}
	}

	void OnClick(object? sender, EventArgs e)
	{
		if (VirtualView is not { } picker)
			return;

		if (picker.PresentationMode == PickerPresentationMode.Menu)
		{
			if (!picker.IsEnabled)
			{
				picker.IsOpen = false;
				return;
			}

			(_menuPopup ??= new PickerMenuPopup(Context)).Show(picker, PlatformView.Picker);
			return;
		}

		if (!picker.IsEnabled)
			return;

		if (_dialog is null && VirtualView is not null)
		{
			PlatformView.Picker.FocusableInTouchMode = true;
			PlatformView.Picker.RequestFocus();

			CreatePickerDialog();
			ShowPickerDialog();
		}
	}

	void CreatePickerDialog()
	{
		// Use MauiMaterialContextThemeWrapper to ensure proper Material 3 theming
		// for the dialog when Material 3 is enabled in the project
		using (var builder = new MaterialAlertDialogBuilder(MauiMaterialContextThemeWrapper.Create(Context)))
		{
			SetupDialogTitle(builder);
			SetupDialogItems(builder);
			builder.SetNegativeButton(AResource.String.Cancel, (o, args) => { });
			builder.SetNeutralButton(Resource.String.maui_picker_clear_selection, (o, args) => { });

			_dialog = builder.Create();
		}
	}

	void SetupDialogTitle(MaterialAlertDialogBuilder builder)
	{
		if (VirtualView.TitleColor is null)
		{
			builder.SetTitle(VirtualView.Title ?? string.Empty);
		}
		else
		{
			var title = new SpannableString(VirtualView.Title ?? string.Empty);
			title.SetSpan(new ForegroundColorSpan(VirtualView.TitleColor.ToPlatform()), 0, title.Length(), SpanTypes.ExclusiveExclusive);
			builder.SetTitle(title);
		}
	}

	void SetupDialogItems(MaterialAlertDialogBuilder builder)
	{
		string[] items = VirtualView.GetItemsAsArray();

		// Ensure no null items
		for (var i = 0; i < items.Length; i++)
		{
			var item = items[i];
			if (item is null)
			{
				items[i] = string.Empty;
			}
		}

		builder.SetSingleChoiceItems(items, VirtualView.SelectedIndex, (sender, e) =>
		{
			var picker = VirtualView;
			var mappingVersion = picker.GetSelectedIndexMappingVersion();
			picker.SelectedIndex = e.Which;
			PlatformView?.UpdatePicker(VirtualView);
			picker.UpdateClearButtonAfterNativeSelection(this, mappingVersion);

			DismissPickerDialog();
		});
	}

	internal AppCompatAlertDialog? PickerDialog => _dialog;

	void ShowPickerDialog()
	{
		if (_dialog is null)
		{
			return;
		}

		_dialog.UpdateFlowDirection(PlatformView.Picker);
		_dialog.SetCanceledOnTouchOutside(true);

		_dialog.ShowEvent += OnDialogShown;
		_dialog.DismissEvent += OnDialogDismiss;

		_dialog.Show();
		PickerClearButtonManager.ConnectDialog(_clearButtonManager, _dialog);
		if (_clearButtonManager is not null)
			UpdateValue(nameof(IPickerClearButton.IsClearButtonVisible));
		VirtualView.IsOpen = true;
	}

	void DismissPickerDialog()
	{
		_menuPopup?.Dismiss();
		_dialog?.Dismiss();
	}

	internal bool IsMenuPopupShowing => _menuPopup?.IsShowing == true;
	internal PickerMenuPopup? MenuPopup => _menuPopup;

	void OnDialogDismiss(object? sender, EventArgs e)
	{
		if (_dialog is null)
		{
			return;
		}

		// Clean up ALL event handlers before nulling the reference
		_dialog.ShowEvent -= OnDialogShown;  // Remove ShowEvent handler to prevent leak
		_dialog.DismissEvent -= OnDialogDismiss;
		_clearButtonManager?.SetDialog(null);
		PlatformView?.Picker.ClearFocus();
		PlatformView?.Picker.FocusableInTouchMode = false;

		if (VirtualView is { } picker)
		{
			picker.IsFocused = false;
			picker.IsOpen = false;
		}

		_dialog = null;
	}

	void OnDialogShown(object? sender, EventArgs e)
	{
		if (_dialog is null)
		{
			return;
		}

		_dialog.ShowEvent -= OnDialogShown;
		VirtualView.IsFocused = true;
	}

	static void Reload(PickerHandler2 handler)
	{
		if (((IElementHandler)handler).PlatformView is not MauiMaterialPickerTextInputLayout platformView || handler.VirtualView is not { } picker)
			return;

		handler._menuPopup?.DismissIfShowing();

		if (ReferenceEquals(((IElementHandler)handler).PlatformView, platformView) && ReferenceEquals(handler.VirtualView, picker))
		{
			platformView.UpdatePicker(picker);
			handler.UpdateValue(nameof(IPickerClearButton.IsClearButtonVisible));
		}
	}
}
