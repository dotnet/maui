using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using UIKit;
using Xunit;
using static Microsoft.Maui.DeviceTests.AssertHelpers;

namespace Microsoft.Maui.DeviceTests
{
	public partial class PickerTests : ControlsHandlerTestBase
	{
		// UIKit can visibly present the menu before its animation completion raises Opened.
		const int MenuPresentationTimeout = 5000;

#if MACCATALYST
		[Fact]
		public Task DefaultAlertUnfocusRaisesClosedBeforeUnfocused() => InvokeOnMainThreadAsync(async () =>
		{
			var picker = new Picker { ItemsSource = new[] { "One" } };
			var notifications = new List<string>();
			bool? openWhenUnfocused = null;
			picker.Closed += (_, _) => notifications.Add(nameof(Picker.Closed));
			picker.Unfocused += (_, _) =>
			{
				openWhenUnfocused = picker.IsOpen;
				notifications.Add(nameof(Picker.Unfocused));
			};

			var handler = CreateHandler<PickerHandler>(picker);
			try
			{
				var field = handler.PlatformView;
				await field.AttachAndRun(async () =>
				{
					var presenter = field.Window.RootViewController;
					while (presenter.PresentedViewController is { } presented)
						presenter = presented;

					picker.Focus();
					await AssertHelpers.AssertEventually(() =>
						picker.IsOpen && picker.IsFocused && presenter.PresentedViewController is UIAlertController);

					picker.Unfocus();
					await AssertHelpers.AssertEventually(() => !picker.IsOpen && !picker.IsFocused &&
						presenter.PresentedViewController is null);

					Assert.Equal(new[] { nameof(Picker.Closed), nameof(Picker.Unfocused) }, notifications);
					Assert.False(openWhenUnfocused);
				});
			}
			finally
			{
				((IElementHandler)handler).DisconnectHandler();
			}
		});
#endif

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task OpenMenuCanDisconnect(bool changeMode) => InvokeOnMainThreadAsync(async () =>
		{
			if (!OperatingSystem.IsIOSVersionAtLeast(17, 4) && !OperatingSystem.IsMacCatalystVersionAtLeast(17, 4))
				return;

			var picker = new Picker { PresentationMode = PickerPresentationMode.Menu, ItemsSource = new[] { "One" }, IsOpen = changeMode };
			IViewHandler handler = CreateHandler<PickerHandler>(picker);
			var field = (UIView)handler.PlatformView;
			// Give UIKit a menu anchor before the pending open runs on attachment.
			field.Frame = new CGRect(20, 20, 160, 44);
			try
			{
				await field.AttachAndRun(async () =>
				{
					var button = Assert.Single(field.Subviews.OfType<UIButton>());
					if (!changeMode)
						picker.IsOpen = true;
					await AssertHelpers.AssertEventually(() => button.Held && picker.IsFocused && picker.IsOpen,
						timeout: MenuPresentationTimeout, message: "The Picker menu did not finish opening after attachment.");
					if (changeMode)
					{
						picker.Closed += (_, _) => handler.DisconnectHandler();
						picker.PresentationMode = PickerPresentationMode.Default;
					}
					else
					{
						handler.DisconnectHandler();
					}
					Assert.Null(handler.PlatformView);
					Assert.False(picker.IsOpen);
					Assert.False(picker.IsFocused);
				});
			}
			finally
			{
				handler.DisconnectHandler();
			}
		});

		[Fact]
		public Task MenuReflectsAccessibleTreeMembership() => InvokeOnMainThreadAsync(() =>
		{
			var picker = new Picker { PresentationMode = PickerPresentationMode.Menu, ItemsSource = new[] { "One" } };
			AutomationProperties.SetIsInAccessibleTree(picker, false);
			var handler = CreateHandler<PickerHandler>(picker);
			try
			{
				var field = handler.PlatformView;
				var button = Assert.Single(field.Subviews.OfType<UIButton>());
				Assert.False(button.IsAccessibilityElement);
				AutomationProperties.SetIsInAccessibleTree(picker, true);
				Assert.True(button.IsAccessibilityElement);
				Assert.False(field.IsAccessibilityElement);
				AutomationProperties.SetIsInAccessibleTree(picker, false);
				picker.PresentationMode = PickerPresentationMode.Default;
				Assert.False(field.IsAccessibilityElement);
			}
			finally
			{
				((IElementHandler)handler).DisconnectHandler();
			}
		});

		[Fact]
		public Task DefaultFocusHonorsFocusChangeRequested() => InvokeOnMainThreadAsync(() =>
		{
			var picker = new Picker();
			var called = false;
#pragma warning disable CS0618 // The legacy callback must continue to work in Default mode.
			picker.FocusChangeRequested += (_, args) =>
			{
				called = true;
				args.Result = true;
			};
#pragma warning restore CS0618

			var handler = CreateHandler<PickerHandler>(picker);
			try
			{
				Assert.True(picker.Focus());
				Assert.True(called);
			}
			finally
			{
				((IElementHandler)handler).DisconnectHandler();
			}
		});

		[Fact]
		public Task MenuReflectsHeadingChanges() => InvokeOnMainThreadAsync(() =>
		{
			var picker = new Picker { PresentationMode = PickerPresentationMode.Menu, ItemsSource = new[] { "One" } };
			var handler = CreateHandler<PickerHandler>(picker);
			try
			{
				var button = Assert.Single(handler.PlatformView.Subviews.OfType<UIButton>());
				var originalTraits = button.AccessibilityTraits;
				SemanticProperties.SetHeadingLevel(picker, SemanticHeadingLevel.Level1);
				Assert.Equal(originalTraits | UIAccessibilityTrait.Header, button.AccessibilityTraits);
				SemanticProperties.SetHeadingLevel(picker, SemanticHeadingLevel.None);
				Assert.Equal(originalTraits, button.AccessibilityTraits);
			}
			finally
			{
				((IElementHandler)handler).DisconnectHandler();
			}
		});

		[Fact]
		public Task MenuCanUnfocusFromOpened() => InvokeOnMainThreadAsync(async () =>
		{
			if (!OperatingSystem.IsIOSVersionAtLeast(17, 4) && !OperatingSystem.IsMacCatalystVersionAtLeast(17, 4))
				return;

			var picker = new Picker { PresentationMode = PickerPresentationMode.Menu, ItemsSource = new[] { "One", "Two" } };
			bool? focusedWhenOpened = null;
			picker.Opened += (_, _) =>
			{
				focusedWhenOpened = picker.IsFocused;
				picker.Unfocus();
			};

			var handler = CreateHandler<PickerHandler>(picker);
			handler.PlatformView.Frame = new CGRect(20, 20, 160, 44);
			try
			{
				await handler.PlatformView.AttachAndRun(async () =>
				{
					var button = Assert.Single(handler.PlatformView.Subviews.OfType<UIButton>());
					button.PerformPrimaryAction();
					await AssertHelpers.AssertEventually(() => focusedWhenOpened.HasValue && !picker.IsOpen,
						timeout: MenuPresentationTimeout, message: "The Picker menu did not open and close from the Opened callback.");
#if MACCATALYST
					await AssertHelpers.AssertEventually(() => !button.Held,
						message: "The native Picker button still holds the menu after Unfocus from Opened.");
#endif
					Assert.True(focusedWhenOpened == true);
					Assert.False(picker.IsFocused);
				});
			}
			finally
			{
				((IElementHandler)handler).DisconnectHandler();
			}
		});
		[Fact]
		public Task ApplePickerEnabledMappingUsesConfiguredParent() => InvokeOnMainThreadAsync(() =>
		{
			var picker = new Picker { Items = { "One" }, SelectedIndex = 0 };
			var handler = CreateHandler<PickerHandler>(picker);
			var mapper = Assert.IsAssignableFrom<PropertyMapper>(PickerHandler.Mapper);
			var oldChain = mapper.Chained;
			var parent = new PropertyMapper<IView, PickerHandler>(ViewHandler.ViewMapper)
			{
				[nameof(IView.IsEnabled)] = (h, v) =>
				{
					ViewHandler.ViewMapper.UpdateProperty(h, v, nameof(IView.IsEnabled));
					h.PlatformView.Alpha = v.IsEnabled ? 1f : 0.5f;
				},
			};
			try
			{
				mapper.Chained = [parent];
				picker.IsEnabled = false;
				Assert.Equal(0.5f, (float)handler.PlatformView.Alpha);
				Assert.False(handler.PlatformView.Enabled);

				picker.IsClearButtonVisible = true;
				picker.IsEnabled = true;
				Assert.Equal(1f, (float)handler.PlatformView.Alpha);
				Assert.True(handler.PlatformView.Enabled);
				Assert.Equal(UITextFieldViewMode.Always, handler.PlatformView.ClearButtonMode);
			}
			finally
			{
				mapper.Chained = oldChain;
				((IElementHandler)handler).DisconnectHandler();
			}
		});

		[Fact]
		public Task ClearButtonPreservesCustomNativeModeAndVeto() => InvokeOnMainThreadAsync(() =>
		{
			var picker = new Picker { Items = { "One" }, SelectedIndex = 0 };
			var handler = new CustomClearModePickerHandler();
			handler.SetMauiContext(MauiContext);
			handler.SetVirtualView(picker);
			var native = handler.PlatformView;

			Assert.Equal(UITextFieldViewMode.WhileEditing, native.ClearButtonMode);
			Assert.False(native.ShouldClear(native));
			Assert.Equal(0, picker.SelectedIndex);
			picker.IsClearButtonVisible = true;
			Assert.Equal(UITextFieldViewMode.Always, native.ClearButtonMode);
			Assert.False(native.ShouldClear(native));
			Assert.Equal(-1, picker.SelectedIndex);
			picker.SelectedIndex = 0;
			picker.IsClearButtonVisible = false;
			Assert.Equal(UITextFieldViewMode.WhileEditing, native.ClearButtonMode);
			Assert.False(native.ShouldClear(native));
			Assert.Equal(0, picker.SelectedIndex);

			picker.IsClearButtonVisible = true;
			((IElementHandler)handler).DisconnectHandler();
			Assert.Equal(UITextFieldViewMode.WhileEditing, native.ClearButtonMode);
			Assert.False(native.ShouldClear(native));
			Assert.Equal(0, picker.SelectedIndex);
		});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task StaleClearCallbackDoesNotClearSelection(bool reconnect) => InvokeOnMainThreadAsync(() =>
		{
			var picker = new Picker { Items = { "One" }, SelectedIndex = 0 };
			var replacement = new Picker { Items = { "Two" }, SelectedIndex = 0, IsClearButtonVisible = true };
			IElementHandler handler = new ReusingPlatformPickerHandler();
			handler.SetMauiContext(MauiContext);
			handler.SetVirtualView(picker);
			var native = (MauiPicker)handler.PlatformView;

			try
			{
				native.ShouldClear += Disconnect;
				picker.IsClearButtonVisible = true;

				Assert.False(native.ShouldClear(native));
				Assert.Equal(0, picker.SelectedIndex);
				Assert.Equal(0, replacement.SelectedIndex);
				if (reconnect)
				{
					Assert.Same(replacement, handler.VirtualView);
					Assert.Same(native, handler.PlatformView);
				}
				else
					Assert.Null(handler.VirtualView);
			}
			finally
			{
				native.ShouldClear -= Disconnect;
				handler.DisconnectHandler();
			}

			bool Disconnect(UITextField field)
			{
				handler.DisconnectHandler();
				if (reconnect)
					handler.SetVirtualView(replacement);
				return false;
			}
		});

		sealed class ReusingPlatformPickerHandler : PickerHandler
		{
			MauiPicker _field;

			protected override MauiPicker CreatePlatformView() => _field ??= base.CreatePlatformView();
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public Task ClearButtonPreservesLaterNativeMode(bool refresh, bool disconnect) => InvokeOnMainThreadAsync(() =>
		{
			var picker = new Picker { Items = { "One", "Two" }, SelectedIndex = 0 };
			IElementHandler handler = CreateHandler<PickerHandler>(picker);
			try
			{
				var native = (MauiPicker)handler.PlatformView;
				native.ClearButtonMode = UITextFieldViewMode.Never;
				picker.IsClearButtonVisible = true;
				Assert.Equal(UITextFieldViewMode.Always, native.ClearButtonMode);

				native.ClearButtonMode = UITextFieldViewMode.WhileEditing;
				if (refresh)
				{
					picker.SelectedIndex = 1;
					Assert.Equal(UITextFieldViewMode.Always, native.ClearButtonMode);
				}

				if (disconnect)
					handler.DisconnectHandler();
				else
					picker.IsClearButtonVisible = false;

				Assert.Equal(UITextFieldViewMode.WhileEditing, native.ClearButtonMode);
			}
			finally
			{
				handler.DisconnectHandler();
			}
		});

		sealed class CustomClearModePickerHandler : PickerHandler
		{
			protected override MauiPicker CreatePlatformView()
			{
				var native = base.CreatePlatformView();
				native.ClearButtonMode = UITextFieldViewMode.WhileEditing;
				native.ShouldClear = static _ => false;
				return native;
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task ClearButtonRestoresNativeImagesAndTint(bool disconnect) => InvokeOnMainThreadAsync(() =>
		{
			var picker = new Picker { Items = { "One", "Two" }, SelectedIndex = 0 };
			var handler = CreateHandler<PickerHandler>(picker);
			var native = handler.PlatformView;
			native.ClearButtonMode = UITextFieldViewMode.Always;
			var button = GetNativeClearButton(native);
			var normal = Assert.IsAssignableFrom<UIImage>(UIImage.GetSystemImage("xmark.circle"));
			var highlighted = Assert.IsAssignableFrom<UIImage>(UIImage.GetSystemImage("xmark.circle.fill"));
			button.SetImage(normal, UIControlState.Normal);
			button.SetImage(highlighted, UIControlState.Highlighted);
			button.TintColor = UIColor.Blue;

			picker.TextColor = Colors.Red;
			picker.IsClearButtonVisible = true;
			Assert.NotEqual(normal.Handle, button.ImageForState(UIControlState.Normal)?.Handle);
			Assert.NotEqual(highlighted.Handle, button.ImageForState(UIControlState.Highlighted)?.Handle);

			if (disconnect)
				((IElementHandler)handler).DisconnectHandler();
			else
				picker.IsClearButtonVisible = false;

			Assert.Equal(normal.Handle, button.ImageForState(UIControlState.Normal)?.Handle);
			Assert.Equal(highlighted.Handle, button.ImageForState(UIControlState.Highlighted)?.Handle);
			Assert.Equal(UIColor.Blue, button.TintColor);
		});

		[Fact]
		public Task ClearButtonReusesImageUntilTheColorOrSourceChanges() => InvokeOnMainThreadAsync(() =>
		{
			var picker = new Picker { Items = { "One", "Two" }, SelectedIndex = 0, IsClearButtonVisible = true, TextColor = Colors.Red };
			var handler = CreateHandler<PickerHandler>(picker);
			var button = GetNativeClearButton(handler.PlatformView);
			button.SetImage(UIImage.GetSystemImage("xmark.circle.fill"), UIControlState.Highlighted);
			picker.SelectedIndex = 1;
			var first = Assert.IsAssignableFrom<UIImage>(button.ImageForState(UIControlState.Normal));

			picker.SelectedIndex = 0;
			Assert.Equal(first.Handle, button.ImageForState(UIControlState.Normal)?.Handle);

			picker.TextColor = Colors.Green;
			var second = Assert.IsAssignableFrom<UIImage>(button.ImageForState(UIControlState.Normal));
			Assert.NotEqual(first.Handle, second.Handle);

			button.SetImage(UIImage.GetSystemImage("xmark.square.fill"), UIControlState.Highlighted);
			picker.SelectedIndex = 1;
			Assert.NotEqual(second.Handle, button.ImageForState(UIControlState.Normal)?.Handle);
		});

		static UIButton GetNativeClearButton(MauiPicker native)
		{
			using var key = new NSString("clearButton");
			return Assert.IsAssignableFrom<UIButton>(native.ValueForKey(key));
		}

		[Fact]
		public async Task DisconnectedHandlerDoesNotRetainClearedPicker()
		{
			var (handler, picker) = await InvokeOnMainThreadAsync(DisconnectClearedPicker);
			await AssertionExtensions.WaitForGC(picker);
			GC.KeepAlive(handler);
		}

		[MethodImpl(MethodImplOptions.NoInlining)]
		(PickerHandler, WeakReference) DisconnectClearedPicker()
		{
			var picker = new Picker { Items = { "One" }, SelectedIndex = 0, IsClearButtonVisible = true };
			var handler = CreateHandler<PickerHandler>(picker);
			var native = handler.PlatformView;
			Assert.False(native.ShouldClear(native));
			Assert.Equal(-1, picker.SelectedIndex);
			IElementHandler elementHandler = handler;
			elementHandler.DisconnectHandler();
			Assert.Null(elementHandler.VirtualView);
			return (handler, new WeakReference(picker));
		}

		[Fact]
		public async Task ClearButtonVisibilityTracksSelection()
		{
			var picker = new Picker
			{
				Items = { "One", "Two" },
				SelectedIndex = 1
			};
			var handler = await CreateHandlerAsync<PickerHandler>(picker);
			await InvokeOnMainThreadAsync(() =>
			{
				var platformPicker = handler.PlatformView;
				Assert.Equal(UITextFieldViewMode.Never, platformPicker.ClearButtonMode);
				picker.IsClearButtonVisible = true;
				Assert.Equal(UITextFieldViewMode.Always, platformPicker.ClearButtonMode);

				Assert.False(platformPicker.ShouldClear(platformPicker));

				Assert.Equal(-1, picker.SelectedIndex);
				Assert.Null(picker.SelectedItem);
				Assert.True(string.IsNullOrEmpty(platformPicker.Text));
				Assert.Equal(UITextFieldViewMode.Never, platformPicker.ClearButtonMode);

				picker.SelectedIndex = 0;
				Assert.Equal(UITextFieldViewMode.Always, platformPicker.ClearButtonMode);
				picker.IsClearButtonVisible = false;
				Assert.Equal(UITextFieldViewMode.Never, platformPicker.ClearButtonMode);
				Assert.Equal(0, picker.SelectedIndex);
			});
		}

		[Theory]
		[InlineData(PickerPresentationMode.Default)]
		[InlineData(PickerPresentationMode.Menu)]
		public async Task EmptyDisplaySelectionHasHittableClearButton(PickerPresentationMode presentation)
		{
			var picker = new Picker { Items = { string.Empty, "Two" }, HeightRequest = 44, SelectedIndex = 0 };
			await CreateHandlerAndAddToWindow<PickerHandler>(picker, handler =>
			{
				var native = handler.PlatformView;
				using var originalRightView = new UIView(new CoreGraphics.CGRect(0, 0, 20, 20));
				native.RightView = originalRightView;
				native.RightViewMode = UITextFieldViewMode.WhileEditing;
				picker.IsClearButtonVisible = true;
				AssertClearTarget();
				picker.PresentationMode = presentation;

				Assert.True(string.IsNullOrEmpty(native.Text));
				var button = AssertClearTarget();
				Assert.False(string.IsNullOrWhiteSpace(button.AccessibilityLabel));
				Assert.Equal(UITextFieldViewMode.Always, native.RightViewMode);
				if (presentation == PickerPresentationMode.Menu)
				{
					var menu = Assert.Single(native.Subviews.OfType<UIButton>(), view => view.ShowsMenuAsPrimaryAction);
					var fieldCenter = new CoreGraphics.CGPoint(native.Bounds.GetMidX(), native.Bounds.GetMidY());
					Assert.True(native.HitTest(fieldCenter, null)?.IsDescendantOfView(menu) == true);
				}

				button.SendActionForControlEvents(UIControlEvent.TouchUpInside);
				Assert.Equal(-1, picker.SelectedIndex);
				Assert.Null(picker.SelectedItem);
				Assert.Same(originalRightView, native.RightView);
				Assert.Equal(UITextFieldViewMode.WhileEditing, native.RightViewMode);

				picker.SelectedIndex = 1;
				Assert.Equal(UITextFieldViewMode.Always, native.ClearButtonMode);
				Assert.Same(originalRightView, native.RightView);
				if (presentation == PickerPresentationMode.Menu)
				{
					Assert.Equal("Two", native.Text);
					native.LayoutIfNeeded();
					AssertHitsClearButton(GetNativeClearButton(native));
				}
				picker.PresentationMode = PickerPresentationMode.Default;
				picker.SelectedIndex = 0;
				AssertClearTarget();
				native.RightViewMode = UITextFieldViewMode.Never;
				picker.IsClearButtonVisible = false;
				Assert.Same(originalRightView, native.RightView);
				Assert.Equal(UITextFieldViewMode.Never, native.RightViewMode);
				native.RightView = null;
				return Task.CompletedTask;

				UIButton AssertClearTarget()
				{
					native.LayoutIfNeeded();
					var target = Assert.IsAssignableFrom<UIButton>(native.RightView);
					AssertHitsClearButton(target);
					return target;
				}

				void AssertHitsClearButton(UIButton target)
				{
					var center = target.ConvertPointToView(new CGPoint(target.Bounds.GetMidX(), target.Bounds.GetMidY()), native);
					Assert.True(native.HitTest(center, null)?.IsDescendantOfView(target) == true);
				}
			});
		}

#if !MACCATALYST
		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task ClearWhileOpenIsNotRecommittedUntilAnItemIsChosen(bool chooseAgain, bool immediately)
		{
			var picker = new Picker
			{
				Items = { "One", "Two" },
				SelectedIndex = 1,
				IsClearButtonVisible = true
			};
			Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific.Picker.SetUpdateMode(picker,
				immediately ? Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific.UpdateMode.Immediately
					: Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific.UpdateMode.WhenFinished);
			_ = await CreateHandlerAsync<PickerHandler>(picker);

			await CreateHandlerAndAddToWindow<PickerHandler>(picker, async handler =>
			{
				picker.IsOpen = true;
				await AssertEventually(() => picker.IsOpen && handler.PlatformView.IsFirstResponder);
				try
				{
					var native = handler.PlatformView;
					Assert.False(native.ShouldClear(native));
					Assert.True(picker.IsOpen);
					Assert.True(native.IsFirstResponder);
					Assert.Equal(-1, picker.SelectedIndex);
					var wheel = native.UIPickerView;
					var source = Assert.IsType<PickerSource>(wheel.Model);
					Assert.Equal(-1, source.SelectedIndex);

					if (chooseAgain)
						source.Selected(wheel, 0, 0);

					var accessory = Assert.IsType<MauiDoneAccessoryView>(native.InputAccessoryView);
					accessory.SendDoneClicked();
					Assert.Equal(chooseAgain ? 0 : -1, picker.SelectedIndex);
					Assert.Equal(chooseAgain ? "One" : null, picker.SelectedItem);
				}
				finally
				{
					picker.IsOpen = false;
				}
			});
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task DoneSelectsFirstItemAfterReopeningClearedPicker(bool immediately)
		{
			var selection = new PickerSelection { SelectedIndex = 1, SelectedItem = "Two" };
			var picker = new Picker { Items = { "One", "Two" }, IsClearButtonVisible = true };
			picker.SetBinding(Picker.SelectedIndexProperty,
				new Binding(nameof(PickerSelection.SelectedIndex), BindingMode.TwoWay, source: selection));
			picker.SetBinding(Picker.SelectedItemProperty,
				new Binding(nameof(PickerSelection.SelectedItem), BindingMode.TwoWay, source: selection));
			Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific.Picker.SetUpdateMode(picker,
				immediately ? Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific.UpdateMode.Immediately
					: Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific.UpdateMode.WhenFinished);

			await CreateHandlerAndAddToWindow<PickerHandler>(picker, async handler =>
			{
				var native = handler.PlatformView;
				try
				{
					picker.IsOpen = true;
					await AssertEventually(() => picker.IsOpen && native.IsFirstResponder);
					Assert.Equal(1, picker.SelectedIndex);
					Assert.False(native.ShouldClear(native));
					Assert.True(picker.IsOpen);
					Assert.True(native.IsFirstResponder);
					var accessory = Assert.IsType<MauiDoneAccessoryView>(native.InputAccessoryView);
					accessory.SendDoneClicked();
					await AssertEventually(() => !picker.IsOpen && !native.IsFirstResponder);
					AssertSelection(-1, null);

					picker.IsOpen = true;
					await AssertEventually(() => picker.IsOpen && native.IsFirstResponder);
					AssertSelection(-1, null);
					accessory.SendDoneClicked();
					await AssertEventually(() => !picker.IsOpen && !native.IsFirstResponder);
					AssertSelection(0, "One");
				}
				finally
				{
					picker.IsOpen = false;
				}
			});

			void AssertSelection(int index, string item)
			{
				Assert.Equal(index, picker.SelectedIndex);
				Assert.Equal(item, picker.SelectedItem);
				Assert.Equal(index, selection.SelectedIndex);
				Assert.Equal(item, selection.SelectedItem);
			}
		}

		[Fact]
		public async Task DoneStillSelectsFirstItemWhenSelectionHasNotBeenCleared()
		{
			var picker = new Picker { Items = { "One", "Two" }, IsClearButtonVisible = true };
			_ = await CreateHandlerAsync<PickerHandler>(picker);
			await CreateHandlerAndAddToWindow<PickerHandler>(picker, async handler =>
			{
				picker.IsOpen = true;
				await AssertEventually(() => handler.PlatformView.IsFirstResponder);
				try
				{
					var accessory = Assert.IsType<MauiDoneAccessoryView>(handler.PlatformView.InputAccessoryView);
					accessory.SendDoneClicked();
					Assert.Equal(0, picker.SelectedIndex);
					Assert.Equal("One", picker.SelectedItem);
				}
				finally
				{
					picker.IsOpen = false;
				}
			});
		}

		[Fact]
		public Task DoneSelectsFirstItemWhenReusingHandlerFromClearedPicker() => InvokeOnMainThreadAsync(() =>
		{
			var cleared = new Picker { Items = { "One" }, SelectedIndex = 0, IsClearButtonVisible = true };
			var replacement = new Picker { Items = { "Two" }, IsClearButtonVisible = true };
			var handler = CreateHandler<PickerHandler>(cleared);
			var native = handler.PlatformView;
			Assert.False(native.ShouldClear(native));
			Assert.Equal(-1, cleared.SelectedIndex);

			handler.SetVirtualView(replacement);
			Assert.Same(native, handler.PlatformView);
			Assert.IsType<MauiDoneAccessoryView>(native.InputAccessoryView).SendDoneClicked();
			Assert.Equal(0, replacement.SelectedIndex);
			Assert.Equal("Two", replacement.SelectedItem);
			Assert.Equal(-1, cleared.SelectedIndex);
		});

		[Fact]
		public async Task DoneSelectsFirstItemAfterClearButtonIsDisabled()
		{
			var picker = new Picker
			{
				Items = { "One", "Two" },
				SelectedIndex = 1,
				IsClearButtonVisible = true
			};
			_ = await CreateHandlerAsync<PickerHandler>(picker);

			await CreateHandlerAndAddToWindow<PickerHandler>(picker, async handler =>
			{
				Assert.False(handler.PlatformView.ShouldClear(handler.PlatformView));
				Assert.Equal(-1, picker.SelectedIndex);

				picker.IsClearButtonVisible = false;
				picker.IsOpen = true;
				await AssertEventually(() => handler.PlatformView.IsFirstResponder);
				try
				{
					var accessory = Assert.IsType<MauiDoneAccessoryView>(handler.PlatformView.InputAccessoryView);
					accessory.SendDoneClicked();
					Assert.Equal(0, picker.SelectedIndex);
					Assert.Equal("One", picker.SelectedItem);
				}
				finally
				{
					picker.IsOpen = false;
				}
			});
		}

#else
		[Fact]
		public async Task ExternalIndexDoesNotReplacePendingMacCatalystWheelSelectionByDefault()
		{
			var picker = new Picker { Items = { "One", "Two", "Three" }, SelectedIndex = 0 };
			_ = await CreateHandlerAsync<PickerHandler>(picker);
			await CreateHandlerAndAddToWindow<PickerHandler>(picker, async handler =>
			{
				picker.IsOpen = true;
				try
				{
					await AssertEventually(() => CurrentController(handler.PlatformView.Window?.RootViewController) is UIAlertController);
					var dialog = Assert.IsAssignableFrom<UIAlertController>(
						CurrentController(handler.PlatformView.Window?.RootViewController));
					var wheel = Assert.Single(dialog.View.Subviews.OfType<UIPickerView>());
					var source = Assert.IsType<PickerSource>(wheel.Model);
					wheel.Select(1, 0, false);
					source.Selected(wheel, 1, 0);

					picker.SelectedIndex = 2;

					Assert.Equal(2, picker.SelectedIndex);
					Assert.Equal(1, source.SelectedIndex);
					Assert.Equal(1, (int)wheel.SelectedRowInComponent(0));

					handler.FinishDefaultPickerSelection(dialog, picker, handler.PlatformView);
					await dialog.DismissViewControllerAsync(false);

					Assert.Equal(1, picker.SelectedIndex);
					Assert.Equal("Two", picker.SelectedItem);
					Assert.False(picker.IsOpen);
				}
				finally
				{
					handler.Invoke(nameof(IView.Unfocus), null);
					await AssertEventually(() => !picker.IsOpen);
				}
			});
		}

		[Fact]
		public async Task ClearAndReselectInMacCatalystDialogCommitsBoundSelection()
		{
			var selection = new PickerSelection { SelectedIndex = 0, SelectedItem = "One" };
			var picker = new Picker
			{
				Items = { "One", "Two", "Three" },
				IsClearButtonVisible = true
			};
			picker.SetBinding(Picker.SelectedIndexProperty,
				new Binding(nameof(PickerSelection.SelectedIndex), BindingMode.TwoWay, source: selection));
			picker.SetBinding(Picker.SelectedItemProperty,
				new Binding(nameof(PickerSelection.SelectedItem), BindingMode.TwoWay, source: selection));
			_ = await CreateHandlerAsync<PickerHandler>(picker);
			await CreateHandlerAndAddToWindow<PickerHandler>(picker, async handler =>
			{
				picker.IsOpen = true;
				UIAlertController dialog = null;
				try
				{
					await AssertEventually(() => CurrentController(handler.PlatformView.Window?.RootViewController) is UIAlertController);
					dialog = Assert.IsAssignableFrom<UIAlertController>(
						CurrentController(handler.PlatformView.Window?.RootViewController));
					var clear = Assert.Single(dialog.View.Subviews.OfType<UIButton>(),
						view => view.AccessibilityIdentifier == "PickerClearButton");
					Assert.False(clear.Hidden);
					clear.SendActionForControlEvents(UIControlEvent.TouchUpInside);
					Assert.Equal(-1, picker.SelectedIndex);
					Assert.Equal(-1, selection.SelectedIndex);
					Assert.Null(selection.SelectedItem);
					Assert.True(picker.IsOpen);

					var wheel = Assert.Single(dialog.View.Subviews.OfType<UIPickerView>());
					wheel.Select(2, 0, false);
					Assert.IsType<PickerSource>(wheel.Model).Selected(wheel, 2, 0);
					handler.FinishDefaultPickerSelection(dialog, picker, handler.PlatformView);

					Assert.False(picker.IsOpen);
					Assert.Equal(2, picker.SelectedIndex);
					Assert.Equal("Three", picker.SelectedItem);
					Assert.Equal(2, selection.SelectedIndex);
					Assert.Equal("Three", selection.SelectedItem);
				}
				finally
				{
					if (picker.IsOpen)
						handler.Invoke(nameof(IView.Unfocus), null);
					else if (dialog?.PresentingViewController is not null)
						await dialog.DismissViewControllerAsync(false);
					await AssertEventually(() => !picker.IsOpen);
				}
			});
		}

		[Fact]
		public async Task ClearButtonKeepsMacCatalystDialogOpenAndDoneSelectsFirstItemOnlyAfterReopening()
		{
			var picker = new Picker
			{
				Items = { "One", "Two" },
				SelectedIndex = 1,
				IsClearButtonVisible = true
			};
			_ = await CreateHandlerAsync<PickerHandler>(picker);
			await CreateHandlerAndAddToWindow<PickerHandler>(picker, async handler =>
			{
				picker.IsOpen = true;
				UIAlertController dialog = null;
				try
				{
					await AssertEventually(() => CurrentController(handler.PlatformView.Window?.RootViewController) is UIAlertController);
					dialog = Assert.IsAssignableFrom<UIAlertController>(
						CurrentController(handler.PlatformView.Window?.RootViewController));
					var button = Assert.Single(dialog.View.Subviews.OfType<UIButton>(),
						view => view.AccessibilityIdentifier == "PickerClearButton");
					Assert.False(button.Hidden);
					button.SendActionForControlEvents(UIControlEvent.TouchUpInside);

					Assert.Equal(-1, picker.SelectedIndex);
					Assert.Null(picker.SelectedItem);
					Assert.True(picker.IsOpen);
					Assert.False(dialog.IsBeingDismissed);
					Assert.True(button.Hidden);
					var wheel = Assert.Single(dialog.View.Subviews.OfType<UIPickerView>());
					Assert.Equal(-1, Assert.IsType<PickerSource>(wheel.Model).SelectedIndex);

					handler.FinishDefaultPickerSelection(dialog, picker, handler.PlatformView);
					await dialog.DismissViewControllerAsync(false);
					await AssertEventually(() => !picker.IsOpen &&
						CurrentController(handler.PlatformView.Window?.RootViewController) is not UIAlertController);
					Assert.Equal(-1, picker.SelectedIndex);
					Assert.Null(picker.SelectedItem);

					picker.IsOpen = true;
					await AssertEventually(() => picker.IsOpen &&
						CurrentController(handler.PlatformView.Window?.RootViewController) is UIAlertController);
					var reopened = Assert.IsAssignableFrom<UIAlertController>(
						CurrentController(handler.PlatformView.Window?.RootViewController));
					Assert.NotSame(dialog, reopened);
					dialog = reopened;
					Assert.Equal(-1, picker.SelectedIndex);
					handler.FinishDefaultPickerSelection(dialog, picker, handler.PlatformView);
					await dialog.DismissViewControllerAsync(false);
					Assert.False(picker.IsOpen);
					Assert.Equal(0, picker.SelectedIndex);
					Assert.Equal("One", picker.SelectedItem);
				}
				finally
				{
					if (picker.IsOpen)
						handler.Invoke(nameof(IView.Unfocus), null);
					else if (dialog?.PresentingViewController is not null)
						await dialog.DismissViewControllerAsync(false);
					await AssertEventually(() => !picker.IsOpen);
				}
			});
		}

		static UIViewController CurrentController(UIViewController controller)
		{
			while (controller?.PresentedViewController is { } presented)
				controller = presented;
			return controller;
		}
#endif

		sealed class PickerSelection
		{
			public int SelectedIndex { get; set; }
			public object SelectedItem { get; set; }
		}

		protected Task<string> GetPlatformControlText(MauiPicker platformView)
		{
			return InvokeOnMainThreadAsync(() => platformView.Text);
		}

		MauiPicker GetPlatformPicker(PickerHandler pickerHandler) =>
			pickerHandler.PlatformView;

		Task<float> GetPlatformOpacity(PickerHandler pickerHandler)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var nativeView = GetPlatformPicker(pickerHandler);
				return (float)nativeView.Alpha;
			});
		}

	}
}