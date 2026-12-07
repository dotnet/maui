using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests
{
	public partial class PickerHandlerTests
	{
		[Fact]
		public async Task NativeReselectionRestoresClearButtonsForNonNotifyingPicker()
		{
			var picker = new ClearablePickerStub { Items = ["One", "Two"], SelectedIndex = 1 };
			await AttachAndRun(picker, async handler =>
			{
				var native = Assert.IsType<MauiPicker>(handler.PlatformView);
				await AssertEventually(() => native.ClearButton?.IsLoaded == true);
				native.IsDropDownOpen = true;
				try
				{
					await AssertEventually(() => native.PopupClearButton?.IsLoaded == true);
					var peer = new ButtonAutomationPeer(native.PopupClearButton);
					Assert.IsAssignableFrom<IInvokeProvider>(peer.GetPattern(PatternInterface.Invoke)).Invoke();
					await AssertEventually(() => picker.SelectedIndex == -1);
					Assert.Equal(UI.Xaml.Visibility.Collapsed, native.PopupClearButton.Visibility);

					native.SelectedIndex = 0;

					Assert.Equal(0, picker.SelectedIndex);
					Assert.Equal(UI.Xaml.Visibility.Visible, native.ClearButton.Visibility);
					Assert.Equal(UI.Xaml.Visibility.Visible, native.PopupClearButton.Visibility);
				}
				finally
				{
					native.IsDropDownOpen = false;
				}

				Assert.Equal(0, native.SelectedIndex);
				Assert.Equal(0, picker.SelectedIndex);
			});
		}

		sealed class ClearablePickerStub : PickerStub, IPickerClearButton
		{
			public bool IsClearButtonVisible => true;
		}

		[Fact]
		public async Task MenuPresentationUsesComboBoxAndKeepsSelectionWhenModeChanges()
		{
			var picker = new PickerStub
			{
				PresentationMode = PickerPresentationMode.Menu,
				Items = new[] { "One", "Two" },
				SelectedIndex = 1
			};
			await AttachAndRun(picker, async handler =>
			{
				handler.PlatformView.IsDropDownOpen = true;
				await AssertEventually(() => picker.IsOpen, message: "Picker should report the ComboBox opening.");

				picker.PresentationMode = PickerPresentationMode.Default;
				handler.UpdateValue(nameof(IPicker.PresentationMode));
				Assert.False(handler.PlatformView.IsDropDownOpen);
				await AssertEventually(() => !picker.IsOpen, message: "Picker should report the ComboBox closing.");
				Assert.Equal(1, handler.PlatformView.SelectedIndex);
				Assert.Equal(1, picker.SelectedIndex);
			});
		}

		[Fact(DisplayName = "ItemsSource Updates Correctly")]
		public async Task ItemsSourceUpdatesCorrectly()
		{
			int selectedIndex = 0;

			var oldItems = new List<string>
			{
				"Old Item 1",
				"Old Item 2",
				"Old Item 3"
			};

			var newItems = new List<string>
			{
				"New Item 1",
				"New Item 2",
				"New Item 3"
			};

			var picker = new PickerStub()
			{
				Title = "Select an Item",
				ItemsSource = oldItems,
				SelectedIndex = 1
			};

			picker.ItemsSource = newItems;
			picker.SelectedIndex = selectedIndex;

			string expected = picker.ItemsSource[selectedIndex].ToString();
			var actual = await GetValueAsync(picker, handler => GetNativeText(handler));

			Assert.Equal(expected, actual);
		}

		[Fact(DisplayName = "Items Updates Correctly")]
		public async Task ItemsUpdatesCorrectly()
		{
			int selectedIndex = 0;

			var oldItems = new List<string>
			{
				"Old Item 1",
				"Old Item 2",
				"Old Item 3"
			};

			var newItems = new List<string>
			{
				"New Item 1",
				"New Item 2",
				"New Item 3"
			};

			var picker = new PickerStub()
			{
				Title = "Select an Item",
				Items = oldItems,
				SelectedIndex = 1
			};

			picker.Items = newItems;
			picker.SelectedIndex = selectedIndex;

			string expected = picker.Items[selectedIndex].ToString();
			var actual = await GetValueAsync(picker, handler => GetNativeText(handler));

			Assert.Equal(expected, actual);
		}

		ComboBox GetNativePicker(PickerHandler pickerHandler) =>
			pickerHandler.PlatformView;

		UI.Xaml.HorizontalAlignment GetNativeHorizontalTextAlignment(PickerHandler pickerHandler) =>
			GetNativePicker(pickerHandler).HorizontalContentAlignment;

		UI.Xaml.VerticalAlignment GetNativeVerticalTextAlignment(PickerHandler pickerHandler) =>
			GetNativePicker(pickerHandler).VerticalAlignment;

		string GetNativeText(PickerHandler pickerHandler)
		{
			var comboBox = GetNativePicker(pickerHandler);

			return comboBox.Items[comboBox.SelectedIndex].ToString();
		}
	}
}