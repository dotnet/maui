#nullable disable
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using Android.Content;
using Android.Graphics.Drawables;
using Android.OS;
using Android.Views;
using Android.Widget;
using AndroidX.Core.View;
using Google.Android.Material.BottomNavigation;
using Google.Android.Material.BottomSheet;
using Google.Android.Material.Navigation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Controls.Diagnostics;
using Microsoft.Maui.Controls.Handlers.Compatibility;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Platform;
using AColor = Android.Graphics.Color;
using AView = Android.Views.View;
using IMenu = Android.Views.IMenu;
using LP = Android.Views.ViewGroup.LayoutParams;
using Orientation = Android.Widget.Orientation;
using AndroidX.Core.View.Accessibility;

namespace Microsoft.Maui.Controls.Platform.Compatibility
{
	public class ShellItemRenderer : ShellItemRendererBase, NavigationBarView.IOnItemSelectedListener, IAppearanceObserver
	{
		#region IOnItemSelectedListener

		bool NavigationBarView.IOnItemSelectedListener.OnNavigationItemSelected(IMenuItem item)
		{
			return OnItemSelected(item);
		}

		#endregion IOnItemSelectedListener

		#region IAppearanceObserver

		void IAppearanceObserver.OnAppearanceChanged(ShellAppearance appearance)
		{
			_shellAppearance = appearance;
			BottomNavigationViewUtils.UpdateActiveIndicatorColor(_bottomView);

			if (appearance is not null)
				SetAppearance(appearance);
			else
				ResetAppearance();
		}

		#endregion IAppearanceObserver

		protected const int MoreTabId = 99;
		BottomNavigationView _bottomView;
		FrameLayout _navigationArea;
		LinearLayout _outerLayout;
		IShellBottomNavViewAppearanceTracker _appearanceTracker;
		BottomNavigationViewTracker _bottomNavigationTracker;
		BottomSheetDialog _bottomSheetDialog;
		bool _menuSetup;
		ShellAppearance _shellAppearance;
		bool _appearanceSet;
		public IShellItemController ShellItemController => ShellItem;
		IMauiContext MauiContext => ShellContext.Shell.Handler.MauiContext;
		IMenuItem _updateMenuItemTitle;
		IMenuItem _updateMenuItemIcon;
		ShellSection _updateMenuItemSource;
		readonly NativeElementRegistrationSet _nativeTabRegistrations = new NativeElementRegistrationSet();
		readonly NativeElementRegistrationSet _nativeMoreRegistrations = new NativeElementRegistrationSet();
		readonly List<IMenuItem> _registeredMenuItems = new List<IMenuItem>();
		readonly List<(ShellSection Owner, AView View)> _moreItemViews = new List<(ShellSection, AView)>();
		int _tabRegistrationGeneration;
		bool _destroyed;

		public ShellItemRenderer(IShellContext shellContext) : base(shellContext)
		{
		}

		public override AView OnCreateView(LayoutInflater inflater, ViewGroup container, Bundle savedInstanceState)
		{
			base.OnCreateView(inflater, container, savedInstanceState);

			var context = MauiContext.Context;
			_outerLayout = PlatformInterop.CreateNavigationBarOuterLayout(context);
			_navigationArea = PlatformInterop.CreateNavigationBarArea(context, _outerLayout);
			_bottomView = PlatformInterop.CreateNavigationBar(context, Resource.Attribute.bottomNavigationViewStyle, _outerLayout, this);

			if (ShellItem is null)
				throw new InvalidOperationException("Active Shell Item not set. Have you added any Shell Items to your Shell?");

			if (ShellItem.CurrentItem is null)
				throw new InvalidOperationException($"Content not found for active {ShellItem}. Title: {ShellItem.Title}. Route: {ShellItem.Route}.");

			_nativeTabRegistrations.Register(
				ShellItem,
				_bottomView,
				NativeElementRoles.ShellTab,
				NativeElementDiscriminators.TabBar);
			HookEvents(ShellItem);
			SetupMenu();

			_appearanceTracker = ShellContext.CreateBottomNavViewAppearanceTracker(ShellItem);

			if (RuntimeFeature.IsMaterial3Enabled && _appearanceTracker is ShellBottomNavViewAppearanceTracker concreteAppearanceTracker)
				concreteAppearanceTracker.CaptureNativeAppearance(_bottomView);

			_bottomNavigationTracker = new BottomNavigationViewTracker();
			((IShellController)ShellContext.Shell).AddAppearanceObserver(this, ShellItem);

			return _outerLayout;
		}


		void Destroy()
		{
			if (_destroyed)
				return;

			_destroyed = true;
			_tabRegistrationGeneration++;
			_nativeMoreRegistrations.Clear();
			_nativeTabRegistrations.Clear();
			_registeredMenuItems.Clear();

			if (ShellItem is not null)
				UnhookEvents(ShellItem);

			((IShellController)ShellContext?.Shell)?.RemoveAppearanceObserver(this);

			if (_bottomSheetDialog is not null)
			{
				_bottomSheetDialog.DismissEvent -= OnMoreSheetDismissed;
				_bottomSheetDialog?.Dispose();
				_bottomSheetDialog = null;
			}
			DisposeMoreItemViews();

			_navigationArea?.Dispose();
			_appearanceTracker?.Dispose();
			_outerLayout?.Dispose();

			if (_bottomView is not null)
			{
				_bottomView?.SetOnItemSelectedListener(null);
				_bottomView?.Background?.Dispose();
				_bottomView?.Dispose();
			}

			_bottomView = null;
			_navigationArea = null;
			_appearanceTracker = null;
			_outerLayout = null;

		}

		// Use OnDestroy because OnDestroyView may fire before events are completed.
		public override void OnDestroy()
		{
			Destroy();
			base.OnDestroy();
		}

		protected virtual void SetAppearance(ShellAppearance appearance)
		{
			if (_bottomView is null ||
				_bottomView.Visibility == ViewStates.Gone ||
				DisplayedPage is null)
			{
				return;
			}

			// Material2 keeps its original hardcoded fallback behavior untouched: apply the
			// background color directly here (in addition to _appearanceTracker.SetAppearance
			// below), falling back to the hardcoded default if unavailable. Material3 skips
			// this entirely; ShellBottomNavViewAppearanceTracker.SetAppearance already owns the
			// full M3 background handling (including native-capture based restore).
			if (!RuntimeFeature.IsMaterial3Enabled &&
				_bottomView.Background is ColorDrawable background &&
				appearance is IShellAppearanceElement appearanceElement)
			{
				background.Color = appearanceElement.EffectiveTabBarBackgroundColor?.ToPlatform() ?? ShellRenderer.DefaultBottomNavigationViewBackgroundColor.ToPlatform();
			}

			_appearanceSet = true;
			_appearanceTracker.SetAppearance(_bottomView, appearance);
		}

		protected virtual bool ChangeSection(ShellSection shellSection)
		{
			var result = ((IShellItemController)ShellItem).ProposeSection(shellSection);
			if (result)
			{
				((IShellController)ShellContext.Shell).AppearanceChanged(shellSection, false);
			}
			return result;
		}

		protected virtual Drawable CreateItemBackgroundDrawable()
		{
			return BottomNavigationViewUtils.CreateItemBackgroundDrawable();
		}

		[Obsolete("Use CreateMoreBottomSheet(Action<int, BottomSheetDialog> selectCallback)")]
		protected virtual BottomSheetDialog CreateMoreBottomSheet(Action<ShellSection, BottomSheetDialog> selectCallback)
		{
			return CreateMoreBottomSheet((int index, BottomSheetDialog dialog) =>
			{
				selectCallback(ShellItemController.GetItems()[index], dialog);
			});
		}

		protected virtual BottomSheetDialog CreateMoreBottomSheet(Action<int, BottomSheetDialog> selectCallback)
		{
			var bottomSheetDialog = new BottomSheetDialog(Context);
			var bottomSheetLayout = new LinearLayout(Context);
			using (var bottomShellLP = new LP(LP.MatchParent, LP.WrapContent))
				bottomSheetLayout.LayoutParameters = bottomShellLP;
			bottomSheetLayout.Orientation = Orientation.Vertical;

			// handle the more tab
			var items = ((IShellItemController)ShellItem).GetItems();
			var maxItems = Math.Min(_bottomView.MaxItemCount, BottomNavigationViewUtils.MaxBottomNavigationItems);
			for (int i = maxItems - 1; i < items.Count; i++)
			{
				var closure_i = i;
				var shellContent = items[i];
				var innerLayout = new LinearLayout(Context);
				innerLayout.SetClipToOutline(true);
				innerLayout.SetBackground(
					RuntimeFeature.IsMaterial3Enabled
						? BottomNavigationViewUtils.CreateItemBackgroundDrawable(Context)
						: CreateItemBackgroundDrawable());
				innerLayout.SetPadding(0, (int)Context.ToPixels(6), 0, (int)Context.ToPixels(6));
				innerLayout.Orientation = Orientation.Horizontal;
				using (var param = new LP(LP.MatchParent, LP.WrapContent))
					innerLayout.LayoutParameters = param;

				// technically the unhook isn't needed
				// we dont even unhook the events that dont fire
				void clickCallback(object s, EventArgs e)
				{
					selectCallback(closure_i, bottomSheetDialog);
					if (!innerLayout.IsDisposed())
						innerLayout.Click -= clickCallback;
				}

				innerLayout.Click += clickCallback;
				SetAutomationIdAccessibilityDelegate(innerLayout, GetAutomationId(shellContent));

				var image = new ImageView(Context);
				var lp = new LinearLayout.LayoutParams((int)Context.ToPixels(32), (int)Context.ToPixels(32))
				{
					LeftMargin = (int)Context.ToPixels(20),
					RightMargin = (int)Context.ToPixels(20),
					TopMargin = (int)Context.ToPixels(6),
					BottomMargin = (int)Context.ToPixels(6),
					Gravity = GravityFlags.Center
				};
				image.LayoutParameters = lp;
				lp.Dispose();

				var services = MauiContext.Services;
				var provider = services.GetRequiredService<IImageSourceServiceProvider>();
				var icon = shellContent.Icon;

				shellContent.Icon.LoadImage(
					MauiContext,
					(result) =>
					{
						image.SetImageDrawable(result?.Value);
						if (result?.Value is not null)
						{
							var color = RuntimeFeature.IsMaterial3Enabled
								? new AColor(Context.GetThemeAttrColor(Resource.Attribute.colorOnSurfaceVariant))
								: Colors.Black.MultiplyAlpha(0.6f).ToPlatform();
							result.Value.SetTint(color);
						}
					});

				innerLayout.AddView(image);

				using (var text = new TextView(Context))
				{
					text.Typeface = services.GetRequiredService<IFontManager>()
						.GetTypeface(Font.OfSize("sans-serif-medium", 0.0));

					text.SetTextColor(
						RuntimeFeature.IsMaterial3Enabled
							? new AColor(Context.GetThemeAttrColor(Resource.Attribute.colorOnSurface))
							: AColor.Black);
					text.Text = shellContent.Title;
					lp = new LinearLayout.LayoutParams(0, LP.WrapContent)
					{
						Gravity = GravityFlags.Center,
						Weight = 1
					};
					text.LayoutParameters = lp;
					lp.Dispose();

					innerLayout.AddView(text);
				}

				bottomSheetLayout.AddView(innerLayout);
				_moreItemViews.Add((shellContent, innerLayout));
			}

			bottomSheetDialog.SetContentView(bottomSheetLayout);
			bottomSheetLayout.Dispose();

			return bottomSheetDialog;
		}

		protected override ViewGroup GetNavigationTarget() => _navigationArea;

		protected override void OnShellSectionChanged()
		{
			base.OnShellSectionChanged();

			var index = ((IShellItemController)ShellItem).GetItems().IndexOf(ShellSection);
			SetBottomMenuItemChecked(index);
		}

		void SetBottomMenuItemChecked(int index)
		{
			if (index < 0)
				return;

			using var menu = _bottomView.Menu;
			var menuItemId = NativeBottomNavigationSelection.GetMenuItemId(
				index,
				ShellItemController.GetItems().Count,
				_bottomView.MaxItemCount,
				MoreTabId);
			var menuItem = menu.FindItem(menuItemId);
			if (menuItem.IsAlive())
				menuItem.SetChecked(true);
		}

		protected override void OnDisplayedPageChanged(Page newPage, Page oldPage)
		{
			base.OnDisplayedPageChanged(newPage, oldPage);

			oldPage?.PropertyChanged -= OnDisplayedElementPropertyChanged;

			newPage?.PropertyChanged += OnDisplayedElementPropertyChanged;

			if (newPage is not null && !_menuSetup)
			{
				SetupMenu();
			}

			UpdateTabBarVisibility();
		}

		protected virtual bool OnItemSelected(IMenuItem item)
		{
			var id = item.ItemId;
			if (id == MoreTabId)
			{
				_nativeMoreRegistrations.Clear();
				DisposeMoreItemViews();
				_bottomSheetDialog = CreateMoreBottomSheet(
					(Action<int, BottomSheetDialog>)OnMoreItemSelected);
				_bottomSheetDialog.Show();
				_bottomSheetDialog.DismissEvent += OnMoreSheetDismissed;
				if (_bottomSheetDialog.Window?.DecorView is AView dialogView)
				{
					_nativeMoreRegistrations.Register(
						ShellItem,
						dialogView,
						NativeElementRoles.ShellTabOverflow,
						NativeElementDiscriminators.RealizedView);
				}
				foreach (var (owner, view) in _moreItemViews)
				{
					_nativeMoreRegistrations.Register(
						owner,
						view,
						NativeElementRoles.ShellTabOverflow,
						NativeElementDiscriminators.OverflowRow);
				}
			}
			else
			{
				var shellSection = ((IShellItemController)ShellItem).GetItems()[id];
				if (item.IsChecked)
				{
					OnTabReselected(shellSection);
				}
				else
				{
					return ChangeSection(shellSection);
				}
			}

			return true;
		}

		void OnMoreItemSelected(int shellSectionIndex, BottomSheetDialog dialog)
		{
			OnMoreItemSelected(ShellItemController.GetItems()[shellSectionIndex], dialog);
		}

		protected virtual void OnMoreItemSelected(ShellSection shellSection, BottomSheetDialog dialog)
		{
			if (shellSection == ShellSection && RuntimeFeature.IsShellTabReselectionEnabled)
				OnTabReselected(shellSection);
			else
				ChangeSection(shellSection);

			dialog.Dismiss(); //should trigger OnMoreSheetDismissed, which will clean up the dialog
			if (dialog != _bottomSheetDialog) //should never be true, but just in case, prevent a leak
				dialog.Dispose();
		}

		static List<(string title, ImageSource icon, bool tabEnabled)> CreateTabList(
			IReadOnlyList<ShellSection> shellItems)
		{
			var items = new List<(string title, ImageSource icon, bool tabEnabled)>();

			for (int i = 0; i < shellItems.Count; i++)
			{
				var item = shellItems[i];
				items.Add((item.Title, item.Icon, item.IsEnabled));
			}
			return items;
		}

		protected virtual void OnMoreSheetDismissed(object sender, EventArgs e)
		{
			OnShellSectionChanged();
			_nativeMoreRegistrations.Clear();

			if (_bottomSheetDialog is not null)
			{
				_bottomSheetDialog.DismissEvent -= OnMoreSheetDismissed;
				_bottomSheetDialog.Dispose();
				_bottomSheetDialog = null;
			}
			DisposeMoreItemViews();
		}

		void DisposeMoreItemViews()
		{
			foreach (var (_, view) in _moreItemViews)
				view.Dispose();
			_moreItemViews.Clear();
		}

		protected override void OnShellItemsChanged(object sender, NotifyCollectionChangedEventArgs e)
		{
			_tabRegistrationGeneration++;
			_nativeMoreRegistrations.Clear();
			DisposeMoreItemViews();
			if (_bottomSheetDialog is not null)
			{
				_bottomSheetDialog.DismissEvent -= OnMoreSheetDismissed;
				if (_bottomSheetDialog.IsShowing)
					_bottomSheetDialog.Dismiss();
				_bottomSheetDialog.Dispose();
				_bottomSheetDialog = null;
			}

			if (e.Action == NotifyCollectionChangedAction.Reset)
			{
				_nativeTabRegistrations.Clear();
				_registeredMenuItems.Clear();
				if (_bottomView is not null)
				{
					_nativeTabRegistrations.Register(
						ShellItem,
						_bottomView,
						NativeElementRoles.ShellTab,
						NativeElementDiscriminators.TabBar);
				}
			}
			else if (e.OldItems is not null)
			{
				foreach (ShellSection oldItem in e.OldItems)
					_nativeTabRegistrations.UnregisterOwner(oldItem);
			}

			base.OnShellItemsChanged(sender, e);

			SetupMenu();
		}

		protected override void OnShellSectionPropertyChanged(object sender, PropertyChangedEventArgs e)
		{
			base.OnShellSectionPropertyChanged(sender, e);

			if (e.Is(ShellSection.CurrentItemProperty))
			{
				UpdateTabBarAutomationIds();
			}
			else if (e.IsOneOf(BaseShellItem.TitleProperty, BaseShellItem.IconProperty, BaseShellItem.IsEnabledProperty))
			{
				var shellSection = (ShellSection)sender;
				var index = ((IShellItemController)ShellItem).GetItems().IndexOf(shellSection);

				var itemCount = ((IShellItemController)ShellItem).GetItems().Count;
				var maxItems = Math.Min(_bottomView.MaxItemCount, BottomNavigationViewUtils.MaxBottomNavigationItems);
				IMenuItem menuItem = null;

				if (!(itemCount > maxItems && index > maxItems - 2))
				{
					menuItem = _bottomView.Menu.FindItem(index);
				}

				if (menuItem is not null)
				{
					if (e.Is(BaseShellItem.IsEnabledProperty))
					{
						UpdateShellSectionEnabled(shellSection, menuItem);
					}
					else if (e.Is(BaseShellItem.IconProperty))
					{
						_updateMenuItemIcon = menuItem;
					}
					else if (e.Is(BaseShellItem.TitleProperty))
					{
						_updateMenuItemTitle = menuItem;
					}
				}

				// This is primarily used so that `SetupMenu` is still called when the
				// title and icon property change calls happen. We don't want to break users
				// that are dependent on that behavior
				if (e.IsOneOf(BaseShellItem.IconProperty, BaseShellItem.TitleProperty))
				{
					try
					{
						_updateMenuItemSource = shellSection;
						SetupMenu();
					}
					finally
					{
						_updateMenuItemIcon = null;
						_updateMenuItemTitle = null;
						_updateMenuItemSource = null;
					}
				}
			}
			else if (e.IsOneOf(BaseShellItem.BadgeTextProperty, BaseShellItem.BadgeColorProperty, BaseShellItem.BadgeTextColorProperty))
			{
				var shellSection = (ShellSection)sender;
				var index = ((IShellItemController)ShellItem).GetItems().IndexOf(shellSection);

				if (index < 0)
					return;

				var itemCount = ((IShellItemController)ShellItem).GetItems().Count;
				var maxItems = _bottomView.MaxItemCount;

				if (!(itemCount > maxItems && index > maxItems - 2))
				{
					UpdateShellSectionBadge(shellSection, index);
				}
			}
		}

		protected virtual void OnTabReselected(ShellSection shellSection)
		{
			ShellItem?.SendTabReselectedAsync(shellSection).FireAndForget(ShellItem?.Handler);
		}

		protected virtual void ResetAppearance() => _appearanceTracker.ResetAppearance(_bottomView);

		protected virtual void SetupMenu(IMenu menu, int maxBottomItems, ShellItem shellItem)
		{
			if ((_updateMenuItemIcon is not null || _updateMenuItemTitle is not null) &&
				_menuSetup &&
				_updateMenuItemSource is not null &&
				_bottomView.IsAlive() &&
				_bottomView.IsAttachedToWindow)
			{
				if (_updateMenuItemIcon is not null)
				{
					var menuItem = _updateMenuItemIcon;
					var shellSection = _updateMenuItemSource;
					_updateMenuItemSource = null;
					_updateMenuItemIcon = null;

					UpdateShellSectionIcon(shellSection, menuItem);
					return;
				}
				else if (_updateMenuItemTitle is not null)
				{
					var menuItem = _updateMenuItemTitle;
					var shellSection = _updateMenuItemSource;
					_updateMenuItemSource = null;
					_updateMenuItemIcon = null;

					UpdateShellSectionTitle(shellSection, menuItem);
					return;
				}
			}

			if (DisplayedPage is null && !_menuSetup)
				return;

			if (ShellItemController.ShowTabs)
			{
				_menuSetup = true;
				var shellSections = ShellItemController.GetItems().ToList();
				var currentIndex = shellSections.IndexOf(ShellSection);
				var items = CreateTabList(shellSections);

				BottomNavigationViewUtils.SetupMenu(
					menu,
					maxBottomItems,
					items,
					currentIndex,
					_bottomView,
					MauiContext,
					menuItems => RegisterBottomMenuItems(menuItems, shellSections));

				UpdateAllBadges();
			}

			UpdateTabBarVisibility();
		}

		void RegisterBottomMenuItems(
			IReadOnlyList<IMenuItem> menuItems,
			IReadOnlyList<ShellSection> shellSections)
		{
			var registrationItems = new List<(IMenuItem MenuItem, object Owner, bool IsMoreItem)>();
			foreach (var previousMenuItem in _registeredMenuItems)
			{
				if (!menuItems.Any(current => ReferenceEquals(current, previousMenuItem)))
					_nativeTabRegistrations.Unregister(previousMenuItem);
			}

			_registeredMenuItems.Clear();
			_registeredMenuItems.AddRange(menuItems);

			foreach (var menuItem in menuItems)
			{
				var isMoreItem = menuItem.ItemId == MoreTabId;
				if (!isMoreItem && (menuItem.ItemId < 0 || menuItem.ItemId >= shellSections.Count))
					continue;

				object owner = isMoreItem
					? (object)ShellItem
					: shellSections[menuItem.ItemId];
				registrationItems.Add((menuItem, owner, isMoreItem));
				_nativeTabRegistrations.Register(
					owner,
					menuItem,
					isMoreItem ? NativeElementRoles.ShellTabOverflow : NativeElementRoles.ShellTab,
					NativeElementDiscriminators.LogicalModel);
			}

			var registrationGeneration = ++_tabRegistrationGeneration;
			_bottomView.Post(() =>
			{
				if (registrationGeneration != _tabRegistrationGeneration ||
					_bottomView is null ||
					!_bottomView.IsAlive())
					return;

				var retainedElements = new List<object> { _bottomView };
				foreach (var registrationItem in registrationItems)
					retainedElements.Add(registrationItem.MenuItem);
				if (_bottomView?.GetChildAt(0) is ViewGroup menuView)
				{
					var count = Math.Min(menuView.ChildCount, registrationItems.Count);
					for (int index = 0; index < count; index++)
					{
						var registrationItem = registrationItems[index];
						if (menuView.GetChildAt(index) is AView itemView)
						{
							retainedElements.Add(itemView);
							_nativeTabRegistrations.RegisterExclusive(
								registrationItem.Owner,
								itemView,
								registrationItem.IsMoreItem ? NativeElementRoles.ShellTabOverflow : NativeElementRoles.ShellTab,
								NativeElementDiscriminators.RealizedView);
						}
					}
				}

				_nativeTabRegistrations.Retain(retainedElements);
			});
		}

		protected virtual void UpdateShellSectionIcon(ShellSection shellSection, IMenuItem menuItem)
		{
			var source = shellSection.Icon;
			var index = ShellItemController.GetItems().IndexOf(shellSection);
			if (index < 0)
				return;

			var iconUpdateIsCurrent = BottomNavigationViewUtils.BeginMenuIconUpdate(_bottomView, index);
			BottomNavigationViewUtils.SetMenuItemIcon(
				menuItem,
				source,
				MauiContext,
				() =>
					iconUpdateIsCurrent() &&
					ReferenceEquals(shellSection.Icon, source) &&
					index >= 0 &&
					index < _registeredMenuItems.Count &&
					ReferenceEquals(_registeredMenuItems[index], menuItem))
				.FireAndForget(e => MauiContext?.CreateLogger<ShellItemRenderer>()?
						.LogWarning(e, "Failed to Update Shell Section Icon"));
		}

		protected virtual void UpdateShellSectionTitle(ShellSection shellSection, IMenuItem menuItem)
		{
			BottomNavigationViewUtils.SetMenuItemTitle(menuItem, shellSection.Title);
		}

		protected virtual void UpdateShellSectionEnabled(ShellSection shellSection, IMenuItem menuItem)
		{
			bool tabEnabled = shellSection.IsEnabled;
			if (menuItem.IsEnabled != tabEnabled)
				menuItem.SetEnabled(tabEnabled);
		}

		/// <summary>
		/// Updates the badge on a bottom navigation tab for the given shell section.
		/// </summary>
		protected virtual void UpdateShellSectionBadge(ShellSection shellSection, int index)
		{
			if (_bottomView is null || !_bottomView.IsAlive())
				return;

			var badgeText = shellSection.BadgeText;
			var menuItemId = index;

			if (badgeText is null)
			{
				_bottomView.RemoveBadge(menuItemId);
			}
			else
			{
				var badgeColor = shellSection.BadgeColor;

				// Remove and recreate badge when clearing color to reset to platform default
				if (badgeColor is null)
				{
					_bottomView.RemoveBadge(menuItemId);
				}

				var badge = _bottomView.GetOrCreateBadge(menuItemId);
				if (badgeText.Length > 0)
					badge.Text = badgeText;
				else
					badge.ClearNumber(); // Empty string shows as dot indicator

				if (badgeColor is not null)
				{
					badge.BackgroundColor = badgeColor.ToPlatform();
				}

				var badgeTextColor = shellSection.BadgeTextColor;
				if (badgeTextColor is not null)
				{
					badge.BadgeTextColor = badgeTextColor.ToPlatform();
				}
			}
		}

		void UpdateAllBadges()
		{
			if (_bottomView is null || !_bottomView.IsAlive())
				return;

			var items = ((IShellItemController)ShellItem).GetItems();
			var maxItems = _bottomView.MaxItemCount;

			if (items.Count == 0 || maxItems <= 0)
				return;

			var hasOverflow = items.Count > maxItems;

			// When overflow exists, index maxItems - 1 is the "More" tab.
			// Only update badges for actual sections shown as tabs.
			var lastIndexToUpdate = hasOverflow ? maxItems - 2 : Math.Min(items.Count, maxItems) - 1;

			for (int i = 0; i <= lastIndexToUpdate; i++)
			{
				UpdateShellSectionBadge(items[i], i);
			}

			// Ensure the "More" tab itself does not display a badge
			if (hasOverflow)
			{
				_bottomView.RemoveBadge(maxItems - 1);
			}
		}

		void OnDisplayedElementPropertyChanged(object sender, PropertyChangedEventArgs e)
		{
			if (e.PropertyName == Shell.TabBarIsVisibleProperty.PropertyName)
				RefreshTabBarVisibility();
		}

		internal override void RefreshTabBarVisibility()
		{
			if (!_menuSetup)
				SetupMenu();

			UpdateTabBarVisibility();
		}

		void SetupMenu()
		{
			using (var menu = _bottomView.Menu)
				SetupMenu(menu, _bottomView.MaxItemCount, ShellItem);

			if (ShellItem is TabBar && ShellItemController.ShowTabs)
			{
				UpdateTabBarAutomationIds();
			}
		}

		void UpdateTabBarAutomationIds()
		{
			SetAutomationIdAccessibilityDelegate(_bottomView, ShellItem.AutomationId);

			var shellItems = ((IShellItemController)ShellItem).GetItems();
			var visibleItemCount = shellItems.Count > _bottomView.MaxItemCount
				? _bottomView.MaxItemCount - 1
				: shellItems.Count;

			for (int i = 0; i < visibleItemCount; i++)
			{

				// Get the native view corresponding to this menu item
				var itemView = _bottomView.FindViewById(i);

				if (itemView is not null)
				{
					SetAutomationIdAccessibilityDelegate(itemView, GetAutomationId(shellItems[i]));
				}
			}
		}

		static string GetAutomationId(ShellSection shellSection) =>
			shellSection.AutomationId ?? shellSection.CurrentItem?.AutomationId;

		static void SetAutomationIdAccessibilityDelegate(AView view, string automationId)
		{
			var currentDelegate = ViewCompat.GetAccessibilityDelegate(view);
			var originalDelegate = currentDelegate is AutomationIdAccessibilityDelegate automationIdDelegate
				? automationIdDelegate.WrappedDelegate
				: currentDelegate;

			ViewCompat.SetAccessibilityDelegate(
				view,
				string.IsNullOrEmpty(automationId)
					? originalDelegate
					: new AutomationIdAccessibilityDelegate(automationId, originalDelegate));
		}

		protected virtual void UpdateTabBarVisibility()
		{
			if (DisplayedPage is null)
				return;

			var showTabs = ShellItemController.ShowTabs;
			var wasGone = _bottomView.Visibility == ViewStates.Gone;

			_bottomView.Visibility = showTabs ? ViewStates.Visible : ViewStates.Gone;

			// After a Gone → Visible TabBar transition Android does not automatically re-dispatch
			// window insets to child views, leaving the displayed page with stale bottom padding
			// that creates empty space above the TabBar. Re-request insets after the layout pass
			// so safe-area padding is recalculated against the updated content bounds.
			if (wasGone && showTabs && DisplayedPage.Handler is IPlatformViewHandler { PlatformView: { } platformView })
			{
				platformView.Post(() =>
				{
					if (platformView.IsAttachedToWindow)
						ViewCompat.RequestApplyInsets(platformView);
				});
			}

			if (_shellAppearance is not null && !_appearanceSet)
			{
				SetAppearance(_shellAppearance);
			}
		}
	}
	
	sealed class AutomationIdAccessibilityDelegate : AccessibilityDelegateCompatWrapper
	{
		readonly string _automationId;

		public AutomationIdAccessibilityDelegate(string automationId, AccessibilityDelegateCompat originalDelegate)
			: base(originalDelegate)
		{
			_automationId = automationId;
		}

		public override void OnInitializeAccessibilityNodeInfo(
			AView host,
			AccessibilityNodeInfoCompat info)
		{
			base.OnInitializeAccessibilityNodeInfo(host, info);
			info.ViewIdResourceName = $"{host.Context.PackageName}:id/{_automationId}";
		}
	}
}