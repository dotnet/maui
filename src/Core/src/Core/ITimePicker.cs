using System;

namespace Microsoft.Maui;

/// <summary>
/// Represents a <see cref="IView"/> that allows the user to select a time.
/// </summary>
public interface ITimePicker : IView, ITextStyle, IInputBorder
{
	/// <summary>
	/// Gets or sets a value indicating whether the dropdown is currently open.
	/// </summary>
	/// <value>
	/// <c>true</c> if the dropdown is currently open and visible; otherwise, <c>false</c>.
	/// </value>
	/// <remarks>
	/// Setting this property programmatically will open or close the dropdown.
	/// Controls may also update this property when the dropdown is opened or closed through user interaction.
	/// </remarks>
	bool IsOpen { get => false; set { } }

	/// <summary>
	/// The format of the time to display to the user.
	/// </summary>
	string Format { get; }

	/// <summary>
	/// Gets or sets the selected time.
	/// </summary>
	TimeSpan? Time { get; set; }
}