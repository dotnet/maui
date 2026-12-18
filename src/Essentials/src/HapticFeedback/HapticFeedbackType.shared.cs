namespace Microsoft.Maui.Devices
{
	/// <summary>
	/// Enumerates the possible types of <see cref="IHapticFeedback"/> response.
	/// </summary>
	/// <remarks>
	/// Each type uses the closest haptic feedback that the platform provides. Platforms with fewer distinct
	/// haptic effects than types play the same effect for some of them; for example, Android has no dedicated
	/// warning feedback and no soft or rigid impact feedback.
	/// </remarks>
	public enum HapticFeedbackType
	{
		/// <summary>The haptic feedback that belongs to a click/tap action.</summary>
		Click,

		/// <summary>The haptic feedback that belongs to a long press action.</summary>
		LongPress,

		/// <summary>The haptic feedback that indicates a selection change, for example when a picker moves to the next value.</summary>
		Selection,

		/// <summary>The haptic feedback that indicates that a task or action succeeded.</summary>
		Success,

		/// <summary>The haptic feedback that indicates that a task or action produced a warning.</summary>
		Warning,

		/// <summary>The haptic feedback that indicates that a task or action failed.</summary>
		Error,

		/// <summary>The haptic feedback for a collision between small or lightweight user interface elements.</summary>
		LightImpact,

		/// <summary>The haptic feedback for a collision between moderately sized user interface elements.</summary>
		MediumImpact,

		/// <summary>The haptic feedback for a collision between large or heavy user interface elements.</summary>
		HeavyImpact,

		/// <summary>The haptic feedback for a collision between soft, flexible user interface elements.</summary>
		SoftImpact,

		/// <summary>The haptic feedback for a collision between hard, rigid user interface elements.</summary>
		RigidImpact
	}
}
