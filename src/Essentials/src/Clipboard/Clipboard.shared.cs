#nullable enable
using System;
using System.Threading.Tasks;

namespace Microsoft.Maui.ApplicationModel.DataTransfer
{
	/// <summary>
	/// Provides a way to work with text on the device clipboard.
	/// </summary>
	public interface IClipboard
	{
		/// <summary>
		/// Gets a value indicating whether there is any text on the clipboard.
		/// </summary>
		/// <remarks>On Android, this checks the clip's advertised formats without reading its contents. A value of <see langword="true"/> does not guarantee that <see cref="GetTextAsync"/> returns a nonempty string.</remarks>
		bool HasText { get; }

		/// <summary>
		/// Sets the contents of the clipboard to be the specified text.
		/// </summary>
		/// <param name="text">The text to put on the clipboard.</param>
		/// <returns>A <see cref="Task"/> object with the current status of the asynchronous operation.</returns>
		/// <remarks>This method returns immediately and does not guarantee that the text is on the clipboard by the time this method returns.</remarks>
		Task SetTextAsync(string? text);

		/// <summary>
		/// Returns any text that is on the clipboard.
		/// </summary>
		/// <returns>Text content that is on the clipboard, or <see langword="null"/> if there is none.</returns>
		Task<string?> GetTextAsync();

		/// <summary>
		/// Occurs when the clipboard content changes.
		/// </summary>
		event EventHandler<EventArgs> ClipboardContentChanged;
	}

	/// <summary>
	/// Provides a way to work with text on the device clipboard.
	/// </summary>
	public static class Clipboard
	{
		/// <summary>
		/// Sets the contents of the clipboard to be the specified text.
		/// </summary>
		/// <param name="text">The text to put on the clipboard.</param>
		/// <returns>A <see cref="Task"/> object with the current status of the asynchronous operation.</returns>
		/// <remarks>This method returns immediately and does not guarantee that the text is on the clipboard by the time this method returns.</remarks>
		public static Task SetTextAsync(string? text)
			=> Default.SetTextAsync(text ?? string.Empty);

		/// <summary>
		/// Gets a value indicating whether there is any text on the clipboard.
		/// </summary>
		/// <inheritdoc cref="IClipboard.HasText" path="/remarks" />
		public static bool HasText
			=> Default.HasText;

		/// <summary>
		/// Returns any text that is on the clipboard.
		/// </summary>
		/// <returns>Text content that is on the clipboard, or <see langword="null"/> if there is none.</returns>
		public static Task<string?> GetTextAsync()
			=> Default.GetTextAsync();

		/// <summary>
		/// Occurs when the clipboard content changes.
		/// </summary>
		public static event EventHandler<EventArgs> ClipboardContentChanged
		{
			add => Default.ClipboardContentChanged += value;
			remove => Default.ClipboardContentChanged -= value;
		}

		static IClipboard? defaultImplementation;

		/// <summary>
		/// Provides the default implementation for static usage of this API.
		/// </summary>
		public static IClipboard Default =>
			EssentialsImplementation.GetOrCreate(ref defaultImplementation, static () => new ClipboardImplementation());

		internal static void SetDefault(IClipboard? implementation) =>
			EssentialsImplementation.Set(ref defaultImplementation, implementation);
	}

	partial class ClipboardImplementation : IClipboard
	{
		event EventHandler<EventArgs>? ClipboardContentChangedInternal;

		public event EventHandler<EventArgs> ClipboardContentChanged
		{
			add
			{
				if (ClipboardContentChangedInternal == null)
					StartClipboardListeners();
				ClipboardContentChangedInternal += value;
			}
			remove
			{
				ClipboardContentChangedInternal -= value;
				if (ClipboardContentChangedInternal == null)
					StopClipboardListeners();
			}
		}

		internal void OnClipboardContentChanged() =>
			ClipboardContentChangedInternal?.Invoke(this, EventArgs.Empty);
	}
}
