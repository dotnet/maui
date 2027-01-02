using Microsoft.Maui.Graphics;

namespace Microsoft.Maui
{
	internal interface ICheckBoxContent
	{
		object? Content { get; }
	}

	/// <summary>
	/// Represents a View which allows the user to select a binary choice.
	/// </summary>
	public interface ICheckBox : IView
	{
		/// <summary>
		/// Gets a value that indicates whether the CheckBox is checked.
		/// </summary>
		bool IsChecked { get; set; }

		/// <summary>
		/// Gets the CheckBox Foreground Paint.
		/// </summary>
		Paint? Foreground { get; }
	}
}