using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading.Tasks;
using Android.Widget;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class PickerTests : ControlsHandlerTestBase
	{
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