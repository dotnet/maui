using System;
using System.Linq;
using System.Threading.Tasks;
using Android.App;
using Android.Views;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.DeviceTests.Stubs;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Hosting;
using Microsoft.Maui.Platform;
using Xunit;

namespace Microsoft.Maui.DeviceTests;

[Category(TestCategory.Window)]
public class SecureDialogTests : ControlsHandlerTestBase
{
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task PickerInheritsProtection(bool secure)
	{
		EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			handlers.AddHandler<Microsoft.Maui.Controls.Picker, TestPickerHandler>()));
		var picker = new Microsoft.Maui.Controls.Picker { ItemsSource = new[] { "One", "Two" } };
		await CreateHandlerAndAddToWindow<TestPickerHandler>(picker, handler =>
		{
			var host = handler.MauiContext.GetPlatformWindow().Window;
			var original = host.Attributes.Flags;
			try
			{
				host.SetFlags(secure ? WindowManagerFlags.Secure : 0, WindowManagerFlags.Secure);
				picker.IsOpen = true;
				Assert.True(handler.Dialog.IsShowing);
				Assert.Equal(secure, IsSecure(handler.Dialog.Window));
			}
			finally
			{
				handler.Dialog?.Dismiss();
				host.SetFlags(original & WindowManagerFlags.Secure, WindowManagerFlags.Secure);
			}
		});
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task DatePickerInheritsProtectionAtPresentation(bool secure)
	{
		EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			handlers.AddHandler<Microsoft.Maui.Controls.DatePicker, DatePickerHandler>()));
		var picker = new Microsoft.Maui.Controls.DatePicker { Date = DateTime.Today };
		await CreateHandlerAndAddToWindow<DatePickerHandler>(picker, handler =>
		{
			var host = handler.MauiContext.GetPlatformWindow().Window;
			var original = host.Attributes.Flags;
			try
			{
				host.SetFlags(secure ? WindowManagerFlags.Secure : 0, WindowManagerFlags.Secure);
				picker.IsOpen = true;
				Assert.True(handler.DatePickerDialog.IsShowing);
				Assert.Equal(secure, IsSecure(handler.DatePickerDialog.Window));
			}
			finally
			{
				handler.DatePickerDialog?.Dismiss();
				host.SetFlags(original & WindowManagerFlags.Secure, WindowManagerFlags.Secure);
			}
		});
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task TimePickerInheritsProtection(bool secure)
	{
		EnsureHandlerCreated(builder => builder.ConfigureMauiHandlers(handlers =>
			handlers.AddHandler<Microsoft.Maui.Controls.TimePicker, TestTimePickerHandler>()));
		var picker = new Microsoft.Maui.Controls.TimePicker();
		await CreateHandlerAndAddToWindow<TestTimePickerHandler>(picker, handler =>
		{
			var host = handler.MauiContext.GetPlatformWindow().Window;
			var original = host.Attributes.Flags;
			try
			{
				host.SetFlags(secure ? WindowManagerFlags.Secure : 0, WindowManagerFlags.Secure);
				picker.IsOpen = true;
				Assert.True(handler.Dialog.IsShowing);
				Assert.Equal(secure, IsSecure(handler.Dialog.Window));
			}
			finally
			{
				handler.Dialog?.Dismiss();
				host.SetFlags(original & WindowManagerFlags.Secure, WindowManagerFlags.Secure);
			}
		});
	}

	[Theory]
	[InlineData(false, false, false)]
	[InlineData(false, true, false)]
	[InlineData(true, false, false)]
	[InlineData(true, true, false)]
	[InlineData(false, true, true)]
	public Task AlertsInheritProtection(bool secure, bool appCompat, bool alreadySecure)
	{
		EnsureHandlerCreated();
		return InvokeOnMainThreadAsync(() =>
		{
			var activity = MauiContext.GetPlatformWindow();
			var host = activity.Window;
			var original = host.Attributes.Flags;
			using var nativeDialog = appCompat
				? (Dialog)new AndroidX.AppCompat.App.AlertDialog.Builder(activity).Create()
				: new AlertDialog.Builder(activity).Create();
			var dialog = appCompat
				? new AlertManager.AlertRequestHelper.FlexibleAlertDialog((AndroidX.AppCompat.App.AlertDialog)nativeDialog)
				: new AlertManager.AlertRequestHelper.FlexibleAlertDialog((AlertDialog)nativeDialog);
			try
			{
				host.SetFlags(secure ? WindowManagerFlags.Secure : 0, WindowManagerFlags.Secure);
				dialog.Window.AddFlags(WindowManagerFlags.KeepScreenOn);
				if (alreadySecure)
					dialog.Window.AddFlags(WindowManagerFlags.Secure);
				dialog.Show();
				Assert.Equal(secure || alreadySecure, IsSecure(dialog.Window));
				Assert.True((dialog.Window.Attributes.Flags & WindowManagerFlags.KeepScreenOn) != 0);
			}
			finally
			{
				nativeDialog.Dismiss();
				host.SetFlags(original & WindowManagerFlags.Secure, WindowManagerFlags.Secure);
			}
		});
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ModalInheritsProtection(bool secure)
	{
		EnsureHandlerCreated();
		var page = new ContentPage();
		var window = new Microsoft.Maui.Controls.Window(page);
		await CreateHandlerAndAddToWindow<WindowHandlerStub>(window, async handler =>
		{
			var host = handler.PlatformView.Window;
			var original = host.Attributes.Flags;
			try
			{
				host.SetFlags(secure ? WindowManagerFlags.Secure : 0, WindowManagerFlags.Secure);
				await page.Navigation.PushModalAsync(new ContentPage(), false);
				var fragment = handler.MauiContext.GetFragmentManager().Fragments.OfType<ModalNavigationManager.ModalFragment>().Single();
				Assert.Equal(secure, IsSecure(fragment.Dialog.Window));
			}
			finally
			{
				if (page.Navigation.ModalStack.Count > 0)
					await page.Navigation.PopModalAsync(false);
				host.SetFlags(original & WindowManagerFlags.Secure, WindowManagerFlags.Secure);
			}
		});
	}

	static bool IsSecure(global::Android.Views.Window window) =>
		(window.Attributes.Flags & WindowManagerFlags.Secure) != 0;

	class TestTimePickerHandler : TimePickerHandler
	{
		public TimePickerDialog Dialog { get; set; }

		protected override TimePickerDialog CreateTimePickerDialog(int hour, int minute) =>
			Dialog = base.CreateTimePickerDialog(hour, minute);
	}

	class TestPickerHandler : PickerHandler
	{
		public Dialog Dialog => _dialog;
	}
}
