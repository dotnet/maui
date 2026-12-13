#nullable disable
using System;
using Microsoft.Maui.Controls.Compatibility;

namespace Microsoft.Maui.Controls
{
	public partial class Picker
	{
#if ANDROID || IOS || MACCATALYST || WINDOWS
		static Action<IElementHandler, IElement> s_defaultItemsSourceMapping;
#endif

		internal static new void RemapForControls()
		{
			// Adjust the mappings to preserve Controls.Picker legacy behaviors
#if IOS
			PickerHandler.Mapper.ReplaceMapping<Picker, IPickerHandler>(PlatformConfiguration.iOSSpecific.Picker.UpdateModeProperty.PropertyName, MapUpdateMode);
#elif WINDOWS
			PickerHandler.Mapper.ReplaceMapping<Picker, IPickerHandler>(nameof(Picker.HorizontalOptions), MapHorizontalOptions);
			PickerHandler.Mapper.ReplaceMapping<Picker, IPickerHandler>(nameof(Picker.VerticalOptions), MapVerticalOptions);
#endif
			PickerHandler.Mapper.ReplaceMapping<Picker, IPickerHandler>(nameof(Picker.ItemsSource), MapItemsSource);
#if ANDROID || IOS || MACCATALYST || WINDOWS
			s_defaultItemsSourceMapping = PickerHandler.Mapper.GetProperty(nameof(ItemsSource));
#endif
		}

		internal static void MapItemsSource(IPickerHandler handler, IPicker view)
		{
			if (view is Picker { _replayingItemsSourceMapping: true })
				return;

			if (view is Picker { IsApplyingBindingContext: true, _itemsChangedWhileApplyingBindingContext: true } picker)
			{
				if (!picker.CanMapItemsSourceInBindingOrder)
					return;

				picker._handlerItemsPending = false;
			}

#if ANDROID || IOS || MACCATALYST || WINDOWS
			if (handler is PickerHandler && view is Picker { IsApplyingBindingContext: true,
				_itemsSourceChangedSinceBindingsCompleted: true } legacyPicker &&
				(legacyPicker._equivalentItemsSourceChangedWhileApplyingBindingContext ||
				 ((legacyPicker.GetContext(SelectedItemProperty)?.Bindings.GetValue() is null ||
				   legacyPicker.IsInputOnlySelectionBinding(SelectedItemProperty)) &&
				  legacyPicker.IsInputOnlySelectionBinding(SelectedIndexProperty))))
			{
				var context = legacyPicker.BindingContext;
				var index = legacyPicker.SelectedIndex;
				handler.UpdateValue(nameof(IPicker.Items));
				bool selectionChanged = index != legacyPicker.SelectedIndex;
#if WINDOWS
				selectionChanged |= ReferenceEquals(handler, legacyPicker.Handler) &&
					handler is PickerHandler { PlatformView: { } platformView } && index != platformView.SelectedIndex;
#endif
				if (ReferenceEquals(context, legacyPicker.BindingContext) && selectionChanged)
					legacyPicker._itemsSourceReplacedSelection = true;
				return;
			}
#endif
			handler.UpdateValue(nameof(IPicker.Items));
		}
	}
}