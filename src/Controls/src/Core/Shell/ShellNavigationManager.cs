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
		(ShellItem Item, ShellSection Section, ShellContent Content, (Page Page, bool Created)[] Pages) _moreTabSelection;

		internal Page PreparedMoreTabCurrentPage =>
			_moreTabSelection.Pages != null &&
			ReferenceEquals(_shell.CurrentItem, _moreTabSelection.Item) &&
			ReferenceEquals(_moreTabSelection.Item.CurrentItem, _moreTabSelection.Section) &&
			ReferenceEquals(_moreTabSelection.Section.CurrentItem, _moreTabSelection.Content) &&
			_moreTabSelection.Section.Stack.Count == 1 &&
			_moreTabSelection.Section.Navigation.ModalStack.Count == 0 &&
			AllPreparedRoutesAreNonModal(_moreTabSelection.Pages)
				? _moreTabSelection.Pages[_moreTabSelection.Pages.Length - 1].Page
				: null;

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

			bool navigationRequestComputedLocally = navigationRequest is null;
			navigationRequest ??= ShellUriHandler.GetNavigationRequest(_shell, state.FullLocation, enableRelativeShellRoutes, shellNavigationParameters: shellNavigationParameters);

			int leadingPops = ShellUriHandler.CountLeadingDotDotSegments(state.FullLocation);

			bool isRelativePopping = ShellUriHandler.IsTargetRelativePop(shellNavigationParameters);
			var parameters = shellNavigationParameters.Parameters ?? new ShellRouteParameters();

			ShellNavigationSource source = CalculateNavigationSource(_shell, _shell.CurrentState, navigationRequest);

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

				navigationRequest = ShellUriHandler.GetNavigationRequest(_shell, state.FullLocation, enableRelativeShellRoutes, shellNavigationParameters: shellNavigationParameters);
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

			Routing.RegisterImplicitPageRoutes(_shell);

			_accumulateNavigatedEvents = true;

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

			bool deferGlobalRouteUntilMoreTabIsSelected =
				navigationRequest.Request.GlobalRoutes.Count > 0 &&
				nextActiveSection != currentShellSection &&
				_shell.Handler != null &&
				IsTargetInMoreTab(shellItem, nextActiveSection);

			bool preparesRetainedMoreStack = false;
			bool preparesRootOnlyMoreRoute = false;
			(Page Page, bool Created)[] preparedPages = null;
			if (deferGlobalRouteUntilMoreTabIsSelected &&
				!isRelativePopping &&
				navigationRequest.StackRequest == ShellNavigationRequest.WhatToDoWithTheStack.ReplaceIt)
			{
				var modalStack = nextActiveSection.Navigation.ModalStack;
				var stack = modalStack.Count == 0
					? nextActiveSection.Stack
					: BuildFlattenedNavigationStack(nextActiveSection.Stack, modalStack);
				var routes = navigationRequest.Request.GlobalRoutes;
				int nonModalCount = nextActiveSection.Stack.Count;
				// A retained nonmodal prefix only needs to remove suffix pages and dismiss any modals.
				// Once the first modal is retained, subsequent routes stay on the modal stack.
				if ((routes.Count < nonModalCount && StackStartsWithGlobalRoutes(stack, routes, routes.Count)) ||
					(modalStack.Count > 0 && routes.Count >= nonModalCount && StackStartsWithGlobalRoutes(stack, routes, nonModalCount)))
				{
					deferGlobalRouteUntilMoreTabIsSelected = false;
				}
				else
				{
					int modalCount = modalStack.Count;
					int nextRouteIndex = 0;
					AdvanceRetainedPrefix();
					bool trimsNonModalSuffix = modalCount > 0 && nextRouteIndex < nonModalCount - 1;
					bool firstModalMatches = modalCount > 0 && nextRouteIndex < routes.Count &&
						Routing.GetRoute(stack[nonModalCount]) == routes[nextRouteIndex];
					bool retainsModalAfterTrimming = trimsNonModalSuffix && firstModalMatches && CanTrimNonModalSuffix();
					// A positional nonmodal match can force replacement even when the first modal route matches.
					bool canProbe = modalCount == 0
						? CanProbeMoreRoute(stack, routes, nextRouteIndex)
						: trimsNonModalSuffix || !firstModalMatches;
					if (!canProbe && modalCount == 0 && nextActiveSection.TryPruneMoreTabStackForRouteExtension(routes))
					{
						stack = nextActiveSection.Stack;
						nonModalCount = stack.Count;
						nextRouteIndex = 0;
						AdvanceRetainedPrefix();
						canProbe = CanProbeMoreRoute(stack, routes, nextRouteIndex);
					}

					if (nextRouteIndex < routes.Count && canProbe)
					{
						var snapshot = nextActiveSection.Stack.ToArray();
						var services = _shell.FindMauiContext()?.Services;
						preparedPages = new (Page, bool)[routes.Count];
						if (modalCount > 0)
						{
							// Prune the inactive stack and reconcile its modals before creating a replacement route.
							await nextActiveSection.PrepareMoreTabModalReplacement(navigationRequest, parameters, services, preparedPages);
						}

						if (retainsModalAfterTrimming)
						{
							// A retained modal's query can change either stack.
							var currentModals = nextActiveSection.Navigation.ModalStack;
							deferGlobalRouteUntilMoreTabIsSelected = !TrimmedPrefixStillMatches(nextActiveSection.Stack) ||
								currentModals.Count == 0 || !ReferenceEquals(currentModals[0], stack[nonModalCount]);
						}
						else if (modalCount == 0 || StackStillMatches())
						{
							var page = nextActiveSection.CreateGlobalRoutePage(navigationRequest, nextRouteIndex, parameters, services);
							preparedPages[nextRouteIndex] = (page, true);
							// Route creation and query callbacks can change the destination stack.
							bool stackStillMatches = StackStillMatches();
							bool isModal = ShellSection.IsModal(page);
							// Only a populated stack can be replaced on its owning controller before selection.
							preparesRetainedMoreStack = stackStillMatches && modalCount == 0 && !isModal && snapshot.Length > 1;
							deferGlobalRouteUntilMoreTabIsSelected = !stackStillMatches || (!isModal && !preparesRetainedMoreStack);

							if (stackStillMatches && modalCount == 0 && !isModal && snapshot.Length == 1)
							{
								for (int i = 1; i < routes.Count; i++)
								{
									page = nextActiveSection.CreateGlobalRoutePage(navigationRequest, i, parameters, services);
									preparedPages[i] = (page, true);
									if (ShellSection.IsModal(page) || !StackStillMatches())
										break;
								}

								preparesRootOnlyMoreRoute = StackStillMatches() && preparedPages[preparedPages.Length - 1].Created;
							}
						}

						bool StackStillMatches()
						{
							var currentStack = nextActiveSection.Stack;
							return nextActiveSection.Navigation.ModalStack.Count == 0 &&
								StackStartsWithGlobalRoutes(currentStack, routes, nextRouteIndex) &&
								CanProbeMoreRoute(currentStack, routes, nextRouteIndex) &&
								(trimsNonModalSuffix ? TrimmedPrefixStillMatches(currentStack) :
									currentStack.SequenceEqual(snapshot, ShellSection.PageReferenceComparer.Instance));
						}

						bool TrimmedPrefixStillMatches(IReadOnlyList<Page> currentStack)
						{
							if (currentStack.Count != nextRouteIndex + 1)
								return false;

							for (int i = 0; i < currentStack.Count; i++)
								if (!ReferenceEquals(currentStack[i], snapshot[i]))
									return false;

							return true;
						}
					}

					void AdvanceRetainedPrefix()
					{
						while (nextRouteIndex < routes.Count && nextRouteIndex + 1 < nonModalCount &&
							Routing.GetRoute(stack[nextRouteIndex + 1]) == routes[nextRouteIndex])
							nextRouteIndex++;
					}

					bool CanTrimNonModalSuffix()
					{
						// Replacement keeps pages whose routes still match at the same index.
						for (int i = nextRouteIndex + 1; i < routes.Count && i + 1 < nonModalCount; i++)
							if (Routing.GetRoute(stack[i + 1]) == routes[i])
								return false;

						return true;
					}
				}
			}

			// Prebuild replacement stacks before switching sections except when iOS must first select a tab from More.
			if (navigationRequest.Request.GlobalRoutes.Count > 0 &&
				nextActiveSection != null &&
				navigationRequest.StackRequest == ShellNavigationRequest.WhatToDoWithTheStack.ReplaceIt &&
				!deferGlobalRouteUntilMoreTabIsSelected)
			{
				// Let selection send the prepared page's appearance before publishing CurrentState.
				using var retainedStackAppearance = preparesRetainedMoreStack ? nextActiveSection.DeferMoreTabPageAppearance() : null;
				modalStackPreBuilt = true;

				bool? isAnimated = (nextActiveSection != currentShellSection) ? false : animate;
				await nextActiveSection.GoToAsync(navigationRequest, parameters, _shell.FindMauiContext()?.Services, isAnimated, isRelativePopping, preparedPages: preparedPages);
			}

			if (shellItem != null)
			{
				bool prepareRetainedRoute = deferGlobalRouteUntilMoreTabIsSelected && !isRelativePopping &&
					navigationRequest.StackRequest == ShellNavigationRequest.WhatToDoWithTheStack.ReplaceIt;
				using var deferAppearance = deferGlobalRouteUntilMoreTabIsSelected
					? nextActiveSection.DeferMoreTabPageAppearance(prepareRetainedRoute ? navigationRequest : null)
					: null;

				if (prepareRetainedRoute)
				{
					var services = _shell.FindMauiContext()?.Services;
					preparedPages = nextActiveSection.PrepareRetainedMoreTabRouteQueries(navigationRequest, parameters, services, out bool canPresentModalBeforeSelection, preparedPages);
					if (canPresentModalBeforeSelection)
					{
						await nextActiveSection.GoToAsync(navigationRequest, parameters, services, false, false, preparedPages: preparedPages);
						modalStackPreBuilt = true;
						deferGlobalRouteUntilMoreTabIsSelected = false;
					}
				}

				ApplyQueryAttributes(shellItem, parameters, navigationRequest.Request.Section == null, false);
				bool navigatedToNewShellElement = false;

				if (shellSection != null && shellContent != null)
				{
					ApplyQueryAttributes(shellContent, parameters, navigationRequest.Request.GlobalRoutes.Count == 0, isRelativePopping);
					if (shellSection.CurrentItem != shellContent)
					{
						shellSection.SetValueFromRenderer(ShellSection.CurrentItemProperty, shellContent);
						navigatedToNewShellElement = true;
					}
				}

				if (shellSection != null)
					ApplyQueryAttributes(shellSection, parameters, navigationRequest.Request.Content == null, false);

				var previousMoreTabSelection = _moreTabSelection;
				// Expose the queried page during selection without touching UIKit's shared More stack.
				_moreTabSelection = preparesRootOnlyMoreRoute
					? (shellItem, nextActiveSection, shellContent ?? nextActiveSection.CurrentItem, preparedPages)
					: default;

				try
				{
					if (shellSection != null && shellItem.CurrentItem != shellSection)
					{
						shellItem.SetValueFromRenderer(ShellItem.CurrentItemProperty, shellSection);
						navigatedToNewShellElement = true;
					}

					if (_shell.CurrentItem != shellItem)
					{
						_shell.SetValueFromRenderer(Shell.CurrentItemProperty, shellItem);
						navigatedToNewShellElement = true;
					}
				}
				finally
				{
					_moreTabSelection = previousMoreTabSelection;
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

				// Deferred replacements reconcile the shared modal stack when building the destination route.
				if (!modalStackPreBuilt &&
					!(deferGlobalRouteUntilMoreTabIsSelected && navigationRequest.StackRequest == ShellNavigationRequest.WhatToDoWithTheStack.ReplaceIt) &&
					currentShellSection?.Navigation.ModalStack.Count > 0)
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

						await currentShellSection.PopModalStackToPage(null, animate);
					}
				}

				if (navigationRequest.Request.GlobalRoutes.Count > 0 &&
					(navigationRequest.StackRequest != ShellNavigationRequest.WhatToDoWithTheStack.ReplaceIt ||
					deferGlobalRouteUntilMoreTabIsSelected))
				{
					// TODO get rid of this hack and fix so if there's a stack the current page doesn't display
					bool? isAnimated = deferGlobalRouteUntilMoreTabIsSelected && nextActiveSection != currentShellSection
						? false
						: animate;
					var destinationShellItem = shellItem;
					var destinationSection = nextActiveSection;
					await _shell.Dispatcher.DispatchAsync(() =>
					{
						if (deferGlobalRouteUntilMoreTabIsSelected)
						{
							if (!ReferenceEquals(_shell.CurrentItem, destinationShellItem) ||
								!ReferenceEquals(destinationShellItem.CurrentItem, destinationSection))
							{
								return Task.CompletedTask;
							}

							return destinationSection.GoToAsync(navigationRequest, parameters, _shell.FindMauiContext()?.Services, isAnimated, isRelativePopping, reconcileMoreStack: true, preparedPages: preparedPages);
						}

						return _shell.CurrentItem.CurrentItem.GoToAsync(navigationRequest, parameters, _shell.FindMauiContext()?.Services, isAnimated, isRelativePopping);
					});
				}
				else if (navigationRequest.Request.GlobalRoutes.Count == 0 &&
					navigationRequest.StackRequest == ShellNavigationRequest.WhatToDoWithTheStack.ReplaceIt &&
					nextActiveSection?.Navigation?.NavigationStack?.Count > 1)
				{
					// TODO get rid of this hack and fix so if there's a stack the current page doesn't display
					await _shell.Dispatcher.DispatchAsync(() =>
					{
						return _shell.CurrentItem.CurrentItem.GoToAsync(navigationRequest, parameters, _shell.FindMauiContext()?.Services, animate, isRelativePopping);
					});
				}
			}
			else
			{
				await _shell.CurrentItem.CurrentItem.GoToAsync(navigationRequest, parameters, _shell.FindMauiContext()?.Services, animate, isRelativePopping);
			}

			// Setting the current item isn't an async operation but it triggers an async
			// navigation path. So this waits until that's finished before returning from GotoAsync
			if (_shell?.CurrentItem?.CurrentItem?.PendingNavigationTask != null)
				await (_shell?.CurrentItem?.CurrentItem?.PendingNavigationTask ?? Task.CompletedTask);

			(_shell as IShellController).UpdateCurrentState(source);
			_accumulateNavigatedEvents = false;

			// this can be null in the event that no navigation actually took place!
			if (_accumulatedEvent != null)
				HandleNavigated(_accumulatedEvent);
		}

		static bool IsTargetInMoreTab(ShellItem shellItem, ShellSection shellSection)
		{
#if IOS
			if (shellItem is IShellItemController shellItemController && shellSection != null)
			{
				var sections = shellItemController.GetItems();
				int sectionIndex = sections.IndexOf(shellSection);
				return sections.Count > 5 && sectionIndex >= 4;
			}
#endif
			return false;
		}

		static bool AllPreparedRoutesAreNonModal((Page Page, bool Created)[] preparedPages)
		{
			// A later route's query can change the presentation mode of an earlier page.
			for (int i = 0; i < preparedPages.Length; i++)
				if (ShellSection.IsModal(preparedPages[i].Page))
					return false;

			return true;
		}

		internal static bool StackStartsWithGlobalRoutes(IReadOnlyList<Page> stack, List<string> globalRoutes, int routeCount)
		{
			if (stack.Count <= routeCount)
				return false;

			for (int i = 0; i < routeCount; i++)
				if (Routing.GetRoute(stack[i + 1]) != globalRoutes[i])
					return false;

			return true;
		}

		static bool CanProbeMoreRoute(IReadOnlyList<Page> stack, List<string> routes, int firstMissingRoute)
		{
			// Let normal replacement prune any intervening pages before creating a new route page.
			for (int i = firstMissingRoute; i < routes.Count && i + 1 < stack.Count; i++)
			{
				int start = i == firstMissingRoute ? i + 1 : i + 2;
				for (int j = start; j < stack.Count; j++)
					if (Routing.GetRoute(stack[j]) == routes[i])
						return false;
			}

			return true;
		}

		ActionDisposable _waitingForWindow;
		public void HandleNavigated(ShellNavigatedEventArgs args)
		{
			_waitingForWindow?.Dispose();
			_waitingForWindow = null;

			// we don't want to fire Navigated until shell is attached to an actual window
			if (_shell.Window == null || _shell.CurrentPage == null)
			{
				_shell.PropertyChanged += WaitForWindowToSet;
				var shellContent = _shell?.CurrentItem?.CurrentItem?.CurrentItem;

				shellContent?.ChildAdded += WaitForWindowToSet;

				_waitingForWindow = new ActionDisposable(() =>
				{
					_shell.PropertyChanged -= WaitForWindowToSet;
					shellContent?.ChildAdded -= WaitForWindowToSet;
				});

				void WaitForWindowToSet(object sender, EventArgs e)
				{
					if (_shell.Window != null &&
						_shell.CurrentPage != null)
					{
						_waitingForWindow?.Dispose();
						_waitingForWindow = null;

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
					element.SetValue(ShellContent.QueryAttributesProperty, mergedData);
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
					element.SetValue(ShellContent.QueryAttributesProperty, mergedData);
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
					element.SetValue(ShellContent.QueryAttributesProperty, mergedData);
				}
			}

			ShellRouteParameters MergeData(Element shellElement, ShellRouteParameters data, bool isPopping)
			{
				if (!isPopping)
					return data;

				var returnValue = new ShellRouteParameters(data);

				var existing = (ShellRouteParameters)shellElement.GetValue(ShellContent.QueryAttributesProperty);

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
						else
							returnValue[datum.Key] = datum.Value;
					}
				}

				return returnValue;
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
			if (AccumulateNavigatedEvents)
				return true;

			var proposedState = GetNavigationState(shellItem, shellSection, shellContent, stack, shellSection.Navigation.ModalStack, isNavigateThroughTab: true);
			var navArgs = ProposeNavigation(source, proposedState, canCancel, isAnimated);

			if (navArgs.DeferralCount > 0)
			{
				navArgs.RegisterDeferralCompletedCallBack(async () =>
				{
					if (navArgs.Cancelled)
					{
						return;
					}

					Func<Task> navigationTask = () => GoToAsync(navArgs.Target, navArgs.Animate, false, navArgs);

					await _shell
						.FindDispatcher()
						.DispatchIfRequiredAsync(navigationTask);
				});
			}

			return !navArgs.NavigationDelayedOrCancelled;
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
			IReadOnlyList<Page> modalStack)
		{
			var state = GetNavigationState(shellItem, shellSection, shellContent, sectionStack, modalStack);
			var navStack = shellSection.Navigation.NavigationStack;

			var topNavStackPage =
				(modalStack?.Count > 0 ? modalStack[modalStack.Count - 1] : null) ??
				(navStack?.Count > 0 ? navStack[navStack.Count - 1] : null);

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
				Parameters = routeParameters
			};
		}

		public static ShellNavigationState GetNavigationState(ShellItem shellItem, ShellSection shellSection, ShellContent shellContent, IReadOnlyList<Page> sectionStack, IReadOnlyList<Page> modalStack, bool isNavigateThroughTab = false)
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

#if IOS || MACCATALYST
			// This fix addresses #25599 (Navigating event showing same Current and Target when
			// re-tapping a tab on iOS). It only applies when called from the Navigating event
			// context (ProposeNavigationOutsideGotoAsync), not when updating Shell.CurrentState.
			// Applying it in UpdateCurrentState would cause Shell.CurrentState to be stale
			// after a GoToAsync deep-navigation (#34662).
			if (isNavigateThroughTab && Shell.Current?.CurrentState?.Location is not null)
			{
				var currentRoute = Shell.Current?.CurrentState?.Location?.ToString();
				if (!string.IsNullOrEmpty(currentRoute))
				{
					var currentPaths = new List<string>(currentRoute.Split('/'));
					// Indices 0 and 1 of both routeStack and currentPaths are dummy/empty values
					// The first meaningful route segment is at index 2.
					if (currentPaths.Count == routeStack.Count && currentPaths.Count > 3 && currentPaths[2] == routeStack[2])
					{
						// Current route is same as the new route, so remove the last elements of the routeStack
						routeStack.RemoveRange(3, routeStack.Count - 3);
					}
				}
			}
#endif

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
