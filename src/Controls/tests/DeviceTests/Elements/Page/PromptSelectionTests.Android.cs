using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AndroidX.AppCompat.Widget;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Diagnostics;
using Microsoft.Maui.Diagnostics;
using Xunit;
using AButton = Android.Widget.Button;

namespace Microsoft.Maui.DeviceTests;

[Collection(ControlsHandlerTestBase.RunInNewWindowCollection)]
public class PromptSelectionTests : ControlsHandlerTestBase
{
	[Theory]
	[InlineData(0, 6, -1, 6, "X.pdf")]
	[InlineData(6, 0, -1, 6, "ReportX.pdf")]
	[InlineData(6, int.MaxValue, 7, 10, "ReportX")]
	public Task PromptAppliesFixedSelection(int start, int length, int maxLength, int expectedEnd, string expected)
	{
		var page = new ContentPage();
		return CreateHandlerAndAddToWindow(page, async () =>
		{
			using var observer = new PromptObserver(page);
			var result = page.DisplayPromptAsync("Rename", "File name:", "Save", "Cancel", null, maxLength, null, "Report.pdf", new PromptTextSelection(start, length));
			try
			{
				await AssertHelpers.AssertEventually(() => observer.Field?.HasFocus == true && observer.Save is not null,
					timeout: 5000, message: "The native prompt did not finish opening.");
				var field = observer.Field;
				Assert.Equal("Report.pdf", field.Text);
				Assert.Equal(start, field.SelectionStart);
				Assert.Equal(expectedEnd, field.SelectionEnd);
				using var replacement = new Java.Lang.String("X");
				field.EditableText.Replace(field.SelectionStart, field.SelectionEnd, replacement);
				Assert.Equal(expected, field.Text);
				Assert.True(observer.Save.PerformClick());
				Assert.Equal(expected, await result.WaitAsync(TimeSpan.FromSeconds(5)));
			}
			finally
			{
				if (!result.IsCompleted && observer.Cancel is not null)
				{
					observer.Cancel.PerformClick();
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
		public AButton Save { get; private set; }
		public AButton Cancel { get; private set; }

		public void OnNext(KeyValuePair<string, object> notification)
		{
			if (notification.Key != NativeElementDiagnostics.RegisteredEventName ||
				notification.Value is not object[] { Length: >= 4 } payload ||
				!ReferenceEquals(payload[1], _page))
				return;

			if (payload[2] is AppCompatEditText field && Equals(payload[3], NativeElementRoles.Dialog))
				Field = field;
			else if (payload[2] is AButton button && Equals(payload[3], NativeElementRoles.DialogAction))
			{
				if (button.Text == "Save")
					Save = button;
				else if (button.Text == "Cancel")
					Cancel = button;
			}
		}

		public void Dispose() => _subscription.Dispose();
		public void OnCompleted() { }
		public void OnError(Exception error) { }
	}
}
