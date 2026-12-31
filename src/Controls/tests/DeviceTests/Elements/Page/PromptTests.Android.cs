using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Android.Views;
using Android.Views.InputMethods;
using AndroidX.AppCompat.Widget;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Diagnostics;
using Microsoft.Maui.Diagnostics;
using Xunit;
using AButton = Android.Widget.Button;

namespace Microsoft.Maui.DeviceTests;

[Collection(ControlsHandlerTestBase.RunInNewWindowCollection)]
public class PromptTests : ControlsHandlerTestBase
{
	[Fact]
	public Task KeyboardDoneActionAcceptsPrompt() =>
		ValidatePromptResult(prompt => prompt.Field.OnEditorAction(ImeAction.Done), "42");

	[Fact]
	public Task HardwareEnterKeyAcceptsPrompt() =>
		ValidatePromptResult(prompt =>
		{
			using var down = new KeyEvent(KeyEventActions.Down, Keycode.Enter);
			using var up = new KeyEvent(KeyEventActions.Up, Keycode.Enter);
			prompt.Field.DispatchKeyEvent(down);
			prompt.Field.DispatchKeyEvent(up);
		}, "42");

	[Fact]
	public Task CancelButtonStillCancelsPrompt() =>
		ValidatePromptResult(prompt => prompt.Cancel.PerformClick(), null);

	Task ValidatePromptResult(Action<PromptObserver> act, string expected)
	{
		var page = new ContentPage();
		return CreateHandlerAndAddToWindow(page, async () =>
		{
			using var prompt = new PromptObserver(page);
			var result = page.DisplayPromptAsync("Title", "Message", "Save", "Cancel", keyboard: Keyboard.Numeric, initialValue: "42");
			try
			{
				await AssertHelpers.AssertEventually(() => prompt.Field?.HasFocus == true && prompt.Cancel is not null,
					timeout: 5000, message: "The native prompt did not finish opening.");
				act(prompt);
				Assert.Equal(expected, await result.WaitAsync(TimeSpan.FromSeconds(5)));
			}
			finally
			{
				if (!result.IsCompleted && prompt.Cancel is not null)
				{
					prompt.Cancel.PerformClick();
					await result.WaitAsync(TimeSpan.FromSeconds(5));
				}
			}
		});
	}

	sealed class PromptObserver : IObserver<KeyValuePair<string, object>>, IDisposable
	{
		readonly Page _page;
		readonly IDisposable _subscription;

		public PromptObserver(Page page)
		{
			_page = page;
			_subscription = NativeElementDiagnostics.Listener.Subscribe(this);
		}

		public AppCompatEditText Field { get; private set; }
		public AButton Cancel { get; private set; }

		public void OnNext(KeyValuePair<string, object> notification)
		{
			if (notification.Key != NativeElementDiagnostics.RegisteredEventName ||
				notification.Value is not object[] { Length: >= 4 } payload ||
				!ReferenceEquals(payload[1], _page))
				return;

			if (payload[2] is AppCompatEditText field && Equals(payload[3], NativeElementRoles.Dialog))
				Field = field;
			else if (payload[2] is AButton { Text: "Cancel" } button && Equals(payload[3], NativeElementRoles.DialogAction))
				Cancel = button;
		}

		public void Dispose() => _subscription.Dispose();
		public void OnCompleted() { }
		public void OnError(Exception error) { }
	}
}
