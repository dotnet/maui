#nullable enable
using System;

namespace Microsoft.Maui.Controls
{
	/// <summary>Event args for the <see cref="TriStateCheckbox.CheckedChanged"/> event.</summary>
	public class StateChangedEventArgs : EventArgs
	{
		/// <summary>Creates a new <see cref="StateChangedEventArgs"/>.</summary>
		/// <param name="value">The new state: true (checked), null (indeterminate), or false (unchecked).</param>
		public StateChangedEventArgs(bool? value)
		{
			Value = value;
		}

		/// <summary>Gets the new state: true (checked), null (indeterminate), or false (unchecked).</summary>
		public bool? Value { get; }
	}
}
