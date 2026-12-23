using System;
using Android.Widget;

namespace Microsoft.Maui.Platform
{
	/// <summary>
	/// Reports platform text changes of an <see cref="EditText"/> as strings, without marshaling
	/// the platform text when it equals the text set through <see cref="SetTextIfChanged"/>.
	/// </summary>
	sealed class MauiTextChangedWatcher : PlatformTextWatcher
	{
		readonly Action<string?> _onTextChanged;
		string? _programmaticText;

		public MauiTextChangedWatcher(Action<string?> onTextChanged)
		{
			_onTextChanged = onTextChanged;
		}

		/// <summary>
		/// Sets the text unless the <see cref="EditText"/> already contains it.
		/// </summary>
		/// <returns><see langword="true"/> if the text was set.</returns>
		public bool SetTextIfChanged(EditText editText, string? text)
		{
			var previous = _programmaticText;
			_programmaticText = text ?? string.Empty;
			try
			{
				return SetTextIfChanged(editText, text, this);
			}
			finally
			{
				_programmaticText = previous;
			}
		}

		protected override void OnPlatformTextChanged(string? text) =>
			_onTextChanged(text);

		protected override void OnProgrammaticTextChanged() =>
			_onTextChanged(_programmaticText);
	}
}
