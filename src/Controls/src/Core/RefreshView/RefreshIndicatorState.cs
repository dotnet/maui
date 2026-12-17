#nullable enable
using System.Diagnostics.CodeAnalysis;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// Describes the visual phase of a custom <see cref="RefreshView"/> indicator.
	/// </summary>
	[Experimental(RefreshViewDiagnostics.Experimental)]
	public enum RefreshIndicatorState
	{
		/// <summary>The indicator is hidden.</summary>
		Idle,

		/// <summary>The user is pulling, or a cancelled pull is animating back. <see cref="RefreshIndicatorContext.Progress"/> tracks the pull.</summary>
		Pulling,

		/// <summary>
		/// The pull has reached the refresh threshold; releasing now starts a refresh.
		/// Only reported on Android and Windows. Templates should not depend on it.
		/// </summary>
		Armed,

		/// <summary>A refresh is in progress.</summary>
		Refreshing,

		/// <summary>
		/// The refresh has finished and the indicator is animating away.
		/// Only reported on Android. Templates should not depend on it.
		/// </summary>
		Completing,
	}
}
