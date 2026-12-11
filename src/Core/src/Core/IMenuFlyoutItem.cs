using System.Collections.Generic;

namespace Microsoft.Maui
{
	/// <summary>
	/// Represents a command in a MenuFlyout view.
	/// </summary>
	public interface IMenuFlyoutItem : IMenuElement
	{
		/// <summary>
		/// Represents a shortcut key for a MenuItem.
		/// </summary>
		IReadOnlyList<IKeyboardAccelerator>? KeyboardAccelerators => null;
	}
}
