#nullable disable
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
#if WINDOWS
using System.Runtime.CompilerServices;
#endif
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
#if IOS || MACCATALYST
	[ShellSectionHandler]
#elif ANDROID || WINDOWS || TIZEN
	[ElementHandler<Handlers.ShellSectionHandler>]
#endif
	public partial class ShellSection : ShellGroupItem, IShellSectionController, IPropertyPropagationController, IVisualTreeElement, IStackNavigation
	{
#if IOS || MACCATALYST
		/// <summary>
		/// Declares the Apple ShellSectionHandler only when the <c>UseiOSShellHandler</c> feature switch is enabled. Otherwise the
		/// compatibility Shell renderer manages sections itself, and the handler is trimmed.
		/// </summary>
		internal sealed class ShellSectionHandlerAttribute : ElementHandlerAttribute
		{
			[return: DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)]
			public override Type GetHandlerType() =>
				RuntimeFeature.IsiOSShellHandlerEnabled ? typeof(Handlers.ShellSectionHandler) : null;
		}
#endif

		#region PropertyKeys

		static readonly BindablePropertyKey ItemsPropertyKey =
			BindableProperty<ShellContentCollection>.CreateReadOnlyCompatible(nameof(Items), typeof(ShellSection), null,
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

		internal void SendCompletedNativePopTo(int destinationIndex)
		{
			var removed = _navStack.GetRange(destinationIndex + 1, _navStack.Count - destinationIndex - 1);
			_navStack.RemoveRange(destinationIndex + 1, removed.Count);
			foreach (var page in removed)
				page.SendDisappearing();

			UpdateDisplayedPage();
			foreach (var page in removed)
				RemovePage(page);

			(Parent?.Parent as IShellController)?.UpdateCurrentState(ShellNavigationSource.Pop);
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
		[BindableProperty<ShellContent>(DefaultBindingMode = BindingMode.TwoWay)]
		public static readonly BindableProperty CurrentItemProperty =
			BindableProperty<ShellContent>.CreateCompatible(nameof(CurrentItem), typeof(ShellSection), null, BindingMode.TwoWay,
				propertyChanged: OnCurrentItemChanged);

		/// <summary>Bindable property for <see cref="Items"/>.</summary>
		[BindableProperty<ShellContentCollection>(DefaultBindingMode = BindingMode.OneWayToSource)]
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
			// The public Items collection can outlive its section.
			var owner = new WeakReference<ShellSection>(this);
			((ShellElementCollection)Items).VisibleItemsChangedInternal += (_, args) =>
			{
				if (!owner.TryGetTarget(out var section))
					return;

				if (args.OldItems != null)
				{
					foreach (Element item in args.OldItems)
					{
						section.OnVisibleChildRemoved(item);
					}
				}

				if (args.NewItems != null)
				{
					foreach (Element item in args.NewItems)
					{
						section.OnVisibleChildAdded(item);
					}
				}

				section.SendStructureChanged();
			};

			Navigation = new NavigationImpl(this);
		}

		/// <summary>
		/// Gets or sets the currently selected <see cref="ShellContent"/>. This is a bindable property.
		/// </summary>
		public ShellContent CurrentItem
		{
			get { return GetValue((BindableProperty<ShellContent>)CurrentItemProperty); }
			set { SetValue((BindableProperty<ShellContent>)CurrentItemProperty, value); }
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

		async Task<bool> PrepareCurrentStackForBeingReplaced(ShellNavigationRequest request, ShellRouteParameters queryData, IServiceProvider services, bool? animate, List<string> globalRoutes, List<string> resolvedRoutes, bool isPopping, Func<bool> dismissalStillApplies, Func<bool> dismissalDestinationStillApplies)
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
				if (Navigation.ModalStack.Count == 0)
				{
					List<Page> pagesToInsert = new List<Page>();
					for (int i = 0; i < globalRoutes.Count; i++)
					{
						bool isLast = i == globalRoutes.Count - 1;
						int navIndex = i + 1;
						// Routes match so don't do anything
						if (navIndex < _navStack.Count && Routing.GetRoute(_navStack[navIndex]) == globalRoutes[i])
						{
							// Update ResolvedRoute in case the resolved value changed
							// (e.g. navigating from product/apple to product/banana)
							if (resolvedRoutes?.Count > i && Routing.IsTemplateRoute(globalRoutes[i]))
								Routing.SetResolvedRoute(_navStack[navIndex], resolvedRoutes[i]);
							continue;
						}

						var page = GetOrCreateFromRoute(globalRoutes[i], resolvedRoutes?.Count > i ? resolvedRoutes[i] : null, queryData, services, i == globalRoutes.Count - 1, false);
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
							ShellNavigationManager.ApplyQueryAttributes(navPage, queryData, isLast, isPopping);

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
						try
						{
							while (navStack.Count > popCount && Navigation.ModalStack.Count > 0)
							{
								if (dismissalStillApplies?.Invoke() == false)
									return false;

								bool isAnimated = animate ?? IsNavigationAnimated(navStack[navStack.Count - 1]);

								// Allow appearing events when the next page is the requested destination.
								if (navStack.Count >= 2 && navStack[navStack.Count - 2] == navPage)
									IsPoppingModalStack = false;

								if (Navigation.ModalStack.Contains(navStack[navStack.Count - 1]))
								{
									if (await PopModalAsync(isAnimated) is null || dismissalDestinationStillApplies?.Invoke() == false)
										return false;
								}
								else
								{
									await Navigation.ModalStack[Navigation.ModalStack.Count - 1].Navigation.PopAsync(isAnimated);
									if (dismissalStillApplies?.Invoke() == false)
										return false;
								}

								navStack = ShellNavigationManager.BuildFlattenedNavigationStack(_navStack, Navigation?.ModalStack);
							}
						}
						finally
						{
							IsPoppingModalStack = false;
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

						break;
					}
				}
			}

			return true;

			void RemoveExcessPathsWithinTheRoute()
			{
				// locate middle routes that were removed
				// //route/page1/page2 => //route/page2
				// Let's just remove page1 instead of pop, pop, add
				for (int i = 0; i < globalRoutes.Count; i++)
				{
					int foundMatchAt = -1;
					for (int j = 1; j < _navStack.Count; j++)
					{
						if (Routing.GetRoute(_navStack[j]) == globalRoutes[i])
						{
							foundMatchAt = j;
							break;
						}
					}

					// If we found a matching route then let's remove all the middle pages
					for (int j = foundMatchAt - 1; j >= (i + 1); j--)
					{
						OnRemovePage(_navStack[j]);
					}
				}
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

		internal async Task<bool> GoToAsync(ShellNavigationRequest request, ShellRouteParameters queryData, IServiceProvider services, bool? animate, bool isRelativePopping, Func<bool> dismissalStillApplies = null, Func<bool> dismissalDestinationStillApplies = null, bool isBottomSheetDismissal = false)
		{
			if (dismissalStillApplies?.Invoke() == false)
				return false;

			List<string> globalRoutes = request.Request.GlobalRoutes;
			List<string> resolvedRoutes = request.Request.ResolvedGlobalRoutes;
			if (globalRoutes == null || globalRoutes.Count == 0)
			{
				if (_navStack.Count == 2)
					await OnPopAsync(animate ?? true);
				else
					await OnPopToRootAsync(animate ?? true);

				return true;
			}

			bool isPopping = isRelativePopping || isBottomSheetDismissal;
			if (!await PrepareCurrentStackForBeingReplaced(request, queryData, services, animate, globalRoutes, resolvedRoutes, isPopping, dismissalStillApplies, dismissalDestinationStillApplies))
				return false;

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
				var content = GetOrCreateFromRoute(globalRoutes[i], resolvedRoutes?.Count > i ? resolvedRoutes[i] : null, queryData, services, isLast, false);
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

				// Pages pushed now must not go into a navigation stack hidden under a bottom sheet.
				if (BottomSheet.GetIsEnabled(Navigation.ModalStack[i]))
					break;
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
				else if (BottomSheet.GetIsEnabled(modalPage))
				{
					// A bottom sheet is always its own modal presentation.
					await PushModalAsync(modalPage, isAnimated);
					activeModalNavigationPage = null;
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
			return true;
		}

		Task<Page> PopModalAsync(bool isAnimated)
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

		bool IsModal(BindableObject bo)
		{
			return (Shell.GetPresentationMode(bo) & PresentationMode.Modal) == PresentationMode.Modal
				|| BottomSheet.GetIsEnabled(bo);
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
			if (child is IShellContentController { Page: { IsPlatformEnabled: true } page })
			{
				OnChildRemovedWhenPlatformDisabled(page, child, oldLogicalIndex);
			}
			else
			{
				base.OnChildRemoved(child, oldLogicalIndex);
			}

			OnVisibleChildRemoved(child);
		}

		void OnChildRemovedWhenPlatformDisabled(Page page, Element child, int oldLogicalIndex)
		{
			EventHandler completeRemoval = null;
			completeRemoval = CompleteRemoval;
#if WINDOWS
			// A detached handler must be able to finish removals without keeping pages alive.
			(_pendingContentRemovals ??= new()).Add(completeRemoval, this);
#endif
			page.PlatformEnabledChanged += completeRemoval;

			void CompleteRemoval(object s, EventArgs p)
			{
#if WINDOWS
				if (!_pendingContentRemovals.Remove(completeRemoval))
					return;
#endif
				page.PlatformEnabledChanged -= completeRemoval;
#if WINDOWS
				// A deferred removal can finish after an app has reused the ShellContent.
				if (child.Parent != this || LogicalChildrenInternal.Contains(child))
					return;
#endif
				base.OnChildRemoved(child, oldLogicalIndex);
			}
		}

#if WINDOWS
		ConditionalWeakTable<EventHandler, ShellSection> _pendingContentRemovals;

		internal void CompletePendingContentRemovals()
		{
			if (_pendingContentRemovals is null)
				return;

			foreach (var removal in _pendingContentRemovals)
				removal.Key(this, EventArgs.Empty);
		}
#endif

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
					// This also drops the value set by the handler
					ClearValue(CurrentItemProperty);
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
			// A GoToAsync transition is tied to its own request (it flows with it); staged here, where the request and
			// the page it moves are both known, it reaches a platform that applies the navigation later too.
			var kind = args.RequestType switch
			{
				NavigationRequestType.Push => Animations.NavigationTransitionKind.Push,
				NavigationRequestType.Pop or NavigationRequestType.PopToRoot => Animations.NavigationTransitionKind.Pop,
				_ => (Animations.NavigationTransitionKind?)null,
			};
			var staged = kind is { } navigationKind ? Animations.PageTransitionResolver.StageShellOverride(Shell, args.Page, navigationKind) : null;

			_navigationRequested?.Invoke(this, args);

			if (staged is not null)
			{
				Task navigation = args.Task;
				navigation ??= _handlerBasedNavigationCompletionSource?.Task;
				Animations.PageTransitionResolver.ClearPendingWhenDone(args.Page, staged, navigation);
			}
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

		int _managedPopDepth;
		Action _deferredTabBarDisplayModeUpdate;

		internal bool IsManagedPopPending => _managedPopDepth > 0;

		internal void DeferTabBarDisplayModeUpdate(Action update) => _deferredTabBarDisplayModeUpdate = update;

		void EndManagedPop()
		{
			if (--_managedPopDepth != 0)
				return;

			var update = _deferredTabBarDisplayModeUpdate;
			_deferredTabBarDisplayModeUpdate = null;
			// Let the native completion callback unwind before changing presentation.
			if (update is not null)
				Dispatcher.Dispatch(update);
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

			_managedPopDepth++;
			try
			{
				PresentedPageDisappearing();
				_navStack.Remove(page);
				PresentedPageAppearing();

				InvokeNavigationRequest(args);
				if (args.Task != null)
					await args.Task;

				if (_handlerBasedNavigationCompletionSource?.Task != null)
					await _handlerBasedNavigationCompletionSource.Task;

				RemovePage(page);
			}
			finally
			{
				EndManagedPop();
			}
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

			_managedPopDepth++;
			try
			{
				PresentedPageDisappearing();
				var oldStack = _navStack;
				_navStack = new List<Page> { null };

				// Raise lifecycle events before the platform request so the platform can
				// read the updated Shell state (such as tab bar visibility) when it navigates.
				PresentedPageAppearing();
				InvokeNavigationRequest(args);

				if (args.Task != null)
					await args.Task;

				if (_handlerBasedNavigationCompletionSource?.Task != null)
					await _handlerBasedNavigationCompletionSource.Task;

				for (int i = 1; i < oldStack.Count; i++)
				{
					// The top page's disappearing event already ran before the request.
					if (i < oldStack.Count - 1)
						oldStack[i].SendDisappearing();
					RemovePage(oldStack[i]);
				}
			}
			finally
			{
				EndManagedPop();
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

		internal async Task<bool> PopModalStackToPage(Page page, bool? animated, Func<bool> dismissalStillApplies = null)
		{
			try
			{
				IsPoppingModalStack = true;
				int modalStackCount = Navigation.ModalStack.Count;
				for (int i = 0; i < modalStackCount; i++)
				{
					if (dismissalStillApplies?.Invoke() == false)
						return false;

					if (Navigation.ModalStack.Count == 0)
						break;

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
					if (await PopModalAsync(isAnimated) is null)
						return false;
				}

				return true;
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

				if (IsVisibleSection)
				{
					sectionController.PresentedPage?.SendDisappearing();
				}
				else if (_navStack.Count > 1)
				{
					// PresentedPage can resolve to the new section's modal. Use this section's own stack instead.
					_navStack[_navStack.Count - 1].SendDisappearing();
				}
			}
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
