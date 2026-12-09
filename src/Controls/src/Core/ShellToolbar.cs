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
		BindingExpression.WeakPropertyChangedProxy? _ancestorBackToolbarSubscription;
		PropertyChangedEventHandler? _ancestorBackToolbarChanged;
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
			_toolbarTracker.CollectionChanged += (_, __) => ToolbarItems = _toolbarTracker.ToolbarItems;
#if WINDOWS
			_menuBarTracker.CollectionChanged += (_, __) => ApplyChanges();
#endif
		}

		internal void ApplyChanges()
		{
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

#if WINDOWS
			var ancestorBackToolbar = currentPage != null ? FindAncestorBackToolbar() : null;
			TrackAncestorBackToolbar(_backButtonBehavior == null ? ancestorBackToolbar : null);
#endif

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

			bool backButtonVisible = true;

			if (_backButtonBehavior != null)
			{
				backButtonVisible = _backButtonBehavior.IsVisible;
			}

			var flyoutBehavior = (_shell as IFlyoutView).FlyoutBehavior;
#if WINDOWS
			var drawerToggleVisible = flyoutBehavior is FlyoutBehavior.Flyout;
#else
			var drawerToggleVisible = flyoutBehavior is FlyoutBehavior.Flyout && (stack.Count <= 1 || !backButtonVisible);
#endif
			var drawerToggleVisibleChanged = _drawerToggleVisible != drawerToggleVisible;
			_drawerToggleVisible = drawerToggleVisible;

			var hasBackStack = stack.Count > 1;
#if WINDOWS
			hasBackStack |= ancestorBackToolbar != null;
			if (ancestorBackToolbar != null && _backButtonBehavior == null)
				UseAncestorBackState(ancestorBackToolbar);
			else
#endif
			{
				BackButtonVisible = backButtonVisible && hasBackStack;
				BackButtonEnabled = _backButtonBehavior?.IsEnabled ?? true;
				BackButtonAccessibilityLabel = _backButtonBehavior?.AccessibilityLabel;
			}
			ToolbarItems = _toolbarTracker.ToolbarItems;

			// Notified after BackButtonVisible (which takes precedence in the navigation slot) so that
			// platform backends observe a fully consistent toolbar state.
			if (drawerToggleVisibleChanged)
				NotifyPropertyChanged(nameof(DrawerToggleVisible));

			UpdateTitle();

			Func<bool> getDefaultNavBarIsVisible = () =>
			{
				// Shell.GetEffectiveValue doesn't check the Shell itself, so check it here
				if (_shell.IsSet(Shell.NavBarIsVisibleProperty))
					return (bool)_shell.GetValue(Shell.NavBarIsVisibleProperty);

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
		internal BackButtonBehavior? GetAncestorBackButtonBehavior()
		{
			var childShell = _shell;
			BackButtonBehavior? behavior = null;
			for (var parent = childShell.RealParent; !Application.IsApplicationOrWindowOrNull(parent); parent = parent.RealParent)
			{
				if (parent is not Shell parentShell)
					continue;

				if (parentShell.CurrentPage != childShell)
					return null;

				if (parentShell.GetCurrentShellPage() != childShell)
					break;

				behavior ??= Shell.GetBackButtonBehavior(parentShell);
				childShell = parentShell;
			}

			return behavior;
		}

		Toolbar? FindAncestorBackToolbar()
		{
			if (_shell.CurrentItem?.CurrentItem?.Stack.Count != 1)
				return null;

			var childShell = _shell;
			Toolbar? backToolbar = null;
			for (var parent = childShell.RealParent; !Application.IsApplicationOrWindowOrNull(parent); parent = parent.RealParent)
			{
				if (parent is not Shell parentShell)
					continue;

				if (parentShell.CurrentPage != childShell)
					return null;

				if (parentShell.GetCurrentShellPage() != childShell)
					break;

				if (backToolbar == null && parentShell.CurrentItem?.CurrentItem?.Stack.Count > 1)
					backToolbar = ((IToolbarElement)parentShell).Toolbar as Toolbar;

				childShell = parentShell;
			}

			return backToolbar;
		}

		void TrackAncestorBackToolbar(Toolbar? toolbar)
		{
			if (_ancestorBackToolbarSubscription?.TryGetSource(out var source) == true && ReferenceEquals(source, toolbar))
				return;

			_ancestorBackToolbarSubscription?.Unsubscribe();
			if (toolbar != null)
			{
				_ancestorBackToolbarChanged ??= OnAncestorBackToolbarChanged;
				(_ancestorBackToolbarSubscription ??= new()).Subscribe(toolbar, _ancestorBackToolbarChanged);
			}
		}

		void OnAncestorBackToolbarChanged(object? sender, PropertyChangedEventArgs args)
		{
			if (_backButtonBehavior == null &&
				args.PropertyName is nameof(BackButtonVisible) or nameof(BackButtonEnabled) or nameof(BackButtonAccessibilityLabel) &&
				sender is Toolbar toolbar && ReferenceEquals(toolbar, FindAncestorBackToolbar()))
				UseAncestorBackState(toolbar);
		}

		void UseAncestorBackState(Toolbar toolbar)
		{
			BackButtonVisible = toolbar.BackButtonVisible;
			BackButtonEnabled = toolbar.BackButtonEnabled;
			BackButtonAccessibilityLabel = toolbar.BackButtonAccessibilityLabel;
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
