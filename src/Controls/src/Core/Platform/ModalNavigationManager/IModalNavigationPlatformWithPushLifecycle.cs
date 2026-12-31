#nullable enable

using System;
using System.Threading.Tasks;

namespace Microsoft.Maui.Controls.Platform
{
	/// <summary>Provides terminal notifications for individual modal presentation attempts.</summary>
	/// <remarks>
	/// <para>The framework calls the overload accepting an attempt instead of the inherited push method.
	/// A pop of that unpublished request is deferred until the attempt terminates. Navigation dependent
	/// on that pop waits for it to finish. When a queued push's platform callback returns an incomplete
	/// task, its successor can start before that task finishes.</para>
	/// <para>After a successful platform push, the framework calls
	/// <see cref="OnModalPushCompleted"/> when publication begins or the push is abandoned. On an
	/// abandoned push, the platform must release the accepted native presentation. If the platform
	/// push fails, its attempt completes as <see cref="ModalNavigationPushOutcome.Aborted"/> and the
	/// platform must clean it up itself; the framework does not call
	/// <see cref="OnModalPushCompleted"/> for that failure. A previously published logical request
	/// remains available for a later presentation attempt.</para>
	/// <para>Window destruction or handler replacement can deliver an invalidated outcome while the
	/// platform push is still pending. The platform must release a presentation that completes after
	/// invalidation. If scope teardown occurs during publication, the published callback can follow
	/// platform disposal. Callbacks run on the UI thread. From a push callback, the platform must not
	/// synchronously wait for or asynchronously await a pop tied to that unfinished push, or navigation
	/// queued behind that pop. The completion callback must not synchronously wait for the attempt or
	/// deferred navigation. Callback exceptions fault the owning operation; if the operation also
	/// failed, both exceptions are reported.</para>
	/// </remarks>
	public interface IModalNavigationPlatformWithPushLifecycle : IModalNavigationPlatform
	{
		/// <summary>Presents a modal as part of the specified attempt.</summary>
		Task PushModalAsync(Page modal, bool animated, ModalNavigationPushAttempt attempt);

		/// <summary>Notifies the platform of publication, abandonment, or window scope invalidation.</summary>
		void OnModalPushCompleted(ModalNavigationPushAttempt attempt, ModalNavigationPushOutcome outcome);
	}

	/// <summary>Identifies one modal presentation attempt.</summary>
	public sealed class ModalNavigationPushAttempt
	{
		readonly TaskCompletionSource<ModalNavigationPushOutcome> _completion =
			new(TaskCreationOptions.RunContinuationsAsynchronously);

		internal ModalNavigationPushAttempt(Page page) => Page = page;

		/// <summary>Gets the page presented by this attempt.</summary>
		public Page Page { get; }

		/// <summary>Gets a task that completes after the terminal callback has returned, if one is called.</summary>
		public Task<ModalNavigationPushOutcome> Completion => _completion.Task;

		internal void Complete(ModalNavigationPushOutcome outcome) => _completion.TrySetResult(outcome);
	}

	/// <summary>Describes how a modal presentation attempt ended.</summary>
	public enum ModalNavigationPushOutcome
	{
		/// <summary>The framework began publishing the modal.</summary>
		Published,
		/// <summary>The attempt ended before publication, including when the platform push failed.</summary>
		Aborted,
		/// <summary>The owning window scope was invalidated.</summary>
		Invalidated
	}
}
