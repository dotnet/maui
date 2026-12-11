using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests
{
	public partial class PickerHandlerTests
	{
		[Theory]
		[InlineData("EqualLocal")]
		[InlineData("PreexistingBinding")]
		[InlineData("ReplacementBinding")]
		public async Task HeaderPreservesNativeTextOverrideAcrossTitleChangesAndReload(string overrideKind)
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var template = Assert.IsType<UI.Xaml.DataTemplate>(UI.Xaml.Application.Current.Resources["ComboBoxHeader"]);
				var header = Assert.IsType<TextBlock>(template.LoadContent());
				var picker = new NotifyingPickerStub { Title = "Initial title" };
				var caption = new TextBlock { Text = overrideKind == "EqualLocal" ? picker.Title : "Custom caption" };
				void BindCaption() => header.SetBinding(TextBlock.TextProperty, new UI.Xaml.Data.Binding
				{
					Source = caption,
					Path = new UI.Xaml.PropertyPath(nameof(TextBlock.Text))
				});
				if (overrideKind == "PreexistingBinding")
					BindCaption();

				header.DataContext = picker;
				var host = new Border { Child = header };
				await AssertionExtensions.AttachAndRun(host, async () =>
				{
					Assert.Equal(overrideKind == "PreexistingBinding" ? caption.Text : picker.Title, header.Text);
					if (overrideKind == "ReplacementBinding")
						BindCaption();
					else if (overrideKind == "EqualLocal")
					{
						picker.Title = null;
						picker.NotifyPropertyChanged(nameof(IPicker.Title));
						Assert.Equal(string.Empty, header.Text);
						picker.Title = caption.Text;
						picker.NotifyPropertyChanged(nameof(IPicker.Title));
						Assert.Equal(caption.Text, header.Text);
						header.DataContext = null;
						Assert.Null(header.GetBindingExpression(TextBlock.TextProperty));
						Assert.Equal(string.Empty, header.Text);
						header.DataContext = picker;
						Assert.Equal(picker.Title, header.Text);
						header.Text = caption.Text;
					}

					Assert.Equal(caption.Text, header.Text);
					picker.Title = "Updated title";
					picker.NotifyPropertyChanged(nameof(IPicker.Title));
					Assert.Equal(caption.Text, header.Text);

					header.DataContext = null;
					Assert.Equal(caption.Text, header.Text);
					header.DataContext = picker;

					var unloaded = header.OnUnloadedAsync();
					host.Child = null;
					await unloaded;
					picker.Title = "Title changed while unloaded";
					picker.NotifyPropertyChanged(nameof(IPicker.Title));
					var loaded = header.OnLoadedAsync();
					host.Child = header;
					await loaded;

					Assert.Equal(caption.Text, header.Text);
					if (overrideKind != "EqualLocal")
					{
						caption.Text = "Updated caption";
						Assert.NotNull(header.GetBindingExpression(TextBlock.TextProperty));
						Assert.Equal(caption.Text, header.Text);
					}
				}, MauiContext);
			});
		}

		[Theory]
		[InlineData(true)]
		[InlineData(false)]
		public async Task HeaderPreservesEqualNativeSpacingOverride(bool updateBeforeClearing)
		{
			await InvokeOnMainThreadAsync(async () =>
			{
				var template = Assert.IsType<UI.Xaml.DataTemplate>(UI.Xaml.Application.Current.Resources["ComboBoxHeader"]);
				var header = Assert.IsType<TextBlock>(template.LoadContent());
				var picker = new NotifyingPickerStub { CharacterSpacing = 2 };
				header.DataContext = picker;

				await AssertionExtensions.AttachAndRun(new Border { Child = header }, () =>
				{
					var initialSpacing = picker.CharacterSpacing.ToEm();
					Assert.Equal(initialSpacing, header.CharacterSpacing);

					header.DataContext = null;
					Assert.Same(UI.Xaml.DependencyProperty.UnsetValue, header.ReadLocalValue(TextBlock.CharacterSpacingProperty));
					header.DataContext = picker;
					Assert.Equal(initialSpacing, header.CharacterSpacing);
					header.CharacterSpacing = initialSpacing;
					Assert.Null(header.GetBindingExpression(TextBlock.CharacterSpacingProperty));

					if (updateBeforeClearing)
					{
						picker.CharacterSpacing = 4;
						picker.NotifyPropertyChanged(nameof(IPicker.CharacterSpacing));
						Assert.Equal(initialSpacing, header.CharacterSpacing);
					}

					header.DataContext = null;
					Assert.Equal(initialSpacing, header.CharacterSpacing);

					picker.CharacterSpacing = 6;
					header.DataContext = picker;
					Assert.Equal(initialSpacing, header.CharacterSpacing);
					picker.CharacterSpacing = 8;
					picker.NotifyPropertyChanged(nameof(IPicker.CharacterSpacing));
					Assert.Equal(initialSpacing, header.CharacterSpacing);
					return Task.CompletedTask;
				}, MauiContext);
			});
		}

		[Fact]
		public async Task HeaderTracksCustomPickerWithoutWinRTBindingMetadata()
		{
			var picker = new NotifyingPickerStub
			{
				Title = "Initial title",
				TitleColor = Colors.Red,
				CharacterSpacing = 2
			};

			await AttachAndRun(picker, async handler =>
			{
				TextBlock FindHeader() => handler.PlatformView.GetChildren<TextBlock>()
					.FirstOrDefault(header => ReferenceEquals(MauiComboBoxHeader.GetPicker(header), picker));

				await AssertEventually(() => FindHeader() is { IsLoaded: true }, message: "Picker header should be loaded.");
				var header = FindHeader();
				Assert.Equal(picker.Title, header.Text);
				Assert.Equal(picker.CharacterSpacing.ToEm(), header.CharacterSpacing);
				Assert.Equal(Colors.Red.ToWindowsColor(), Assert.IsType<SolidColorBrush>(header.Foreground).Color);

				AssertionExtensions.InvokeStaleObserverUnload(typeof(MauiComboBoxHeader), header);
				picker.TitleColor = Colors.Blue;
				picker.NotifyPropertyChanged(nameof(IPicker.TitleColor));
				Assert.Equal(Colors.Blue.ToWindowsColor(), Assert.IsType<SolidColorBrush>(header.Foreground).Color);
				Assert.Equal(picker.Title, header.Text);

				const double spacing = 4;
				await Task.Run(() =>
				{
					picker.CharacterSpacing = spacing;
					picker.NotifyPropertyChanged(nameof(IPicker.CharacterSpacing));
				});
				await AssertEventually(() => header.CharacterSpacing == spacing.ToEm());
				Assert.Equal(picker.Title, header.Text);

				picker.Title = "Updated title";
				picker.NotifyPropertyChanged(nameof(IPicker.SelectedIndex));
				Assert.Equal("Initial title", header.Text);
				picker.NotifyPropertyChanged(nameof(IPicker.Title));
				Assert.Equal(picker.Title, header.Text);

				var replacement = new NotifyingPickerStub { Title = "Replacement", TitleColor = Colors.Green };
				MauiComboBoxHeader.SetPicker(header, replacement);
				picker.Title = "Old source";
				picker.NotifyPropertyChanged(nameof(IPicker.Title));
				Assert.Equal(replacement.Title, header.Text);

				replacement.Title = "Replacement updated";
				replacement.NotifyPropertyChanged(nameof(IPicker.Title));
				Assert.Equal(replacement.Title, header.Text);
			});
		}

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

		sealed partial class NotifyingPickerStub : PickerStub, INotifyPropertyChanged
		{
			public event PropertyChangedEventHandler PropertyChanged;

			public void NotifyPropertyChanged(string propertyName) =>
				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
		}
	}
}