using System;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// Arguments for the <see cref="PointerGestureRecognizer.PointerWheelChanged"/> event.
	/// </summary>
	/// <remarks>
	/// <para>
	/// Positive <see cref="DeltaY"/> values indicate that the wheel was rotated forward (away from the user), and
	/// positive <see cref="DeltaX"/> values indicate that the wheel was tilted (or scrolled) to the right.
	/// </para>
	/// <para>
	/// The magnitude of the deltas is platform-specific. On Windows the values are reported in wheel delta units
	/// (typically 120 per wheel notch). On Mac Catalyst and iPadOS the values are reported in points and are continuous
	/// when using a trackpad or Magic Mouse; the direction honors the user's system scrolling preference.
	/// </para>
	/// </remarks>
	public class PointerWheelChangedEventArgs : PointerEventArgs
	{
		/// <summary>
		/// Initializes a new instance of the <see cref="PointerWheelChangedEventArgs"/> class.
		/// </summary>
		/// <param name="deltaX">The horizontal wheel delta.</param>
		/// <param name="deltaY">The vertical wheel delta.</param>
		public PointerWheelChangedEventArgs(double deltaX, double deltaY)
		{
			DeltaX = deltaX;
			DeltaY = deltaY;
		}

		internal PointerWheelChangedEventArgs(Func<IElement?, Point?>? getPosition, PlatformPointerEventArgs? platformArgs, double deltaX, double deltaY)
			: base(getPosition, platformArgs)
		{
			DeltaX = deltaX;
			DeltaY = deltaY;
		}

		/// <summary>
		/// Gets the horizontal wheel delta. Positive values indicate scrolling to the right.
		/// </summary>
		public double DeltaX { get; }

		/// <summary>
		/// Gets the vertical wheel delta. Positive values indicate the wheel was rotated forward (away from the user).
		/// </summary>
		public double DeltaY { get; }

		/// <summary>
		/// Gets or sets a value indicating whether the wheel event has been handled.
		/// </summary>
		/// <remarks>
		/// On Windows, setting this to <see langword="true"/> marks the native wheel event as handled for
		/// subsequent routed handlers. It cannot undo scrolling already performed by a child scroll control.
		/// Parent <see cref="PointerGestureRecognizer"/> instances can still receive handled wheel events.
		/// This property has no effect on other platforms.
		/// </remarks>
		public bool Handled { get; set; }
	}
}
