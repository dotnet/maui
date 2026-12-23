using System;
using NUnit.Framework;
using OpenQA.Selenium.Appium;
using UITest.Appium;
using UITest.Core;

namespace Microsoft.Maui.TestCases.Tests;

[Category(UITestCategories.TimePicker)]
public class TimePickerFeatureTests : _GalleryUITest
{
	public const string TimePickerFeatureMatrix = "Time Picker Feature Matrix";
	public override string GalleryPageName => TimePickerFeatureMatrix;

	public TimePickerFeatureTests(TestDevice testDevice) : base(testDevice)
	{
	}

#if TEST_FAILS_ON_IOS // Issue Link - https://github.com/dotnet/maui/issues/30837

#if TEST_FAILS_ON_CATALYST // The native TimePicker flyout has a different visual presentation on Mac Catalyst.

	[Test, Order(1)]
	public void TimePicker_InitialState_VerifyVisualState()
	{
		App.WaitForElement("Options");
		App.Tap("Options");
		App.WaitForElement("Apply");
		App.Tap("Apply");
		App.WaitForElementTillPageNavigationSettled("TimePickerControl");
		App.Tap("TimePickerControl");
		Exception? exception = null;
		VerifyScreenshotOrSetException(ref exception, tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
#if IOS
		App.WaitForElement("Done");
		App.Tap("Done");
#elif ANDROID
		App.WaitForElement("Cancel");
		App.Tap("Cancel");
#elif WINDOWS
		App.WaitForElement("DismissButton");
		App.Tap("DismissButton");
#else
		App.TapCoordinates(10, 10);
#endif
		if (exception is not null)
		{
			throw exception;
		}
	}
#endif

#if TEST_FAILS_ON_CATALYST // Issue Link - https://github.com/dotnet/maui/issues/30199

	[Test, Order(4)]
	public void TimePicker_SetTimeAndCharacterSpacing_VerifyVisualState()
	{
		App.WaitForElement("Options");
		App.Tap("Options");
		App.WaitForElement("CharacterSpacingEntry");
		App.ClearText("CharacterSpacingEntry");
		App.EnterText("CharacterSpacingEntry", "5");
		App.WaitForElement("Apply");
		App.Tap("Apply");
		App.WaitForElementTillPageNavigationSettled("TimePickerControl");
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}
#endif

#if TEST_FAILS_ON_CATALYST // The native TimePicker does not consistently render text and font customizations on Mac Catalyst.

	[Test, Order(6)]
	public void TimePicker_SetTimeAndTextColor_VerifyVisualState()
	{
		App.WaitForElement("Options");
		App.Tap("Options");
		App.WaitForElement("TextColorGreenButton");
		App.Tap("TextColorGreenButton");
		App.WaitForElement("Apply");
		App.Tap("Apply");
		App.WaitForElementTillPageNavigationSettled("TimePickerControl");
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}

	[Test, Order(7)]
	public void TimePicker_SetFontAttributesAndFontFamily_VerifyVisualState()
	{
		App.WaitForElement("Options");
		App.Tap("Options");
		App.WaitForElement("FontAttributesItalicButton");
		App.Tap("FontAttributesItalicButton");
		App.WaitForElement("FontFamilyDokdoButton");
		App.Tap("FontFamilyDokdoButton");
		App.WaitForElement("Apply");
		App.Tap("Apply");
		App.WaitForElementTillPageNavigationSettled("TimePickerControl");
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}

	[Test, Order(8)]
	public void TimePicker_SetFontAttributesAndFontSize_VerifyVisualState()
	{
		App.WaitForElement("Options");
		App.Tap("Options");
		App.WaitForElement("FontAttributesItalicButton");
		App.Tap("FontAttributesItalicButton");
		App.WaitForElement("FontSizeEntry");
		App.ClearText("FontSizeEntry");
		App.EnterText("FontSizeEntry", "20");
		App.WaitForElement("Apply");
		App.Tap("Apply");
		App.WaitForElementTillPageNavigationSettled("TimePickerControl");
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}

	[Test, Order(10)]
	public void TimePicker_SetFontFamilyAndFontSize_VerifyVisualState()
	{
		App.WaitForElement("Options");
		App.Tap("Options");
		App.WaitForElement("FontFamilyDokdoButton");
		App.Tap("FontFamilyDokdoButton");
		App.WaitForElement("FontSizeEntry");
		App.ClearText("FontSizeEntry");
		App.EnterText("FontSizeEntry", "20");
		App.WaitForElement("Apply");
		App.Tap("Apply");
		App.WaitForElementTillPageNavigationSettled("TimePickerControl");
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}
#endif

	[Test, Order(13)]
	public void TimePicker_SetTimeAndIsEnabled_VerifyVisualState()
	{
		App.WaitForElement("Options");
		App.Tap("Options");
		App.WaitForElement("IsEnabledFalseButton");
		App.Tap("IsEnabledFalseButton");
		App.WaitForElement("Apply");
		App.Tap("Apply");
		App.WaitForElementTillPageNavigationSettled("TimePickerControl");
		App.Tap("TimePickerControl");
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}

#if TEST_FAILS_ON_WINDOWS // Issue Link - https://github.com/dotnet/maui/issues/29812

	[Test, Order(15)]
	public void TimePicker_SetShadow_VerifyVisualState()
	{
		App.WaitForElement("Options");
		App.Tap("Options");
		App.WaitForElement("ShadowTrueButton");
		App.Tap("ShadowTrueButton");
		App.WaitForElement("Apply");
		App.Tap("Apply");
		App.WaitForElementTillPageNavigationSettled("TimePickerControl");
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}
#endif

#if TEST_FAILS_ON_CATALYST // For more information : https://learn.microsoft.com/en-us/dotnet/maui/user-interface/controls/timepicker?view=net-maui-9.0&tabs=macios#tabpanel_1_macios

	[Test, Order(16)]
	public void TimePicker_SetFormat_t_AndTime_VerifyVisualState()
	{
		App.WaitForElement("Options");
		App.Tap("Options");
		App.WaitForElement("FormatEntry");
		App.ClearText("FormatEntry");
		App.EnterText("FormatEntry", "t");
		App.WaitForElement("SetFormatButton");
		App.Tap("SetFormatButton");
		App.WaitForElement("Apply");
		App.Tap("Apply");
		App.WaitForElementTillPageNavigationSettled("TimePickerControl");
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}
#endif

#if TEST_FAILS_ON_CATALYST && TEST_FAILS_ON_WINDOWS // For more information : https://learn.microsoft.com/en-us/dotnet/maui/user-interface/controls/timepicker?view=net-maui-9.0&tabs=macios#tabpanel_1_macios

	[Test, Order(17)]
	public void TimePicker_SetFormatTAndTime_VerifyVisualState()
	{
		App.WaitForElement("Options");
		App.Tap("Options");
		App.WaitForElement("FormatEntry");
		App.ClearText("FormatEntry");
		App.EnterText("FormatEntry", "T");
		App.WaitForElement("SetFormatButton");
		App.Tap("SetFormatButton");
		App.WaitForElement("Apply");
		App.Tap("Apply");
		App.WaitForElementTillPageNavigationSettled("TimePickerControl");
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}

	[Test, Order(18)]
	public void TimePicker_SetFormat_T_WithFontAttributes_VerifyVisualState()
	{
		App.WaitForElement("Options");
		App.Tap("Options");
		App.WaitForElement("FormatEntry");
		App.ClearText("FormatEntry");
		App.EnterText("FormatEntry", "T");
		App.WaitForElement("SetFormatButton");
		App.Tap("SetFormatButton");
		App.WaitForElement("FontAttributesItalicButton");
		App.Tap("FontAttributesItalicButton");
		App.WaitForElement("Apply");
		App.Tap("Apply");
		App.WaitForElementTillPageNavigationSettled("TimePickerControl");
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}

	[Test, Order(19)]
	public void TimePicker_SetFormat_T_WithFontFamily_VerifyVisualState()
	{
		App.WaitForElement("Options");
		App.Tap("Options");
		App.WaitForElement("FormatEntry");
		App.ClearText("FormatEntry");
		App.EnterText("FormatEntry", "T");
		App.WaitForElement("SetFormatButton");
		App.Tap("SetFormatButton");
		App.WaitForElement("FontFamilyDokdoButton");
		App.Tap("FontFamilyDokdoButton");
		App.WaitForElement("Apply");
		App.Tap("Apply");
		App.WaitForElementTillPageNavigationSettled("TimePickerControl");
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}

	[Test, Order(20)]
	public void TimePicker_SetFormat_T_WithFontSize_VerifyVisualState()
	{
		App.WaitForElement("Options");
		App.Tap("Options");
		App.WaitForElement("FormatEntry");
		App.ClearText("FormatEntry");
		App.EnterText("FormatEntry", "T");
		App.WaitForElement("SetFormatButton");
		App.Tap("SetFormatButton");
		App.WaitForElement("FontSizeEntry");
		App.ClearText("FontSizeEntry");
		App.EnterText("FontSizeEntry", "20");
		App.WaitForElement("Apply");
		App.Tap("Apply");
		App.WaitForElementTillPageNavigationSettled("TimePickerControl");
		App.WaitForElement("CultureFormatLabel");
		App.Tap("CultureFormatLabel");
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}
#endif

#endif

#if TEST_FAILS_ON_IOS && TEST_FAILS_ON_CATALYST // Time selection automation for these tests is implemented only on Android and Windows.

	[Test, Order(2)]
	public void TimePicker_ModifyOldTimeAndNewTime_VerifyVisualState()
	{
#if ANDROID
		App.WaitForElement("TimePickerControl");
		App.Tap("TimePickerControl");
		App.WaitForElement(AppiumQuery.ByAccessibilityId("6"));
		App.Tap(AppiumQuery.ByAccessibilityId("6"));
		App.WaitForElement("OK");
		App.Tap("OK");
#elif WINDOWS
		App.WaitForElement("TimePickerControl");
		App.Tap("TimePickerControl");
		SelectWindowsHour("6");
		App.WaitForElement("AcceptButton");
		App.Tap("AcceptButton");
#endif
		Assert.That(App.WaitForElement("NewTimeSelectedLabel").GetText(), Is.EqualTo("06:00:00"));
		Assert.That(App.WaitForElement("OldTimeSelectedLabel").GetText(), Is.EqualTo("10:00:00"));
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}

	[Test, Order(3)]
	public void TimePicker_OldTimeAndNewTime_VerifyVisualState()
	{
#if ANDROID
		App.WaitForElement("TimePickerControl");
		App.Tap("TimePickerControl");
		App.WaitForElement(AppiumQuery.ByAccessibilityId("7"));
		App.Tap(AppiumQuery.ByAccessibilityId("7"));
		App.WaitForElement("OK");
		App.Tap("OK");
		App.WaitForElement("TimePickerControl");
		App.Tap("TimePickerControl");
		App.WaitForElement(AppiumQuery.ByAccessibilityId("8"));
		App.Tap(AppiumQuery.ByAccessibilityId("8"));
		App.WaitForElement("Cancel");
		App.Tap("Cancel");
#elif WINDOWS
		App.WaitForElement("TimePickerControl");
		App.Tap("TimePickerControl");
		SelectWindowsHour("7");
		App.WaitForElement("AcceptButton");
		App.Tap("AcceptButton");
		App.WaitForElement("TimePickerControl");
		App.Tap("TimePickerControl");
		SelectWindowsHour("8");
		App.WaitForElement("DismissButton");
		App.Tap("DismissButton");
#endif
		Assert.That(App.WaitForElement("NewTimeSelectedLabel").GetText(), Is.EqualTo("07:00:00"));
		Assert.That(App.WaitForElement("OldTimeSelectedLabel").GetText(), Is.EqualTo("06:00:00"));
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}

#if WINDOWS
	void SelectWindowsHour(string hour)
	{
		App.WaitForElement("HourLoopingSelector");
		var app = (AppiumWindowsApp)App;
		var item = app.Driver.FindElement(MobileBy.XPath($"//*[@AutomationId='HourLoopingSelector']/*[@Name='{hour}']"));
		// Virtualized hours can have zero bounds, so use their selection pattern instead of a physical tap.
		app.Driver.ExecuteScript("windows: select", new Dictionary<string, object> { ["elementId"] = item.Id });
	}
#endif
#endif

#if TEST_FAILS_ON_CATALYST && TEST_FAILS_ON_WINDOWS // Issue Link - https://github.com/dotnet/maui/issues/30192

	[Test, Order(5)]
    public void TimePicker_SetFlowDirectionAndTime_VerifyVisualState()
    {
        App.WaitForElement("Options");
        App.Tap("Options");
        App.WaitForElement("FlowDirectionRTL");
        App.Tap("FlowDirectionRTL");
        App.WaitForElement("Apply");
        App.Tap("Apply");
        App.WaitForElementTillPageNavigationSettled("TimePickerControl");
        VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
    }
#endif

#if TEST_FAILS_ON_CATALYST // The native TimePicker does not consistently render combined format and font customizations on Mac Catalyst.

	[Test, Order(9)]
	public void TimePicker_SetFontAttributesAndFormat_VerifyVisualState()
	{
		App.WaitForElement("Options");
		App.Tap("Options");
		App.WaitForElement("FontAttributesItalicButton");
		App.Tap("FontAttributesItalicButton");
		App.WaitForElement("FormatEntry");
		App.ClearText("FormatEntry");
		App.EnterText("FormatEntry", "HH:mm");
		App.WaitForElement("SetFormatButton");
		App.Tap("SetFormatButton");
		App.WaitForElement("TimeEntry");
		App.ClearText("TimeEntry");
		App.EnterText("TimeEntry", "17:00");
		App.WaitForElement("SetTimeButton");
		App.Tap("SetTimeButton");
		App.WaitForElement("Apply");
		App.Tap("Apply");
		App.WaitForElementTillPageNavigationSettled("TimePickerControl");
		App.WaitForElement("CultureFormatLabel");
		App.Tap("CultureFormatLabel");
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}

	[Test, Order(11)]
	public void TimePicker_SetFontFamilyAndFormat_VerifyVisualState()
	{
		App.WaitForElement("Options");
		App.Tap("Options");
		App.WaitForElement("FontFamilyDokdoButton");
		App.Tap("FontFamilyDokdoButton");
		App.WaitForElement("FormatEntry");
		App.ClearText("FormatEntry");
		App.EnterText("FormatEntry", "HH:mm");
		App.WaitForElement("SetFormatButton");
		App.Tap("SetFormatButton");
		App.WaitForElement("TimeEntry");
		App.ClearText("TimeEntry");
		App.EnterText("TimeEntry", "17:00");
		App.WaitForElement("SetTimeButton");
		App.Tap("SetTimeButton");
		App.WaitForElement("Apply");
		App.Tap("Apply");
		App.WaitForElementTillPageNavigationSettled("TimePickerControl");
		App.WaitForElement("CultureFormatLabel");
		App.Tap("CultureFormatLabel");
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}

	[Test, Order(12)]
	public void TimePicker_SetFontSizeAndFormat_VerifyVisualState()
	{
		App.WaitForElement("Options");
		App.Tap("Options");
		App.WaitForElement("FontSizeEntry");
		App.ClearText("FontSizeEntry");
		App.EnterText("FontSizeEntry", "20");
		App.WaitForElement("FormatEntry");
		App.ClearText("FormatEntry");
		App.EnterText("FormatEntry", "hh:mm");
		App.WaitForElement("SetFormatButton");
		App.Tap("SetFormatButton");
		App.WaitForElement("Apply");
		App.Tap("Apply");
		App.WaitForElementTillPageNavigationSettled("TimePickerControl");
		App.WaitForElement("CultureFormatLabel");
		App.Tap("CultureFormatLabel");
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}
#endif

	[Test, Order(14)]
	public void TimePicker_SetTimeAndIsVisible_VerifyVisualState()
	{
		App.WaitForElement("Options");
		App.Tap("Options");
		App.WaitForElement("IsVisibleFalseButton");
		App.Tap("IsVisibleFalseButton");
		App.WaitForElement("Apply");
		App.Tap("Apply");
		App.WaitForNoElement("TimePickerControl");
	}

	[Test, Order(24)]
	public void TimePicker_ClearTime_UpdatesNullableTimeAndEventArgs()
	{
		App.WaitForElement("Options");
		App.Tap("Options");
		App.WaitForElement("CultureUSButton");
		App.Tap("CultureUSButton");
		App.WaitForElement("ClearTimeButton");
		App.Tap("ClearTimeButton");
		App.WaitForElement("Apply");
		App.Tap("Apply");
		App.WaitForElementTillPageNavigationSettled("TimePickerControl");

		Assert.That(App.WaitForElement("CultureFormatLabel").GetText(), Is.EqualTo("Culture: en-US, Time: No time selected"));
		Assert.That(App.WaitForElement("NewTimeSelectedLabel").GetText(), Is.EqualTo("<null>"));
		Assert.That(App.WaitForElement("OldTimeSelectedLabel").GetText(), Is.EqualTo("10:00:00"));
	}


	[Test, Order(24)]
	public void TimePicker_ClearTimeThenSetTime_RoundTripsNullableTime()
	{
		App.WaitForElement("Options");
		App.Tap("Options");
		App.WaitForElement("ClearTimeButton");
		App.Tap("ClearTimeButton");
		App.WaitForElement("TimeEntry");
		App.ClearText("TimeEntry");
		App.EnterText("TimeEntry", "11:30");
		App.WaitForElement("SetTimeButton");
		App.Tap("SetTimeButton");
		App.WaitForElement("Apply");
		App.Tap("Apply");
		App.WaitForElementTillPageNavigationSettled("TimePickerControl");

		Assert.That(App.WaitForElement("NewTimeSelectedLabel").GetText(), Is.EqualTo("11:30:00"));
		Assert.That(App.WaitForElement("OldTimeSelectedLabel").GetText(), Is.EqualTo("<null>"));
	}

	[Test, Order(25)]
	public void TimePicker_DisableFontAutoScaling_UpdatesBoundProperty()
	{
		Assert.That(App.WaitForElement("FontAutoScalingStatusLabel").GetText(), Is.EqualTo("Scale: True"));

		App.WaitForElement("Options");
		App.Tap("Options");
		App.WaitForElement("FontAutoScalingFalseButton");
		App.Tap("FontAutoScalingFalseButton");
		App.WaitForElement("Apply");
		App.Tap("Apply");
		App.WaitForElementTillPageNavigationSettled("TimePickerControl");

		Assert.That(App.WaitForElement("FontAutoScalingStatusLabel").GetText(), Is.EqualTo("Scale: False"));

		App.Tap("Options");
		App.WaitForElement("FontAutoScalingTrueButton");
		App.Tap("FontAutoScalingTrueButton");
		App.Tap("Apply");
		App.WaitForElementTillPageNavigationSettled("TimePickerControl");

		Assert.That(App.WaitForElement("FontAutoScalingStatusLabel").GetText(), Is.EqualTo("Scale: True"));
	}

#if TEST_FAILS_ON_CATALYST && TEST_FAILS_ON_WINDOWS // IsOpen is not implemented on Mac Catalyst, and its label does not update on Windows when the TimePicker flyout opens via user interaction.
	[Test, Order(26)]
	public void TimePicker_IsOpenAndEvents_StaySynchronized()
	{
		App.WaitForElement("Options");
		App.Tap("Options");
		App.WaitForElement("Apply");
		App.Tap("Apply");
		App.WaitForElementTillPageNavigationSettled("TimePickerControl");
		App.WaitForElement("OpenTimePickerButton");
		App.Tap("OpenTimePickerButton");

#if ANDROID
		App.WaitForElement("Cancel");
		App.Tap("Cancel");
#elif IOS
		App.WaitForElement("Done");
		App.Tap("Done");
#elif WINDOWS
		App.WaitForElement("DismissButton");
		App.Tap("DismissButton");
#else
		App.TapCoordinates(10, 10);
#endif

		Assert.That(App.WaitForElement("IsOpenStatusLabel").GetText(), Is.EqualTo("IsOpen: False"));
		Assert.That(App.WaitForElement("OpenedCountLabel").GetText(), Is.EqualTo("Opened: 1"));
		Assert.That(App.WaitForElement("ClosedCountLabel").GetText(), Is.EqualTo("Closed: 1"));
		App.WaitForElement("OpenTimePickerButton");
		App.Tap("OpenTimePickerButton");
#if ANDROID
		App.WaitForElement("OK");
		App.Tap("OK");
#elif IOS
		App.WaitForElement("Done");
		App.Tap("Done");
#elif WINDOWS
		App.WaitForElement("AcceptButton");
		App.Tap("AcceptButton");
#else
		App.TapCoordinates(10, 10);
#endif

		Assert.That(App.WaitForElement("IsOpenStatusLabel").GetText(), Is.EqualTo("IsOpen: False"));
		Assert.That(App.WaitForElement("OpenedCountLabel").GetText(), Is.EqualTo("Opened: 2"));
		Assert.That(App.WaitForElement("ClosedCountLabel").GetText(), Is.EqualTo("Closed: 2"));
	}
#endif

#if TEST_FAILS_ON_IOS && TEST_FAILS_ON_CATALYST && TEST_FAILS_ON_WINDOWS // Issue Link - https://github.com/dotnet/maui/issues/30197

	[Test, Order(21)]
	public void TimePicker_SetCulture_enUS_VerifyTimeFormat()
	{
		App.WaitForElement("Options");
		App.Tap("Options");
		App.WaitForElement("CultureUSButton");
		App.Tap("CultureUSButton");
		App.WaitForElement("TimeEntry");
		App.ClearText("TimeEntry");
		App.EnterText("TimeEntry", "5:30");
		App.WaitForElement("SetTimeButton");
		App.Tap("SetTimeButton");
		App.WaitForElement("Apply");
		App.Tap("Apply");
		App.WaitForElementTillPageNavigationSettled("TimePickerControl");
		var cultureFormatText = App.WaitForElement("CultureFormatLabel").GetText();
		Assert.That(cultureFormatText, Is.EqualTo("Culture: en-US, Time: 5:30 AM"));
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}

	[Test, Order(22)]
	public void TimePicker_SetCulture_arEG_VerifyTimeFormat()
	{
		App.WaitForElement("Options");
		App.Tap("Options");
		App.WaitForElement("CultureEGButton");
		App.Tap("CultureEGButton");
		App.WaitForElement("TimeEntry");
		App.ClearText("TimeEntry");
		App.EnterText("TimeEntry", "11:30");
		App.WaitForElement("SetTimeButton");
		App.Tap("SetTimeButton");
		App.WaitForElement("Apply");
		App.Tap("Apply");
		App.WaitForElementTillPageNavigationSettled("TimePickerControl");
		var cultureFormatText = App.WaitForElement("CultureFormatLabel").GetText();
		Assert.That(cultureFormatText, Is.EqualTo("Culture: ar-EG, Time: 11:30 ص"));
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}
	
	[Test, Order(23)]
	public void TimePicker_SetCulture_jaJP_VerifyTimeFormat()
	{
		App.WaitForElement("Options");
		App.Tap("Options");
		App.WaitForElement("CultureJPButton");
		App.Tap("CultureJPButton");
		App.WaitForElement("TimeEntry");
		App.ClearText("TimeEntry");
		App.EnterText("TimeEntry", "17:30");
		App.WaitForElement("SetTimeButton");
		App.Tap("SetTimeButton");
		App.WaitForElement("Apply");
		App.Tap("Apply");
		App.WaitForElementTillPageNavigationSettled("TimePickerControl");
		var cultureFormatText = App.WaitForElement("CultureFormatLabel").GetText();
		Assert.That(cultureFormatText, Is.EqualTo("Culture: ja-JP, Time: 17:30"));
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}
#endif

#if TEST_FAILS_ON_CATALYST // The native TimePicker does not consistently render text and font customizations on Mac Catalyst.

	[Test, Order(27)]
	public void TimePicker_SetTimeAndTextColorRed_VerifyVisualState()
	{
		App.WaitForElement("Options");
		App.Tap("Options");
		App.WaitForElement("TextColorRedButton");
		App.Tap("TextColorRedButton");
		App.WaitForElement("Apply");
		App.Tap("Apply");
		App.WaitForElementTillPageNavigationSettled("TimePickerControl");
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}

	[Test, Order(28)]
	public void TimePicker_SetFontAttributesBold_VerifyVisualState()
	{
		App.WaitForElement("Options");
		App.Tap("Options");
		App.WaitForElement("FontAttributesBoldButton");
		App.Tap("FontAttributesBoldButton");
		App.WaitForElement("Apply");
		App.Tap("Apply");
		App.WaitForElementTillPageNavigationSettled("TimePickerControl");
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}

	[Test, Order(29)]
	public void TimePicker_SetFontAttributesNone_VerifyVisualState()
	{
		App.WaitForElement("Options");
		App.Tap("Options");
		App.WaitForElement("FontAttributesItalicButton");
		App.Tap("FontAttributesItalicButton");
		App.WaitForElement("Apply");
		App.Tap("Apply");
		App.WaitForElementTillPageNavigationSettled("TimePickerControl");
		App.WaitForElement("Options");
		App.Tap("Options");
		App.WaitForElement("FontAttributesNoneButton");
		App.Tap("FontAttributesNoneButton");
		App.WaitForElement("Apply");
		App.Tap("Apply");
		App.WaitForElementTillPageNavigationSettled("TimePickerControl");
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}

	[Test, Order(30)]
	public void TimePicker_SetFontFamilyMontserratBold_VerifyVisualState()
	{
		App.WaitForElement("Options");
		App.Tap("Options");
		App.WaitForElement("FontFamilyMontserratBoldButton");
		App.Tap("FontFamilyMontserratBoldButton");
		App.WaitForElement("Apply");
		App.Tap("Apply");
		App.WaitForElementTillPageNavigationSettled("TimePickerControl");
		VerifyScreenshot(tolerance: 0.5, retryTimeout: TimeSpan.FromSeconds(2));
	}
#endif
}
