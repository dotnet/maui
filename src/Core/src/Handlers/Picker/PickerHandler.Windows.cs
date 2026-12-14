#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml.Controls;
using WSelectionChangedEventArgs = Microsoft.UI.Xaml.Controls.SelectionChangedEventArgs;

namespace Microsoft.Maui.Handlers
{
	public partial class PickerHandler : ViewHandler<IPicker, ComboBox>
	{
		bool _selectionClearedWhileOpen;

		protected override ComboBox CreatePlatformView()
		{
			var platformPicker = new MauiPicker();
			return platformPicker;
		}

		protected override void ConnectHandler(ComboBox platformView)
		{
			base.ConnectHandler(platformView);
			if (platformView is MauiPicker picker)
				picker.ClearSelectionRequested = OnClearSelectionRequested;

			platformView.SelectionChanged += OnControlSelectionChanged;
			platformView.DropDownOpened += OnMauiComboBoxDropDownOpened;
			platformView.DropDownClosed += OnMauiComboBoxDropDownClosed;
		}

		protected override void DisconnectHandler(ComboBox platformView)
		{
			if (platformView is MauiPicker picker)
				picker.DisconnectClearButtons();
			_selectionClearedWhileOpen = false;
			platformView.SelectionChanged -= OnControlSelectionChanged;
			platformView.DropDownOpened -= OnMauiComboBoxDropDownOpened;
			platformView.DropDownClosed -= OnMauiComboBoxDropDownClosed;
			base.DisconnectHandler(platformView);
		}

		partial void UpdateClearButton()
		{
			if (VirtualView is null || PlatformView is null)
				return;

			if (PlatformView is MauiPicker picker)
				picker.UpdateClearButtons(VirtualView);
			else if (VirtualView is IPickerClearButton { IsClearButtonVisible: true })
				throw new NotSupportedException("The Windows clear-selection button requires the default Picker platform view.");
		}

		void OnClearSelectionRequested()
		{
			if (VirtualView is null || PlatformView is null || !VirtualView.IsEnabled ||
				!VirtualView.ShouldShowClearButton())
				return;

			_selectionClearedWhileOpen = PlatformView.IsDropDownOpen;
			VirtualView.ClearSelection();
		}

		// Updating ItemSource Resets the SelectedIndex.
		// Which propagates that change to the VirtualView
		// We don't want the virtual views selected index to change
		// when updating the ItemSource.
		// The ItemSource should probably be reworked to just be an OC that's
		// kept in sync
		internal bool UpdatingItemSource { get; set; }

		internal void SetUpdatingItemSource(bool updatingItemSource)
		{
			UpdatingItemSource = updatingItemSource;

			if (!updatingItemSource && VirtualView is not null && (VirtualView.SelectedIndex < VirtualView.GetCount()))
				UpdateValue(nameof(IPicker.SelectedIndex));
		}

		static void Reload(IPickerHandler handler)
		{
			if (handler is PickerHandler ph1)
				ph1.SetUpdatingItemSource(true);

			handler.PlatformView.ItemsSource = new ItemDelegateList<string>(handler.VirtualView);

			if (handler is PickerHandler ph2)
				ph2.SetUpdatingItemSource(false);
		}

		[Obsolete("Use Microsoft.Maui.Handlers.PickerHandler.MapItems instead")]
		public static void MapReload(IPickerHandler handler, IPicker picker, object? args) => Reload(handler);

		internal static void MapItems(IPickerHandler handler, IPicker picker) => Reload(handler);

		// ComboBox already presents an anchored dropdown in both modes.
		public static void MapPresentationMode(IPickerHandler handler, IPicker picker)
		{
			handler.PlatformView.IsDropDownOpen = false;
		}

		public static void MapTitle(IPickerHandler handler, IPicker picker)
		{
			handler.PlatformView?.UpdateTitle(picker);
			handler.UpdateValue(nameof(IView.Semantics));
		}

		public static void MapTitleColor(IPickerHandler handler, IPicker picker)
		{
			handler.PlatformView?.UpdateTitle(picker);
		}

		public static void MapBackground(IPickerHandler handler, IPicker picker)
		{
			handler.PlatformView?.UpdateBackground(picker);
		}

		public static void MapSelectedIndex(IPickerHandler handler, IPicker picker)
		{
			if (handler is PickerHandler pickerHandler && picker.SelectedIndex >= 0)
				pickerHandler._selectionClearedWhileOpen = false;
			handler.PlatformView?.UpdateSelectedIndex(picker);
			handler.UpdateValue(nameof(IPickerClearButton.IsClearButtonVisible));
		}

		public static void MapCharacterSpacing(IPickerHandler handler, IPicker picker)
		{
			handler.PlatformView?.UpdateCharacterSpacing(picker);
		}

		public static void MapFont(IPickerHandler handler, IPicker picker)
		{
			var fontManager = handler.GetRequiredService<IFontManager>();

			handler.PlatformView?.UpdateFont(picker, fontManager);
		}

		public static void MapTextColor(IPickerHandler handler, IPicker picker)
		{
			handler.PlatformView.UpdateTextColor(picker);
		}

		public static void MapHorizontalTextAlignment(IPickerHandler handler, IPicker picker)
		{
			handler.PlatformView?.UpdateHorizontalTextAlignment(picker);
		}

		public static void MapVerticalTextAlignment(IPickerHandler handler, IPicker picker)
		{
			handler.PlatformView?.UpdateVerticalTextAlignment(picker);
		}

		internal static void MapIsOpen(IPickerHandler handler, IPicker picker)
		{
			handler.PlatformView?.UpdateIsOpen(picker);
		}

		void OnControlSelectionChanged(object? sender, WSelectionChangedEventArgs e)
		{
			if (PlatformView == null)
				return;

			// WinUI restores the value saved on opening when Escape or light dismiss
			// cancels the popup. An explicit clear replaces that cancellation baseline.
			if (_selectionClearedWhileOpen && !PlatformView.IsDropDownOpen &&
				VirtualView?.SelectedIndex == -1 && PlatformView.SelectedIndex >= 0)
			{
				UpdateValue(nameof(IPicker.SelectedIndex));
				return;
			}

			if (VirtualView is { } picker && !UpdatingItemSource)
			{
				var mapping = picker as IPickerSelectionMapping;
				var mappingVersion = mapping?.SelectedIndexMappingVersion;
				picker.SelectedIndex = PlatformView.SelectedIndex;

				if (ReferenceEquals(VirtualView, picker) &&
					picker is IPickerClearButton { IsClearButtonVisible: true } &&
					mappingVersion == mapping?.SelectedIndexMappingVersion)
				{
					if (picker.SelectedIndex >= 0)
						_selectionClearedWhileOpen = false;
					UpdateValue(nameof(IPickerClearButton.IsClearButtonVisible));
				}
			}

			// Reapply CharacterSpacing to the selected item's TextBlock so it persists
			// across selection changes (e.g. programmatic SelectedIndex updates).
			if (VirtualView != null && VirtualView.CharacterSpacing > 0)
			{
				PlatformView.ApplyCharacterSpacingToSelectedItem(VirtualView.CharacterSpacing.ToEm());
			}

			if (!_selectionClearedWhileOpen)
				PlatformView.MinWidth = 0;
		}

		void OnMauiComboBoxDropDownOpened(object? sender, object e)
		{
			ComboBox? comboBox = sender as ComboBox;

			if (comboBox is null)
				return;

			comboBox.MinWidth = comboBox.ActualWidth;

			// Apply CharacterSpacing to each ComboBoxItem container so dropdown list items
			// render with the configured spacing. Containers are only realized once the
			// dropdown is opened, so this is the earliest reliable point to set them.
			ApplyCharacterSpacingToItems(comboBox);

			if (VirtualView is null)
				return;

			VirtualView.IsOpen = true;
		}

		static void ApplyCharacterSpacingToItems(ComboBox comboBox)
		{
			var characterSpacing = comboBox.CharacterSpacing;

			for (int i = 0; i < comboBox.Items.Count; i++)
			{
				if (comboBox.ContainerFromIndex(i) is ComboBoxItem container)
				{
					container.CharacterSpacing = characterSpacing;
				}
			}
		}

		void OnMauiComboBoxDropDownClosed(object? sender, object e)
		{
			_selectionClearedWhileOpen = false;
			if (VirtualView is null)
				return;

			// After a manual dropdown selection, the ContentPresenter's TextBlock is reused
			// and its rendered text doesn't pick up the CharacterSpacing already set on the
			// ComboBox. Reapply CharacterSpacing directly to the selected item's TextBlock here.
			if (sender is ComboBox cb && VirtualView.CharacterSpacing > 0)
			{
				cb.ApplyCharacterSpacingToSelectedItem(VirtualView.CharacterSpacing.ToEm());
			}

			if (sender is ComboBox comboBox && comboBox.MinWidth > 0)
			{
				//Reset the MinWidth to allow ComboBox to resize when the parent's size changes
				comboBox.MinWidth = 0;
			}

			VirtualView.IsOpen = false;
		}
	}
}
