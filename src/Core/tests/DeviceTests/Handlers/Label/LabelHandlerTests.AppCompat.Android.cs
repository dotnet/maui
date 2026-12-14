using System.Threading.Tasks;
using AndroidX.AppCompat.Widget;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;
using Xunit;

namespace Microsoft.Maui.DeviceTests
{
	// LabelHandler uses a plain TextView; AppCompatLabelHandler keeps the AppCompat view and shares the same mappers.
	public partial class LabelHandlerTests
	{
		[Fact(DisplayName = "LabelHandler Uses AppCompat Only When UseAppCompatLabel Is Set")]
		public async Task LabelHandlerUsesAppCompatOnlyWhenSwitchIsSet()
		{
			var label = new LabelStub() { Text = "Test" };

			var (isFrameworkTextView, isAppCompat) = await GetValueAsync(label, handler =>
				(handler.PlatformView is MauiFrameworkTextView, handler.PlatformView is AppCompatTextView));

			Assert.Equal(!RuntimeFeature.IsAppCompatLabelEnabled, isFrameworkTextView);
			Assert.Equal(RuntimeFeature.IsAppCompatLabelEnabled, isAppCompat);
		}

		[Fact(DisplayName = "AppCompatLabelHandler Creates An AppCompat TextView")]
		public async Task AppCompatLabelHandlerCreatesAnAppCompatTextView()
		{
			var label = new LabelStub() { Text = "Test" };

			var isMauiTextView = await GetValueAsync(label, (AppCompatLabelHandler handler) => handler.PlatformView is MauiTextView);

			Assert.True(isMauiTextView);
		}

		[Fact(DisplayName = "AppCompatLabelHandler Text Initializes Correctly")]
		public async Task AppCompatLabelHandlerTextInitializesCorrectly()
		{
			var label = new LabelStub() { Text = "Test" };

			await ValidatePropertyInitValue<string, AppCompatLabelHandler>(label, () => label.Text, GetNativeText, label.Text);
		}

		[Fact(DisplayName = "AppCompatLabelHandler Text Color Initializes Correctly")]
		public async Task AppCompatLabelHandlerTextColorInitializesCorrectly()
		{
			var label = new LabelStub() { Text = "Test", TextColor = Colors.Red };

			await ValidatePropertyInitValue<Color, AppCompatLabelHandler>(label, () => label.TextColor, GetNativeTextColor, label.TextColor);
		}

		[Fact(DisplayName = "AppCompatLabelHandler LineHeight Follows Font Size Changes")]
		public async Task AppCompatLabelHandlerLineHeightFollowsFontSizeChanges()
		{
			var label = new LabelStub()
			{
				Text = "First\nSecond\nThird",
				Font = Font.SystemFontOfSize(10),
				LineHeight = 3
			};

			var (expectedGap, _, secondGap) = await GetValueAsync(label, (AppCompatLabelHandler handler) =>
			{
				label.Font = Font.SystemFontOfSize(30);
				handler.UpdateValue(nameof(ITextStyle.Font));
				return GetBaselineGaps(handler);
			});

			Assert.InRange(secondGap, expectedGap - 1, expectedGap + 1);
		}
	}
}
