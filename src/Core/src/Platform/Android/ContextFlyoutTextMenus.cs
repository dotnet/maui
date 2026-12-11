using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Android.Views;
using Android.Widget;
using AMenu = Android.Views.IMenu;
using AMenuItem = Android.Views.IMenuItem;
using AView = Android.Views.View;

namespace Microsoft.Maui.Platform
{
	/// <summary>
	/// Context flyouts on text, following how native apps extend text menus: text keeps its own long press
	/// (selecting text, the insertion handle) and the flyout items are added to the text's menus, the
	/// selection and insertion toolbars and the context menu a secondary click opens.
	/// </summary>
	static class ContextFlyoutTextMenus
	{
		// Above the groups text menus use for their own items, so the flyout items get their own section
		const int FirstGroupId = ContextFlyoutManager.FirstMenuId;

		/// <summary>
		/// Whether the view is text that handles long presses and secondary clicks itself: editable text and
		/// selectable text, but not text-based controls that don't select text (like pickers).
		/// </summary>
		internal static bool IsText(AView? view) =>
			view is { Enabled: true } && IsTextView(view);

		/// <inheritdoc cref="IsText(AView?)"/>
		/// <remarks>
		/// Also when the text is currently disabled. Like Android decides whether text can be selected: it must be
		/// long-clickable, take focus and move a selection. Read-only inputs can still be selected; text-based
		/// controls that can't (a DatePicker, a Picker) open the context flyout like other views.
		/// </remarks>
		internal static bool IsTextView(AView? view) =>
			view is TextView { Focusable: true, LongClickable: true } textView &&
			textView.MovementMethod is { } movement && movement.CanSelectArbitrarily() &&
			(textView is EditText { KeyListener: not null } || textView.IsTextSelectable);

		/// <summary>
		/// Makes the selection and insertion toolbars of the text show the items of the context flyouts that apply
		/// to it. The app's own toolbar callbacks keep working.
		/// </summary>
		/// <remarks>
		/// The callbacks are installed while a flyout applies, even one without items yet: they read the flyouts
		/// every time a toolbar is shown, so items added later show up too.
		/// </remarks>
		internal static void Prepare(AView? view)
		{
			if (!IsText(view) || view is not TextView textView || !ContextFlyoutManager.HasFlyoutFor(textView))
				return;

			if (textView.CustomSelectionActionModeCallback is not ToolbarCallback)
				textView.CustomSelectionActionModeCallback = new ToolbarCallback(textView, textView.CustomSelectionActionModeCallback);

			if (textView.CustomInsertionActionModeCallback is not ToolbarCallback)
				textView.CustomInsertionActionModeCallback = new ToolbarCallback(textView, textView.CustomInsertionActionModeCallback);
		}

		/// <summary>
		/// Opens the text's native context menu, with its text actions, plus the items of the context flyouts that
		/// apply to it, like a secondary click on text does natively.
		/// </summary>
		/// <param name="view">The text that was clicked.</param>
		/// <param name="x">Where it was clicked, relative to the text.</param>
		/// <param name="y">See <paramref name="x"/>.</param>
		/// <param name="fallback">Shows the flyout's own menu if the native one can't be shown.</param>
		/// <returns><see langword="true"/> when a menu is (about to be) shown.</returns>
		internal static bool ShowContextMenu(AView view, float x, float y, Func<bool> fallback)
		{
			if (!IsText(view) || view is not TextView textView)
				return false;

			// Like the items apps add to native context menus, they come before the text's own actions
			var flyouts = ContextFlyoutManager.CollectFlyouts(textView);
			if (flyouts.Count == 0)
				return false;

			return ContextFlyoutManager.ShowNativeContextMenu(textView, (x, y), flyouts, out _) || fallback();
		}

		/// <summary>
		/// Adds the flyout items to the selection or insertion toolbar of text, like the custom action mode
		/// callbacks native apps use for their own text actions.
		/// </summary>
		sealed class ToolbarCallback : Java.Lang.Object, ActionMode.ICallback
		{
			// The floating toolbar can send an item's IDs after that item has been removed or rebuilt.
			static int s_nextItemId = FirstGroupId;

			readonly WeakReference<TextView> _textView;
			readonly ActionMode.ICallback? _inner;

			Dictionary<int, (int GroupId, HashSet<int>? EarlierGroups, WeakReference<IMenuElement> Element)>? _items;
			ConditionalWeakTable<AMenuItem, WeakReference<IMenuElement>>? _issuedItems;
			Dictionary<(int ItemId, int GroupId), (WeakReference<IMenuElement> Element, string Title)>? _issuedIds;
			List<AMenuItem>? _appItemsWithIssuedIds;

			// The items this callback added to the toolbar itself (sub menus go with their item). They're removed by
			// identity: the app's callback may have replaced them with items that reuse their ids.
			List<AMenuItem>? _rootItems;

			public ToolbarCallback(TextView textView, ActionMode.ICallback? inner)
			{
				_textView = new WeakReference<TextView>(textView);
				_inner = inner;
			}

			public bool OnCreateActionMode(ActionMode? mode, AMenu? menu)
			{
				if (_inner is not null && !_inner.OnCreateActionMode(mode, menu))
					return false;

				Update(menu);
				return true;
			}

			// The flyouts are read again whenever the toolbar updates, so they reflect the current state
			public bool OnPrepareActionMode(ActionMode? mode, AMenu? menu)
			{
				var result = _inner?.OnPrepareActionMode(mode, menu) ?? true;
				return Update(menu) || result;
			}

			public bool OnActionItemClicked(ActionMode? mode, AMenuItem? item)
			{
				if (item is not null && _items is not null && _items.TryGetValue(item.ItemId, out var owned) &&
					(item.GroupId == owned.GroupId || owned.EarlierGroups?.Contains(item.GroupId) == true))
				{
					if (owned.Element.TryGetTarget(out var element) && element.IsEnabled)
						element.Clicked();

					mode?.Finish();
					return true;
				}

				// A retained native item can only activate its original, still-present element.
				if (item is not null && _issuedItems?.TryGetValue(item, out var obsolete) == true)
				{
					ClickIfCurrent(mode, obsolete);
					return true;
				}

				if (item is not null && _issuedIds?.TryGetValue((item.ItemId, item.GroupId), out var queued) == true)
				{
					// A copied callback with reused IDs can reach the old action only when its title
					// identifies that action and no current app item matches it.
					if (_appItemsWithIssuedIds is not null)
					{
						var itemId = item.ItemId;
						var groupId = item.GroupId;
						var title = item.TitleFormatted?.ToString();
						var hasAppOwner = false;
						for (int i = 0; i < _appItemsWithIssuedIds.Count; i++)
						{
							var appItem = _appItemsWithIssuedIds[i];
							if (appItem.ItemId != itemId || appItem.GroupId != groupId)
								continue;

							hasAppOwner = true;
							if (appItem.Equals(item) || title == appItem.TitleFormatted?.ToString())
								return _inner?.OnActionItemClicked(mode, item) ?? false;
						}

						if (hasAppOwner && title != queued.Title)
							return true;
					}

					ClickIfCurrent(mode, queued.Element);
					return true;
				}

				return _inner?.OnActionItemClicked(mode, item) ?? false;
			}

			void ClickIfCurrent(ActionMode? mode, WeakReference<IMenuElement> issued)
			{
				if (_items is null || !issued.TryGetTarget(out var original) || !original.IsEnabled)
					return;

				foreach (var current in _items.Values)
				{
					if (current.Element.TryGetTarget(out var element) && ReferenceEquals(element, original))
					{
						original.Clicked();
						mode?.Finish();
						break;
					}
				}
			}

			public void OnDestroyActionMode(ActionMode? mode)
			{
				_items = null;
				_issuedItems = null;
				_issuedIds = null;
				_appItemsWithIssuedIds = null;
				_rootItems = null;
				_inner?.OnDestroyActionMode(mode);
			}

			bool Update(AMenu? menu)
			{
				// An app can wrap this callback in its own, which is then wrapped again: only the outer one adds items
				if (menu is null || !_textView.TryGetTarget(out var textView) || !textView.IsAlive() ||
					(textView.CustomSelectionActionModeCallback != this && textView.CustomInsertionActionModeCallback != this))
					return false;

				// Only the items this callback added are removed, not others with the same ids or groups
				var changed = false;
				if (_rootItems is not null)
				{
					foreach (var owned in _rootItems)
					{
						var itemId = owned.ItemId;
						if (menu.FindItem(itemId) is AMenuItem found && found.Equals(owned))
						{
							menu.RemoveItem(itemId);
							changed = true;
						}
					}
				}

				var items = new Dictionary<int, (int GroupId, HashSet<int>? EarlierGroups, WeakReference<IMenuElement> Element)>();
				var flyouts = ContextFlyoutManager.CollectFlyouts(textView);

				// Keep the IDs of surviving actions so clicks queued by the floating toolbar still reach them.
				Dictionary<IMenuElement, Queue<int>>? reusableIds = null;
				if (_items is not null)
				{
					foreach (var (id, owned) in _items)
					{
						if (!owned.Element.TryGetTarget(out var element))
							continue;

						reusableIds ??= new(ReferenceEqualityComparer.Instance);
						if (!reusableIds.TryGetValue(element, out var ids))
							reusableIds.Add(element, ids = new Queue<int>());
						ids.Enqueue(id);
					}
				}

				var writer = new ContextFlyoutManager.MenuWriter((menuItem, element) =>
				{
					var target = new WeakReference<IMenuElement>(element);
					var itemId = menuItem.ItemId;
					var groupId = menuItem.GroupId;
					HashSet<int>? earlierGroups = null;
					if (_items?.TryGetValue(itemId, out var previous) == true)
					{
						// An issued ID is reused only for its original action, and never when the app claims it.
						earlierGroups = previous.EarlierGroups;
						if (previous.GroupId != groupId)
							(earlierGroups ??= new()).Add(previous.GroupId);
					}

					items[itemId] = (groupId, earlierGroups, target);
					(_issuedItems ??= new()).Add(menuItem, target);
					(_issuedIds ??= new())[(itemId, groupId)] = (target, element.Text ?? string.Empty);
				})
				{
					FirstGroupId = FirstGroupId,
					FirstItemId = s_nextItemId,
					ReuseItemId = element => reusableIds?.TryGetValue(element, out var ids) == true &&
						ids.TryDequeue(out var id) ? id : null,
				};

				// The text's and the app's items are already there: the flyout items get ids they don't use
				_appItemsWithIssuedIds = null;
				writer.AvoidIdsOf(menu, _issuedIds is not null ? TrackAppItemWithIssuedIds : null);
				writer.Write(menu, flyouts);
				s_nextItemId = writer.NextItemId;

				_items = items;
				_rootItems = writer.RootItems;
				return changed || items.Count > 0;
			}

			void TrackAppItemWithIssuedIds(AMenuItem item)
			{
				if (_issuedIds?.ContainsKey((item.ItemId, item.GroupId)) == true)
					(_appItemsWithIssuedIds ??= new()).Add(item);
			}

		}
	}
}
