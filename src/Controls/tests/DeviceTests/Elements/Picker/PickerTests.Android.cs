using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading.Tasks;
using Android.Widget;
using Android.Content;
using Android.Graphics.Drawables;
using Android.Views;
using AndroidX.AppCompat.Widget;
using AndroidX.Core.View;
using AndroidX.Core.View.Accessibility;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Xunit;
using AView = Android.Views.View;

namespace Microsoft.Maui.DeviceTests
{
	public partial class PickerTests : ControlsHandlerTestBase
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task AndroidClearButtonManagerIsCreatedOnlyAfterOptIn(bool material) => InvokeOnMainThreadAsync(() =>
		{
			var picker = new Picker { Items = { "One" }, SelectedIndex = 0 };
			var handler = material ? (IViewHandler)CreateHandler<PickerHandler2>(picker) : CreateHandler<PickerHandler>(picker);
			try
			{
				PickerClearButtonManager GetManager() => handler.PlatformView switch
				{
					MauiPicker legacy => legacy.ClearButtonManager,
					MauiMaterialPickerTextInputLayout materialView => materialView.Picker.ClearButtonManager,
					_ => throw new InvalidOperationException("Unexpected Picker platform view.")
				};

				Assert.Null(GetManager());
				picker.IsClearButtonVisible = true;
				Assert.NotNull(GetManager());
				picker.IsClearButtonVisible = false;
				Assert.Null(GetManager());
			}
			finally
			{
				handler.DisconnectHandler();
			}
		});

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public Task ClearButtonPreservesLaterNativeDrawables(bool material, bool disconnect) => InvokeOnMainThreadAsync(() =>
		{
			using var originalEnd = new ColorDrawable();
			using var customStart = new ColorDrawable();
			using var customTop = new ColorDrawable();
			using var customEnd = new ColorDrawable();
			using var customBottom = new ColorDrawable();
			originalEnd.SetBounds(0, 0, 4, 4);
			customStart.SetBounds(0, 0, 4, 4);
			customTop.SetBounds(0, 0, 4, 4);
			customEnd.SetBounds(0, 0, 4, 4);
			customBottom.SetBounds(0, 0, 4, 4);

			var picker = new Picker { Items = { "One", "Two" }, SelectedIndex = 0 };
			var handler = material ? (IViewHandler)CreateHandler<PickerHandler2>(picker) : CreateHandler<PickerHandler>(picker);
			try
			{
				var field = handler.PlatformView switch
				{
					MauiPicker legacy => (AppCompatEditText)legacy,
					MauiMaterialPickerTextInputLayout materialView => materialView.Picker,
					_ => throw new InvalidOperationException("Unexpected Picker platform view.")
				};

				var drawables = field.GetCompoundDrawablesRelative();
				field.SetCompoundDrawablesRelative(drawables[0], drawables[1], originalEnd, drawables[3]);
				picker.IsClearButtonVisible = true;
				var clearEnd = field.GetCompoundDrawablesRelative()[2];
				Assert.NotNull(clearEnd);
				Assert.NotSame(originalEnd, clearEnd);

				field.SetCompoundDrawablesRelative(customStart, customTop, clearEnd, customBottom);
				picker.SelectedIndex = 1;
				AssertDrawables(clearEnd);

				picker.IsClearButtonVisible = false;
				AssertDrawables(originalEnd);
				picker.IsClearButtonVisible = true;

				field.SetCompoundDrawablesRelative(customStart, customTop, customEnd, customBottom);
				var manager = field is MauiPicker legacyField
					? legacyField.ClearButtonManager
					: ((MauiMaterialPicker)field).ClearButtonManager;
				Assert.NotNull(manager);
				field.Layout(0, 0, 400, 100);
				var endX = field.LayoutDirection == LayoutDirection.Rtl ? 1 : field.Width - 1;
				using var down = MotionEvent.Obtain(0, 0, MotionEventActions.Down, endX, field.Height / 2, 0);
				using var up = MotionEvent.Obtain(0, 0, MotionEventActions.Up, endX, field.Height / 2, 0);
				Assert.False(manager.DispatchClearTouch(down));
				Assert.False(manager.DispatchClearTouch(up));
				Assert.Equal(1, picker.SelectedIndex);

				picker.SelectedIndex = 0;
				AssertDrawables(customEnd);
				if (disconnect)
					handler.DisconnectHandler();
				else
					picker.IsClearButtonVisible = false;

				AssertDrawables(customEnd);

				void AssertDrawables(Drawable end)
				{
					var current = field.GetCompoundDrawablesRelative();
					Assert.Same(customStart, current[0]);
					Assert.Same(customTop, current[1]);
					Assert.Same(end, current[2]);
					Assert.Same(customBottom, current[3]);
				}
			}
			finally
			{
				handler.DisconnectHandler();
			}
		});

		[Fact]
		public Task MaterialPickerEnabledMappingUsesConfiguredParent()
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
				handlers.AddHandler<Picker, PickerHandler2>()));
			var picker = new Picker { Items = { "One" }, SelectedIndex = 0 };
			return CreateHandlerAndAddToWindow<PickerHandler2>(picker, handler =>
			{
				var mapper = PickerHandler2.Mapper;
				var oldChain = mapper.Chained;
				var parent = new PropertyMapper<IView, PickerHandler2>(ViewHandler.ViewMapper)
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
					Assert.Equal(0.5f, handler.PlatformView.Alpha);

					var platformPicker = handler.PlatformView.Picker;
					var context = platformPicker.Context!;
					var label = context.GetString(context.Resources!.GetIdentifier("maui_picker_clear_selection", "string", context.PackageName));
					picker.IsClearButtonVisible = true;
					using var disabledInfo = AccessibilityNodeInfoCompat.Wrap(platformPicker.CreateAccessibilityNodeInfo());
					Assert.DoesNotContain(disabledInfo.ActionList, action => action.Label?.ToString() == label);
					picker.IsEnabled = true;
					Assert.Equal(1f, handler.PlatformView.Alpha);
					using var enabledInfo = AccessibilityNodeInfoCompat.Wrap(platformPicker.CreateAccessibilityNodeInfo());
					Assert.Contains(enabledInfo.ActionList, action => action.Label?.ToString() == label);
				}
				finally
				{
					mapper.Chained = oldChain;
				}
			});
		}

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public Task MenuItemsRefreshPreservesInitialOpenAndAllowsDisconnect(bool material, bool disconnectOnClose) => InvokeOnMainThreadAsync(async () =>
		{
			var picker = new Picker { PresentationMode = PickerPresentationMode.Menu, ItemsSource = new[] { "One", "Two" }, IsOpen = true };
			var handler = material ? (IViewHandler)CreateHandler<PickerHandler2>(picker) : CreateHandler<PickerHandler>(picker);
			try
			{
				await ((global::Android.Views.View)handler.PlatformView).AttachAndRun(async () =>
				{
					await AssertHelpers.AssertEventually(() => picker.IsFocused && picker.IsOpen);
					if (disconnectOnClose)
						picker.Closed += (_, _) => handler.DisconnectHandler();

					picker.ItemsSource = new[] { "Three" };
					Assert.False(picker.IsOpen);
					if (disconnectOnClose)
						Assert.Null(handler.PlatformView);
				});
			}
			finally
			{
				handler.DisconnectHandler();
			}
		});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task MenuCanUnfocusFromOpened(bool material) => InvokeOnMainThreadAsync(async () =>
		{
			var picker = new Picker { PresentationMode = PickerPresentationMode.Menu, ItemsSource = new[] { "One", "Two" } };
			int openedCount = 0;
			bool? focusedWhenOpened = null;
			picker.Opened += (_, _) =>
			{
				if (++openedCount != 1)
					return;

				focusedWhenOpened = picker.IsFocused;
				picker.Unfocus();
			};

			var handler = material ? (IViewHandler)CreateHandler<PickerHandler2>(picker) : CreateHandler<PickerHandler>(picker);
			try
			{
				var platform = (global::Android.Views.View)handler.PlatformView;
				await platform.AttachAndRun(async () =>
				{
					var anchor = platform is MauiMaterialPickerTextInputLayout materialPicker ? materialPicker.Picker : platform;
					Assert.True(anchor.CallOnClick());
					await AssertHelpers.AssertEventually(() => focusedWhenOpened.HasValue && !picker.IsOpen);
					Assert.Equal(1, openedCount);
					Assert.True(focusedWhenOpened == true);
					Assert.False(picker.IsFocused);
				});
			}
			finally
			{
				handler.DisconnectHandler();
			}
		});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task MenuCanCloseFromOpenedAndReopenFromClosed(bool material) => InvokeOnMainThreadAsync(async () =>
		{
			var picker = new Picker { PresentationMode = PickerPresentationMode.Menu, ItemsSource = new[] { "One", "Two" } };
			int openedCount = 0;
			int closedCount = 0;
			int unfocusedCount = 0;
			picker.Opened += (_, _) =>
			{
				if (++openedCount == 1)
					picker.IsOpen = false;
			};
			picker.Closed += (_, _) =>
			{
				if (++closedCount == 1)
					picker.IsOpen = true;
			};
			picker.Unfocused += (_, _) => unfocusedCount++;

			var handler = material ? (IViewHandler)CreateHandler<PickerHandler2>(picker) : CreateHandler<PickerHandler>(picker);
			bool IsNativeMenuShowing() => handler is PickerHandler2 materialHandler
				? materialHandler.IsMenuPopupShowing
				: ((PickerHandler)handler).IsMenuPopupShowing;

			try
			{
				var platform = (global::Android.Views.View)handler.PlatformView;
				await platform.AttachAndRun(async () =>
				{
					var anchor = platform is MauiMaterialPickerTextInputLayout materialPicker ? materialPicker.Picker : platform;
					Assert.True(anchor.CallOnClick());
					await AssertHelpers.AssertEventually(() => openedCount >= 2 && picker.IsOpen && IsNativeMenuShowing(),
						message: "The Picker menu did not reopen with a live native popup.");
					Assert.Equal(2, openedCount);
					Assert.Equal(1, closedCount);
					Assert.Equal(1, unfocusedCount);
					Assert.True(picker.IsFocused);

					picker.IsOpen = false;
					await AssertHelpers.AssertEventually(() => !IsNativeMenuShowing() && !picker.IsFocused,
						message: "The reopened native Picker menu did not dismiss.");
				});
			}
			finally
			{
				handler.DisconnectHandler();
			}
		});

		[Theory]
		[InlineData(false, false)]
		[InlineData(false, true)]
		[InlineData(true, false)]
		[InlineData(true, true)]
		public async Task ClearButtonClearsWithoutOpeningPicker(bool material, bool rtl)
		{
			RegisterClearButtonTestHandler(material);

			var picker = new Picker
			{
				Items = { "One", "Two" },
				SelectedIndex = 1,
				IsClearButtonVisible = true
			};

			if (material)
			{
				await CreateHandlerAndAddToWindow<PickerHandler2>(picker,
					handler => AssertClearButton(picker, handler.PlatformView.Picker, rtl));
			}
			else
			{
				await CreateHandlerAndAddToWindow<PickerHandler>(picker,
					handler => AssertClearButton(picker, handler.PlatformView, rtl));
			}
		}

		static async Task AssertClearButton(Picker picker, AppCompatEditText platformPicker, bool rtl)
		{
			platformPicker.LayoutDirection = rtl ? LayoutDirection.Rtl : LayoutDirection.Ltr;
			platformPicker.Layout(0, 0, 400, 100);
			Assert.NotNull(platformPicker.GetCompoundDrawablesRelative()[2]);
			var x = rtl ? 1 : platformPicker.Width - 1;
			// Add after attachment to exercise the listener order from the regression.
			picker.GestureRecognizers.Add(new PointerGestureRecognizer());
			var opened = 0;
			picker.Opened += (_, _) => opened++;
			long downTime = 0;

			SendTouch(MotionEventActions.Down, x);
			SendTouch(MotionEventActions.Cancel, x);
			Assert.Equal(1, picker.SelectedIndex);
			SendTouch(MotionEventActions.Down, x);
			// Leave the native view and return before UP: neither a clear nor a click
			// should be produced, even though DOWN and UP have identical coordinates.
			SendTouch(MotionEventActions.Move, x, -platformPicker.Height);
			SendTouch(MotionEventActions.Up, x);
			Assert.Equal(1, picker.SelectedIndex);

			SendTap(x);
			Assert.Equal(-1, picker.SelectedIndex);
			Assert.Null(picker.SelectedItem);
			Assert.False(picker.IsOpen);
			Assert.Null(platformPicker.GetCompoundDrawablesRelative()[2]);

			picker.SelectedIndex = 0;
			Assert.NotNull(platformPicker.GetCompoundDrawablesRelative()[2]);
			try
			{
				SendTap(platformPicker.Width / 2);
				await AssertHelpers.AssertEventually(() => picker.IsOpen);
				Assert.Equal(1, opened);
				Assert.Equal(0, picker.SelectedIndex);
				picker.IsOpen = false;
				await AssertHelpers.AssertEventually(() => !picker.IsOpen);

				picker.GestureRecognizers.Clear();
				picker.IsClearButtonVisible = false;
				Assert.Null(platformPicker.GetCompoundDrawablesRelative()[2]);
				SendTap(platformPicker.Width / 2);
				await AssertHelpers.AssertEventually(() => picker.IsOpen);
				Assert.Equal(2, opened);
				Assert.Equal(0, picker.SelectedIndex);
			}
			finally
			{
				picker.IsOpen = false;
			}

			void SendTap(float touchX)
			{
				SendTouch(MotionEventActions.Down, touchX);
				SendTouch(MotionEventActions.Up, touchX);
			}

			void SendTouch(MotionEventActions action, float touchX, float touchY = 50)
			{
				var now = global::Android.OS.SystemClock.UptimeMillis();
				if (action == MotionEventActions.Down)
					downTime = now;
				using var motion = MotionEvent.Obtain(downTime, now, action, touchX, touchY, 0);
				platformPicker.DispatchTouchEvent(motion);
			}
		}

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task AndroidClearButtonDoesNotRetintOnSelectionOnlyChange(bool material) => InvokeOnMainThreadAsync(() =>
		{
			var picker = new Picker { Items = { "One", "Two" }, SelectedIndex = 0, IsClearButtonVisible = true };
			IViewHandler handler = material ? CreateHandler<PickerHandler2>(picker) : CreateHandler<PickerHandler>(picker);
			try
			{
				var field = handler is PickerHandler2 materialHandler
					? (AppCompatEditText)materialHandler.PlatformView.Picker
					: ((PickerHandler)handler).PlatformView;
				var drawable = field.GetCompoundDrawablesRelative()[2];
				Assert.NotNull(drawable);
				using var filter = new global::Android.Graphics.PorterDuffColorFilter(
					global::Android.Graphics.Color.Magenta, global::Android.Graphics.PorterDuff.Mode.SrcIn);
				drawable.SetColorFilter(filter);
				Assert.Same(filter, drawable.ColorFilter);

				picker.SelectedIndex = 1;

				Assert.Equal("Two", field.Text);
				Assert.Same(filter, drawable.ColorFilter);

				handler.UpdateValue(nameof(IPickerClearButton.IsClearButtonVisible));
				Assert.NotSame(filter, drawable.ColorFilter);

				drawable.SetColorFilter(filter);
				handler.UpdateValue(nameof(IPicker.TextColor));
				Assert.NotSame(filter, drawable.ColorFilter);

				drawable.SetColorFilter(filter);
				picker.TextColor = Colors.Red;
				Assert.NotSame(filter, drawable.ColorFilter);
			}
			finally
			{
				handler.DisconnectHandler();
			}
		});

		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public async Task ClearButtonIsExposedAsAccessibilityAction(bool material)
		{
			RegisterClearButtonTestHandler(material);

			var picker = new Picker { Items = { "One", "Two" }, SelectedIndex = 1, IsClearButtonVisible = true };
			if (material)
			{
				await CreateHandlerAndAddToWindow<PickerHandler2>(picker,
					handler => VerifyAction(picker, handler.PlatformView.Picker));
			}
			else
			{
				await CreateHandlerAndAddToWindow<PickerHandler>(picker,
					handler => VerifyAction(picker, handler.PlatformView));
			}

			static Task VerifyAction(Picker picker, AppCompatEditText platformPicker)
			{
				var context = platformPicker.Context!;
				var label = context.GetString(context.Resources!.GetIdentifier("maui_picker_clear_selection", "string", context.PackageName));
				var actionId = FindClearAction(platformPicker, label);
				Assert.NotEqual(AView.NoId, actionId);
				Assert.True(PerformAction(platformPicker, actionId));
				Assert.Equal(-1, picker.SelectedIndex);
				Assert.Null(picker.SelectedItem);
				Assert.False(picker.IsOpen);
				Assert.Equal(AView.NoId, FindClearAction(platformPicker, label));

				picker.SelectedIndex = 0;
				actionId = FindClearAction(platformPicker, label);
				Assert.NotEqual(AView.NoId, actionId);
				picker.IsEnabled = false;
				Assert.Equal(AView.NoId, FindClearAction(platformPicker, label));
				Assert.False(PerformAction(platformPicker, actionId));
				picker.IsEnabled = true;
				picker.IsClearButtonVisible = false;
				Assert.Equal(AView.NoId, FindClearAction(platformPicker, label));
				Assert.Equal(0, picker.SelectedIndex);
				return Task.CompletedTask;
			}

			static bool PerformAction(AppCompatEditText platformPicker, int actionId) =>
#pragma warning disable CS0618 // Invoke the advertised action through the native accessibility delegate bridge.
				ViewCompat.PerformAccessibilityAction(platformPicker, actionId, null);
#pragma warning restore CS0618

			static int FindClearAction(AppCompatEditText platformPicker, string label)
			{
				using var info = AccessibilityNodeInfoCompat.Wrap(platformPicker.CreateAccessibilityNodeInfo());
				foreach (var action in info.ActionList)
				{
					if (action.Label?.ToString() == label)
						return action.Id;
				}
				return AView.NoId;
			}
		}

		void RegisterClearButtonTestHandler(bool material) =>
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				if (material)
					handlers.AddHandler<Picker, PickerHandler2>();
				else
					handlers.AddHandler<Picker, PickerHandler>();
			}));

		[Theory]
		[InlineData(false, false)]
		[InlineData(true, false)]
		[InlineData(false, true)]
		[InlineData(true, true)]
		public async Task ClearButtonKeepsAndroidDialogOpenAndClearsCheckedRow(bool material, bool enableAfterOpening)
		{
			EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			{
				if (material)
					handlers.AddHandler<Picker, PickerHandler2>();
				else
					handlers.AddHandler<Picker, ClearablePickerHandler>();
			}));

			var picker = new Picker
			{
				Items = { "One", "Two" },
				SelectedIndex = 1,
				IsClearButtonVisible = !enableAfterOpening
			};
			if (material)
				await CreateHandlerAndAddToWindow<PickerHandler2>(picker, handler => VerifyDialog(() => handler.PickerDialog));
			else
				await CreateHandlerAndAddToWindow<ClearablePickerHandler>(picker, handler => VerifyDialog(() => handler.Dialog));

			Task VerifyDialog(Func<AndroidX.AppCompat.App.AlertDialog> getDialog)
			{
				picker.IsOpen = true;
				try
				{
					var dialog = getDialog();
					Assert.NotNull(dialog);
					var clearButton = dialog.GetButton((int)DialogButtonType.Neutral);
					if (enableAfterOpening)
					{
						Assert.Equal(ViewStates.Gone, clearButton.Visibility);
						picker.IsClearButtonVisible = true;
					}
					Assert.Equal(ViewStates.Visible, clearButton.Visibility);
					picker.SelectedIndex = 0;
					Assert.Equal(0, dialog.ListView.CheckedItemPosition);
					clearButton.PerformClick();

					Assert.Equal(-1, picker.SelectedIndex);
					Assert.Null(picker.SelectedItem);
					Assert.True(picker.IsOpen);
					Assert.True(dialog.IsShowing);
					Assert.Equal(-1, dialog.ListView.CheckedItemPosition);
					Assert.Equal(ViewStates.Gone, clearButton.Visibility);

					picker.SelectedIndex = 0;
					Assert.Equal(ViewStates.Visible, clearButton.Visibility);
					Assert.Equal(0, dialog.ListView.CheckedItemPosition);
					picker.IsClearButtonVisible = false;
					Assert.Equal(ViewStates.Gone, clearButton.Visibility);
					picker.IsClearButtonVisible = true;
					Assert.Equal(ViewStates.Visible, clearButton.Visibility);
					clearButton.PerformClick();
					Assert.Equal(-1, picker.SelectedIndex);
					Assert.True(dialog.IsShowing);
				}
				finally
				{
					picker.IsOpen = false;
				}
				return Task.CompletedTask;
			}
		}

		class ClearablePickerHandler : PickerHandler
		{
			public ClearablePickerHandler() { }

			public AndroidX.AppCompat.App.AlertDialog Dialog => _dialog;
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

		[Fact]
		[Description("The ScaleX property of a Picker should match with native ScaleX")]
		public async Task ScaleXConsistent()
		{
			var picker = new Picker() { ScaleX = 0.45f };
			var expected = picker.ScaleX;
			var handler = await CreateHandlerAsync<PickerHandler>(picker);
			var platformScaleX = await InvokeOnMainThreadAsync(() => handler.PlatformView.ScaleX);
			Assert.Equal(expected, platformScaleX);
		}

		[Fact]
		[Description("The ScaleY property of a Picker should match with native ScaleY")]
		public async Task ScaleYConsistent()
		{
			var picker = new Picker() { ScaleY = 1.23f };
			var expected = picker.ScaleY;
			var handler = await CreateHandlerAsync<PickerHandler>(picker);
			var platformScaleY = await InvokeOnMainThreadAsync(() => handler.PlatformView.ScaleY);
			Assert.Equal(expected, platformScaleY);
		}

		[Fact]
		[Description("The Scale property of a Picker should match with native Scale")]
		public async Task ScaleConsistent()
		{
			var picker = new Picker() { Scale = 2.0f };
			var expected = picker.Scale;
			var handler = await CreateHandlerAsync<PickerHandler>(picker);
			var platformScaleX = await InvokeOnMainThreadAsync(() => handler.PlatformView.ScaleX);
			var platformScaleY = await InvokeOnMainThreadAsync(() => handler.PlatformView.ScaleY);
			Assert.Equal(expected, platformScaleX);
			Assert.Equal(expected, platformScaleY);
		}

		[Fact]
		[Description("The RotationX property of a Picker should match with native RotationX")]
		public async Task RotationXConsistent()
		{
			var picker = new Picker() { RotationX = 33.0 };
			var expected = picker.RotationX;
			var handler = await CreateHandlerAsync<PickerHandler>(picker);
			var platformRotationX = await InvokeOnMainThreadAsync(() => handler.PlatformView.RotationX);
			Assert.Equal(expected, platformRotationX);
		}

		[Fact]
		[Description("The RotationY property of a Picker should match with native RotationY")]
		public async Task RotationYConsistent()
		{
			var picker = new Picker() { RotationY = 87.0 };
			var expected = picker.RotationY;
			var handler = await CreateHandlerAsync<PickerHandler>(picker);
			var platformRotationY = await InvokeOnMainThreadAsync(() => handler.PlatformView.RotationY);
			Assert.Equal(expected, platformRotationY);
		}

		[Fact]
		[Description("The Rotation property of a Picker should match with native Rotation")]
		public async Task RotationConsistent()
		{
			var picker = new Picker() { Rotation = 23.0 };
			var expected = picker.Rotation;
			var handler = await CreateHandlerAsync<PickerHandler>(picker);
			var platformRotation = await InvokeOnMainThreadAsync(() => handler.PlatformView.Rotation);
			Assert.Equal(expected, platformRotation);
		}
	}
}