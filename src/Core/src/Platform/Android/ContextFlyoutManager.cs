using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Android.Views;
using Android.Widget;
using AndroidX.Core.View;
using AndroidX.Core.View.Accessibility;
using AMenu = Android.Views.IMenu;
using AMenuItem = Android.Views.IMenuItem;
using AView = Android.Views.View;

namespace Microsoft.Maui.Platform
{
	/// <summary>
	/// Shows the <see cref="IContextFlyoutElement.ContextFlyout"/> of a view as Android's own context menu.
	/// </summary>
	/// <remarks>
	/// The manager never changes how the view handles touches: long presses and secondary clicks are
	/// observed before the window dispatches them (see <see cref="ContextFlyoutTouchTracker"/>), so taps,
	/// selection, scrolling and accessibility focus behave exactly as they do without a context flyout.
	/// Only when the view isn't hosted by a <see cref="MauiAppCompatActivity"/> (for example when embedding)
	/// is a native long-click listener used instead, and only on views that already take taps (like buttons): it
	/// makes the view long-clickable, which would otherwise keep its taps from reaching its parents.
	/// The menu is the window's native context menu, like <see cref="AView.ShowContextMenu()"/> opens: it's built by
	/// the view and its ancestors, and the flyout items are added by a listener on the window's root view that is
	/// only there while the menu is built (see <see cref="ShowNativeContextMenu"/>).
	/// </remarks>
	internal sealed class ContextFlyoutManager
	{
		// Above the ids menus use for their own items and groups (like text menus), so the flyout items get their own
		internal const int FirstMenuId = 1000;

		static readonly List<WeakReference<ContextFlyoutManager>> s_managers = new();
		static readonly ConditionalWeakTable<AView, ContextFlyoutManager> s_managersByView = new();

		// How MAUI's gesture recognizers handle touches on a view
		static readonly ConditionalWeakTable<AView, GestureState> s_gestureStates = new();

		// Views that take long presses over from some of their children, like a reorderable CollectionView its items
		static readonly ConditionalWeakTable<AView, Func<AView, float, float, bool>> s_longPressInterceptors = new();

		// A window reuses its context menu, so it belongs to whichever flyout showed it last, as long as it still has
		// the items that flyout added (a menu the window built for another view without them isn't the flyout's)
		static readonly ConditionalWeakTable<IContextMenu, MenuOwner> s_menuOwners = new();

		// Reused while mapping points, which happens for every touch
		static readonly float[] s_point = new float[2];
		static global::Android.Graphics.Matrix? s_inverse;

		// While looking for the view a touch opens a menu for: where the touch is in each view mapped so far, so views
		// that share ancestors (like the items of a list) map them once. Off-screen views stop at the first ancestor
		// the touch isn't in. Only set during that search, as it's only valid for one point.
		static Dictionary<AView, (bool IsInside, float X, float Y)>? s_mappedViews;
		static Dictionary<AView, (bool IsInside, float X, float Y)>? s_mappedViewsStorage;

		readonly WeakReference<AView> _view;
		WeakReference<IViewHandler> _handler;
		readonly bool _usesLongClickFallback;
		readonly bool _wasLongClickable;
		LongClickListener? _longClickListener;
		AccessibilityDelegateCompatWrapper? _accessibilityDelegate;

		IContextMenu? _menu;
		List<ISubMenu>? _subMenus;
		NativeMenuScope? _pendingNativeMenu;
		(float X, float Y)? _menuPosition;

		ContextFlyoutManager(IViewHandler handler, AView view)
		{
			_view = new WeakReference<AView>(view);
			_handler = new WeakReference<IViewHandler>(handler);

			// Accessibility services can't long press: expose the menu through the standard long-click action.
			// Without a delegate AndroidX would install a plain one, which stops MAUI from adding its own
			// (e.g. for tap gestures), so start from MAUI's wrapper that other delegates can wrap.
			if (ViewCompat.GetAccessibilityDelegate(view) is null)
			{
				_accessibilityDelegate = new AccessibilityDelegateCompatWrapper(null);
				ViewCompat.SetAccessibilityDelegate(view, _accessibilityDelegate);
			}

			ViewCompat.ReplaceAccessibilityAction(view, AccessibilityNodeInfoCompat.AccessibilityActionCompat.ActionLongClick!, (string?)null, new AccessibilityCommand(this));

			if (!(UseTouchTrackerOverride ?? view.Context?.GetActivity() is MauiAppCompatActivity))
			{
				_usesLongClickFallback = true;
				_wasLongClickable = view.LongClickable;

				// A view that already handles long press (e.g. text selection) keeps doing so. A view that doesn't take
				// taps lets them through to its parents (like a tap gesture on a parent), which being long-clickable
				// would stop, so it only gets the menu through accessibility.
				if (!_wasLongClickable && view.Clickable)
				{
					_longClickListener = new LongClickListener(this);
					view.SetOnLongClickListener(_longClickListener);
				}
			}
		}

		internal static bool HasAny => s_managers.Count > 0;

		// Lets device tests, whose activity isn't a MauiAppCompatActivity, choose the touch mechanism
		internal static bool? UseTouchTrackerOverride { get; set; }

		internal bool UsesLongClickFallback => _usesLongClickFallback;

		/// <summary>The context menu this flyout opened, until it's dismissed or another one opens in its window.</summary>
		internal IContextMenu? Menu => IsShowing(this, _menu) ? _menu : null;

		/// <summary>Where the menu was asked to open, relative to the view; <see langword="null"/> when Android chose (a dialog, or a native long click).</summary>
		internal (float X, float Y)? MenuPosition => _menuPosition;

		internal static ContextFlyoutManager? Get(AView view) =>
			s_managersByView.TryGetValue(view, out var manager) ? manager : null;

		internal static ContextFlyoutManager? GetNativeLongClickManager(AView view) =>
			view.LongClickable && Get(view) is { _longClickListener: not null } manager ? manager : null;

		/// <summary>
		/// The context flyout of the element the view belongs to: its own, or the one of the view it wraps.
		/// </summary>
		/// <remarks>
		/// A view with a clip or shadow is wrapped in a container (<see cref="WrapperView"/>), which is what takes
		/// the element's gestures and focus, while the flyout is on the wrapped view.
		/// </remarks>
		static ContextFlyoutManager? FindForElement(AView view)
		{
			if (Get(view) is { } manager)
				return manager;

			return view is WrapperView { ChildCount: > 0 } wrapper && wrapper.GetChildAt(0) is AView content ? Get(content) : null;
		}

		// The container that wraps the view (for a clip or shadow), which takes the element's gestures
		static WrapperView? GetContainer(AView view) =>
			view.Parent is WrapperView wrapper && wrapper.ChildCount > 0 && wrapper.GetChildAt(0) == view ? wrapper : null;

		internal static void Attach(IViewHandler handler, AView view)
		{
			if (s_managersByView.TryGetValue(view, out var existing))
			{
				existing._handler = new WeakReference<IViewHandler>(handler);
				return;
			}

			var manager = new ContextFlyoutManager(handler, view);
			s_managersByView.Add(view, manager);
			s_managers.Add(new WeakReference<ContextFlyoutManager>(manager));

			// The view (or one of its children) may already have focus
			ContextFlyoutKeyTracker.Refresh(view);
			ContextFlyoutTextMenus.Prepare(view);
		}

		internal static void Detach(AView view)
		{
			if (!s_managersByView.TryGetValue(view, out var manager))
				return;

			s_managersByView.Remove(view);

			for (int i = s_managers.Count - 1; i >= 0; i--)
			{
				if (!s_managers[i].TryGetTarget(out var m) || m == manager)
					s_managers.RemoveAt(i);
			}

			manager.Dismiss();

			if (!view.IsAlive())
				return;

			ViewCompat.RemoveAccessibilityAction(view, AccessibilityNodeInfoCompat.ActionLongClick);

			if (manager._accessibilityDelegate is not null && ViewCompat.GetAccessibilityDelegate(view) == manager._accessibilityDelegate)
				ViewCompat.SetAccessibilityDelegate(view, null);

			if (manager._longClickListener is not null)
			{
				// SetOnLongClickListener makes the view long-clickable, so restore the original value afterwards
				view.SetOnLongClickListener(null);
				view.LongClickable = manager._wasLongClickable;
				manager._longClickListener?.Dispose();
				manager._longClickListener = null;
			}

			if (RuntimeFeature.AreMobileContextFlyoutsEnabled)
				ContextFlyoutKeyTracker.Refresh(view);
		}

		/// <summary>
		/// Finds the view whose context flyout should open for a touch at the given window coordinates.
		/// </summary>
		internal static ContextFlyoutManager? FindTarget(AView root, float x, float y)
		{
			var mapped = s_mappedViewsStorage ??= new Dictionary<AView, (bool, float, float)>(ReferenceEqualityComparer.Instance);
			s_mappedViews = mapped;
			try
			{
				return FindTargetCore(root, x, y);
			}
			finally
			{
				s_mappedViews = null;

				// Don't keep the views alive
				mapped.Clear();
			}
		}

		static ContextFlyoutManager? FindTargetCore(AView root, float x, float y)
		{
			ContextFlyoutManager? best = null;
			AView? bestView = null;

			for (int i = s_managers.Count - 1; i >= 0; i--)
			{
				if (!s_managers[i].TryGetTarget(out var manager) || !manager._view.TryGetTarget(out var view) || !view.IsAlive())
				{
					s_managers.RemoveAt(i);
					continue;
				}

				// Cheap checks first: this runs for every touch, for every view with a flyout
				if (manager._usesLongClickFallback || !manager.CanShow() || !view.Enabled || !view.IsShown)
					continue;

				if (!TryMapToLocal(root, view, x, y, out _, out _))
					continue;

				// Something interactive drawn on top of the view receives this touch instead
				if (IsOccluded(root, view, x, y))
					continue;

				// The innermost view wins, like routed context requests on other platforms; otherwise the
				// one drawn on top, which is the first view Android offers the touch to
				if (bestView is null || IsDescendantOf(view, bestView) || (!IsDescendantOf(bestView, view) && IsDrawnAbove(view, bestView)))
				{
					best = manager;
					bestView = view;
				}
			}

			return best;
		}

		/// <summary>
		/// Finds the context flyout that holding a confirm key (Enter, D-pad center, ...) opens for the focused
		/// view, following native long clicks: the focused view must be clickable (or have a context menu, which
		/// natively makes it long-clickable, or gesture recognizers that take its input), its own long-click handler
		/// comes first, and otherwise the menu of the view or of the closest ancestor with one opens.
		/// </summary>
		internal static ContextFlyoutManager? FindForFocusedView(AView? focused)
		{
			// Text inputs use the confirm keys themselves (new line, IME action); pickers and the like don't
			if (!HasAny || focused is null || focused is EditText { KeyListener: not null } || ContextFlyoutTextMenus.IsTextView(focused) ||
				!focused.Enabled)
				return null;

			var own = FindForElement(focused);
			if (!(ReceivesTouches(focused) || own is not null) || HasLongPressHandler(focused, own))
				return null;

			// A flyout that can't open (no items, a disabled view) doesn't hide the one of an ancestor
			for (var current = focused; current is not null; current = current.Parent as AView)
			{
				if (FindForElement(current) is { } manager && manager.CanShow())
					return manager;
			}

			return null;
		}

		/// <summary>
		/// Whether the view or one of its ancestors has a context flyout, whether or not it can open right now.
		/// </summary>
		internal static bool HasFlyoutFor([NotNullWhen(true)] AView? view)
		{
			if (!HasAny)
				return false;

			for (var current = view; current is not null; current = current.Parent as AView)
			{
				if (FindForElement(current) is not null)
					return true;
			}

			return false;
		}

		/// <summary>
		/// Shows the menu where a key long press on the given view opens it: at the view's center, like native.
		/// </summary>
		internal bool ShowForKey(AView focused)
		{
			var location = new int[2];
			focused.GetLocationInWindow(location);
			return Show(location[0] + focused.Width / 2f, location[1] + focused.Height / 2f);
		}

		/// <summary>
		/// Tells context flyouts how MAUI's gesture recognizers handle touches on a view.
		/// </summary>
		/// <param name="view">The platform view the gesture recognizers are attached to.</param>
		/// <param name="consumesTouches">Whether the view receives touches, so its children's views don't get them.</param>
		/// <param name="handlesLongPress">Whether the view does something on a long press (long-press or drag gestures).</param>
		/// <param name="cancelLongPress">Cancels a pending long press when a context menu takes the press over.</param>
		internal static void SetGestureState(AView view, bool consumesTouches, bool handlesLongPress, Action<MotionEvent>? cancelLongPress)
		{
			if (consumesTouches || handlesLongPress)
				s_gestureStates.AddOrUpdate(view, new GestureState(consumesTouches, handlesLongPress, cancelLongPress));
			else
				s_gestureStates.Remove(view);
		}

		/// <summary>
		/// Marks a view that takes long presses over from its children, like a reorderable CollectionView.
		/// </summary>
		/// <param name="view">The view that handles the long press.</param>
		/// <param name="interceptsAt">Whether a long press is taken over, like on a reorderable item but not on a header.
		/// It gets the descendant the press goes to (or the view itself, when no descendant takes it) and where the
		/// press is, relative to the view; <see langword="null"/> to stop intercepting.</param>
		internal static void SetInterceptsLongPress(AView view, Func<AView, float, float, bool>? interceptsAt)
		{
			if (interceptsAt is not null)
				s_longPressInterceptors.AddOrUpdate(view, interceptsAt);
			else
				s_longPressInterceptors.Remove(view);
		}

		/// <summary>
		/// Whether a long press at the given point does something else instead of opening the context flyout.
		/// </summary>
		/// <remarks>
		/// This follows how Android handles long presses: they go to the innermost view under the finger that
		/// receives touches. If that view handles long presses itself (a long-press or drag gesture, or a
		/// long-click listener), that wins. Otherwise the context menu of that view or of its closest ancestor
		/// with one opens, which comes before built-in behavior like text selection and tooltips.
		/// A reorderable CollectionView keeps reordering its items on long press.
		/// </remarks>
		internal bool DefersLongPress(AView root, float x, float y)
		{
			if (!_view.TryGetTarget(out var view) || !view.IsAlive())
				return true;

			var target = FindTouchTarget(view, root, x, y);

			// Reordering a collection the press is in, whether the menu is on an item, the collection or around it
			for (var current = target; current is not null; current = current.Parent as AView)
			{
				if (s_longPressInterceptors.TryGetValue(current, out var interceptsAt) &&
					TryMapToLocal(root, current, x, y, out var localX, out var localY) && interceptsAt(target, localX, localY))
					return true;
			}

			// A disabled view still receives the touch, but nothing happens on a long press
			if (target != view && !target.Enabled)
				return true;

			// Text keeps selecting text on long press; its toolbars show the flyout items instead
			if (ContextFlyoutTextMenus.IsText(target))
			{
				ContextFlyoutTextMenus.Prepare(target);
				return true;
			}

			if (HasLongPressHandler(target, Get(target)))
				return true;

			return target == view && ContainerHandlesLongPress(view);
		}

		// When the view itself doesn't take the press, it goes on to the container that wraps the view (for a clip or
		// shadow), where the element's own gestures are. A view that takes it (like a button) keeps it from them.
		static bool ContainerHandlesLongPress(AView view) =>
			!ReceivesTouches(view) && GetContainer(view) is AView container && HasLongPressHandler(container, null);

		/// <summary>
		/// The view that receives a touch at the given point in the view with this flyout.
		/// </summary>
		internal AView? FindTouchTarget(AView root, float x, float y) =>
			_view.TryGetTarget(out var view) && view.IsAlive() ? FindTouchTarget(view, root, x, y) : null;

		static AView FindTouchTarget(AView view, AView root, float x, float y) =>
			view is ViewGroup group ? FindTouchTargetAt(root, group, x, y) ?? view : view;

		// Text keeps its own long click (selecting text); its menus show the flyout items instead.
		bool DefersLongPress(bool isAccessibilityAction = false) =>
			!_view.TryGetTarget(out var view) || !view.IsAlive() || HasLongPressHandler(view, this) ||
			ContextFlyoutTextMenus.IsText(view) || (!isAccessibilityAction && ContainerHandlesLongPress(view));

		// Android opens the context menu right after the long-click listener, so the items are added until then
		void PrepareNativeLongClick()
		{
			if (!_view.TryGetTarget(out var view) || !view.IsAlive() || !_handler.TryGetTarget(out var handler) ||
				!TryGetFlyout(handler, out _) || NativeMenuScope.Create(view, CollectFlyouts(view)) is not NativeMenuScope scope)
				return;

			_pendingNativeMenu?.Dispose();
			_pendingNativeMenu = scope;

			var posted = view.Post(() =>
			{
				// Dismissed, detached or replaced in the meantime: that already closed the menu
				if (_pendingNativeMenu != scope)
				{
					scope.Dispose();
					return;
				}

				_pendingNativeMenu = null;
				SetMenu(scope.Menu, scope.SubMenus, scope.Marker, null);
				scope.Dispose();
			});

			if (!posted)
			{
				_pendingNativeMenu = null;
				scope.Dispose();
			}
		}

		// The innermost view under the point that receives touches, like ViewGroup dispatches them
		static AView? FindTouchTargetAt(AView root, ViewGroup group, float x, float y)
		{
			foreach (var child in GetChildrenInTouchOrder(group))
			{
				if (child.Visibility != ViewStates.Visible || !TryMapToLocal(root, child, x, y, out _, out _))
					continue;

				if (child is ViewGroup childGroup && FindTouchTargetAt(root, childGroup, x, y) is AView target)
					return target;

				// A view that takes long presses over (like a reorderable CollectionView) gets the touch too, also when
				// its items don't
				if (ReceivesTouches(child) || s_longPressInterceptors.TryGetValue(child, out _))
					return child;
			}

			return null;
		}

		// Like ViewGroup.buildOrderedChildList: higher Z first, then the ones added later
		static List<AView> GetChildrenInTouchOrder(ViewGroup group)
		{
			var count = group.ChildCount;
			var children = new List<AView>(count);
			List<float>? zs = null;

			for (int i = count - 1; i >= 0; i--)
			{
				if (group.GetChildAt(i) is not AView child)
					continue;

				var z = ViewCompat.GetZ(child);
				if (z != 0 && zs is null)
				{
					zs = new List<float>(count);
					for (int j = 0; j < children.Count; j++)
						zs.Add(0);
				}

				children.Add(child);
				zs?.Add(z);
			}

			if (zs is null)
				return children;

			// Stable: children with the same Z keep the later ones first
			var order = new int[children.Count];
			for (int i = 0; i < order.Length; i++)
				order[i] = i;

			Array.Sort(order, (a, b) =>
			{
				var byZ = zs[b].CompareTo(zs[a]);
				return byZ != 0 ? byZ : a.CompareTo(b);
			});

			var ordered = new List<AView>(order.Length);
			foreach (var index in order)
				ordered.Add(children[index]);

			return ordered;
		}

		// A context flyout doesn't make its view take touches: one that can't show (disabled, no items) lets them through
		static bool ReceivesTouches(AView view) =>
			view.Clickable || view.LongClickable ||
			(s_gestureStates.TryGetValue(view, out var state) && state.ConsumesTouches);

		static bool HasLongPressHandler(AView view, ContextFlyoutManager? manager)
		{
			if (s_gestureStates.TryGetValue(view, out var state) && state.HandlesLongPress)
				return true;

			// The long-click fallback of a context flyout is its own listener
			if (manager?._longClickListener is not null)
				return false;

			if (OperatingSystem.IsAndroidVersionAtLeast(30))
				return view.HasOnLongClickListeners;

			// Before Android 11 listeners can't be queried: text inputs, selectable text and tooltips are
			// long-clickable by themselves
			return view.Enabled && view.LongClickable && view is not EditText && view is not TextView { IsTextSelectable: true } &&
				!(OperatingSystem.IsAndroidVersionAtLeast(26) && view.TooltipTextFormatted is not null);
		}

		sealed record GestureState(bool ConsumesTouches, bool HandlesLongPress, Action<MotionEvent>? CancelLongPress);

		/// <summary>
		/// Cancels the pending long presses of gesture recognizers on the views under the point.
		/// </summary>
		internal static void CancelLongPresses(AView root, float x, float y, MotionEvent cancel)
		{
			if (root is ViewGroup group)
				CancelLongPresses(root, group, x, y, cancel);
		}

		static void CancelLongPresses(AView root, ViewGroup group, float x, float y, MotionEvent cancel)
		{
			for (int i = group.ChildCount - 1; i >= 0; i--)
			{
				if (group.GetChildAt(i) is not AView child || !TryMapToLocal(root, child, x, y, out _, out _))
					continue;

				if (s_gestureStates.TryGetValue(child, out var state))
					state.CancelLongPress?.Invoke(cancel);

				if (child is ViewGroup childGroup)
					CancelLongPresses(root, childGroup, x, y, cancel);
			}
		}

		internal void PerformHapticFeedback()
		{
			if (_view.TryGetTarget(out var view) && view.IsAlive())
				view.PerformHapticFeedback(FeedbackConstants.LongPress);
		}

		/// <summary>
		/// Builds the menu from the current state of the flyout and opens it, as Android's own context menu.
		/// </summary>
		/// <param name="windowX">Where the menu opens, in window coordinates, like native context menus that open
		/// where the view was pressed. Without a position the menu opens as a dialog, like native context menus that
		/// aren't opened by a touch (for example by an accessibility service).</param>
		/// <param name="windowY">See <paramref name="windowX"/>.</param>
		/// <returns><see langword="true"/> when the request to open a menu was handled.</returns>
		internal bool Show(float? windowX = null, float? windowY = null)
		{
			if (!_view.TryGetTarget(out var view) || !view.IsAlive() || !view.IsAttachedToWindow || !view.IsShown)
				return false;

			if (!_handler.TryGetTarget(out var handler) || !TryGetFlyout(handler, out _))
				return false;

			(float X, float Y)? position = null;
			if (windowX is float x && windowY is float y && view.RootView is AView root)
			{
				if (!TryMapToLocal(root, view, x, y, out var localX, out var localY))
				{
					var location = new int[2];
					view.GetLocationInWindow(location);
					localX = x - location[0];
					localY = y - location[1];
				}

				position = (localX, localY);
			}

			// Like native context menus, the menus of the view's ancestors are added after its own
			if (!ShowNativeContextMenuCore(view, position, CollectFlyouts(view), out var menu, out var subMenus, out var marker))
				return false;

			SetMenu(menu, subMenus, marker, position);
			return true;
		}

		void SetMenu(IContextMenu? menu, List<ISubMenu>? subMenus, AMenuItem? marker, (float X, float Y)? position)
		{
			if (menu is null || marker is null)
			{
				menu = null;
				marker = null;
			}

			_menu = menu;
			_subMenus = menu is null ? null : subMenus;
			_menuPosition = menu is null ? null : position;

			if (menu is not null)
				s_menuOwners.AddOrUpdate(menu, new MenuOwner(new WeakReference<ContextFlyoutManager>(this), marker!));
		}

		// The window rebuilds its context menu for every view that opens one, also for views without a flyout, which
		// doesn't involve the flyouts: a menu without the items this flyout added belongs to someone else
		static bool IsShowing(ContextFlyoutManager manager, IContextMenu? menu) =>
			menu is not null && menu.IsAlive() && s_menuOwners.TryGetValue(menu, out var owner) &&
			owner.Manager.TryGetTarget(out var current) && current == manager &&
			owner.Marker.IsAlive() && menu.FindItem(owner.Marker.ItemId) is AMenuItem item && item.Equals(owner.Marker);

		sealed record MenuOwner(WeakReference<ContextFlyoutManager> Manager, AMenuItem Marker);

		/// <summary>
		/// Opens the window's native context menu for a view, like <see cref="AView.ShowContextMenu()"/> does, with the
		/// items of the given flyouts.
		/// </summary>
		/// <remarks>
		/// Native context menus are built by the view and then its ancestors, up to the window's root view, so a
		/// listener there adds the items after the ones of the view and its ancestors (like the actions of text).
		/// It's only there while the menu is built. The root is the window's own decor view: apps don't register
		/// context menus on it, as that would make the whole window long-clickable, so no listener of the app is
		/// replaced.
		/// </remarks>
		/// <param name="view">The view the menu is for.</param>
		/// <param name="position">Where the menu opens, relative to the view. Without one it opens as a dialog.</param>
		/// <param name="flyouts">The flyouts whose items are added.</param>
		/// <param name="menu">The menu, when the flyout items were added to it.</param>
		/// <returns><see langword="true"/> when the request was handled: a menu opened, or an ancestor handled it
		/// instead (like a ListView, which runs its long-click listener first).</returns>
		internal static bool ShowNativeContextMenu(AView view, (float X, float Y)? position, IReadOnlyList<IMenuFlyout> flyouts, out IContextMenu? menu) =>
			ShowNativeContextMenuCore(view, position, flyouts, out menu, out _, out _);

		static bool ShowNativeContextMenuCore(AView view, (float X, float Y)? position, IReadOnlyList<IMenuFlyout> flyouts, out IContextMenu? menu,
			out List<ISubMenu>? subMenus, out AMenuItem? marker)
		{
			menu = null;
			subMenus = null;
			marker = null;

			if (flyouts.Count == 0 || NativeMenuScope.Create(view, flyouts) is not NativeMenuScope scope)
				return false;

			using (scope)
			{
				var shown = position is (float x, float y) && OperatingSystem.IsAndroidVersionAtLeast(24)
					? view.ShowContextMenu(x, y)
					: view.ShowContextMenu();

				menu = shown ? scope.Menu : null;
				subMenus = menu is null ? null : scope.SubMenus;
				marker = menu is null ? null : scope.Marker;
				return shown;
			}
		}

		/// <summary>
		/// Adds the flyout items to the context menus the window builds while the scope is open.
		/// </summary>
		sealed class NativeMenuScope : IDisposable
		{
			readonly AView _root;
			readonly bool _wasLongClickable;
			ContextMenuListener? _listener;

			NativeMenuScope(AView root, ContextMenuListener listener)
			{
				_root = root;
				_wasLongClickable = root.LongClickable;
				_listener = listener;
				root.SetOnCreateContextMenuListener(listener);
			}

			public IContextMenu? Menu => _listener?.Menu;

			public AMenuItem? Marker => _listener?.Marker;

			public List<ISubMenu>? SubMenus => _listener?.SubMenus;

			public static NativeMenuScope? Create(AView view, IReadOnlyList<IMenuFlyout> flyouts) =>
				view.RootView is AView root ? new NativeMenuScope(root, new ContextMenuListener(flyouts)) : null;

			public void Dispose()
			{
				if (_listener is null)
					return;

				// Setting a listener makes the view long-clickable
				if (_root.IsAlive())
				{
					_root.SetOnCreateContextMenuListener(null);
					_root.LongClickable = _wasLongClickable;
				}

				_listener.Dispose();
				_listener = null;
			}
		}

		sealed class ContextMenuListener : Java.Lang.Object, AView.IOnCreateContextMenuListener
		{
			readonly IReadOnlyList<IMenuFlyout> _flyouts;

			public ContextMenuListener(IReadOnlyList<IMenuFlyout> flyouts) =>
				_flyouts = flyouts;

			public IContextMenu? Menu { get; private set; }

			/// <summary>The first item added, which tells whether the menu still has the items of this flyout.</summary>
			public AMenuItem? Marker { get; private set; }

			// On phones an open sub menu is a popup of its own, which closing the menu doesn't close
			public List<ISubMenu> SubMenus { get; } = new();

			public void OnCreateContextMenu(IContextMenu? menu, AView? v, IContextMenuContextMenuInfo? menuInfo)
			{
				if (menu is null)
					return;

				// The window reuses its context menu: whoever showed it before doesn't own this one. Show() sets the
				// new owner; text menus have none, so dismissing another flyout doesn't close them.
				s_menuOwners.Remove(menu);

				var writer = new MenuWriter((menuItem, element) => menuItem.SetOnMenuItemClickListener(new ItemClickListener(element)), SubMenus)
				{
					FirstGroupId = FirstMenuId,
					FirstItemId = FirstMenuId,
				};

				// The view and its ancestors added their items first: the flyout items get ids of their own
				writer.AvoidIdsOf(menu);
				writer.Write(menu, _flyouts);
				MenuCompat.SetGroupDividerEnabled(menu, true);
				Menu = menu;
				Marker = writer.FirstItem;
			}
		}

		sealed class ItemClickListener : Java.Lang.Object, IMenuItemOnMenuItemClickListener
		{
			// The window keeps its last context menu, which mustn't keep the flyout alive
			readonly WeakReference<IMenuElement> _element;

			public ItemClickListener(IMenuElement element) =>
				_element = new WeakReference<IMenuElement>(element);

			public bool OnMenuItemClick(AMenuItem item)
			{
				// MenuItem.Clicked is raised even when disabled, so check the current state first
				if (_element.TryGetTarget(out var element) && element.IsEnabled)
					element.Clicked();

				return true;
			}
		}

		/// <summary>
		/// The context flyouts that apply to a view, like the context menu Android builds for it: the flyout of the
		/// view itself, followed by the ones of its ancestors. Flyouts that can't show (disabled or input transparent
		/// views, no items) are left out, and a flyout shared by several of them is added once.
		/// </summary>
		internal static List<IMenuFlyout> CollectFlyouts(AView? view)
		{
			var flyouts = new List<IMenuFlyout>();

			for (var current = view; current is not null; current = current.Parent as AView)
			{
				if (FindForElement(current) is not ContextFlyoutManager manager || !manager._handler.TryGetTarget(out var handler) ||
					!TryGetFlyout(handler, out var flyout) || flyouts.Contains(flyout))
					continue;

				flyouts.Add(flyout);
			}

			return flyouts;
		}

		/// <summary>
		/// Adds the items of context flyouts to a native menu. Separators start a new group, which Android draws a
		/// divider for; the menus of ancestors continue the list, like native context menus.
		/// </summary>
		internal sealed class MenuWriter
		{
			readonly Action<AMenuItem, IMenuElement> _onItem;
			readonly List<ISubMenu>? _subMenus;

			public MenuWriter(Action<AMenuItem, IMenuElement> onItem, List<ISubMenu>? subMenus = null)
			{
				_onItem = onItem;
				_subMenus = subMenus;
			}

			/// <summary>The first group id; menus that already have groups (like text menus) start after theirs.</summary>
			public int FirstGroupId { get; init; } = 1;

			/// <summary>The first item id; menus that already have items use ids that don't collide with theirs.</summary>
			public int FirstItemId
			{
				get => _nextItemId;
				init => _nextItemId = value;
			}

			internal int NextItemId => _nextItemId;

			internal Func<IMenuElement, int?>? ReuseItemId { get; init; }

			/// <summary>The order of the items, which Android sorts menus by.</summary>
			public int Order { get; init; } = AMenu.None;

			/// <summary>The items that were added to the menu itself, not to a sub menu.</summary>
			public List<AMenuItem> RootItems { get; } = new();

			/// <summary>The first item that was added to the menu itself.</summary>
			public AMenuItem? FirstItem => RootItems.Count > 0 ? RootItems[0] : null;

			int _nextItemId = 1;
			int _nextGroupId;
			HashSet<int>? _usedItemIds;
			HashSet<int>? _usedGroupIds;

			/// <summary>
			/// Gives the flyout items ids that the items already in the menu (like the ones an app added) don't use, so
			/// they can be told apart.
			/// </summary>
			/// <remarks>
			/// The items of sub menus count too: looking an item up by id searches them as well.
			/// </remarks>
			public void AvoidIdsOf(AMenu menu, Action<AMenuItem>? onExistingItem = null)
			{
				var count = menu.Size();
				if (count == 0)
					return;

				_usedItemIds ??= new HashSet<int>();
				_usedGroupIds ??= new HashSet<int>();

				for (int i = 0; i < count; i++)
				{
					if (menu.GetItem(i) is not AMenuItem item)
						continue;

					_usedItemIds.Add(item.ItemId);
					_usedGroupIds.Add(item.GroupId);
					onExistingItem?.Invoke(item);

					if (item.HasSubMenu && item.SubMenu is AMenu subMenu)
						AvoidIdsOf(subMenu, onExistingItem);
				}
			}

			public void Write(AMenu menu, IReadOnlyList<IMenuFlyout> flyouts)
			{
				if (flyouts.Count == 0)
					return;

				var groupId = NewGroup();
				foreach (var flyout in flyouts)
					groupId = Write(menu, flyout, groupId, isRoot: true);
			}

			int NewGroup()
			{
				var groupId = Math.Max(FirstGroupId, _nextGroupId);
				while (_usedGroupIds?.Contains(groupId) == true)
					groupId++;

				_nextGroupId = groupId + 1;
				return groupId;
			}

			int GetItemId(IMenuElement element)
			{
				if (element is not IMenuFlyoutSubItem && ReuseItemId?.Invoke(element) is int reusedId &&
					_usedItemIds?.Contains(reusedId) != true)
					return reusedId;

				var itemId = _nextItemId;
				while (_usedItemIds?.Contains(itemId) == true)
					itemId++;

				_nextItemId = itemId + 1;
				return itemId;
			}

			int Write(AMenu menu, IList<IMenuElement> items, int groupId, bool isRoot)
			{
				for (int i = 0; i < items.Count; i++)
				{
					var item = items[i];

					// Android draws a divider where the group changes
					if (item is IMenuFlyoutSeparator)
					{
						groupId = NewGroup();
						continue;
					}

					var itemId = GetItemId(item);
					var title = item.Text ?? string.Empty;
					AMenuItem? menuItem;

					if (item is IMenuFlyoutSubItem subItem)
					{
						var subMenu = menu.AddSubMenu(groupId, itemId, Order, title);
						if (subMenu is null)
							continue;

						menuItem = subMenu.Item;
						if (isRoot && menuItem is not null)
							RootItems.Add(menuItem);

						_subMenus?.Add(subMenu);
						Write(subMenu, subItem, NewGroup(), isRoot: false);
						MenuCompat.SetGroupDividerEnabled(subMenu, true);
					}
					else
					{
						menuItem = menu.Add(groupId, itemId, Order, title);
						if (menuItem is not null)
						{
							if (isRoot)
								RootItems.Add(menuItem);

							_onItem(menuItem, item);
						}
					}

					if (menuItem is null)
						continue;

					// Like native context menus, items have no icons
					menuItem.SetEnabled(item.IsEnabled);
				}

				return groupId;
			}
		}

		bool CanShow() =>
			_handler.TryGetTarget(out var handler) && TryGetFlyout(handler, out _);

		// Disabled or input transparent views don't receive input, so they don't open a context menu either
		static bool TryGetFlyout(IViewHandler handler, [NotNullWhen(true)] out IMenuFlyout? flyout)
		{
			flyout = null;

			if (handler.VirtualView is not IView { IsEnabled: true, InputTransparent: false } virtualView ||
				virtualView is not IContextFlyoutElement { ContextFlyout: IMenuFlyout menuFlyout } || !HasItems(menuFlyout))
				return false;

			flyout = menuFlyout;
			return true;
		}

		internal void Dismiss()
		{
			// A native long click builds the menu right away, but it's only adopted once Android is done with it
			if (_pendingNativeMenu is { } pending)
			{
				_pendingNativeMenu = null;
				var pendingMenu = pending.Menu;
				var pendingSubMenus = pending.SubMenus;
				pending.Dispose();

				if (pendingMenu is not null)
					Close(pendingMenu, pendingSubMenus);
			}

			var menu = _menu;
			var subMenus = _subMenus;
			var wasShowing = IsShowing(this, menu);
			_menu = null;
			_subMenus = null;
			_menuPosition = null;

			if (!wasShowing)
				return;

			s_menuOwners.Remove(menu!);
			Close(menu!, subMenus);
		}

		static void Close(IContextMenu menu, List<ISubMenu>? subMenus)
		{
			// On phones an open sub menu replaced the menu with a popup of its own, so it's closed separately
			if (subMenus is not null)
			{
				foreach (var subMenu in subMenus)
				{
					if (subMenu.IsAlive())
						subMenu.Close();
				}
			}

			if (menu.IsAlive())
				menu.Close();
		}

		static bool HasItems(IMenuFlyout flyout)
		{
			for (int i = 0; i < flyout.Count; i++)
			{
				if (flyout[i] is not IMenuFlyoutSeparator)
					return true;
			}

			return false;
		}

		internal static bool TryMapToLocal(AView root, AView view, float x, float y, out float localX, out float localY)
		{
			localX = x;
			localY = y;

			if (x < 0 || y < 0 || x >= root.Width || y >= root.Height)
				return false;

			return MapFromRoot(root, view, ref localX, ref localY);
		}

		// Mirrors how ViewGroup dispatches touches: the point must be inside every view along the way.
		// Recursing from the view up to the root maps the point from the root down without allocating.
		static bool MapFromRoot(AView root, AView view, ref float x, ref float y)
		{
			if (view == root)
				return true;

			var mapped = s_mappedViews;
			if (mapped is not null && mapped.TryGetValue(view, out var known))
			{
				(x, y) = (known.X, known.Y);
				return known.IsInside;
			}

			var isInside = MapFromParent(root, view, ref x, ref y);
			mapped?.Add(view, (isInside, x, y));
			return isInside;
		}

		static bool MapFromParent(AView root, AView view, ref float x, ref float y)
		{
			// Views outside the root (another window, or detached) aren't reached
			if (view.Parent is not AView parent || !MapFromRoot(root, parent, ref x, ref y))
				return false;

			x += parent.ScrollX - view.Left;
			y += parent.ScrollY - view.Top;

			var matrix = view.Matrix;
			if (matrix is not null && !matrix.IsIdentity)
			{
				var inverse = s_inverse ??= new global::Android.Graphics.Matrix();
				if (!matrix.Invert(inverse))
					return false;

				s_point[0] = x;
				s_point[1] = y;
				inverse.MapPoints(s_point);
				x = s_point[0];
				y = s_point[1];
			}

			if (view.Visibility != ViewStates.Visible || x < 0 || y < 0 || x >= view.Width || y >= view.Height)
				return false;

			// Input transparent wrappers don't pass touches on to their content
			return view is not WrapperView { InputTransparent: true };
		}

		static bool IsDescendantOf(AView view, AView ancestor)
		{
			for (var parent = view.Parent; parent is not null; parent = parent.Parent)
			{
				if (parent == ancestor)
					return true;
			}

			return false;
		}

		static bool IsDrawnAbove(AView view, AView other)
		{
			// Compare the two branches below the closest common ancestor, like ViewGroup orders touch targets
			for (AView child = view; child.Parent is ViewGroup parent; child = parent)
			{
				for (AView otherChild = other; otherChild.Parent is ViewGroup otherParent; otherChild = otherParent)
				{
					if (otherParent != parent)
						continue;

					var z = ViewCompat.GetZ(child);
					var otherZ = ViewCompat.GetZ(otherChild);
					return z != otherZ ? z > otherZ : parent.IndexOfChild(child) > parent.IndexOfChild(otherChild);
				}
			}

			return false;
		}

		static bool IsOccluded(AView root, AView target, float x, float y)
		{
			for (AView child = target; child != root && child.Parent is ViewGroup parent; child = parent)
			{
				var index = parent.IndexOfChild(child);
				var z = ViewCompat.GetZ(child);

				for (int i = 0; i < parent.ChildCount; i++)
				{
					if (i == index || parent.GetChildAt(i) is not AView sibling || sibling.Visibility != ViewStates.Visible)
						continue;

					// Siblings drawn above this branch: higher Z, or same Z and added later
					var siblingZ = ViewCompat.GetZ(sibling);
					if (siblingZ < z || (siblingZ == z && i < index))
						continue;

					if (ReceivesTouchesAt(root, sibling, x, y))
						return true;
				}
			}

			return false;
		}

		static bool ReceivesTouchesAt(AView root, AView view, float x, float y)
		{
			if (view.Visibility != ViewStates.Visible || !TryMapToLocal(root, view, x, y, out _, out _))
				return false;

			if (ReceivesTouches(view))
				return true;

			if (view is ViewGroup group)
			{
				for (int i = group.ChildCount - 1; i >= 0; i--)
				{
					if (group.GetChildAt(i) is AView child && ReceivesTouchesAt(root, child, x, y))
						return true;
				}
			}

			return false;
		}

		sealed class LongClickListener : Java.Lang.Object, AView.IOnLongClickListener
		{
			readonly WeakReference<ContextFlyoutManager> _manager;

			public LongClickListener(ContextFlyoutManager manager) =>
				_manager = new WeakReference<ContextFlyoutManager>(manager);

			// Not handling the long click lets Android open the context menu where the view was pressed, like it does
			// for views with a native context menu; the flyout items are added while it's built.
			public bool OnLongClick(AView? v)
			{
				if (_manager.TryGetTarget(out var manager) && !manager.DefersLongPress())
					manager.PrepareNativeLongClick();

				return false;
			}
		}

		sealed class AccessibilityCommand : Java.Lang.Object, IAccessibilityViewCommand
		{
			readonly WeakReference<ContextFlyoutManager> _manager;

			public AccessibilityCommand(ContextFlyoutManager manager) =>
				_manager = new WeakReference<ContextFlyoutManager>(manager);

			// Returning false lets the view's own long-click behavior run, as it does without a context flyout
			public bool Perform(AView? view, AccessibilityViewCommandCommandArguments? arguments) =>
				_manager.TryGetTarget(out var manager) && !manager.DefersLongPress(isAccessibilityAction: true) && manager.Show();
		}
	}
}
