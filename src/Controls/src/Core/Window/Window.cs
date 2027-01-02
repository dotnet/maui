using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Xml.Schema;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Controls.Internals;
using Microsoft.Maui.Controls.Platform;
using Microsoft.Maui.Graphics;

namespace Microsoft.Maui.Controls
{
	[ContentProperty(nameof(Page))]
	[ElementHandler<WindowHandler>]
	public partial class Window : NavigableElement, IWindow, IToolbarElement, IMenuBarElement, IFlowDirectionController, IWindowController
	{
		static readonly BindablePropertyKey IsActivatedPropertyKey =
			BindableProperty<bool>.CreateReadOnlyCompatible(nameof(IsActivated), typeof(Window), false, propertyChanged: OnIsActivatedPropertyChanged);

		/// <summary>Bindable property for <see cref="IsActivated"/>.</summary>
		[BindableProperty<bool>(DefaultBindingMode = BindingMode.OneWayToSource)]
		public static readonly BindableProperty IsActivatedProperty = IsActivatedPropertyKey.BindableProperty;

		/// <summary>Bindable property for <see cref="Title"/>.</summary>
		[BindableProperty<string>]
		public static readonly BindableProperty TitleProperty = BindableProperty<string?>.CreateCompatible(
			nameof(Title), typeof(Window), default(string?));

		/// <summary>Bindable property for <see cref="Page"/>.</summary>
		[BindableProperty<Page>]
		public static readonly BindableProperty PageProperty = BindableProperty<Page?>.CreateCompatible(
			nameof(Page), typeof(Window), default(Page?),
			propertyChanging: OnPageChanging,
			propertyChanged: (b, o, n) => ((Window)b).OnPageChanged(o, n));

		/// <summary>Bindable property for <see cref="FlowDirection"/>.</summary>
		[BindableProperty<FlowDirection>]
		public static readonly BindableProperty FlowDirectionProperty =
			BindableProperty<FlowDirection>.CreateCompatible(nameof(FlowDirection), typeof(Window), FlowDirection.MatchParent, propertyChanging: FlowDirectionChanging, propertyChanged: FlowDirectionChanged);

		/// <summary>Bindable property for <see cref="X"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty XProperty = BindableProperty<double>.CreateCompatible(
			nameof(X), typeof(Window), Primitives.Dimension.Unset);

		/// <summary>Bindable property for <see cref="Y"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty YProperty = BindableProperty<double>.CreateCompatible(
			nameof(Y), typeof(Window), Primitives.Dimension.Unset);

		/// <summary>Bindable property for <see cref="Width"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty WidthProperty = BindableProperty<double>.CreateCompatible(
			nameof(Width), typeof(Window), Primitives.Dimension.Unset,
			propertyChanged: OnSizePropertyChanged);

		/// <summary>Bindable property for <see cref="Height"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty HeightProperty = BindableProperty<double>.CreateCompatible(
			nameof(Height), typeof(Window), Primitives.Dimension.Unset,
			propertyChanged: OnSizePropertyChanged);

		/// <summary>Bindable property for <see cref="MaximumWidth"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty MaximumWidthProperty = BindableProperty<double>.CreateCompatible(
			nameof(MaximumWidth), typeof(Window), Primitives.Dimension.Maximum);

		/// <summary>Bindable property for <see cref="MaximumHeight"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty MaximumHeightProperty = BindableProperty<double>.CreateCompatible(
			nameof(MaximumHeight), typeof(Window), Primitives.Dimension.Maximum);

		/// <summary>Bindable property for <see cref="MinimumWidth"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty MinimumWidthProperty = BindableProperty<double>.CreateCompatible(
			nameof(MinimumWidth), typeof(Window), Primitives.Dimension.Minimum);

		/// <summary>Bindable property for <see cref="MinimumHeight"/>.</summary>
		[BindableProperty<double>]
		public static readonly BindableProperty MinimumHeightProperty = BindableProperty<double>.CreateCompatible(
			nameof(MinimumHeight), typeof(Window), Primitives.Dimension.Minimum);

		/// <summary>Bindable property for <see cref="TitleBar"/>.</summary>
		[BindableProperty<ITitleBar>]
		public static readonly BindableProperty TitleBarProperty = BindableProperty<ITitleBar?>.CreateCompatible(
			nameof(TitleBar), typeof(Window), null, propertyChanged: TitleBarChanged);

		/// <summary>Bindable property for <see cref="IsMinimizable"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty IsMinimizableProperty = BindableProperty<bool>.CreateCompatible(nameof(IsMinimizable),
			typeof(Window), defaultValue: true);

		/// <summary>Bindable property for <see cref="IsMaximizable"/>.</summary>
		[BindableProperty<bool>]
		public static readonly BindableProperty IsMaximizableProperty = BindableProperty<bool>.CreateCompatible(nameof(IsMaximizable),
			typeof(Window), defaultValue: true);

		/// <summary>Bindable property for <see cref="StatusBarTheme"/>.</summary>
		[BindableProperty<StatusBarTheme>]
		public static readonly BindableProperty StatusBarThemeProperty = BindableProperty<StatusBarTheme>.CreateCompatible(
			nameof(StatusBarTheme), typeof(Window), StatusBarTheme.Default);

		HashSet<IWindowOverlay> _overlays = new HashSet<IWindowOverlay>();
		List<IVisualTreeElement> _visualChildren;
		Toolbar? _toolbar;
		MenuBarTracker _menuBarTracker;
		IVisualDiagnosticsOverlay? _visualDiagnosticsOverlay;

		IToolbar? IToolbarElement.Toolbar => Toolbar;
		internal Toolbar? Toolbar
		{
			get => _toolbar;
			set => ToolbarElement.SetValue(ref _toolbar, value, Handler);
		}

		public event EventHandler? SizeChanged;

		public IReadOnlyCollection<IWindowOverlay> Overlays => _overlays.ToList().AsReadOnly();

		public IVisualDiagnosticsOverlay VisualDiagnosticsOverlay
		{
			get
			{
				if (_visualDiagnosticsOverlay is null)
				{
					_visualDiagnosticsOverlay = RuntimeFeature.EnableMauiDiagnostics
						? new VisualDiagnosticsOverlay(this)
						: new DisabledVisualDiagnosticsOverlay(this);
				}

				return _visualDiagnosticsOverlay;
			}
		}

		public Window()
		{
			_visualChildren = new List<IVisualTreeElement>();
			AlertManager = new AlertManager(this);
			ModalNavigationManager = new ModalNavigationManager(this);
			Navigation = new NavigationImpl(this);
			_menuBarTracker = new MenuBarTracker(this, "MenuBar");
		}

		public Window(Page page)
			: this()
		{
			Page = page;
		}

		IMenuBar? IMenuBarElement.MenuBar => _menuBarTracker.MenuBar;

		public string? Title
		{
			get => GetValue((BindableProperty<string?>)TitleProperty);
			set => SetValue((BindableProperty<string?>)TitleProperty, value);
		}

		public bool IsActivated
		{
			get => GetValue((BindableProperty<bool>)IsActivatedProperty);
			private set => SetValueTyped<bool>(IsActivatedPropertyKey, value);
		}

		string? ITitledElement.Title => Title ?? (Page as Shell)?.GetUserSetTitle();

		public Page? Page
		{
			get => GetValue((BindableProperty<Page?>)PageProperty);
			set => SetValue((BindableProperty<Page?>)PageProperty, value);
		}

		public double X
		{
			get => GetValue((BindableProperty<double>)XProperty);
			set => SetValue((BindableProperty<double>)XProperty, value);
		}

		public double Y
		{
			get => GetValue((BindableProperty<double>)YProperty);
			set => SetValue((BindableProperty<double>)YProperty, value);
		}

		public double Width
		{
			get => GetValue((BindableProperty<double>)WidthProperty);
			set => SetValue((BindableProperty<double>)WidthProperty, value);
		}

		public double Height
		{
			get => GetValue((BindableProperty<double>)HeightProperty);
			set => SetValue((BindableProperty<double>)HeightProperty, value);
		}

		public double MaximumWidth
		{
			get => GetValue((BindableProperty<double>)MaximumWidthProperty);
			set => SetValue((BindableProperty<double>)MaximumWidthProperty, value);
		}

		public double MaximumHeight
		{
			get => GetValue((BindableProperty<double>)MaximumHeightProperty);
			set => SetValue((BindableProperty<double>)MaximumHeightProperty, value);
		}

		public double MinimumWidth
		{
			get => GetValue((BindableProperty<double>)MinimumWidthProperty);
			set => SetValue((BindableProperty<double>)MinimumWidthProperty, value);
		}

		public double MinimumHeight
		{
			get => GetValue((BindableProperty<double>)MinimumHeightProperty);
			set => SetValue((BindableProperty<double>)MinimumHeightProperty, value);
		}

		public ITitleBar? TitleBar
		{
			get => GetValue((BindableProperty<ITitleBar?>)TitleBarProperty);
			set => SetValue((BindableProperty<ITitleBar?>)TitleBarProperty, value);
		}

		/// <summary>
		/// Gets or sets the theme for the status bar area on mobile platforms.
		/// Controls whether OS-drawn icons (clock, battery, signal) are light or dark.
		/// Default automatically follows the current app theme. No-op on desktop platforms.
		/// </summary>
		public StatusBarTheme StatusBarTheme
		{
			get => GetValue((BindableProperty<StatusBarTheme>)StatusBarThemeProperty);
			set => SetValue((BindableProperty<StatusBarTheme>)StatusBarThemeProperty, value);
		}

		double IWindow.X => GetPositionCoordinate(XProperty);

		double IWindow.Y => GetPositionCoordinate(YProperty);

		double IWindow.Width => GetSizeCoordinate(WidthProperty);

		double IWindow.Height => GetSizeCoordinate(HeightProperty);

		double IWindow.MaximumWidth => GetSizeCoordinate(MaximumWidthProperty);

		double IWindow.MaximumHeight => GetSizeCoordinate(MaximumHeightProperty);

		double IWindow.MinimumWidth => GetSizeCoordinate(MinimumWidthProperty);

		double IWindow.MinimumHeight => GetSizeCoordinate(MinimumHeightProperty);

		double GetPositionCoordinate(BindableProperty property)
		{
			if (!IsSet(property))
				return Primitives.Dimension.Unset;
			var coord = (double)GetValue(property);
			if (!Primitives.Dimension.IsExplicitSet(coord))
				return Primitives.Dimension.Unset;
			return coord;
		}

		double GetSizeCoordinate(BindableProperty property)
		{
			if (!IsSet(property))
				return Primitives.Dimension.Unset;
			var coord = (double)GetValue(property);
			if (coord == -1 || !Primitives.Dimension.IsExplicitSet(coord))
				return Primitives.Dimension.Unset;
			return ValidatePositive(coord);
		}

		int _batchFrameUpdate = 0;

		static void OnSizePropertyChanged(BindableObject bindable, double oldValue, double newValue)
		{
			var window = (Window)bindable;
			// Only trigger SizeChanged if not being updated from platform (FrameChanged)
			if (window._batchFrameUpdate == 0)
			{
				window.SizeChanged?.Invoke(window, EventArgs.Empty);
				window.EvaluateCssMediaQueries();
			}
		}

		/// <summary>Restyles the window when an enhanced CSS <c>@media</c> condition changes with its size or the app theme.</summary>
		internal void EvaluateCssMediaQueries()
		{
			// Start outside both size setters so CSS callback writes share one cascade replay budget.
			if (RuntimeFeature.IsCssEnabled && RuntimeFeature.IsEnhancedCssEnabled
				&& !TryDeferUntilPropertySetSettles(WidthProperty)
				&& !TryDeferUntilPropertySetSettles(HeightProperty))
				StyleSheets.CssCascade.OnWindowChanged(this);
		}

		private protected override void OnPropertySetSettled(BindableProperty property)
		{
			base.OnPropertySetSettled(property);
			if (_batchFrameUpdate == 0 && (property == WidthProperty || property == HeightProperty))
				EvaluateCssMediaQueries();
		}

		void IWindow.FrameChanged(Rect frame)
		{
			if (new Rect(X, Y, Width, Height) == frame)
			{
				return;
			}

			_batchFrameUpdate++;

			var shouldTriggerSizeChanged = (Width != frame.Width) || (Height != frame.Height);

			SetValue(XProperty, frame.X, SetterSpecificity.FromHandler);
			SetValue(YProperty, frame.Y, SetterSpecificity.FromHandler);
			SetValue(WidthProperty, frame.Width, SetterSpecificity.FromHandler);
			SetValue(HeightProperty, frame.Height, SetterSpecificity.FromHandler);

			_batchFrameUpdate--;
			if (_batchFrameUpdate < 0)
				_batchFrameUpdate = 0;

			if (_batchFrameUpdate == 0 && shouldTriggerSizeChanged)
			{
				SizeChanged?.Invoke(this, EventArgs.Empty);
				EvaluateCssMediaQueries();
			}
		}

		private protected override void UpdateHandlerValue(string property, bool valueChanged)
		{
			if (valueChanged && _batchFrameUpdate > 0 && (property == nameof(X) || property == nameof(Y) || property == nameof(Width) || property == nameof(Height)))
			{
				return;
			}

			base.UpdateHandlerValue(property, valueChanged);
		}

		public event EventHandler<ModalPoppedEventArgs>? ModalPopped;
		public event EventHandler<ModalPoppingEventArgs>? ModalPopping;
		public event EventHandler<ModalPushedEventArgs>? ModalPushed;
		public event EventHandler<ModalPushingEventArgs>? ModalPushing;
		public event EventHandler? PopCanceled;

		/// <summary>
		/// Occurs after the native window has been created. Maps to <c>Activity.OnPostCreate</c> on Android, <c>UIApplicationDelegate.FinishedLaunching</c> on iOS and Mac Catalyst, and <c>MauiWinUIWindow.Created</c> on Windows.
		/// </summary>
		public event EventHandler? Created;

		/// <summary>
		/// Occurs when the app is resumed after having been stopped; not raised when the app first launches. Maps to <c>Activity.OnRestart</c> on Android, <c>UIApplicationDelegate.WillEnterForeground</c> on iOS and Mac Catalyst, and <c>MauiWinUIWindow.Resumed</c> on Windows.
		/// </summary>
		public event EventHandler? Resumed;

		/// <summary>
		/// Occurs when the window has been activated and is, or will become, the focused window. Maps to <c>Activity.OnResume</c> on Android, <c>UIApplicationDelegate.OnActivated</c> on iOS and Mac Catalyst, and <c>Window.Activated</c> with <c>CodeActivated</c> or <c>PointerActivated</c> on Windows.
		/// </summary>
		public event EventHandler? Activated;

		/// <summary>
		/// Occurs when the window is no longer the focused window; the window might still be visible. Maps to <c>Activity.OnPause</c> on Android, <c>UIApplicationDelegate.OnResignActivation</c> on iOS and Mac Catalyst, and <c>Window.Activated</c> with the <c>Deactivated</c> state on Windows.
		/// </summary>
		public event EventHandler? Deactivated;

		/// <summary>
		/// Occurs when the window is no longer visible; the operating system may terminate the app from this state. Maps to <c>Activity.OnStop</c> on Android, <c>UIApplicationDelegate.DidEnterBackground</c> on iOS and Mac Catalyst, and <c>Window.VisibilityChanged</c> on Windows.
		/// </summary>
		public event EventHandler? Stopped;

		/// <summary>
		/// Occurs when the native window is being destroyed and deallocated. Maps to <c>Activity.OnDestroy</c> on Android, <c>UIApplicationDelegate.WillTerminate</c> on iOS and Mac Catalyst, and <c>Window.Closed</c> on Windows.
		/// </summary>
		public event EventHandler? Destroying;

		/// <summary>
		/// Occurs when the window is entering a background state. Raised on iOS and Mac Catalyst only.
		/// </summary>
		public event EventHandler<BackgroundingEventArgs>? Backgrounding;

		/// <summary>
		/// Occurs when the display density of the window changes.
		/// </summary>
		public event EventHandler<DisplayDensityChangedEventArgs>? DisplayDensityChanged;

		/// <summary>
		/// Raises the <see cref="Created"/> event. Override to run code when the native window has been created.
		/// </summary>
		protected virtual void OnCreated() { }

		/// <summary>
		/// Raises the <see cref="Resumed"/> event. Override to run code when the app resumes after having been stopped.
		/// </summary>
		protected virtual void OnResumed() { }

		/// <summary>
		/// Raises the <see cref="Activated"/> event. Override to run code when the window becomes the focused window.
		/// </summary>
		protected virtual void OnActivated() { }

		/// <summary>
		/// Raises the <see cref="Deactivated"/> event. Override to run code when the window is no longer the focused window.
		/// </summary>
		protected virtual void OnDeactivated() { }

		/// <summary>
		/// Raises the <see cref="Stopped"/> event. Override to run code when the window is no longer visible.
		/// </summary>
		protected virtual void OnStopped() { }

		/// <summary>
		/// Raises the <see cref="Destroying"/> event. Override to run code when the native window is being destroyed.
		/// </summary>
		protected virtual void OnDestroying() { }

		/// <summary>
		/// Raises the <see cref="Backgrounding"/> event. Override to persist state when the window enters a background state (iOS and Mac Catalyst only).
		/// </summary>
		/// <param name="state">The state to persist for restoration when the window resumes.</param>
		protected virtual void OnBackgrounding(IPersistedState state) { }

		/// <summary>
		/// Raises the <see cref="DisplayDensityChanged"/> event.
		/// </summary>
		/// <param name="displayDensity">The new display density.</param>
		protected virtual void OnDisplayDensityChanged(float displayDensity) { }

		protected override void OnPropertyChanged([CallerMemberName] string? propertyName = null)
		{
			base.OnPropertyChanged(propertyName);

			if (propertyName == nameof(Page))
				Handler?.UpdateValue(nameof(IWindow.Content));
		}

		/// <inheritdoc/>
		public bool AddOverlay(IWindowOverlay overlay)
		{
			if (overlay is IVisualDiagnosticsOverlay)
				return false;

			// Add the overlay. If it's added, 
			// Initalize the native layer if it wasn't already,
			// and call invalidate so it will be drawn.
			var result = _overlays.Add(overlay);
			if (result)
			{
				overlay.Initialize();
				overlay.Invalidate();
			}

			return result;
		}

		/// <inheritdoc/>
		public bool RemoveOverlay(IWindowOverlay overlay)
		{
			if (overlay is IVisualDiagnosticsOverlay)
				return false;

			var result = _overlays.Remove(overlay);
			if (result)
				overlay.Deinitialize();

			return result;
		}

		internal IAlertManager AlertManager { get; private set; }

		bool _alertManagerResolved;

		internal ModalNavigationManager ModalNavigationManager { get; }

		internal IMauiContext MauiContext =>
			Handler?.MauiContext ?? throw new InvalidOperationException("MauiContext is null.");

		internal bool IsDestroyed { get; private set; }
		internal bool IsCreated { get; private set; }

		IFlowDirectionController FlowController => this;

		public FlowDirection FlowDirection
		{
			get { return GetValue((BindableProperty<FlowDirection>)FlowDirectionProperty); }
			set { SetValue((BindableProperty<FlowDirection>)FlowDirectionProperty, value); }
		}

		EffectiveFlowDirection _effectiveFlowDirection = default(EffectiveFlowDirection);
		EffectiveFlowDirection IFlowDirectionController.EffectiveFlowDirection
		{
			get => _effectiveFlowDirection;
			set => SetEffectiveFlowDirection(value, true);
		}

		double IFlowDirectionController.Width => (Page as VisualElement)?.Width ?? 0;

		void SetEffectiveFlowDirection(EffectiveFlowDirection value, bool fireFlowDirectionPropertyChanged)
		{
			if (value == _effectiveFlowDirection)
				return;

			_effectiveFlowDirection = value;

			if (fireFlowDirectionPropertyChanged)
				OnPropertyChanged(FlowDirectionProperty.PropertyName);

		}

		static void FlowDirectionChanging(BindableObject bindable, FlowDirection oldValue, FlowDirection newValue)
		{
			var self = (IFlowDirectionController)bindable;

			if (self.EffectiveFlowDirection.IsExplicit() && oldValue == newValue)
				return;

			var newFlowDirection = newValue.ToEffectiveFlowDirection(isExplicit: true);
			self.EffectiveFlowDirection = newFlowDirection;
		}

		static void FlowDirectionChanged(BindableObject bindable, FlowDirection oldValue, FlowDirection newValue)
		{
			PropertyPropagationExtensions.PropagatePropertyChanged(
				FlowDirectionProperty.PropertyName,
				(Element)bindable,
				((IVisualTreeElement)bindable).GetVisualChildren());
		}

		static void TitleBarChanged(BindableObject bindable, object? oldValue, object? newValue)
		{
			var self = (Window)bindable;
			if (self != null)
			{
				if (oldValue is TitleBar prevTitleBar)
				{
					prevTitleBar.Cleanup();
					self.RemoveLogicalChild(prevTitleBar);
				}

				if (newValue is TitleBar titleBar)
				{
					self.AddLogicalChild(titleBar);
				}
			}
		}

		bool IFlowDirectionController.ApplyEffectiveFlowDirectionToChildContainer => true;

		Window IWindowController.Window
		{
			get => this;
			set => throw new InvalidOperationException("A window cannot set a window.");
		}

		IView? IWindow.Content =>
			Page ?? throw new InvalidOperationException("No page was set on the window.");

		Application? Application => Parent as Application;

		internal void FinishedAddingWindowToApplication(Application application)
		{
			if (Parent != null)
				SendWindowAppearing();
		}

		void SendWindowAppearing()
		{
			if (Navigation.ModalStack.Count == 0)
				Page?.SendAppearing();
		}

		void SendWindowDisppearing()
		{
			if (Navigation.ModalStack.Count == 0)
			{
				Page?.SendDisappearing();
			}
			else if (Navigation.ModalStack.Count > 0)
			{
				Navigation.ModalStack[Navigation.ModalStack.Count - 1]?.SendDisappearing();
			}

			IsActivated = false;
		}

		internal void OnModalPopped(Page modalPage)
		{
			int index = _visualChildren.IndexOf(modalPage);
			_visualChildren.Remove(modalPage);

			var args = new ModalPoppedEventArgs(modalPage);
			ModalPopped?.Invoke(this, args);
			Application?.NotifyOfWindowModalEvent(args);

			// Refresh the predictive back callback — programmatic PopModalAsync doesn't go through
			// BackButtonClicked, so we update here to keep Enabled in sync with the modal stack.
			NotifyNavigationStateChanged();

#if WINDOWS
			this.Handler?.UpdateValue(nameof(IWindow.TitleBarDragRectangles));
			this.Handler?.UpdateValue(nameof(ITitledElement.Title));
#endif
		}

		internal bool OnModalPopping(Page modalPage)
		{
			var args = new ModalPoppingEventArgs(modalPage);
			ModalPopping?.Invoke(this, args);
			Application?.NotifyOfWindowModalEvent(args);
			return args.Cancel;
		}

		internal void OnModalPushed(Page modalPage)
		{
			_visualChildren.Add(modalPage);
			var args = new ModalPushedEventArgs(modalPage);
			ModalPushed?.Invoke(this, args);
			Application?.NotifyOfWindowModalEvent(args);

			// Refresh the predictive back callback — programmatic PushModalAsync doesn't go through
			// BackButtonClicked, so we update here to keep Enabled in sync with the modal stack.
			NotifyNavigationStateChanged();

#if WINDOWS
			this.Handler?.UpdateValue(nameof(IWindow.TitleBarDragRectangles));
			this.Handler?.UpdateValue(nameof(ITitledElement.Title));
#endif
		}

		internal void OnModalPushing(Page modalPage)
		{
			var args = new ModalPushingEventArgs(modalPage);
			ModalPushing?.Invoke(this, args);
			Application?.NotifyOfWindowModalEvent(args);
		}

		internal void OnPopCanceled()
		{
			PopCanceled?.Invoke(this, EventArgs.Empty);
		}

		void IWindow.Created()
		{
			if (IsCreated)
				throw new InvalidOperationException("Window was already created");

			IsCreated = true;
			IsDestroyed = false;
			if (_menuBarTracker.Target is null)
				_menuBarTracker.Target = Page;

			(Page as Shell)?.SetCurrentPageTracking(true);

			Created?.Invoke(this, EventArgs.Empty);
			OnCreated();
			Application?.SendStart();
		}

		void IWindow.Activated()
		{
			if (IsActivated)
				throw new InvalidOperationException("Window was already activated");

			IsActivated = true;
			ResumeAnimations();
			Activated?.Invoke(this, EventArgs.Empty);
			OnActivated();
		}

		void IWindow.Deactivated()
		{
			if (!IsActivated)
				throw new InvalidOperationException("Window was already deactivated");

			IsActivated = false;
			Deactivated?.Invoke(this, EventArgs.Empty);
			OnDeactivated();
		}

		void IWindow.Stopped()
		{
			SuspendAnimations();
			Stopped?.Invoke(this, EventArgs.Empty);
			OnStopped();
			Application?.SendSleep();
		}

		void IWindow.Destroying()
		{
			if (IsDestroyed)
				throw new InvalidOperationException("Window was already destroyed");

			IsDestroyed = true;
			IsCreated = false;
			DestroyAnimationClock();

			SendWindowDisppearing();
			Destroying?.Invoke(this, EventArgs.Empty);
			OnDestroying();

			// The overlay's platform views reference this window, so leaving them keeps a closed window alive.
			if (VisualDiagnosticsOverlay.IsPlatformViewInitialized)
				VisualDiagnosticsOverlay.Deinitialize();

			AlertManager.Unsubscribe();
			_menuBarTracker.Target = null;
			(Page as Shell)?.SetCurrentPageTracking(false);
			Application?.RemoveWindow(this);

			var mauiContext = Handler?.MauiContext as MauiContext;
#if WINDOWS
			// Native navigation can deliver Loaded after closure; detach it before disposing its services.
			Page?.DisconnectHandlers();
#endif
			Handler?.DisconnectHandler();

			// On Android, preserve window scope to enable reuse when Activity is recreated
#if !ANDROID
			mauiContext?.DisposeWindowScope();
#endif
		}

		void IWindow.Resumed()
		{
			ResumeAnimations();
			Resumed?.Invoke(this, EventArgs.Empty);
			OnResumed();
			Application?.SendResume();
		}

		void IWindow.Backgrounding(IPersistedState state)
		{
			Backgrounding?.Invoke(this, new BackgroundingEventArgs(state));
			OnBackgrounding(state);
		}

		void IWindow.DisplayDensityChanged(float displayDensity)
		{
			DisplayDensityChanged?.Invoke(this, new DisplayDensityChangedEventArgs(displayDensity));
			OnDisplayDensityChanged(displayDensity);
		}

		float IWindow.RequestDisplayDensity()
		{
			var request = new DisplayDensityRequest();
			var result = Handler?.InvokeWithResult(nameof(IWindow.RequestDisplayDensity), request);
			return result ?? 1.0f;
		}

		FlowDirection IWindow.FlowDirection
		{
			get
			{
				// If the user has set the root page to be RTL
				// Then we want the window to also reflect RTL
				// We don't want to force the user to reach into the window
				// in order to enable RTL Window features on WinUI
				if (FlowDirection == FlowDirection.MatchParent &&
					Page is IFlowDirectionController controller &&
					controller.EffectiveFlowDirection.IsExplicit())
				{
					return controller.EffectiveFlowDirection.ToFlowDirection();
				}

				return _effectiveFlowDirection.ToFlowDirection();
			}
		}

		public float DisplayDensity => ((IWindow)this).RequestDisplayDensity();

		/// <summary>Gets or sets whether the window can be minimized.</summary>
		public bool IsMinimizable
		{
			get { return GetValue((BindableProperty<bool>)IsMinimizableProperty); }
			set { SetValue((BindableProperty<bool>)IsMinimizableProperty, value); }
		}

		/// <summary>Gets or sets whether the window can be maximized.</summary>
		public bool IsMaximizable
		{
			get { return GetValue((BindableProperty<bool>)IsMaximizableProperty); }
			set { SetValue((BindableProperty<bool>)IsMaximizableProperty, value); }
		}

		private protected override void OnHandlerChangingCore(HandlerChangingEventArgs args)
		{
			base.OnHandlerChangingCore(args);
			var mauiContext = args?.NewHandler?.MauiContext;

			if (FlowDirection == FlowDirection.MatchParent && mauiContext != null)
			{
				var flowDirection = AppInfo.Current.RequestedLayoutDirection.ToFlowDirection();
				FlowController.EffectiveFlowDirection = flowDirection.ToEffectiveFlowDirection(true);
			}
		}

		static void OnPageChanging(BindableObject bindable, object? oldValue, object? newValue)
		{
			((Window)bindable).OnPageChangingPlatform(newValue as Page);
			if (oldValue is Page oldPage)
			{
#if ANDROID
				// Release any DrawerLayout system-back callbacks in the outgoing page tree
				// before the page is torn down, so they cannot shadow the incoming page's
				// back handlers on Android 16 (API 36+).
				// This must happen before SendDisappearing so all callbacks are gone before
				// the framework begins dismantling the outgoing page tree.
				ReleaseFlyoutDrawerCallbacks(oldPage);
#endif
				oldPage.SendDisappearing();
			}
		}

		partial void OnPageChangingPlatform(Page? newPage);

#if ANDROID
		// Walks the outgoing page tree and releases the DrawerLayout system-back callback
		// on every FlyoutViewHandler found. Handles both the direct case (Window.Page IS
		// the FlyoutPage) and the nested case (e.g. NavigationPage wrapping a FlyoutPage).
		static void ReleaseFlyoutDrawerCallbacks(Page page)
		{
			if (page.Handler is Handlers.Compatibility.ShellRenderer compatibilityShellRenderer)
			{
				compatibilityShellRenderer.ReleaseDrawerCallbackBeforePageChange();
				return;
			}

			if (page.Handler is Handlers.ShellHandler shellHandler)
			{
				shellHandler.ReleaseDrawerCallbackBeforePageChange();
				return;
			}

			if (page.Handler is FlyoutViewHandler flyoutHandler)
			{
				flyoutHandler.ReleaseDrawerCallbackBeforePageChange();
				return;
			}

			// Recurse into page containers: NavigationPage, TabbedPage, Shell, etc.
			if (page is IPageContainer<Page> container && container.CurrentPage is Page child)
			{
				ReleaseFlyoutDrawerCallbacks(child);
			}
		}
#endif

		static void OnIsActivatedPropertyChanged(BindableObject bindable, bool oldValue, bool newValue)
		{
			var window = (Window)bindable;
			if (newValue)
			{
				window.SendWindowAppearing();
			}
		}

		void OnPageChanged(Page? oldPage, Page? newPage)
		{
			if (oldPage != null)
			{
				oldPage.ResetRootPageLoad();
				_menuBarTracker.Target = null;
				(oldPage as Shell)?.SetCurrentPageTracking(false);
				_visualChildren.Remove(oldPage);
				RemoveLogicalChild(oldPage);
				oldPage.HandlerChanged -= OnPageHandlerChanged;
				oldPage.HandlerChanging -= OnPageHandlerChanging;
				AlertManager.Unsubscribe();
			}

			if (oldPage is Shell shell)
				shell.PropertyChanged -= ShellPropertyChanged;

			if (newPage != null)
			{
				_visualChildren.Add(newPage);
				AddLogicalChild(newPage);
				newPage.NavigationProxy.Inner = NavigationProxy;
				_menuBarTracker.Target = newPage;

				newPage.HandlerChanged += OnPageHandlerChanged;
				newPage.HandlerChanging += OnPageHandlerChanging;

				if (newPage.Handler != null)
				{
					OnPageHandlerChanged(newPage, EventArgs.Empty);
				}

				if (Parent != null)
				{
					SendWindowAppearing();
				}
			}

			if (newPage is Shell newShell)
			{
				newShell.PropertyChanged += ShellPropertyChanged;
				newShell.SetCurrentPageTracking(!IsDestroyed);
			}

			if (oldPage?.IsLoaded == true)
			{
				var disconnectHandled = false;
				HandleLoadedPageDisconnect(oldPage, ref disconnectHandled);

				if (!disconnectHandled)
				{
					this.OnUnloaded(oldPage.DisconnectHandlers);
				}
			}
			else
			{
				oldPage?.DisconnectHandlers();
			}

			Handler?.UpdateValue(nameof(IWindow.FlowDirection));
		}

		partial void HandleLoadedPageDisconnect(Page page, ref bool disconnectHandled);

		void OnPageHandlerChanged(object? sender, EventArgs e)
		{
			ModalNavigationManager.PageAttachedHandler();
			TryResolveAlertManager();
			AlertManager.Subscribe();
			if (sender is Page { Handler: not null } page && page == Page)
				page.WatchForRootPageLoad();
		}

		void OnPageHandlerChanging(object? sender, HandlerChangingEventArgs e)
		{
			AlertManager.Unsubscribe();
		}

		void TryResolveAlertManager()
		{
			if (_alertManagerResolved)
				return;

			if (AlertManager is not Platform.AlertManager)
			{
				_alertManagerResolved = true;
				return;
			}

			var customManager = Handler?.MauiContext?.Services?.GetService<IAlertManager>();
			if (customManager is not null)
			{
				AlertManager.Unsubscribe(); // defensive: no-op if not yet subscribed
				AlertManager = customManager;
			}
			_alertManagerResolved = true;
		}

		void ShellPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
		{
			if (e.PropertyName == nameof(Shell.Title))
				Handler?.UpdateValue(nameof(ITitledElement.Title));
		}

		bool IWindow.BackButtonClicked()
		{
			bool handled;

			if (Navigation.ModalStack.Count > 0)
			{
				handled = Navigation.ModalStack[Navigation.ModalStack.Count - 1].SendBackButtonPressed();
			}
			else
			{
				handled = this.Page?.SendBackButtonPressed() ?? false;
			}

			// Refresh Enabled on the predictive back callback after a back press changes the navigation state.
			NotifyNavigationStateChanged();
			return handled;
		}

		// Notifies that navigation state has changed so the Android predictive back callback can be updated.
		// Dispatches to the main thread when called post-await on a thread-pool thread.
		// No-op on non-Android platforms.
		internal void NotifyNavigationStateChanged()
		{
#if ANDROID
			if (MainThread.IsMainThread)
				RefreshPredictiveBackRegistration();
			else
				MainThread.BeginInvokeOnMainThread(RefreshPredictiveBackRegistration);
#endif
		}

		// Returns true when there is in-app back navigation to consume, so the system should not
		// play the back-to-home animation. Kept in the shared file so it can be unit-tested
		// without a device (the Android-specific entry point in Window.Android.cs calls this).
		internal static bool CanConsumeBackNavigation(Page? page)
		{
			if (page is null)
				return false;

			// Framework containers are handled below based on their current navigation state.
			// App and third-party overrides must always receive the back press because only
			// invoking the override can determine whether it consumes the navigation.
			if (page.HasBackButtonPressedOverride)
				return true;

			switch (page)
			{
				case Shell shell:
					if (CanConsumeBackNavigation(shell.CurrentPage))
						return true;

					// Only consume back to close the flyout when it is user-dismissible.
					// Locked and Disabled both mean the flyout is not user-controllable via back.
					var flyoutBehavior = shell.GetEffectiveFlyoutBehavior();
					if (shell.FlyoutIsPresented && flyoutBehavior == FlyoutBehavior.Flyout)
					{
						return true;
					}

					// Shell section nav stack depth (non-NavigationPage modern Shell shape).
					return shell.CurrentItem?.CurrentItem?.Stack.Count > 1;

				case NavigationPage navigationPage:
					if (CanConsumeBackNavigation(navigationPage.CurrentPage))
						return true;

					return navigationPage.Navigation.NavigationStack.Count > 1;

				case FlyoutPage flyoutPage:
					// In split-mode (tablets), CanChangeIsPresented=false and IsPresented is locked true;
					// back should NOT be consumed in that state — only consume when the flyout can close.
					if (flyoutPage.IsPresented && ((IFlyoutPageController)flyoutPage).CanChangeIsPresented)
						return true;

					return CanConsumeBackNavigation(flyoutPage.Detail);

				case MultiPage<Page> multiPage:
					return CanConsumeBackNavigation(multiPage.CurrentPage);

				default:
					// Conservative default: return false for unknown page types.
					// Custom overrides were handled above, so the system can safely provide
					// the back-to-home animation for pages with framework behavior.
					return false;
			}
		}

		static double ValidatePositive(double value, [CallerMemberName] string? name = null) =>
			value >= 0
				? value
				: throw new InvalidOperationException($"{name} cannot be less than zero.");

		class NavigationImpl : NavigationProxy
		{
			readonly Window _owner;

			public NavigationImpl(Window owner)
			{
				_owner = owner;
			}

			protected override void OnInsertPageBefore(Page page, Page before)
			{
				throw new InvalidOperationException("InsertPageBefore is not supported, please use a NavigationPage.");
			}

			protected override Task OnPushAsync(Page page, bool animated)
			{
				throw new InvalidOperationException("PushAsync is not supported, please use a NavigationPage.");
			}

			protected override Task<Page> OnPopAsync(bool animated)
			{
				throw new InvalidOperationException("PopAsync is not supported, please use a NavigationPage.");
			}

			protected override Task OnPopToRootAsync(bool animated)
			{
				throw new InvalidOperationException("PopToRootAsync is not supported, please use a NavigationPage.");
			}

			protected override void OnRemovePage(Page page)
			{
				throw new InvalidOperationException("RemovePage is not supported, please use a NavigationPage.");
			}

			protected override IReadOnlyList<Page> GetModalStack()
			{
				return _owner.ModalNavigationManager.ModalStack;
			}

			protected override Task<Page?> OnPopModal(bool animated)
			{
				return _owner.ModalNavigationManager.PopModalAsync(animated);
			}

			protected override Task OnPushModal(Page modal, bool animated)
			{
				return _owner.ModalNavigationManager.PushModalAsync(modal, animated);
			}
		}

		sealed class DisabledVisualDiagnosticsOverlay : WindowOverlay, IVisualDiagnosticsOverlay
		{
			public DisabledVisualDiagnosticsOverlay(IWindow window)
				: base(window)
			{
			}

			public override bool Initialize() => false;

			public bool ScrollToElement { get; set; }

			public bool EnableElementSelector { get; set; }

			public Point Offset => default;

			public IReadOnlyCollection<IScrollView> ScrollViews => Array.Empty<IScrollView>();

			public bool AddAdorner(IAdorner adorner, bool scrollToElement = false) => false;

			public bool AddAdorner(IVisualTreeElement visualElement, bool scrollToElement = false) => false;

			public bool RemoveAdorner(IAdorner adorner) => false;

			public void RemoveAdorners()
			{
			}

			public bool RemoveAdorners(IVisualTreeElement visualElement) => false;

			public void AddScrollableElementHandlers()
			{
			}

			public void AddScrollableElementHandler(IScrollView view)
			{
			}

			public void RemoveScrollableElementHandler()
			{
			}

			public void ScrollToView(IVisualTreeElement element)
			{
			}
		}
	}
}
