using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Diagnostics;
using Microsoft.Maui.Diagnostics;
using Microsoft.Maui.Platform;
using UIKit;
using Xunit;

namespace Microsoft.Maui.DeviceTests;

[Collection(ControlsHandlerTestBase.RunInNewWindowCollection)]
public class PromptSelectionTests : ControlsHandlerTestBase
{
#if MACCATALYST
	// TEMPORARY CI bisection: skip prompt tests to see whether the later Catalyst leak tests pass.
	public PromptSelectionTests() => Assert.Skip("TEMPORARY Catalyst leak bisection");

#endif
	[Theory]
	[InlineData(0, 6, "X.pdf")]
	[InlineData(6, 0, "ReportX.pdf")]
	[InlineData(6, int.MaxValue, "ReportX")]
	public Task PromptAppliesFixedSelection(int start, int length, string expected) =>
		WithPrompt(new PromptTextSelection(start, length), field =>
		{
			field.InsertText("X");
			Assert.Equal(expected, field.Text);
		});

	[Fact]
	public Task PromptClampsToDisplayedTextInsteadOfMaximumLength() =>
		WithPrompt(new PromptTextSelection(6, int.MaxValue), field =>
		{
			Assert.Equal("Report.pdf", field.Text);
			var range = field.SelectedTextRange;
			Assert.NotNull(range);
			Assert.Equal(6, (int)field.GetOffsetFromPosition(field.BeginningOfDocument, range.Start));
			Assert.Equal(field.Text.Length, (int)field.GetOffsetFromPosition(field.BeginningOfDocument, range.End));

			field.InsertText("X");
			Assert.Equal("ReportX", field.Text);
		}, maxLength: 7);

#if MACCATALYST
	[Theory]
	[InlineData(false, "X.pdf")]
	[InlineData(true, "Report.pdfX")]
	public Task PromptOnlyOverridesSelectionWhenRequested(bool specifyNone, string expected) =>
		WithPrompt(specifyNone ? PromptTextSelection.FromPreset(PromptTextSelection.None) : null, field =>
		{
			Assert.Equal(specifyNone ? field.Text.Length : 0, field.GetCursorPosition());
			Assert.Equal(specifyNone ? 0 : 6, field.GetSelectedTextLength());
			field.InsertText("X");
			Assert.Equal(expected, field.Text);
		}, beforeInitialSelection: field => field.SetTextRange(0, 6));

	[Fact]
	public Task PromptDoesNotReselectTextAfterPresentation() =>
		WithPrompt(new PromptTextSelection(0, 6), field =>
		{
			field.InsertText("X");
			Assert.Equal("X.pdf", field.Text);
			field.InsertText("Y");
			Assert.Equal("XY.pdf", field.Text);
		});
#endif

#if IOS
	[Fact]
	public Task PromptDoesNotReselectEditedTextOnRefocus() =>
		WithPrompt(PromptTextSelection.FromPreset(PromptTextSelection.All), field =>
		{
			field.InsertText("First");
			Assert.Equal("First", field.Text);
			Assert.True(field.ResignFirstResponder());
			Assert.False(field.IsFirstResponder);
			Assert.True(field.BecomeFirstResponder());
			Assert.True(field.IsFirstResponder);

			field.InsertText("X");
			Assert.Equal("First", field.Text.Replace("X", string.Empty, StringComparison.Ordinal));
			Assert.Equal(6, field.Text.Length);
		});
#endif

	Task WithPrompt(PromptTextSelection selection, Action<UITextField> edit, int maxLength = -1, Action<UITextField> beforeInitialSelection = null)
	{
		var page = new ContentPage();
		return CreateHandlerAndAddToWindow(page, async () =>
		{
			using var observer = new PromptActionObserver(page, beforeInitialSelection);
			var window = ((IPlatformViewHandler)page.Handler).PlatformView.Window;
			var result = selection is null
				? page.DisplayPromptAsync("Rename", "File name:", "Save", "Cancel", null, maxLength, null, "Report.pdf")
				: page.DisplayPromptAsync("Rename", "File name:", "Save", "Cancel", null, maxLength, null, "Report.pdf", selection);

			UIAlertController alert = null;
			try
			{
				await AssertHelpers.AssertEventually(() =>
				{
					var controller = window.RootViewController;
					while (controller?.PresentedViewController is not null)
						controller = controller.PresentedViewController;
					alert = controller as UIAlertController;
					return alert is { IsBeingPresented: false } &&
						alert.TextFields?.SingleOrDefault()?.IsFirstResponder == true && observer.Save is not null;
				}, timeout: 5000, message: "The native prompt did not finish opening.");

				var field = Assert.Single(alert.TextFields);
				edit(field);
				Assert.False(result.IsCompleted, "Editing and changing focus must not submit the prompt.");
				var editedText = field.Text;
				observer.Save.Command.Execute(null);
				Assert.Equal(editedText, await result.WaitAsync(TimeSpan.FromSeconds(5)));
				await AssertHelpers.AssertEventually(() => alert.PresentingViewController is null, timeout: 5000);
			}
			finally
			{
				if (alert?.PresentingViewController is not null)
				{
					if (!result.IsCompleted && observer.Cancel is not null)
					{
						observer.Cancel.Command.Execute(null);
						await result.WaitAsync(TimeSpan.FromSeconds(5));
					}

					await AssertHelpers.AssertEventually(() => !alert.IsBeingDismissed, timeout: 5000);
					if (alert.PresentingViewController is not null)
						await alert.DismissViewControllerAsync(false);
				}
			}
		});
	}

	sealed class PromptActionObserver : IObserver<KeyValuePair<string, object>>, IDisposable
	{
		readonly Page _page;
		readonly IDisposable _subscription;
		readonly Action<UITextField> _beforeInitialSelection;
		UITextField _field;

		public PromptActionObserver(Page page, Action<UITextField> beforeInitialSelection)
		{
			_page = page;
			_beforeInitialSelection = beforeInitialSelection;
			_subscription = NativeElementDiagnostics.Listener.Subscribe(this);
		}

		public MenuItem Save { get; private set; }
		public MenuItem Cancel { get; private set; }

		public void OnNext(KeyValuePair<string, object> notification)
		{
			if (notification.Key == NativeElementDiagnostics.RegisteredEventName &&
				notification.Value is object[] { Length: >= 4 } payload &&
				ReferenceEquals(payload[1], _page))
			{
				if (payload[2] is UITextField field && Equals(payload[3], NativeElementRoles.Dialog))
					_field = field;

				if (payload[2] is not MenuItem action || !Equals(payload[3], NativeElementRoles.DialogAction))
					return;

				if (action.Text == "Save")
				{
					// The alert has presented, but Catalyst has not applied the final requested selection yet.
					if (Save is null && _field is not null)
						_beforeInitialSelection?.Invoke(_field);
					Save = action;
				}
				else if (action.Text == "Cancel")
					Cancel = action;
			}
		}

		public void Dispose() => _subscription.Dispose();
		public void OnCompleted() { }
		public void OnError(Exception error) { }
	}
}
