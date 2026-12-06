using System;
using System.Threading.Tasks;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Controls.Platform;
using Microsoft.UI.Xaml.Controls;
using Xunit;

namespace Microsoft.Maui.DeviceTests;

[Collection(ControlsHandlerTestBase.RunInNewWindowCollection)]
public class PromptSelectionTests : ControlsHandlerTestBase
{
	[Theory]
	[InlineData(0, 6, "X.pdf")]
	[InlineData(6, 0, "ReportX.pdf")]
	[InlineData(6, int.MaxValue, "ReportX")]
	public Task PromptAppliesFixedSelection(int start, int length, string expected)
	{
		var page = new ContentPage();
		return CreateHandlerAndAddToWindow(page, async () =>
		{
			var dialog = CreatePrompt(page, new PromptTextSelection(start, length));
			await WithOpenPrompt(dialog, () =>
			{
				dialog.TextBoxInput.SelectedText = "X";
				Assert.Equal(expected, dialog.TextBoxInput.Text);
			});
		});
	}

	[Fact]
	public Task PromptWithoutSelectionPreservesSelectionOnOpen()
	{
		var page = new ContentPage();
		return CreateHandlerAndAddToWindow(page, async () =>
		{
			var dialog = CreatePrompt(page, null);
			// Keep first focus off the input so WinUI doesn't replace the seeded selection on focus.
			dialog.DefaultButton = ContentDialogButton.Primary;
			dialog.TextBoxInput.IsTabStop = false;
			dialog.TextBoxInput.Select(0, 6);

			await WithOpenPrompt(dialog, () =>
			{
				Assert.Equal(0, dialog.TextBoxInput.SelectionStart);
				Assert.Equal(6, dialog.TextBoxInput.SelectionLength);
				dialog.TextBoxInput.SelectedText = "X";
				Assert.Equal("X.pdf", dialog.TextBoxInput.Text);
			});
		});
	}

	[Fact]
	public Task PromptAppliesUpdatedSelectionOnReopen()
	{
		var page = new ContentPage();
		return CreateHandlerAndAddToWindow(page, async () =>
		{
			var dialog = CreatePrompt(page, PromptTextSelection.FromPreset(PromptTextSelection.None));
			await WithOpenPrompt(dialog, () =>
			{
				Assert.Equal(dialog.Input.Length, dialog.TextBoxInput.SelectionStart);
				Assert.Equal(0, dialog.TextBoxInput.SelectionLength);
			});

			dialog.Input = "Report.pdf";
			dialog.InitialSelection = new PromptTextSelection(0, 6);
			await WithOpenPrompt(dialog, () =>
			{
				Assert.Equal(0, dialog.TextBoxInput.SelectionStart);
				Assert.Equal(6, dialog.TextBoxInput.SelectionLength);
			});
		});
	}

	static PromptDialog CreatePrompt(ContentPage page, PromptTextSelection selection) => new()
	{
		XamlRoot = ((IPlatformViewHandler)page.Handler).PlatformView.XamlRoot,
		Input = "Report.pdf",
		InitialSelection = selection
	};

	static async Task WithOpenPrompt(PromptDialog dialog, Action verify)
	{
		var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		void OnOpened(ContentDialog sender, ContentDialogOpenedEventArgs args) => opened.TrySetResult();
		dialog.Opened += OnOpened;
		try
		{
			var closed = dialog.ShowAsync().AsTask();
			try
			{
				await opened.Task.WaitAsync(TimeSpan.FromSeconds(5));
				verify();
			}
			finally
			{
				dialog.Hide();
				await closed.WaitAsync(TimeSpan.FromSeconds(5));
			}
		}
		finally
		{
			dialog.Opened -= OnOpened;
		}
	}
}
