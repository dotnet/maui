using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using UIKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	[Category(TestCategory.CheckBox)]
	public class TriStateCheckboxAppleTests : ControlsHandlerTestBase
	{
		class StateHolder
		{
			public bool? State { get; set; } = false;
		}

		[Fact]
		public Task FactoryViewActivationCyclesStateAndWritesBackBinding() =>
			InvokeOnMainThreadAsync(() =>
			{
				var source = new StateHolder();
				var checkbox = new TriStateCheckbox { BindingContext = source };
				checkbox.SetBinding(TriStateCheckbox.IsCheckedProperty, nameof(StateHolder.State));
				var values = new List<bool?>();
				int executions = 0;
				checkbox.Command = new Command(() => executions++);
				checkbox.CheckedChanged += (_, e) => values.Add(e.Value);
				using var native = new MauiCheckBox();
				var handler = CreateFactoryHandler(checkbox, native);

				try
				{
					Assert.Same(native, handler.PlatformView);
					foreach (bool? state in new bool?[] { true, null, false })
					{
						native.SendActionForControlEvents(UIControlEvent.TouchUpInside);
						Assert.Equal(state, checkbox.IsChecked);
						Assert.Equal(state, source.State);
					}
					checkbox.IsEnabled = false;
					native.SendActionForControlEvents(UIControlEvent.TouchUpInside);
					Assert.False(checkbox.IsChecked);
					Assert.False(source.State);
					Assert.Equal(new bool?[] { true, null, false }, values);
					Assert.Equal(3, executions);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}

				native.Enabled = true;
				native.SendActionForControlEvents(UIControlEvent.TouchUpInside);
				Assert.True(native.IsChecked);
				Assert.False(checkbox.IsChecked);
				Assert.Equal(3, executions);
			});

		[Fact]
		public Task MixedFactoryViewCanBeReusedByBooleanCheckBox() =>
			InvokeOnMainThreadAsync(() =>
			{
				using var native = new MauiCheckBox();
				var triState = CreateFactoryHandler(new TriStateCheckbox { IsChecked = null }, native);
				try
				{
					Assert.Equal("mixed", native.AccessibilityValue);
				}
				finally
				{
					((IElementHandler)triState).DisconnectHandler();
				}

				var originalFactory = CheckBoxHandler.PlatformViewFactory;
				CheckBoxHandler.PlatformViewFactory = _ => native;
				var checkbox = new CheckBox();
				CheckBoxHandler handler;
				try
				{
					handler = CreateHandler<CheckBoxHandler>(checkbox);
				}
				finally
				{
					CheckBoxHandler.PlatformViewFactory = originalFactory;
				}

				try
				{
					Assert.Same(native, handler.PlatformView);
					Assert.Equal("0", native.AccessibilityValue);
					native.SendActionForControlEvents(UIControlEvent.TouchUpInside);
					Assert.True(checkbox.IsChecked);
					Assert.Equal("1", native.AccessibilityValue);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		[Fact]
		public Task ClearingManagedColorRestoresFactoryViewTint() =>
			InvokeOnMainThreadAsync(() =>
			{
				using var native = new MauiCheckBox { CheckBoxTintColor = Colors.Red };
				var checkbox = new TriStateCheckbox();
				var handler = CreateFactoryHandler(checkbox, native);
				try
				{
					Assert.Equal(Colors.Red, native.CheckBoxTintColor);
					checkbox.Color = Colors.Blue;
					Assert.Equal(Colors.Blue, native.CheckBoxTintColor);
					checkbox.Color = null;
					Assert.Equal(Colors.Red, native.CheckBoxTintColor);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		TriStateCheckboxHandler CreateFactoryHandler(TriStateCheckbox checkbox, MauiCheckBox native)
		{
			var originalFactory = TriStateCheckboxHandler.PlatformViewFactory;
			TriStateCheckboxHandler.PlatformViewFactory = _ => native;
			try
			{
				return CreateHandler<TriStateCheckboxHandler>(checkbox);
			}
			finally
			{
				TriStateCheckboxHandler.PlatformViewFactory = originalFactory;
			}
		}

		[Fact]
		public Task NativeAccessibilityDistinguishesMixedFromBothBooleanStates() =>
			InvokeOnMainThreadAsync(() =>
			{
				var checkbox = new TriStateCheckbox { IsChecked = null };
				var handler = CreateHandler<TriStateCheckboxHandler>(checkbox);
				try
				{
					var native = handler.PlatformView;
					Assert.Equal("mixed", native.AccessibilityValue);
					checkbox.IsChecked = true;
					Assert.Equal("1", native.AccessibilityValue);
					checkbox.IsChecked = false;
					Assert.Equal("0", native.AccessibilityValue);
					checkbox.IsChecked = null;
					Assert.Equal("mixed", native.AccessibilityValue);
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		[Fact]
		public Task MixedImageDiffersFromBooleanImagesAndTracksDisabledTint() =>
			InvokeOnMainThreadAsync(() =>
			{
				var checkbox = new TriStateCheckbox();
				var handler = CreateHandler<TriStateCheckboxHandler>(checkbox);
				try
				{
					var native = handler.PlatformView;
					native.LayoutSubviews();
					var uncheckedImage = ReadImage(native);
					checkbox.IsChecked = true;
					var checkedImage = ReadImage(native);
					checkbox.IsChecked = null;
					var mixedImage = ReadImage(native);
					Assert.NotEqual(uncheckedImage, mixedImage);
					Assert.NotEqual(checkedImage, mixedImage);

					checkbox.IsEnabled = false;
					checkbox.Color = Colors.Red;
					Assert.Equal(UIImageRenderingMode.AlwaysOriginal, native.ImageForState(UIControlState.Normal).RenderingMode);
					var redMixedImage = ReadImage(native);
					checkbox.IsChecked = false;
					Assert.NotEqual(redMixedImage, ReadImage(native));
					checkbox.IsChecked = true;
					Assert.NotEqual(redMixedImage, ReadImage(native));
					checkbox.IsChecked = null;

					checkbox.Color = Colors.Blue;
					Assert.NotEqual(redMixedImage, ReadImage(native));
					checkbox.Color = null;
					Assert.Equal(UIImageRenderingMode.AlwaysTemplate, native.ImageForState(UIControlState.Normal).RenderingMode);
					Assert.Equal(mixedImage, ReadImage(native));
				}
				finally
				{
					((IElementHandler)handler).DisconnectHandler();
				}
			});

		static byte[] ReadImage(MauiCheckBox checkbox)
		{
			using var imageData = checkbox.ImageForState(UIControlState.Normal).AsPNG();
			return imageData.ToArray();
		}
	}
}
