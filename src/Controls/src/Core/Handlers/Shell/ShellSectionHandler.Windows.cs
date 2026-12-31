using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Text;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Platform;
using WFrame = Microsoft.UI.Xaml.Controls.Frame;


namespace Microsoft.Maui.Controls.Handlers
{
	public partial class ShellSectionHandler : ElementHandler<ShellSection, WFrame>, IAppearanceObserver
	{
		public static PropertyMapper<ShellSection, ShellSectionHandler> Mapper =
				new PropertyMapper<ShellSection, ShellSectionHandler>(ElementMapper)
				{
					[nameof(ShellSection.Title)] = MapTitle,
					[nameof(ShellSection.CurrentItem)] = MapCurrentItem,
				};

		public static CommandMapper<ShellSection, ShellSectionHandler> CommandMapper =
				new CommandMapper<ShellSection, ShellSectionHandler>(ElementCommandMapper)
				{

					[nameof(IStackNavigation.RequestNavigation)] = RequestNavigation
				};

		StackNavigationManager? _navigationManager;
		WeakReference? _lastShell;
		readonly HashSet<ShellContent> _trackedShellContents = new();

		public ShellSectionHandler() : base(Mapper, CommandMapper)
		{
		}

		protected override WFrame CreatePlatformElement()
		{
			_navigationManager = CreateNavigationManager();
			return new WFrame();
		}
		public static void MapTitle(ShellSectionHandler handler, ShellSection item)
		{
			var shellItem = item.Parent as ShellItem;
			var shellItemHandler = shellItem?.Handler as ShellItemHandler;
			shellItemHandler?.UpdateTitle();
		}

		public static void MapCurrentItem(ShellSectionHandler handler, ShellSection item)
		{
			handler.SyncNavigationStack(false, null);
		}

		ShellSection? _shellSection;
		public override void SetVirtualView(Maui.IElement view)
		{
			var previousSection = _shellSection;
			if (_shellSection != null)
			{
				((IShellSectionController)_shellSection).NavigationRequested -= OnNavigationRequested;

				((IShellSectionController)_shellSection).ItemsCollectionChanged -= OnItemsCollectionChanged;

				if (_lastShell?.Target is IShellController shell)
				{
					shell.RemoveAppearanceObserver(this);
				}

				UnsubscribeAllShellContent();
				_lastShell = null;
			}

			// If we've already connected to the navigation manager
			// then we need to make sure to disconnect and connect up to 
			// the new incoming virtual view
			if (_navigationManager?.NavigationView != null &&
				_navigationManager.NavigationView != view)
			{
				DisconnectNavigationManager(_navigationManager.NavigationView, PlatformView);

				if (view is IStackNavigation stackNavigation)
				{
					_navigationManager.Connect(stackNavigation, PlatformView);
				}
			}

			base.SetVirtualView(view);

			_shellSection = (ShellSection)view;
			if (_shellSection != null)
			{
				((IShellSectionController)_shellSection).NavigationRequested += OnNavigationRequested;
				((IShellSectionController)_shellSection).ItemsCollectionChanged += OnItemsCollectionChanged;

				var shell = _shellSection.FindParentOfType<Shell>() as IShellController;
				if (shell != null)
				{
					_lastShell = new WeakReference(shell);
					shell.AddAppearanceObserver(this, _shellSection);
				}

				foreach (var item in ((IShellSectionController)_shellSection).GetItems())
				{
					SubscribeToShellContent(item);
				}
			}

			// Previously displayed roots can outlive the stack and their section's handler.
			if (previousSection != _shellSection)
				previousSection?.CompletePendingContentRemovals();
		}

		// Called when ShellContent.Content changes on a specific tab — forces Windows to
		// rebuild the navigation stack so the new page becomes visible.
		// Using PropertyChanged on each ShellContent (rather than AddDisplayedPageObserver)
		// avoids false triggers during tab switches: OnCurrentItemChanged (the BindableProperty
		// propertyChanged callback) fires BEFORE the handler's MapCurrentItem (which fires via
		// the PropertyChanged event), so PendingNavigationTask is not yet set when
		// DisplayedPage changes during a tab switch.
		void OnShellContentPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
		{
			if (VirtualView is null)
			{
				return;
			}

			if (sender is not ShellContent shellContent)
			{
				return;
			}

			if (e.PropertyName == nameof(ShellContent.Title))
			{
				shellContent.UpdateParentShellItemTitle();
				return;
			}

			if (e.PropertyName != ShellContent.ContentProperty.PropertyName)
			{
				return;
			}

			// Only sync when the changed content belongs to the active tab at root level.
			if (shellContent != VirtualView.CurrentItem)
			{
				return;
			}

			if (VirtualView.Stack.Count > 1)
			{
				return;
			}

			if (VirtualView.PendingNavigationTask != null)
			{
				return;
			}

			SyncNavigationStack(false, null);
		}

		void OnNavigationRequested(object? sender, NavigationRequestedEventArgs e)
		{
			SyncNavigationStack(e.Animated, e);
		}

		void OnItemsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
		{
			if (_shellSection is null)
			{
				return;
			}

			if (_shellSection.Parent is ShellItem shellItem && shellItem.Handler is ShellItemHandler shellItemHandler)
			{
				shellItemHandler.MapMenuItems();
			}

			if (e.Action == NotifyCollectionChangedAction.Reset)
			{
				UnsubscribeAllShellContent();

				foreach (var item in ((IShellSectionController)_shellSection).GetItems())
				{
					SubscribeToShellContent(item);
				}

				return;
			}

			if (e.OldItems is not null)
			{
				foreach (var item in e.OldItems)
				{
					UnsubscribeFromShellContent(item);
				}
			}

			if (e.NewItems is not null)
			{
				foreach (var item in e.NewItems)
				{
					SubscribeToShellContent(item);
				}
			}
		}

		void SubscribeToShellContent(object? item)
		{
			if (item is ShellContent shellContent && _trackedShellContents.Add(shellContent))
			{
				shellContent.PropertyChanged += OnShellContentPropertyChanged;
			}
		}

		void UnsubscribeFromShellContent(object? item)
		{
			if (item is ShellContent shellContent && _trackedShellContents.Remove(shellContent))
			{
				shellContent.PropertyChanged -= OnShellContentPropertyChanged;
			}
		}

		void UnsubscribeAllShellContent()
		{
			foreach (var shellContent in _trackedShellContents)
			{
				shellContent.PropertyChanged -= OnShellContentPropertyChanged;
			}

			_trackedShellContents.Clear();
		}

		void SyncNavigationStack(bool animated, NavigationRequestedEventArgs? e)
		{
			// Current Item might transition to null while visibility is adjusting on shell
			// so we just ignore this and eventually when shell knows
			// the next current item it will request to sync again
			if (VirtualView.CurrentItem == null || MauiContext is null)
				return;

			// This is used to assign the ShellContentHandler to ShellContent
			_ = VirtualView.CurrentItem.ToPlatform(MauiContext);

			List<IView> pageStack = new List<IView>()
			{
				(VirtualView.CurrentItem as IShellContentController).GetOrCreateContent()
			};

			// PopToRoot in the xplat code fires before the navigation stack has been updated
			// Once we get shell all converted over to newer navigation APIs this will all be a bit
			// less leaky
			if (e?.RequestType != NavigationRequestType.PopToRoot)
			{
				for (var i = 1; i < VirtualView.Navigation.NavigationStack.Count; i++)
				{
					pageStack.Add(VirtualView.Navigation.NavigationStack[i]);
				}
			}

			// The point of this is to push the shell navigation over to using the INavigationStack
			// work flow. Ideally we rewrite all the push/pop/etc.. parts inside ShellSection.cs
			// to just use INavigationStack but that will be easier once all platforms are using
			// ShellHandler
			(VirtualView as IStackNavigation)
				.RequestNavigation(new NavigationRequest(pageStack, animated));
		}

		// this should move to a factory method
		protected virtual StackNavigationManager CreateNavigationManager() =>
			_navigationManager ??= new StackNavigationManager(MauiContext ?? throw new InvalidOperationException("MauiContext cannot be null"));

		protected override void ConnectHandler(WFrame platformView)
		{
			_navigationManager?.Connect(VirtualView, platformView);
			base.ConnectHandler(platformView);
		}

		void DisconnectNavigationManager(IStackNavigation navigationView, WFrame platformView)
		{
			if (_navigationManager is null)
				return;

			// Shell traversal misses detached sections and their navigation stack.
			if (_shellSection?.FindParentOfType<Shell>() is null)
			{
				foreach (var page in _navigationManager.NavigationStack)
				{
					// A stale stack entry may now have a handler from another window.
					if (page is not null && page.Handler?.MauiContext == _navigationManager.MauiContext)
					{
						page.DisconnectHandlers();
					}
				}
			}

			_navigationManager.Disconnect(navigationView, platformView);
		}

		protected override void DisconnectHandler(WFrame platformView)
		{
			if (_shellSection is IShellSectionController shellSectionController)
			{
				shellSectionController.NavigationRequested -= OnNavigationRequested;
				shellSectionController.ItemsCollectionChanged -= OnItemsCollectionChanged;
			}

			if (_lastShell?.Target is IShellController shell)
			{
				shell.RemoveAppearanceObserver(this);
			}

			UnsubscribeAllShellContent();
			var section = _shellSection;
			DisconnectNavigationManager(VirtualView, platformView);
			_shellSection = null;
			_lastShell = null;
			base.DisconnectHandler(platformView);
			section?.CompletePendingContentRemovals();
		}

		public static void RequestNavigation(ShellSectionHandler handler, IStackNavigation view, object? arg3)
		{
			if (arg3 is NavigationRequest nr)
			{
				handler._navigationManager?.NavigateTo(nr);
			}
			else
			{
				throw new InvalidOperationException("Args must be NavigationRequest");
			}
		}

		void IAppearanceObserver.OnAppearanceChanged(ShellAppearance appearance)
		{
			// I realize this is empty but it's necessary to register the active section as 
			// an appearance observer so that shell fires appearance changes when shell section changes
		}
	}
}
