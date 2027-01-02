#nullable enable
using System;
using System.Threading.Tasks;
using Android.App;
using Android.Content;
using static Android.Content.ClipboardManager;

namespace Microsoft.Maui.ApplicationModel.DataTransfer
{
	partial class ClipboardImplementation : IClipboard
	{
		static ClipboardManager? clipboardManager;

		static ClipboardManager? ClipboardManager =>
			clipboardManager ??= Application.Context.GetSystemService(Context.ClipboardService) as ClipboardManager;

		ClipboardChangeListener? clipboardListener;

		ClipboardChangeListener ClipboardListener =>
			clipboardListener ??= new ClipboardChangeListener(this);

		public Task SetTextAsync(string? text)
		{
			if (ClipboardManager is not null)
				ClipboardManager.PrimaryClip = ClipData.NewPlainText("Text", text ?? string.Empty);

			return Task.CompletedTask;
		}

		public bool HasText
		{
			get
			{
				// Reading the clip itself can trigger Android's clipboard access notification.
				var description = ClipboardManager?.PrimaryClipDescription;
				if (description is null)
				{
					return false;
				}

				for (var i = 0; i < description.MimeTypeCount; i++)
				{
					var mimeType = description.GetMimeType(i);
					if (mimeType is not ("text/vnd.android.intent" or "text/uri-list") &&
						mimeType?.StartsWith("text/", StringComparison.Ordinal) == true)
					{
						return true;
					}
				}

				return false;
			}
		}

		public Task<string?> GetTextAsync() =>
			Task.FromResult(ClipboardManager?.PrimaryClip?.GetItemAt(0)?.Text);

		void StartClipboardListeners()
			=> ClipboardManager?.AddPrimaryClipChangedListener(ClipboardListener);

		void StopClipboardListeners()
			=> ClipboardManager?.RemovePrimaryClipChangedListener(ClipboardListener);
	}

	class ClipboardChangeListener : Java.Lang.Object, IOnPrimaryClipChangedListener
	{
		ClipboardImplementation clipboard;

		/// <summary>
		/// Initializes a new instance of the <see cref="ClipboardChangeListener"/> class.
		/// </summary>
		/// <param name="clipboard">An instance of <see cref="ClipboardImplementation"/> that will be used to listen for changes.</param>
		public ClipboardChangeListener(ClipboardImplementation clipboard)
		{
			this.clipboard = clipboard;
		}

		void IOnPrimaryClipChangedListener.OnPrimaryClipChanged() =>
			clipboard.OnClipboardContentChanged();
	}
}
