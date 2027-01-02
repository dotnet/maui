using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text;
using System.Windows.Input;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls
{
	internal class ShellToolbar : Toolbar
	{
		Shell _shell;
		Page? _currentPage;
		BackButtonBehavior? _backButtonBehavior;
		BackButtonBehaviorSubscription? _backButtonBehaviorSubscription;
		ToolbarTracker _toolbarTracker = new ToolbarTracker();
#if WINDOWS
		MenuBarTracker _menuBarTracker = new MenuBarTracker();
#endif
		bool _drawerToggleVisible;

		public override bool DrawerToggleVisible { get => _drawerToggleVisible; set => SetProperty(ref _drawerToggleVisible, value); }
		public Page? CurrentPage => _currentPage;
		public ShellToolbar(Shell shell) : base(shell)
		{
			_drawerToggleVisible = true;
			BackButtonVisible = false;
			_shell = shell;
			shell.Navigated += (_, __) => ApplyChanges();
			shell.PropertyChanged += (_, p) =>
			{
				if (p.IsOneOf(
					Shell.CurrentItemProperty,
					Shell.FlyoutBehaviorProperty,
					Shell.BackButtonBehaviorProperty,
					Shell.NavBarIsVisibleProperty,
					Shell.TitleViewProperty))
				{
					ApplyChanges();
				}
				else if (p.Is(Shell.TitleProperty))
					UpdateTitle();
			};

			shell.HandlerChanged += (_, __) => ApplyChanges();

			ApplyChanges();
			_toolbarTracker.CollectionChanged += (_, __) => UpdateToolbarItems();
#if WINDOWS
			_menuBarTracker.CollectionChanged += (_, __) => ApplyChanges();
#endif
		}

		internal void ReleaseCurrentPage()
		{
			if (_currentPage != null)
				_currentPage.PropertyChanged -= OnCurrentPagePropertyChanged;

			_currentPage = null;
			UpdateBackbuttonBehavior();
			_toolbarTracker.Target = null;
#if WINDOWS
			_menuBarTracker.Target = null;
#endif
		}

		internal void ApplyChanges()
		{
			if (_shell.IsCurrentPageTrackingSuspended)
				return;

			var currentPage = _shell.GetCurrentShellPage();

			if (_currentPage != currentPage)
			{
				if (_currentPage != null)
					_currentPage.PropertyChanged -= OnCurrentPagePropertyChanged;

				_currentPage = currentPage;

				if (_currentPage != null)
					_currentPage.PropertyChanged += OnCurrentPagePropertyChanged;
			}

			UpdateBackbuttonBehavior();

			if (currentPage == null)
				return;

			var stack = _shell.Navigation.NavigationStack;
			if (stack.Count == 0)
				return;

			_toolbarTracker.Target = _shell;
#if WINDOWS
			_menuBarTracker.Target = _shell;
#endif

			Page? previousPage = null;
			if (stack.Count > 1)
				previousPage = stack[stack.Count - 1];

			var flyoutBehavior = (_shell as IFlyoutView).FlyoutBehavior;
#if WINDOWS
			var drawerToggleVisible = flyoutBehavior is FlyoutBehavior.Flyout;
#else
			var backButtonVisible = _backButtonBehavior?.IsVisible ?? true;
			var drawerToggleVisible = flyoutBehavior is FlyoutBehavior.Flyout && (stack.Count <= 1 || !backButtonVisible);
#endif
			var drawerToggleVisibleChanged = _drawerToggleVisible != drawerToggleVisible;
			_drawerToggleVisible = drawerToggleVisible;

#if WINDOWS
			ApplyWindowsBackButtonState(stack.Count > 1, _backButtonBehavior, currentPage);
			UpdateVisibleNestedBackButtonState(currentPage);
#else
			BackButtonVisible = backButtonVisible && stack.Count > 1;
			BackButtonEnabled = _backButtonBehavior?.IsEnabled ?? true;
			BackButtonAccessibilityLabel = _backButtonBehavior?.AccessibilityLabel;
#endif
			UpdateToolbarItems();

			// Notified after BackButtonVisible (which takes precedence in the navigation slot) so that
			// platform backends observe a fully consistent toolbar state.
			if (drawerToggleVisibleChanged)
				NotifyPropertyChanged(nameof(DrawerToggleVisible));

			UpdateTitle();

			Func<bool> getDefaultNavBarIsVisible = () =>
			{
				// Shell.GetEffectiveValue doesn't check the Shell itself, so check it here
				if (_shell.IsSet(Shell.NavBarIsVisibleProperty))
					return _shell.GetValue((BindableProperty<bool>)Shell.NavBarIsVisibleProperty);

#if WINDOWS
				return (!String.IsNullOrEmpty(Title) ||
					TitleView != null ||
					_toolbarTracker.ToolbarItems.Count > 0 ||
					_menuBarTracker.ToolbarItems.Count > 0 ||
					flyoutBehavior == FlyoutBehavior.Flyout);
#else
				return (BackButtonVisible ||
					!String.IsNullOrEmpty(Title) ||
					TitleView != null ||
					_toolbarTracker.ToolbarItems.Count > 0 ||
					flyoutBehavior == FlyoutBehavior.Flyout);
#endif
			};

			IsVisible = _shell.GetEffectiveValue(Shell.NavBarIsVisibleProperty, getDefaultNavBarIsVisible, observer: null);

			if (currentPage != null)
				DynamicOverflowEnabled = PlatformConfiguration.WindowsSpecific.Page.GetToolbarDynamicOverflowEnabled(currentPage);
		}

		void UpdateToolbarItems()
		{
			var items = _toolbarTracker.ToolbarItems;
			if (ToolbarItems is IList<ToolbarItem> currentItems && currentItems.Count == items.Count)
			{
				int index = 0;
				while (index < items.Count && ReferenceEquals(currentItems[index], items[index]))
					index++;

				if (index == items.Count)
					return;
			}

			ToolbarItems = items;
		}

		void UpdateBackbuttonBehavior()
		{
			var bbb = Shell.GetEffectiveBackButtonBehavior(_currentPage);

			if (bbb == _backButtonBehavior)
				return;

			_backButtonBehaviorSubscription?.Dispose();
			_backButtonBehavior = bbb;
			_backButtonBehaviorSubscription = bbb == null ? null : new(bbb, this);
		}

#if WINDOWS
		// Apps can opt in to letting the visible nested root take precedence over an enclosing Shell's Back command.
		static bool PreferNestedShellRootBackBehavior =>
			AppContext.TryGetSwitch("Microsoft.Maui.Controls.Windows.PreferNestedShellRootBackBehavior", out var enabled) && enabled;

		static bool UseEnclosingShellBackCommandForDirectBack =>
			AppContext.TryGetSwitch("Microsoft.Maui.Controls.Windows.UseEnclosingShellBackCommandForDirectBack", out var enabled) && enabled;

		static bool RecheckEnclosingShellBackCommandForForwardedBack =>
			AppContext.TryGetSwitch("Microsoft.Maui.Controls.Windows.RecheckEnclosingShellBackCommandForForwardedBack", out var enabled) && enabled;

		static bool InheritEnclosingShellBackPresentationOnDetails =>
			AppContext.TryGetSwitch("Microsoft.Maui.Controls.Windows.InheritEnclosingShellBackPresentationOnDetails", out var enabled) && enabled;

		internal static BackButtonBehavior? GetWindowsBackButtonDispatchBehavior(Shell shell, Page currentPage, Shell? dispatchOrigin)
		{
			var visible = GetVisibleNestedShell(shell, currentPage);
			if (visible.Shell == shell)
			{
				var localBehavior = Shell.GetEffectiveBackButtonBehavior(currentPage);
				if (localBehavior != null)
					return localBehavior;

				var inheritAboveOrigin = UseEnclosingShellBackCommandForDirectBack;
				var recheckForwarded = dispatchOrigin != null && RecheckEnclosingShellBackCommandForForwardedBack;
				return inheritAboveOrigin || recheckForwarded
					? GetAncestorBackState(shell, dispatchOrigin: dispatchOrigin, recheckForwarded: recheckForwarded,
						inheritAboveOrigin: inheritAboveOrigin).Behavior
					: null;
			}

			if (visible.Page == null || visible.Page != visible.Shell.CurrentPage)
				return null;

			// Keep the enclosing Shell's command lookup on both roots and details unless the app opts into root precedence.
			if (!PreferNestedShellRootBackBehavior || visible.Shell.CurrentItem?.CurrentItem?.Stack.Count > 1)
				return GetLegacyNestedBackCommand(shell, currentPage);

			if (Shell.GetBackButtonBehavior(visible.Page) != null)
				return null;

			Shell? owner = visible.Shell;
			var behavior = Shell.GetBackButtonBehavior(visible.Shell);
			if (behavior == null)
				(_, behavior, owner, _) = GetAncestorBackState(visible.Shell);

			// Preserve commands formerly handled here, including one attached to the Shell about to receive Back.
			return (owner == shell || owner == currentPage) && behavior?.Command != null ? behavior : null;
		}

		static BackButtonBehavior? GetLegacyNestedBackCommand(Shell parentShell, Page childShell) =>
			(Shell.GetBackButtonBehavior(childShell) ?? Shell.GetBackButtonBehavior(parentShell)) is { Command: not null } behavior
				? behavior
				: null;

		static (Shell Shell, Page? Page) GetVisibleNestedShell(Shell shell, Page? currentPage)
		{
			while (currentPage is Shell nestedShell && shell.CurrentPage == nestedShell)
			{
				shell = nestedShell;
				currentPage = shell.GetCurrentShellPage();
			}

			return (shell, currentPage);
		}

		static (bool HasBackStack, BackButtonBehavior? Behavior, Shell? Owner, BackButtonBehavior? LegacyCommand) GetAncestorBackState(
			Shell childShell, bool includeLegacyCommand = false, Shell? dispatchOrigin = null,
			bool recheckForwarded = false, bool inheritAboveOrigin = false)
		{
			var hasBackStack = false;
			var canInheritBehavior = dispatchOrigin == null || recheckForwarded;
			BackButtonBehavior? behavior = null;
			Shell? owner = null;
			BackButtonBehavior? legacyCommand = null;
			for (var parent = childShell.RealParent; !Application.IsApplicationOrWindowOrNull(parent); parent = parent.RealParent)
			{
				if (parent is not Shell parentShell)
					continue;

				if (parentShell.CurrentPage != childShell)
					return default;

				if (parentShell.GetCurrentShellPage() != childShell)
					break;

				// Dispatch starts at the outermost Shell, so its command takes precedence.
				if (includeLegacyCommand && GetLegacyNestedBackCommand(parentShell, childShell) is { } dispatchBehavior)
					legacyCommand = dispatchBehavior;

				if (canInheritBehavior && behavior == null && Shell.GetBackButtonBehavior(parentShell) is { } parentBehavior)
				{
					behavior = parentBehavior;
					owner = parentShell;
				}

				hasBackStack |= parentShell.CurrentItem?.CurrentItem?.Stack.Count > 1;
				// Above the origin, only the direct Back opt-in allows inheriting commands.
				if (parentShell == dispatchOrigin)
					canInheritBehavior = inheritAboveOrigin;
				childShell = parentShell;
			}

			return (hasBackStack, behavior, owner, legacyCommand);
		}

		void ApplyWindowsBackButtonState(bool hasBackStack, BackButtonBehavior? behavior, Page currentPage)
		{
			var ancestor = GetAncestorBackState(_shell,
				currentPage == _shell.CurrentPage && (hasBackStack || !PreferNestedShellRootBackBehavior));
			var enabledBehavior = behavior;
			if (!hasBackStack || ancestor.Behavior?.Command != null)
				enabledBehavior ??= ancestor.Behavior;

			// Keep the local presentation of an existing detail button unless the app opts into inheritance.
			var presentation = hasBackStack && !InheritEnclosingShellBackPresentationOnDetails ? behavior : enabledBehavior;
			BackButtonVisible = (hasBackStack || ancestor.HasBackStack) && (presentation?.IsVisible ?? true);
			BackButtonEnabled = (enabledBehavior?.IsEnabled ?? true) && (ancestor.LegacyCommand?.IsEnabled ?? true);
			BackButtonAccessibilityLabel = presentation?.AccessibilityLabel;
		}

		void UpdateVisibleNestedBackButtonState(Page currentPage)
		{
			var (shell, visiblePage) = GetVisibleNestedShell(_shell, currentPage);

			// Refresh the visible toolbar directly; a retained intermediate toolbar may not have refreshed yet.
			if (shell != _shell && visiblePage != null && visiblePage == shell.CurrentPage &&
				shell.CurrentItem?.CurrentItem?.Stack.Count is int count && count > 0 &&
				((IToolbarElement)shell).Toolbar is ShellToolbar toolbar)
				toolbar.ApplyWindowsBackButtonState(count > 1, Shell.GetEffectiveBackButtonBehavior(visiblePage), visiblePage);
		}
#endif

		sealed class BackButtonBehaviorSubscription : IDisposable
		{
			readonly BackButtonBehaviorListener _listener;

			public BackButtonBehaviorSubscription(BackButtonBehavior source, ShellToolbar toolbar)
			{
				_listener = new(source, toolbar);
			}

			~BackButtonBehaviorSubscription() => _listener?.Unsubscribe();

			public void Dispose()
			{
				_listener.Unsubscribe();
				GC.SuppressFinalize(this);
			}
		}

		sealed class BackButtonBehaviorListener
		{
			readonly WeakReference<BackButtonBehavior> _source;
			readonly WeakReference<ShellToolbar> _toolbar;
			readonly PropertyChangedEventHandler _handler;

			public BackButtonBehaviorListener(BackButtonBehavior source, ShellToolbar toolbar)
			{
				// The publisher roots this listener so the weak source reference survives subscription finalization.
				_source = new(source);
				_toolbar = new(toolbar);
				_handler = OnPropertyChanged;
				source.PropertyChanged += _handler;
			}

			void OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
			{
				if (_toolbar.TryGetTarget(out var toolbar))
				{
					toolbar.ApplyChanges();
				}
			}

			public void Unsubscribe()
			{
				if (_source.TryGetTarget(out var source))
				{
					source.PropertyChanged -= _handler;
				}
			}
		}

		void OnCurrentPagePropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
		{
			if (e.Is(Page.TitleProperty))
				UpdateTitle();
			else if (e.IsOneOf(
				Shell.BackButtonBehaviorProperty,
				Shell.NavBarIsVisibleProperty,
				Shell.TitleViewProperty))
			{
				ApplyChanges();
			}
		}

		internal void UpdateTitle()
		{
			TitleView = _shell.GetEffectiveValue<VisualElement>(
				Shell.TitleViewProperty,
				Shell.GetTitleView(_shell));

			var title = GetCurrentTitle();

			// Mirror the current page's title into Shell.Title so that bindings inside a custom
			// TitleView (e.g. {Binding Title, Source={x:Reference shell}}) can resolve to it.
			// Use SetValueFromRenderer (FromHandler specificity) so the value is recognized as
			// renderer-generated and does not leak into the native window title (see Window.cs),
			// and only when the user hasn't explicitly set Shell.Title themselves.
			if (!_shell.IsTitleSetByUser())
				_shell.SetValueFromRenderer(Page.TitleProperty, title);

			// The native nav-bar title must be empty when a custom TitleView is present,
			// otherwise it should reflect the current page title.
			Title = TitleView != null ? String.Empty : title;
		}

		string GetCurrentTitle()
		{
			Page? currentPage = _shell.GetCurrentShellPage();
			if (currentPage?.IsSet(Page.TitleProperty) == true)
			{
				return currentPage.Title ?? String.Empty;
			}
			// We only want to use the ShellContent as a title if no pages have been
			// Pushed onto the stack
			else if (_shell.Navigation?.NavigationStack?.Count <= 1)
			{
				return _shell.CurrentContent?.Title ?? String.Empty;
			}

			return String.Empty;
		}
	}
}
