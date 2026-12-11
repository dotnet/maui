using Microsoft.Maui.Graphics;

namespace Microsoft.Maui
{
	/// <summary>Represents a view that supports checked, indeterminate, and unchecked states.</summary>
	public interface ITriStateCheckbox : IView
	{
		/// <summary>Gets or sets true (checked), null (indeterminate), or false (unchecked).</summary>
		bool? IsChecked { get; set; }

		/// <summary>
		/// Gets or sets whether activation and <see cref="Toggle"/> include the indeterminate state.
		/// When disabled, null assignments and existing indeterminate values become unchecked.
		/// </summary>
		bool TriState { get; set; }

		/// <summary>Gets the checkbox foreground paint.</summary>
		Paint? Foreground { get; }

		/// <summary>
		/// Advances through true -> null -> false -> true when <see cref="TriState"/> is enabled;
		/// otherwise toggles between checked and unchecked. Indeterminate advances to unchecked in either mode.
		/// Called by the handler when the user activates the platform control.
		/// </summary>
		void Toggle();
	}
}
