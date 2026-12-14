#nullable disable
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Maui.Controls.Internals;

namespace Microsoft.Maui.Controls
{
	/// <summary>
	/// Represents a group of items within a <see cref="ShellItem"/>. This is an alias for <see cref="ShellSection"/>.
	/// </summary>
	[EditorBrowsable(EditorBrowsableState.Always)]
	public class Tab : ShellSection
	{
	}

	/// <summary>
	/// Represents a group of tabs within a <see cref="Controls.ShellItem"/>. Contains <see cref="ShellContent"/> items.
	/// </summary>
	[ContentProperty(nameof(Items))]
	[EditorBrowsable(EditorBrowsableState.Never)]
	[TypeConverter(typeof(ShellSectionTypeConverter))]
	[DebuggerTypeProxy(typeof(ShellSectionDebugView))]
	public partial class ShellSection : ShellGroupItem, IShellSectionController, IPropertyPropagationController, IVisualTreeElement, IStackNavigation
	{
		internal sealed class PageReferenceComparer : IEqualityComparer<Page>
		{
			internal static readonly PageReferenceComparer Instance = new();

			public bool Equals(Page x, Page y) => ReferenceEquals(x, y);

			public int GetHashCode(Page obj) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj);
		}

		#region PropertyKeys

		static readonly BindablePropertyKey ItemsPropertyKey =
			BindableProperty.CreateReadOnly(nameof(Items), typeof(ShellContentCollection), typeof(ShellSection), null,
				defaultValueCreator: bo => new ShellContentCollection() { Inner = new ElementCollection<ShellContent>(((ShellSection)bo).DeclaredChildren) });

		#endregion PropertyKeys

		#region IShellSectionController

		IShellSectionController ShellSectionController => this;
		readonly List<(object Observer, Action<Page> Callback)> _displayedPageObservers =
			new List<(object Observer, Action<Page> Callback)>();
		readonly List<IShellContentInsetObserver> _observers = new List<IShellContentInsetObserver>();
		Thickness _lastInset;
		double _lastTabThickness;

		event EventHandler<NavigationRequestedEventArgs> IShellSectionController.NavigationRequested
		{
			add { _navigationRequested += value; }
			remove { _navigationRequested -= value; }
		}

		event EventHandler<NavigationRequestedEventArgs> _navigationRequested;

		Page IShellSectionController.PresentedPage
		{
			get
			{
				if (Navigation.ModalStack.Count > 0)
				{
					if (Navigation.ModalStack[Navigation.ModalStack.Count - 1] is NavigationPage np)
						return np.Navigation.NavigationStack[np.Navigation.NavigationStack.Count - 1];

					return Navigation.ModalStack[Navigation.ModalStack.Count - 1];
				}

				if (_navStack.Count > 1)
					return _navStack[_navStack.Count - 1];

				return ((IShellContentController)CurrentItem)?.Page;
			}
		}

		void IShellSectionController.AddContentInsetObserver(IShellContentInsetObserver observer)
		{
			if (!_observers.Contains(observer))
				_observers.Add(observer);

			observer.OnInsetChanged(_lastInset, _lastTabThickness);
		}

		void IShellSectionController.AddDisplayedPageObserver(object observer, Action<Page> callback)
		{
			_displayedPageObservers.Add((observer, callback));
			callback(DisplayedPage);
		}

		bool IShellSectionController.RemoveContentInsetObserver(IShellContentInsetObserver observer)
		{
			return _observers.Remove(observer);
		}

		bool IShellSectionController.RemoveDisplayedPageObserver(object observer)
		{
			foreach (var item in _displayedPageObservers)
			{
				if (item.Observer == observer)
				{
					return _displayedPageObservers.Remove(item);
				}
			}
			return false;
		}

		void IShellSectionController.SendInsetChanged(Thickness inset, double tabThickness)
		{
			foreach (var observer in _observers)
			{
				observer.OnInsetChanged(inset, tabThickness);
			}
			_lastInset = inset;
			_lastTabThickness = tabThickness;
		}
		async void IShellSectionController.SendPopping(Task poppingCompleted)
		{
			if (_navStack.Count <= 1)
				throw new Exception("Nav Stack consistency error");

			var page = _navStack[_navStack.Count - 1];

			_navStack.Remove(page);
			UpdateDisplayedPage();

			await poppingCompleted;

			RemovePage(page);

			(Parent?.Parent as IShellController)?.UpdateCurrentState(ShellNavigationSource.Pop);
		}

		async void IShellSectionController.SendPoppingToRoot(Task finishedPopping)
		{
			if (_navStack.Count <= 1)
				throw new Exception("Nav Stack consistency error");

			var oldStack = _navStack;
			_navStack = new List<Page> { null };

			for (int i = 1; i < oldStack.Count; i++)
				oldStack[i].SendDisappearing();

			UpdateDisplayedPage();
			await finishedPopping;

			for (int i = 1; i < oldStack.Count; i++)
				RemovePage(oldStack[i]);

			(Parent?.Parent as IShellController)?.UpdateCurrentState(ShellNavigationSource.PopToRoot);
		}

		[Obsolete]
		[EditorBrowsable(EditorBrowsableState.Never)]

		void IShellSectionController.SendPopped()
		{
			if (_navStack.Count <= 1)
				throw new Exception("Nav Stack consistency error");

			var last = _navStack[_navStack.Count - 1];
			_navStack.Remove(last);

			RemovePage(last);
		}

		// we want the list returned from here to remain point in time accurate
		ReadOnlyCollection<ShellContent> IShellSectionController.GetItems() => ((ShellContentCollection)Items).VisibleItemsReadOnly;

		[Obsolete]
		[EditorBrowsable(EditorBrowsableState.Never)]
		void IShellSectionController.SendPopping(Page page)
		{
			if (_navStack.Count <= 1)
				throw new Exception("Nav Stack consistency error");

			_navStack.Remove(page);
			SendAppearanceChanged();
		}

		[Obsolete]
		[EditorBrowsable(EditorBrowsableState.Never)]
		void IShellSectionController.SendPopped(Page page)
		{
			if (_navStack.Contains(page))
				_navStack.Remove(page);

			RemovePage(page);
		}


		event NotifyCollectionChangedEventHandler IShellSectionController.ItemsCollectionChanged
		{
			add { ((ShellContentCollection)Items).VisibleItemsChanged += value; }
			remove { ((ShellContentCollection)Items).VisibleItemsChanged -= value; }
		}

		#endregion IShellSectionController

		#region IPropertyPropagationController
		void IPropertyPropagationController.PropagatePropertyChanged(string propertyName)
		{
			PropertyPropagationExtensions.PropagatePropertyChanged(propertyName, this, ((IVisualTreeElement)this).GetVisualChildren());
		}
		#endregion

		/// <summary>Bindable property for <see cref="CurrentItem"/>.</summary>
		public static readonly BindableProperty CurrentItemProperty =
			BindableProperty.Create(nameof(CurrentItem), typeof(ShellContent), typeof(ShellSection), null, BindingMode.TwoWay,
				propertyChanged: OnCurrentItemChanged);

		/// <summary>Bindable property for <see cref="Items"/>.</summary>
		public static readonly BindableProperty ItemsProperty = ItemsPropertyKey.BindableProperty;

		Page _displayedPage;
		List<Page> _navStack = new List<Page> { null };
		internal bool IsPushingModalStack { get; private set; }
		internal bool IsPoppingModalStack { get; private set; }

		/// <summary>
		/// Creates a new <see cref="ShellSection"/> instance.
		/// </summary>
		public ShellSection()
		{
			((ShellElementCollection)Items).VisibleItemsChangedInternal += (_, args) =>
			{
				if (args.OldItems != null)
				{
					foreach (Element item in args.OldItems)
					{
						OnVisibleChildRemoved(item);
					}
				}

				if (args.NewItems != null)
				{
					foreach (Element item in args.NewItems)
					{
						OnVisibleChildAdded(item);
					}
				}

				SendStructureChanged();
			};

			Navigation = new NavigationImpl(this);
		}

		/// <summary>
		/// Gets or sets the currently selected <see cref="ShellContent"/>. This is a bindable property.
		/// </summary>
		public ShellContent CurrentItem
		{
			get { return (ShellContent)GetValue(CurrentItemProperty); }
			set { SetValue(CurrentItemProperty, value); }
		}

		/// <summary>
		/// Gets the collection of <see cref="ShellContent"/> items in this section. This is a bindable property.
		/// </summary>
		public IList<ShellContent> Items => (IList<ShellContent>)GetValue(ItemsProperty);
		internal override ShellElementCollection ShellElementCollection => (ShellElementCollection)Items;

		/// <summary>
		/// Gets the current navigation stack of pages in this section.
		/// </summary>
		public IReadOnlyList<Page> Stack => _navStack;

		internal Page DisplayedPage
		{
			get { return _displayedPage; }
			set
			{
				if (_displayedPage == value)
					return;

				_displayedPage = value;

				foreach (var item in _displayedPageObservers.ToArray())
					item.Callback(_displayedPage);
			}
		}

		Shell Shell => Parent?.Parent as Shell;

		ShellItem ShellItem => Parent as ShellItem;

		internal static ShellSection CreateFromShellContent(ShellContent shellContent)
		{
			if (shellContent.Parent != null)
			{
				var current = (ShellSection)shellContent.Parent;

				if (current.Items.Contains(shellContent))
					current.CurrentItem = shellContent;

				return current;
			}

			var shellSection = new ShellSection();

			var contentRoute = shellContent.Route;

			shellSection.Route = Routing.GenerateImplicitRoute(contentRoute);

			shellSection.Items.Add(shellContent);

			shellSection.SetBinding(TitleProperty, static (BaseShellItem item) => item.Title, BindingMode.OneWay, source: shellContent);
			shellSection.SetBinding(IconProperty, static (BaseShellItem item) => item.Icon, BindingMode.OneWay, source: shellContent);
			shellSection.SetBinding(FlyoutIconProperty, static (BaseShellItem item) => item.FlyoutIcon, BindingMode.OneWay, source: shellContent);
			shellSection.SetBinding(BadgeTextProperty, static (BaseShellItem item) => item.BadgeText, BindingMode.OneWay, source: shellContent);
			shellSection.SetBinding(BadgeColorProperty, static (BaseShellItem item) => item.BadgeColor, BindingMode.OneWay, source: shellContent);
			shellSection.SetBinding(BadgeTextColorProperty, static (BaseShellItem item) => item.BadgeTextColor, BindingMode.OneWay, source: shellContent);

			return shellSection;
		}

		internal static ShellSection CreateFromTemplatedPage(TemplatedPage page)
		{
			return CreateFromShellContent((ShellContent)page);
		}

		public static implicit operator ShellSection(ShellContent shellContent)
		{
			return CreateFromShellContent(shellContent);
		}

		public static implicit operator ShellSection(TemplatedPage page)
		{
			return (ShellSection)(ShellContent)page;
		}

		internal Task PrepareMoreTabModalReplacement(ShellNavigationRequest request, ShellRouteParameters queryData, IServiceProvider services, (Page Page, bool Created)[] preparedPages) =>
			PrepareCurrentStackForBeingReplaced(request, queryData, services, false, request.Request.GlobalRoutes, request.Request.ResolvedGlobalRoutes, false, false, preparedPages, dismissModalsOnly: true);

		async Task PrepareCurrentStackForBeingReplaced(ShellNavigationRequest request, ShellRouteParameters queryData, IServiceProvider services, bool? animate, List<string> globalRoutes, List<string> resolvedRoutes, bool isRelativePopping, bool reconcileMoreStack, (Page Page, bool Created)[] preparedPages, bool dismissModalsOnly = false)
		{
			string route = "";
			List<Page> navStack = null;

			// Pop the stack down to where it no longer matches 
			if (request.StackRequest == ShellNavigationRequest.WhatToDoWithTheStack.ReplaceIt)
			{
				// If there's a visible Modal Stack then let's remove the pages under it that
				// are going to be popped so they never become visible and never fire OnAppearing
				if (Navigation.ModalStack.Count > 0)
				{
					var navStackCopy = new List<Page>(_navStack);
					for (int i = 1; i < navStackCopy.Count; i++)
					{
						var routeToRemove = Routing.GetRoute(navStackCopy[i]);
						if (i > globalRoutes.Count || routeToRemove != globalRoutes[i - 1])
						{
							OnRemovePage(navStackCopy[i]);
						}
					}
				}

				RemoveExcessPathsWithinTheRoute();


				// now that we've removed all the extra pages let's find the page on the stack that 
				// will be visible so we can push that as the first visible thing
				// If we already have a modal stack then we don't worry about doing this
				// Modal pages can't be selectively inserted/removed so this only matters when there are
				// no modal pages present
				if (!dismissModalsOnly && Navigation.ModalStack.Count == 0)
				{
					List<Page> pagesToInsert = new List<Page>();
					for (int i = 0; i < globalRoutes.Count; i++)
					{
						bool isLast = i == globalRoutes.Count - 1;
						int navIndex = i + 1;
						// Earlier inserts may have shifted the retained destination past its expected index.
						if (reconcileMoreStack && isLast && pagesToInsert.Count == 0)
							RemoveExcessPathsBeforeRoute(_navStack, globalRoutes[i], i, navIndex);

						// Routes match so don't do anything
						if (navIndex < _navStack.Count && Routing.GetRoute(_navStack[navIndex]) == globalRoutes[i])
						{
							// Update ResolvedRoute in case the resolved value changed
							// (e.g. navigating from product/apple to product/banana)
							if (resolvedRoutes?.Count > i && Routing.IsTemplateRoute(globalRoutes[i]))
								Routing.SetResolvedRoute(_navStack[navIndex], resolvedRoutes[i]);
							continue;
						}

						var page = preparedPages != null && preparedPages[i].Created
							? preparedPages[i].Page
							: GetOrCreateFromRoute(globalRoutes[i], resolvedRoutes?.Count > i ? resolvedRoutes[i] : null, queryData, services, isLast, false);
						if (IsModal(page))
						{
							await PushModalAsync(page, IsNavigationAnimated(page));
#if IOS || MACCATALYST
							// Remove obsolete pages beneath the modal without dismissing and presenting it again.
							while (_navStack.Count > navIndex)
								OnRemovePage(_navStack[_navStack.Count - 1]);
#endif
							break;
						}
						else if (!isLast && navIndex < _navStack.Count)
						{
							Navigation.InsertPageBefore(page, _navStack[navIndex]);
						}
						else
						{
							pagesToInsert.Add(page);
						}
					}

					await PushStackOfPages(pagesToInsert, animate);
					RemoveExcessPathsWithinTheRoute();
				}

				for (int i = 0; i < globalRoutes.Count; i++)
				{
					bool isLast = i == globalRoutes.Count - 1;
					route = globalRoutes[i];

					navStack = ShellNavigationManager.BuildFlattenedNavigationStack(_navStack, Navigation?.ModalStack);

					// if the navStack count is one that means there is nothing pushed
					if (navStack.Count == 1)
						break;

					Page navPage = navStack.Count > i + 1 ? navStack[i + 1] : null;

					if (navPage != null)
					{
						// if the routes don't match then pop this route off the stack
						int popCount = i + 1;

						if (Routing.GetRoute(navPage) == route)
						{
							// if the routes do match and this is the last in the loop
							// pop everything after this route
							popCount = i + 2;
							// The flattened stack appends modal pages after the section stack.
							// A prepared modal was already queried before insertion.
							if (preparedPages == null || !ReferenceEquals(preparedPages[i].Page, navPage) ||
								(preparedPages[i].Created && i + 1 < _navStack.Count))
							{
								ShellNavigationManager.ApplyQueryAttributes(navPage, queryData, isLast, isRelativePopping);
								// Don't re-query a retained page when the deferred route is resumed.
								if (dismissModalsOnly)
									preparedPages[i] = (navPage, false);
							}

							// Update ResolvedRoute for reused template pages
							if (resolvedRoutes?.Count > i && Routing.IsTemplateRoute(route))
								Routing.SetResolvedRoute(navPage, resolvedRoutes[i]);

							// If we're not on the last loop of the stack then continue
							// otherwise pop the rest of the stack
							if (!isLast)
								continue;
						}

						// We use this inside ModalNavigationManager to indicate that we're going to be popping multiple
						// modal pages so we don't want it to fire any appearing events
						IsPoppingModalStack = true;

						while (navStack.Count > popCount && Navigation.ModalStack.Count > 0)
						{
							bool isAnimated = animate ?? IsNavigationAnimated(navStack[navStack.Count - 1]);

							var nextModalPageToPopIndex = navStack.Count - 2;
							// Check if we've reached the last modal page to pop before revealing the target modal page.
							// The IsPoppingModalStack flag instructs ModalNavigationManager to suppress lifecycle events
							// during a bulk pop operation.
							// This approach is required because the standard modal APIs do not support popping multiple
							// pages at once, while Shell URI navigation does.
							// Ideally, this logic would be refactored into ModalNavigationManager to expose batch popping
							// via the INavigation APIs.
							if (nextModalPageToPopIndex >= 0 && navStack[nextModalPageToPopIndex] == navPage)
							{
								IsPoppingModalStack = false;
							}

							if (Navigation.ModalStack.Contains(navStack[navStack.Count - 1]))
							{
								await PopModalAsync(isAnimated);
							}
							else if (Navigation.ModalStack.Count > 0)
							{
								await Navigation.ModalStack[Navigation.ModalStack.Count - 1].Navigation.PopAsync(isAnimated);
							}

							navStack = ShellNavigationManager.BuildFlattenedNavigationStack(_navStack, Navigation?.ModalStack);
						}

						while (_navStack.Count > popCount)
						{
							// Remove middle pages before doing a pop on the visible page so that the transition
							// is seamless
							if ((_navStack.Count - popCount) == 1)
							{
								bool isAnimated = animate ?? IsNavigationAnimated(_navStack[_navStack.Count - 1]);
								await OnPopAsync(isAnimated);
							}
							else
							{
								OnRemovePage(_navStack[_navStack.Count - 2]);
							}
						}

						navStack = ShellNavigationManager.BuildFlattenedNavigationStack(_navStack, Navigation?.ModalStack);

						IsPoppingModalStack = false;

						break;
					}
				}
			}

			void RemoveExcessPathsWithinTheRoute()
			{
				// locate middle routes that were removed
				// //route/page1/page2 => //route/page2
				// Let's just remove page1 instead of pop, pop, add
				for (int i = 0; i < globalRoutes.Count; i++)
					RemoveExcessPathsBeforeRoute(_navStack, globalRoutes[i], i);
			}
		}

		void RemoveExcessPathsBeforeRoute(List<Page> stack, string route, int routeIndex, int startIndex = 1, List<Page> removedPages = null)
		{
			for (int j = startIndex; j < stack.Count; j++)
			{
				if (Routing.GetRoute(stack[j]) != route)
					continue;

				for (int k = j - 1; k > routeIndex; k--)
				{
					if (ReferenceEquals(stack, _navStack))
						OnRemovePage(stack[k]);
					else
					{
						removedPages?.Add(stack[k]);
						stack.RemoveAt(k);
					}
				}

				break;
			}
		}

		Page GetOrCreateFromRoute(string route, string resolvedRoute, ShellRouteParameters queryData, IServiceProvider services, bool isLast, bool isPopping)
		{
			var element = Routing.GetOrCreateContent(route, services);
			if (element is not Page content)
			{
				throw new InvalidOperationException($"Content for route {route} should be of type {nameof(Page)}, but was {element?.GetType().FullName ?? "null"}");
			}

			// For template routes (e.g. "product/{sku}"), store the resolved value
			// (e.g. "product/seed-tomato") in a separate attached property. The
			// page's Route stays as the registered template key so factory
			// lookups and stack-reuse comparisons still work.
			if (resolvedRoute != null && resolvedRoute != route
				&& Routing.IsTemplateRoute(route))
			{
				Routing.SetResolvedRoute(content, resolvedRoute);
			}

			ShellNavigationManager.ApplyQueryAttributes(content, queryData, isLast, isPopping);
			return content;
		}

		internal Page CreateGlobalRoutePage(ShellNavigationRequest request, int index, ShellRouteParameters queryData, IServiceProvider services) =>
			GetOrCreateFromRoute(request.Request.GlobalRoutes[index],
				request.Request.ResolvedGlobalRoutes is { } resolved && index < resolved.Count ? resolved[index] : null,
				queryData, services, index == request.Request.GlobalRoutes.Count - 1, false);

		internal bool TryPruneMoreTabStackForRouteExtension(List<string> routes)
		{
			var sourceStack = _navStack;
			var projectedStack = new List<Page>(sourceStack);
			var removedPages = new List<Page>();
			for (int i = 0; i < routes.Count; i++)
				RemoveExcessPathsBeforeRoute(projectedStack, routes[i], i, removedPages: removedPages);

			// Only commit pruning here when the remaining stack is a complete prefix
			// and the next route can be created without any other middle edits.
			if (removedPages.Count == 0 || projectedStack.Count > routes.Count)
				return false;

			for (int i = 1; i < projectedStack.Count; i++)
				if (Routing.GetRoute(projectedStack[i]) != routes[i - 1])
					return false;

			var expectedStack = new List<Page>(sourceStack);
			foreach (var page in removedPages)
			{
				expectedStack.Remove(page);
				OnRemovePage(page);
				if (!ReferenceEquals(sourceStack, _navStack) ||
					!sourceStack.SequenceEqual(expectedStack, PageReferenceComparer.Instance) ||
					Navigation.ModalStack.Count != 0)
					return false;
			}

			return true;
		}

		internal (Page Page, bool Created)[] PrepareRetainedMoreTabRouteQueries(ShellNavigationRequest request, ShellRouteParameters queryData, IServiceProvider services, out bool canPresentModalBeforeSelection, (Page Page, bool Created)[] prepared = null)
		{
			canPresentModalBeforeSelection = false;
			var routes = request.Request.GlobalRoutes;
			var resolved = request.Request.ResolvedGlobalRoutes;
			var sourceStack = _navStack;
			var stack = sourceStack;
			Page[] snapshot = null;
			bool pruningPending = false;
			for (int i = 0; i < routes.Count && i + 1 < stack.Count; i++)
			{
				int navIndex = i + 1;
				bool isLast = i == routes.Count - 1;
				if (Routing.GetRoute(stack[navIndex]) != routes[i] && ReferenceEquals(stack, _navStack))
				{
					if (Navigation.ModalStack.Count != 0 || !ContainsRetainedRoute(i, navIndex))
						break;

					// Mirror page retention without touching the inactive native stack.
					snapshot ??= sourceStack.ToArray();
					stack = new List<Page>(_navStack);
					for (int j = i; j < routes.Count; j++)
						RemoveExcessPathsBeforeRoute(stack, routes[j], j);
					pruningPending = stack.Count != snapshot.Length;
				}

				if (isLast && !ReferenceEquals(stack, _navStack))
					RemoveExcessPathsBeforeRoute(stack, routes[i], i, navIndex);

				var page = stack[navIndex];
				if (Routing.GetRoute(page) != routes[i])
				{
					if (isLast || !ContainsRetainedRoute(i + 1, navIndex))
						break;

					if (pruningPending)
					{
						// Deliver new-page queries after the same middle removals as normal replacement.
						var expectedAfterRemoval = new List<Page>(snapshot);
						for (int j = snapshot.Length - 2; j > 0; j--)
						{
							if (stack.Contains(snapshot[j]))
								continue;

							expectedAfterRemoval.RemoveAt(j);
							OnRemovePage(snapshot[j]);
							if (!ReferenceEquals(sourceStack, _navStack) ||
								!sourceStack.SequenceEqual(expectedAfterRemoval, PageReferenceComparer.Instance) ||
								Navigation.ModalStack.Count != 0)
								return prepared;
						}
						snapshot = sourceStack.ToArray();
						pruningPending = false;
					}

					page = prepared != null && prepared[i].Created
						? prepared[i].Page
						: GetOrCreateFromRoute(routes[i], resolved?.Count > i ? resolved[i] : null, queryData, services, false, false);
					(prepared ??= new (Page, bool)[routes.Count])[i] = (page, true);
					if (SourceStackChanged() || Navigation.ModalStack.Count != 0)
						break;

					if (IsModal(page))
					{
						// No nonmodal pages need adding if the routes before the modal already
						// exist on the real stack. The rest of the route stays modal.
						canPresentModalBeforeSelection =
							!IsVisibleSection &&
							sourceStack.SequenceEqual(stack, PageReferenceComparer.Instance) &&
							ShellNavigationManager.StackStartsWithGlobalRoutes(sourceStack, routes, i) &&
							Routing.GetRoute(sourceStack[navIndex]) != routes[i];
						break;
					}

					stack.Insert(navIndex, page);
				}
			}

			// Retained callbacks must see the real replacement stack. If a native push
			// is needed, let GoToAsync deliver them after the tab is selected and built.
			if (stack.Count != routes.Count + 1 || !ReferenceEquals(stack[stack.Count - 1], sourceStack[sourceStack.Count - 1]) ||
				Navigation.ModalStack.Count != 0 || (snapshot != null && SourceStackChanged()))
				return prepared;

			for (int i = 0; i < routes.Count; i++)
				if (Routing.GetRoute(stack[i + 1]) != routes[i])
					return prepared;

			snapshot ??= sourceStack.ToArray();
			if (!ReferenceEquals(stack, sourceStack))
			{
				// The iOS handlers route middle edits to the stack that owns the affected controllers.
				for (int i = stack.Count - 2; i > 0; i--)
				{
					if (!ReferenceEquals(sourceStack, _navStack) || !sourceStack.Contains(stack[i + 1]))
						return prepared;

					if (!sourceStack.Contains(stack[i]))
						Navigation.InsertPageBefore(stack[i], stack[i + 1]);
				}

				for (int i = snapshot.Length - 2; i > 0; i--)
				{
					if (!ReferenceEquals(sourceStack, _navStack) || !ReferenceEquals(sourceStack[sourceStack.Count - 1], stack[stack.Count - 1]))
						return prepared;

					if (!stack.Contains(snapshot[i]))
						OnRemovePage(snapshot[i]);
				}
			}

			IReadOnlyList<Page> expectedStack = ReferenceEquals(stack, sourceStack) ? snapshot : stack;
			for (int i = 0; i < routes.Count; i++)
			{
				if (!ReferenceEquals(sourceStack, _navStack) ||
					!sourceStack.SequenceEqual(expectedStack, PageReferenceComparer.Instance) ||
					Navigation.ModalStack.Count != 0)
					break;

				var page = expectedStack[i + 1];
				if (prepared != null && ReferenceEquals(prepared[i].Page, page))
					continue;

				ApplyRetainedQuery(page, i);
			}
			return prepared;

			void ApplyRetainedQuery(Page page, int index)
			{
				if (resolved?.Count > index && Routing.IsTemplateRoute(routes[index]))
					Routing.SetResolvedRoute(page, resolved[index]);
				ShellNavigationManager.ApplyQueryAttributes(page, queryData, index == routes.Count - 1, false);
				(prepared ??= new (Page, bool)[routes.Count])[index] = (page, false);
			}

			bool SourceStackChanged() =>
				!ReferenceEquals(sourceStack, _navStack) ||
				!sourceStack.SequenceEqual(snapshot, PageReferenceComparer.Instance);

			bool ContainsRetainedRoute(int firstRoute, int startIndex)
			{
				for (int i = startIndex; i < stack.Count; i++)
				{
					var route = Routing.GetRoute(stack[i]);
					for (int j = firstRoute; j < routes.Count; j++)
						if (route == routes[j])
							return true;
				}

				return false;
			}
		}

		internal async Task GoToAsync(ShellNavigationRequest request, ShellRouteParameters queryData, IServiceProvider services, bool? animate, bool isRelativePopping, bool reconcileMoreStack = false, (Page Page, bool Created)[] preparedPages = null)
		{
			List<string> globalRoutes = request.Request.GlobalRoutes;
			List<string> resolvedRoutes = request.Request.ResolvedGlobalRoutes;
			if (globalRoutes == null || globalRoutes.Count == 0)
			{
				if (_navStack.Count == 2)
					await OnPopAsync(animate ?? true);
				else
					await OnPopToRootAsync(animate ?? true);

				return;
			}

			await PrepareCurrentStackForBeingReplaced(request, queryData, services, animate, globalRoutes, resolvedRoutes, isRelativePopping, reconcileMoreStack, preparedPages);

			List<Page> modalPageStacks = new List<Page>();
			List<Page> nonModalPageStacks = new List<Page>();
			var currentNavStack = ShellNavigationManager.BuildFlattenedNavigationStack(_navStack, Navigation?.ModalStack);

			// populate global routes and build modal stacks

			// If the currentNavStack is larger than _navStack then we have modal pages
			bool weveGoneTotalModal = currentNavStack.Count > _navStack.Count;
			int whereToStartNavigation = 0;

			if (request.StackRequest == ShellNavigationRequest.WhatToDoWithTheStack.ReplaceIt)
				whereToStartNavigation = currentNavStack.Count - 1;

			// A relative pop ("..") must never create pages. Its routes were captured from
			// the stack as it was when the pop was requested; if a concurrent navigation
			// already popped some of them, re-creating them here would undo that pop.
			for (int i = whereToStartNavigation; !isRelativePopping && i < globalRoutes.Count; i++)
			{
				bool isLast = i == globalRoutes.Count - 1;
				var content = preparedPages != null && preparedPages[i].Created
					? preparedPages[i].Page
					: GetOrCreateFromRoute(globalRoutes[i], resolvedRoutes?.Count > i ? resolvedRoutes[i] : null, queryData, services, isLast, false);
				if (content == null)
				{
					break;
				}

				weveGoneTotalModal = weveGoneTotalModal || IsModal(content);

				if (weveGoneTotalModal)
				{
					modalPageStacks.Add(content);
				}
				else
				{
					nonModalPageStacks.Add(content);
				}
			}

			// Check if we have an active Navigation Page
			NavigationPage activeModalNavigationPage = null;
			for (int i = Navigation.ModalStack.Count - 1; i >= 0; i--)
			{
				if (Navigation.ModalStack[i] is NavigationPage np)
				{
					activeModalNavigationPage = np;
					break;
				}
			}

			for (int i = 0; i < modalPageStacks.Count; i++)
			{
				bool isLast = i == modalPageStacks.Count - 1;
				var modalPage = modalPageStacks[i];
				bool isAnimated = animate ?? IsNavigationAnimated(modalPage);
				IsPushingModalStack = !isLast;

				if (modalPage is NavigationPage np)
				{
					await PushModalAsync(modalPage, isAnimated);
					activeModalNavigationPage = np;
				}
				else
				{
					if (activeModalNavigationPage != null)
						await activeModalNavigationPage.Navigation.PushAsync(modalPage, animate ?? IsNavigationAnimated(modalPage));
					else
						await PushModalAsync(modalPage, isAnimated);
				}
			}

			await PushStackOfPages(nonModalPageStacks, animate);
		}

		Task PopModalAsync(bool isAnimated)
		{
			if (Navigation is NavigationImpl shellSectionProxy)
				return shellSectionProxy.PopModalInnerAsync(isAnimated);

			return Navigation.PopModalAsync(isAnimated);
		}

		Task PushModalAsync(Page page, bool isAnimated)
		{
			if (Navigation is NavigationImpl shellSectionProxy)
				return shellSectionProxy.PushModalInnerAsync(page, isAnimated);

			return Navigation.PushModalAsync(page, isAnimated);
		}

		async Task PushStackOfPages(List<Page> pages, bool? animate)
		{
			for (int i = pages.Count - 1; i >= 0; i--)
			{
				bool isLast = i == pages.Count - 1;

				if (isLast)
				{
					bool isAnimated = animate ?? IsNavigationAnimated(pages[i]);
					await OnPushAsync(pages[i], isAnimated);
				}
				else
					Navigation.InsertPageBefore(pages[i], pages[i + 1]);
			}
		}

		internal static bool IsModal(BindableObject bo)
		{
			return (Shell.GetPresentationMode(bo) & PresentationMode.Modal) == PresentationMode.Modal;
		}

		bool IsNavigationAnimated(BindableObject bo)
		{
			return (Shell.GetPresentationMode(bo) & PresentationMode.NotAnimated) != PresentationMode.NotAnimated;
		}

		internal void SendStructureChanged()
		{
			if (Parent?.Parent is Shell shell)
			{
				if (IsVisibleSection)
					shell.SendStructureChanged();

				shell.SendFlyoutItemsChanged();
			}
		}

		protected virtual IReadOnlyList<Page> GetNavigationStack() => _navStack;

		internal void UpdateDisplayedPage()
		{
			var stack = Stack;
			var previousPage = DisplayedPage;
			if (stack.Count > 1)
			{
				DisplayedPage = stack[stack.Count - 1];
			}
			else
			{
				IShellContentController currentItem = CurrentItem;
				DisplayedPage = currentItem?.Page;
			}

			if (previousPage != DisplayedPage)
			{
				previousPage?.SendDisappearing();
				// With no page to appear, the normal toolbar refresh will not run.
				if (DisplayedPage == null && IsVisibleSection && Parent?.Parent is Shell shell &&
					shell.Toolbar is ShellToolbar toolbar)
				{
					toolbar.ApplyChanges();
				}

				if (!Navigation.ModalStack.Any())
				{
					PresentedPageAppearing();
					SendAppearanceChanged();
				}
			}
		}

		protected override void OnParentSet()
		{
			base.OnParentSet();

			if (this.IsVisibleSection)
				SendAppearanceChanged();
		}

		protected override void OnChildAdded(Element child)
		{
			base.OnChildAdded(child);
			OnVisibleChildAdded(child);
		}

		protected override void OnChildRemoved(Element child, int oldLogicalIndex)
		{
			if (child is IShellContentController sc && (sc.Page?.IsPlatformEnabled == true))
			{
				OnChildRemovedWhenPlatformDisabled(sc, child, oldLogicalIndex);
			}
			else
			{
				base.OnChildRemoved(child, oldLogicalIndex);
			}

			OnVisibleChildRemoved(child);
		}

		void OnChildRemovedWhenPlatformDisabled(IShellContentController sc, Element child, int oldLogicalIndex)
		{
			sc.Page.PlatformEnabledChanged += WaitForRendererToGetRemoved;

			void WaitForRendererToGetRemoved(object s, EventArgs p)
			{
				sc.Page.PlatformEnabledChanged -= WaitForRendererToGetRemoved;
				base.OnChildRemoved(child, oldLogicalIndex);
			}
		}

		void OnVisibleChildAdded(Element child)
		{
			if (CurrentItem == null && ((IShellSectionController)this).GetItems().Contains(child))
				SetValueFromRenderer(CurrentItemProperty, child);

			if (CurrentItem != null)
				UpdateDisplayedPage();
		}

		void OnVisibleChildRemoved(Element child)
		{
			if (CurrentItem == child)
			{
				var contentItems = ShellSectionController.GetItems();
				if (contentItems.Count == 0)
				{
					ClearValue(CurrentItemProperty, specificity: SetterSpecificity.FromHandler);
				}
				else
				{
					SetValueFromRenderer(CurrentItemProperty, contentItems[0]);
				}
			}

			UpdateDisplayedPage();
		}

		void InvokeNavigationRequest(NavigationRequestedEventArgs args)
		{
			_navigationRequested?.Invoke(this, args);
		}

		protected virtual void OnInsertPageBefore(Page page, Page before)
		{
			var index = _navStack.IndexOf(before);
			if (index == -1)
				throw new ArgumentException("Page not found in nav stack");

			var stack = _navStack.ToList();
			stack.Insert(index, page);

			var allow = ((IShellController)Shell).ProposeNavigation(
				ShellNavigationSource.Insert,
				Parent as ShellItem,
				this,
				CurrentItem,
				stack,
				true
			);

			if (!allow)
				return;

			_navStack.Insert(index, page);
			AddPage(page);

			var args = new NavigationRequestedEventArgs(page, before, false)
			{
				RequestType = NavigationRequestType.Insert
			};

			InvokeNavigationRequest(args);
		}

		protected async virtual Task<Page> OnPopAsync(bool animated)
		{
			if (_navStack.Count <= 1)
				throw new InvalidOperationException("Can't pop last page off stack");

			List<Page> stack = _navStack.ToList();
			stack.Remove(stack.Last());
			var allow = ((IShellController)Shell).ProposeNavigation(
				ShellNavigationSource.Pop,
				Parent as ShellItem,
				this,
				CurrentItem,
				stack,
				true
			);

			if (!allow)
				return null;

			var page = _navStack[_navStack.Count - 1];
			var args = new NavigationRequestedEventArgs(page, animated)
			{
				RequestType = NavigationRequestType.Pop
			};

			PresentedPageDisappearing();
			_navStack.Remove(page);
			PresentedPageAppearing();

			InvokeNavigationRequest(args);
			if (args.Task != null)
				await args.Task;

			if (_handlerBasedNavigationCompletionSource?.Task != null)
				await _handlerBasedNavigationCompletionSource.Task;

			RemovePage(page);

			return page;
		}

		protected virtual async Task OnPopToRootAsync(bool animated)
		{
			if (_navStack.Count <= 1)
				return;

			var allow = ((IShellController)Shell).ProposeNavigation(
				ShellNavigationSource.PopToRoot,
				Parent as ShellItem,
				this,
				CurrentItem,
				null,
				true
			);

			if (!allow)
				return;

			var page = _navStack[_navStack.Count - 1];
			var args = new NavigationRequestedEventArgs(page, animated)
			{
				RequestType = NavigationRequestType.PopToRoot
			};

			PresentedPageDisappearing();
			var oldStack = _navStack;
			_navStack = new List<Page> { null };

			// NOTE:
			// We intentionally raise PresentedPageAppearing (and thus SendPageAppearing/OnAppearing)
			// before issuing the platform navigation request and awaiting its completion. This matches
			// the behavior used for single-level Pop navigation and keeps Shell lifecycle events
			// consistent across navigation patterns. At this point the root page may not yet be
			// visually presented by the native stack (the pop-to-root animation can still be in
			// progress), but Shell-level state (e.g., tab bar visibility) must already be updated
			// so the platform reads the correct value when it commits the native navigation.
			PresentedPageAppearing();
			InvokeNavigationRequest(args);

			if (args.Task != null)
				await args.Task;

			if (_handlerBasedNavigationCompletionSource?.Task != null)
				await _handlerBasedNavigationCompletionSource.Task;

			for (int i = 1; i < oldStack.Count; i++)
			{
				// RemovePage is called for all pages. SendDisappearing is only called for
				// intermediate pages; the top page's disappearing event was already fired
				// by PresentedPageDisappearing() above to avoid duplicate lifecycle events.
				if (i < oldStack.Count - 1)
					oldStack[i].SendDisappearing();
				RemovePage(oldStack[i]);
			}

		}

		protected virtual Task OnPushAsync(Page page, bool animated)
		{
			List<Page> stack = _navStack.ToList();
			stack.Add(page);
			var allow = ((IShellController)Shell).ProposeNavigation(
				ShellNavigationSource.Push,
				ShellItem,
				this,
				CurrentItem,
				stack,
				true
			);

			if (!allow)
				return Task.FromResult(true);

			var args = new NavigationRequestedEventArgs(page, animated)
			{
				RequestType = NavigationRequestType.Push
			};

			PresentedPageDisappearing();
			_navStack.Add(page);
			PresentedPageAppearing();
			AddPage(page);
			InvokeNavigationRequest(args);

			return args.Task ??
				_handlerBasedNavigationCompletionSource?.Task ??
				Task.CompletedTask;
		}

		internal async Task PopModalStackToPage(Page page, bool? animated)
		{
			try
			{
				IsPoppingModalStack = true;
				int modalStackCount = Navigation.ModalStack.Count;
				for (int i = 0; i < modalStackCount; i++)
				{
					var pageToPop = Navigation.ModalStack[Navigation.ModalStack.Count - 1];
					if (pageToPop == page)
						break;

					// indicate that we are done popping down the stack to the modal page requested
					// This is mainly used by life cycle events so they don't fire onappearing
					if (page == null && Navigation.ModalStack.Count == 1)
					{
						IsPoppingModalStack = false;
					}
					else if (Navigation.ModalStack.Count > 1 && Navigation.ModalStack[Navigation.ModalStack.Count - 2] == page)
					{
						IsPoppingModalStack = false;
					}

					bool isAnimated = animated ?? (Shell.GetPresentationMode(pageToPop) & PresentationMode.NotAnimated) != PresentationMode.NotAnimated;
					await PopModalAsync(isAnimated);
				}
			}
			finally
			{
				IsPoppingModalStack = false;
			}
		}

		protected virtual void OnRemovePage(Page page)
		{
			if (!_navStack.Contains(page))
				return;

			bool currentPage = (((IShellSectionController)this).PresentedPage) == page;
			var stack = _navStack.ToList();
			stack.Remove(page);
			var allow = (!currentPage) ? true :
				((IShellController)Shell).ProposeNavigation(
					ShellNavigationSource.Remove,
					ShellItem,
					this,
					CurrentItem,
					stack,
					true
				);

			if (!allow)
				return;

			if (currentPage)
				PresentedPageDisappearing();

			_navStack.Remove(page);

			if (currentPage)
				PresentedPageAppearing();

			RemovePage(page);
			var args = new NavigationRequestedEventArgs(page, false)
			{
				RequestType = NavigationRequestType.Remove
			};
			InvokeNavigationRequest(args);
		}

		internal bool IsVisibleSection => Parent?.Parent is Shell shell && shell.CurrentItem?.CurrentItem == this;

		void PresentedPageDisappearing()
		{
			if (this is IShellSectionController sectionController)
			{
				CurrentItem?.SendDisappearing();
				var presentedPage = sectionController.PresentedPage;
				if (presentedPage is not null)
				{
					// Don't send disappearing to a modal page if we're switching ShellItems
					// The modal belongs to the new ShellItem, not the old one being disappeared
					if (IsVisibleSection)
					{
						presentedPage.SendDisappearing();
					}
				}
			}
		}

		int _rootPageAppearanceDeferrals;
		List<(Page Page, ShellNavigationRequest Request)> _deferredStackPageAppearances;

		internal bool IsRootPageAppearanceDeferred => _rootPageAppearanceDeferrals > 0;

		internal bool IsStackPageAppearanceDeferred(Page page)
		{
			var pages = _deferredStackPageAppearances;
			if (pages != null)
			{
				for (int i = 0; i < pages.Count; i++)
					if (ReferenceEquals(pages[i].Page, page) && !CanAppearOnSelection(page, pages[i].Request))
						return true;
			}
			return false;
		}

		bool CanAppearOnSelection(Page page, ShellNavigationRequest request)
		{
			// A middle edit can finish the destination stack before selection, including
			// when a query callback selects the tab. Check the live stack at appearance.
			if (request == null || !IsVisibleSection ||
				!ReferenceEquals(page, _navStack[_navStack.Count - 1]) ||
				(request.Request.Content != null && !ReferenceEquals(CurrentItem, request.Request.Content)) ||
				Navigation.ModalStack.Count != 0)
				return false;

			var routes = request.Request.GlobalRoutes;
			return _navStack.Count == routes.Count + 1 &&
				ShellNavigationManager.StackStartsWithGlobalRoutes(_navStack, routes, routes.Count);
		}

		internal IDisposable DeferMoreTabPageAppearance(ShellNavigationRequest request = null)
		{
			var previousStackPage = _navStack.Count > 1 ? _navStack[_navStack.Count - 1] : null;
			if (previousStackPage != null)
				(_deferredStackPageAppearances ??= new()).Add((previousStackPage, request));

			_rootPageAppearanceDeferrals++;
			return new ActionDisposable(() =>
			{
				_rootPageAppearanceDeferrals--;
				if (previousStackPage != null)
				{
					var pages = _deferredStackPageAppearances;
					for (int i = 0; i < pages.Count; i++)
					{
						if (ReferenceEquals(pages[i].Page, previousStackPage) && ReferenceEquals(pages[i].Request, request))
						{
							pages.RemoveAt(i);
							break;
						}
					}
					if (_deferredStackPageAppearances.Count == 0)
						_deferredStackPageAppearances = null;
				}

				// Replay appearance when the route reuses the visible page or leaves it in place.
				if (IsVisibleSection && Navigation.ModalStack.Count == 0 &&
					(_navStack.Count == 1 ? !IsRootPageAppearanceDeferred :
						ReferenceEquals(_navStack[_navStack.Count - 1], previousStackPage) &&
						!IsStackPageAppearanceDeferred(previousStackPage)))
					PresentedPageAppearing();
			});
		}

		void PresentedPageAppearing()
		{
			if (IsVisibleSection && this is IShellSectionController sectionController)
			{
				if (_navStack.Count == 1)
					CurrentItem?.SendAppearing();

				var presentedPage = sectionController.PresentedPage;
				if (presentedPage != null)
				{
					if (presentedPage.Parent == null)
					{
						presentedPage.ParentSet += OnPresentedPageParentSet;

						void OnPresentedPageParentSet(object sender, EventArgs e)
						{
							PresentedPageAppearing();
							(sender as Page).ParentSet -= OnPresentedPageParentSet;
						}
					}
					else
					{

						this.FindParentOfType<Shell>().SendPageAppearing(presentedPage);
					}
				}
			}
		}

		static void OnCurrentItemChanged(BindableObject bindable, object oldValue, object newValue)
		{
			var shellSection = (ShellSection)bindable;

			var isFromHandler =
				shellSection.GetContext(CurrentItemProperty)?.Values.GetSpecificity() == SetterSpecificity.FromHandler;

			if (!isFromHandler &&
				newValue is ShellContent newContent &&
				shellSection.Parent?.Parent is Shell parentShell &&
				shellSection.IsVisibleSection)
			{
				parentShell.NavigationManager.ProposeNavigationOutsideGotoAsync(
					ShellNavigationSource.ShellContentChanged,
					parentShell.CurrentItem,
					shellSection,
					newContent,
					shellSection.Stack,
					canCancel: false,
					isAnimated: true);
			}

			if (oldValue is ShellContent oldShellItem)
				oldShellItem.SendDisappearing();

			if (newValue == null)
				return;

			((ShellContent)newValue).ApplyQueryAttributesFromSelection();
			shellSection.PresentedPageAppearing();

			if (shellSection.Parent?.Parent is IShellController shell && shellSection.IsVisibleSection)
				shell.UpdateCurrentState(ShellNavigationSource.ShellContentChanged);

			shellSection.SendStructureChanged();

			if (shellSection.IsVisibleSection)
				((IShellController)shellSection?.Parent?.Parent)?.AppearanceChanged(shellSection, false);

			shellSection.UpdateDisplayedPage();
		}

		void AddPage(Page page)
		{
			AddLogicalChild(page);
		}

		void RemovePage(Page page)
		{
			RemoveLogicalChild(page);
			page?.DisconnectHandlers();
		}

		void SendAppearanceChanged() => ((IShellController)Parent?.Parent)?.AppearanceChanged(this, false);

		protected override void OnBindingContextChanged()
		{
			base.OnBindingContextChanged();

			foreach (ShellContent shellContent in Items)
			{
				SetInheritedBindingContext(shellContent, BindingContext);
			}
		}

		internal override void SendDisappearing()
		{
			base.SendDisappearing();
			PresentedPageDisappearing();
		}

		internal override void SendAppearing()
		{
			base.SendAppearing();
			PresentedPageAppearing();
		}

		class NavigationImpl : NavigationProxy
		{
			readonly ShellSection _owner;

			public NavigationImpl(ShellSection owner) => _owner = owner;

			protected override IReadOnlyList<Page> GetNavigationStack() => _owner.GetNavigationStack();

			protected override async Task<Page> OnPopAsync(bool animated)
			{
				if (!_owner.IsVisibleSection)
				{
					return (await _owner.OnPopAsync(animated));
				}

				var navigationParameters = new ShellNavigationParameters()
				{
					Animated = animated,
					TargetState = new ShellNavigationState("..")
				};

				var returnedPage = (_owner as IShellSectionController).PresentedPage;
				await _owner.Shell.NavigationManager.GoToAsync(navigationParameters);

				// This means the page wasn't popped and navigation was cancelled
				if ((_owner as IShellSectionController).PresentedPage == returnedPage)
					return null;

				return returnedPage;
			}

			protected override Task OnPopToRootAsync(bool animated)
			{
				if (!_owner.IsVisibleSection)
				{
					return _owner.OnPopToRootAsync(animated);
				}

				var shell = _owner.Shell;
				var targetState =
					ShellNavigationManager.GetNavigationState(
						shell.CurrentItem,
						_owner,
						_owner.CurrentItem,
						null,
						null);

				var navigationParameters = new ShellNavigationParameters()
				{
					Animated = animated,
					TargetState = targetState,
					PopAllPagesNotSpecifiedOnTargetState = true
				};

				return _owner.Shell.NavigationManager.GoToAsync(navigationParameters);
			}

			protected override Task OnPushAsync(Page page, bool animated)
			{
				if (!_owner.IsVisibleSection)
					return _owner.OnPushAsync(page, animated);

				var navigationParameters = new ShellNavigationParameters()
				{
					Animated = animated,
					PagePushing = page
				};

				return _owner.Shell.NavigationManager.GoToAsync(navigationParameters);
			}

			// This is used when we just want to process the modal operation and we don't need
			// it to process through the internal shell navigation bits
			internal Task PushModalInnerAsync(Page modal, bool animated)
			{
				return Inner?.PushModalAsync(modal, animated);
			}

			// This is used when we just want to process the modal operation and we don't need
			// it to process through the internal shell navigation bits
			internal Task<Page> PopModalInnerAsync(bool animated)
			{
				return Inner?.PopModalAsync(animated);
			}

			protected override async Task OnPushModal(Page modal, bool animated)
			{
				if (_owner.Shell is null ||
					_owner.Shell.NavigationManager.AccumulateNavigatedEvents)
				{
					await base.OnPushModal(modal, animated);
					return;
				}

				if (animated)
					Shell.SetPresentationMode(modal, PresentationMode.ModalAnimated);
				else
					Shell.SetPresentationMode(modal, PresentationMode.ModalNotAnimated);

				var navigationParameters = new ShellNavigationParameters()
				{
					Animated = animated,
					PagePushing = modal
				};

				await _owner.Shell.NavigationManager.GoToAsync(navigationParameters);
			}

			protected async override Task<Page> OnPopModal(bool animated)
			{
				if (_owner.Shell.NavigationManager.AccumulateNavigatedEvents)
					return await base.OnPopModal(animated);

				var page = ModalStack[ModalStack.Count - 1];
				await _owner.Shell.GoToAsync("..", animated);
				return page;
			}

			protected override void OnRemovePage(Page page)
			{
				if (!_owner.IsVisibleSection || _owner.Shell.NavigationManager.AccumulateNavigatedEvents)
				{
					_owner.OnRemovePage(page);
					return;
				}

				var stack = _owner.Stack.ToList();
				stack.Remove(page);
				var navigationState = GetUpdatedStatus(stack);

				ShellNavigatingEventArgs shellNavigatingEventArgs =
					new ShellNavigatingEventArgs(
						_owner.Shell.CurrentState,
						navigationState.Location,
						ShellNavigationSource.Remove,
						false
					);

				_owner.Shell.NavigationManager.HandleNavigating(shellNavigatingEventArgs);
				_owner.OnRemovePage(page);
				(_owner.Shell as IShellController).UpdateCurrentState(ShellNavigationSource.Remove);
			}

			protected override void OnInsertPageBefore(Page page, Page before)
			{
				if (!_owner.IsVisibleSection || _owner.Shell.NavigationManager.AccumulateNavigatedEvents)
				{
					_owner.OnInsertPageBefore(page, before);
					return;
				}

				var stack = _owner.Stack.ToList();
				var index = stack.IndexOf(before);
				if (index == -1)
					throw new ArgumentException("Page not found in nav stack");

				stack.Insert(index, page);
				var navigationState = GetUpdatedStatus(stack);

				ShellNavigatingEventArgs shellNavigatingEventArgs =
					new ShellNavigatingEventArgs(
						_owner.Shell.CurrentState,
						navigationState.Location,
						ShellNavigationSource.Insert,
						false
					);

				_owner.Shell.NavigationManager.HandleNavigating(shellNavigatingEventArgs);
				_owner.OnInsertPageBefore(page, before);
				(_owner.Shell as IShellController).UpdateCurrentState(ShellNavigationSource.Insert);
			}

			ShellNavigationState GetUpdatedStatus(IReadOnlyList<Page> stack)
			{
				var shellItem = _owner.Shell.CurrentItem;
				var shellSection = shellItem?.CurrentItem;
				var shellContent = shellSection?.CurrentItem;
				var modalStack = shellSection?.Navigation?.ModalStack;
				return ShellNavigationManager.GetNavigationState(shellItem, shellSection, shellContent, stack, modalStack);
			}
		}

#nullable enable
		// This code only runs for shell bits that are running through a proper
		// ShellHandler
		TaskCompletionSource<object>? _handlerBasedNavigationCompletionSource;
		internal Task? PendingNavigationTask => _handlerBasedNavigationCompletionSource?.Task;

		void IStackNavigation.RequestNavigation(NavigationRequest eventArgs)
		{
			if (_handlerBasedNavigationCompletionSource != null)
				throw new InvalidOperationException("Pending Navigations still processing");

			_handlerBasedNavigationCompletionSource = new TaskCompletionSource<object>();
			Handler.Invoke(nameof(IStackNavigation.RequestNavigation), eventArgs);
		}

		void IStackNavigation.NavigationFinished(IReadOnlyList<IView> newStack)
		{
			_ = _handlerBasedNavigationCompletionSource ?? throw new InvalidOperationException("Mismatched Navigation finished");
			var source = _handlerBasedNavigationCompletionSource;
			_handlerBasedNavigationCompletionSource = null;
			source?.SetResult(true);
		}


		private sealed class ShellSectionTypeConverter : TypeConverter
		{
			public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType) => false;
			public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? cultureInfo, object? value, Type destinationType) => throw new NotSupportedException();

			public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType)
				=> sourceType == typeof(ShellContent) || sourceType == typeof(TemplatedPage);
			public override object? ConvertFrom(ITypeDescriptorContext? context, System.Globalization.CultureInfo? culture, object value)
				=> value switch
				{
					ShellContent shellContent => (ShellSection)shellContent,
					TemplatedPage page => (ShellSection)page,
					_ => throw new NotSupportedException(),
				};
		}
#nullable disable
		/// <summary>
		/// Provides a debug view for the <see cref="ShellSection"/> class.
		/// </summary>
		/// <param name="section">The <see cref="ShellSection"/> instance to debug.</param>
		private sealed class ShellSectionDebugView(ShellSection section)
		{
			public ShellSection CurrentItem => section.CurrentItem;

			public IList<ShellContent> Items => section.Items;

			public IReadOnlyList<Page> Stack => section.Stack;
		}
	}
}
