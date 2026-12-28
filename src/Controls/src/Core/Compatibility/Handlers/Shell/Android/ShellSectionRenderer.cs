#nullable disable
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using Android.OS;
using Android.Runtime;
using Android.Views;
using AndroidX.AppCompat.App;
using AndroidX.AppCompat.Widget;
using AndroidX.CoordinatorLayout.Widget;
using AndroidX.Core.View;
using AndroidX.Fragment.App;
using AndroidX.ViewPager.Widget;
using AndroidX.ViewPager2.Widget;
using Google.Android.Material.AppBar;
using Google.Android.Material.Tabs;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Controls.Diagnostics;
using Microsoft.Maui.Platform;
using AToolbar = AndroidX.AppCompat.Widget.Toolbar;
using AView = Android.Views.View;

namespace Microsoft.Maui.Controls.Platform.Compatibility
{
	public class ShellSectionRenderer : Fragment, IShellSectionRenderer//, ViewPager.IOnPageChangeListener
		, AView.IOnClickListener, IShellObservableFragment, IAppearanceObserver, TabLayoutMediator.ITabConfigurationStrategy
	{
		#region ITabConfigurationStrategy

		void TabLayoutMediator.ITabConfigurationStrategy.OnConfigureTab(TabLayout.Tab tab, int position)
		{
			var shellContent = SectionController.GetItems()[position];
			tab.SetText(new String(shellContent.Title));
			if (tab.View is AView tabView)
			{
				_nativeTabRegistrations.RegisterExclusive(
					shellContent,
					tabView,
					NativeElementRoles.ShellTab,
					NativeElementDiscriminators.RealizedView);
			}
		}

		void UpdateCurrentItem(ShellContent content)
		{
			if (_toolbarTracker == null)
				return;

			var page = ((IShellContentController)content).GetOrCreateContent();
			if (page == null)
				throw new ArgumentNullException(nameof(page), "Shell Content Page is Null");

			ShellSection.SetValueFromRenderer(ShellSection.CurrentItemProperty, content);
			_toolbarTracker.Page = page;
		}

		#endregion IOnPageChangeListener

		#region IAppearanceObserver

		void IAppearanceObserver.OnAppearanceChanged(ShellAppearance appearance)
		{
			if (appearance == null)
				ResetAppearance();
			else
				SetAppearance(appearance);
		}

		#endregion IAppearanceObserver

		#region IOnClickListener

		void AView.IOnClickListener.OnClick(AView v)
		{
		}

		#endregion IOnClickListener

		readonly IShellContext _shellContext;
		readonly List<ShellContent> _subscribedContents = new();
		CoordinatorLayout _rootView;
		bool _selecting;
		TabLayout _tablayout;
		IShellTabLayoutAppearanceTracker _tabLayoutAppearanceTracker;
		AToolbar _toolbar;
		IShellToolbarAppearanceTracker _toolbarAppearanceTracker;
		IShellToolbarTracker _toolbarTracker;
		ViewPager2 _viewPager;
		bool _disposed;
		readonly NativeElementRegistrationSet _nativeTabRegistrations = new NativeElementRegistrationSet();
		IShellController ShellController => _shellContext.Shell;
		public event EventHandler AnimationFinished;
		Fragment IShellObservableFragment.Fragment => this;
		public ShellSection ShellSection { get; set; }
		protected IShellContext ShellContext => _shellContext;
		IShellSectionController SectionController => (IShellSectionController)ShellSection;
		IMauiContext MauiContext => ShellContext.Shell.Handler.MauiContext;
		Toolbar _shellToolbar;

		public ShellSectionRenderer(IShellContext shellContext)
		{
			_shellContext = shellContext;
		}


		public override AView OnCreateView(LayoutInflater inflater, ViewGroup container, Bundle savedInstanceState)
		{
			var shellSection = ShellSection;
			if (shellSection == null)
				return null;

			if (shellSection.CurrentItem == null)
				throw new InvalidOperationException($"Content not found for active {shellSection}. Title: {shellSection.Title}. Route: {shellSection.Route}.");

			var context = Context;
			var root = PlatformInterop.CreateShellCoordinatorLayout(context);
			var appbar = PlatformInterop.CreateShellAppBar(context, Resource.Attribute.appBarLayoutStyle, root);

			MauiWindowInsetListener.SetupViewWithLocalListener(root);

			int actionBarHeight = context.GetActionBarHeight();

			_shellToolbar = new Toolbar(shellSection);
			ShellToolbarTracker.ApplyToolbarChanges(_shellContext.Shell.Toolbar, _shellToolbar);
			_toolbar = (AToolbar)_shellToolbar.ToPlatform(_shellContext.Shell.FindMauiContext());
			appbar.AddView(_toolbar);
			_tablayout = PlatformInterop.CreateShellTabLayout(context, appbar, actionBarHeight);
			_nativeTabRegistrations.Register(
				shellSection,
				_tablayout,
				NativeElementRoles.ShellTab,
				NativeElementDiscriminators.TabBar);

			var pagerContext = MauiContext.MakeScoped(layoutInflater: inflater, fragmentManager: ChildFragmentManager);
			var adapter = new ShellFragmentStateAdapter(shellSection, ChildFragmentManager, pagerContext);
			var pageChangedCallback = new ViewPagerPageChanged(this);
			_viewPager = PlatformInterop.CreateShellViewPager(context, root, _tablayout, this, adapter, pageChangedCallback);

			Page currentPage = null;
			int currentIndex = -1;
			var currentItem = shellSection.CurrentItem;
			var items = SectionController.GetItems();

			while (currentIndex < 0 && items.Count > 0 && shellSection.CurrentItem != null)
			{
				currentItem = shellSection.CurrentItem;
				currentPage = ((IShellContentController)shellSection.CurrentItem).GetOrCreateContent();

				// current item hasn't changed
				if (currentItem == shellSection.CurrentItem)
					currentIndex = items.IndexOf(currentItem);
			}

			_toolbarTracker = _shellContext.CreateTrackerForToolbar(_toolbar);
			_toolbarTracker.SetToolbar(_shellToolbar);
			_toolbarTracker.Page = currentPage;

			_viewPager.CurrentItem = currentIndex;

			if (items.Count == 1)
			{
				UpdateTablayoutVisibility();
			}

			_tablayout.LayoutChange += OnTabLayoutChange;

			_tabLayoutAppearanceTracker = _shellContext.CreateTabLayoutAppearanceTracker(ShellSection);

			if (RuntimeFeature.IsMaterial3Enabled && _tabLayoutAppearanceTracker is ShellTabLayoutAppearanceTracker concreteTabLayoutAppearanceTracker)
			{
				concreteTabLayoutAppearanceTracker.CaptureNativeColors(_tablayout);
			}

			_toolbarAppearanceTracker = _shellContext.CreateToolbarAppearanceTracker();

			if (RuntimeFeature.IsMaterial3Enabled && _toolbarAppearanceTracker is ShellToolbarAppearanceTracker concreteToolbarAppearanceTracker)
			{
				concreteToolbarAppearanceTracker.CaptureNativeColors(_toolbar);
			}

			HookEvents();

			return _rootView = root;
		}

		void OnShellContentPropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
		{
			if (sender is not ShellContent shellContent)
				return;

			if (e.PropertyName == ShellContent.TitleProperty.PropertyName)
			{
				UpdateTabTitle(shellContent);
			}
			else if (AutomationPropertiesProvider.IsAccessibilityTextProperty(e))
			{
				shellContent.Dispatcher.DispatchIfRequired(() =>
				{
					if (AutomationPropertiesProvider.IsUnmaskedAccessibilityTextChange(shellContent, e))
						UpdateTabAccessibility(shellContent);
				});
			}
			else if (e.PropertyName == ShellContent.ContentProperty.PropertyName)
			{
				// The page inside this ShellContent changed — force ViewPager2 to recreate the
				// fragment so it picks up the new content.
				if (_viewPager?.Adapter is ShellFragmentStateAdapter adapter)
				{
					adapter.InvalidateShellContent(shellContent);
					SafeNotifyDataSetChanged();

					// Keep toolbar state in sync when the active tab's content page is replaced.
					if (ShellSection?.CurrentItem == shellContent && _toolbarTracker is not null)
					{
						var page = ((IShellContentController)shellContent).GetOrCreateContent();
						if (page is not null)
						{
							_toolbarTracker.Page = page;
						}
					}
				}
			}
		}

		void UpdateTabTitle(ShellContent shellContent)
		{
			if (_tablayout == null || SectionController.GetItems().Count == 0)
				return;

			int index = SectionController.GetItems().IndexOf(shellContent);
			if (index >= 0)
			{
				var tab = _tablayout.GetTabAt(index);
				tab?.SetText(new string(shellContent.Title));
			}
		}

		void UpdateTabAccessibility(ShellContent shellContent)
		{
			if (_disposed || _tablayout is null)
				return;

			var index = SectionController.GetItems().IndexOf(shellContent);
			if (index >= 0 && _tablayout.GetTabAt(index)?.View is AView tabView)
				AutomationPropertiesProvider.SetBasicContentDescription(tabView, shellContent, string.Empty);
		}

		void OnTabLayoutChange(object sender, AView.LayoutChangeEventArgs e)
		{
			if (_disposed)
				return;

			var items = SectionController.GetItems();
			for (int i = 0; i < _tablayout.TabCount; i++)
			{
				if (items.Count <= i)
					break;

				var tab = _tablayout.GetTabAt(i);

				if (tab.View != null)
				{
					AutomationPropertiesProvider.AccessibilitySettingsChanged(tab.View, items[i]);
					_nativeTabRegistrations.RegisterExclusive(
						items[i],
						tab.View,
						NativeElementRoles.ShellTab,
						NativeElementDiscriminators.RealizedView);
				}
			}
		}

		void Destroy()
		{
			_nativeTabRegistrations.Clear();

			if (_rootView != null)
			{
				// Clean up the coordinator layout and local listener first
				if (_rootView is not null)
				{
					MauiWindowInsetListener.RemoveViewWithLocalListener(_rootView);
				}

				UnhookEvents();

				_shellContext?.Shell?.Toolbar?.Handler?.DisconnectHandler();

				//_viewPager.RemoveOnPageChangeListener(this);
				var adapter = _viewPager.Adapter;
				_viewPager.Adapter = null;
				adapter.Dispose();

				_tablayout.LayoutChange -= OnTabLayoutChange;
				_toolbarAppearanceTracker.Dispose();
				_tabLayoutAppearanceTracker.Dispose();
				_toolbarTracker.Dispose();
				_tablayout.Dispose();
				_toolbar.Dispose();
				_viewPager.Dispose();
				_rootView.Dispose();
			}

			_toolbarAppearanceTracker = null;
			_tabLayoutAppearanceTracker = null;
			_toolbarTracker = null;
			_tablayout = null;
			_toolbar = null;
			_shellToolbar = null;
			_viewPager = null;
			_rootView = null;

		}

		// Use OnDestroy instead of OnDestroyView because OnDestroyView will be
		// called before the animation completes. This causes tons of tiny issues.
		public override void OnDestroy()
		{
			Destroy();
			base.OnDestroy();
		}

		public override void OnHiddenChanged(bool hidden)
		{
			base.OnHiddenChanged(hidden);

			if (!hidden && _shellToolbar?.Handler != null)
			{
				_shellToolbar.Handler.UpdateValue(nameof(Toolbar.TitleView));
			}
		}

		protected override void Dispose(bool disposing)
		{
			if (_disposed)
				return;

			_disposed = true;

			if (disposing)
			{
				Destroy();
			}
		}

		protected virtual void OnAnimationFinished(EventArgs e)
		{
			AnimationFinished?.Invoke(this, e);
		}

		protected virtual void OnItemsCollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
		{
			UpdateContentSubscriptions();

			if (e.Action == NotifyCollectionChangedAction.Reset)
			{
				_nativeTabRegistrations.Clear();
				if (_tablayout is not null)
				{
					_nativeTabRegistrations.Register(
						ShellSection,
						_tablayout,
						NativeElementRoles.ShellTab,
						NativeElementDiscriminators.TabBar);
				}
			}
			else if (e.OldItems is not null)
			{
				foreach (ShellContent oldItem in e.OldItems)
					_nativeTabRegistrations.UnregisterOwner(oldItem);
			}

			UpdateTablayoutVisibility();

			if (_viewPager?.Adapter is ShellFragmentStateAdapter adapter)
			{
				adapter.OnItemsCollectionChanged(sender, e);
				SafeNotifyDataSetChanged();
			}
		}

		void SafeNotifyDataSetChanged(int iteration = 0)
		{
			if (_disposed)
				return;

			if (!_viewPager.IsAlive())
				return;

			if (iteration >= 10)
			{
				// It's very unlikely this will happen but just in case there's a scenario
				// where we might hit an infinite loop we're adding an exit strategy
				MauiContext.CreateLogger<ShellSectionRenderer>()
					.LogWarning("ViewPager2 stuck in layout, unable to NotifyDataSetChanged;");

				return;
			}

			if (_viewPager?.Adapter is ShellFragmentStateAdapter adapter)
			{
				// https://stackoverflow.com/questions/43221847/cannot-call-this-method-while-recyclerview-is-computing-a-layout-or-scrolling-wh
				// ViewPager2 is based on RecyclerView which really doesn't like NotifyDataSetChanged when a layout is happening
				if (!_viewPager.IsInLayout)
				{
					adapter.NotifyDataSetChanged();
				}
				else
				{
					_viewPager.Post(() => SafeNotifyDataSetChanged(++iteration));
				}
			}
		}

		void UpdateTablayoutVisibility()
		{
			_tablayout.Visibility = (SectionController.GetItems().Count > 1) ? ViewStates.Visible : ViewStates.Gone;
			if (_tablayout.Visibility == ViewStates.Gone)
			{
				SetViewPager2UserInputEnabled(false);
				_viewPager.ImportantForAccessibility = ImportantForAccessibility.No;
			}
			else
			{
				SetViewPager2UserInputEnabled(true);
				_viewPager.ImportantForAccessibility = ImportantForAccessibility.Auto;
			}
		}

		protected virtual void SetViewPager2UserInputEnabled(bool value)
		{
			_viewPager.UserInputEnabled = value;
		}

		protected virtual void OnShellItemPropertyChanged(object sender, PropertyChangedEventArgs e)
		{
			if (_rootView == null)
				return;

			if (e.PropertyName == ShellSection.CurrentItemProperty.PropertyName)
			{
				var currentItem = ShellSection.CurrentItem;
				if (SectionController.GetItems().Count != _viewPager.ChildCount)
				{
					SafeNotifyDataSetChanged();
				}

				// Refreshing the adapter can change which tabs are visible or selected.
				if (_rootView is null || currentItem is null || currentItem != ShellSection.CurrentItem || !SectionController.GetItems().Contains(currentItem))
				{
					return;
				}

				var page = ((IShellContentController)currentItem).GetOrCreateContent();
				// Page creation can change the selection before we update the toolbar.
				if (_rootView is null || currentItem != ShellSection.CurrentItem)
				{
					return;
				}

				_toolbarTracker.Page = page;

				// Toolbar callbacks can change the selection; look up the latest index before moving the pager.
				if (_rootView is null || currentItem != ShellSection.CurrentItem)
				{
					return;
				}

				var newIndex = SectionController.GetItems().IndexOf(currentItem);
				if (newIndex >= 0)
				{
					_toolbarTracker.Page = ((IShellContentController)ShellSection.CurrentItem).GetOrCreateContent();
					_viewPager.CurrentItem = newIndex;
				}
			}
		}

		protected virtual void ResetAppearance()
		{
			_toolbarAppearanceTracker.ResetAppearance(_toolbar, _toolbarTracker);
			_tabLayoutAppearanceTracker.ResetAppearance(_tablayout);
		}

		protected virtual void SetAppearance(ShellAppearance appearance)
		{
			_toolbarAppearanceTracker.SetAppearance(_toolbar, _toolbarTracker, appearance);
			_tabLayoutAppearanceTracker.SetAppearance(_tablayout, appearance);
		}

		void HookEvents()
		{
			SectionController.ItemsCollectionChanged += OnItemsCollectionChanged;
			((IShellController)_shellContext.Shell).AddAppearanceObserver(this, ShellSection);
			ShellSection.PropertyChanged += OnShellItemPropertyChanged;
			UpdateContentSubscriptions();
		}

		void UpdateContentSubscriptions()
		{
			var items = SectionController.GetItems();
			for (int i = _subscribedContents.Count - 1; i >= 0; i--)
			{
				var item = _subscribedContents[i];
				if (!items.Contains(item))
				{
					item.PropertyChanged -= OnShellContentPropertyChanged;
					_subscribedContents.RemoveAt(i);
				}
			}

			for (int i = 0; i < items.Count; i++)
			{
				var item = items[i];
				if (_subscribedContents.Contains(item))
					continue;

				item.PropertyChanged += OnShellContentPropertyChanged;
				_subscribedContents.Add(item);
			}
		}

		void UnhookEvents()
		{
			SectionController.ItemsCollectionChanged -= OnItemsCollectionChanged;
			((IShellController)_shellContext?.Shell)?.RemoveAppearanceObserver(this);
			ShellSection.PropertyChanged -= OnShellItemPropertyChanged;
			for (int i = 0; i < _subscribedContents.Count; i++)
			{
				_subscribedContents[i].PropertyChanged -= OnShellContentPropertyChanged;
			}
			_subscribedContents.Clear();
		}

		protected virtual void OnPageSelected(int position)
		{
			if (_selecting)
				return;

			var shellSection = ShellSection;
			var visibleItems = SectionController.GetItems();

			// This mainly happens if all of the items that are part of this shell section 
			// vanish. Android calls `OnPageSelected` with position zero even though the view pager is
			// empty
			if (position >= visibleItems.Count)
				return;

			var shellContent = visibleItems[position];

			if (shellContent == shellSection.CurrentItem)
				return;

			var stack = shellSection.Stack.ToList();
			bool result = ShellController.ProposeNavigation(ShellNavigationSource.ShellContentChanged,
				(ShellItem)shellSection.Parent, shellSection, shellContent, stack, true);

			if (result)
			{
				UpdateCurrentItem(shellContent);
			}
			else if (shellSection?.CurrentItem != null)
			{
				var currentPosition = visibleItems.IndexOf(shellSection.CurrentItem);
				_selecting = true;

				// Android doesn't really appreciate you calling SetCurrentItem inside a OnPageSelected callback.
				// It wont crash but the way its programmed doesn't really anticipate re-entrancy around that method
				// and it ends up going to the wrong location. Thus we must invoke.

				_viewPager.Post(() =>
				{
					if (currentPosition < _viewPager.ChildCount && _toolbarTracker != null)
					{
						_viewPager.SetCurrentItem(currentPosition, false);
						UpdateCurrentItem(shellSection.CurrentItem);
					}

					_selecting = false;
				});
			}
		}

		class ViewPagerPageChanged : ViewPager2.OnPageChangeCallback
		{
			private ShellSectionRenderer _shellSectionRenderer;

			public ViewPagerPageChanged(ShellSectionRenderer shellSectionRenderer)
			{
				_shellSectionRenderer = shellSectionRenderer;
			}

			public override void OnPageSelected(int position)
			{
				base.OnPageSelected(position);
				_shellSectionRenderer.OnPageSelected(position);
			}
		}
	}
}