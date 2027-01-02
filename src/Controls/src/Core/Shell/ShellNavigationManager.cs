#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Maui.Dispatching;

namespace Microsoft.Maui.Controls
{
	internal class ShellNavigationManager
	{
		readonly Shell _shell;
		ShellNavigatedEventArgs _accumulatedEvent;
		bool _accumulateNavigatedEvents;
		(ShellSection Section, ShellNavigatingEventArgs Proposal) _tabReselection;
		public bool AccumulateNavigatedEvents => _accumulateNavigatedEvents;
		public event EventHandler<ShellNavigatedEventArgs> Navigated;
		public event EventHandler<ShellNavigatingEventArgs> Navigating;

		public ShellNavigationManager(Shell shell)
		{
			_shell = shell;
		}

		public Task GoToAsync(
			ShellNavigationState state,
			bool? animate,
			bool enableRelativeShellRoutes,
			ShellNavigatingEventArgs deferredArgs = null,
			ShellRouteParameters parameters = null,
			bool? canCancel = null)
		{
			return GoToAsync(new ShellNavigationParameters
			{
				TargetState = state,
				Animated = animate,
				EnableRelativeShellRoutes = enableRelativeShellRoutes,
				DeferredArgs = deferredArgs,
				Parameters = parameters,
				CanCancel = canCancel
			});
		}

		public Task GoToAsync(ShellNavigationParameters shellNavigationParameters) =>
			GoToAsync(shellNavigationParameters, null);

		internal async Task GoToAsync(
			ShellNavigationParameters shellNavigationParameters,
			ShellNavigationRequest navigationRequest)
		{
			// check for any pending navigations that need to complete
			while (_shell?.CurrentItem?.CurrentItem?.PendingNavigationTask != null)
				await (_shell?.CurrentItem?.CurrentItem?.PendingNavigationTask ?? Task.CompletedTask);

			bool registeredPagePushingRoute = shellNavigationParameters.PagePushing is not null && navigationRequest is null;
			string pagePushingRoute = null;
			Page previousPagePushingRoute = null;
			if (registeredPagePushingRoute)
			{
				pagePushingRoute = Routing.GetRoute(shellNavigationParameters.PagePushing);
				previousPagePushingRoute = Routing.RegisterImplicitPageRoute(shellNavigationParameters.PagePushing);
			}

			var state = shellNavigationParameters.TargetState ?? new ShellNavigationState(Routing.GetRoute(shellNavigationParameters.PagePushing), false);
			bool? animate = shellNavigationParameters.Animated;
			bool enableRelativeShellRoutes = shellNavigationParameters.EnableRelativeShellRoutes;
			ShellNavigatingEventArgs deferredArgs = shellNavigationParameters.DeferredArgs;

			bool isRelativePopping = ShellUriHandler.IsTargetRelativePop(shellNavigationParameters);
			bool navigationRequestComputedLocally = navigationRequest is null;
			navigationRequest ??= isRelativePopping
				? ResolveRelativePopRequest()
				: ShellUriHandler.GetNavigationRequest(_shell, state.FullLocation, enableRelativeShellRoutes, shellNavigationParameters: shellNavigationParameters);

			int leadingPops = ShellUriHandler.CountLeadingDotDotSegments(state.FullLocation);

			bool isRelativePopping = ShellUriHandler.IsTargetRelativePop(shellNavigationParameters);
			bool isPopping = isRelativePopping || shellNavigationParameters.IsBottomSheetDismissal;
			var parameters = shellNavigationParameters.Parameters ?? new ShellRouteParameters();

			ShellNavigationSource source = CalculateNavigationSource(_shell, _shell.CurrentState, navigationRequest);

			ShellNavigationRequest ResolveRelativePopRequest()
			{
				var registrations = new List<(Page Page, string Route, Page PreviousPage)>();
				try
				{
					foreach (var page in Routing.GetPushedPages(_shell))
					{
						var route = Routing.GetRoute(page);
						if (Routing.IsUserDefined(route))
						{
							continue;
						}

						var previousPage = Routing.RegisterImplicitPageRoute(page);
						registrations.Add((page, route, previousPage));
					}

					return ShellUriHandler.GetNavigationRequest(_shell, state.FullLocation, enableRelativeShellRoutes, shellNavigationParameters: shellNavigationParameters);
				}
				finally
				{
					// Restore only temporary entries before Navigating can cancel or defer.
					// Reverse order also restores routes shared by more than one stack entry.
					for (int index = registrations.Count - 1; index >= 0; index--)
					{
						var registration = registrations[index];
						Routing.UnregisterImplicitPageRoute(registration.Page, registration.Route, registration.PreviousPage);
					}
				}
			}

			// A relative pop ("..") resolves to an absolute target based on the stack as it
			// is right now; the awaits below can let a concurrent navigation pop that stack
			// first, so re-resolve the request before applying it instead of replaying a
			// stale target (e.g. two overlapping ".." requests must pop two pages, not one).
			bool recomputeRelativePopOnResume = navigationRequestComputedLocally && isRelativePopping;
			var relativePopOrigin = _shell?.CurrentItem?.CurrentItem;
			void RecomputeRelativePopRequest()
			{
				// ".." was requested against the originating section's stack; if the user
				// switched sections while we were waiting, resolving it against the new
				// section would pop the wrong stack, so replay the original request instead.
				if (_shell?.CurrentItem?.CurrentItem != relativePopOrigin)
					return;

				navigationRequest = ResolveRelativePopRequest();
				source = CalculateNavigationSource(_shell, _shell.CurrentState, navigationRequest);
			}

			// If the deferredArgs are non null that means we are processing a delayed navigation
			// so the user has indicated they want to go forward with navigation
			// This scenario only comes up from UI iniated navigation (i.e. switching tabs)
			if (deferredArgs == null)
			{
				bool canCancel = (shellNavigationParameters.CanCancel.HasValue) ? shellNavigationParameters.CanCancel.Value : _shell.CurrentState != null;
				var navigatingArgs = ProposeNavigation(source, state, canCancel, animate ?? true);

				if (navigatingArgs != null)
				{
					bool accept = !navigatingArgs.NavigationDelayedOrCancelled;
					if (navigatingArgs.DeferredTask != null)
					{
						accept = await navigatingArgs.DeferredTask;

						if (accept && recomputeRelativePopOnResume)
							RecomputeRelativePopRequest();
					}

					if (!accept)
					{
						if (registeredPagePushingRoute)
						{
							Routing.UnregisterImplicitPageRoute(shellNavigationParameters.PagePushing, pagePushingRoute, previousPagePushingRoute);
						}

						return;
					}
				}
			}

			if (shellNavigationParameters.DismissalStillApplies is { } dismissalStillApplies && !dismissalStillApplies())
			{
				if (registeredPagePushingRoute)
				{
					Routing.UnregisterImplicitPageRoute(shellNavigationParameters.PagePushing, pagePushingRoute, previousPagePushingRoute);
				}
			}

				return;
			}

			Routing.RegisterImplicitPageRoutes(_shell);

			// The navigation's own page transition, installed now that it runs (after any deferral) and removed when
			// it ends, however it ends.
			using var transitionScope = new Animations.ShellTransitionScope(_shell, shellNavigationParameters.PageTransition);

			_accumulateNavigatedEvents = true;
			bool completed = false;
			bool reachedDestination = false;
			var previouslyVisiblePage = _shell.CurrentPage;
			try
			{
				var uri = navigationRequest.Request.FullUri;
				var queryString = navigationRequest.Query;

				// Seed path parameters from templated route segments BEFORE the
				// query string. SetQueryStringParameters only adds keys that are
				// not already present, so path parameters win over a query-string
				// parameter with the same name (matches ASP.NET Core / Blazor
				// route-template precedence and lets templated routes override
				// stale query-string values). For literal-only routes this
				// dictionary is empty, so the existing behavior is preserved.
				var pathParameters = navigationRequest.Request.PathParameters;
				if (pathParameters != null && pathParameters.Count > 0)
				{
					// Use "only add if not present" so caller-supplied programmatic
					// parameters (from GoToAsync overload) take precedence over
					// path-extracted values. Path params still win over query strings
					// because SetQueryStringParameters also uses this semantics.
					foreach (var kvp in pathParameters)
					{
						if (!parameters.ContainsKey(kvp.Key))
							parameters[kvp.Key] = kvp.Value;
					}

					// Also seed route-prefixed keys so intermediate (non-last) pages
					// receive path params through ApplyQueryAttributes prefix filtering.
					// For a route "product/{sku}", the prefix is "product/{sku}." so
					// the key "product/{sku}.sku" delivers "sku" to that page.
					var globalRoutes = navigationRequest.Request.GlobalRoutes;
					if (globalRoutes != null)
					{
						foreach (var routeKey in globalRoutes)
						{
							if (!Routing.IsTemplateRoute(routeKey))
								continue;
							if (!Routing.TryGetRouteTemplate(routeKey, out var tmpl))
								continue;
							foreach (var seg in tmpl.Segments)
							{
								if (!seg.IsParameter)
									continue;
								if (pathParameters.TryGetValue(seg.Value, out var val))
								{
									var prefixedKey = $"{routeKey}.{seg.Value}";
									if (!parameters.ContainsKey(prefixedKey))
										parameters[prefixedKey] = val;
								}
							}
						}
					}
				}

				parameters.SetQueryStringParameters(queryString);
				ApplyQueryAttributes(_shell, parameters, false, false);

				var shellItem = navigationRequest.Request.Item;
				var shellSection = navigationRequest.Request.Section;
				var currentShellSection = _shell.CurrentItem?.CurrentItem;
				var nextActiveSection = shellSection ?? shellItem?.CurrentItem;

				ShellContent shellContent = navigationRequest.Request.Content;
				bool modalStackPreBuilt = false;

				// check for any pending navigations that need to complete
				while (currentShellSection?.PendingNavigationTask != null)
				{
					await (currentShellSection?.PendingNavigationTask ?? Task.CompletedTask);

					if (recomputeRelativePopOnResume)
					{
						RecomputeRelativePopRequest();
						shellItem = navigationRequest.Request.Item;
						shellSection = navigationRequest.Request.Section;
						nextActiveSection = shellSection ?? shellItem?.CurrentItem;
						shellContent = navigationRequest.Request.Content;
					}
				}

				if (shellNavigationParameters.DismissalStillApplies?.Invoke() == false)
					return;

				// If we're replacing the whole stack and there are global routes then build the navigation stack before setting the shell section visible
				if (navigationRequest.Request.GlobalRoutes.Count > 0 &&
					nextActiveSection != null &&
					navigationRequest.StackRequest == ShellNavigationRequest.WhatToDoWithTheStack.ReplaceIt)
				{
					modalStackPreBuilt = true;

					bool? isAnimated = (nextActiveSection != currentShellSection) ? false : animate;
					if (!await nextActiveSection.GoToAsync(navigationRequest, parameters, _shell.FindMauiContext()?.Services, isAnimated, isRelativePopping,
						shellNavigationParameters.DismissalStillApplies, shellNavigationParameters.DismissalDestinationStillApplies, shellNavigationParameters.IsBottomSheetDismissal))
						goto UpdateNavigationState;

					if (shellNavigationParameters.DismissalDestinationStillApplies?.Invoke() == false)
						goto UpdateNavigationState;
				}

				if (shellItem != null)
				{
					var dismissalSelectionStillApplies = modalStackPreBuilt
						? shellNavigationParameters.DismissalDestinationStillApplies
						: shellNavigationParameters.DismissalStillApplies;

					// Query callbacks can navigate, invalidating the selections captured by the dismissal.
					ApplyQueryAttributes(shellItem, parameters, navigationRequest.Request.Section == null, false);
					if (dismissalSelectionStillApplies?.Invoke() == false)
						goto UpdateNavigationState;

					bool navigatedToNewShellElement = false;

					if (shellSection != null && shellContent != null)
					{
						ApplyQueryAttributes(shellContent, parameters, navigationRequest.Request.GlobalRoutes.Count == 0, isPopping);
						if (dismissalSelectionStillApplies?.Invoke() == false)
							goto UpdateNavigationState;

						if (shellSection.CurrentItem != shellContent)
						{
							shellSection.SetValueFromRenderer(ShellSection.CurrentItemProperty, shellContent);
							navigatedToNewShellElement = true;
						}
					}

					if (shellSection != null)
					{
						ApplyQueryAttributes(shellSection, parameters, navigationRequest.Request.Content == null, false);
						if (dismissalSelectionStillApplies?.Invoke() == false)
							goto UpdateNavigationState;

						if (shellItem.CurrentItem != shellSection)
						{
							shellItem.SetValueFromRenderer(ShellItem.CurrentItemProperty, shellSection);
							navigatedToNewShellElement = true;
						}
					}

					if (_shell.CurrentItem != shellItem)
					{
						_shell.SetValueFromRenderer(Shell.CurrentItemProperty, shellItem);
						navigatedToNewShellElement = true;
					}

					// Setting the current item isn't an async operation but it triggers an async
					// navigation path. So this waits until that's finished before returning from GotoAsync
					if (_shell?.CurrentItem?.CurrentItem?.PendingNavigationTask != null)
						await (_shell?.CurrentItem?.CurrentItem?.PendingNavigationTask ?? Task.CompletedTask);

					// If an absolute route was prefixed with ".." segments ("//../../Page2"), those
					// segments are no longer part of the resolved request, so pop one page per ".."
					// off the section that's being navigated away from
					if (leadingPops > 0 &&
						currentShellSection != null &&
						currentShellSection != _shell.CurrentItem?.CurrentItem)
					{
						var previousStack = currentShellSection.Stack.ToList();
						for (int i = previousStack.Count - 1; i >= 1 && leadingPops > 0; i--, leadingPops--)
							currentShellSection.Navigation.RemovePage(previousStack[i]);
					}

					if (!modalStackPreBuilt && currentShellSection?.Navigation.ModalStack.Count > 0)
					{
						// - navigating to new shell element so just pop everything
						// - or route contains no global route requests
						if (navigatedToNewShellElement || navigationRequest.Request.GlobalRoutes.Count == 0)
						{
							// remove all non visible pages first so the transition just smoothly goes from
							// currently visible modal to base page
							if (navigationRequest.Request.GlobalRoutes.Count == 0)
							{
								for (int i = currentShellSection.Stack.Count - 1; i >= 1; i--)
									currentShellSection.Navigation.RemovePage(currentShellSection.Stack[i]);
							}

							if (!await currentShellSection.PopModalStackToPage(null, animate, shellNavigationParameters.DismissalStillApplies))
								goto UpdateNavigationState;

							if (shellNavigationParameters.DismissalDestinationStillApplies?.Invoke() == false)
								goto UpdateNavigationState;
						}
					}

					if (navigationRequest.Request.GlobalRoutes.Count > 0 && navigationRequest.StackRequest != ShellNavigationRequest.WhatToDoWithTheStack.ReplaceIt)
					{
						// TODO get rid of this hack and fix so if there's a stack the current page doesn't display
						// The request's transition scope crosses the dispatch explicitly: a dispatcher that posts a bare callback
						// (Android) doesn't flow the execution context.
						var shellFlow = Animations.PageTransitionResolver.CaptureShellFlow();
						if (!await _shell.Dispatcher.DispatchAsync(() =>
						{
							using var restored = Animations.PageTransitionResolver.RestoreShellFlow(shellFlow);
							return _shell.CurrentItem.CurrentItem.GoToAsync(navigationRequest, parameters, _shell.FindMauiContext()?.Services, animate, isRelativePopping);
						}))
							goto UpdateNavigationState;
					}
					else if (navigationRequest.Request.GlobalRoutes.Count == 0 &&
						navigationRequest.StackRequest == ShellNavigationRequest.WhatToDoWithTheStack.ReplaceIt &&
						nextActiveSection?.Navigation?.NavigationStack?.Count > 1)
					{
						// TODO get rid of this hack and fix so if there's a stack the current page doesn't display
						// The request's transition scope crosses the dispatch explicitly: a dispatcher that posts a bare callback
						// (Android) doesn't flow the execution context.
						var shellFlow = Animations.PageTransitionResolver.CaptureShellFlow();
						if (!await _shell.Dispatcher.DispatchAsync(() =>
						{
							using var restored = Animations.PageTransitionResolver.RestoreShellFlow(shellFlow);
							return _shell.CurrentItem.CurrentItem.GoToAsync(navigationRequest, parameters, _shell.FindMauiContext()?.Services, animate, isRelativePopping);
						}))
							goto UpdateNavigationState;
					}
				}
				else
				{
					if (!await _shell.CurrentItem.CurrentItem.GoToAsync(navigationRequest, parameters, _shell.FindMauiContext()?.Services, animate, isRelativePopping,
						shellNavigationParameters.DismissalStillApplies, shellNavigationParameters.DismissalDestinationStillApplies, shellNavigationParameters.IsBottomSheetDismissal))
						goto UpdateNavigationState;
				}

				// Setting the current item isn't an async operation but it triggers an async
				// navigation path. So this waits until that's finished before returning from GotoAsync
				if (_shell?.CurrentItem?.CurrentItem?.PendingNavigationTask != null)
					await (_shell?.CurrentItem?.CurrentItem?.PendingNavigationTask ?? Task.CompletedTask);

				reachedDestination = true;
			UpdateNavigationState:
				// A canceled unwind can leave already-popped pages off the stack.
				(_shell as IShellController).UpdateCurrentState(source);
				if (!reachedDestination)
				{
					if (_accumulatedEvent is { } pending && pending.Current?.Location != _shell.CurrentState?.Location)
						_accumulatedEvent = pending.Previous?.Location == _shell.CurrentState?.Location
							? null
							: new ShellNavigatedEventArgs(pending.Previous, _shell.CurrentState, source);

					// The batch suppressed Appearing while it expected to pop more pages.
					if (_shell.CurrentPage is { } visible && visible != previouslyVisiblePage)
					{
						var modals = _shell.Navigation.ModalStack;
						if (modals.Count > 0 && modals[modals.Count - 1] != visible)
							modals[modals.Count - 1].SendAppearing();

						visible.SendAppearing();
					}
				}

				completed = true;
			}
			finally
			{
				// A failed navigation (e.g. the page constructor threw) must not leave the manager
				// accumulating events, or later navigations stop raising Navigating (#30190).
				_accumulateNavigatedEvents = false;
				if (!completed)
					_accumulatedEvent = null;
			}

			// this can be null in the event that no navigation actually took place!
			if (_accumulatedEvent != null)
				HandleNavigated(_accumulatedEvent);
		}

		ActionDisposable _waitingForWindow;
		public void HandleNavigated(ShellNavigatedEventArgs args)
		{
			_waitingForWindow?.Dispose();
			_waitingForWindow = null;

			// we don't want to fire Navigated until shell is attached to an actual window
			var destinationWasMissing = _shell.CurrentPage is null;
			if (_shell.Window == null || destinationWasMissing)
			{
				// A selection without ShellContent needs a new state when content becomes available.
				// Do not replay the incomplete state before the next navigation can process it.
				var shellContent = _shell.CurrentContent;
				if (shellContent is null)
					return;

				_shell.PropertyChanged += WaitForWindowToSet;

				shellContent.ChildAdded += WaitForWindowToSet;

				_waitingForWindow = new ActionDisposable(() =>
				{
					_shell.PropertyChanged -= WaitForWindowToSet;
					shellContent.ChildAdded -= WaitForWindowToSet;
				});

				void WaitForWindowToSet(object sender, EventArgs e)
				{
					if (_shell.Window != null &&
						_shell.CurrentPage is { } destinationPage)
					{
						_waitingForWindow?.Dispose();
						_waitingForWindow = null;

						if (destinationWasMissing)
							_shell.SendNavigatingFrom(destinationPage, args.Source);

						_shell.CurrentItem?.SendAppearing();
						HandleNavigated(args);
					}
				}

				return;
			}

			if (AccumulateNavigatedEvents)
			{
				if (_accumulatedEvent == null)
					_accumulatedEvent = args;
			}
			else
			{
				_accumulatedEvent = null;
				BaseShellItem baseShellItem = _shell.CurrentItem?.CurrentItem?.CurrentItem;

				if (baseShellItem != null)
				{
					baseShellItem.OnAppearing(() =>
					{
						FireNavigatedEvents(args, _shell);
					});
				}
				else
				{
					FireNavigatedEvents(args, _shell);
				}

				void FireNavigatedEvents(ShellNavigatedEventArgs a, Shell shell)
				{
					Navigated?.Invoke(this, args);
					// reset active page route tree
					Routing.ClearImplicitPageRoutes();
					Routing.RegisterImplicitPageRoutes(_shell);
				}
			}
		}

		public static void ApplyQueryAttributes(Element element, ShellRouteParameters query, bool isLastItem, bool isPopping)
		{
			string prefix = "";
			if (!isLastItem)
			{
				var route = Routing.GetRoute(element);
				if (string.IsNullOrEmpty(route) || Routing.IsImplicit(route))
					return;
				prefix = route + ".";
			}

			//if the lastItem is implicitly wrapped, get the actual ShellContent
			if (isLastItem)
			{
				if (element is IShellItemController shellitem && shellitem.GetItems().FirstOrDefault() is ShellSection section)
					element = section;
				if (element is IShellSectionController shellsection && shellsection.GetItems().FirstOrDefault() is ShellContent content)
					element = content;
				if (element is ShellContent shellcontent && shellcontent.Content is Element e)
					element = e;
			}

			if (!(element is BaseShellItem baseShellItem))
				baseShellItem = element?.Parent as BaseShellItem;

			//filter the query to only apply the keys with matching prefix
			var filteredQuery = new ShellRouteParameters(query, prefix);

			// For non-destination items (isLastItem=false), skip entirely when there are no
			// matching prefix params. This prevents stale QueryAttributesProperty stored from
			// a prior cycle from propagating to pages that are not the navigation target.
			if (!isLastItem && filteredQuery.Count == 0)
			{
				if (baseShellItem is ShellContent shellContent)
					shellContent.ApplyQueryAttributesFromIntermediateNavigation();

				return;
			}

			if (baseShellItem is ShellContent)
			{
				var mergedData = MergeData(element, filteredQuery, isPopping);

				//if we are pop or navigating back, we need to apply the query attributes to the ShellContent
				if (isPopping && mergedData.Count > 0)
				{
					element.SetValue((BindableProperty<ShellRouteParameters>)ShellContent.QueryAttributesProperty, mergedData);
				}

				// Skip applying query attributes if the merged data is empty and we're popping back
				// This respects when user calls query.Clear() - they don't want attributes applied on back navigation
				if (mergedData.Count > 0 || !isPopping)
				{
					baseShellItem.ApplyQueryAttributes(mergedData);
				}
			}
			else if (isLastItem)
			{
				var mergedData = MergeData(element, query, isPopping);
				// Skip setting query attributes if the merged data is empty and we're popping back
				if (mergedData.Count > 0 || !isPopping)
				{
					element.SetValue((BindableProperty<ShellRouteParameters>)ShellContent.QueryAttributesProperty, mergedData);
				}
			}
			else if (element is Page)
			{
				// Intermediate page (not the last item, not wrapped in ShellContent).
				// Apply prefix-filtered query parameters directly via the attached property,
				// which triggers OnQueryAttributesPropertyChanged to handle IQueryAttributable,
				// BindingContext propagation, and [QueryProperty] attributes.
				if (filteredQuery.Count == 0 && !element.IsSet(ShellContent.QueryAttributesProperty))
					return;

				var mergedData = MergeData(element, filteredQuery, isPopping);
				if (mergedData.Count > 0 || !isPopping)
				{
					element.SetValue((BindableProperty<ShellRouteParameters>)ShellContent.QueryAttributesProperty, mergedData);
				}
			}

			ShellRouteParameters MergeData(Element shellElement, ShellRouteParameters data, bool isPopping)
			{
				if (!isPopping)
					return data;

				var returnValue = new ShellRouteParameters(data);

				var existing = shellElement.GetValue((BindableProperty<ShellRouteParameters>)ShellContent.QueryAttributesProperty);

				if (existing == null)
					return data;

				foreach (var datum in existing)
				{
					if (!returnValue.ContainsKey(datum.Key))
					{
						if (existing.IsShellContentQueryParameter(datum.Key))
							returnValue.SetShellContentQueryParameter(datum.Key, datum.Value);
						else if (existing.IsShellContentQueryStringParameter(datum.Key))
							returnValue.SetShellContentQueryStringParameter(datum.Key, datum.Value);
						else if (existing.IsInvariantPathParameter(datum.Key, datum.Value))
							returnValue.SetInvariantPathParameter(datum.Key, datum.Value);
						else
							returnValue[datum.Key] = datum.Value;
					}
				}

				return returnValue;
			}
		}

		internal bool ProposeTabReselection(ShellItem shellItem, ShellSection shellSection, out ShellNavigatingEventArgs proposal)
		{
			var previousReselection = _tabReselection;
			_tabReselection = (shellSection, null);
			try
			{
				bool accepted = ((IShellItemController)shellItem).ProposeSection(shellSection, setValue: false);
				proposal = accepted ? _tabReselection.Proposal : null;
				return accepted;
			}
			finally
			{
				_tabReselection = previousReselection;
			}
		}

		// This is used for cases where the user is navigating via native UI navigation i.e. clicking on Tabs
		// If the user defers this type of navigation we generate the equivalent GotoAsync call
		// so when the deferral is completed the same navigation can complete
		public bool ProposeNavigationOutsideGotoAsync(
			ShellNavigationSource source,
			ShellItem shellItem,
			ShellSection shellSection,
			ShellContent shellContent,
			IReadOnlyList<Page> stack,
			bool canCancel,
			bool isAnimated)
		{
			// Consume the reselection intent before invoking application code in Navigating.
			bool isTabReselection = _tabReselection.Section is not null &&
				source == ShellNavigationSource.ShellSectionChanged &&
				ReferenceEquals(shellSection, _tabReselection.Section) &&
				ReferenceEquals(shellItem, shellSection.Parent) &&
				ReferenceEquals(shellContent, shellSection.CurrentItem) &&
				IsSameStack(stack, shellSection.Stack);
			if (isTabReselection)
				_tabReselection.Section = null;

			if (AccumulateNavigatedEvents)
				return true;

			var proposedState = GetNavigationState(shellItem, shellSection, shellContent,
				isTabReselection ? null : stack, isTabReselection ? null : shellSection.Navigation.ModalStack);
			var navArgs = ProposeNavigation(source, proposedState, canCancel, isAnimated);
			if (isTabReselection)
				_tabReselection.Proposal = navArgs;

			if (navArgs.DeferralCount > 0)
			{
				navArgs.RegisterDeferralCompletedCallBack(async () =>
				{
					if (navArgs.Cancelled)
					{
						return;
					}

					Func<Task> navigationTask = () => GoToAsync(new ShellNavigationParameters
					{
						TargetState = navArgs.Target,
						Animated = navArgs.Animate,
						DeferredArgs = navArgs,
						PopAllPagesNotSpecifiedOnTargetState = isTabReselection
					});

					await _shell
						.FindDispatcher()
						.DispatchIfRequiredAsync(navigationTask);
				});
			}

			return !navArgs.NavigationDelayedOrCancelled;
		}

		static bool IsSameStack(IReadOnlyList<Page> proposedStack, IReadOnlyList<Page> sectionStack)
		{
			if (ReferenceEquals(proposedStack, sectionStack))
				return true;
			if (proposedStack is null || proposedStack.Count != sectionStack.Count)
				return false;

			for (int i = 0; i < sectionStack.Count; i++)
			{
				if (!ReferenceEquals(proposedStack[i], sectionStack[i]))
					return false;
			}

			return true;
		}

		ShellNavigatingEventArgs ProposeNavigation(
			ShellNavigationSource source,
			ShellNavigationState proposedState,
			bool canCancel,
			bool isAnimated)
		{
			if (AccumulateNavigatedEvents)
				return null;

			var navArgs = new ShellNavigatingEventArgs(_shell.CurrentState, proposedState, source, canCancel)
			{
				Animate = isAnimated
			};

			HandleNavigating(navArgs);

			return navArgs;
		}

		public void HandleNavigating(ShellNavigatingEventArgs args)
		{
			if (!args.DeferredEventArgs)
			{
				Navigating?.Invoke(this, args);
			}
			else
			{
				return;
			}
		}

		public static ShellNavigationSource CalculateNavigationSource(Shell shell, ShellNavigationState current, ShellNavigationRequest request)
		{
			if (request.StackRequest == ShellNavigationRequest.WhatToDoWithTheStack.PushToIt)
				return ShellNavigationSource.Push;

			if (current == null)
				return ShellNavigationSource.ShellItemChanged;

			var targetUri = ShellUriHandler.ConvertToStandardFormat(shell, request.Request.FullUri);
			var currentUri = ShellUriHandler.ConvertToStandardFormat(shell, current.FullLocation);

			var targetPaths = ShellUriHandler.RetrievePaths(targetUri.PathAndQuery);
			var currentPaths = ShellUriHandler.RetrievePaths(currentUri.PathAndQuery);

			var targetPathsLength = targetPaths.Length;
			var currentPathsLength = currentPaths.Length;

			if (targetPathsLength < 4 || currentPathsLength < 4)
				return ShellNavigationSource.Unknown;

			if (targetPaths[1] != currentPaths[1])
				return ShellNavigationSource.ShellItemChanged;
			if (targetPaths[2] != currentPaths[2])
				return ShellNavigationSource.ShellSectionChanged;
			if (targetPaths[3] != currentPaths[3])
				return ShellNavigationSource.ShellContentChanged;

			if (targetPathsLength == currentPathsLength)
				return ShellNavigationSource.Unknown;

			if (targetPathsLength < currentPathsLength)
			{
				for (var i = 0; i < targetPathsLength; i++)
				{
					var targetPath = targetPaths[i];
					if (targetPath != currentPaths[i])
						break;

					if (i == targetPathsLength - 1)
					{
						if (targetPathsLength == 4)
							return ShellNavigationSource.PopToRoot;

						return ShellNavigationSource.Pop;
					}
				}

				if (targetPaths[targetPathsLength - 1] == currentPaths[currentPathsLength - 1])
					return ShellNavigationSource.Remove;

				if (targetPathsLength == 4)
					return ShellNavigationSource.PopToRoot;

				return ShellNavigationSource.Pop;
			}
			else if (targetPathsLength > currentPathsLength)
			{
				for (var i = 0; i < currentPathsLength; i++)
				{
					if (targetPaths[i] != currentPaths[i])
						break;

					if (i == targetPathsLength - 1)
						return ShellNavigationSource.Push;
				}
			}

			if (targetPaths[targetPathsLength - 1] == currentPaths[currentPathsLength - 1])
				return ShellNavigationSource.Insert;

			return ShellNavigationSource.Push;
		}

		public static ShellNavigationParameters GetNavigationParameters(
			ShellItem shellItem,
			ShellSection shellSection,
			ShellContent shellContent,
			IReadOnlyList<Page> sectionStack,
			IReadOnlyList<Page> modalStack,
			bool isBottomSheetDismissal = false)
		{
			var state = GetNavigationState(shellItem, shellSection, shellContent, sectionStack, modalStack);
			var navStack = shellSection.Navigation.NavigationStack;

			var topModal = modalStack?.Count > 0 ? modalStack[modalStack.Count - 1] : null;
			var topNavStackPage = topModal ?? (navStack?.Count > 0 ? navStack[navStack.Count - 1] : null);
			if (isBottomSheetDismissal && topModal?.Navigation.NavigationStack is { Count: > 1 } modalNavigationStack)
			{
				// The route ends at the last pushed page, not the modal that contains it.
				topNavStackPage = modalNavigationStack[modalNavigationStack.Count - 1];
			}

			var queryParametersTarget =
				topNavStackPage as BindableObject ??
				(shellContent?.Content as BindableObject) ??
				shellContent;

			ShellRouteParameters routeParameters = null;

			if (queryParametersTarget?.GetValue(ShellContent.QueryAttributesProperty) is
				ShellRouteParameters shellRouteParameters)
			{
				routeParameters = shellRouteParameters;
			}

			return new ShellNavigationParameters()
			{
				TargetState = state,
				Animated = false,
				EnableRelativeShellRoutes = false,
				DeferredArgs = null,
				Parameters = routeParameters,
				IsBottomSheetDismissal = isBottomSheetDismissal
			};
		}

		public static ShellNavigationState GetNavigationState(ShellItem shellItem, ShellSection shellSection, ShellContent shellContent, IReadOnlyList<Page> sectionStack, IReadOnlyList<Page> modalStack)
		{
			List<string> routeStack = new List<string>();

			bool stackAtRoot = sectionStack == null || sectionStack.Count <= 1;
			bool hasUserDefinedRoute =
				(Routing.IsUserDefined(shellItem)) ||
				(Routing.IsUserDefined(shellSection)) ||
				(Routing.IsUserDefined(shellContent));

			if (shellItem != null)
			{
				var shellItemRoute = shellItem.Route;
				routeStack.Add(shellItemRoute);

				if (shellSection != null)
				{
					var shellSectionRoute = shellSection.Route;
					routeStack.Add(shellSectionRoute);

					if (shellContent != null)
					{
						var shellContentRoute = shellContent.Route;
						routeStack.Add(shellContentRoute);
					}

					if (!stackAtRoot)
					{
						for (int i = 1; i < sectionStack.Count; i++)
						{
							var page = sectionStack[i];
							routeStack.AddRange(ShellUriHandler.CollapsePath(Routing.GetResolvedRoute(page) ?? Routing.GetRoute(page), routeStack, hasUserDefinedRoute));
						}
					}

					if (modalStack != null && modalStack.Count > 0)
					{
						for (int i = 0; i < modalStack.Count; i++)
						{
							var topPage = modalStack[i];

							routeStack.AddRange(ShellUriHandler.CollapsePath(Routing.GetResolvedRoute(topPage) ?? Routing.GetRoute(topPage), routeStack, hasUserDefinedRoute));

							for (int j = 1; j < topPage.Navigation.NavigationStack.Count; j++)
							{
								routeStack.AddRange(ShellUriHandler.CollapsePath(Routing.GetResolvedRoute(topPage.Navigation.NavigationStack[j]) ?? Routing.GetRoute(topPage.Navigation.NavigationStack[j]), routeStack, hasUserDefinedRoute));
							}
						}
					}
				}
			}

			if (routeStack.Count > 0)
				routeStack.Insert(0, "/");

			return new ShellNavigationState(String.Join("/", routeStack), true);
		}

		public static List<Page> BuildFlattenedNavigationStack(Shell shell)
		{
			var section = shell.CurrentItem.CurrentItem;
			return BuildFlattenedNavigationStack(section.Stack, section.Navigation.ModalStack);
		}

		public static List<Page> BuildFlattenedNavigationStack(IReadOnlyList<Page> startingList, IReadOnlyList<Page> modalStack)
		{
			var returnValue = startingList.ToList();
			if (modalStack == null)
				return returnValue;

			for (int i = 0; i < modalStack.Count; i++)
			{
				returnValue.Add(modalStack[i]);
				for (int j = 1; j < modalStack[i].Navigation.NavigationStack.Count; j++)
				{
					returnValue.Add(modalStack[i].Navigation.NavigationStack[j]);
				}
			}

			return returnValue;
		}
	}
}
