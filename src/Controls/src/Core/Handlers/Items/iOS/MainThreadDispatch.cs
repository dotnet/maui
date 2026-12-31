using System;
using Foundation;

namespace Microsoft.Maui.Controls.Handlers.Items
{
	/// <summary>
	/// State-passing wrappers for main-thread dispatch. Callers pass static callbacks, so they declare no
	/// closure and allocate nothing when they don't dispatch; only these wrappers allocate one.
	/// </summary>
	static class MainThreadDispatch
	{
		/// <summary>Queues <paramref name="callback"/> on the main run loop, also when called from the UI thread.</summary>
		internal static void BeginInvokeOnMainRunLoop<TState>(TState state, Action<TState> callback) =>
			NSRunLoop.Main.BeginInvokeOnMainThread(() => callback(state));

		/// <summary>Queues <paramref name="callback"/> with <see cref="ApplicationModel.MainThread.BeginInvokeOnMainThread"/>.</summary>
		internal static void BeginInvokeOnMainThread<TState>(TState state, Action<TState> callback) =>
			ApplicationModel.MainThread.BeginInvokeOnMainThread(() => callback(state));
	}
}
