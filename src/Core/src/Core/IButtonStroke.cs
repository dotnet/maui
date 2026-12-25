using Microsoft.Maui.Graphics;

namespace Microsoft.Maui
{
	/// <summary>
	/// Provides functionality to be able to customize a Button border.
	/// </summary>
	public interface IButtonStroke
	{
		/// <summary>
		/// Gets a color that describes the border stroke color of the button.
		/// </summary>
		Color StrokeColor { get; }

		/// <summary>
		/// Gets or sets the width of the border.
		/// </summary>
		double StrokeThickness { get; }

		/// <summary>
		/// Gets the corner radius for each corner of the button, in device-independent units.
		/// </summary>
		/// <remarks>
		/// A negative value for a corner means the platform's default radius is used for that corner.
		/// When all four corners are negative, the platform's default button shape is left untouched.
		/// </remarks>
		CornerRadius CornerRadius { get; }
	}
}