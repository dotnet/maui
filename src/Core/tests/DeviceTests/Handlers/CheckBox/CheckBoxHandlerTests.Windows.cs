using System;
using System.Threading.Tasks;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	public partial class CheckBoxHandlerTests
	{
		[Fact]
		public Task ForegroundFollowsGlyphOnlyContent()
		{
			return InvokeOnMainThreadAsync(() =>
			{
				var checkBox = new CheckBoxStub { Foreground = new SolidPaint(Colors.Red) };
				var handler = CreateHandler(checkBox);
				var native = GetNativeCheckBox(handler);

				Assert.Equal(Colors.Red, Assert.IsType<SolidColorBrush>(native.Foreground).Color.ToColor());

				checkBox.Content = "Label";
				handler.UpdateValue(nameof(ICheckBoxContent.Content));
				checkBox.Foreground = new SolidPaint(Colors.Blue);
				handler.UpdateValue(nameof(ICheckBox.Foreground));
				Assert.Equal(DependencyProperty.UnsetValue, native.ReadLocalValue(Control.ForegroundProperty));

				checkBox.Content = null;
				handler.UpdateValue(nameof(ICheckBoxContent.Content));
				Assert.Equal(Colors.Blue, Assert.IsType<SolidColorBrush>(native.Foreground).Color.ToColor());
			});
		}

		CheckBox GetNativeCheckBox(CheckBoxHandler checkBoxHandler) =>
			checkBoxHandler.PlatformView;

		bool GetNativeIsChecked(CheckBoxHandler checkBoxHandler) =>
			(bool)GetNativeCheckBox(checkBoxHandler).IsChecked;

		async Task ValidateColor(ICheckBox checkBoxStub, Color color, Action action = null)
		{
			var expected = await GetValueAsync(checkBoxStub, handler =>
			{
				var native = GetNativeCheckBox(handler);
				action?.Invoke();

				var foreground = native.Foreground;

				if (foreground is SolidColorBrush solidColorBrush)
					return solidColorBrush.Color.ToColor();

				return null;
			});

			Assert.Equal(expected, color);
		}
	}
}
