#nullable disable
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using CoreGraphics;
using Foundation;
using Microsoft.Maui.Controls.Diagnostics;
using Microsoft.Maui.Controls.PlatformConfiguration.iOSSpecific;
using Microsoft.Maui.Diagnostics;
using Microsoft.Maui.Graphics;
using ObjCRuntime;
using UIKit;

namespace Microsoft.Maui.Controls.Platform.Compatibility
{
	public class ShellItemRenderer : UITabBarController, IShellItemRenderer, IAppearanceObserver, IUINavigationControllerDelegate, IDisconnectable
	{
#if !MACCATALYST
		public override UIViewController ChildViewControllerForStatusBarStyle()
			=> CurrentRenderer?.ViewController;
#endif

		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "This is a shared static Array.Empty cache and is not renderer-owned NSObject state.")]
		readonly static UITableViewCell[] EmptyUITableViewCellArray = Array.Empty<UITableViewCell>();

		#region IShellItemRenderer

		public ShellItem ShellItem
		{
			get => _shellItem;
			set
			{
				if (_shellItem == value)
					return;
				_shellItem = value;
				OnShellItemSet(_shellItem);
				CreateTabRenderers();
			}
		}

		public IShellItemController ShellItemController => (IShellItemController)ShellItem;

		UIViewController IShellItemRenderer.ViewController => this;

		#endregion IShellItemRenderer

		#region IAppearanceObserver

		void IAppearanceObserver.OnAppearanceChanged(ShellAppearance appearance)
		{
			UpdateShellAppearance(appearance);
		}

		#endregion IAppearanceObserver

		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The shell context is retained for the tab renderer lifetime and released in Dispose after observers are removed.")]
		IShellContext _context;
		readonly Dictionary<UIViewController, IShellSectionRenderer> _sectionRenderers = new Dictionary<UIViewController, IShellSectionRenderer>();
		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The appearance tracker is owned by this renderer and disposed in Dispose.")]
		IShellTabBarAppearanceTracker _appearanceTracker;
		ShellSection _currentSection;
		Page _displayedPage;
		readonly TabSwitchBackgroundState _tabSwitchBackground = new TabSwitchBackgroundState();
		bool _disposed;
		bool _disconnected;
		readonly TabBarControllerDisplayMode _displayMode = new();
		ShellItem _shellItem;
		static UIColor _defaultMoreTextLabelTextColor;
		readonly NativeElementRegistrationSet _nativeTabBarRegistrations = new NativeElementRegistrationSet();
		readonly NativeElementRegistrationSet _nativeVisibleTabRegistrations = new NativeElementRegistrationSet();
		readonly NativeElementRegistrationSet _nativeMoreRegistrations = new NativeElementRegistrationSet();
		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The More table view is retained only while observed and cleared in Disconnect.")]
		UITableView _moreTableView;
		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The content offset observer is disposed when the More table changes and in Disconnect.")]
		IDisposable _moreContentOffsetObserver;
		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The diagnostics subscription watcher is disposed and cleared in Disconnect.")]
		IDisposable _nativeSubscriptionWatcher;

		internal sealed class TabSwitchBackgroundState
		{
			[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The captured default background color is cleared when restored and when the owner is disposed or disconnected.")]
			internal UIColor DefaultBackgroundColor;
			internal bool Overridden;

			internal void Reset()
			{
				DefaultBackgroundColor = null;
				Overridden = false;
			}
		}

		// On iOS/Mac Catalyst 18+, UITabBarController cross-fades tab switches over its own
		// view, which keeps UIKit's default background (white in light mode). Dark pages
		// composited over it flash grey (#39800), so mirror the displayed page's solid
		// background onto the backing view and restore the default when it goes away.
		internal static void UpdateTabSwitchBackground(UIView view, Page page, TabSwitchBackgroundState state)
		{
			if (view is null || (!OperatingSystem.IsIOSVersionAtLeast(18) && !OperatingSystem.IsMacCatalystVersionAtLeast(18)))
				return;

			Color color = null;
			if (page is not null && page.Opacity >= 1)
			{
				var brush = page.Background;
				if (Brush.IsNullOrEmpty(brush))
					color = page.BackgroundColor;
				else if (brush is SolidColorBrush solid)
					color = solid.Color;

				if (color is not null && color.Alpha < 1)
					color = null;
			}

			if (color is not null)
			{
				if (!state.Overridden)
				{
					state.DefaultBackgroundColor = view.BackgroundColor;
					state.Overridden = true;
				}

				view.BackgroundColor = color.ToPlatform();
			}
			else if (state.Overridden)
			{
				view.BackgroundColor = state.DefaultBackgroundColor;
				state.Reset();
			}
		}

		[UnconditionalSuppressMessage("Memory", "MEM0002", Justification = "The current section renderer is tracked while selected and cleared in Dispose or when removed.")]
		internal IShellSectionRenderer CurrentRenderer { get; private set; }

		public ShellItemRenderer(IShellContext context)
		{
			_displayMode.Initialize(this);
			_context = context;
			_nativeSubscriptionWatcher = NativeElementSubscriptionWatcher<ShellItemRenderer>.Attach(
				this,
				static renderer => renderer.OnNativeElementSubscriptionAdded());
		}

		public override UIViewController SelectedViewController
		{
			get { return base.SelectedViewController; }
			set
			{
				base.SelectedViewController = value;
				if (Volatile.Read(ref _disposed) || Volatile.Read(ref _disconnected))
					return;

				var renderer = RendererForViewController(value);
				if (renderer != null)
				{
					ShellItem.SetValueFromRenderer(ShellItem.CurrentItemProperty, renderer.ShellSection);
					CurrentRenderer = renderer;
				}

				// UIKit also uses More when an overflow section is selected programmatically.
				if (ReferenceEquals(value, MoreNavigationController)
					|| (value is not null && ViewControllers is { Length: > 5 } controllers
						&& Array.IndexOf(controllers, value) >= 4))
				{
					MoreNavigationController.WeakDelegate = this;
					EnsureMoreTransitionDriver();
				}

				UpdateMoreCellsEnabled();
			}
		}

		Microsoft.Maui.Platform.NavigationTransitionDriver _moreTransitionDriver;
		WeakReference<UIViewController> _morePopSource;
		WeakReference<UIViewController> _lastShownMoreController;

		// The overflow ("More") tab's navigation controller pushes the section's pages itself, with this renderer as
		// its delegate, so page transitions are resolved here for it.
		[Export("navigationController:animationControllerForOperation:fromViewController:toViewController:")]
		[Foundation.Preserve(Conditional = true)]
		internal IUIViewControllerAnimatedTransitioning MoreGetAnimationControllerForOperation(UINavigationController navigationController, UINavigationControllerOperation operation, UIViewController fromViewController, UIViewController toViewController)
		{
			if (_disposed || !ReferenceEquals(navigationController, MoreNavigationController))
				return null;

			_morePopSource = _hasUsedAdaptiveTabs && operation == UINavigationControllerOperation.Pop
				? new(fromViewController) : null;

			EnsureMoreTransitionDriver();
			var section = (CurrentRenderer as ShellSectionRenderer)?.ShellSection;
			var animator = _moreTransitionDriver.GetAnimationController(
				section as IView,
				operation,
				MorePageForViewController(fromViewController),
				MorePageForViewController(toViewController));

			MoreNavigationRunsPageTransition = animator is not null;
			return animator;
		}

		/// <summary>
		/// Whether the More controller's navigation that just started runs a page transition (rather than UIKit's own
		/// animation). Only then does its navigation task wait for the transition to finish.
		/// </summary>
		internal bool MoreNavigationRunsPageTransition { get; set; }

		// The More controller's swipe-back follows the finger with a custom transition too.
		[Export("navigationController:interactionControllerForAnimationController:")]
		[Foundation.Preserve(Conditional = true)]
		internal IUIViewControllerInteractiveTransitioning MoreGetInteractionControllerForAnimationController(UINavigationController navigationController, IUIViewControllerAnimatedTransitioning animationController)
		{
			if (_disposed || !ReferenceEquals(navigationController, MoreNavigationController))
				return null;

			return _moreTransitionDriver?.GetInteractionController();
		}

		void EnsureMoreTransitionDriver()
		{
			if (_moreTransitionDriver is not null)
				return;

			_moreTransitionDriver = new Microsoft.Maui.Platform.NavigationTransitionDriver(MoreNavigationController);
			_moreTransitionDriver.AttachInteractivePop();
		}

		Page MorePageForViewController(UIViewController viewController)
		{
			foreach (var renderer in _sectionRenderers.Values)
			{
				if (renderer is ShellSectionRenderer section && section.PageForViewController(viewController) is { } page)
					return page;
			}

			return null;
		}

		[Export("navigationController:didShowViewController:animated:")]
		[Preserve(AllMembers = true)]
		public virtual void DidShowViewController(UINavigationController navigationController, [Transient] UIViewController viewController, bool animated)
		{
			if (_disposed || _disconnected)
				return;

			UIViewController popSource = null;
			_morePopSource?.TryGetTarget(out popSource);
			_morePopSource = null;

			bool isMore = ReferenceEquals(navigationController, MoreNavigationController);
			if (isMore)
				Microsoft.Maui.Platform.AdaptiveTabTrace.Write($"R.DidShow {Microsoft.Maui.Platform.AdaptiveTabTrace.Name(viewController)} animated={animated} popSource={Microsoft.Maui.Platform.AdaptiveTabTrace.Name(popSource)} last={(_lastShownMoreController?.TryGetTarget(out var lastShown) == true ? Microsoft.Maui.Platform.AdaptiveTabTrace.Name(lastShown) + " nav=" + (lastShown.NavigationController is null ? "null" : lastShown.NavigationController == navigationController ? "more" : "other") : "none")} stack={Microsoft.Maui.Platform.AdaptiveTabTrace.Names(navigationController.ViewControllers)}");
			if (isMore)
			{
				_moreTransitionDriver?.TransitionEnded();

				if (_hasUsedAdaptiveTabs)
				{
					// UIKit does not ask for an animator for unanimated pops.
					if (!animated && _lastShownMoreController?.TryGetTarget(out var previous) == true &&
						(previous.NavigationController is not { } owner || owner == navigationController))
						popSource ??= previous;

					(_lastShownMoreController ??= new(viewController)).SetTarget(viewController);
				}
			}

			var renderer = RendererForViewController(this.SelectedViewController);
			if (renderer != null)
			{
				ShellItem.SetValueFromRenderer(ShellItem.CurrentItemProperty, renderer.ShellSection);
				CurrentRenderer = renderer;
			}

			if (popSource is not null && isMore &&
				ShellItem?.CurrentItem is { } current && RendererForShellContent(current) is ShellSectionRenderer section)
				section.OnMoreNavigationCompleted(navigationController, popSource, viewController);

			UpdateMoreCellsEnabled();
		}

		[System.Runtime.Versioning.ObsoletedOSPlatform("ios17.0")]
		[System.Runtime.Versioning.ObsoletedOSPlatform("maccatalyst17.0")]
		[System.Runtime.Versioning.ObsoletedOSPlatform("tvos17.0")]
		public override void TraitCollectionDidChange(UITraitCollection previousTraitCollection)
		{
			// UITabBarController re-evaluates which tabs go into More here (on iOS 27, after a
			// size class change such as folding a foldable iPhone), so it has to run.
			base.TraitCollectionDidChange(previousTraitCollection);

			// That re-evaluation resets CustomizableViewControllers, which adds an Edit button
			// to the More page; Shell keeps it empty (see CreateTabRenderers).
			if (CustomizableViewControllers?.Length > 0)
				CustomizableViewControllers = Array.Empty<UIViewController>();

			if (previousTraitCollection?.HorizontalSizeClass != TraitCollection.HorizontalSizeClass)
				ReconcileMoreNavigationStack();

			if (previousTraitCollection.VerticalSizeClass == TraitCollection.VerticalSizeClass)
				return;

			foreach (var item in TabBar.Items)
			{
				item.Image = TabbedViewExtensions.AutoResizeTabBarImage(TraitCollection, item.Image);
			}
		}

		public override void ViewDidLayoutSubviews()
		{
			base.ViewDidLayoutSubviews();

			_displayMode.ApplyPendingSidebarVisibility(this);
			ReconcileMoreNavigationStack();
			_appearanceTracker?.UpdateLayout(this);
			UpdateNavBarHidden();
			RegisterVisibleTabViews();
		}

		public override void ViewDidLoad()
		{
			base.ViewDidLoad();
			RegisterTabBar();
			UpdateTabSwitchBackground(View, _displayedPage, _tabSwitchBackground);

			// PageTransitions.TabTransition. An animator a subclass already installed takes precedence and is left exactly
			// as it is (so removing it later with -= still restores the native switch); a null animator keeps UIKit's
			// unanimated switch.
			if (GetAnimationControllerForTransition is null)
			{
				GetAnimationControllerForTransition = (tabController, fromViewController, toViewController) =>
					Animations.TabPageTransitions.GetAnimator(
						tabController,
						fromViewController,
						toViewController,
						vc => RendererForViewController(vc)?.ShellSection)!;
			}

			ShouldSelectViewController = (tabController, viewController) =>
			{
				// Prevent UIKit from popping the active tab to root while its navigation transition is in progress.
				if ((OperatingSystem.IsIOSVersionAtLeast(26) || OperatingSystem.IsMacCatalystVersionAtLeast(26)) && ReferenceEquals(viewController, SelectedViewController) &&
					SelectedViewController.GetTransitionCoordinator() is not null)
				{
					return false;
				}

				bool accept = true;
				var renderer = RendererForViewController(viewController);
				if (renderer is not null)
				{
					// On iOS 26+, disabled tabs can still be selected by dragging.
					// Return false to prevent selecting disabled tabs.
					if (!renderer.ShellSection.IsEnabled && (OperatingSystem.IsIOSVersionAtLeast(26) || OperatingSystem.IsMacCatalystVersionAtLeast(26)))
					{
						return false;
					}

					accept = ReferenceEquals(viewController, tabController.SelectedViewController) &&
						ShellItem.CurrentItem == renderer.ShellSection
						? ShellItem.ProposeTabReselection(renderer.ShellSection)
						: ((IShellItemController)ShellItem).ProposeSection(renderer.ShellSection, false);
				}

				return accept;
			};
		}

		void RegisterTabBar()
		{
			if (_disconnected || ShellItem is null || !IsViewLoaded)
				return;

			_nativeTabBarRegistrations.Register(
				ShellItem,
				TabBar,
				NativeElementRoles.ShellTab,
				NativeElementDiscriminators.TabBar);
		}

		public override void ViewDidAppear(bool animated)
		{
			base.ViewDidAppear(animated);
			RegisterTabBar();
			ApplyInitialDisabledState();
		}

		void ApplyInitialDisabledState()
		{
			if (TabBar.Items is null)
				return;

			var items = ShellItemController?.GetItems();
			if (items is null)
				return;

			// When there are more tabs than iOS can display (> 5), iOS creates a "More" tab.
			// Only iterate visible tab items, excluding the system "More" tab.
			int visibleTabs = Math.Min(items.Count, TabBar.Items.Length);
			if (items.Count > TabBar.Items.Length)
				visibleTabs = TabBar.Items.Length - 1;

			for (int i = 0; i < visibleTabs; i++)
			{
				if (!items[i].IsEnabled)
					UpdateTabBarItemEnabled(TabBar.Items[i], false);
			}
		}

		void UpdateTabBarItemEnabled(UITabBarItem tabBarItem, bool isEnabled)
		{
			tabBarItem.Enabled = isEnabled;

			var disabledColor = Shell.GetTabBarDisabledColor(_context.Shell)?.ToPlatform();
			if (disabledColor is null)
				return;

			// Per-item text attributes needed for dynamic enable/disable changes
			var textAttributes = isEnabled ? null : new UIStringAttributes { ForegroundColor = disabledColor };
			tabBarItem.SetTitleTextAttributes(textAttributes, UIControlState.Disabled);

			// Tint icon image since UITabBarAppearance.Disabled.IconColor doesn't work
			if (tabBarItem.Image is not null)
			{
				tabBarItem.Image = isEnabled
					? tabBarItem.Image.ImageWithRenderingMode(UIImageRenderingMode.AlwaysTemplate)
					: CreateTintedImage(tabBarItem.Image, disabledColor).ImageWithRenderingMode(UIImageRenderingMode.AlwaysOriginal);
			}
		}

		UIImage CreateTintedImage(UIImage image, UIColor color)
		{
			var renderer = new UIGraphicsImageRenderer(image.Size, new UIGraphicsImageRendererFormat { Opaque = false, Scale = image.CurrentScale });
			return renderer.CreateImage(ctx =>
			{
				image.Draw(new CGRect(CGPoint.Empty, image.Size));
				color.SetFill();
				ctx.FillRect(new CGRect(CGPoint.Empty, image.Size), CGBlendMode.SourceIn);
			});
		}

		void IDisconnectable.Disconnect()
		{
			if (_disconnected)
				return;

			_disconnected = true;
			_morePopSource = null;
			_lastShownMoreController = null;
			_nativeSubscriptionWatcher?.Dispose();
			_nativeSubscriptionWatcher = null;
			_nativeTabBarRegistrations.Clear();
			_nativeVisibleTabRegistrations.Clear();
			_nativeMoreRegistrations.Clear();
			_moreContentOffsetObserver?.Dispose();
			_moreContentOffsetObserver = null;
			_moreTableView = null;
			if (ReferenceEquals(MoreNavigationController.WeakDelegate, this))
				MoreNavigationController.WeakDelegate = null;

			_moreTransitionDriver?.Detach();
			_moreTransitionDriver = null;

			if (_sectionRenderers != null)
			{
				foreach (var kvp in _sectionRenderers.ToList())
				{
					var renderer = kvp.Value as IDisconnectable;
					renderer?.Disconnect();
					kvp.Value.ShellSection.PropertyChanged -= OnShellSectionPropertyChanged;
				}
			}

			if (_displayedPage != null)
				_displayedPage.PropertyChanged -= OnDisplayedPagePropertyChanged;

			if (_currentSection != null)
				((IShellSectionController)_currentSection).RemoveDisplayedPageObserver(this);


			if (ShellItem != null)
				ShellItem.PropertyChanged -= OnElementPropertyChanged;

			if (_context?.Shell is IShellController shellController)
				shellController.RemoveAppearanceObserver(this);
			if (_context?.Shell is Shell shell)
				shell.PropertyChanged -= OnShellPropertyChanged;

			if (ShellItemController != null)
				ShellItemController.ItemsCollectionChanged -= OnItemsCollectionChanged;
		}

		void OnNativeElementSubscriptionAdded()
		{
			if (Volatile.Read(ref _disposed) || Volatile.Read(ref _disconnected))
				return;

			BeginInvokeOnMainThread(() =>
			{
				if (_disposed)
					return;

				RegisterTabBar();
				RegisterVisibleTabViews();
				UpdateMoreCellsEnabled();
			});
		}

		protected override void Dispose(bool disposing)
		{
			if (_disposed)
				return;

			_disposed = true;

			if (disposing)
			{
				(this as IDisconnectable).Disconnect();

				foreach (var kvp in _sectionRenderers.ToList())
				{
					var renderer = kvp.Value;
					RemoveRenderer(renderer);
				}

				_sectionRenderers.Clear();
				CurrentRenderer = null;
				_appearanceTracker?.Dispose();
				_appearanceTracker = null;
				_context = null;
				_shellItem = null;
				_currentSection = null;
				_displayedPage = null;
				_tabSwitchBackground.Reset();
			}

			base.Dispose(disposing);
		}

		[UnconditionalSuppressMessage("Memory", "MEM0003", Justification = "The ShellItem.PropertyChanged subscription is removed in Disconnect before the shell item is released.")]
		protected virtual void OnElementPropertyChanged(object sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName == ShellItem.CurrentItemProperty.PropertyName)
			{
				GoTo(ShellItem.CurrentItem);
			}
			else if (e.PropertyName == Shell.TabBarDisplayModeProperty.PropertyName)
				UpdateTabBarDisplayMode();
		}

		[UnconditionalSuppressMessage("Memory", "MEM0003", Justification = "The Shell.PropertyChanged subscription is removed in Disconnect before the shell context is released.")]
		void OnShellPropertyChanged(object sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName == Shell.TabBarDisplayModeProperty.PropertyName)
				UpdateTabBarDisplayMode();
		}

		void UpdateTabBarDisplayMode()
		{
			if (_disposed || _disconnected || ShellItem is null)
				return;

			if (ShellItem.CurrentItem is { IsManagedPopPending: true } section)
			{
				section.DeferTabBarDisplayModeUpdate(UpdateTabBarDisplayMode);
				return;
			}

			this.UpdateTabBarDisplayMode(Shell.GetEffectiveTabBarDisplayMode(ShellItem), _displayMode);
			_hasUsedAdaptiveTabs |= _displayMode.UsingAdaptiveTabs;
			if (_displayMode.UsingAdaptiveTabs)
				ApplyAdaptiveTabItemsEnabledState();
			ReconcileMoreNavigationStack();
			UpdateTabBarHidden();
		}

		bool _hasUsedAdaptiveTabs;

		internal bool UsingAdaptiveTabs => _displayMode.UsingAdaptiveTabs;

		// UIKit reports an unanimated More pop (e.g. PopToViewController(..., false)) with a deferred
		// DidShowViewController. A layout pass in between must not treat the stale Shell stack as the
		// source of truth and push the popped pages back, so report the pop first.
		void SyncUnreportedMorePop()
		{
			if (_hasUsedAdaptiveTabs && MoreNavigationController is { } diagMore)
				Microsoft.Maui.Platform.AdaptiveTabTrace.Write($"R.Sync top={Microsoft.Maui.Platform.AdaptiveTabTrace.Name(diagMore.TopViewController)} last={(_lastShownMoreController?.TryGetTarget(out var diagLast) == true ? Microsoft.Maui.Platform.AdaptiveTabTrace.Name(diagLast) + " nav=" + (diagLast.NavigationController is null ? "null" : "set") : "none")} coordinator={diagMore.GetTransitionCoordinator() is not null}");
			if (_disposed || _disconnected || !_hasUsedAdaptiveTabs || MoreNavigationController is not { } more ||
				_lastShownMoreController is null || !_lastShownMoreController.TryGetTarget(out var previous) ||
				more.TopViewController is not { } shown || shown == previous ||
				previous.NavigationController is not null || more.GetTransitionCoordinator() is not null)
				return;

			DidShowViewController(more, shown, false);
		}

		void ReconcileMoreNavigationStack()
		{
			SyncUnreportedMorePop();
			if (_disposed || _disconnected || !_hasUsedAdaptiveTabs ||
				ShellItem?.CurrentItem is not { IsManagedPopPending: false } current ||
				RendererForShellContent(current) is not ShellSectionRenderer renderer)
				return;

			bool useMore = renderer.IsMoreTabIndex && this.UsesLegacyMoreNavigation(ShellItem);
			if (renderer.ReconcileMoreNavigationStack(this, useMore))
			{
				var selected = SelectedViewController;
				// Select the registered section, not UIKit's synthetic More controller.
				if (selected != renderer && (!useMore || selected != MoreNavigationController))
					SelectedViewController = renderer;
			}
		}

		[UnconditionalSuppressMessage("Memory", "MEM0003", Justification = "The ShellItemController.ItemsCollectionChanged subscription is removed in Disconnect before the shell item is released.")]
		protected virtual void OnItemsCollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
		{
			_nativeMoreRegistrations.Clear();

			if (e.OldItems != null)
			{
				foreach (ShellSection shellSection in e.OldItems)
				{
					var renderer = RendererForShellContent(shellSection);
					if (renderer != null)
					{
						ViewControllers = ViewControllers.Remove(renderer.ViewController);
						CustomizableViewControllers = Array.Empty<UIViewController>();
						RemoveRenderer(renderer);
					}
				}

				// Recalculate IsInMoreTab for remaining renderers since tab positions shifted after removal.
				UpdateIsInMoreTabForRenderers();
			}

			if (e.NewItems != null && e.NewItems.Count > 0)
			{
				var items = ShellItemController.GetItems();
				var count = items.Count;
				UIViewController[] viewControllers = new UIViewController[count];

				int maxTabs = 5; // fetch this a better way
				bool willUseMore = count > maxTabs;

				int i = 0;
				bool goTo = false; // its possible we are in a transitionary state and should not nav
				var current = ShellItem.CurrentItem;
				for (int j = 0; j < items.Count; j++)
				{
					var shellContent = items[j];
					var renderer = RendererForShellContent(shellContent) ?? _context.CreateShellSectionRenderer(shellContent);

					if (willUseMore && j >= maxTabs - 1)
						renderer.IsInMoreTab = true;
					else
						renderer.IsInMoreTab = false;

					renderer.ShellSection = shellContent;

					AddRenderer(renderer);
					viewControllers[i++] = renderer.ViewController;
					if (shellContent == current)
						goTo = true;
				}

				ViewControllers = viewControllers;
				CustomizableViewControllers = Array.Empty<UIViewController>();

				// Apply initial IsEnabled state for each tab item
				SetTabItemsEnabledState();

				if (goTo)
					GoTo(ShellItem.CurrentItem);
			}

			ReconcileMoreNavigationStack();
			UpdateTabBarHidden();
			View.SetNeedsLayout();
			if (SelectedViewController == MoreNavigationController)
				UpdateMoreCellsEnabled();
		}

		protected virtual void OnShellItemSet(ShellItem shellItem)
		{
			_appearanceTracker = _context.CreateTabBarAppearanceTracker();
			if (_appearanceTracker is SafeShellTabBarAppearanceTracker tracker)
			{
				tracker.CaptureDefaultAppearance(this);
			}

			shellItem.PropertyChanged += OnElementPropertyChanged;
			_context.Shell.PropertyChanged -= OnShellPropertyChanged;
			_context.Shell.PropertyChanged += OnShellPropertyChanged;
			TabBar.AccessibilityIdentifier = shellItem.AutomationId;
			((IShellController)_context.Shell).AddAppearanceObserver(this, shellItem);
			ShellItemController.ItemsCollectionChanged += OnItemsCollectionChanged;
			UpdateTabBarDisplayMode();
		}

		[UnconditionalSuppressMessage("Memory", "MEM0003", Justification = "Each ShellSection.PropertyChanged subscription is removed in Disconnect and RemoveRenderer.")]
		protected virtual void OnShellSectionPropertyChanged(object sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName == BaseShellItem.IsEnabledProperty.PropertyName)
			{
				var shellSection = (ShellSection)sender;
				var renderer = RendererForShellContent(shellSection);
				if (renderer is null)
					return;

				if (_displayMode.UsingAdaptiveTabs)
				{
					if (renderer.ViewController.TabBarItem is { } tabBarItem)
						UpdateTabBarItemEnabled(tabBarItem, shellSection.IsEnabled);
					return;
				}

				var index = ViewControllers.ToList().IndexOf(renderer.ViewController);
				if (TabBar.Items is not null && index >= 0 && index < TabBar.Items.Length)
					UpdateTabBarItemEnabled(TabBar.Items[index], shellSection.IsEnabled);
			}
			else if (e.PropertyName == BaseShellItem.BadgeTextProperty.PropertyName ||
					 e.PropertyName == BaseShellItem.BadgeColorProperty.PropertyName ||
					 e.PropertyName == BaseShellItem.BadgeTextColorProperty.PropertyName)
			{
				var shellSection = (ShellSection)sender;
				var renderer = RendererForShellContent(shellSection);
				if (renderer is not null)
				{
					UpdateTabBarItemBadge(renderer.ViewController?.TabBarItem, shellSection);
				}
			}
		}


		protected virtual void UpdateShellAppearance(ShellAppearance appearance)
		{
			if (appearance == null)
			{
				_appearanceTracker.ResetAppearance(this);
			}
			else
			{
				_appearanceTracker.SetAppearance(this, appearance);
			}

			// Refresh per-item badges after replacing the tab bar's appearance.
			foreach (var renderer in _sectionRenderers.Values)
			{
				UpdateTabBarItemBadge(renderer.ViewController?.TabBarItem, renderer.ShellSection);
			}
		}

		void AddRenderer(IShellSectionRenderer renderer)
		{
			if (_sectionRenderers.ContainsKey(renderer.ViewController))
				return;
			_sectionRenderers[renderer.ViewController] = renderer;
			renderer.ShellSection.PropertyChanged += OnShellSectionPropertyChanged;
		}

		void SetTabItemsEnabledState()
		{
			if (_displayMode.UsingAdaptiveTabs)
				ApplyAdaptiveTabItemsEnabledState();

			if (TabBar?.Items is null)
			{
				return;
			}

			var items = ShellItemController.GetItems();
			if (items is null)
			{
				return;
			}

			if (TabBar.Items.Length >= items.Count)
			{
				for (int tabIndex = 0; tabIndex < items.Count; tabIndex++)
				{
					TabBar.Items[tabIndex].Enabled = items[tabIndex].IsEnabled;
					UpdateTabBarItemBadge(TabBar.Items[tabIndex], items[tabIndex]);
				}
			}
		}

		void ApplyAdaptiveTabItemsEnabledState()
		{
			// TabBar.Items omits overflow sections and includes UIKit's More item.
			foreach (var (controller, renderer) in _sectionRenderers)
			{
				if (controller.TabBarItem is { } item && item.Enabled != renderer.ShellSection.IsEnabled)
					UpdateTabBarItemEnabled(item, renderer.ShellSection.IsEnabled);
			}
		}

		internal static void UpdateTabBarItemBadge(UITabBarItem tabBarItem, ShellSection shellSection)
		{
			if (tabBarItem is null)
				return;

			var badgeText = shellSection.BadgeText;
			tabBarItem.BadgeValue = badgeText is null ? null : (badgeText.Length > 0 ? badgeText : "");

			var badgeColor = shellSection.BadgeColor;
			if (badgeColor is not null)
			{
				tabBarItem.BadgeColor = badgeColor.ToPlatform();
			}
			else
			{
				// Reset to system default
				tabBarItem.BadgeColor = null;
			}

			var badgeTextColor = shellSection.BadgeTextColor;
			if (badgeTextColor is not null)
			{
				var attrs = new UIStringAttributes { ForegroundColor = badgeTextColor.ToPlatform() };
				tabBarItem.SetBadgeTextAttributes(attrs, UIControlState.Normal);
				tabBarItem.SetBadgeTextAttributes(attrs, UIControlState.Selected);
				tabBarItem.SetBadgeTextAttributes(attrs, UIControlState.Disabled);
				tabBarItem.SetBadgeTextAttributes(attrs, UIControlState.Focused);
			}
			else
			{
				tabBarItem.SetBadgeTextAttributes(null, UIControlState.Normal);
				tabBarItem.SetBadgeTextAttributes(null, UIControlState.Selected);
				tabBarItem.SetBadgeTextAttributes(null, UIControlState.Disabled);
				tabBarItem.SetBadgeTextAttributes(null, UIControlState.Focused);
			}
		}

		void UpdateIsInMoreTabForRenderers()
		{
			const int maxTabs = 5;
			var currentViewControllers = ViewControllers;
			if (currentViewControllers == null)
				return;

			bool willUseMore = currentViewControllers.Length > maxTabs;
			for (int i = 0; i < currentViewControllers.Length; i++)
			{
				var renderer = RendererForViewController(currentViewControllers[i]);
				if (renderer != null)
					renderer.IsInMoreTab = willUseMore && i >= maxTabs - 1;
			}
		}

		void CreateTabRenderers()
		{
			if (ShellItem.CurrentItem == null)
				throw new InvalidOperationException($"Content not found for active {ShellItem}. Title: {ShellItem.Title}. Route: {ShellItem.Route}.");

			var items = ShellItemController.GetItems();
			var count = items.Count;
			int maxTabs = 5; // fetch this a better way
			bool willUseMore = count > maxTabs;

			UIViewController[] viewControllers = new UIViewController[count];
			int i = 0;
			foreach (var shellContent in items)
			{
				var renderer = _context.CreateShellSectionRenderer(shellContent);

				renderer.IsInMoreTab = willUseMore && i >= maxTabs - 1;

				renderer.ShellSection = shellContent;
				AddRenderer(renderer);
				viewControllers[i++] = renderer.ViewController;
			}
			ViewControllers = viewControllers;
			CustomizableViewControllers = Array.Empty<UIViewController>();

			// Apply initial IsEnabled state for newly added tab items
			SetTabItemsEnabledState();

			UpdateTabBarHidden();

			// Make sure we are at the right item
			GoTo(ShellItem.CurrentItem);
			UpdateMoreCellsEnabled();
		}

		void UpdateMoreCellsEnabled()
		{
			if (_disposed || _disconnected || ShellItem is null)
				return;

			var moreTableView = MoreNavigationController.TopViewController.View as UITableView;
			if (!ReferenceEquals(_moreTableView, moreTableView))
			{
				_moreContentOffsetObserver?.Dispose();
				_moreTableView = moreTableView;
				if (_moreTableView is not null)
				{
					_moreContentOffsetObserver = _moreTableView.AddObserver(
						"contentOffset",
						NSKeyValueObservingOptions.New,
						_ => OnMoreTableScrolled());
				}
			}

			if (moreTableView?.Window is null)
			{
				_nativeMoreRegistrations.Clear();
				return;
			}

			var viewControllersLength = ViewControllers.Length;
			var retainedCells = new List<object>();
			// now that they are applied we can set the enabled state of the TabBar items
			foreach (var cell in moreTableView.VisibleCells)
			{
				var indexPath = moreTableView.IndexPathForCell(cell);
				if (indexPath is null)
					continue;

				var sectionIndex = 4 + (int)indexPath.Row;
				if (sectionIndex < 4 || sectionIndex >= viewControllersLength)
					continue;

				var renderer = RendererForViewController(ViewControllers[sectionIndex]);
				if (renderer is null)
					continue;
				retainedCells.Add(cell);
				_nativeMoreRegistrations.Register(
					renderer.ShellSection,
					cell,
					NativeElementRoles.ShellTabOverflow,
					NativeElementDiscriminators.OverflowRow);
				cell.AccessibilityIdentifier = renderer.ShellSection.AutomationId
					?? renderer.ShellSection.CurrentItem?.AutomationId;

#pragma warning disable CA1416, CA1422 // TODO: 'UITableViewCell.TextLabel' is unsupported on: 'ios' 14.0 and later
				if (!renderer.ShellSection.IsEnabled)
				{
					cell.UserInteractionEnabled = false;

					if (_defaultMoreTextLabelTextColor == null)
						_defaultMoreTextLabelTextColor = cell.TextLabel.TextColor;

					cell.TextLabel.TextColor = Color.FromRgb(213, 213, 213).ToPlatform();
				}
				else if (!cell.UserInteractionEnabled)
				{
					cell.UserInteractionEnabled = true;
					cell.TextLabel.TextColor = _defaultMoreTextLabelTextColor;
				}
#pragma warning restore CA1416, CA1422
			}
			_nativeMoreRegistrations.Retain(retainedCells);
		}

		void OnMoreTableScrolled()
		{
			if (_disposed)
				return;

			UpdateMoreCellsEnabled();
		}

		void RegisterVisibleTabViews()
		{
			if (_disconnected)
				return;

			if (!NativeElementDiagnostics.IsRegistrationEnabled)
			{
				if (_nativeVisibleTabRegistrations.HasRegistrations)
					_nativeVisibleTabRegistrations.Clear();
				return;
			}

			if (ShellItem is null)
				return;

			var sections = ShellItemController.GetItems();
			var controls = TabBar.Subviews
				.OfType<UIControl>()
				.OrderBy(control => control.Frame.X)
				.ToList();
			if (TabBar.EffectiveUserInterfaceLayoutDirection == UIUserInterfaceLayoutDirection.RightToLeft)
				controls.Reverse();

			var tabBarItems = TabBar.Items;
			var tabBarItemCount = tabBarItems?.Length ?? 0;
			var viewControllerCount = ViewControllers?.Length ?? 0;
			UITabBarItem moreItem = null;
			var lastItemIsMore = false;
			if (viewControllerCount > tabBarItemCount &&
				tabBarItems?.LastOrDefault() is UITabBarItem lastItem)
			{
				var candidate = MoreNavigationController.TabBarItem;
				lastItemIsMore = candidate is not null &&
					(ReferenceEquals(lastItem, candidate) || lastItem.Handle == candidate.Handle);
				if (lastItemIsMore)
					moreItem = lastItem;
			}

			var canMapRealizedViews = NativeTabBarRegistrationPlanner.TryPlan(
				sections.Count,
				viewControllerCount,
				tabBarItemCount,
				controls.Count,
				lastItemIsMore,
				out var slotCount,
				out var hasMore);
			if (hasMore && moreItem is not null)
			{
				_nativeVisibleTabRegistrations.Register(
					ShellItem,
					moreItem,
					NativeElementRoles.ShellTabOverflow,
					NativeElementDiscriminators.TabBarItem);
			}

			if (!canMapRealizedViews)
			{
				if (hasMore && moreItem is not null)
					_nativeVisibleTabRegistrations.Retain(new[] { moreItem });
				else
					_nativeVisibleTabRegistrations.Clear();
				return;
			}

			var retainedElements = new List<object>(slotCount + 1);
			for (int index = 0; index < slotCount; index++)
			{
				var isMore = hasMore && index == slotCount - 1;
				var control = controls[index];
				retainedElements.Add(control);
				_nativeVisibleTabRegistrations.RegisterExclusive(
					isMore ? (object)ShellItem : sections[index],
					control,
					isMore ? NativeElementRoles.ShellTabOverflow : NativeElementRoles.ShellTab,
					NativeElementDiscriminators.RealizedView);
			}

			if (hasMore && moreItem is not null)
				retainedElements.Add(moreItem);

			_nativeVisibleTabRegistrations.Retain(retainedElements);
		}

		void GoTo(ShellSection shellSection)
		{
			if (shellSection == null || _currentSection == shellSection)
				return;
			var renderer = RendererForShellContent(shellSection);
			if (renderer?.ViewController != SelectedViewController)
				SelectedViewController = renderer.ViewController;
			CurrentRenderer = renderer;

			if (_currentSection != null)
			{
				((IShellSectionController)_currentSection).RemoveDisplayedPageObserver(this);
			}

			_currentSection = shellSection;

			if (_currentSection != null)
			{
				((IShellSectionController)_currentSection).AddDisplayedPageObserver(this, OnDisplayedPageChanged);
			}
		}

		void OnDisplayedPageChanged(Page page)
		{
			if (page == _displayedPage)
				return;

			if (_displayedPage != null)
				_displayedPage.PropertyChanged -= OnDisplayedPagePropertyChanged;

			_displayedPage = page;

			if (_displayedPage != null)
			{
				_displayedPage.PropertyChanged += OnDisplayedPagePropertyChanged;
				UpdateTabBarHidden();
				UpdateLargeTitles();
				UpdateNavBarHidden();
			}

			if (IsViewLoaded)
				UpdateTabSwitchBackground(View, _displayedPage, _tabSwitchBackground);
		}

		[UnconditionalSuppressMessage("Memory", "MEM0003", Justification = "The displayed page PropertyChanged subscription is removed in Disconnect and when the displayed page changes.")]
		void OnDisplayedPagePropertyChanged(object sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName == Shell.TabBarIsVisibleProperty.PropertyName)
				UpdateTabBarHidden();
			else if (IsViewLoaded &&
				(e.PropertyName == VisualElement.BackgroundColorProperty.PropertyName ||
				e.PropertyName == VisualElement.BackgroundProperty.PropertyName ||
				e.PropertyName == VisualElement.OpacityProperty.PropertyName))
				UpdateTabSwitchBackground(View, _displayedPage, _tabSwitchBackground);
		}


		void UpdateLargeTitles()
		{
			var page = _displayedPage;
			if (page is null || !OperatingSystem.IsIOSVersionAtLeast(11))
				return;

			// Shell doesn't have the property PrefersLargeTitles, so we should not update the large titles
			// if users doen't explicitly set the LargeTitleDisplay property on the Page.
			// todo net 11: Add PrefersLargeTitles to Shell and use that here.
			if (!page.IsSet(PlatformConfiguration.iOSSpecific.Page.LargeTitleDisplayProperty))
			{
				return;
			}

			var largeTitleDisplayMode = page.OnThisPlatform().LargeTitleDisplay();

			if (SelectedViewController is UINavigationController navigationController)
			{
				navigationController.NavigationBar.PrefersLargeTitles = largeTitleDisplayMode != LargeTitleDisplayMode.Never;
				var top = navigationController.TopViewController;
				if (top is not null)
				{
					top.NavigationItem.LargeTitleDisplayMode = largeTitleDisplayMode switch
					{
						LargeTitleDisplayMode.Always => UINavigationItemLargeTitleDisplayMode.Always,
						LargeTitleDisplayMode.Automatic => UINavigationItemLargeTitleDisplayMode.Automatic,
						_ => UINavigationItemLargeTitleDisplayMode.Never
					};
				}
			}
		}

		void RemoveRenderer(IShellSectionRenderer renderer)
		{
			if (_sectionRenderers.Remove(renderer.ViewController))
				renderer.ShellSection.PropertyChanged -= OnShellSectionPropertyChanged;

			renderer?.Dispose();

			if (CurrentRenderer == renderer)
				CurrentRenderer = null;
		}

		IShellSectionRenderer RendererForShellContent(ShellSection shellSection)
		{
			// Not Efficient!
			foreach (var item in _sectionRenderers)
			{
				if (item.Value.ShellSection == shellSection)
					return item.Value;
			}
			return null;
		}

		IShellSectionRenderer RendererForViewController(UIViewController viewController)
		{
			// Efficient!
			if (_sectionRenderers.TryGetValue(viewController, out var value))
				return value;
			return null;
		}

		public override void ViewWillLayoutSubviews()
		{
			UpdateTabBarHidden();
			UpdateLargeTitles();
			base.ViewWillLayoutSubviews();
		}

		void UpdateNavBarHidden()
		{
			if (SelectedViewController is UINavigationController navigationController && _displayedPage is not null)
			{
				navigationController.SetNavigationBarHidden(!Shell.GetNavBarIsVisible(_displayedPage), Shell.GetNavBarVisibilityAnimationEnabled(_displayedPage));
			}
		}

		void UpdateTabBarHidden()
		{
			if (ShellItemController == null)
				return;

			if (_displayMode.UsingAdaptiveTabs)
			{
				_displayMode.UpdateVisibility(this, ShellItemController.ShowTabs);
				return;
			}

			if (OperatingSystem.IsMacCatalystVersionAtLeast(18) || OperatingSystem.IsIOSVersionAtLeast(18))
			{
#if MACCATALYST
				if (TabBar != null && TabBar.Hidden != !ShellItemController.ShowTabs)
				{
					// Root Cause: On MacCatalyst 18+, DisableiOS18ToolbarTabs() sets Mode = TabSidebar 
					// which causes iOS to set TabBar.Hidden = true and Alpha = 0 by the system.
					// This is a side effect of TabSidebar mode when there's no sidebar to show.

					// Explicitly set Alpha and Hidden to override this incorrect system behavior.
					TabBar.Alpha = 1.0f;
					TabBar.Hidden = !ShellItemController.ShowTabs;
				}
#endif

				if (TabBarHidden != !ShellItemController.ShowTabs)
					TabBarHidden = !ShellItemController.ShowTabs;

				if (ShellItemController.ShowTabs)
					_displayMode.RestoreDefaultSidebarVisibility(this);
			}
			else
			{
				TabBar.Hidden = !ShellItemController.ShowTabs;
			}
		}
	}
}
