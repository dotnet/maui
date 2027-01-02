using System;
using System.Collections.Specialized;
using System.Threading.Tasks;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.Graphics;
using UIKit;

namespace Microsoft.Maui.Handlers
{
	public partial class PickerHandler : ViewHandler<IPicker, MauiPicker>
	{
		readonly MauiPickerProxy _proxy = new();
		UIPickerView? _pickerView;
		UITapGestureRecognizer? _tapGestureRecognizer;
		IPicker? _pickerWithClearedSelection;
		UITextFieldViewMode _originalClearButtonMode;
		UITextFieldViewMode? _installedClearButtonMode;
		PickerClearButtonImages? _clearButtonImages;
		static readonly NSString ClearButtonKey = new("clearButton");
		UIButton? _emptySelectionClearButton;
		UIView? _originalRightView;
		UITextFieldViewMode _originalRightViewMode;

#if MACCATALYST
		UIAlertController? _pickerController;
		int _defaultOpenGeneration;
		UIButton? _dialogClearButton;
		NSLayoutConstraint? _dialogClearButtonHeight;
		NSLayoutConstraint? _dialogHeight;
#endif

#if !MACCATALYST
		protected override MauiPicker CreatePlatformView()
		{
			_pickerView = new UIPickerView();

			var platformPicker = new MauiPicker(_pickerView)
			{
				BorderStyle = UITextBorderStyle.RoundedRect,
				InputView = _pickerView,
				InputAccessoryView = new MauiDoneAccessoryView(_proxy.OnDone),
			};

			platformPicker.InputView.AutoresizingMask = UIViewAutoresizing.FlexibleHeight;
			platformPicker.InputAccessoryView.AutoresizingMask = UIViewAutoresizing.FlexibleHeight;
			platformPicker.InputAssistantItem.LeadingBarButtonGroups = null;
			platformPicker.InputAssistantItem.TrailingBarButtonGroups = null;
			platformPicker.AccessibilityTraits = UIAccessibilityTrait.Button;

			_pickerView.Model = new PickerSource(this);

			return platformPicker;
		}

		void OnDone() => FinishSelectItem(_pickerView, PlatformView);
#else
		protected override MauiPicker CreatePlatformView()
		{
			var platformPicker = new MauiPicker(null) { BorderStyle = UITextBorderStyle.RoundedRect };

			// In the Mac idiom UIPickerView throws when it moves to a window, so show the items in a native menu instead.
			if (OperatingSystem.IsMacCatalystVersionAtLeast(15) && MacIdiomExtensions.IsMacIdiom)
			{
				_macIdiomMenuButton = new MacIdiomMenuButton(this);
				platformPicker.AddSubview(_macIdiomMenuButton);
				NSLayoutConstraint.ActivateConstraints(
				[
					_macIdiomMenuButton.LeadingAnchor.ConstraintEqualTo(platformPicker.LeadingAnchor),
					_macIdiomMenuButton.TrailingAnchor.ConstraintEqualTo(platformPicker.TrailingAnchor),
					_macIdiomMenuButton.TopAnchor.ConstraintEqualTo(platformPicker.TopAnchor),
					_macIdiomMenuButton.BottomAnchor.ConstraintEqualTo(platformPicker.BottomAnchor),
				]);
			}

			return platformPicker;
		}

		void DisplayAlert(MauiPicker uITextField, int selectedIndex)
		{
			DisposeDialogClearButton();
			var paddingTitle = 0;
			if (!string.IsNullOrEmpty(VirtualView.Title))
				paddingTitle += 25;

			var pickerHeight = 240;
			var pickerView = new UIPickerView();
			_pickerView = pickerView;
			pickerView.Model = new PickerSource(this);
			pickerView?.ReloadAllComponents();

			if (pickerView?.Model is PickerSource source)
			{
				source.SelectedIndex = selectedIndex;
				pickerView.Select(Math.Max(selectedIndex, 0), 0, true);
				pickerView.ReloadAllComponents();
			}

			// The UIPickerView is displayed as a subview of the UIAlertController when an empty string is provided as the title, instead of using the VirtualView title. 
			// This behavior deviates from the expected native macOS behavior.
			var owner = VirtualView;
			var controller = _pickerController = UIAlertController.Create("", "", UIAlertControllerStyle.ActionSheet);
			controller.AddAction(CreateDoneAction(new(controller), new(this), new(owner), new(uITextField)));
			_dialogClearButton = UIButton.FromType(UIButtonType.System);
			_dialogClearButton.SetTitle(NSBundle.FromIdentifier("com.apple.UIKit")?.GetLocalizedString("Clear") ?? "Clear", UIControlState.Normal);
			_dialogClearButton.AccessibilityIdentifier = "PickerClearButton";
			_dialogClearButton.TranslatesAutoresizingMaskIntoConstraints = false;
			_dialogClearButton.TouchUpInside += _proxy.OnClear;
			_dialogClearButton.Hidden = !VirtualView.ShouldShowClearButton();
			_dialogClearButton.Enabled = VirtualView.IsEnabled;
			var clearButtonHeight = VirtualView is IPickerClearButton { IsClearButtonVisible: true } ? 44 : 0;
			_dialogClearButtonHeight = _dialogClearButton.HeightAnchor.ConstraintEqualTo(clearButtonHeight);

			if (controller.View is { } container && pickerView != null)
			{
				container.AddSubview(_dialogClearButton);
				container.AddSubview(pickerView);
				pickerView.TranslatesAutoresizingMaskIntoConstraints = false;
				NSLayoutConstraint.ActivateConstraints(
				[
					pickerView.CenterXAnchor.ConstraintEqualTo(container.CenterXAnchor),
					pickerView.WidthAnchor.ConstraintEqualTo(container.WidthAnchor),
					_dialogClearButton.TopAnchor.ConstraintEqualTo(container.TopAnchor),
					_dialogClearButton.LeadingAnchor.ConstraintEqualTo(container.LayoutMarginsGuide.LeadingAnchor),
					_dialogClearButtonHeight,
					pickerView.TopAnchor.ConstraintEqualTo(_dialogClearButton.BottomAnchor, paddingTitle),
					pickerView.HeightAnchor.ConstraintEqualTo(pickerHeight),
				]);

				var doneButtonHeight = 90;
				_dialogHeight = NSLayoutConstraint.Create(container, NSLayoutAttribute.Height, NSLayoutRelation.Equal, null, NSLayoutAttribute.NoAttribute, 1, pickerHeight + doneButtonHeight + clearButtonHeight);
				container.AddConstraint(_dialogHeight);
			}

			var popoverPresentation = controller.PopoverPresentationController;
			if (popoverPresentation != null)
			{
				popoverPresentation.SourceView = uITextField;
				popoverPresentation.SourceRect = uITextField.Bounds;
			}

			var platformWindow = MauiContext?.GetPlatformWindow();
			if (platformWindow is null)
			{
				return;
			}

			platformWindow.BeginInvokeOnMainThread(() =>
			{
				if (_pickerController != controller || VirtualView != owner || ((IElementHandler)this).PlatformView != uITextField ||
					owner.PresentationMode == PickerPresentationMode.Menu)
					return;

				var currentViewController = GetCurrentViewController(platformWindow.RootViewController);
				if (currentViewController is not null)
				{
					PresentPickerAsync(currentViewController, controller, pickerView).FireAndForget(this);
				}
			});
		}

		async Task PresentPickerAsync(UIViewController currentViewController, UIAlertController controller, UIPickerView? pickerView)
		{
			await currentViewController.PresentViewControllerAsync(controller, true);

			if (_pickerController == controller)
				pickerView?.PostAccessibilityFocusNotification();
		}

		// Keep the native alert's callback separate from the queued presentation's strong captures.
		static UIAlertAction CreateDoneAction(WeakReference<UIAlertController> controller, WeakReference<PickerHandler> handler,
			WeakReference<IPicker> owner, WeakReference<MauiPicker> field) =>
			UIAlertAction.Create("Done", UIAlertActionStyle.Default, _ =>
			{
				if (!handler.TryGetTarget(out var activeHandler) || !controller.TryGetTarget(out var activeController) ||
					!owner.TryGetTarget(out var activeOwner) || !field.TryGetTarget(out var activeField))
					return;

				activeHandler.FinishDefaultPickerSelection(activeController, activeOwner, activeField);
			});

		internal void FinishDefaultPickerSelection(UIAlertController controller, IPicker owner, MauiPicker field)
		{
			var handler = (IElementHandler)this;
			if (_pickerController != controller || handler.VirtualView != owner || !ReferenceEquals(handler.PlatformView, field))
				return;

			_pickerController = null;
			DisposeDialogClearButton();
			if (controller.View is { } container)
			{
				foreach (var subview in container.Subviews)
				{
					if (subview is UIPickerView pickerView)
					{
						FinishSelectItem(pickerView, field);
						break;
					}
				}
			}
			ClearAlertState(owner);
		}

		static UIViewController? GetCurrentViewController(UIViewController? viewController)
		{
			while (viewController?.PresentedViewController != null)
			{
				viewController = viewController.PresentedViewController;
			}
 
			return viewController;
		}

		// These run from native menu callbacks, so they use the nullable accessors and locals: raising a picker event can
		// disconnect the handler.
		void SelectMacIdiomMenuItem(int index, string item)
		{
			if (((IElementHandler)this).VirtualView is not IPicker picker || ((IElementHandler)this).PlatformView is not MauiPicker platformPicker)
				return;

			// Ignore a menu that was showing while the items changed.
			if (index >= picker.GetCount() || picker.GetItem(index) != item)
				return;

			platformPicker.Text = item;
			picker.SelectedIndex = index;
			platformPicker.UpdateCharacterSpacing(picker);
		}

		void OnMacIdiomMenuDisplayed()
		{
			if (((IElementHandler)this).VirtualView is IPicker picker)
				picker.IsFocused = picker.IsOpen = true;
		}

		void OnMacIdiomMenuEnded()
		{
			var platformPicker = ((IElementHandler)this).PlatformView as MauiPicker;

			if (((IElementHandler)this).VirtualView is IPicker picker)
				picker.IsFocused = picker.IsOpen = false;

			if (platformPicker?.IsFirstResponder == true)
				platformPicker.ResignFirstResponder();
		}

		// An invisible button over the picker field that shows the items in a native menu when the app uses the Mac idiom.
		sealed class MacIdiomMenuButton : UIButton
		{
			readonly WeakReference<PickerHandler> _handler;
			bool _isDisconnected;

			public MacIdiomMenuButton(PickerHandler handler)
			{
				_handler = new(handler);
				TranslatesAutoresizingMaskIntoConstraints = false;
				// Lets VoiceOver interact with the picker field itself, which opens the menu when it gets focus.
				IsAccessibilityElement = false;

				if (OperatingSystem.IsMacCatalystVersionAtLeast(15))
				{
					// The Pad behavioral style keeps the Mac idiom from drawing a push button bezel over the field.
					PreferredBehavioralStyle = UIBehavioralStyle.Pad;
					ShowsMenuAsPrimaryAction = true;
					// The items are built each time the menu opens, so they reflect the current items and selection.
					var weakButton = new WeakReference<MacIdiomMenuButton>(this);
					Menu = UIMenu.Create([UIDeferredMenuElement.CreateUncached(completion =>
						completion(weakButton.TryGetTarget(out var button) ? button.CreateMenuItems() : []))]);
				}
			}

			public bool IsMenuOpen { get; private set; }

			public void UpdateIsOpen(bool isOpen)
			{
				if (isOpen && !IsMenuOpen)
				{
					// Presenting a control's menu programmatically needs Mac Catalyst 17.4; earlier versions open it on click only.
					// When it's shown, WillDisplayMenu runs before PerformPrimaryAction returns.
					if (OperatingSystem.IsMacCatalystVersionAtLeast(17, 4) && Superview is UIControl { Enabled: true })
						PerformPrimaryAction();

					if (!IsMenuOpen)
					{
						// The menu couldn't be shown, so don't leave the picker focused and open. This runs after the current
						// property change completes, so it can't be overwritten by the caller.
						CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(() =>
						{
							if (!IsMenuOpen)
								Handler?.OnMacIdiomMenuEnded();
						});
					}
				}
				else if (!isOpen && IsMenuOpen)
				{
					// On Mac this may not close a menu that is already showing; the user closes it with a click or Escape.
					ContextMenuInteraction?.DismissMenu();
				}
			}

			PickerHandler? Handler => !_isDisconnected && _handler.TryGetTarget(out var handler) ? handler : null;

			// A menu that is already showing can outlive the handler, so its callbacks must not reach the handler afterwards.
			public void Disconnect()
			{
				_isDisconnected = true;
				Menu = null;
			}

			UIMenuElement[] CreateMenuItems()
			{
				if (Handler is not PickerHandler handler || ((IElementHandler)handler).VirtualView is not IPicker picker)
					return [];

				var count = picker.GetCount();
				var items = new UIMenuElement[count];

				for (int i = 0; i < count; i++)
				{
					var index = i;
					var item = picker.GetItem(i) ?? string.Empty;
					var weakButton = new WeakReference<MacIdiomMenuButton>(this);
					var action = UIAction.Create(item, null, null, _ =>
					{
						if (weakButton.TryGetTarget(out var button))
							button.Handler?.SelectMacIdiomMenuItem(index, item);
					});

					action.State = i == picker.SelectedIndex ? UIMenuElementState.On : UIMenuElementState.Off;
					items[i] = action;
				}

				return items;
			}

			public override UIView? HitTest(CoreGraphics.CGPoint point, UIEvent? uievent)
			{
				// MAUI disables the picker field (a UIControl) for IsEnabled = false, which doesn't stop its subviews receiving clicks.
				if (Superview is UIControl { Enabled: false })
					return null;

				return base.HitTest(point, uievent);
			}

			public override void WillDisplayMenu(UIContextMenuInteraction interaction, UIContextMenuConfiguration configuration, IUIContextMenuInteractionAnimating? animator)
			{
				base.WillDisplayMenu(interaction, configuration, animator);
				IsMenuOpen = true;
				Handler?.OnMacIdiomMenuDisplayed();
			}

			public override void WillEnd(UIContextMenuInteraction interaction, UIContextMenuConfiguration configuration, IUIContextMenuInteractionAnimating? animator)
			{
				base.WillEnd(interaction, configuration, animator);
				IsMenuOpen = false;
				Handler?.OnMacIdiomMenuEnded();
			}
		}
#endif

		internal bool UpdateImmediately { get; set; }

		protected override void ConnectHandler(MauiPicker platformView)
		{
			_proxy.Connect(this, VirtualView, platformView);

			base.ConnectHandler(platformView);
		}

		protected override void DisconnectHandler(MauiPicker platformView)
		{
			_pickerWithClearedSelection = null;
			RemoveMenuButton(platformView);
			_proxy.Disconnect(platformView);
			RemoveTouchDismissGesture();
			RestoreClearButton(platformView);

#if MACCATALYST
			DisposeDialogClearButton();
			if (_pickerController != null)
			{
				_pickerController.DismissViewController(false, null);
				_pickerController = null;
			}

			if (_macIdiomMenuButton is not null)
			{
				// Not disposed: a menu that is already showing on Mac can't be closed and still calls back into the button.
				_macIdiomMenuButton.Disconnect();
				_macIdiomMenuButton.RemoveFromSuperview();
				_macIdiomMenuButton = null;
			}
#endif

			if (_pickerView != null)
			{
				if (_pickerView.Model != null)
				{
					_pickerView.Model = null;
				}

				_pickerView.RemoveFromSuperview();
				_pickerView = null;
			}

			base.DisconnectHandler(platformView);
		}

		static void Reload(IPickerHandler handler)
		{
			handler.PlatformView.UpdatePicker(handler.VirtualView);
			if (handler is PickerHandler pickerHandler)
			{
#if MACCATALYST
				pickerHandler._pickerView?.ReloadAllComponents();
#endif
				pickerHandler._menuButton?.ContextMenuInteraction?.DismissMenu();
				pickerHandler.UpdateMenu();
			}
			handler.UpdateValue(nameof(IPickerClearButton.IsClearButtonVisible));
		}

		[Obsolete("Use Microsoft.Maui.Handlers.PickerHandler.MapItems instead")]
		public static void MapReload(IPickerHandler handler, IPicker picker, object? args) => Reload(handler);

		internal static void MapItems(IPickerHandler handler, IPicker picker) => Reload(handler);

		internal static void MapUnfocus(IPickerHandler handler, IPicker picker, object? args)
		{
			if (handler is PickerHandler { _menuButton: not null } pickerHandler)
			{
				pickerHandler.DismissMenu();
				return;
			}
#if MACCATALYST
			DismissAlertAsync(handler).FireAndForget(handler);
#else
			DefaultCommandMapper.Chained?.Invoke(handler, picker, nameof(IPicker.Unfocus), args);
#endif
		}

#if MACCATALYST
		static async Task DismissAlertAsync(IPickerHandler handler)
		{
			if (handler is PickerHandler defaultHandler)
				defaultHandler._defaultOpenGeneration++;

			if (handler is PickerHandler pickerHandler && 
				pickerHandler._pickerController is { } controller)
			{
				var owner = handler.VirtualView;
				if (controller.PresentingViewController is null)
				{
					pickerHandler.DismissPicker();
					return;
				}

				try
				{
					await controller.DismissViewControllerAsync(true);
				}
				catch (ObjectDisposedException)
				{
					// Already dismissed - safe to ignore
				}
				
				if (pickerHandler._pickerController == controller && handler.VirtualView == owner)
				{
					pickerHandler._pickerController = null;
					pickerHandler.DisposeDialogClearButton();
					pickerHandler.ClearAlertState(owner);
				}
			}
		}

		void ClearAlertState(IPicker? owner)
		{
			if (owner is null || ((IElementHandler)this).VirtualView != owner ||
				owner.PresentationMode != PickerPresentationMode.Default || _pickerController is not null)
				return;

			// Default pickers historically raise Closed before Unfocused.
			owner.IsOpen = false;
			if (((IElementHandler)this).VirtualView == owner && owner.PresentationMode == PickerPresentationMode.Default &&
				_pickerController is null && !owner.IsOpen)
				owner.IsFocused = false;
		}
#endif

		public static void MapTitle(IPickerHandler handler, IPicker picker)
		{
			handler.PlatformView?.UpdateTitle(picker);
			if (handler is PickerHandler pickerHandler)
				pickerHandler.UpdateMenuAccessibility();
		}

		public static void MapTitleColor(IPickerHandler handler, IPicker picker)
		{
			handler.PlatformView?.UpdateTitleColor(picker);
		}

		public static void MapSelectedIndex(IPickerHandler handler, IPicker picker)
		{
			handler.PlatformView?.UpdateSelectedIndex(picker);
			if (handler is PickerHandler pickerHandler)
			{
				if (pickerHandler._pickerWithClearedSelection is not null &&
					!ReferenceEquals(pickerHandler._pickerWithClearedSelection, picker))
				{
					pickerHandler._pickerWithClearedSelection = null;
				}

				if (picker.SelectedIndex >= 0)
					pickerHandler._pickerWithClearedSelection = null;
#if MACCATALYST
				if (picker is IPickerClearButton { IsClearButtonVisible: true } &&
					pickerHandler._pickerController is not null &&
					pickerHandler._pickerView?.Model is PickerSource source)
				{
					source.SelectedIndex = picker.SelectedIndex;
					pickerHandler._pickerView.Select(Math.Max(picker.SelectedIndex, 0), 0, false);
				}
#endif
				pickerHandler.UpdateMenu();
			}
			handler.UpdateValue(nameof(IPickerClearButton.IsClearButtonVisible));
		}

		partial void UpdateClearButton()
		{
			if (VirtualView is not { } picker || PlatformView is not { } platformView)
				return;

			var clearButtonFeatureEnabled = picker is IPickerClearButton { IsClearButtonVisible: true };
			if (!clearButtonFeatureEnabled || picker.SelectedIndex >= 0)
			{
				_pickerWithClearedSelection = null;
			}

			if (clearButtonFeatureEnabled)
			{
				var currentMode = platformView.ClearButtonMode;
				if (currentMode != _installedClearButtonMode)
					_originalClearButtonMode = currentMode;

				if (_installedClearButtonMode is null)
					_proxy.ConnectClearButton(platformView);

				var shouldShowClearButton = picker.ShouldShowClearButton();
				// UIKit does not display its built-in button when the selected item's text is empty.
				var useEmptySelectionButton = shouldShowClearButton && string.IsNullOrEmpty(platformView.Text);
				shouldShowClearButton &= !useEmptySelectionButton;
				var mode = shouldShowClearButton
					? UITextFieldViewMode.Always
					: UITextFieldViewMode.Never;
				_installedClearButtonMode = mode;
				if (currentMode != mode)
					platformView.ClearButtonMode = mode;
				if (shouldShowClearButton)
				{
					UpdateClearButtonImages(platformView, picker.TextColor);
				}
				else if (picker.TextColor is null)
				{
					RestoreClearButtonImages();
				}
				UpdateEmptySelectionClearButton(platformView, picker, useEmptySelectionButton);
			}
			else
			{
				RestoreClearButton(platformView);
			}

#if MACCATALYST
			if (_dialogClearButton is { } button)
			{
				button.Hidden = !picker.ShouldShowClearButton();
				button.Enabled = picker.IsEnabled;
				var height = picker is IPickerClearButton { IsClearButtonVisible: true } ? 44 : 0;
				if (_dialogClearButtonHeight is { } buttonHeight)
					buttonHeight.Constant = height;
				if (_dialogHeight is { } dialogHeight)
					dialogHeight.Constant = 240 + 90 + height;
			}
#endif
		}

		void RestoreClearButton(MauiPicker platformView)
		{
			if (_installedClearButtonMode is not { } installedMode)
				return;

			RestoreClearButtonImages();
			RemoveEmptySelectionClearButton(platformView);
			if (_emptySelectionClearButton is { } button)
			{
				button.TouchUpInside -= _proxy.OnClear;
				button.Dispose();
				_emptySelectionClearButton = null;
			}
			_proxy.DisconnectClearButton(platformView);
			if (platformView.ClearButtonMode == installedMode)
				platformView.ClearButtonMode = _originalClearButtonMode;
			_installedClearButtonMode = null;
		}

		void UpdateEmptySelectionClearButton(MauiPicker platformView, IPicker picker, bool show)
		{
			if (!show)
			{
				RemoveEmptySelectionClearButton(platformView);
				return;
			}

			if (_emptySelectionClearButton is null)
			{
				var button = UIButton.FromType(UIButtonType.System);
				button.Frame = new CGRect(0, 0, 44, 44);
				button.SetImage(UIImage.GetSystemImage("xmark.circle.fill"), UIControlState.Normal);
				button.AccessibilityLabel = NSBundle.FromIdentifier("com.apple.UIKit")?.GetLocalizedString("Clear") ?? "Clear";
				button.TouchUpInside += _proxy.OnClear;
				_emptySelectionClearButton = button;
			}

			_emptySelectionClearButton.Enabled = picker.IsEnabled;
			_emptySelectionClearButton.TintColor = picker.TextColor?.ToPlatform() ?? ColorExtensions.SecondaryLabelColor;
			if (platformView.RightView != _emptySelectionClearButton)
			{
				_originalRightView = platformView.RightView;
				_originalRightViewMode = platformView.RightViewMode;
				platformView.RightView = _emptySelectionClearButton;
				platformView.RightViewMode = UITextFieldViewMode.Always;
			}
		}

		void RemoveEmptySelectionClearButton(MauiPicker platformView)
		{
			if (_emptySelectionClearButton is not null && platformView.RightView == _emptySelectionClearButton)
			{
				platformView.RightView = _originalRightView;
				if (platformView.RightViewMode == UITextFieldViewMode.Always)
					platformView.RightViewMode = _originalRightViewMode;
			}
			_originalRightView = null;
		}

		void UpdateClearButtonImages(MauiPicker platformView, Color? color)
		{
			if (color is null || platformView.ValueForKey(ClearButtonKey) is not UIButton button)
			{
				RestoreClearButtonImages();
				return;
			}

			if (_clearButtonImages is null || _clearButtonImages.Button.Handle != button.Handle)
			{
				RestoreClearButtonImages();
				_clearButtonImages = new(button);
			}

			_clearButtonImages.Update(color, (nfloat)platformView.GetDisplayScale());
		}

		void RestoreClearButtonImages()
		{
			_clearButtonImages?.Restore();
			_clearButtonImages = null;
		}

		sealed class PickerClearButtonImages(UIButton button)
		{
			UIImage? _normal;
			UIImage? _highlighted;
			UIImage? _installed;
			Color? _color;
			nfloat _scale;

			public UIButton Button { get; } = button;

			public void Update(Color color, nfloat scale)
			{
				var normal = Button.ImageForState(UIControlState.Normal);
				var highlighted = Button.ImageForState(UIControlState.Highlighted);
				var ownsNormal = IsInstalled(normal);
				var ownsHighlighted = IsInstalled(highlighted);
				if (ownsNormal && ownsHighlighted && color.Equals(_color) && scale == _scale)
					return;

				// UIKit can install new source images when its button appearance changes.
				if (!ownsNormal)
					_normal = normal;
				if (!ownsHighlighted)
					_highlighted = highlighted;

				var rendered = TextFieldExtensions.GetClearButtonTintImage(_highlighted ?? _normal, color.ToPlatform(), scale);
				if (rendered is null)
				{
					Restore();
					return;
				}

				// An original-mode image does not override the native button's inherited TintColor.
				_installed = rendered.ImageWithRenderingMode(UIImageRenderingMode.AlwaysOriginal);
				_color = color;
				_scale = scale;
				Button.SetImage(_installed, UIControlState.Normal);
				Button.SetImage(_installed, UIControlState.Highlighted);
			}

			public void Restore()
			{
				var ownsHighlighted = IsInstalled(Button.ImageForState(UIControlState.Highlighted));
				var ownsNormal = IsInstalled(Button.ImageForState(UIControlState.Normal));
				if (ownsHighlighted)
					Button.SetImage(_highlighted, UIControlState.Highlighted);
				if (ownsNormal)
					Button.SetImage(_normal, UIControlState.Normal);
				_installed = null;
			}

			bool IsInstalled(UIImage? image) => _installed is not null && image?.Handle == _installed.Handle;
		}

		internal void ClearSelection()
		{
			if (VirtualView is not { IsEnabled: true } picker || !picker.ShouldShowClearButton())
				return;

			_pickerWithClearedSelection = picker;
			if (_pickerView?.Model is PickerSource source)
				source.SelectedIndex = -1;

			picker.ClearSelection();
		}

#if MACCATALYST
		void DisposeDialogClearButton()
		{
			if (_dialogClearButton is { } button)
			{
				button.TouchUpInside -= _proxy.OnClear;
				button.RemoveFromSuperview();
				button.Dispose();
				_dialogClearButton = null;
			}
			_dialogClearButtonHeight?.Dispose();
			_dialogClearButtonHeight = null;
			_dialogHeight?.Dispose();
			_dialogHeight = null;
		}
#endif

		public static void MapCharacterSpacing(IPickerHandler handler, IPicker picker)
		{
			handler.PlatformView?.UpdateCharacterSpacing(picker);
		}

		public static void MapFont(IPickerHandler handler, IPicker picker)
		{
			var fontManager = handler.GetRequiredService<IFontManager>();

			handler.PlatformView?.UpdateFont(picker, fontManager);
		}

		public static void MapHorizontalTextAlignment(IPickerHandler handler, IPicker picker)
		{
			handler.PlatformView?.UpdateHorizontalTextAlignment(picker);
		}

		public static void MapTextColor(IPickerHandler handler, IPicker picker)
		{
			handler.PlatformView?.UpdateTextColor(picker);
			handler.UpdateValue(nameof(IPickerClearButton.IsClearButtonVisible));
		}

		public static void MapVerticalTextAlignment(IPickerHandler handler, IPicker picker)
		{
			handler.PlatformView?.UpdateVerticalTextAlignment(picker);
		}

		internal static void MapIsOpen(IPickerHandler handler, IPicker picker)
		{
			if (((IElementHandler)handler).PlatformView is not MauiPicker platformView)
				return;

			if (handler is PickerHandler { _menuButton: not null } pickerHandler)
			{
				if (picker.IsOpen && picker.IsEnabled && picker.GetCount() > 0)
				{
					if (!pickerHandler.TryOpenMenu())
						picker.IsOpen = false;
				}
				else
				{
					pickerHandler.DismissMenu();
					picker.IsOpen = false;
				}
				return;
			}
#if MACCATALYST
			if (!picker.IsOpen && handler is PickerHandler defaultHandler)
			{
				defaultHandler.DismissPicker();
				if (((IElementHandler)handler).PlatformView != platformView || handler.VirtualView != picker || defaultHandler._menuButton is not null)
					return;
			}
#endif
			platformView.UpdateIsOpen(picker);
		}

		void UpdatePickerFromPickerSource(PickerSource? pickerSource)
		{
			var elementHandler = (IElementHandler)this;
			if (elementHandler.VirtualView is not IPicker picker || elementHandler.PlatformView is not MauiPicker field || pickerSource is null)
				return;

			field.Text = picker.GetItem(pickerSource.SelectedIndex);

			var mappingVersion = picker.GetSelectedIndexMappingVersion();
			picker.SelectedIndex = pickerSource.SelectedIndex;
			// Re-apply kern: plain Text assignment above clears iOS kern attributes.
			if (elementHandler.PlatformView == field && elementHandler.VirtualView == picker)
			{
				field.UpdateCharacterSpacing(picker);
				picker.UpdateClearButtonAfterNativeSelection(this, mappingVersion);
			}
		}

		void UpdatePickerSelectedIndex(UIPickerView? pickerView, int formsIndex)
		{
			if (VirtualView == null || pickerView == null)
				return;

			if (pickerView.Model is not PickerSource source)
				return;
			source.SelectedIndex = formsIndex;
			pickerView.Select(Math.Max(formsIndex, 0), 0, true);
		}

		void FinishSelectItem(UIPickerView? pickerView, MauiPicker textField)
		{
			var pickerSource = pickerView?.Model as PickerSource;
			var count = VirtualView?.GetCount() ?? 0;
			if (pickerSource != null && pickerSource.SelectedIndex == -1 && count > 0 &&
				!ReferenceEquals(_pickerWithClearedSelection, VirtualView))
				UpdatePickerSelectedIndex(pickerView, 0);

			UpdatePickerFromPickerSource(pickerSource);
			textField.ResignFirstResponder();
		}

		void SetupTouchDismissGesture()
		{
			// Don't setup if window isn't available yet
			if (PlatformView?.Window is null)
			{
				return;
			}

			// Don't setup if already configured
			if (_tapGestureRecognizer is not null)
			{
				return;
			}
			var weakHandler = new WeakReference<PickerHandler>(this);
			_tapGestureRecognizer = new UITapGestureRecognizer(() =>
			{
				if (weakHandler.TryGetTarget(out var handler))
				{
					handler.DismissPicker();
				}
			});
			_tapGestureRecognizer.CancelsTouchesInView = false;
			_tapGestureRecognizer.ShouldReceiveTouch = _proxy.ShouldReceiveDismissTouch;
			PlatformView.Window.AddGestureRecognizer(_tapGestureRecognizer);
		}

		bool ShouldReceiveDismissTouch(UIGestureRecognizer recognizer, UITouch touch)
		{
			if (VirtualView is not { } picker || !picker.ShouldShowClearButton())
				return true;

			var touchedView = touch.View;
			if (touchedView is null)
				return true;

			if (PlatformView is { } platformView && touchedView.IsDescendantOfView(platformView))
				return false;

#if MACCATALYST
			if (_dialogClearButton is { } button && touchedView.IsDescendantOfView(button))
				return false;
#endif
			return true;
		}

		void DismissPicker()
		{
#if MACCATALYST
			_defaultOpenGeneration++;
			// On MacCatalyst, dismiss the UIAlertController and clean up the tap gesture directly,
			// since ResignFirstResponder is not called here and OnEnded will not fire.
			if (_pickerController is { } controller)
			{
				var owner = VirtualView;
				_pickerController = null;
				DisposeDialogClearButton();
				if (controller.PresentingViewController is not null)
					controller.DismissViewController(true, null);
				if (owner?.PresentationMode == PickerPresentationMode.Menu)
				{
					owner.IsFocused = false;
					if (((IElementHandler)this).VirtualView == owner && _menuButton is null)
						owner.IsOpen = false;
				}
				else
				{
					ClearAlertState(owner);
				}
			}
			RemoveTouchDismissGesture();
#else
			// On iOS, dismiss by ending editing
			PlatformView?.EndEditing(true);
#endif
		}


		void RemoveTouchDismissGesture()
		{
			if (_tapGestureRecognizer is not null)
			{
				_tapGestureRecognizer.View?.RemoveGestureRecognizer(_tapGestureRecognizer);
				_tapGestureRecognizer.Dispose();
				_tapGestureRecognizer = null;
			}
		}

		class MauiPickerProxy
		{
			WeakReference<PickerHandler>? _handler;
			WeakReference<IPicker>? _virtualView;
			ClearButtonSubscription? _clearButtonSubscription;

			IPicker? VirtualView => _virtualView is not null && _virtualView.TryGetTarget(out var v) ? v : null;

			PickerHandler? Handler => _handler is not null && _handler.TryGetTarget(out var h) ? h : null;

			public void Connect(PickerHandler handler, IPicker virtualView, MauiPicker platformView)
			{
				_handler = new(handler);
				_virtualView = new(virtualView);

				platformView.EditingDidBegin += OnStarted;
				platformView.EditingDidEnd += OnEnded;
				platformView.EditingChanged += OnEditing;
			}

			public void Disconnect(MauiPicker platformView)
			{
				Handler?.RemoveTouchDismissGesture();
				platformView.EditingDidBegin -= OnStarted;
				platformView.EditingDidEnd -= OnEnded;
				platformView.EditingChanged -= OnEditing;
			}

			public static void AttachMenuEditingGuard(MauiPicker platformView) =>
				platformView.ShouldBeginEditing += RejectMenuFieldEditing;

			public static void DetachMenuEditingGuard(MauiPicker platformView) =>
				platformView.ShouldBeginEditing -= RejectMenuFieldEditing;

			static bool RejectMenuFieldEditing(UITextField textField) => false;

			public void ConnectClearButton(MauiPicker platformView)
			{
				var subscription = new ClearButtonSubscription(this);
				_clearButtonSubscription = subscription;
				platformView.ShouldClear += subscription.OnShouldClear;
			}

			public void DisconnectClearButton(MauiPicker platformView)
			{
				if (_clearButtonSubscription is not { } subscription)
					return;

				_clearButtonSubscription = null;
				platformView.ShouldClear -= subscription.OnShouldClear;
			}

			bool OnShouldClear(ClearButtonSubscription subscription, UITextField textField)
			{
				// A multicast invocation can outlive its subscription, even if the field is reused.
				if (_clearButtonSubscription != subscription ||
					Handler is not PickerHandler handler ||
					!ReferenceEquals(((IElementHandler)handler).PlatformView, textField))
					return false;

				if (((IElementHandler)handler).VirtualView is IPickerClearButton { IsClearButtonVisible: true })
				{
					handler.ClearSelection();
					return false;
				}
				return true;
			}

			sealed class ClearButtonSubscription(MauiPickerProxy proxy)
			{
				public bool OnShouldClear(UITextField textField) => proxy.OnShouldClear(this, textField);
			}

			public void OnClear(object? sender, EventArgs e) => Handler?.ClearSelection();

			public bool ShouldReceiveDismissTouch(UIGestureRecognizer recognizer, UITouch touch) =>
				Handler?.ShouldReceiveDismissTouch(recognizer, touch) ?? true;

#if !MACCATALYST
			public void OnDone()
			{
				if (Handler is PickerHandler handler)
				{
					handler.OnDone();
				}
			}
#endif

			void OnStarted(object? sender, EventArgs eventArgs)
			{
				if (Handler is not PickerHandler handler || VirtualView is not IPicker owner ||
					sender is not MauiPicker platformView)
					return;

				// Suppress Done's first-row fallback only in the session where Clear was tapped.
				handler._pickerWithClearedSelection = null;
#if MACCATALYST
				int generation = ++handler._defaultOpenGeneration;
#endif
				bool IsCurrent() => ReferenceEquals(((IElementHandler)handler).PlatformView, platformView) &&
					ReferenceEquals(handler.VirtualView, owner) && owner.PresentationMode != PickerPresentationMode.Menu
#if MACCATALYST
					&& handler._defaultOpenGeneration == generation
#endif
					;

				owner.IsOpen = true;
				if (!IsCurrent())
					return;

				owner.IsFocused = true;
				if (!IsCurrent())
					return;

				if (platformView.InputView is not null)
					platformView.PostAccessibilityFocusNotification(platformView.InputView);
#if MACCATALYST
				handler.DisplayAlert(platformView, owner.SelectedIndex);
#endif
				handler.SetupTouchDismissGesture();
			}

			void OnEnded(object? sender, EventArgs eventArgs)
			{
				Handler?.RemoveTouchDismissGesture();
#if !MACCATALYST
				if (Handler is not PickerHandler handler || handler._pickerView is not UIPickerView pickerView)
					return;

				var model = pickerView.Model as PickerSource;
				if (model is not null && model.SelectedIndex != -1 && model.SelectedIndex != pickerView.SelectedRowInComponent(0))
				{
					pickerView.Select(model.SelectedIndex, 0, false);
				}

				if (VirtualView is IPicker virtualView)
				{
					virtualView.IsFocused = virtualView.IsOpen = false;
				}

				// Restore VoiceOver focus to the picker field when the popup closes
				if (sender is MauiPicker platformView)
				{
					platformView.PostAccessibilityFocusNotification();
				}
#endif
			}

			void OnEditing(object? sender, EventArgs eventArgs)
			{
				if (sender is not MauiPicker platformView || VirtualView is not IPicker virtualView)
					return;

				// Reset the TextField's Text so it appears as if typing with a keyboard does not work.
				var selectedIndex = virtualView.SelectedIndex;

				platformView.Text = virtualView.GetItem(selectedIndex);

				// Also clears the undo stack (undo/redo possible on iPads)
				platformView.UndoManager?.RemoveAllActions();
			}
		}
	}

	public class PickerSource : UIPickerViewModel
	{
		WeakReference<PickerHandler>? _weakReference;

		public PickerSource(PickerHandler? handler)
		{
			Handler = handler;
		}

		public PickerHandler? Handler
		{
			get
			{
				if (_weakReference?.TryGetTarget(out PickerHandler? target) == true)
					return target;

				return null;
			}
			set
			{
				_weakReference = null;
				if (value == null)
					return;

				_weakReference = new WeakReference<PickerHandler>(value);
			}
		}

		public int SelectedIndex { get; internal set; }

		public override nint GetComponentCount(UIPickerView picker) => 1;

		public override nint GetRowsInComponent(UIPickerView pickerView, nint component) =>
			Handler?.VirtualView?.GetCount() ?? 0;

		public override string GetTitle(UIPickerView picker, nint row, nint component) =>
			Handler?.VirtualView?.GetItem((int)row) ?? string.Empty;

		public override void Selected(UIPickerView picker, nint row, nint component)
		{
			SelectedIndex = (int)row;

			if (Handler != null && Handler.UpdateImmediately)  // Platform Specific
			{
				var virtualView = Handler?.VirtualView;
				var platformView = Handler?.PlatformView;

				if (virtualView == null || platformView == null)
					return;

				platformView.UpdatePicker(virtualView, SelectedIndex);
			}
		}
	}
}
