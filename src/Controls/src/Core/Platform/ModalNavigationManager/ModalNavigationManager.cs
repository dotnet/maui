using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Dispatching;

namespace Microsoft.Maui.Controls.Platform
{
	internal partial class ModalNavigationManager : IModalNavigationHost
	{
		Window _window;
		public IReadOnlyList<Page> ModalStack => _modalPages.Pages;
		IMauiContext WindowMauiContext => _window.MauiContext;

		List<Page> _platformModalPages = new List<Page>();
		IReadOnlyList<Page> _readOnlyPlatformModalPages;
		NavigatingStepRequestList _modalPages = new NavigatingStepRequestList();

		// Animation flag for pops that were requested while the platform couldn't service them. The
		// request is removed from _modalPages as soon as the pop is requested, so without this the
		// deferred reconciliation pass has nothing left to read the caller's intent from.
		Dictionary<Page, bool> _pendingPopAnimations = new Dictionary<Page, bool>();
		// Per-navigation page transitions of dismissals the platform runs later.
		Dictionary<Page, Animations.PageTransition> _pendingPopTransitions = new Dictionary<Page, Animations.PageTransition>();

		Page? _currentPage;

		Page CurrentPlatformPage =>
			_platformModalPages.Count > 0 ? _platformModalPages[_platformModalPages.Count - 1] : (_window.Page ?? throw new InvalidOperationException("Current Window isn't loaded"));

		Page CurrentPlatformModalPage =>
			_platformModalPages.Count > 0 ? _platformModalPages[_platformModalPages.Count - 1] : throw new InvalidOperationException("Modal Stack is Empty");

		Page? CurrentPage
		{
			get
			{
				var currentPage = _modalPages.Count > 0 ? _modalPages[_modalPages.Count - 1].Page : _window.Page;

				if (currentPage is Shell shell)
					currentPage = shell.CurrentPage;

				return currentPage;
			}
		}

		// Shell takes care of firing its own Modal life cycle events
		// With shell you cam remove / add multiple modals at once
		bool FireLifeCycleEvents => _window?.Page is not Shell;

		partial void InitializePlatform();

		public ModalNavigationManager(Window window)
		{
			_window = window;
			_readOnlyPlatformModalPages = _platformModalPages.AsReadOnly();
			_window.PropertyChanged += (_, args) =>
			{
				if (args.Is(Window.PageProperty))
					SettingNewPage();
			};

			InitializePlatform();

			_window.HandlerChanging += OnWindowHandlerChanging;
			_window.HandlerChanged += OnWindowHandlerChanged;
			_window.Destroying += (_, _) =>
			{
				ClearModalPages(platform: true);

				// Teardown is terminal for the override: it must not come back to life on the next lazy
				// access while the window is being torn down. Only attaching a new handler (which brings
				// a new service scope, e.g. an Android activity recreation) re-enables resolution.
				var platformOverride = _platformOverride;
				_destroyed = true;
				InvalidateWindowScope();
				DisposePlatformOverride(platformOverride);
			};
		}

		IModalNavigationPlatform? _platformOverride;
		ILogger<ModalNavigationManager>? _platformOverrideLogger;

		// Latched once resolution has been attempted, so the factory is consulted exactly once per
		// window scope. It is also set (with a null override) to *block* resolution while the window is
		// between handlers, because during that window _window.Handler still points at the outgoing
		// handler and resolving would latch the scope that is going away.
		bool _platformOverrideResolved;

		// True only when resolution completed for the current scope without an override. A null
		// _platformOverride while this is false means routing is unavailable, not that the built-in
		// platform should be used.
		bool _useBuiltInPlatform;

		// Terminal after Window.Destroying. Cleared only when a new handler is installed.
		bool _destroyed;

		// Bumped whenever the window's service scope changes or goes away. Work queued against an older
		// generation is stale and must be dropped rather than run against a disconnected scope.
		int _scopeGeneration;
		int ScopeGeneration => Volatile.Read(ref _scopeGeneration);
		TaskCompletionSource<bool> _scopeInvalidated = new(TaskCreationOptions.RunContinuationsAsynchronously);

		sealed class PushAttemptState
		{
			public PushAttemptState(NavigationStepRequest request, IModalNavigationPlatformWithPushLifecycle platform, int generation)
			{
				Request = request;
				Platform = platform;
				Generation = generation;
				Attempt = new ModalNavigationPushAttempt(request.Page);
			}

			public NavigationStepRequest Request { get; }
			public IModalNavigationPlatformWithPushLifecycle Platform { get; }
			public int Generation { get; }
			public ModalNavigationPushAttempt Attempt { get; }
			public TaskCompletionSource<bool> Invalidated { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
			public bool Publishing { get; set; }
			public bool PublicationStarted { get; set; }
			public bool PlatformSucceeded { get; set; }
			public bool ResyncRequested { get; set; }
			public int PlatformIndex { get; set; } = -1;
			public bool Completed { get; set; }
			public Exception? CallbackException { get; set; }
		}

		readonly List<PushAttemptState> _activePushAttempts = new();
		readonly List<PushAttemptState> _abortingPushCallbacks = new();
		readonly List<NavigationStepRequest> _deferredPopTargets = new();
		readonly HashSet<NavigationStepRequest> _syncBlockedByDeferredPop = new();
		readonly Dictionary<NavigationStepRequest, Page?> _unpublishedPushes = new();
		Task _queuedModalOperation = Task.CompletedTask;
		int _queuedModalOperationCount;

		sealed class QueueExecution
		{
			public bool Active { get; set; } = true;
		}

		sealed class PlatformPushScope
		{
			public PlatformPushScope(QueueExecution owner) => Owner = owner;
			public QueueExecution Owner { get; }
			public bool Active { get; set; } = true;
		}

		readonly AsyncLocal<QueueExecution?> _executingQueuedOperation = new();
		readonly AsyncLocal<PlatformPushScope?> _platformPushScope = new();
		object? _runningQueuedOperation;
		int _queuedCallbackDepth;

		bool IsNavigationCallback =>
			(_platformPushScope.Value is { Active: true } scope && scope.Owner.Active) ||
			(_executingQueuedOperation.Value?.Active == true && _queuedCallbackDepth > 0);

		bool HasEarlierQueuedOperation => _queuedModalOperationCount > 0 && !IsNavigationCallback;

		bool HasDeferredPopFor(Page page)
		{
			foreach (var request in _deferredPopTargets)
				if (ReferenceEquals(request.Page, page))
					return true;
			return false;
		}

		T InvokeQueuedCallback<T>(Func<T> callback)
		{
			bool executing = _executingQueuedOperation.Value?.Active == true;
			if (executing)
				_queuedCallbackDepth++;
			try
			{
				return callback();
			}
			finally
			{
				if (executing)
					_queuedCallbackDepth--;
			}
		}

		void InvokeQueuedCallback(Action callback) => InvokeQueuedCallback(() =>
		{
			callback();
			return true;
		});

		Task InvokePlatformPushCallback(Func<Task> callback, QueueExecution? owner)
		{
			if (owner is null)
				return InvokeQueuedCallback(callback);

			var previous = _platformPushScope.Value;
			var scope = new PlatformPushScope(owner);
			_platformPushScope.Value = scope;
			try
			{
				return CompletePlatformPushCallbackAsync(InvokeQueuedCallback(callback), scope);
			}
			catch
			{
				scope.Active = false;
				throw;
			}
			finally
			{
				_platformPushScope.Value = previous;
			}
		}

		static async Task CompletePlatformPushCallbackAsync(Task task, PlatformPushScope scope)
		{
			try
			{
				await task;
			}
			finally
			{
				scope.Active = false;
			}
		}

		// The page handler the current override (or the built-in platform) has been notified about.
		IElementHandler? _pageAttachedNotifiedForHandler;

		void InvalidateWindowScope()
		{
			Interlocked.Increment(ref _scopeGeneration);
			SignalScopeInvalidated();

			// Block resolution until a new handler is actually installed.
			_platformOverride = null;
			_platformOverrideResolved = true;
			_useBuiltInPlatform = false;
			_pageAttachedNotifiedForHandler = null;
			foreach (var attempt in _activePushAttempts.ToArray())
			{
				if (attempt.PublicationStarted)
					continue;
				attempt.Invalidated.TrySetResult(true);
				FinishPushAttempt(attempt, ModalNavigationPushOutcome.Invalidated);
			}
		}

		void SignalScopeInvalidated()
		{
			var previous = _scopeInvalidated;
			_scopeInvalidated = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
			previous.TrySetResult(true);
		}

		// Resolved lazily because a Window is constructed long before it has a handler, and therefore
		// long before it has a service scope to resolve from. Resolution latches only once the window
		// scope is available so that a factory registered by an external backend is always seen.
		IModalNavigationPlatform? PlatformOverride
		{
			get
			{
				if (_platformOverrideResolved || _destroyed)
					return _platformOverride;

				// The window handler's IMauiContext is the per-window service scope, so the platform
				// instance created here is inherently isolated to this window.
				var services = _window.Handler?.MauiContext?.Services;
				if (services is null)
					return null;

				try
				{
					_platformOverrideLogger = services.CreateLogger<ModalNavigationManager>();
					_platformOverride = services
						.GetService<IModalNavigationPlatformFactory>()?
						.CreateModalNavigationPlatform(this);
				}
				catch (Exception exception)
				{
					// A throwing factory must not surface from whatever arbitrary call site happened to
					// touch this property first (a property getter reached during a sync, a lifecycle
					// event, ...). Log it and fall back to the built-in platform permanently: retrying on
					// every access would turn a broken registration into a storm of exceptions.
					_platformOverrideLogger?
						.LogError(exception, "IModalNavigationPlatformFactory threw while creating the modal navigation platform. Falling back to the built-in platform for this window.");

					_platformOverride = null;
				}
				finally
				{
					_platformOverrideResolved = true;
					_useBuiltInPlatform = _platformOverride is null;
				}

				// The page handler may already have been attached before the window had a service scope
				// to resolve from, in which case PageAttached was never delivered.
				DeliverPageAttached();

				return _platformOverride;
			}
		}

		// Delivers PageAttached at most once per page handler: to the override when one is registered,
		// and to the built-in platform otherwise.
		//
		// The built-in notification is deliberately withheld until resolution has completed. Before the
		// window has a service scope we cannot yet tell whether a factory is registered, and running the
		// built-in hook then would leave an external backend with the built-in platform's hook installed
		// in addition to its own. Resolution re-delivers.
		void DeliverPageAttached()
		{
			var pageHandler = _window.Page?.Handler;

			if (pageHandler is null || ReferenceEquals(_pageAttachedNotifiedForHandler, pageHandler))
				return;

			// Resolving calls back into this method, so re-check afterwards to avoid delivering twice.
			var platformOverride = PlatformOverride;

			if (ReferenceEquals(_pageAttachedNotifiedForHandler, pageHandler))
				return;

			if (platformOverride is null && !_useBuiltInPlatform)
				return;

			_pageAttachedNotifiedForHandler = pageHandler;

			if (platformOverride is not null)
			{
				try
				{
					platformOverride.PageAttached();
				}
				catch (Exception exception)
				{
					_platformOverrideLogger?
						.LogError(exception, "IModalNavigationPlatform threw while handling page attachment.");
				}
			}
			else
				OnPageAttachedHandler();
		}

		void DisposePlatformOverride(IModalNavigationPlatform? platformOverride)
		{
			_platformOverride = null;

			// A replacement instance has to be told about the current page handler itself.
			_pageAttachedNotifiedForHandler = null;

			try
			{
				platformOverride?.Dispose();
			}
			catch (Exception exception)
			{
				_platformOverrideLogger?
					.LogError(exception, "IModalNavigationPlatform threw while being disposed.");
			}
			finally
			{
				_platformOverrideLogger = null;
			}
		}

		Window IModalNavigationHost.Window => _window;

		IMauiContext IModalNavigationHost.MauiContext => WindowMauiContext;

		IReadOnlyList<Page> IModalNavigationHost.PlatformModalStack => _readOnlyPlatformModalPages;

		Page? IModalNavigationHost.CurrentPage => CurrentPage;

		Page IModalNavigationHost.CurrentPlatformPage => CurrentPlatformPage;

		// Deliberately does NOT include IModalNavigationPlatform.IsReady. Implementations are expected
		// to consult this from their own IsReady, so folding the override back in here would recurse
		// into an uncatchable StackOverflowException.
		bool IModalNavigationHost.IsWindowReady => IsWindowReady;

		bool IModalNavigationHost.IsBatchPopping =>
			_window.Page is Shell shell && shell.CurrentItem?.CurrentItem?.IsPoppingModalStack == true;

		bool IModalNavigationHost.IsBatchPushing =>
			_window.Page is Shell shell && shell.CurrentItem?.CurrentItem?.IsPushingModalStack == true;

		void IModalNavigationHost.RequestSync()
		{
			// Snapshot the scope this request belongs to. A request that is queued and then overtaken by
			// teardown or a handler swap must not run against the replaced or disconnected scope.
			var generation = ScopeGeneration;

			// Documented as callable from any thread. The whole reconciliation entry — readiness checks,
			// page lifecycle events and the platform push/pop calls — must run on the UI thread, so
			// marshal the entire entry point when the caller isn't already there.
			var dispatcher = TryGetWindowDispatcher();

			if (dispatcher is not null && dispatcher.IsDispatchRequired)
			{
				dispatcher.Dispatch(() => SyncModalStackFromPlatformRequest(generation));
				return;
			}

			SyncModalStackFromPlatformRequest(generation);
		}

		// Window.Dispatcher is independent of the window handler, so dispatch remains available during
		// handler teardown. A window created without any dispatcher is the documented best-effort case.
		IDispatcher? TryGetWindowDispatcher()
		{
			try
			{
				return _window.Dispatcher;
			}
			catch (InvalidOperationException)
			{
				// The window was created on a thread without a dispatcher and there is no application
				// dispatcher to fall back to. Run inline rather than dropping the request.
				return null;
			}
		}

		void SyncModalStackFromPlatformRequest(int generation)
		{
			// Drop callbacks that were queued before the window was destroyed, or before its handler was
			// replaced. Running them would repopulate modal state on a torn-down window, or drive
			// presentation through resources belonging to a scope that no longer exists.
			if (_destroyed || generation != ScopeGeneration)
				return;

			SyncModalStackWhenPlatformIsReady();
		}

		void OnWindowHandlerChanging(object? sender, HandlerChangingEventArgs e)
		{
			// If the window handler is changing the activity is being recreated
			// the window activated/resumed event will take care of syncing the platform modals
			if (e.OldHandler is not null)
			{
				ClearModalPages(platform: true);

				// The override was created against the old handler's service scope and most likely holds
				// platform views owned by it, so drop it.
				var platformOverride = _platformOverride;

				// Invalidate before calling external disposal code. A backend may call RequestSync
				// reentrantly from Dispose, and that request must not route through the built-in platform.
				InvalidateWindowScope();
				DisposePlatformOverride(platformOverride);
				return;
			}

			// _window.Handler is still the OUTGOING handler at this point, so resolution stays blocked
			// until OnWindowHandlerChanged confirms the new one is installed. Without this a reentrant
			// sync could latch an override built from the scope that is going away.
			InvalidateWindowScope();
		}

		void OnWindowHandlerChanged(object? sender, EventArgs e)
		{
			Interlocked.Increment(ref _scopeGeneration);
			SignalScopeInvalidated();

			if (_window.Handler is null)
				return;

			// A new handler brings a new service scope. This is the only path that lifts the blocked
			// state set by OnWindowHandlerChanging, and the terminal state set by teardown.
			_destroyed = false;
			_platformOverride = null;
			_platformOverrideLogger = null;
			_platformOverrideResolved = false;
			_useBuiltInPlatform = false;
			_pageAttachedNotifiedForHandler = null;
		}
		public Task<Page?> PopModalAsync()
		{
			return PopModalAsync(true);
		}

		public Task PushModalAsync(Page modal)
		{
			return PushModalAsync(modal, true);
		}

		bool syncing = false;
		int syncingGeneration = -1;
		int queuedSyncGeneration = -1;

		// Framework-side readiness only: the window and its page both have handlers. Deliberately kept
		// free of any IModalNavigationPlatform.IsReady contribution so it is safe for an override to
		// consult through IModalNavigationHost.IsWindowReady from its own IsReady.
		bool IsWindowReady =>
			_window?.Page?.Handler is not null &&
			_window.Handler is not null;

		bool IsModalReady => IsWindowReady && IsModalPlatformReady;

		// Routing layer between the cross-platform modal orchestration above and the actual
		// presentation below. When an IModalNavigationPlatformFactory is registered the resolved
		// override handles presentation; otherwise the built-in platform partials run unchanged.
		bool IsModalPlatformReady
		{
			get
			{
				var platformOverride = PlatformOverride;
				return platformOverride?.IsReady ?? (_useBuiltInPlatform && IsModalPlatformReadyCore);
			}
		}

		Task SyncModalStackWhenPlatformIsReadyAsync()
		{
			var platformOverride = PlatformOverride;
			if (platformOverride is null)
				return _useBuiltInPlatform ? SyncModalStackWhenPlatformIsReadyCoreAsync() : Task.CompletedTask;

			// An override that isn't ready is expected to call IModalNavigationHost.RequestSync when it
			// becomes ready, so there's nothing to wait on here.
			return platformOverride.IsReady ? SyncPlatformModalStackAsync() : Task.CompletedTask;
		}

		Task<Page> PopModalPlatformAsync(bool animated)
		{
			var platformOverride = PlatformOverride;
			if (platformOverride is null)
			{
				return _useBuiltInPlatform
					? PopModalPlatformCoreAsync(animated)
					: Task.FromException<Page>(new InvalidOperationException("Modal presentation is unavailable for the current window scope."));
			}

			return PopModalWithOverrideAsync(platformOverride, animated);
		}

		async Task<Page> PopModalWithOverrideAsync(IModalNavigationPlatform platformOverride, bool animated)
		{
			var modal = CurrentPlatformModalPage;
			var generation = ScopeGeneration;

			// Removed before dismissing so that CurrentPlatformPage already refers to the page being
			// revealed while the override runs. This matches the ordering of the built-in platforms.
			RemovePlatformModalAt(_platformModalPages.IndexOf(modal));

			try
			{
				await InvokeQueuedCallback(() => platformOverride.PopModalAsync(modal, animated));
			}
			catch
			{
				// The dismissal didn't take effect, so the modal is almost certainly still on screen.
				// Put it back on the platform stack: the platform stack tracks what is presented, and
				// dropping the entry here would leave a visible modal that is absent from both stacks
				// and therefore impossible to reach again. It was the top of the stack, so appending
				// restores its position and the next reconciliation pass retries the dismissal.
				if (IsCurrentPlatformScope(platformOverride, generation) &&
					!_platformModalPages.Contains(modal))
					_platformModalPages.Add(modal);

				throw;
			}

			return modal;
		}

		Task PushModalPlatformAsync(Page modal, bool animated, PushAttemptState? attempt = null, QueueExecution? owner = null)
		{
			var platformOverride = PlatformOverride;
			if (platformOverride is null)
			{
				return _useBuiltInPlatform
					? PushModalPlatformCoreAsync(modal, animated)
					: Task.FromException(new InvalidOperationException("Modal presentation is unavailable for the current window scope."));
			}

			return PushModalWithOverrideAsync(platformOverride, modal, animated, attempt, owner);
		}

		async Task PushModalWithOverrideAsync(IModalNavigationPlatform platformOverride, Page modal, bool animated, PushAttemptState? attempt, QueueExecution? owner)
		{
			var generation = ScopeGeneration;
			_platformModalPages.Add(modal);
			attempt?.PlatformIndex = _platformModalPages.Count - 1;

			try
			{
				if (attempt is null)
					await InvokePlatformPushCallback(() => platformOverride.PushModalAsync(modal, animated), owner);
				else
					await InvokePlatformPushCallback(() => attempt.Platform.PushModalAsync(modal, animated, attempt.Attempt), owner);
			}
			catch
			{
				// The presentation didn't take effect, so the modal is not on screen. The platform stack
				// tracks what is presented, so drop the entry again; the requested stack still contains
				// the modal, and the next reconciliation pass retries the presentation.
				if (IsCurrentPlatformScope(platformOverride, generation))
					RemovePlatformModalAt(attempt is null ? _platformModalPages.IndexOf(modal) : attempt.PlatformIndex);

				throw;
			}
		}

		bool IsCurrentPlatformScope(IModalNavigationPlatform platformOverride, int generation) =>
			generation == ScopeGeneration &&
			ReferenceEquals(platformOverride, _platformOverride);

		void RemovePlatformModalAt(int index)
		{
			if (index < 0 || index >= _platformModalPages.Count)
				return;

			_platformModalPages.RemoveAt(index);
			foreach (var active in _activePushAttempts)
			{
				if (active.PlatformIndex == index)
					active.PlatformIndex = -1;
				else if (active.PlatformIndex > index)
					active.PlatformIndex--;
			}
		}

		void FinishPushAttempt(PushAttemptState attempt, ModalNavigationPushOutcome outcome)
		{
			if (attempt.Completed)
				return;

			attempt.Completed = true;
			_activePushAttempts.Remove(attempt);

			// A failed platform push can be retried only while its managed request still exists.
			if (outcome == ModalNavigationPushOutcome.Aborted &&
				IsCurrentPlatformScope(attempt.Platform, attempt.Generation) &&
				(attempt.PlatformSucceeded || !_modalPages.Contains(attempt.Request)))
			{
				_abortingPushCallbacks.Add(attempt);
				if (attempt.PlatformSucceeded)
					RemovePlatformModalAt(attempt.PlatformIndex);
				if (!_platformModalPages.Contains(attempt.Request.Page))
					_pendingPopAnimations.Remove(attempt.Request.Page);
				attempt.CallbackException = RemoveUnpublishedRequest(attempt);
			}

			try
			{
				if (attempt.PlatformSucceeded || outcome == ModalNavigationPushOutcome.Invalidated)
					InvokeQueuedCallback(() => attempt.Platform.OnModalPushCompleted(attempt.Attempt, outcome));
			}
			catch (Exception exception)
			{
				attempt.CallbackException = attempt.CallbackException is null
					? exception : new AggregateException(attempt.CallbackException, exception);
			}
			finally
			{
				_abortingPushCallbacks.Remove(attempt);
				attempt.Attempt.Complete(outcome);
			}

			if (attempt.ResyncRequested && IsCurrentPlatformScope(attempt.Platform, attempt.Generation))
				SyncModalStackWhenPlatformIsReady();
		}

		Exception? RemoveUnpublishedRequest(PushAttemptState attempt)
		{
			_unpublishedPushes.Remove(attempt.Request);
			int index = _modalPages.IndexOf(attempt.Request);
			bool wasTop = index >= 0 && index == _modalPages.Count - 1;
			if (index >= 0)
				_modalPages.RemoveAt(index);
			var revealedPage = wasTop ? CurrentPage : null;
			Exception? failure = null;
			var modal = attempt.Request.Page;
			// A root replacement clears the request stack before the abandoned modal disappears.
			if (IsAbandonedModalPage(modal) &&
				((wasTop && FireLifeCycleEvents) || (index < 0 && ReferenceEquals(modal.Parent, _window))))
			{
				try
				{
					InvokeQueuedCallback(() => modal.SendDisappearing());
				}
				catch (Exception exception)
				{
					failure = exception;
				}

				try
				{
					if (revealedPage is not null && IsCurrentPlatformScope(attempt.Platform, attempt.Generation) &&
						ReferenceEquals(revealedPage, CurrentPage))
						InvokeQueuedCallback(() => revealedPage.SendAppearing());
				}
				catch (Exception exception)
				{
					failure = failure is null ? exception : new AggregateException(failure, exception);
				}
			}
			if (IsAbandonedModalPage(modal) && ReferenceEquals(modal.Parent, _window))
			{
				try
				{
					InvokeQueuedCallback(() => _window.RemoveLogicalChild(modal));
				}
				catch (Exception exception)
				{
					failure = failure is null ? exception : new AggregateException(failure, exception);
				}
			}
			return failure;
		}

		async Task PushPlatformAttemptAsync(Page modal, bool animated, PushAttemptState attempt, QueueExecution? owner = null)
		{
			var platformTask = PushModalPlatformAsync(modal, animated, attempt, owner);
			if (await Task.WhenAny(platformTask, attempt.Invalidated.Task) != platformTask)
			{
				platformTask.FireAndForget(_platformOverrideLogger, nameof(PushModalAsync));
				throw new OperationCanceledException("The modal navigation scope was invalidated.");
			}

			await platformTask;
			if (attempt.Completed)
				throw new OperationCanceledException("The modal navigation scope was invalidated.");
			attempt.PlatformSucceeded = true;
		}

		async Task PushReconciledModalAsync(NavigationStepRequest request)
		{
			bool unpublished = _unpublishedPushes.TryGetValue(request, out var previousPage);
			var generation = ScopeGeneration;
			if (PlatformOverride is not IModalNavigationPlatformWithPushLifecycle platform)
			{
				await PushModalPlatformAsync(request.Page, request.IsAnimated);
				if (unpublished && generation == ScopeGeneration)
					PublishReconciledModal(request, previousPage, generation);
				return;
			}

			var attempt = new PushAttemptState(request, platform, ScopeGeneration) { Publishing = !unpublished };
			_activePushAttempts.Add(attempt);
			Exception? failure = null;
			try
			{
				await PushPlatformAttemptAsync(request.Page, request.IsAnimated, attempt);
				if (unpublished)
					PublishReconciledModal(request, previousPage, attempt.Generation, attempt);
			}
			catch (Exception exception)
			{
				failure = attempt.Completed && attempt.Generation != ScopeGeneration
					? new OperationCanceledException("The modal navigation scope was invalidated.", exception)
					: exception;
			}
			finally
			{
				FinishPushAttempt(attempt, attempt.PlatformSucceeded && attempt.Publishing
					? ModalNavigationPushOutcome.Published : ModalNavigationPushOutcome.Aborted);
			}
			if (attempt.CallbackException is Exception callbackException)
				failure = failure is null ? callbackException : new AggregateException(failure, callbackException);
			if (failure is not null)
				ExceptionDispatchInfo.Capture(failure).Throw();
		}

		void PublishReconciledModal(NavigationStepRequest request, Page? previousPage, int generation, PushAttemptState? attempt = null)
		{
			if (!_modalPages.Contains(request))
				return;

			Exception? notificationFailure = null;
			if (FireLifeCycleEvents)
			{
				try
				{
					InvokeQueuedCallback(() => previousPage?.SendNavigatedFrom(new NavigatedFromEventArgs(CurrentPage, NavigationType.Push)));
					if (_modalPages.Contains(request) && generation == ScopeGeneration)
						InvokeQueuedCallback(() => SendModalNavigatedTo(previousPage, request));
				}
				catch (Exception exception) when (attempt is null)
				{
					// The legacy backend has accepted the modal and has no abort callback.
					// Publish its managed counterpart before reporting the notification failure.
					notificationFailure = exception;
				}
			}

			if (attempt?.Completed == true)
				throw new OperationCanceledException("The modal navigation scope was invalidated.");
			if (generation == ScopeGeneration && _modalPages.Contains(request))
			{
				if (attempt is not null)
				{
					attempt.Publishing = true;
					attempt.PublicationStarted = true;
				}
				_unpublishedPushes.Remove(request);
				try
				{
					InvokeQueuedCallback(() => _window.OnModalPushed(request.Page));
				}
				catch (Exception exception) when (notificationFailure is not null)
				{
					throw new AggregateException(notificationFailure, exception);
				}
			}
			if (notificationFailure is not null)
				ExceptionDispatchInfo.Capture(notificationFailure).Throw();
		}

		void SendModalNavigatedTo(Page? previousPage, NavigationStepRequest? unpublishedRequest)
		{
			var page = CurrentPage;
			if (page is null)
				return;

			var args = new NavigatedToEventArgs(previousPage, NavigationType.Push);
			// Only the unpublished modal can be retried if its notification fails or replaces the root.
			if (ReferenceEquals(page, unpublishedRequest?.Page))
				SendUnpublishedModalNavigatedTo(page, args);
			else
				page.SendNavigatedTo(args);
		}

		void SendUnpublishedModalNavigatedTo(Page modal, NavigatedToEventArgs args) =>
			modal.SendNavigatedTo(args,
				shouldResetNavigationState: failed => failed ? !IsModalRoot(modal) : IsAbandonedModalPage(modal));

		bool IsAbandonedModalPage(Page modal) =>
			!IsModalRoot(modal) && !_modalPages.TryGetValue(modal, out _);

		void SyncPlatformModalStack([CallerMemberName] string? callerName = null)
		{
			var logger = _window.FindMauiContext(true)?.Services?.CreateLogger<ModalNavigationManager>();
			SyncPlatformModalStackAsync().FireAndForget(logger, callerName);
		}

		void SyncModalStackWhenPlatformIsReady([CallerMemberName] string? callerName = null)
		{
			var logger = _window.FindMauiContext(true)?.Services?.CreateLogger<ModalNavigationManager>();
			SyncModalStackWhenPlatformIsReadyAsync().FireAndForget(logger, callerName);
		}

		partial void CheckPendingPlatformDismissalReady(ref bool ready);
		partial void CompletePendingModalDismissal(Page page, Exception? error);

		bool IsPendingPlatformDismissalReady
		{
			get
			{
				bool ready = false;
				CheckPendingPlatformDismissalReady(ref ready);
				return ready;
			}
		}

		// This code only processes a single sync action per call.
		// It recursively calls itself until no more sync actions are left to perform.
		//
		// A lot can change during the process of pushing/popping a page
		// i.e. Users might change the root page during an appearing event.
		// So, instead of just bull dozing through the whole sync we perform one
		// sync step then recalculate the state of affairs and then perform another
		// until no more sync operations are left.
		// Typically it's always a good idea to re-evaluate after any async operation has completed
		async Task SyncPlatformModalStackAsync()
		{
			if (!IsModalReady && !IsPendingPlatformDismissalReady)
				return;

			if (syncing)
			{
				// A handler replacement can request reconciliation while an operation from the outgoing
				// scope is still awaiting. Remember requests from the newer scope so the old operation
				// hands off even if it faults and therefore cannot set syncAgain. Same-scope requests
				// retain the existing behavior and do not turn repeated platform failures into a retry loop.
				if (ScopeGeneration != syncingGeneration)
					queuedSyncGeneration = ScopeGeneration;

				return;
			}

			bool syncAgain = false;
			var generation = ScopeGeneration;

			try
			{
				syncing = true;
				syncingGeneration = generation;

				int popTo;

				for (popTo = 0; popTo < _platformModalPages.Count && popTo < _modalPages.Count; popTo++)
				{
					if (_platformModalPages[popTo] != _modalPages[popTo].Page)
					{
						break;
					}
				}

				// This means the modal stacks are already synced so we don't have to do anything
				if (_platformModalPages.Count == _modalPages.Count && popTo == _platformModalPages.Count)
					return;

				// This ensures that appearing has fired on the final page that will be visible after 
				// the sync has finished
				CurrentPage?.SendAppearing();

				// Pop platform modal pages until we get to the point where the xplat expectation
				// matches the platform modals
				if (_platformModalPages.Count > popTo && (IsModalReady || IsPendingPlatformDismissalReady))
				{
					foreach (var attempt in _activePushAttempts)
					{
						if (!attempt.PublicationStarted && attempt.PlatformIndex == _platformModalPages.Count - 1)
						{
							attempt.ResyncRequested = true;
							return;
						}
					}
					var platformModal = CurrentPlatformModalPage;

					bool animated = false;
					if (_modalPages.TryGetValue(platformModal, out var request))
					{
						_modalPages.Remove(platformModal);
						animated = request.IsAnimated;
					}
					else if (_pendingPopAnimations.TryGetValue(platformModal, out var pendingAnimated))
					{
						// The pop was requested while the platform couldn't service it, so the request was
						// already taken off the logical stack. Without this the caller's `animated` value
						// would be lost and every deferred dismissal would be unanimated.
						animated = pendingAnimated;
					}

					// Record the intent for the duration of the attempt. It is only cleared once the
					// dismissal actually succeeds, so a failed pop that gets retried by a later pass still
					// animates the way the caller asked.
					_pendingPopAnimations[platformModal] = animated;

					// A deferred dismissal runs with the transition it was requested with.
					if (_pendingPopTransitions.TryGetValue(platformModal, out var popTransition))
						Animations.PageTransitionResolver.Restage(platformModal, Animations.NavigationTransitionKind.PopModal, popTransition);

					var page = await PopModalPlatformAsync(animated);
					_pendingPopAnimations.Remove(page);
					_pendingPopTransitions.Remove(page);
					Animations.PageTransitionResolver.DropPending(page, Animations.NavigationTransitionKind.PopModal);
					page.Parent?.RemoveLogicalChild(page);
					syncAgain = true;
				}

				if (!syncAgain)
				{
					//push any modals that need to be synced
					var i = _platformModalPages.Count;
					if (i < _modalPages.Count && IsModalReady)
					{
						var nextRequest = _modalPages[i];
						var nextPage = nextRequest.Page;
						bool animated = nextRequest.IsAnimated;

						// A deferred presentation runs with the transition it was requested with.
						Animations.PageTransitionResolver.Restage(nextPage, Animations.NavigationTransitionKind.PushModal, nextRequest.Transition);
						nextRequest.Transition = null;

						await PushModalPlatformAsync(nextPage, animated);
						Animations.PageTransitionResolver.DropPending(nextPage, Animations.NavigationTransitionKind.PushModal);
						syncAgain = true;
					}
				}
			}
			finally
			{
				var syncNewScope = queuedSyncGeneration >= 0 &&
					queuedSyncGeneration != generation;
				queuedSyncGeneration = -1;

				// Code has multiple exit points during the sync operation.
				// So we're using a try/finally to ensure that syncing always 
				// gets transitioned to false. If more exit points are added at a later point  
				// we don't have to always worry about the exit point setting syncing to false.
				syncing = false;
				syncingGeneration = -1;

				// syncAgain is only set after a successful operation so we won't hit a case here
				// where we hit an infinite loop of syncing. A newer scope's queued request is also safe
				// to run because it reconciles a different platform instance.
				if (syncAgain || syncNewScope)
				{
					await SyncModalStackWhenPlatformIsReadyAsync().ConfigureAwait(false);
				}
			}
		}

		/// <summary>The per-navigation transition a modal request waiting for the platform holds, for tests.</summary>
		internal Animations.PageTransition? GetDeferredTransition(Page page)
			=> _modalPages.TryGetValue(page, out var request) ? request.Transition : null;

		/// <summary>
		/// Brings the modal stacks in line with a modal the user dismissed on the platform, for example by swiping a sheet down.
		/// </summary>
		/// <remarks>
		/// The modal is popped like any other. If navigation code cancels the pop, the modal is presented again so that what is
		/// on screen keeps matching the modal stack. A notification for a page that is no longer a modal is ignored.
		/// </remarks>
		internal async Task OnPlatformModalDismissedAsync(Page modal, bool isBottomSheet = true)
		{
			if (!_modalPages.TryGetValue(modal, out var request))
			{
#if ANDROID
				// Navigation removed the modal while the user was dismissing it: only its platform views are left to release.
				if (_platformModalPages.Remove(modal))
				{
					OnPlatformModalRemoved(modal);
					_pendingPopAnimations.Remove(modal);
					_pendingPopTransitions.Remove(modal);
				}
				ReleasePlatformModal(modal);
#endif
				return;
			}

			var stack = ModalStack;
			bool isTop = stack[stack.Count - 1] == modal;

#if ANDROID
			// A modal is only presented over a loaded platform page, which the dismissed one no longer is, so it leaves the
			// platform stack before it is popped.
			bool removed = _platformModalPages.Remove(modal);
			if (removed)
				OnPlatformModalRemoved(modal);

			if (!isTop)
			{
				// Another modal was pushed while this one was being dismissed: it leaves the stack without disturbing the one on top.
				RemoveCoveredModal(modal);
				if (removed)
					ReleasePlatformModal(modal);

				if (_window.Page is IShellController shellController)
					shellController.UpdateCurrentState(ShellNavigationSource.Pop);

				return;
			}
#else
			if (!isTop)
				return;
#endif

			try
			{
				// For native bottom sheets, ask before Shell unwinds a NavigationPage inside the sheet.
				// Ordinary iOS modals keep raising Shell.Navigating before Window.ModalPopping.
				bool canceled = isBottomSheet && _window.OnModalPopping(modal);
				if (canceled)
					_window.OnPopCanceled();
				else if (isBottomSheet)
					_approvedModalPops.Add(request);

				if (!canceled && _window.Page is Shell shell &&
					shell.CurrentItem is ShellItem item && item.CurrentItem is ShellSection section)
				{
					// The modal might host a NavigationPage, so popping isn't enough: build the location Shell has once the
					// modal is removed and navigate there.
					var content = section.CurrentItem;
					var sectionStack = new List<Page>(section.Stack);
					var modalStack = new List<Page>(section.Navigation.ModalStack);
					if (modalStack.Count > 0)
						modalStack.RemoveAt(modalStack.Count - 1);

					var modalNavigationStacks = new List<Page>[modalStack.Count];
					for (int i = 0; i < modalStack.Count; i++)
						modalNavigationStacks[i] = new List<Page>(modalStack[i].Navigation.NavigationStack);

					var result = ShellNavigationManager.GetNavigationParameters(
						item,
						section,
						content,
						sectionStack,
						modalStack,
						isBottomSheetDismissal: isBottomSheet);

					// Replaying the captured route could undo a new Shell selection or restore a removed page.
					result.DismissalStillApplies = () => IsTopModalRequest(request) && SurvivingStacksMatch(dismissed: false);
					result.DismissalDestinationStillApplies = () => !_modalPages.Contains(request) && SurvivingStacksMatch(dismissed: true);
					await shell.NavigationManager.GoToAsync(result);

					bool SurvivingStacksMatch(bool dismissed)
					{
						if (shell.CurrentItem != item ||
							item.CurrentItem != section || section.CurrentItem != content)
							return false;

						var currentModals = section.Navigation.ModalStack;
						if (!StacksMatch(section.Stack, sectionStack) || currentModals.Count != modalStack.Count + (dismissed ? 0 : 1))
							return false;

						for (int i = 0; i < modalStack.Count; i++)
						{
							// Shell encodes each surviving modal and its pushed pages, but not its root page.
							if (!ReferenceEquals(currentModals[i], modalStack[i]) ||
								!StacksMatch(currentModals[i].Navigation.NavigationStack, modalNavigationStacks[i], startIndex: 1))
								return false;
						}

						return true;
					}

					static bool StacksMatch(IReadOnlyList<Page> current, IReadOnlyList<Page> captured, int startIndex = 0)
					{
						if (current.Count != captured.Count)
							return false;

						for (int i = startIndex; i < current.Count; i++)
						{
							if (!ReferenceEquals(current[i], captured[i]))
								return false;
						}

						return true;
					}
				}
				else if (!canceled)
				{
					// A push in progress finishes first; the pop must not take the modal it puts on top.
					await _waitForModalToFinishTask;
					if (IsTopModalRequest(request))
						await PopModalAsync(false);
				}
			}
			finally
			{
				_approvedModalPops.Remove(request);

#if ANDROID
				if (removed)
					ReleasePlatformModal(modal);
#endif

				// Only the presentation the user dismissed: the same page pushed again since is another presentation.
				if (_modalPages.Contains(request))
				{
					// The modal wasn't popped, but the presentation the user dismissed is gone.
#if !ANDROID
					// The platform stack still lists it.
					if (_platformModalPages.Remove(modal))
					{
#if IOS || MACCATALYST
						// The dismissed presentation still holds the page's view controller.
						Handlers.Compatibility.DisposeHelpers.DisposeModalAndChildHandlers(modal);
#endif
					}
#endif

					if (_platformModalPages.Contains(modal))
					{
						// It left the platform stack when it was dismissed, so this is a new presentation that reconciliation
						// made meanwhile (the app was resumed, for example): the modal is already back on screen.
					}
					else if (IsTopModalRequest(request))
					{
						// The pop was canceled, or failed: present it again.
						SyncModalStackWhenPlatformIsReady();
					}
					else
					{
						// A modal pushed meanwhile covers it, and it can't be presented again underneath: the dismissal stands.
						_pendingPopAnimations.Remove(modal);
						_pendingPopTransitions.Remove(modal);
						RemoveCoveredModal(modal);
						if (_window.Page is IShellController shellController)
							shellController.UpdateCurrentState(ShellNavigationSource.Pop);
					}
				}
			}
		}

		readonly HashSet<NavigationStepRequest> _approvedModalPops = new();

		bool IsTopModalRequest(NavigationStepRequest request) =>
			_modalPages.Count > 0 && _modalPages[_modalPages.Count - 1] == request;

		// Removes a modal another modal covers, which can't be popped, from the modal stack.
		void RemoveCoveredModal(Page modal)
		{
			_modalPages.Remove(modal);
			modal.Parent?.RemoveLogicalChild(modal);
			_window.OnModalPopped(modal);

			if (FireLifeCycleEvents)
				modal.SendNavigatedFrom(new NavigatedFromEventArgs(CurrentPage, NavigationType.Pop));
		}

		/// <summary>Updates the platform bookkeeping for a modal the user dismissed on the platform, before it is popped.</summary>
		partial void OnPlatformModalRemoved(Page modal);

		/// <summary>Releases the platform views of a modal the user dismissed on the platform, once it has been popped.</summary>
		partial void ReleasePlatformModal(Page modal);

		Task _waitForModalToFinishTask = Task.CompletedTask;
		Task _waitForModalPopToFinishTask = Task.CompletedTask;

		partial void CaptureModalOperationVersion(ref int version);
		partial void CheckModalOperationInvalidated(int version, bool requirePendingModal, ref bool invalidated);
		partial void CheckModalPushAbandoned(NavigationStepRequest request, int operationVersion, ref bool abandoned);
		partial void TrackStartingModalPush(Page modal);
		partial void UntrackStartingModalPush(Page modal);

		int GetModalOperationVersion()
		{
			int version = 0;
			CaptureModalOperationVersion(ref version);
			return version;
		}

		bool IsModalOperationInvalidated(int version, bool requirePendingModal = false)
		{
			bool invalidated = false;
			CheckModalOperationInvalidated(version, requirePendingModal, ref invalidated);
			return invalidated;
		}

			var request = _modalPages[_modalPages.Count - 1];
			Page modal = request.Page;

			// PopModalAsync(transition): attached now that the modal being dismissed is known.
			var explicitTransition = Animations.PageTransitionResolver.ModalPopTransition;
			Animations.PageTransitionResolver.ModalPopTransition = null;
			var explicitToken = explicitTransition is null ? null : Animations.PageTransitionResolver.SetPending(modal, Animations.NavigationTransitionKind.PopModal, explicitTransition);

			// A modal the user dismissed on the platform was already allowed to pop.
			bool approved = _approvedModalPops.Remove(request);

			if (!approved && _window.OnModalPopping(modal))
			{
				if (explicitToken is not null)
					Animations.PageTransitionResolver.ClearPending(modal, explicitToken);

				_window.OnPopCanceled();
				return null;
			}

			if (_modalPages.Count <= 0)
				throw new InvalidOperationException("PopModalAsync failed because modal stack is currently empty.");

			// Lifecycle callbacks can request another modal before the platform dismissal starts.
			var popFinished = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
			_waitForModalPopToFinishTask = popFinished.Task;

			try
			{
				return await PopModalCoreAsync(animated, operationVersion, popFinished);
			}
			finally
			{
				popFinished.TrySetResult(true);
			}
		}

		async Task WaitForModalTransitionsAsync()
		{
			Task popTask;
			Task presentationTask;
			do
			{
				popTask = _waitForModalPopToFinishTask;
				presentationTask = _waitForModalToFinishTask;
				await popTask;
				await presentationTask;
			}
			while (popTask != _waitForModalPopToFinishTask || presentationTask != _waitForModalToFinishTask);
		}

		async Task<Page?> PopModalCoreAsync(bool animated, int operationVersion, TaskCompletionSource<bool> popFinished)
		{
			var request = _modalPages[_modalPages.Count - 1];
			Page modal = request.Page;

			if (InvokeQueuedCallback(() => _window.OnModalPopping(modal)))
			{
				_window.OnPopCanceled();
				return null;
			}

			if (IsModalOperationInvalidated(operationVersion))
			{
				_window.OnPopCanceled();
				return null;
			}
			_modalPages.Remove(modal);
			_unpublishedPushes.Remove(request);

			if (FireLifeCycleEvents)
			{
				InvokeQueuedCallback(() => modal.SendNavigatingFrom(new NavigatingFromEventArgs(CurrentPage, NavigationType.Pop)));
			}

			if (IsModalOperationInvalidated(operationVersion))
			{
				// Root promotion owns the page after OnModalPopping has fired, so do not
				// complete it as a modal pop or detach the new window root.
				if (!IsModalRoot(modal))
				{
					InvokeQueuedCallback(() => modal.SendDisappearing());
					CompleteModalPop(modal, popFinished);
				}
				return modal;
			}
			InvokeQueuedCallback(() => modal.SendDisappearing());

			if (IsModalOperationInvalidated(operationVersion))
			{
				if (!IsModalRoot(modal))
					CompleteModalPop(modal, popFinished);
				return modal;
			}

			// With shell we want to make sure to only fire the appearing event
			// on the final page that will be visible after the pop has completed
			if (_window.Page is Shell shell)
			{
				if (!shell.CurrentItem.CurrentItem.IsPoppingModalStack)
				{
					InvokeQueuedCallback(() => CurrentPage?.SendAppearing());
				}
			}
			else
			{
				InvokeQueuedCallback(() => CurrentPage?.SendAppearing());
			}

			if (IsModalOperationInvalidated(operationVersion))
			{
				if (!IsModalRoot(modal))
					CompleteModalPop(modal, popFinished);
				return modal;
			}
			bool isPlatformReady = IsModalReady;
			bool isPresented = _platformModalPages.Contains(modal);
			bool applyNow = isPlatformReady && !syncing && isPresented;

			// The request has already been taken off the logical stack above, so reconciliation would
			// otherwise have no way to recover how the caller wanted this dismissal animated. Keep it
			// only when the platform has actually presented the modal, and clear it once the platform
			// dismisses the modal, so both a deferred pop and a retry after a failed pop keep the caller's
			// intent without retaining pages that never reached the platform.
			if (isPresented)
				_pendingPopAnimations[modal] = animated;

			// A dismissal the platform runs later keeps its per-navigation transition until then, whether it was passed to
			// PopModalAsync or comes from the GoToAsync that routed back (which ends before the dismissal runs).
			if (isPresented && !applyNow
				&& (Animations.PageTransitionResolver.TakePendingTransition(modal, Animations.NavigationTransitionKind.PopModal)
					?? Animations.PageTransitionResolver.GetShellOverride(modal)) is { } deferredTransition)
				_pendingPopTransitions[modal] = deferredTransition;

			Task popTask = applyNow ? PopModalPlatformAsync(animated) : Task.CompletedTask;

			await popTask;

			// Whatever the platform didn't consume (a no-op, or a platform that doesn't animate modals).
			if (explicitToken is not null)
				Animations.PageTransitionResolver.ClearPending(modal, explicitToken);

			if (applyNow)
				_pendingPopAnimations.Remove(modal);

#if WINDOWS
			// A deferred pop leaves the modal presented, and reconciliation waits for its handler.
			// The built-in Windows platform pop disconnects the handlers later in RemovePage.
			bool disconnectHandlers = !_useBuiltInPlatform || applyNow || !isPresented;
#else
			bool disconnectHandlers = true;
#endif
			CompleteModalPop(modal, popFinished, disconnectHandlers);

			if (!applyNow)
				SyncModalStackWhenPlatformIsReady();

			return modal;
		}

		bool IsModalRoot(Page modal) => ReferenceEquals(_window.Page, modal);

		void CompleteModalPop(Page modal, TaskCompletionSource<bool> popFinished, bool disconnectHandlers = true)
		{
			await _waitForModalToFinishTask;

			_window.OnModalPushing(modal);

			var previousPage = CurrentPage;
			var request = new NavigationStepRequest(modal, true, animated);
			_modalPages.Add(request);
			_window.AddLogicalChild(modal);

			if (FireLifeCycleEvents)
			{
				InvokeQueuedCallback(() => modal.SendNavigatedFrom(new NavigatedFromEventArgs(CurrentPage, NavigationType.Pop), disconnectHandlers));
				InvokeQueuedCallback(() => CurrentPage?.SendNavigatedTo(new NavigatedToEventArgs(modal, NavigationType.Pop)));
			}
		}

		public Task PushModalAsync(Page modal, bool animated)
		{
			PushAttemptState? aborting = null;
			for (int i = _abortingPushCallbacks.Count - 1; i >= 0; i--)
			{
				if (ReferenceEquals(_abortingPushCallbacks[i].Request.Page, modal))
				{
					aborting = _abortingPushCallbacks[i];
					break;
				}
			}

			// A callback may run independent navigation inline, but cannot cover a modal whose pop is already queued.
			if (HasEarlierQueuedOperation || HasDeferredPopFor(modal) || aborting is not null ||
				(_modalPages.Count > 0 && _deferredPopTargets.Contains(_modalPages[_modalPages.Count - 1])))
				return QueueModalOperationAsync(async release =>
				{
					await PushModalNowAsync(modal, animated, release, _executingQueuedOperation.Value);
					return true;
				}, aborting?.Attempt.Completion);
			return PushModalNowAsync(modal, animated);
		}

		partial void ValidateModalPush(Page modal);
		partial void GetPendingModalDismissal(Page modal, ref Task? dismissal);

		// A deferred pop leaves the page off the logical stack before its native presentation is removed.
		async Task<bool> WaitForPendingModalDismissalAsync(Page modal)
		{
			Task? dismissal = null;
			GetPendingModalDismissal(modal, ref dismissal);
			if (dismissal is null)
				return false;

			await dismissal;
			await WaitForModalTransitionsAsync();
			return true;
		}

		async Task PushModalNowAsync(Page modal, bool animated, Action? releaseSuccessor = null, QueueExecution? owner = null)
		{
			var operationVersion = GetModalOperationVersion();
			var generation = ScopeGeneration;
			await WaitForModalTransitionsAsync();
			if (await WaitForPendingModalDismissalAsync(modal) && generation != ScopeGeneration)
				throw new OperationCanceledException("The modal navigation scope was invalidated.");

			if (IsModalOperationInvalidated(operationVersion))
				return;

			ValidateModalPush(modal);
			TrackStartingModalPush(modal);
			try
			{
				InvokeQueuedCallback(() => _window.OnModalPushing(modal));
			}
			finally
			{
				UntrackStartingModalPush(modal);
			}

			if (IsModalOperationInvalidated(operationVersion))
				return;

			// ModalPushing can run navigation inline, so recheck before committing the request.
			if (await WaitForPendingModalDismissalAsync(modal) && generation != ScopeGeneration)
				throw new OperationCanceledException("The modal navigation scope was invalidated.");
			if (IsModalOperationInvalidated(operationVersion))
				return;

			ValidateModalPush(modal);
			var previousPage = CurrentPage;
			var request = new NavigationStepRequest(modal, true, animated);
			_modalPages.Add(request);
			InvokeQueuedCallback(() => _window.AddLogicalChild(modal));

			if (IsModalPushAbandoned(request, operationVersion))
				return;

			if (FireLifeCycleEvents)
			{
				InvokeQueuedCallback(() => previousPage?.SendNavigatingFrom(new NavigatingFromEventArgs(CurrentPage, NavigationType.Push)));
			}

			if (IsModalPushAbandoned(request, operationVersion))
				return;

			if (_window.Page is Shell shell)
			{
				// With shell we want to make sure to only fire the appearing event
				// on the final page that will be visible after the pop has completed
				if (!shell.CurrentItem.CurrentItem.IsPushingModalStack)
				{
					InvokeQueuedCallback(() => previousPage?.SendDisappearing());
					InvokeQueuedCallback(() => CurrentPage?.SendAppearing());
				}
			}
			else
			{
				InvokeQueuedCallback(() => previousPage?.SendDisappearing());
				InvokeQueuedCallback(() => CurrentPage?.SendAppearing());
			}

			// Root replacement can invalidate this request even if the page is replaced again.
			if (IsModalPushAbandoned(request, operationVersion))
			{
				return;
			}

			bool isPlatformReady = IsModalReady;
			if (!(isPlatformReady && !syncing))
			{
				// Presented later, by the sync: it keeps its per-navigation transition until then, whether it was passed to
				// PushModalAsync or comes from the GoToAsync that routed to it (which ends before the sync runs).
				request.Transition = Animations.PageTransitionResolver.TakePendingTransition(modal, Animations.NavigationTransitionKind.PushModal)
					?? Animations.PageTransitionResolver.GetShellOverride(modal);
			}

			if (isPlatformReady && !syncing)
			{
				attempt = new PushAttemptState(request, lifecyclePlatform, ScopeGeneration);
				_activePushAttempts.Add(attempt);
				_unpublishedPushes[request] = previousPage;
			}

			Exception? failure = null;
			try
			{
				if (isPlatformReady && !syncing)
				{
					bool setNavigationBeforePush = ModalStack.Count == 0;
					if (setNavigationBeforePush)
						modal.NavigationProxy.Inner = _window.Navigation;

					var platformTask = attempt is null
						? PushModalPlatformAsync(modal, animated, owner: owner)
						: PushPlatformAttemptAsync(modal, animated, attempt, owner);
					if (!platformTask.IsCompleted)
						releaseSuccessor?.Invoke();
					await platformTask;

					if (!setNavigationBeforePush && !IsModalPushAbandoned(request, operationVersion))
						modal.NavigationProxy.Inner = _window.Navigation;

					if (attempt?.Completed == true)
						throw new OperationCanceledException("The modal navigation scope was invalidated.");

					// The modal may have become the window root while it was being presented.
					if ((attempt is not null && !_modalPages.Contains(request)) ||
						IsModalPushAbandoned(request, operationVersion))
						goto PushDone;
				}

				if (FireLifeCycleEvents)
				{
					InvokeQueuedCallback(() => previousPage?.SendNavigatedFrom(new NavigatedFromEventArgs(CurrentPage, NavigationType.Push)));
					if ((attempt is not null && !_modalPages.Contains(request)) ||
						IsModalPushAbandoned(request, operationVersion))
						goto PushDone;

					InvokeQueuedCallback(() => SendModalNavigatedTo(previousPage, attempt?.Request));
				}

				if (attempt?.Completed == true)
					throw new OperationCanceledException("The modal navigation scope was invalidated.");
				if ((attempt is not null && !_modalPages.Contains(request)) ||
					IsModalPushAbandoned(request, operationVersion))
					goto PushDone;

				if (attempt is not null)
				{
					attempt.Publishing = true;
					attempt.PublicationStarted = true;
					_unpublishedPushes.Remove(request);
				}
				InvokeQueuedCallback(() => _window.OnModalPushed(modal));

				if (!isPlatformReady)
					SyncModalStackWhenPlatformIsReady();
			}
			catch (Exception exception)
			{
				failure = attempt?.Completed == true && attempt.Generation != ScopeGeneration
					? new OperationCanceledException("The modal navigation scope was invalidated.", exception)
					: exception;
			}
			finally
			{
				if (attempt is not null)
					FinishPushAttempt(attempt, attempt.Publishing ? ModalNavigationPushOutcome.Published : ModalNavigationPushOutcome.Aborted);
			}

		PushDone:
			if (attempt?.CallbackException is Exception callbackException)
				failure = failure is null ? callbackException : new AggregateException(failure, callbackException);
			if (failure is not null)
				ExceptionDispatchInfo.Capture(failure).Throw();
		}

		bool IsModalPushAbandoned(NavigationStepRequest request, int operationVersion)
		{
			bool abandoned = false;
			CheckModalPushAbandoned(request, operationVersion, ref abandoned);
			return abandoned;
		}

		void SettingNewPage()
		{
			if (_window.Page is null)
			{
				_currentPage = null;
				return;
			}

			if (_currentPage != _window.Page)
			{
				var previousPage = _currentPage;
				_currentPage = _window.Page;

				if (previousPage is not null)
				{
					previousPage.HandlerChanged -= OnCurrentPageHandlerChanged;
					ClearModalPages(xplat: true);
				}

				if (_currentPage is not null)
				{
					if (_currentPage.Handler is null)
					{
						_currentPage.HandlerChanged += OnCurrentPageHandlerChanged;
					}
					else
					{
						SyncModalStackWhenPlatformIsReady();
					}
				}
			}
		}

		void OnCurrentPageHandlerChanged(object? sender, EventArgs e)
		{
			if (_currentPage is not null)
			{
				_currentPage.HandlerChanged -= OnCurrentPageHandlerChanged;
				SyncModalStackWhenPlatformIsReady();
			}
		}

		partial void OnPageAttachedHandler();

		public void PageAttachedHandler() => DeliverPageAttached();

		void ClearModalPages(bool xplat = false, bool platform = false)
		{
			if (xplat)
			{
				_modalPages.Clear();
				_unpublishedPushes.Clear();
			}

			if (platform)
			{
				_platformModalPages.Clear();
				foreach (var attempt in _activePushAttempts)
					attempt.PlatformIndex = -1;

				// Nothing is presented any more, so there are no deferred dismissals left to describe.
				_pendingPopAnimations.Clear();
				_pendingPopTransitions.Clear();

				OnPlatformModalPagesCleared();
			}
		}

		/// <summary>Releases the platform state of every presented modal once the platform modal stack is cleared.</summary>
		partial void OnPlatformModalPagesCleared();

		// Windows and Android have basically the same requirement that
		// we need to wait for the current page to finish loading before
		// satisfying Modal requests.
		// This will most likely change once we switch Android to using dialog fragments		
#if WINDOWS || ANDROID
		IDisposable? _platformPageWatchingForLoaded;

		async Task SyncModalStackWhenPlatformIsReadyCoreAsync()
		{
			DisconnectPlatformPageWatchingForLoaded();

			if (IsModalPlatformReadyCore || IsPendingPlatformDismissalReady)
			{
				await SyncPlatformModalStackAsync().ConfigureAwait(false);
			}
			else if (IsWindowReadyForModals)
			{
				if (CurrentPlatformPage.Handler is null)
				{
					CurrentPlatformPage.HandlerChanged += OnCurrentPlatformPageHandlerChanged;

					_platformPageWatchingForLoaded = new ActionDisposable(() =>
					{
						CurrentPlatformPage.HandlerChanged -= OnCurrentPlatformPageHandlerChanged;
					});
				}
				// This accounts for cases where we swap the root page out
				// We want to wait for that to finish loading before processing any modal changes
#if ANDROID
				else if (_window?.Page is not null && !_window.Page.IsLoadedOnPlatform())
				{
					var windowPage = _window.Page;
					_platformPageWatchingForLoaded =
						windowPage.OnLoaded(() => OnCurrentPlatformPageLoaded(windowPage, EventArgs.Empty));
				}
#endif

				if (!CurrentPlatformPage.IsLoadedOnPlatform() &&
						  CurrentPlatformPage.Handler is not null)
				{
					var currentPlatformPage = CurrentPlatformPage;
					_platformPageWatchingForLoaded =
						currentPlatformPage.OnLoaded(() => OnCurrentPlatformPageLoaded(currentPlatformPage, EventArgs.Empty));
				}
			}
		}

		void OnCurrentPlatformPageHandlerChanged(object? sender, EventArgs e)
		{
			DisconnectPlatformPageWatchingForLoaded();
			SyncModalStackWhenPlatformIsReady();
		}

		void DisconnectPlatformPageWatchingForLoaded()
		{
			_platformPageWatchingForLoaded?.Dispose();
		}

		void OnCurrentPlatformPageLoaded(object? sender, EventArgs e)
		{
			DisconnectPlatformPageWatchingForLoaded();
			SyncPlatformModalStack();
		}

		bool IsWindowReadyForModals =>
					_window?.Page?.Handler is not null &&
#if WINDOWS
					_firstActivated;
#else
					_window.IsActivated;
#endif

		bool IsModalPlatformReadyCore
		{
			get
			{
				bool result =
					IsWindowReadyForModals
#if ANDROID
					&& _window?.Page?.IsLoadedOnPlatform() == true
#endif
					&& CurrentPlatformPage?.Handler is not null
					&& CurrentPlatformPage.IsLoadedOnPlatform();

				if (result)
					DisconnectPlatformPageWatchingForLoaded();

				return result;
			}
		}
#endif
	}
}
