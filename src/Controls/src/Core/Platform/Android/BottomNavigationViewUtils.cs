#nullable disable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Android.Content;
using Android.Content.Res;
using Android.Graphics.Drawables;
using Android.Views;
using Android.Widget;
using Google.Android.Material.BottomNavigation;
using Google.Android.Material.BottomSheet;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Graphics;
using AColor = Android.Graphics.Color;
using ALabelVisibilityMode = Google.Android.Material.BottomNavigation.LabelVisibilityMode;
using AView = Android.Views.View;
using ColorStateList = Android.Content.Res.ColorStateList;
using IMenu = Android.Views.IMenu;
using LP = Android.Views.ViewGroup.LayoutParams;
using Orientation = Android.Widget.Orientation;
using Typeface = Android.Graphics.Typeface;
using TypefaceStyle = Android.Graphics.TypefaceStyle;

namespace Microsoft.Maui.Controls.Platform
{
	public static class BottomNavigationViewUtils
	{
		internal const int MoreTabId = 99;
		static readonly ConditionalWeakTable<BottomNavigationView, MenuGeneration> s_menuGenerations =
			new ConditionalWeakTable<BottomNavigationView, MenuGeneration>();

		/// <summary>
		/// Maximum number of items allowed in the bottom navigation bar.
		/// Newer versions of the Xamarin.Google.Android.Material package report
		/// <c>BottomNavigationView.MaxItemCount</c> as 6, whereas older versions returned 5.
		/// Clamped to 5 for consistent behavior regardless of the Material library version.
		/// See https://github.com/dotnet/maui/pull/33450
		/// </summary>
		internal const int MaxBottomNavigationItems = 5;

		internal static void UpdateActiveIndicatorColor(BottomNavigationView bottomNavigationView)
		{
			if (!RuntimeFeature.IsMaterial3Enabled || bottomNavigationView is null)
			{
				return;
			}

			bottomNavigationView.ItemActiveIndicatorColor = ColorStateList.ValueOf(new AColor(GetThemeAttrColor(bottomNavigationView.Context, Resource.Attribute.colorSecondaryContainer)));
		}

		static int GetThemeAttrColor(Context context, int attr)
		{
			var requestedTheme = Application.Current?.RequestedTheme;
			if (requestedTheme is not AppTheme.Dark and not AppTheme.Light)
			{
				return context.GetThemeAttrColor(attr);
			}

			using var configuration = new Configuration(context.Resources?.Configuration);
			configuration.UiMode = (configuration.UiMode & ~UiMode.NightMask) | (requestedTheme == AppTheme.Dark ? UiMode.NightYes : UiMode.NightNo);

			using var configuredContext = context.CreateConfigurationContext(configuration);
			configuredContext.SetTheme(Resource.Style.Maui_Material3_Theme_NoActionBar);
			return configuredContext.GetThemeAttrColor(attr);
		}

		public static Drawable CreateItemBackgroundDrawable()
		{
			var stateList = ColorStateList.ValueOf(Colors.Black.MultiplyAlpha(0.2f).ToPlatform());
			var colorDrawable = new ColorDrawable(AColor.White);
			return new RippleDrawable(stateList, colorDrawable, null);
		}

		internal static Drawable CreateItemBackgroundDrawable(Context context)
		{
			if (!RuntimeFeature.IsMaterial3Enabled)
			{
				return CreateItemBackgroundDrawable();
			}

			var rippleColor = new AColor(context.GetThemeAttrColor(Resource.Attribute.colorOnSurface, 0.10f));
			var stateList = ColorStateList.ValueOf(rippleColor);
			return new RippleDrawable(stateList, new ColorDrawable(AColor.Transparent), null);
		}

		internal static void UpdateEnabled(bool tabEnabled, IMenuItem menuItem)
		{
			if (menuItem.IsEnabled != tabEnabled)
				menuItem.SetEnabled(tabEnabled);
		}

		internal static Task SetupMenuItem(
			(string title, ImageSource icon, bool tabEnabled) item,
			IMenu menu,
			int index,
			IMauiContext mauiContext,
			Func<bool> isCurrent,
			out IMenuItem menuItem,
			Action<IMenuItem> onIconLoaded = null)
		{
			Task returnValue;
			using var title = new Java.Lang.String(item.title);
			menuItem = menu.Add(0, index, 0, title);
			returnValue = SetMenuItemIcon(
				menuItem,
				item.icon,
				mauiContext,
				isCurrent,
				onIconLoaded);
			UpdateEnabled(item.tabEnabled, menuItem);

			return returnValue;
		}

		internal static async void SetupMenu(
			IMenu menu,
			int maxBottomItems,
			List<(string title, ImageSource icon, bool tabEnabled)> items,
			int currentIndex,
			BottomNavigationView bottomView,
			IMauiContext mauiContext,
			Action<IReadOnlyList<IMenuItem>> menuItemsUpdated = null,
			Action<IMenuItem> onIconLoaded = null,
			Func<bool> shouldContinue = null)
		{
			maxBottomItems = Math.Min(maxBottomItems, MaxBottomNavigationItems);
			Context context = mauiContext.Context;
			var generation = s_menuGenerations.GetOrCreateValue(bottomView);
			var generationValue = Interlocked.Increment(ref generation.Value);

			List<IMenuItem> menuItems = new List<IMenuItem>();
			List<Task> loadTasks = new List<Task>();
			for (int i = 0; i < end && IsCurrentMenu(); i++)
			{
				var item = items[i];
				var isCurrent = CreateMenuIconValidator(generation, generationValue, i);

				IMenuItem menuItem;
				if (i >= menu.Size())
					loadTasks.Add(SetupMenuItem(
						item,
						menu,
						i,
						mauiContext,
						isCurrent,
						out menuItem,
						onIconLoaded));
				else
				{
					menu.RemoveItem(menu.GetItem(menu.Size() - 1).ItemId);
				}

				int numberOfMenuItems = items.Count;
				bool showMore = numberOfMenuItems > maxBottomItems;
				int end = showMore ? maxBottomItems - 1 : numberOfMenuItems;

				for (int i = 0; i < end; i++)
				{
					var item = items[i];
					var isCurrent = CreateMenuIconValidator(generation, generationValue, i);

					IMenuItem menuItem;
					if (i >= menu.Size())
						loadTasks.Add(SetupMenuItem(
							item,
							menu,
							i,
							mauiContext,
							isCurrent,
							out menuItem,
							onIconLoaded));
					else
					{
						SetMenuItemTitle(menuItem, item.title);
						loadTasks.Add(SetMenuItemIcon(
							menuItem,
							item.icon,
							mauiContext,
							isCurrent,
							onIconLoaded));
						// Reapply enabled state since this IMenuItem is being reused, not recreated.
						UpdateEnabled(item.tabEnabled, menuItem);
					}

					if (i == currentIndex)
						menuItem.SetChecked(true);

					menuItems.Add(menuItem);
				}

				if (!IsCurrentMenu())
					break;

				// Setting SelectedItemId invokes item listeners, even during menu synchronization.
				if (i == currentIndex)
					menuItem.SetChecked(true);

				menuItems.Add(menuItem);
			}

			if (!IsCurrentMenu())
			{
				await ObserveIconLoads();
				return;
			}

			var menuSize = menu.Size();
			IMenuItem moreMenuItem = null;
			if (showMore && menu.GetItem(menuSize - 1).ItemId != MoreTabId)
			{
				var moreString = context.Resources.GetText(Resource.String.overflow_tab_title);
				if (menuSize == maxBottomItems)
					menu.RemoveItem(menu.GetItem(menuSize - 1).ItemId);
				moreMenuItem = menu.Add(0, MoreTabId, 0, moreString);
				menuItems.Add(moreMenuItem);

				moreMenuItem.SetIcon(Resource.Drawable.abc_ic_menu_overflow_material);
			}
			else if (showMore)
			{
				// The More item already exists (reused, not recreated) — still need to
				// reapply its selected state below in case currentIndex has changed.
				moreMenuItem = menu.GetItem(menuSize - 1);
			}

			if (moreMenuItem is not null)
			{
				if (!menuItems.Contains(moreMenuItem))
					menuItems.Add(moreMenuItem);

					moreMenuItem.SetIcon(Resource.Drawable.abc_ic_menu_overflow_material);
				}
				else if (showMore)
				{
					// The More item already exists (reused, not recreated) — still need to
					// reapply its selected state below in case currentIndex has changed.
					moreMenuItem = menu.GetItem(menuSize - 1);
				}

				if (moreMenuItem is not null)
				{
					if (!menuItems.Contains(moreMenuItem))
						menuItems.Add(moreMenuItem);

					if (currentIndex >= maxBottomItems - 1)
					{
						// Use SetChecked only — setting SelectedItemId would trigger ShowMoreBottomSheet().
						moreMenuItem.SetChecked(true);
					}
				}
			}
			finally
			{
				presenter?.SetUpdateSuspended(false);
				// Without a change of the item count, an update keeps the item views; with one (or before the first build),
				// only a full rebuild creates them
				presenter?.UpdateMenuView(menu.Size() != initialItemCount);
			}

			bottomView.SetShiftMode(false, false);

			// When the item count changed, the menu view has just re-created its item views, which drops the per-item tint of
			// icons that were already loaded (kept or loaded synchronously above), so tint them again
			if (onIconLoaded is not null)
			{
				for (int i = 0; i < menuItems.Count; i++)
				{
					if (menuItems[i].Icon is not null)
						onIconLoaded(menuItems[i]);
				}
			}

			menuItemsUpdated?.Invoke(menuItems);

			await ObserveIconLoads();

			bool IsCurrentMenu() => Volatile.Read(ref generation.Value) == generationValue &&
				shouldContinue?.Invoke() != false;

			async Task ObserveIconLoads()
			{
				if (loadTasks.Count == 0)
					return;

				try
				{
					await Task.WhenAll(loadTasks);
				}
				catch (Exception ex)
				{
					// SetupMenu is async void; observe failures even if population was interrupted.
					System.Diagnostics.Debug.WriteLine($"SetupMenu: one or more icon loads failed: {ex}");
				}
			}
		}

		internal static void SetMenuItemTitle(IMenuItem menuItem, string title)
		{
			using var jTitle = new Java.Lang.String(title);
			menuItem.SetTitle(jTitle);
		}

		static readonly ConditionalWeakTable<IMenuItem, object> s_pendingIconRequests = new();

		internal static bool InvalidatePendingMenuIcon(IMenuItem menuItem) =>
			s_pendingIconRequests.Remove(menuItem);

		internal static async Task SetMenuItemIcon(
			IMenuItem menuItem,
			ImageSource source,
			IMauiContext context,
			Func<bool> isCurrent = null,
			Action<IMenuItem> onIconLoaded = null,
			bool allowReuse = false)
		{
			if (!menuItem.IsAlive() || isCurrent?.Invoke() == false)
				return;

			if (source is null)
			{
				InvalidatePendingMenuIcon(menuItem);
				// Clear any stale icon left on this (possibly reused) menu item.
				menuItem.SetIcon(null);
				onIconLoaded?.Invoke(menuItem);
				return;
			}

			var request = new object();
			s_pendingIconRequests.AddOrUpdate(menuItem, request);

			// Exceptions are intentionally allowed to propagate here (not swallowed) so
			// callers can observe/log failures via the returned Task — e.g. the legacy
			// ShellItemRenderer.UpdateShellSectionIcon relies on FireAndForget's error
			// handler seeing a faulted Task. SetupMenu (the other caller) guards its own
			// async-void boundary separately when awaiting these tasks.
			try
			{
				var provider = context.Services.GetRequiredService<IImageSourceServiceProvider>();
				var imageSourceService = provider.GetRequiredImageSourceService(source);
				var result = await imageSourceService.GetDrawableAsync(source, context.Context);

				if (menuItem.IsAlive() && isCurrent?.Invoke() != false && IsPending())
				{
					menuItem.SetIcon(result?.Value);
					// Reapply per-item tint (e.g. to preserve a FontImageSource's own Color).
					onIconLoaded?.Invoke(menuItem);
				}
			}
			finally
			{
				if (IsPending())
					InvalidatePendingMenuIcon(menuItem);
			}

			bool IsPending() => s_pendingIconRequests.TryGetValue(menuItem, out var pending) &&
				ReferenceEquals(pending, request);
		}

		internal static Func<bool> BeginMenuIconUpdate(
			BottomNavigationView bottomView,
			int itemId)
		{
			var generation = s_menuGenerations.GetOrCreateValue(bottomView);
			var generationValue = Volatile.Read(ref generation.Value);
			var itemGeneration = generation.ItemValues.AddOrUpdate(
				itemId,
				1,
				static (_, current) => current + 1);
			return CreateMenuIconValidator(
				generation,
				generationValue,
				itemId,
				itemGeneration);
		}

		static Func<bool> CreateMenuIconValidator(
			MenuGeneration generation,
			int generationValue,
			int itemId)
		{
			var itemGeneration = generation.ItemValues.GetOrAdd(itemId, 0);
			return CreateMenuIconValidator(generation, generationValue, itemId, itemGeneration);
		}

		static Func<bool> CreateMenuIconValidator(
			MenuGeneration generation,
			int generationValue,
			int itemId,
			int itemGeneration)
		{
			return () =>
				Volatile.Read(ref generation.Value) == generationValue &&
				generation.ItemValues.TryGetValue(itemId, out var currentItemGeneration) &&
				currentItemGeneration == itemGeneration;
		}

		sealed class MenuGeneration
		{
			public int Value;
			public ConcurrentDictionary<int, int> ItemValues { get; } =
				new ConcurrentDictionary<int, int>();
		}

		public static BottomSheetDialog CreateMoreBottomSheet(
			Action<int, BottomSheetDialog> selectCallback,
			IMauiContext mauiContext,
			List<(string title, ImageSource icon, bool tabEnabled)> items)
		{
			return CreateMoreBottomSheet(selectCallback, mauiContext, items, MaxBottomNavigationItems);
		}

		internal static BottomSheetDialog CreateMoreBottomSheet(
			Action<int, BottomSheetDialog> selectCallback,
			IMauiContext mauiContext,
			List<(string title, ImageSource icon, bool tabEnabled)> items,
			int maxItemCount,
			Action<int, AView> rowCreated = null,
			Action<global::Android.Views.View, int> setAutomationId = null)
		{
			maxItemCount = Math.Min(maxItemCount, MaxBottomNavigationItems);
			var context = mauiContext.Context;
			var bottomSheetDialog = new BottomSheetDialog(context);
			var bottomSheetLayout = new LinearLayout(context);
			using (var bottomShellLP = new LP(LP.MatchParent, LP.WrapContent))
				bottomSheetLayout.LayoutParameters = bottomShellLP;
			bottomSheetLayout.Orientation = Orientation.Vertical;

			// handle the more tab
			for (int i = maxItemCount - 1; i < items.Count; i++)
			{
				var i_local = i;
				var shellContent = items[i];
				var innerLayout = new LinearLayout(context);
				innerLayout.ClipToOutline = true;
				innerLayout.SetBackground(CreateItemBackgroundDrawable(context));
				innerLayout.SetPadding(0, (int)context.ToPixels(6), 0, (int)context.ToPixels(6));
				innerLayout.Orientation = Orientation.Horizontal;
				using (var param = new LP(LP.MatchParent, LP.WrapContent))
					innerLayout.LayoutParameters = param;

				// technically the unhook isn't needed
				// we dont even unhook the events that dont fire
				void clickCallback(object s, EventArgs e)
				{
					selectCallback(i_local, bottomSheetDialog);
					if (!innerLayout.IsDisposed())
						innerLayout.Click -= clickCallback;
				}
				innerLayout.Click += clickCallback;
				setAutomationId?.Invoke(innerLayout, i_local);
				var image = new ImageView(context);
				var lp = new LinearLayout.LayoutParams((int)context.ToPixels(32), (int)context.ToPixels(32))
				{
					LeftMargin = (int)context.ToPixels(20),
					RightMargin = (int)context.ToPixels(20),
					TopMargin = (int)context.ToPixels(6),
					BottomMargin = (int)context.ToPixels(6),
					Gravity = GravityFlags.Center
				};
				image.LayoutParameters = lp;
				lp.Dispose();

				image.ImageTintList = ColorStateList.ValueOf(
					RuntimeFeature.IsMaterial3Enabled
						? new AColor(context.GetThemeAttrColor(Resource.Attribute.colorOnSurfaceVariant))
						: Colors.Black.MultiplyAlpha(0.6f).ToPlatform());

				shellContent.icon.LoadImage(mauiContext, result =>
				{
					image.SetImageDrawable(result?.Value);
				});

				innerLayout.AddView(image);

				using (var text = new TextView(context))
				{
					text.SetTypeface(Typeface.Create("sans-serif-medium", TypefaceStyle.Normal), TypefaceStyle.Normal);
					text.SetTextColor(
						RuntimeFeature.IsMaterial3Enabled
							? new AColor(context.GetThemeAttrColor(Resource.Attribute.colorOnSurface))
							: AColor.Black);
					text.Text = shellContent.title;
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
				if (rowCreated is not null)
					rowCreated(i, innerLayout);
				else
					innerLayout.Dispose();
			}

			bottomSheetDialog.SetContentView(bottomSheetLayout);
			bottomSheetLayout.Dispose();

			return bottomSheetDialog;
		}


		public static void SetShiftMode(this BottomNavigationView bottomNavigationView, bool enableShiftMode, bool enableItemShiftMode)
		{
			try
			{
#pragma warning disable XAOBS001 // Obsolete
				var menuView = bottomNavigationView.GetChildAt(0) as BottomNavigationMenuView;
				if (menuView is null)
				{
					System.Diagnostics.Debug.WriteLine("Unable to find BottomNavigationMenuView");
					return;
				}
#pragma warning restore XAOBS001 // Obsolete

#if __ANDROID_28__
				if (enableShiftMode)
					bottomNavigationView.LabelVisibilityMode = ALabelVisibilityMode.LabelVisibilityAuto;
				else
					bottomNavigationView.LabelVisibilityMode = ALabelVisibilityMode.LabelVisibilityLabeled;
#else
				var shiftMode = menuView.Class.GetDeclaredField("mShiftingMode");
				shiftMode.Accessible = true;
				shiftMode.SetBoolean(menuView, enableShiftMode);
				shiftMode.Accessible = false;
				shiftMode.Dispose();
#endif
				for (int i = 0; i < menuView.ChildCount; i++)
				{
					var child = menuView.GetChildAt(i);
#pragma warning disable XAOBS001 // Obsolete
					var item = child as BottomNavigationItemView;
#pragma warning restore XAOBS001 // Obsolete
					if (item != null)
					{
#if __ANDROID_28__
						item.SetShifting(enableItemShiftMode);
#else
						item.SetShiftingMode(enableItemShiftMode);
#endif
						item.SetChecked(item.ItemData.IsChecked);
					}
				}
				menuView.UpdateMenuView();
			}
			catch (Exception ex)
			{
				System.Diagnostics.Debug.WriteLine($"Unable to set shift mode: {ex}");
			}
		}
	}
}