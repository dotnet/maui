using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using Android.Content;
using Android.Content.Res;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Text;
using Android.Text.Style;
using Android.Views;
using AndroidX.AppCompat.Graphics.Drawable;
using AndroidX.AppCompat.Widget;
using AndroidX.Core.View;
using AndroidX.Core.View.Accessibility;
using Microsoft.Maui.Controls.Diagnostics;
using Google.Android.Material.AppBar;
using Google.Android.Material.Badge;
using Google.Android.Material.Shape;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform;
using Microsoft.Maui.Primitives;
using ATextView = global::Android.Widget.TextView;
using AToolbar = AndroidX.AppCompat.Widget.Toolbar;
using AView = global::Android.Views.View;
using Color = Microsoft.Maui.Graphics.Color;

namespace Microsoft.Maui.Controls.Platform
{
	internal static class ToolbarExtensions
	{
		// Track which ToolbarItem should currently be associated with each MenuItem ID to prevent race conditions
		// This prevents stale async icon loading callbacks from updating the wrong toolbar items during navigation
		static readonly ConcurrentDictionary<int, WeakReference<ToolbarItem>> _menuItemToolbarItemMap = new();

		// Track badge drawables per menu item ID for lifecycle management
		static readonly ConcurrentDictionary<int, (BadgeDrawable Badge, AView Anchor)> _badgeDrawables = new();

		public static void UpdateIsVisible(this AToolbar nativeToolbar, Toolbar toolbar)
		{
			_ = nativeToolbar.Context ?? throw new ArgumentNullException(nameof(nativeToolbar.Context));

			bool showNavBar = toolbar.IsVisible;
			var lp = nativeToolbar.LayoutParameters;
			var appBar = nativeToolbar.Parent?.GetParentOfType<AppBarLayout>();
			if (lp == null)
				return;

			if (!showNavBar)
			{
				lp.Height = 0;
				// Clear stale AppBarLayout padding so MeasuredHeight collapses to 0 and the
				// inset listener stops consuming the top inset, preventing a blank gap (#34472, #35103).
				appBar?.SetPadding(0, 0, 0, 0);
			}
			else
			{
				if (toolbar.BarHeight != null)
					lp.Height = (int)nativeToolbar.Context.ToPixels(toolbar.BarHeight.Value);
				else
					lp.Height = nativeToolbar.Context?.GetActionBarHeight() ?? 0;
			}

			nativeToolbar.LayoutParameters = lp;
			if (!showNavBar && appBar is not null)
			{
				// Recalculate safe-area padding after the AppBar collapse updates content bounds.
				nativeToolbar.Post(() =>
				{
					if (nativeToolbar.IsAttachedToWindow && !toolbar.IsVisible)
						ViewCompat.RequestApplyInsets(nativeToolbar);
				});
			}
			else
			{
				ViewCompat.RequestApplyInsets(nativeToolbar);
			}
		}

		public static void UpdateTitleIcon(this AToolbar nativeToolbar, Toolbar toolbar)
		{
			_ = nativeToolbar.Context ?? throw new ArgumentNullException(nameof(nativeToolbar.Context));
			_ = toolbar?.Handler?.MauiContext ?? throw new ArgumentNullException(nameof(toolbar.Handler.MauiContext));

			ImageSource source = toolbar.TitleIcon;

			ToolbarTitleIconImageView? iconView = null;
			for (int childIndex = 0; childIndex < nativeToolbar.ChildCount; childIndex++)
			{
				var child = nativeToolbar.GetChildAt(childIndex);
				if (child is ToolbarTitleIconImageView icon)
				{
					if (iconView is null)
					{
						iconView = icon; // Keep the first one found
					}
					else
					{
						nativeToolbar.RemoveView(icon); // Remove any extras (self-healing)
					}
				}
			}

			if (source is null || source.IsEmpty)
			{
				if (iconView is not null)
				{
					nativeToolbar.RemoveView(iconView);
				}
				return;
			}

			if (iconView is null)
			{
				iconView = new ToolbarTitleIconImageView(nativeToolbar.Context);
				nativeToolbar.AddView(iconView, 0);
				iconView.SetImageResource(global::Android.Resource.Color.Transparent);
			}

			source.LoadImage(toolbar.Handler.MauiContext, (result) =>
			{
				iconView.SetImageDrawable(result?.Value);
				AutomationPropertiesProvider.AccessibilitySettingsChanged(iconView, source);
			});
		}

		public static void UpdateBackButton(this AToolbar nativeToolbar, Toolbar toolbar)
		{
			var context =
				nativeToolbar.Context?.GetThemedContext() ??
				nativeToolbar.Context ??
				toolbar.Handler?.MauiContext?.Context;

			if (toolbar.BackButtonVisible)
			{
				nativeToolbar.NavigationIcon ??= new DrawerArrowDrawable(context!);
				if (nativeToolbar.NavigationIcon is DrawerArrowDrawable iconDrawable)
					iconDrawable.Progress = 1;

				var backButtonAccessibilityLabel = toolbar.BackButtonAccessibilityLabel;
				var backButtonTitle = toolbar.BackButtonTitle;
				ImageSource image = toolbar.TitleIcon;

				if (!string.IsNullOrEmpty(backButtonAccessibilityLabel))
				{
					// Accessibility label takes priority — TalkBack reads this instead of the title.
					nativeToolbar.NavigationContentDescription = backButtonAccessibilityLabel;
				}
				else if (!string.IsNullOrEmpty(backButtonTitle))
				{
					nativeToolbar.NavigationContentDescription = backButtonTitle;
				}
				else if (image == null ||
					nativeToolbar.SetNavigationContentDescription(image) == null)
				{
					nativeToolbar.SetNavigationContentDescription(Resource.String.nav_app_bar_navigate_up_description);
				}
			}
			else
			{
				if (!toolbar.DrawerToggleVisible)
				{
					nativeToolbar.NavigationIcon = null;
				}
				else
				{
					// Preserve any custom flyout icon assigned by ShellToolbarTracker.
					// Only create a default drawer arrow when no navigation icon exists.
					nativeToolbar.NavigationIcon ??= new DrawerArrowDrawable(context!);

					if (nativeToolbar.NavigationIcon is DrawerArrowDrawable iconDrawable)
					{
						iconDrawable.Progress = 0;
					}

					nativeToolbar.SetNavigationContentDescription(Resource.String.nav_app_bar_open_drawer_description);
				}
			}

			nativeToolbar.UpdateIconColor(toolbar);
			nativeToolbar.UpdateBarTextColor(toolbar);
		}

		public static void UpdateBarBackground(this AToolbar nativeToolbar, Toolbar toolbar)
		{
			if (!RuntimeFeature.IsMaterial3Enabled || !RuntimeFeature.UseMauiAndroidSystemBarBackgrounds)
			{
				Brush barBackground = toolbar.BarBackground;

				if (barBackground is SolidColorBrush solidColor)
				{
					var tintColor = solidColor.Color;
					if (tintColor == null)
					{
						nativeToolbar.BackgroundTintMode = null;
					}
					else
					{
						nativeToolbar.BackgroundTintMode = PorterDuff.Mode.Src;
						nativeToolbar.BackgroundTintList = ColorStateList.ValueOf(tintColor.ToPlatform());
					}
				}
				else
				{
					nativeToolbar.BackgroundTintMode = null;
					nativeToolbar.BackgroundTintList = null;
					nativeToolbar.UpdateBackground(barBackground);
				}
			}
			nativeToolbar.UpdateBarTextColor(toolbar);
		}

		public static void UpdateIconColor(this AToolbar nativeToolbar, Toolbar toolbar)
		{
			nativeToolbar.UpdateNavigationIconColor(toolbar);
			nativeToolbar.UpdateOverflowIconColor(toolbar);
			nativeToolbar.UpdateSystemChrome(toolbar);
		}

		public static void UpdateBarTextColor(this AToolbar nativeToolbar, Toolbar toolbar)
		{
			var textColor = toolbar.BarTextColor;

			// Because we use the same toolbar across multiple navigation pages (think tabbed page with nested NavigationPage)
			// We need to reset the toolbar text color to the default color when it's unset
			if (textColor != null)
			{
				nativeToolbar.SetTitleTextColor(textColor.ToPlatform().ToArgb());
			}
			else if (GetDefaultTitleTextColor(nativeToolbar) is { } defaultTitleTextColor)
			{
				nativeToolbar.SetTitleTextColor(defaultTitleTextColor);
			}

			nativeToolbar.UpdateNavigationIconColor(toolbar);
			nativeToolbar.UpdateOverflowIconColor(toolbar);

			nativeToolbar.UpdateSystemChrome(toolbar);
		}

		static void UpdateNavigationIconColor(this AToolbar nativeToolbar, Toolbar toolbar)
		{
			if (nativeToolbar.NavigationIcon is not Drawable navigationIcon)
			{
				return;
			}

			if (toolbar.IconColor is not null)
			{
				if (navigationIcon is DrawerArrowDrawable dad)
					dad.Color = global::Android.Graphics.Color.White;

				navigationIcon.SetColorFilter(toolbar.IconColor.ToPlatform(), FilterMode.SrcAtop);
				return;
			}

			navigationIcon.ClearColorFilter();

			if (navigationIcon is DrawerArrowDrawable icon)
			{
				var textColor = toolbar.BarTextColor;
				if (textColor != null)
				{
					icon.Color = textColor.ToPlatform().ToArgb();
				}
				else if (GetDefaultNavigationIconColor(nativeToolbar) is int defaultNavigationIconColor)
				{
					icon.Color = defaultNavigationIconColor;
				}
			}
		}

		static ColorStateList? GetDefaultTitleTextColor(AToolbar nativeToolbar)
		{
			var context = nativeToolbar.Context?.GetThemedContext();
			if (RuntimeFeature.IsMaterial3Enabled)
			{
				var colorContext = context is null
				 ? null
				 : ColorStateList.ValueOf(new global::Android.Graphics.Color(context.GetThemeAttrColor(Resource.Attribute.colorOnSurface)));
				return colorContext;
			}
			else
			{
				return PlatformInterop.GetColorStateListForToolbarStyleableAttribute(context,
				 Resource.Attribute.toolbarStyle, Resource.Styleable.Toolbar_titleTextColor);
			}
		}

		static int? GetDefaultNavigationIconColor(AToolbar nativeToolbar)
		{
			var context = nativeToolbar.Context?.GetThemedContext() ?? nativeToolbar.Context;
			if (context is null)
			{
				return null;
			}

			if (RuntimeFeature.IsMaterial3Enabled)
			{
				return context.GetThemeAttrColor(Resource.Attribute.colorOnSurface);
			}

			using var icon = new DrawerArrowDrawable(context);
			return icon.Color;
		}

		static void UpdateOverflowIconColor(this AToolbar nativeToolbar, Toolbar toolbar)
		{
			if (nativeToolbar.OverflowIcon is not Drawable overflowIcon)
			{
				return;
			}

			var iconColor = toolbar.IconColor ?? toolbar.BarTextColor;
			if (iconColor is null)
			{
				overflowIcon.ClearColorFilter();
			}
			else
			{
				overflowIcon.SetColorFilter(iconColor.ToPlatform(), FilterMode.SrcAtop);
			}
		}

		static void UpdateSystemChrome(this AToolbar nativeToolbar, Toolbar toolbar)
		{
			AndroidSystemChrome.UpdateTopChrome(nativeToolbar, toolbar.BarBackground);
		}

		class ToolbarTitleIconImageView : AppCompatImageView
		{
			public ToolbarTitleIconImageView(Context context) : base(context)
			{
			}
		}

		const int DefaultDisabledToolbarAlpha = 127;
		public static void DisposeMenuItems(this AToolbar? toolbar, IEnumerable<ToolbarItem> toolbarItems, PropertyChangedEventHandler toolbarItemChanged)
		{
			if (toolbarItems == null)
				return;

			foreach (var item in toolbarItems)
				item.PropertyChanged -= toolbarItemChanged;

			// Clean up badge drawables for this toolbar's menu items only
			if (toolbar?.Menu is { } menu)
			{
				for (int i = 0; i < menu.Size(); i++)
				{
					var menuItem = menu.GetItem(i);
					if (menuItem != null)
					{
						CleanupBadgeDrawable(toolbar, menuItem.ItemId);
						_menuItemToolbarItemMap.TryRemove(menuItem.ItemId, out _);
					}
				}
			}
		}

		internal static void UpdateToolbarItemBadge(AToolbar toolbar, IMenuItem menuItem, ToolbarItem toolbarItem)
		{
			var context = toolbar.Context;
			if (context == null)
				return;

			var badgeText = toolbarItem.BadgeText;
			var menuItemId = menuItem.ItemId;

			if (badgeText is null)
			{
				CleanupBadgeDrawable(toolbar, menuItemId);
				return;
			}

			// Capture the expected text to guard against rapid updates
			var expectedBadgeText = badgeText;

			// Defer badge attachment until the view is laid out
			toolbar.Post(() =>
			{
				if (!toolbar.IsAttachedToWindow)
					return;

				// Race condition guard: if badge text changed since we posted,
				// skip this update — a newer callback will handle it
				if (toolbarItem.BadgeText != expectedBadgeText)
					return;

				// Guard against recycled menu items: verify this menuItemId still
				// maps to the same ToolbarItem we intended to update
				if (!_menuItemToolbarItemMap.TryGetValue(menuItemId, out var weakRef) ||
					!weakRef.TryGetTarget(out var currentToolbarItem) ||
					!ReferenceEquals(currentToolbarItem, toolbarItem))
					return;

				var anchorView = toolbar.FindViewById(menuItemId);
				if (anchorView == null)
					return;

				// Remove existing badge first
				CleanupBadgeDrawable(toolbar, menuItemId);

				var badge = BadgeDrawable.Create(context);
				if (badgeText.Length > 0)
					badge.Text = badgeText;
				else
					badge.ClearNumber(); // Empty string shows as dot indicator

				var badgeColor = toolbarItem.BadgeColor;
				if (badgeColor is not null)
					badge.BackgroundColor = badgeColor.ToPlatform();

				var badgeTextColor = toolbarItem.BadgeTextColor;
				if (badgeTextColor is not null)
					badge.BadgeTextColor = badgeTextColor.ToPlatform();

				try
				{
					BadgeUtils.AttachBadgeDrawable(badge, toolbar, menuItemId);
				}
				catch (Java.Lang.Exception)
				{
					// BadgeUtils may fail if the view is not properly attached;
					// fall back to direct overlay attachment
					badge.UpdateBadgeCoordinates(anchorView, null);
					anchorView.Overlay?.Add(badge);
				}

				_badgeDrawables[menuItemId] = (badge, anchorView);
			});
		}

		static void CleanupBadgeDrawable(AToolbar toolbar, int menuItemId)
		{
			if (_badgeDrawables.TryRemove(menuItemId, out var registration))
			{
				var anchorView = toolbar.FindViewById(menuItemId);
				if (anchorView != null)
				{
					try
					{
						BadgeUtils.DetachBadgeDrawable(registration.Badge, toolbar, menuItemId);
					}
					catch (Java.Lang.Exception)
					{
						anchorView.Overlay?.Remove(registration.Badge);
					}
				}
				registration.Anchor.Overlay?.Remove(registration.Badge);
				registration.Badge.Dispose();
			}
		}

		static void CleanupBadgeDrawable(int menuItemId)
		{
			if (_badgeDrawables.TryRemove(menuItemId, out var registration))
			{
				registration.Anchor.Overlay?.Remove(registration.Badge);
				registration.Badge.Dispose();
			}
		}

		internal static BadgeDrawable? GetBadgeDrawable(int menuItemId) =>
			_badgeDrawables.TryGetValue(menuItemId, out var registration) ? registration.Badge : null;

		public static void UpdateMenuItems(this AToolbar toolbar,
			IEnumerable<ToolbarItem> sortedToolbarItems,
			IMauiContext mauiContext,
			Color? tintColor,
			PropertyChangedEventHandler toolbarItemChanged,
			List<IMenuItem> previousMenuItems,
			List<ToolbarItem> previousToolBarItems,
			Action<Context, IMenuItem, ToolbarItem>? updateMenuItemIcon = null,
			NativeElementRegistrationSet? nativeElementRegistrations = null,
			object? nativeToolbarOwner = null)
		{
			if (previousMenuItems == null)
				return;

			if (nativeElementRegistrations is not null)
			{
				if (nativeToolbarOwner is null)
					nativeElementRegistrations.Clear();
				else
				{
					nativeElementRegistrations.AdvanceLifecycle();
					RegisterToolbarChrome(toolbar, nativeToolbarOwner, nativeElementRegistrations);
				}
			}

			// Installed by the ToolbarItem constructor: without any ToolbarItem there are no menu items to update.
			MenuItemsUpdater?.Invoke(
				toolbar,
				sortedToolbarItems,
				mauiContext,
				tintColor,
				toolbarItemChanged,
				previousMenuItems,
				previousToolBarItems,
				updateMenuItemIcon,
				nativeElementRegistrations);
		}

		internal delegate void UpdateMenuItemsDelegate(
			AToolbar toolbar,
			IEnumerable<ToolbarItem> sortedToolbarItems,
			IMauiContext mauiContext,
			Color? tintColor,
			PropertyChangedEventHandler toolbarItemChanged,
			List<IMenuItem> previousMenuItems,
			List<ToolbarItem> previousToolBarItems,
			Action<Context, IMenuItem, ToolbarItem>? updateMenuItemIcon,
			NativeElementRegistrationSet? nativeElementRegistrations);

		internal static UpdateMenuItemsDelegate? MenuItemsUpdater { get; set; }

		internal static void UpdateMenuItemsCore(
			AToolbar toolbar,
			IEnumerable<ToolbarItem> sortedToolbarItems,
			IMauiContext mauiContext,
			Color? tintColor,
			PropertyChangedEventHandler toolbarItemChanged,
			List<IMenuItem> previousMenuItems,
			List<ToolbarItem> previousToolBarItems,
			Action<Context, IMenuItem, ToolbarItem>? updateMenuItemIcon,
			NativeElementRegistrationSet? nativeElementRegistrations)
		{
			var currentToolbarItems = sortedToolbarItems?.ToList() ?? new List<ToolbarItem>();
			foreach (var previousToolbarItem in previousToolBarItems)
			{
				if (!currentToolbarItems.Any(item => ReferenceEquals(item, previousToolbarItem)))
					nativeElementRegistrations?.UnregisterOwner(previousToolbarItem);
			}
			var sharedItemCount = Math.Min(previousToolBarItems.Count, currentToolbarItems.Count);
			for (var itemIndex = 0; itemIndex < sharedItemCount; itemIndex++)
			{
				if (!ReferenceEquals(previousToolBarItems[itemIndex], currentToolbarItems[itemIndex]))
					nativeElementRegistrations?.UnregisterOwner(previousToolBarItems[itemIndex]);
			}

			var menu = toolbar.Menu;
			bool hadGroups = previousMenuItems.Any(item => item.IsAlive() && item.GroupId != 0);

			// menu items can be deleted by Android after switching activities, removing outdated menu items first
			if (menu != null)
			{
				for (var j = previousMenuItems.Count - 1; j >= 0; j--)
				{
					var previousMenuItem = previousMenuItems[j];
					if (menu.FindItem(previousMenuItem.ItemId) == null)
					{
						nativeElementRegistrations?.Unregister(previousMenuItem);

						// Clean up the mapping for disposed MenuItems
						_menuItemToolbarItemMap.TryRemove(previousMenuItem.ItemId, out _);
						CleanupBadgeDrawable(previousMenuItem.ItemId);

						previousMenuItem.Dispose();
						previousMenuItems.RemoveAt(j);
					}
				}
			}

			foreach (var toolbarItem in previousToolBarItems)
				toolbarItem.PropertyChanged -= toolbarItemChanged;

			var groups = new ToolbarItemGroupTracker();
			int groupId = 0;
			int menuItemIndex = 0;
			foreach (var item in currentToolbarItems)
			{
				bool isSecondary = item.Order == ToolbarItemOrder.Secondary;
				if (isSecondary && groups.StartsNewGroup(item.Group))
				{
					groupId++;
				}

				int itemGroupId = isSecondary ? groupId : 0;
				// Group IDs cannot be changed in place. Recreate the suffix to keep native insertion order.
				if (menuItemIndex < previousMenuItems.Count && previousMenuItems[menuItemIndex].GroupId != itemGroupId)
				{
					RemoveMenuItemsFrom(menuItemIndex);
				}

				UpdateMenuItem(
					toolbar,
					item,
					menuItemIndex,
					mauiContext,
					tintColor,
					toolbarItemChanged,
					previousMenuItems,
					previousToolBarItems,
					updateMenuItemIcon,
					nativeElementRegistrations,
					itemGroupId);
				menuItemIndex++;
			}

			RemoveMenuItemsFrom(menuItemIndex);

			if (menu is not null && (hadGroups || groupId != 0))
			{
				MenuCompat.SetGroupDividerEnabled(menu, groupId != 0);
			}

			previousToolBarItems.Clear();
			previousToolBarItems.AddRange(currentToolbarItems);

			void RemoveMenuItemsFrom(int index)
			{
				for (int previousMenuItemIndex = previousMenuItems.Count - 1; previousMenuItemIndex >= index; previousMenuItemIndex--)
				{
					var menuItem = previousMenuItems[previousMenuItemIndex];
					var itemId = menuItem.ItemId;
					nativeElementRegistrations?.Unregister(menuItem);
					if (menu is not null)
						CleanupBadgeDrawable(toolbar, itemId);
					else
						CleanupBadgeDrawable(itemId);
					menu?.RemoveItem(itemId);
					_menuItemToolbarItemMap.TryRemove(itemId, out _);
					menuItem.Dispose();
					previousMenuItems.RemoveAt(previousMenuItemIndex);
				}
			}
		}

		static void UpdateMenuItem(AToolbar toolbar,
			ToolbarItem item,
			int? menuItemIndex,
			IMauiContext mauiContext,
			Color? tintColor,
			PropertyChangedEventHandler toolbarItemChanged,
			List<IMenuItem> previousMenuItems,
			List<ToolbarItem> previousToolBarItems,
			Action<Context, IMenuItem, ToolbarItem>? updateMenuItemIcon,
			NativeElementRegistrationSet? nativeElementRegistrations,
			int groupId = 0)
		{
			var context = mauiContext?.Context ??
					throw new ArgumentNullException($"{nameof(mauiContext.Context)}");

			IMenu? menu = toolbar.Menu;

			item.PropertyChanged -= toolbarItemChanged;
			item.PropertyChanged += toolbarItemChanged;

			IMenuItem menuitem;

			Java.Lang.ICharSequence? newTitle = null;

			if (!String.IsNullOrWhiteSpace(item.Text))
			{
				if (item.Order != ToolbarItemOrder.Secondary && tintColor != null && tintColor != null)
				{
					var color = item.IsEnabled ? tintColor.ToPlatform() : tintColor.MultiplyAlpha(0.302f).ToPlatform();
					SpannableString titleTinted = new SpannableString(item.Text);
#pragma warning disable CA1416 // https://github.com/xamarin/xamarin-android/issues/6962
					titleTinted.SetSpan(new ForegroundColorSpan(color), 0, titleTinted.Length(), 0);
#pragma warning restore CA1416
					newTitle = titleTinted;
				}
				else
				{
					newTitle = new Java.Lang.String(item.Text);
				}
			}
			else
			{
				newTitle = new Java.Lang.String();
			}

			if (menuItemIndex == null || menuItemIndex >= previousMenuItems?.Count)
			{
				menuitem = menu?.Add(groupId, AView.GenerateViewId(), 0, newTitle) ??
					throw new InvalidOperationException($"Failed to create menuitem: {newTitle}");
				previousMenuItems?.Add(menuitem);
			}
			else
			{
				if (previousMenuItems == null || previousMenuItems.Count < menuItemIndex.Value)
					return;

				menuitem = previousMenuItems[menuItemIndex.Value];

				if (!menuitem.IsAlive())
					return;

				menuitem.SetTitle(newTitle);
			}

			menuitem.SetEnabled(item.IsEnabled);
			menuitem.SetTitleOrContentDescription(item);

			// Track which ToolbarItem should be associated with this MenuItem to prevent race conditions
			_menuItemToolbarItemMap[menuitem.ItemId] = new WeakReference<ToolbarItem>(item);

			// NOTE: Custom updateMenuItemIcon callbacks are responsible for their own
			// race condition handling. The _menuItemToolbarItemMap guard only applies
			// to the default UpdateMenuItemIcon path.
			if (updateMenuItemIcon != null)
				updateMenuItemIcon(context, menuitem, item);
			else
				UpdateMenuItemIcon(mauiContext, menuitem, item, tintColor);

			// The toolbar menu is updated several times per navigation: only rebuild its action views when the placement changes.
			PlatformInterop.SetShowAsActionIfChanged(menuitem, (int)(item.Order != ToolbarItemOrder.Secondary ? ShowAsAction.Always : ShowAsAction.Never));

			menuitem.SetOnMenuItemClickListener(new GenericMenuClickListener(((IMenuItemController)item).Activate));
			var role = item.Order == ToolbarItemOrder.Secondary
				? NativeElementRoles.ToolbarOverflow
				: NativeElementRoles.ToolbarItem;
			if (nativeElementRegistrations is not null)
			{
				nativeElementRegistrations.Register(
					item,
					menuitem,
					role,
					NativeElementDiscriminators.LogicalModel);
				RegisterRealizedMenuItem(
					toolbar,
					menuitem,
					item,
					role,
					nativeElementRegistrations);
			}

			if (item.Order != ToolbarItemOrder.Secondary && !OperatingSystem.IsAndroidVersionAtLeast(26) && (tintColor != null && tintColor != null))
			{
				var view = toolbar.FindViewById(menuitem.ItemId);
				if (view is ATextView textView)
				{
					if (item.IsEnabled)
						textView.SetTextColor(tintColor.ToPlatform());
					else
						textView.SetTextColor(tintColor.MultiplyAlpha(0.302f).ToPlatform());
				}
			}

			SetSemanticProperties(item, toolbar.FindViewById(menuitem.ItemId));

			if (item.Order != ToolbarItemOrder.Secondary && item.BadgeText is not null)
				UpdateToolbarItemBadge(toolbar, menuitem, item);
			else
				CleanupBadgeDrawable(toolbar, menuitem.ItemId);
		}

		static void RegisterRealizedMenuItem(
			AToolbar toolbar,
			IMenuItem menuItem,
			ToolbarItem toolbarItem,
			string role,
			NativeElementRegistrationSet nativeElementRegistrations)
		{
			var itemId = menuItem.ItemId;
			var lifecycleEpoch = nativeElementRegistrations.LifecycleEpoch;
			void RegisterCurrentView()
			{
				if (!nativeElementRegistrations.IsCurrent(lifecycleEpoch) ||
					!toolbar.IsAlive() ||
					!menuItem.IsAlive() ||
					!_menuItemToolbarItemMap.TryGetValue(itemId, out var currentOwner) ||
					!currentOwner.TryGetTarget(out var owner) ||
					!ReferenceEquals(owner, toolbarItem))
				{
					return;
				}

				if (toolbar.HasExpandedActionView)
				{
					nativeElementRegistrations.UnregisterDiscriminator(
						NativeElementDiscriminators.RealizedView);
					return;
				}

				if (toolbar.FindViewById(itemId) is AView view && view.IsAlive())
				{
					nativeElementRegistrations.RegisterExclusive(
						toolbarItem,
						view,
						role,
						NativeElementDiscriminators.RealizedView);
				}
			}

			RegisterCurrentView();
			toolbar.Post(RegisterCurrentView);
		}

		internal static void RegisterToolbarChrome(
			AToolbar toolbar,
			object owner,
			NativeElementRegistrationSet nativeElementRegistrations)
		{
			var lifecycleEpoch = nativeElementRegistrations.LifecycleEpoch;
			void RegisterCurrentViews()
			{
				if (!nativeElementRegistrations.IsCurrent(lifecycleEpoch) ||
					!toolbar.IsAlive())
					return;

				nativeElementRegistrations.RegisterExclusive(
					owner,
					toolbar,
					NativeElementRoles.Toolbar,
					NativeElementDiscriminators.ToolbarContainer);

				if (toolbar.HasExpandedActionView)
				{
					nativeElementRegistrations.UnregisterDiscriminator(
						NativeElementDiscriminators.TitleView);
					nativeElementRegistrations.UnregisterDiscriminator(
						NativeElementDiscriminators.RealizedView);
					return;
				}

				global::Android.Widget.TextView? titleView = null;
				for (var index = 0; index < toolbar.ChildCount; index++)
				{
					if (toolbar.GetChildAt(index) is global::Android.Widget.TextView textView &&
						textView.IsAlive())
					{
						titleView = textView;
						break;
					}
				}

				if (titleView is null)
				{
					nativeElementRegistrations.UnregisterOwner(
						owner,
						NativeElementDiscriminators.TitleView);
				}
				else
				{
					nativeElementRegistrations.RegisterExclusive(
						owner,
						titleView,
						NativeElementRoles.ToolbarTitle,
						NativeElementDiscriminators.TitleView);
				}

				var overflowButton = FindToolbarOverflowButton(toolbar);
				if (overflowButton is null)
				{
					nativeElementRegistrations.UnregisterOwner(
						owner,
						NativeElementDiscriminators.RealizedView);
				}
				else
				{
					nativeElementRegistrations.RegisterExclusive(
						owner,
						overflowButton,
						NativeElementRoles.ToolbarOverflow,
						NativeElementDiscriminators.RealizedView);
				}
			}

			RegisterCurrentViews();

			// The closure captures owner, which is the page itself for pushed Shell pages.
			// Release the peer after its last run so the page doesn't wait for the GC bridge.
			const int postedRuns = 3;
			var remainingRuns = postedRuns;
			Java.Lang.Runnable? registration = null;
			registration = new Java.Lang.Runnable(() =>
			{
				try
				{
					RegisterCurrentViews();
				}
				finally
				{
					if (--remainingRuns == 0)
						registration?.Dispose();
				}
			});
			toolbar.Post(registration);
			toolbar.PostDelayed(registration, 100);
			toolbar.PostDelayed(registration, 500);
		}

		static AView? FindToolbarOverflowButton(AView view)
		{
			if (!view.IsAlive())
				return null;

			var typeName = view.GetType().Name;
			if (view.Parent is ActionMenuView
				&& view.Clickable
				&& (typeName.Contains("Overflow", StringComparison.Ordinal)
					|| (!string.IsNullOrWhiteSpace(view.ContentDescription)
						&& typeName.Contains("Image", StringComparison.OrdinalIgnoreCase))))
			{
				return view;
			}

			if (view is not ViewGroup group)
				return null;

			for (var index = 0; index < group.ChildCount; index++)
			{
				if (group.GetChildAt(index) is AView child
					&& FindToolbarOverflowButton(child) is { } overflowButton)
				{
					return overflowButton;
				}
			}

			return null;
		}

		static void SetSemanticProperties(ToolbarItem menuItem, AView? view)
		{
			if (view == null)
				return;

			var semantics = SemanticProperties.UpdateSemantics(menuItem, null);
			var desc = semantics?.Description;
			var hint = semantics?.Hint;
			var currentDelegate = ViewCompat.GetAccessibilityDelegate(view);

			// Only apply delegate if we have meaningful accessibility information
			if (!string.IsNullOrWhiteSpace(desc) || !string.IsNullOrWhiteSpace(hint))
			{
				view.ImportantForAccessibility = ImportantForAccessibility.Yes;
				var originalDelegate = currentDelegate is AccessibilityDelegateCompatImpl applied
					? applied.WrappedDelegate
					: currentDelegate;
				ViewCompat.SetAccessibilityDelegate(view, new AccessibilityDelegateCompatImpl(originalDelegate, desc, hint));
			}
			else if (currentDelegate is AccessibilityDelegateCompatImpl applied)
			{
				ViewCompat.SetAccessibilityDelegate(view, applied.WrappedDelegate);
			}
		}

		sealed class AccessibilityDelegateCompatImpl : AccessibilityDelegateCompatWrapper
		{
			private readonly string? _desc;
			private readonly string? _hint;

			public AccessibilityDelegateCompatImpl(AccessibilityDelegateCompat? originalDelegate, string? desc, string? hint)
				: base(originalDelegate)
			{
				_desc = desc;
				_hint = hint;
			}

			public override void OnInitializeAccessibilityNodeInfo(AView? host, AccessibilityNodeInfoCompat? info)
			{
				base.OnInitializeAccessibilityNodeInfo(host, info);

				if (host == null || info == null)
					return;

				if (!string.IsNullOrWhiteSpace(_desc))
					info.ContentDescription = _desc;

				if (!string.IsNullOrWhiteSpace(_hint))
					info.HintText = _hint;
			}
		}

		internal static void UpdateMenuItemIcon(this IMauiContext mauiContext, IMenuItem menuItem, ToolbarItem toolBarItem, Color? tintColor)
		{
			toolBarItem.IconImageSource.LoadImage(mauiContext, result =>
			{
				var baseDrawable = result?.Value;
				if (menuItem == null || !menuItem.IsAlive())
				{
					return;
				}

				if (!_menuItemToolbarItemMap.TryGetValue(menuItem.ItemId, out var weakRef)
					|| !weakRef.TryGetTarget(out var currentToolbarItem)
					|| !ReferenceEquals(currentToolbarItem, toolBarItem))
				{
					return;
				}

				if (baseDrawable != null)
				{
					using (var constant = baseDrawable.GetConstantState())
					using (var newDrawable = constant!.NewDrawable())
					using (var iconDrawable = newDrawable.Mutate())
					{
						if (tintColor != null)
							iconDrawable.SetColorFilter(tintColor.ToPlatform(Colors.White), FilterMode.SrcAtop);

						if (!menuItem.IsEnabled)
						{
							iconDrawable.Mutate().SetAlpha(DefaultDisabledToolbarAlpha);
						}

						menuItem.SetIcon(iconDrawable);

						// Setting the title, so that tooltip text is displayed in native color
						menuItem.SetTitle(toolBarItem?.Text ?? string.Empty);
					}
				}
				else
				{
					menuItem.SetIcon(null);
				}
			});
		}

		public static void OnToolbarItemPropertyChanged(
			this AToolbar toolbar,
			PropertyChangedEventArgs e,
			ToolbarItem toolbarItem,
			ICollection<ToolbarItem> toolbarItems,
			IMauiContext mauiContext,
			Color? tintColor,
			PropertyChangedEventHandler toolbarItemChanged,
			List<IMenuItem> currentMenuItems,
			List<ToolbarItem> currentToolbarItems,
			Action<Context, IMenuItem, ToolbarItem>? updateMenuItemIcon = null,
			NativeElementRegistrationSet? nativeElementRegistrations = null,
			object? nativeToolbarOwner = null)
		{
			if (toolbarItems == null)
				return;

			// Handle badge property changes without rebuilding the menu item
			if (e.PropertyName == nameof(ToolbarItem.BadgeText) || e.PropertyName == nameof(ToolbarItem.BadgeColor) || e.PropertyName == nameof(ToolbarItem.BadgeTextColor))
			{
				int badgeIndex = 0;
				foreach (var ti in toolbarItems)
				{
					if (ti == toolbarItem)
						break;
					badgeIndex++;
				}

				if (badgeIndex < currentMenuItems.Count && currentMenuItems[badgeIndex].IsAlive())
					UpdateToolbarItemBadge(toolbar, currentMenuItems[badgeIndex], toolbarItem);
				return;
			}

			if (!string.IsNullOrEmpty(e.PropertyName) && AutomationPropertiesProvider.IsAccessibilityTextProperty(e))
			{
				toolbarItem.Dispatcher.DispatchIfRequired(() =>
				{
					int menuIndex = currentToolbarItems.IndexOf(toolbarItem);
					if (menuIndex < 0 || menuIndex >= currentMenuItems.Count ||
						!toolbar.IsAlive() || !currentMenuItems[menuIndex].IsAlive())
						return;

					var menuItem = currentMenuItems[menuIndex];
					if (AutomationPropertiesProvider.IsUnmaskedAccessibilityTextChange(toolbarItem, e))
						menuItem.SetTitleOrContentDescription(toolbarItem);
					if (toolbarItem.Order != ToolbarItemOrder.Secondary &&
						e.IsOneOf(SemanticProperties.DescriptionProperty, SemanticProperties.HintProperty))
						SetSemanticProperties(toolbarItem, toolbar.FindViewById(menuItem.ItemId));
				});
				return;
			}

			if (!e.IsOneOf(MenuItem.TextProperty, MenuItem.IconImageSourceProperty, MenuItem.IsEnabledProperty))
				return;
			var context = mauiContext.Context;
			int index = 0;

			foreach (var item in toolbarItems)
			{
				if (item == toolbarItem)
				{
					break;
				}

				index++;
			}

			if (index >= currentMenuItems.Count)
				return;

			if (currentMenuItems[index].IsAlive())
				UpdateMenuItem(
					toolbar,
					toolbarItem,
					index,
					mauiContext,
					tintColor,
					toolbarItemChanged,
					currentMenuItems,
					currentToolbarItems,
					updateMenuItemIcon,
					nativeElementRegistrations);
			else
				UpdateMenuItems(
					toolbar,
					toolbarItems,
					mauiContext,
					tintColor,
					toolbarItemChanged,
					currentMenuItems,
					currentToolbarItems,
					updateMenuItemIcon,
					nativeElementRegistrations,
					nativeToolbarOwner);
		}
	}
}
