#nullable disable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.Controls.Diagnostics;
using Microsoft.Maui.Controls.Handlers.Compatibility;
using Microsoft.Maui.Controls.Internals;
using ObjCRuntime;
using UIKit;

namespace Microsoft.Maui.Controls.Platform.Compatibility
{
	public class ShellSectionRenderer : UINavigationController, IShellSectionRenderer, IAppearanceObserver, IDisconnectable
	{
#if !MACCATALYST
		public override UIViewController ChildViewControllerForStatusBarStyle()
			=> TopViewController;
#endif

		#region IShellContentRenderer

		public bool IsInMoreTab { get; set; }

		public ShellSection ShellSection
		{
			get { return _shellSection; }
			set
			{
				if (_shellSection == value)
					return;
				_shellSection = value;
				LoadPages();
				OnShellSectionSet();
				_shellSection.PropertyChanged += HandlePropertyChanged;
				((IShellSectionController)_shellSection).NavigationRequested += OnNavigationRequested;
			}
		}

		IShellSectionController ShellSectionController => ShellSection;

		UINavigationController MoreNavigationController => (ParentViewController as UITabBarController)?.MoreNavigationController;

		public UIViewController ViewController => this;

		#endregion IShellContentRenderer

		#region IAppearanceObserver

		ShellAppearance _shellAppearance;

		void IAppearanceObserver.OnAppearanceChanged(ShellAppearance appearance)
		{
			_shellAppearance = appearance;
			if (appearance == null)
			{
				_appearanceTracker.ResetAppearance(this);
				if (MoreNavigationController is not null)
				{
					_appearanceTracker.ResetAppearance(MoreNavigationController);
				}
			}
			else
			{
				_appearanceTracker.SetAppearance(this, appearance);
				if (MoreNavigationController is not null)
				{
					_appearanceTracker.SetAppearance(MoreNavigationController, appearance);
				}
			}
		}

		#endregion IAppearanceObserver

		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The shell context is retained for the section renderer lifetime and released in Dispose after shell event subscriptions are removed.")]
		IShellContext _context;

		readonly Dictionary<Element, IShellPageRendererTracker> _trackers =
			new Dictionary<Element, IShellPageRendererTracker>();

		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The navigation bar appearance tracker is owned by this renderer and disposed in Dispose.")]
		IShellNavBarAppearanceTracker _appearanceTracker;

		Dictionary<UIViewController, TaskCompletionSource<bool>> _completionTasks =
							new Dictionary<UIViewController, TaskCompletionSource<bool>>();

		Page _displayedPage;
		bool _disposed;
		bool _firstLayoutCompleted;
		TaskCompletionSource<bool> _popCompletionTask;
		Page _inactiveMorePopPage;
		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The root renderer is owned by this section renderer and disposed in Dispose.")]
		IShellSectionRootRenderer _renderer;
		ShellSection _shellSection;
		bool _ignorePopCall;
		bool _interactivePopGesturePending;

		// Prevents multiple concurrent GoToAsync("..") dispatches from SendPop().
		// On iOS 26+, delegate methods (ShouldPopItem, DidPopItem) can fire in any order
		// and combinations that may cause SendPop() to be called multiple times.
		// Once a back-navigation dispatch is in flight, all subsequent calls are blocked
		// until it completes (success or cancel).
		bool _sendPopPending;
		bool _isPushingViewController;
		readonly NativeElementRegistrationSet _nativeNavigationRegistrations = new NativeElementRegistrationSet();
		readonly NativeElementRegistrationSet _nativeTabRegistrations = new NativeElementRegistrationSet();
		int _tabRegistrationGeneration;

		// When setting base.ViewControllers iOS doesn't modify the property right away. 
		// if you set base.ViewControllers to a new array and then retrieve base.ViewControllers
		// iOS will return the previous array until the new array has been processed
		// This means if you try to remove one VC and then try to remove a second VC before the first one is processed
		// you'll end up re-adding back the first VC
		// ViewControllers = ViewControllers.Remove(vc1)
		// ViewControllers = ViewControllers.Remove(vc2)  
		// You've now added vc1 back because the second call to ViewControllers will still return a ViewControllers list with vc1 in it
		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The pending view controller snapshot is transient navigation state and is cleared after navigation operations and in Dispose.")]
		UIViewController[] _pendingViewControllers;
		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The More navigation snapshot is transient and cleared after navigation operations and in Dispose.")]
		UIViewController[] _pendingMoreViewControllers;
		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The More navigation controller reference is transient and cleared after navigation operations and in Dispose.")]
		UINavigationController _pendingMoreNavigationController;

		public ShellSectionRenderer(IShellContext context) : base(typeof(MauiNavigationBar), null)
		{
			Delegate = new NavDelegate(this);
			_context = context;
			_context.Shell.PropertyChanged += HandleShellPropertyChanged;
			_context.Shell.Navigated += OnNavigated;
			_context.Shell.Navigating += OnNavigating;
		}

		public ShellSectionRenderer(IShellContext context, Type navigationBarType, Type toolbarType)
			: base(navigationBarType, toolbarType)
		{
			Delegate = new NavDelegate(this);
			_context = context;
			_context.Shell.PropertyChanged += HandleShellPropertyChanged;
			_context.Shell.Navigated += OnNavigated;
			_context.Shell.Navigating += OnNavigating;
		}

		[Export("navigationBar:shouldPopItem:")]
		[Internals.Preserve(Conditional = true)]
		public bool ShouldPopItem(UINavigationBar _, UINavigationItem __)
			=> SendPop();

		[Export("navigationBar:didPopItem:")]
		[Internals.Preserve(Conditional = true)]
		bool DidPopItem(UINavigationBar _, UINavigationItem __)
		{
			if (_shellSection?.Stack is null || NavigationBar?.Items is null)
				return true;

			// UIKit finishes a running pop inside PushViewController. The stacks only differ because
			// the new page is already in the Shell stack, so this is not a user-initiated back.
			if (_isPushingViewController)
				return true;

			// If stacks are in sync, nothing to do
			if (_shellSection.Stack.Count == NavigationBar.Items.Length)
				return true;

			// Stacks out of sync: treat as user-initiated back (e.g., swipe-back).
			// On iOS 26+, this can also fire during ShouldPopItem and programmatic PopViewController;
			// SendPop() contains the _sendPopPending guard to prevent any double-dispatch in those cases.
			return SendPop();
		}

		internal bool SendPop(UIViewController topViewController = null)
		{
			// this means the pop is already done, nothing we can do
			if (ActiveViewControllers().Length < NavigationBar.Items.Length)
				return true;

			// On iOS 26+, delegate methods (ShouldPopItem, DidPopItem) can fire in any order
			// and fire multiple times for a single user back action. Guard against multiple
			// concurrent GoToAsync("..") dispatches to prevent navigating to the wrong page.
			if (OperatingSystem.IsIOSVersionAtLeast(26) || OperatingSystem.IsMacCatalystVersionAtLeast(26))
			{
				if (_sendPopPending)
				{
					return false;
				}
				_sendPopPending = true;
			}

			topViewController ??= TopViewController;
			if (!_interactivePopGesturePending && BackButtonPressedHandled(topViewController, isInteractivePopGesture: false))
			{
				_sendPopPending = false;
				return false;
			}

			// Do not remove, wonky behavior on some versions of iOS if you dont dispatch
			// Shane: ^ not sure if this is true anymore because of how
			// we now route this through "GoToAsync"
			CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(async () =>
			{
				// The renderer can be disposed before this runs or while the navigation is awaited
				if (_disposed)
					return;

				var navItemsCount = NavigationBar.Items.Length;

				try
				{
					await _context.Shell.GoToAsync("..", true);
				}
				finally
				{
					_sendPopPending = false;
				}

				if (_disposed)
					return;

				// This means the navigation was cancelled
				if (NavigationBar.Items.Length == navItemsCount)
				{
					for (int i = 0; i < NavigationBar.Subviews.Length; i++)
					{
						var child = NavigationBar.Subviews[i];
						if (child.Alpha != 1)
							UIView.Animate(.2f, () => child.Alpha = 1);
					}
				}
			});

			return false;
		}

		bool BackButtonPressedHandled(UIViewController topViewController, bool isInteractivePopGesture)
		{
			IShellPageRendererTracker tracker = null;
			foreach (var candidate in _trackers.Values)
			{
				if (candidate.ViewController == topViewController)
				{
					tracker = candidate;
					break;
				}
			}

			if (tracker is null)
			{
				return false;
			}

			var behavior = Shell.GetEffectiveBackButtonBehavior(tracker.Page);
			if (!behavior.GetPropertyIfSet(BackButtonBehavior.IsEnabledProperty, true))
			{
				return true;
			}

			var command = behavior.GetPropertyIfSet<ICommand>(BackButtonBehavior.CommandProperty, null);
			var commandParameter = behavior.GetPropertyIfSet<object>(BackButtonBehavior.CommandParameterProperty, null);
			if (command is not null)
			{
				if (command.CanExecute(commandParameter))
				{
					command.Execute(commandParameter);
				}

				return true;
			}

			return isInteractivePopGesture
				? _context.Shell.SendBackButtonPressedFromGesture()
				: _context.Shell?.SendBackButtonPressed() == true;
		}

		public override void ViewDidDisappear(bool animated)
		{
			_interactivePopGesturePending = false;

			// If this page is removed from the View Hierarchy we need to resolve any
			// pending navigation operations
			CompletePendingNavigationTasks();

			base.ViewDidDisappear(animated);
		}

		void CompletePendingNavigationTasks()
		{
			var sourcesToComplete = new List<TaskCompletionSource<bool>>();

			foreach (var item in _completionTasks.Values)
			{
				sourcesToComplete.Add(item);
			}

			_completionTasks.Clear();

			foreach (var source in sourcesToComplete)
				source.TrySetResult(false);

			_popCompletionTask?.TrySetResult(false);
			_popCompletionTask = null;

			_sendPopPending = false;
		}

		public override void ViewWillAppear(bool animated)
		{
			if (_disposed)
				return;

			UpdateFlowDirection();
			base.ViewWillAppear(animated);
		}

		internal void UpdateFlowDirection()
		{
			View.UpdateFlowDirection(_context.Shell);
			NavigationBar.UpdateFlowDirection(_context.Shell);

			if (TabBarController?.TabBar is not null)
			{
				TabBarController.TabBar.UpdateFlowDirection(_context.Shell);
			}
		}

		public override void ViewDidLayoutSubviews()
		{
			if (_disposed)
				return;

			base.ViewDidLayoutSubviews();

			_appearanceTracker.UpdateLayout(this);

			if (!_firstLayoutCompleted)
			{
				UpdateShadowImages();
				_firstLayoutCompleted = true;
			}
		}

		public override void DidMoveToParentViewController(UIViewController parent)
		{
			if (_shellAppearance is not null && MoreNavigationController is not null)
			{
				_appearanceTracker?.SetAppearance(MoreNavigationController, _shellAppearance);
			}
			base.DidMoveToParentViewController(parent);
		}

		public override void ViewWillTransitionToSize(CGSize toSize, IUIViewControllerTransitionCoordinator coordinator)
		{
			base.ViewWillTransitionToSize(toSize, coordinator);

			// On iOS 26+ the TitleView container uses autoresizing masks with an explicitly set frame,
			// so it does not automatically resize when the navigation bar changes width during rotation.
			// Re-apply the frame for the pushed pages' TitleViews alongside the transition.
			if (OperatingSystem.IsIOSVersionAtLeast(26) || OperatingSystem.IsMacCatalystVersionAtLeast(26))
			{
				coordinator.AnimateAlongsideTransition(_ =>
				{
					foreach (var tracker in _trackers.Values)
					{
						(tracker as ShellPageRendererTracker)?.UpdateTitleViewFrameForOrientation();
					}
				}, null);
			}
		}

		public override void TraitCollectionDidChange(UITraitCollection previousTraitCollection)
		{
			base.TraitCollectionDidChange(previousTraitCollection);
			if (previousTraitCollection?.VerticalSizeClass != TraitCollection.VerticalSizeClass ||
				previousTraitCollection?.HorizontalSizeClass != TraitCollection.HorizontalSizeClass)
			{
				if (OperatingSystem.IsIOSVersionAtLeast(26) || OperatingSystem.IsMacCatalystVersionAtLeast(26))
				{
					foreach (var tracker in _trackers.Values)
					{
						(tracker as ShellPageRendererTracker)?.UpdateTitleViewFrameForOrientation();
					}
				}
			}
		}

		public override void ViewDidLoad()
		{
			if (_disposed)
				return;

			base.ViewDidLoad();
			if (ShellSection is not null)
			{
				_nativeNavigationRegistrations.Register(
					ShellSection,
					NavigationBar,
					NativeElementRoles.Toolbar,
					NativeElementDiscriminators.RealizedView);
			}
			InteractivePopGestureRecognizer.Delegate = new GestureDelegate(this);
			UpdateFlowDirection();
		}


		public override void ViewDidAppear(bool animated)
		{
			base.ViewDidAppear(animated);
			if (_context is ShellRenderer shellRenderer)
			{
				shellRenderer.ViewController.SetNeedsUpdateOfHomeIndicatorAutoHidden();
				shellRenderer.ViewController.SetNeedsStatusBarAppearanceUpdate();
			}
		}

		void IDisconnectable.Disconnect()
		{
			_tabRegistrationGeneration++;
			_nativeNavigationRegistrations.Clear();
			_nativeTabRegistrations.Clear();
			(_renderer as IDisconnectable)?.Disconnect();

			if (_displayedPage != null)
				_displayedPage.PropertyChanged -= OnDisplayedPagePropertyChanged;

			if (_shellSection != null)
			{
				_shellSection.PropertyChanged -= HandlePropertyChanged;
				((IShellSectionController)ShellSection).NavigationRequested -= OnNavigationRequested;
				((IShellSectionController)ShellSection).RemoveDisplayedPageObserver(this);
			}


			if (_context?.Shell is { } shell)
			{
				shell.PropertyChanged -= HandleShellPropertyChanged;
				shell.Navigated -= OnNavigated;
				shell.Navigating -= OnNavigating;
				((IShellController)shell).RemoveAppearanceObserver(this);
			}

		}

		protected override void Dispose(bool disposing)
		{
			if (_disposed)
				return;

			_interactivePopGesturePending = false;
			_disposed = true;
			CompletePendingNavigationTasks();

			if (disposing)
			{
				this.RemoveFromParentViewController();
				_renderer.Dispose();
				_appearanceTracker.Dispose();
				(this as IDisconnectable).Disconnect();

				var pages = _trackers.Keys.OfType<Page>();
				if (_shellSection is not null)
					pages = _shellSection.Stack.OfType<Page>().Concat(pages);

				foreach (var page in pages.Distinct<Page>(ReferenceEqualityComparer.Instance).ToArray())
				{
					DisposePage(page, true);
				}
			}

			_displayedPage = null;
			_shellSection = null;
			_appearanceTracker = null;
			_renderer = null;
			_pendingViewControllers = null;
			_pendingMoreViewControllers = null;
			_pendingMoreNavigationController = null;
			_context = null;

			base.Dispose(disposing);
		}

		/// <summary>
		/// Override this method to provide a custom image for the secondary toolbar menu button.
		/// The default implementation uses the "ellipsis.circle" system image.
		/// This image is used for the menu button that appears when there are secondary toolbar items
		/// </summary>
		/// <returns>The image to use for the secondary toolbar menu button.</returns>
		public virtual UIImage GetSecondaryToolbarMenuButtonImage()
		{
			// Use the ellipsis.circle system image for the menu button by default
			// as per the iOS design guidelines: https://developer.apple.com/design/human-interface-guidelines/pull-down-buttons
			return UIImage.GetSystemImage("ellipsis.circle");
		}

		[UnconditionalSuppressMessage("Memory", "MEM0003", Justification = "The Shell.PropertyChanged subscription is removed in Disconnect before the shell context is released.")]
		protected virtual void HandleShellPropertyChanged(object sender, PropertyChangedEventArgs e)
		{
			if (e.Is(VisualElement.FlowDirectionProperty))
				UpdateFlowDirection();
		}

		[UnconditionalSuppressMessage("Memory", "MEM0003", Justification = "The ShellSection.PropertyChanged subscription is removed in Disconnect before the shell section is released.")]
		protected virtual void HandlePropertyChanged(object sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName == BaseShellItem.TitleProperty.PropertyName)
				UpdateTabBarItem();
			else if (e.PropertyName == BaseShellItem.IconProperty.PropertyName)
				UpdateTabBarItem();
			else if (e.PropertyName == ShellSection.CurrentItemProperty.PropertyName)
				UpdateTabBarItemAutomationId();
		}

		protected virtual IShellSectionRootRenderer CreateShellSectionRootRenderer(ShellSection shellSection, IShellContext shellContext)
		{
			return new ShellSectionRootRenderer(shellSection, shellContext);
		}

		protected virtual void LoadPages()
		{
			_renderer = CreateShellSectionRootRenderer(ShellSection, _context);

			PushViewController(_renderer.ViewController, false);

			var stack = ShellSection.Stack;
			for (int i = 1; i < stack.Count; i++)
			{
				PushPage(stack[i], false);
			}
		}

		protected virtual void OnDisplayedPageChanged(Page page)
		{
			if (_displayedPage == page)
				return;

			if (_displayedPage != null)
			{
				_displayedPage.PropertyChanged -= OnDisplayedPagePropertyChanged;
			}

			_displayedPage = page;

			if (_displayedPage != null)
			{
				_displayedPage.PropertyChanged += OnDisplayedPagePropertyChanged;
				UpdateNavigationBarHasShadow();
			}
		}

		protected virtual void OnInsertRequested(NavigationRequestedEventArgs e)
		{
			var page = e.Page;
			var before = e.BeforePage;

			var beforeRenderer = (IPlatformViewHandler)before.Handler;

			var renderer = (IPlatformViewHandler)page.ToHandler(_shellSection.FindMauiContext());

			var tracker = _context.CreatePageRendererTracker();
			tracker.ViewController = renderer.ViewController;
			tracker.Page = page;

			_trackers[page] = tracker;

			InsertViewController(beforeRenderer.ViewController, renderer.ViewController);
		}

		[UnconditionalSuppressMessage("Memory", "MEM0003", Justification = "The ShellSectionController.NavigationRequested subscription is removed in Disconnect before the shell section is released.")]
		protected virtual void OnNavigationRequested(object sender, NavigationRequestedEventArgs e)
		{
			// An earlier subscriber can dispose the renderer before this captured invocation.
			if (_disposed)
				return;

			switch (e.RequestType)
			{
				case NavigationRequestType.Push:
					OnPushRequested(e);
					break;

				case NavigationRequestType.Pop:
					OnPopRequested(e);
					break;

				case NavigationRequestType.PopToRoot:
					OnPopToRootRequested(e);
					break;

				case NavigationRequestType.Insert:
					OnInsertRequested(e);
					break;

				case NavigationRequestType.Remove:
					OnRemoveRequested(e);
					break;
			}
		}

		protected virtual async void OnPopRequested(NavigationRequestedEventArgs e)
		{
			var page = e.Page;
			var animated = e.Animated;

			var completion = _popCompletionTask = new TaskCompletionSource<bool>();
			e.Task = completion.Task;

			bool isInactiveMorePop = IsInMoreTab && !_shellSection.IsVisibleSection;
			var previousInactiveMorePopPage = _inactiveMorePopPage;
			_inactiveMorePopPage = isInactiveMorePop ? page : null;
			try
			{
				PopViewController(animated);
			}
			finally
			{
				_inactiveMorePopPage = previousInactiveMorePopPage;
			}

			if (isInactiveMorePop)
				completion.TrySetResult(true);

			await completion.Task;

			if (_disposed)
			{
				return;
			}

			DisposePage(page);
		}

		public override UIViewController[] PopToRootViewController(bool animated)
		{
			if (_ignorePopCall && MoreNavigationControllerForPopToRoot() is { } moreNavigationController)
			{
				var rootViewController = _renderer.ViewController;
				var viewControllers = PendingMoreViewControllers(moreNavigationController);
				var rootIndex = Array.IndexOf(viewControllers, rootViewController);
				var popped = moreNavigationController.PopToViewController(rootViewController, animated);
				SetPendingMoreViewControllers(moreNavigationController, viewControllers.Take(rootIndex + 1).ToArray());
				return popped;
			}

			if (!_ignorePopCall && ActiveViewControllers().Length > 1)
			{
				ProcessPopToRoot();
			}

			_pendingViewControllers = null;
			return base.PopToRootViewController(animated);
		}

		UINavigationController MoreNavigationControllerForPopToRoot()
		{
			if (IsInMoreTab && ParentViewController is UITabBarController tabBarController &&
				PendingMoreViewControllers(tabBarController.MoreNavigationController).Contains(_renderer.ViewController))
			{
				return tabBarController.MoreNavigationController;
			}

			return null;
		}

		async void ProcessPopToRoot()
		{
			var task = new TaskCompletionSource<bool>();
			var pages = _shellSection.Stack.ToList();
			_completionTasks[_renderer.ViewController] = task;
			((IShellSectionController)ShellSection).SendPoppingToRoot(task.Task);
			await task.Task;

			if (_disposed)
			{
				return;
			}

			for (int i = pages.Count - 1; i >= 1; i--)
			{
				var page = pages[i];
				DisposePage(page);
			}
		}

		protected virtual async void OnPopToRootRequested(NavigationRequestedEventArgs e)
		{
			var animated = e.Animated;
			var task = new TaskCompletionSource<bool>();
			var pages = _shellSection.Stack.ToList();
			var rootViewController = _renderer.ViewController;

			try
			{
				_ignorePopCall = true;
				_completionTasks[rootViewController] = task;
				e.Task = task.Task;
				if (IsInMoreTab)
				{
					var navigationController = MoreNavigationControllerForPopToRoot() ?? this;
					var poppedViewControllers = PopToRootViewController(animated);
					var transitionTask = WaitForNavigationTransitionAsync(navigationController, animated, poppedViewControllers is { Length: > 0 });
					if (await Task.WhenAny(transitionTask, task.Task) == transitionTask)
					{
						await transitionTask;
						if (_completionTasks.TryGetValue(rootViewController, out var pendingTask) &&
							ReferenceEquals(pendingTask, task))
						{
							_completionTasks.Remove(rootViewController);
						}

						task.TrySetResult(true);
					}
				}
				else
				{
					PopToRootViewController(animated);
				}
			}
			finally
			{
				_ignorePopCall = false;
			}

			await e.Task;

			if (_disposed)
			{
				return;
			}

			for (int i = pages.Count - 1; i >= 1; i--)
			{
				var page = pages[i];
				DisposePage(page);
			}
		}

		internal virtual Task<bool> WaitForNavigationTransitionAsync(UINavigationController navigationController, bool animated, bool hasPoppedViewControllers)
		{
			if (!animated || !hasPoppedViewControllers || navigationController.GetTransitionCoordinator() is not { } transitionCoordinator)
			{
				return Task.FromResult(true);
			}

			var completionSource = new TaskCompletionSource<bool>();
			if (!transitionCoordinator.AnimateAlongsideTransition(_ => { }, _ => completionSource.TrySetResult(true)))
			{
				completionSource.TrySetResult(true);
			}

			return completionSource.Task;
		}

		protected virtual void OnPushRequested(NavigationRequestedEventArgs e)
		{
			var page = e.Page;
			var animated = e.Animated;

			var taskSource = new TaskCompletionSource<bool>();
			PushPage(page, animated, taskSource);

			e.Task = taskSource.Task;
		}

		protected virtual void OnRemoveRequested(NavigationRequestedEventArgs e)
		{
			var page = e.Page;

			var renderer = (IPlatformViewHandler)page.Handler;
			var viewController = renderer?.ViewController;

			if (viewController == null && _trackers.ContainsKey(page))
				viewController = _trackers[page].ViewController;

			if (viewController != null)
			{
				if (viewController == ActiveNavigationController().TopViewController)
				{
					e.Animated = false;
					OnPopRequested(e);
					return;
				}

				RemoveViewController(viewController);
				DisposePage(page);
			}
		}

		protected virtual void OnShellSectionSet()
		{
			_appearanceTracker = _context.CreateNavBarAppearanceTracker();
			if (_appearanceTracker is ShellNavBarAppearanceTracker tracker)
			{
				tracker.CaptureDefaultAppearance(this);
			}

			UpdateTabBarItem();
			((IShellController)_context.Shell).AddAppearanceObserver(this, ShellSection);
			((IShellSectionController)ShellSection).AddDisplayedPageObserver(this, OnDisplayedPageChanged);
		}

		protected virtual void UpdateTabBarItem()
		{
			Title = ShellSection.Title;
			var registrationGeneration = ++_tabRegistrationGeneration;
			var shellSection = ShellSection;

			ShellSection.Icon.LoadImage(ShellSection.FindMauiContext(), icon =>
			{
				if (_disposed ||
					registrationGeneration != _tabRegistrationGeneration ||
					!ReferenceEquals(ShellSection, shellSection))
				{
					icon?.Dispose();
					return;
				}

				_nativeTabRegistrations.Clear();

				var image = TabbedViewExtensions.AutoResizeTabBarImage(TraitCollection, icon?.Value);
				TabBarItem = new UITabBarItem(ShellSection.Title, image, null);
				TabBarItem.AccessibilityIdentifier = ShellSection.AutomationId ?? ShellSection.CurrentItem?.AutomationId ?? ShellSection.Title;
				_nativeTabRegistrations.Register(
					shellSection,
					TabBarItem,
					NativeElementRoles.ShellTab,
					NativeElementDiscriminators.TabBarItem);
				ShellItemRenderer.UpdateTabBarItemBadge(TabBarItem, ShellSection);
				UpdateTabBarItemAutomationId();
			});
		}

		void UpdateTabBarItemAutomationId()
		{
			TabBarItem.AccessibilityIdentifier = ShellSection.AutomationId
				?? ShellSection.CurrentItem?.AutomationId
				?? ShellSection.Title;
		}

		void DisposePage(Page page, bool calledFromDispose = false)
		{
			if (_trackers.TryGetValue(page, out var tracker))
			{
				if (!calledFromDispose && tracker.ViewController != null && NavigationViewControllers().Contains(tracker.ViewController))
				{
					System.Diagnostics.Debug.Write($"Disposing {_trackers[page].ViewController.GetHashCode()}");
					RemoveViewController(_trackers[page].ViewController);
				}

				tracker.Dispose();
				_trackers.Remove(page);
			}

			page?.DisconnectHandlers();
		}

		Element ElementForViewController(UIViewController viewController)
		{
			if (_renderer.ViewController == viewController)
				return ShellSection;

			foreach (var child in ShellSection.Stack)
			{
				if (child?.Handler is IPlatformViewHandler handler && viewController == handler.ViewController)
					return child;
			}

			return null;
		}

		[UnconditionalSuppressMessage("Memory", "MEM0003", Justification = "The displayed page PropertyChanged subscription is removed in Disconnect and when the displayed page changes.")]
		void OnDisplayedPagePropertyChanged(object sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName == Shell.NavBarIsVisibleProperty.PropertyName)
				UpdateNavigationBarHidden();
			else if (e.PropertyName == Shell.NavBarHasShadowProperty.PropertyName)
				UpdateNavigationBarHasShadow();
		}

		// We only care about using pendingViewControllers when we are setting the ViewControllers array directly
		// So, once navigation starts again (or ends) we can just clear the pendingViewControllers
		[UnconditionalSuppressMessage("Memory", "MEM0003", Justification = "The Shell.Navigating subscription is removed in Disconnect before the shell context is released.")]
		void OnNavigating(object sender, ShellNavigatingEventArgs e)
		{
			_pendingViewControllers = null;
			_pendingMoreViewControllers = null;
			_pendingMoreNavigationController = null;
		}

		[UnconditionalSuppressMessage("Memory", "MEM0003", Justification = "The Shell.Navigated subscription is removed in Disconnect before the shell context is released.")]
		void OnNavigated(object sender, ShellNavigatedEventArgs e)
		{
			_pendingViewControllers = null;
			_pendingMoreViewControllers = null;
			_pendingMoreNavigationController = null;
		}

		// These are all just safety nets to ensure that _pendingViewControllers doesn't for some reason get out of sync
		// and start causing issues. In theory we could just override ViewControllers here to make sure _pendingViewControllers
		// stays in sync but I don't trust that `ViewControllers.set` is reliably called with every modification
		public override UIViewController[] ViewControllers
		{
			get => base.ViewControllers;
			set
			{
				if (_pendingViewControllers != null)
					_pendingViewControllers = value;

				base.ViewControllers = value;
			}
		}

		public override UIViewController[] PopToViewController(UIViewController viewController, bool animated)
		{
			_pendingViewControllers = null;
			return base.PopToViewController(viewController, animated);
		}

		public override void PushViewController(UIViewController viewController, bool animated)
		{
			_pendingViewControllers = null;
			var moreNavigationController = IsInMoreTab ? MoreNavigationController : null;
			if (moreNavigationController != null &&
				(_shellSection.IsVisibleSection || (_renderer?.ViewController is { } root &&
					moreNavigationController.ViewControllers.Contains(root))))
			{
				var viewControllers = PendingMoreViewControllers(moreNavigationController);
				moreNavigationController.PushViewController(viewController, animated);
				SetPendingMoreViewControllers(
					moreNavigationController,
					viewControllers.Contains(viewController) ? viewControllers : viewControllers.Append(viewController).ToArray());
				SetMoreNavigationBackAction(viewController);
				HandleMoreNavigationCompletionTasks(viewController);
			}
			else
			{
				_isPushingViewController = true;

				try
				{
					base.PushViewController(viewController, animated);
				}
				finally
				{
					_isPushingViewController = false;
				}

				if (moreNavigationController != null)
					SetMoreNavigationBackAction(viewController);
			}
		}

		public override UIViewController PopViewController(bool animated)
		{
			if (_inactiveMorePopPage is { } page)
			{
				// The shared More controller can be showing another section.
				var viewController = (page.Handler as IPlatformViewHandler)?.ViewController;
				if (viewController == null && _trackers.TryGetValue(page, out var tracker))
					viewController = tracker.ViewController;
				if (viewController != null)
					return RemoveViewController(viewController) ? viewController : null;

				return null;
			}

			_pendingViewControllers = null;
			if (IsInMoreTab && ParentViewController is UITabBarController tabBarController)
			{
				var moreNavigationController = tabBarController.MoreNavigationController;
				var viewController = moreNavigationController.PopViewController(animated);
				if (viewController != null)
				{
					var viewControllers = PendingMoreViewControllers(moreNavigationController);
					if (viewControllers.Contains(viewController))
					{
						SetPendingMoreViewControllers(moreNavigationController, viewControllers.Remove(viewController));
					}
				}
				HandleMoreNavigationCompletionTasks(viewController);
				return viewController;
			}

			return base.PopViewController(animated);
		}

		private void HandleMoreNavigationCompletionTasks(UIViewController viewController)
		{
			var tasks = _completionTasks;
			var popTask = _popCompletionTask;

			if (tasks.TryGetValue(viewController, out var source))
			{
				source.TrySetResult(true);
				tasks.Remove(viewController);
			}
			else if (popTask != null)
			{
				popTask.TrySetResult(true);
			}
		}

		UINavigationController ActiveNavigationController()
		{
			if (IsInMoreTab && ParentViewController is UITabBarController tabBarController)
			{
				return tabBarController.MoreNavigationController;
			}

			return this;
		}

		UIViewController[] NavigationViewControllers()
		{
			var navigationController = ActiveNavigationController();
			if (ReferenceEquals(navigationController, this))
			{
				return ActiveViewControllers();
			}

			return PendingMoreViewControllers(navigationController);
		}

		UIViewController[] ActiveViewControllers() =>
			_pendingViewControllers ?? base.ViewControllers;

		UIViewController[] PendingMoreViewControllers(UINavigationController navigationController)
		{
			var nativeStack = navigationController.ViewControllers;
			// UIKit can switch the section shown in More without replacing its controller.
			if (ReferenceEquals(_pendingMoreNavigationController, navigationController) &&
				_pendingMoreViewControllers != null &&
				_renderer?.ViewController is { } root &&
				nativeStack.Contains(root) &&
				_pendingMoreViewControllers.Contains(root))
			{
				return _pendingMoreViewControllers;
			}

			_pendingMoreNavigationController = null;
			_pendingMoreViewControllers = null;
			return nativeStack;
		}

		void SetPendingMoreViewControllers(UINavigationController navigationController, UIViewController[] viewControllers)
		{
			_pendingMoreNavigationController = navigationController;
			_pendingMoreViewControllers = viewControllers;
		}

		bool RemoveViewController(UIViewController viewController)
		{
			var navigationController = ActiveNavigationController();
			if (!ReferenceEquals(navigationController, this))
			{
				var viewControllers = PendingMoreViewControllers(navigationController);
				if (viewControllers.Contains(viewController))
				{
					var updatedViewControllers = viewControllers.Remove(viewController);
					SetPendingMoreViewControllers(navigationController, updatedViewControllers);
					navigationController.ViewControllers = updatedViewControllers;
					return true;
				}
			}

			var sectionViewControllers = ActiveViewControllers();
			if (sectionViewControllers.Contains(viewController))
			{
				_pendingViewControllers = sectionViewControllers;
				ViewControllers = sectionViewControllers.Remove(viewController);
				return true;
			}

			return false;
		}

		void InsertViewController(UIViewController beforeViewController, UIViewController viewController)
		{
			var navigationController = ActiveNavigationController();
			if (!ReferenceEquals(navigationController, this))
			{
				var viewControllers = PendingMoreViewControllers(navigationController);
				if (viewControllers.Contains(_renderer.ViewController))
				{
					var index = Array.IndexOf(viewControllers, beforeViewController);
					if (index < 0)
						throw new InvalidOperationException("The view controller to insert before is not in the More navigation stack.");

					var updatedViewControllers = viewControllers.Insert(index, viewController);
					SetPendingMoreViewControllers(navigationController, updatedViewControllers);
					navigationController.ViewControllers = updatedViewControllers;
					SetMoreNavigationBackAction(viewController, preserveExisting: true);
					return;
				}
			}

			var activeViewControllers = ActiveViewControllers();
			var activeIndex = Array.IndexOf(activeViewControllers, beforeViewController);
			if (activeIndex < 0)
			{
				throw new InvalidOperationException("The view controller to insert before is not in the active navigation stack.");
			}

			_pendingViewControllers = activeViewControllers.Insert(activeIndex, viewController);
			ViewControllers = _pendingViewControllers;
			if (!ReferenceEquals(navigationController, this))
				SetMoreNavigationBackAction(viewController, preserveExisting: true);
		}

		void SetMoreNavigationBackAction(UIViewController viewController, bool preserveExisting = false)
		{
			// UINavigationItem.BackAction requires iOS 16.0+; UIAction.Create requires iOS 14.0+.
			if (OperatingSystem.IsIOSVersionAtLeast(16) || OperatingSystem.IsMacCatalystVersionAtLeast(16))
			{
				var navigationItem = viewController.NavigationItem;
				if (preserveExisting && navigationItem.BackAction is not null)
					return;

				var owner = new WeakReference<ShellSectionRenderer>(this);
				navigationItem.BackAction = UIAction.Create(_ =>
				{
					if (owner.TryGetTarget(out var renderer) && !renderer._disposed && renderer._shellSection != null)
						renderer.SendPop(renderer.ActiveNavigationController().TopViewController);
				});
			}
		}

		void PushPage(Page page, bool animated, TaskCompletionSource<bool> completionSource = null)
		{
			var renderer = (IPlatformViewHandler)page.ToHandler(_shellSection.FindMauiContext());

			var tracker = _context.CreatePageRendererTracker();
			var pageViewController = renderer.ViewController!;
			tracker.ViewController = pageViewController;
			tracker.Page = page;

			_trackers[page] = tracker;

			var parentTabBar = ParentViewController as UITabBarController;
			var showsPresentation = parentTabBar == null || ReferenceEquals(parentTabBar.SelectedViewController, this);
			if (completionSource != null && showsPresentation)
				_completionTasks[pageViewController] = completionSource;

			PushViewController(pageViewController, animated);

			if (completionSource != null && !showsPresentation)
				completionSource.TrySetResult(true);
		}

		async void SendPoppedOnCompletion(Task popTask)
		{
			if (popTask == null)
			{
				throw new ArgumentNullException(nameof(popTask));
			}

			var poppedPage = _shellSection.Stack[_shellSection.Stack.Count - 1];

			// this is used to setup appearance changes based on the incoming page
			((IShellSectionController)_shellSection).SendPopping(popTask);

			await popTask;

			DisposePage(poppedPage);
		}

		bool ShouldPop()
		{
			if (BackButtonPressedHandled(TopViewController, isInteractivePopGesture: true))
			{
				return false;
			}

			var shellItem = _context.Shell.CurrentItem;
			var shellSection = shellItem?.CurrentItem;
			var shellContent = shellSection?.CurrentItem;
			var stack = shellSection?.Stack.ToList();

			stack?.RemoveAt(stack.Count - 1);

			_interactivePopGesturePending = ((IShellController)_context.Shell).ProposeNavigation(
				ShellNavigationSource.Pop, shellItem, shellSection, shellContent, stack, true);

			return _interactivePopGesturePending;
		}

		void UpdateNavigationBarHidden()
		{
			SetNavigationBarHidden(!Shell.GetNavBarIsVisible(_displayedPage), Shell.GetNavBarVisibilityAnimationEnabled(_displayedPage));
		}

		void UpdateNavigationBarHasShadow()
		{
			_appearanceTracker.SetHasShadow(this, Shell.GetNavBarHasShadow(_displayedPage));
		}

		void UpdateShadowImages()
		{
			NavigationBar.SetValueForKey(NSObject.FromObject(true), new NSString("hidesShadow"));
		}

		class GestureDelegate : UIGestureRecognizerDelegate
		{
			readonly WeakReference<ShellSectionRenderer> _parent;

			public GestureDelegate(ShellSectionRenderer parent)
			{
				_parent = new(parent);
			}

			public override bool ShouldBegin(UIGestureRecognizer recognizer)
			{
				if (!_parent.TryGetTarget(out var parent) || parent._disposed)
					return false;

				if (parent.ActiveViewControllers().Length == 1)
					return false;
				return parent.ShouldPop();
			}
		}

		class NavDelegate : UINavigationControllerDelegate
		{
			readonly WeakReference<ShellSectionRenderer> _self;

			public NavDelegate(ShellSectionRenderer renderer)
			{
				_self = new(renderer);
			}

			// This is currently working around a Mono Interpreter bug
			// if you remove this code please verify that hot restart still works
			// https://github.com/xamarin/Xamarin.Forms/issues/10519
			[Export("navigationController:animationControllerForOperation:fromViewController:toViewController:")]
			[Foundation.Preserve(Conditional = true)]
			public new IUIViewControllerAnimatedTransitioning GetAnimationControllerForOperation(UINavigationController navigationController, UINavigationControllerOperation operation, UIViewController fromViewController, UIViewController toViewController)
			{
				return null;
			}

			public override void DidShowViewController(UINavigationController navigationController, [Transient] UIViewController viewController, bool animated)
			{
				if (!_self.TryGetTarget(out var self) || self._disposed)
					return;

				self._interactivePopGesturePending = false;
				(navigationController.NavigationBar as MauiNavigationBar)?.RefreshIfNeeded();

				var tasks = self._completionTasks;
				var popTask = self._popCompletionTask;

				if (tasks.TryGetValue(viewController, out var source))
				{
					source.TrySetResult(true);
					tasks.Remove(viewController);
				}
				else
				{
					popTask?.TrySetResult(true);
				}
			}

			public override void WillShowViewController(UINavigationController navigationController, [Transient] UIViewController viewController, bool animated)
			{
				if (!_self.TryGetTarget(out var self) || self._disposed)
					return;

				var element = self.ElementForViewController(viewController);

				bool navBarVisible = false;

				if (element is not null)
				{
					if (element is ShellSection)
						navBarVisible = self._renderer.ShowNavBar;
					else
						navBarVisible = Shell.GetNavBarIsVisible(element);

					// Update navigation bar visibility during the transition
					// This ensures the correct nav bar state is applied as part of the navigation animation
					bool animateVisibilityChange = animated && Shell.GetNavBarVisibilityAnimationEnabled(element);
					navigationController.SetNavigationBarHidden(!navBarVisible, animateVisibilityChange);
				}

				var coordinator = viewController.GetTransitionCoordinator();
				if (coordinator != null && coordinator.IsInteractive)
				{
					// handle swipe to dismiss gesture 
					coordinator.NotifyWhenInteractionChanges(OnInteractionChanged);
				}

				// Because the back button title needs to be set on the previous VC
				// We want to set the BackButtonItem as early as possible so there is no flickering
				var currentPage = self._context?.Shell?.GetCurrentShellPage();
				var trackers = self._trackers;
				if (currentPage?.Handler is IPlatformViewHandler pvh &&
					pvh.ViewController == viewController &&
					trackers.TryGetValue(currentPage, out var tracker) &&
					tracker is ShellPageRendererTracker shellRendererTracker)
				{
					shellRendererTracker.UpdateToolbarItemsInternal(false);
					if (OperatingSystem.IsIOSVersionAtLeast(26) || OperatingSystem.IsMacCatalystVersionAtLeast(26))
					{
						// If we are on iOS 26+ and the ViewController is not in a NavigationController yet,
						// we cannot set the TitleView yet as it would not layout correctly.
						// So we update it later when the ViewController is added to the NavigationController
						shellRendererTracker.UpdateTitleViewInternal();
					}
				}
			}

			void OnInteractionChanged(IUIViewControllerTransitionCoordinatorContext context)
			{
				if (!context.IsCancelled)
				{
					if (!_self.TryGetTarget(out var self) || self._disposed)
						return;

					self._popCompletionTask = new TaskCompletionSource<bool>();
					self.SendPoppedOnCompletion(self._popCompletionTask.Task);
				}
			}
		}
	}
}
