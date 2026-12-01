using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using UIKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class PickerTests : ControlsHandlerTestBase
	{
		[Theory]
		[InlineData(false)]
		[InlineData(true)]
		public Task OpenMenuCanDisconnect(bool changeMode) => InvokeOnMainThreadAsync(async () =>
		{
			if (!OperatingSystem.IsIOSVersionAtLeast(17, 4) && !OperatingSystem.IsMacCatalystVersionAtLeast(17, 4))
				return;

			var picker = new Picker { PresentationMode = PickerPresentationMode.Menu, ItemsSource = new[] { "One" }, IsOpen = true };
			IViewHandler handler = CreateHandler<PickerHandler>(picker);
			try
			{
				await ((UIView)handler.PlatformView).AttachAndRun(async () =>
				{
					await AssertHelpers.AssertEventually(() => picker.IsFocused && picker.IsOpen);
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
			try
			{
				await handler.PlatformView.AttachAndRun(async () =>
				{
					var button = Assert.Single(handler.PlatformView.Subviews.OfType<UIButton>());
					button.PerformPrimaryAction();
					await AssertHelpers.AssertEventually(() => focusedWhenOpened.HasValue && !picker.IsOpen);
					Assert.True(focusedWhenOpened == true);
					Assert.False(picker.IsFocused);
				});
			}
			finally
			{
				((IElementHandler)handler).DisconnectHandler();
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

	}
}