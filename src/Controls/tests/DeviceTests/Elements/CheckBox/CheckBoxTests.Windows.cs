using System;
using System.Threading.Tasks;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Xunit;
using WSolidColorBrush = Microsoft.UI.Xaml.Media.SolidColorBrush;

namespace Microsoft.Maui.DeviceTests
{
	public partial class CheckBoxTests
	{
		const string IndeterminateFill = "CheckBoxCheckBackgroundFillIndeterminate";
		const string IndeterminatePointerOverFill = IndeterminateFill + "PointerOver";
		const string IndeterminatePressedFill = "CheckBoxCheckBackgroundFillIndeterminatePressed";
		const string IndeterminateDisabledFill = IndeterminateFill + "Disabled";

		public class NativeResourceCheckBoxHandler : CheckBoxHandler
		{
			internal WSolidColorBrush DefaultFill { get; } = new(Colors.Red.ToWindowsColor());

			protected override CheckBox CreatePlatformView()
			{
				var checkBox = base.CreatePlatformView();
				checkBox.Resources[IndeterminateFill] = DefaultFill;
				checkBox.Resources[IndeterminateDisabledFill] = DefaultFill;
				return checkBox;
			}
		}

		[Fact]
		public Task TintResetRestoresNativeIndeterminateFillResources()
		{
			SetupBuilder();
			return InvokeOnMainThreadAsync(() =>
			{
				var checkBox = new Microsoft.Maui.Controls.CheckBox();
				var handler = CreateHandler<NativeResourceCheckBoxHandler>(checkBox);
				try
				{
					var resources = handler.PlatformView.Resources;
					Assert.Same(handler.DefaultFill, resources[IndeterminateFill]);
					Assert.Same(handler.DefaultFill, resources[IndeterminateDisabledFill]);

					checkBox.Color = Colors.Green;
					checkBox.Color = Colors.Blue;
					foreach (var key in new[] { IndeterminateFill, IndeterminatePointerOverFill, IndeterminatePressedFill, IndeterminateDisabledFill })
						Assert.Equal(Colors.Blue.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(resources[key]).Color);

					checkBox.Color = null;
					Assert.Same(handler.DefaultFill, resources[IndeterminateFill]);
					Assert.Same(handler.DefaultFill, resources[IndeterminateDisabledFill]);
					Assert.DoesNotContain(IndeterminatePointerOverFill, resources.Keys);
					Assert.DoesNotContain(IndeterminatePressedFill, resources.Keys);

					checkBox.Color = Colors.Green;
					var replacement = new WSolidColorBrush(Colors.Purple.ToWindowsColor());
					resources[IndeterminateFill] = replacement;
					checkBox.Color = Colors.Blue;
					Assert.Equal(Colors.Blue.ToWindowsColor(), Assert.IsType<WSolidColorBrush>(resources[IndeterminateFill]).Color);
					checkBox.Color = null;
					Assert.Same(replacement, resources[IndeterminateFill]);
				}
				finally
				{
					handler.DisconnectHandler();
				}
			});
		}

		bool? GetNativeCheckedState(CheckBoxHandler handler) =>
			handler.PlatformView.IsChecked;

		void ActivateNativeCheckBox(CheckBoxHandler handler)
		{
			var peer = new CheckBoxAutomationPeer(handler.PlatformView);
			var provider = (IToggleProvider)peer.GetPattern(PatternInterface.Toggle);
			if (handler.PlatformView.IsEnabled)
			{
				provider.Toggle();
			}
			else
			{
				var error = Record.Exception(() => provider.Toggle());
				Assert.NotNull(error);
				Assert.Equal(unchecked((int)0x80040200), error.HResult); // UIA_E_ELEMENTNOTENABLED
			}
		}

		CheckBox GetNativeCheckBox(CheckBoxHandler checkBoxHandler) =>
			checkBoxHandler.PlatformView;

		Task<float> GetPlatformOpacity(CheckBoxHandler checkBoxHandler)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var nativeView = GetNativeCheckBox(checkBoxHandler);
				return (float)nativeView.Opacity;
			});
		}

		[Fact("The IsEnabled of a CheckBox should match with native IsEnabled")]
		public async Task CheckBoxIsEnabled()
		{
			var checkBox = new Microsoft.Maui.Controls.CheckBox();
			checkBox.IsEnabled = false;
			var expectedValue = checkBox.IsEnabled;

			var handler = await CreateHandlerAsync<CheckBoxHandler>(checkBox);
			var nativeView = GetNativeCheckBox(handler);
			await InvokeOnMainThreadAsync(() =>
			{
				var isEnabled = nativeView.IsEnabled;
				Assert.Equal(expectedValue, isEnabled);
			});
		}

		Task<bool> GetPlatformIsVisible(CheckBoxHandler checkBoxHandler)
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var nativeView = GetNativeCheckBox(checkBoxHandler);
				return nativeView.Visibility == Microsoft.UI.Xaml.Visibility.Visible;
			});
		}
	}
}
