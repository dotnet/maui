using System;
using System.Linq;
using System.Threading.Tasks;
using CoreGraphics;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using ObjCRuntime;
using UIKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class PickerHandlerTests
	{
#if !MACCATALYST
		[Fact]
		public Task DoneRestoresClearButtonForNonNotifyingPicker() => InvokeOnMainThreadAsync(async () =>
		{
			var picker = new ClearablePickerStub { Items = ["One", "Two"], SelectedIndex = 1 };
			var handler = CreateHandler(picker);
			var field = handler.PlatformView;
			try
			{
				await field.AttachAndRun(async () =>
				{
					picker.IsOpen = true;
					handler.UpdateValue(nameof(IPicker.IsOpen));
					await AssertHelpers.AssertEventually(() => field.IsFirstResponder);

					Assert.False(field.ShouldClear(field));
					Assert.Equal(-1, picker.SelectedIndex);
					Assert.Equal(UITextFieldViewMode.Never, field.ClearButtonMode);

					var wheel = field.UIPickerView;
					Assert.IsType<PickerSource>(wheel.Model).Selected(wheel, 0, 0);
					Assert.IsType<MauiDoneAccessoryView>(field.InputAccessoryView).SendDoneClicked();

					Assert.Equal(0, picker.SelectedIndex);
					Assert.Equal("One", field.Text);
					Assert.Equal(UITextFieldViewMode.Always, field.ClearButtonMode);
				});
			}
			finally
			{
				((IElementHandler)handler).DisconnectHandler();
			}
		});
#endif

		[Fact]
		public Task NativeMenuReselectionRestoresClearButtonForNonNotifyingPicker() => InvokeOnMainThreadAsync(() =>
		{
			var picker = new ClearablePickerStub
			{
				Items = ["One", "Two"],
				SelectedIndex = 1,
				PresentationMode = PickerPresentationMode.Menu
			};
			var handler = CreateHandler(picker);
			var field = handler.PlatformView;
			try
			{
				Assert.Equal(UITextFieldViewMode.Always, field.ClearButtonMode);
				Assert.True(picker.ClearSelection());
				Assert.Equal(-1, picker.SelectedIndex);
				Assert.Equal(UITextFieldViewMode.Never, field.ClearButtonMode);

				handler.SelectMenuItem(0);

				Assert.Equal(0, picker.SelectedIndex);
				Assert.Equal("One", field.Text);
				Assert.Equal(UITextFieldViewMode.Always, field.ClearButtonMode);
			}
			finally
			{
				((IElementHandler)handler).DisconnectHandler();
			}
		});

		[Fact]
		public Task WrappedCommandMapperDoesNotRecurse() => InvokeOnMainThreadAsync(() =>
		{
			var original = PickerHandler.CommandMapper;
			PickerHandler.CommandMapper = new CommandMapper<IPicker, IPickerHandler>(original);
			PickerHandler handler = null;
			try
			{
				handler = CreateHandler(new PickerStub { Items = new[] { "One" } });
				handler.Invoke(nameof(IPicker.Focus), new FocusRequest());
				handler.Invoke(nameof(IPicker.Unfocus), null);
			}
			finally
			{
				PickerHandler.CommandMapper = original;
				((IElementHandler)handler)?.DisconnectHandler();
			}
		});

		[Fact]
		public Task DefaultEditingVetoSurvivesMenuRoundTrip() => InvokeOnMainThreadAsync(() =>
		{
			var picker = new PickerStub { Items = new[] { "One" } };
			var handler = new EditingVetoPickerHandler();
			handler.SetMauiContext(MauiContext);
			handler.SetVirtualView(picker);
			try
			{
				var field = handler.PlatformView;
				Assert.False(field.ShouldBeginEditing(field));
				picker.PresentationMode = PickerPresentationMode.Menu;
				handler.UpdateValue(nameof(IPicker.PresentationMode));
				picker.PresentationMode = PickerPresentationMode.Default;
				handler.UpdateValue(nameof(IPicker.PresentationMode));
				Assert.False(field.ShouldBeginEditing(field));
			}
			finally
			{
				((IElementHandler)handler).DisconnectHandler();
			}
		});

		sealed class EditingVetoPickerHandler : PickerHandler
		{
			protected override MauiPicker CreatePlatformView()
			{
				var field = base.CreatePlatformView();
				field.ShouldBeginEditing = _ => false;
				return field;
			}
		}

#if MACCATALYST
		[Fact]
		public Task AutoSizedRoundedPickerKeepsRoomForTextWithAnInputBorder() => InvokeOnMainThreadAsync(() =>
		{
			var picker = new BorderedPickerStub
			{
				Items = ["Selected item"],
				SelectedIndex = 0,
				Width = double.NaN,
				Height = double.NaN,
			};
			var handler = CreateHandler(picker);
			var native = handler.PlatformView;
			Assert.Equal(UITextBorderStyle.RoundedRect, native.BorderStyle);
			var nativeSize = handler.GetDesiredSize(250, double.PositiveInfinity);

			picker.CornerRadius = 8;
			picker.StrokeThickness = 6;
			handler.UpdateValue(nameof(IInputBorder.CornerRadius));
			handler.UpdateValue(nameof(IInputBorder.StrokeThickness));
			Assert.Equal(UITextBorderStyle.None, native.BorderStyle);

			var desired = handler.GetDesiredSize(250, double.PositiveInfinity);
			handler.PlatformArrange(new Rect(0, 0, desired.Width, desired.Height));
			native.LayoutIfNeeded();
			var textRect = native.TextRect(native.Bounds);
			Assert.Equal("Selected item", native.Text);
			Assert.True(desired.Height >= nativeSize.Height);
			Assert.True(textRect.Height >= native.Font.LineHeight - 1);
		});

		sealed class BorderedPickerStub : PickerStub, IPicker
		{
			public CornerRadius? CornerRadius { get; set; }

			public double? StrokeThickness { get; set; }
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task DefaultPresentationWithoutIsOpenStorage(bool switchMode) => InvokeOnMainThreadAsync(async () =>
		{
			var picker = new LegacyPickerStub { Items = new[] { "One" } };
			var handler = CreateHandler(picker);
			var field = handler.PlatformView;
			try
			{
				await field.AttachAndRun(async () =>
				{
					var presenter = field.Window.RootViewController;
					while (presenter.PresentedViewController is { } presented)
						presenter = presented;

					handler.Invoke(nameof(IPicker.Focus), new FocusRequest());
					if (switchMode)
					{
						picker.PresentationMode = PickerPresentationMode.Menu;
						handler.UpdateValue(nameof(IPicker.PresentationMode));
						await Task.Yield();
						Assert.Null(presenter.PresentedViewController);
					}
					else
					{
						await AssertHelpers.AssertEventually(() => presenter.PresentedViewController is UIAlertController);
						handler.Invoke(nameof(IPicker.Unfocus), null);
						await AssertHelpers.AssertEventually(() => presenter.PresentedViewController is null);
					}
				});
			}
			finally
			{
				((IElementHandler)handler).DisconnectHandler();
			}
		});

		sealed class LegacyPickerStub : PickerStub, IPicker
		{
			bool IPicker.IsOpen { get => false; set { } }
		}
#endif

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task MenuPresentationOpensAndDismissesWithoutChangingSelection(bool openWithFocus)
		{
			bool supportsProgrammaticOpen = OperatingSystem.IsIOSVersionAtLeast(17, 4) ||
				OperatingSystem.IsMacCatalystVersionAtLeast(17, 4);

			await InvokeOnMainThreadAsync(async () =>
			{
				var picker = new PickerStub
				{
					PresentationMode = PickerPresentationMode.Menu,
					Items = new[] { "One", "Two" },
					SelectedIndex = 1
				};
				var handler = CreateHandler(picker);
				// AttachAndRun lays out the wrapper, not the native menu anchor.
				handler.PlatformView.Frame = new CGRect(20, 20, 160, 44);
				try
				{
					await handler.PlatformView.AttachAndRun(async () =>
					{
						if (openWithFocus)
						{
							var request = new FocusRequest();
							handler.Invoke(nameof(IPicker.Focus), request);
							Assert.Equal(supportsProgrammaticOpen, request.Result);
						}
						else
						{
							picker.IsOpen = true;
							handler.UpdateValue(nameof(IPicker.IsOpen));
						}

						if (!supportsProgrammaticOpen)
						{
							Assert.False(picker.IsOpen);
							Assert.False(picker.IsFocused);
							return;
						}

						var button = Assert.Single(handler.PlatformView.Subviews.OfType<UIButton>());
						// UIKit can visibly present the menu before its animation completion publishes the Picker state.
						await AssertHelpers.AssertEventually(() => button.Held && picker.IsOpen && picker.IsFocused,
							timeout: 5000, message: "The native Picker menu did not finish opening.");
						handler.Invoke(nameof(IPicker.Unfocus), null);
						await AssertHelpers.AssertEventually(() => !picker.IsOpen,
							message: "The native Picker menu did not close on Unfocus.");
#if MACCATALYST
						await AssertHelpers.AssertEventually(() => !button.Held,
							message: "The native Picker button still holds the menu after Unfocus.");
#endif
						Assert.False(picker.IsFocused);
						Assert.Equal(1, picker.SelectedIndex);
					});
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		[Fact]
		public async Task MenuPresentationTracksItemsSelectionAndAccessibility()
		{
			await InvokeOnMainThreadAsync(() =>
			{
				var picker = new PickerStub
				{
					PresentationMode = PickerPresentationMode.Menu,
					Title = "Choose",
					Items = new[] { "One", "Two" },
					SelectedIndex = 1
				};
				var handler = CreateHandler(picker);
				try
				{
					var button = Assert.Single(handler.PlatformView.Subviews.OfType<UIButton>());
					Assert.True(button.ShowsMenuAsPrimaryAction);
					Assert.False(handler.PlatformView.IsAccessibilityElement);
					Assert.False(handler.PlatformView.ShouldBeginEditing(handler.PlatformView));
					Assert.Equal("Two", button.AccessibilityValue);
					Assert.Equal(UIMenuElementState.On, Assert.IsType<UIAction>(button.Menu.Children[1]).State);

					picker.AutomationId = "picker-menu";
					handler.UpdateValue(nameof(IView.AutomationId));
					Assert.Equal("picker-menu", button.AccessibilityIdentifier);

					picker.SelectedIndex = 0;
					handler.UpdateValue(nameof(IPicker.SelectedIndex));
					Assert.Equal("One", button.AccessibilityValue);
					Assert.Equal("One", handler.PlatformView.Text);
					Assert.Equal(UIMenuElementState.On, Assert.IsType<UIAction>(button.Menu.Children[0]).State);
					Assert.Equal(UIMenuElementState.Off, Assert.IsType<UIAction>(button.Menu.Children[1]).State);

					picker.Items = new[] { "Replacement" };
					handler.UpdateValue(nameof(IPicker.Items));
					Assert.Equal("Replacement", Assert.IsType<UIAction>(Assert.Single(button.Menu.Children)).Title);

					picker.IsEnabled = false;
					handler.UpdateValue(nameof(IPicker.IsEnabled));
					Assert.False(button.Enabled);

					picker.PresentationMode = PickerPresentationMode.Default;
					handler.UpdateValue(nameof(IPicker.PresentationMode));
					Assert.Empty(handler.PlatformView.Subviews.OfType<UIButton>());
					Assert.True(handler.PlatformView.IsAccessibilityElement);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});
		}

		[Fact(DisplayName = "Title Color Initializes Correctly")]
		public async Task TitleColorInitializesCorrectly()
		{
			var xplatTitleColor = Colors.CadetBlue;

			var picker = new PickerStub
			{
				Title = "Select an Item",
				TitleColor = xplatTitleColor
			};

			var expectedValue = xplatTitleColor.ToPlatform();

			var values = await GetValueAsync(picker, (handler) =>
			{
				return new
				{
					ViewValue = picker.TitleColor,
					PlatformViewValue = GetNativeTitleColor(handler)
				};
			});

			Assert.Equal(xplatTitleColor, values.ViewValue);
			Assert.Equal(expectedValue, values.PlatformViewValue);
		}

		[Fact(DisplayName = "Text Color Initializes Correctly")]
		public async Task TextColorInitializesCorrectly()
		{
			var xplatTitleColor = Colors.CadetBlue;

			var picker = new PickerStub
			{
				Title = "Select an Item",
				TextColor = xplatTitleColor,
				Items = new[] { "Item 1", "Item2", "Item3" },
				SelectedIndex = 1
			};

			var expectedValue = xplatTitleColor.ToPlatform();

			var values = await GetValueAsync(picker, (handler) =>
			{
				return new
				{
					ViewValue = picker.TextColor,
					PlatformViewValue = GetNativeTextColor(handler)
				};
			});

			Assert.Equal(xplatTitleColor, values.ViewValue);
			Assert.Equal(expectedValue, values.PlatformViewValue);
		}

		[Fact(DisplayName = "CharacterSpacing Initializes Correctly")]
		public async Task CharacterSpacingInitializesCorrectly()
		{
			const double xplatCharacterSpacing = 4;

			var picker = new PickerStub
			{
				Items = new[] { "Item 1", "Item 2", "Item 3" },
				SelectedIndex = 1,
				CharacterSpacing = xplatCharacterSpacing
			};

			var values = await GetValueAsync(picker, (handler) =>
			{
				return new
				{
					ViewValue = picker.CharacterSpacing,
					PlatformViewValue = GetNativeCharacterSpacing(handler)
				};
			});

			Assert.Equal(xplatCharacterSpacing, values.ViewValue);
			Assert.Equal(xplatCharacterSpacing, values.PlatformViewValue);
		}

		[Fact(DisplayName = "CharacterSpacing Maintained After SelectedIndex Change")]
		public async Task CharacterSpacingMaintainedAfterSelectedIndexChange()
		{
			const double xplatCharacterSpacing = 4;

			var picker = new PickerStub
			{
				Items = new[] { "Item 1", "Item 2", "Item 3" },
				SelectedIndex = 0,
				CharacterSpacing = xplatCharacterSpacing
			};

			await SetValueAsync(picker, 2, (handler, value) =>
			{
				handler.VirtualView.SelectedIndex = value;
				handler.UpdateValue(nameof(IPicker.SelectedIndex));
			});

			var nativeCharacterSpacing = await GetValueAsync(picker, (handler) =>
				GetNativeCharacterSpacing(handler));

			Assert.Equal(xplatCharacterSpacing, nativeCharacterSpacing);
		}

		double GetNativeCharacterSpacing(PickerHandler pickerHandler)
		{
			var mauiPicker = GetNativePicker(pickerHandler);
			return mauiPicker.AttributedText.GetCharacterSpacing();
		}

		[Fact(DisplayName = "RoundedRect Picker Focus Halo Uses RoundedRect Shape on MacCatalyst 26+")]
		public async Task RoundedRectPickerFocusHaloUsesRoundedRectShapeOnMacCatalyst26()
		{
			if (!OperatingSystem.IsMacCatalystVersionAtLeast(26))
				return;

			var picker = new PickerStub
			{
				Title = "Select an Item"
			};

			var values = await GetValueAsync(picker, handler =>
			{
				handler.PlatformArrange(new Rect(0, 0, 220, 44));
				var nativePicker = GetNativePicker(handler);
				nativePicker.LayoutSubviews();

				var focusEffect = nativePicker.FocusEffect;
				var expectedRounded = UIFocusHaloEffect.Create(UIBezierPath.FromRoundedRect(nativePicker.Bounds, 5f));
				var expectedCapsule = UIFocusHaloEffect.Create(UIBezierPath.FromRoundedRect(nativePicker.Bounds, nativePicker.Bounds.Height / 2));

				var matchesExpectedRoundedShape = focusEffect?.IsEqual(expectedRounded) ?? false;
				var matchesCapsuleShape = focusEffect?.IsEqual(expectedCapsule) ?? false;

				nativePicker.BorderStyle = UITextBorderStyle.None;
				nativePicker.LayoutSubviews();
				var clearsWhenNotRoundedRect = nativePicker.FocusEffect is null;

				nativePicker.BorderStyle = UITextBorderStyle.RoundedRect;
				nativePicker.LayoutSubviews();
				var restoresWhenRoundedRect = nativePicker.FocusEffect is not null;

				return new
				{
					BorderStyle = nativePicker.BorderStyle,
					HasFocusEffect = focusEffect is not null,
					MatchesExpectedRoundedShape = matchesExpectedRoundedShape,
					MatchesCapsuleShape = matchesCapsuleShape,
					ClearsWhenNotRoundedRect = clearsWhenNotRoundedRect,
					RestoresWhenRoundedRect = restoresWhenRoundedRect
				};
			});

			Assert.Equal(UITextBorderStyle.RoundedRect, values.BorderStyle);
			Assert.True(values.HasFocusEffect);
			Assert.True(values.ClearsWhenNotRoundedRect);
			Assert.True(values.RestoresWhenRoundedRect);
			Assert.True(values.MatchesExpectedRoundedShape);
			Assert.False(values.MatchesCapsuleShape);
		}

		MauiPicker GetNativePicker(PickerHandler pickerHandler) =>
			pickerHandler.PlatformView;

		string GetNativeTitle(PickerHandler pickerHandler) =>
			GetNativePicker(pickerHandler).Text;

		string GetNativeText(PickerHandler pickerHandler) =>
			 GetNativePicker(pickerHandler).Text;

		async Task ValidateNativeItemsSource(IPicker picker, int itemsCount)
		{
			var expected = await GetValueAsync(picker, handler =>
			{
				var pickerView = GetNativePicker(handler).UIPickerView;
				var model = (PickerSource)pickerView.Model;
				return model.GetRowsInComponent(pickerView, 0);
			});
			Assert.Equal(expected, itemsCount);
		}

		async Task ValidateNativeSelectedIndex(IPicker slider, int selectedIndex)
		{
			var expected = await GetValueAsync(slider, handler =>
			{
				var pickerView = GetNativePicker(handler).UIPickerView;
				var model = (PickerSource)pickerView.Model;
				return model.SelectedIndex;
			});
			Assert.Equal(expected, selectedIndex);
		}

		UITextAlignment GetNativeHorizontalTextAlignment(PickerHandler pickerHandler) =>
			GetNativePicker(pickerHandler).TextAlignment;

		UIColor GetNativeTitleColor(PickerHandler pickerHandler)
		{
			var mauiPicker = GetNativePicker(pickerHandler);
			return mauiPicker.AttributedPlaceholder.GetForegroundColor();
		}

		UIColor GetNativeTextColor(PickerHandler pickerHandler)
		{
			var mauiPicker = GetNativePicker(pickerHandler);
			return mauiPicker.TextColor;
		}

		UIControlContentVerticalAlignment GetNativeVerticalTextAlignment(PickerHandler pickerHandler) =>
			GetNativePicker(pickerHandler).VerticalAlignment;
	}
}